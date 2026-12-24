using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

namespace SmartZapretHost
{
    static class Engine
    {
        private static readonly string HostsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        private static readonly string DataDir = Path.Combine(Program.BaseDir, "data");
        private static readonly string CachePath = Path.Combine(DataDir, "hosts_cache.txt");
        private static readonly string UserHostsPath = Path.Combine(DataDir, "user_hosts.txt");
        private static readonly string ProfDir = Path.Combine(Program.BaseDir, "profiles");
        private static readonly string PidPath = Path.Combine(DataDir, "winws2.pid");
        private static readonly string MarkerStart = "# >>> SMART-ZAPRET-HOST >>>";
        private static readonly string MarkerEnd = "# <<< SMART-ZAPRET-HOST <<<";
        private const long MaxSafeHostsBytes = 5 * 1024 * 1024;
        private static readonly Regex DomainPattern = new Regex(@"^\^?[a-z0-9*_-]+(\.[a-z0-9*_-]+)+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static int _trackedZapretPid = -1;
        private static int _dnsQueryId;

        private sealed class HostProbePool
        {
            public readonly string Key;
            public readonly string ServerName;
            public readonly string ManagedHost;
            public readonly string[] Addresses;

            public HostProbePool(string key, string serverName, string managedHost, string[] addresses)
            {
                Key = key;
                ServerName = serverName;
                ManagedHost = managedHost;
                Addresses = addresses;
            }
        }
        private sealed class HttpsProbeResult
        {
            public readonly bool HttpResponseReceived;
            public readonly int StatusCode;
            public readonly int ElapsedMilliseconds;
            public readonly string Error;

            public HttpsProbeResult(bool received, int statusCode, int elapsedMilliseconds, string error)
            {
                HttpResponseReceived = received;
                StatusCode = statusCode;
                ElapsedMilliseconds = elapsedMilliseconds;
                Error = error ?? "";
            }

            public string ToLogText()
            {
                if (!HttpResponseReceived)
                    return "HTTPS-ответ не получен" + (String.IsNullOrWhiteSpace(Error) ? "" : ": " + Error);
                string serverState = StatusCode >= 400 && StatusCode < 500
                    ? " (TLS/HTTP доступны)"
                    : StatusCode >= 500 ? " (ошибка сервера; TLS/HTTP доступны)" : "";
                return "HTTP " + StatusCode + " / " + ElapsedMilliseconds + " мс" + serverState;
            }
        }

        private static DateTime? _zapretStartedAt;

        public static int TrackedZapretPid
        {
            get { return _trackedZapretPid; }
            set { _trackedZapretPid = value; }
        }

        public static TimeSpan? GetZapretUptime()
        {
            if (_zapretStartedAt.HasValue && IsZapretRunning())
                return DateTime.UtcNow - _zapretStartedAt.Value;
            return null;
        }

        public const string AppVersion = "v2.9.0";
        public const string TgProxyReleaseTag = "v1.12.0";

        private static string AppUserAgent
        {
            get { return "Smart-Zapret-Host/" + AppVersion.TrimStart('v', 'V'); }
        }

        private static void EnableModernTls()
        {
            SecurityProtocolType protocols = SecurityProtocolType.Tls12;
            try { protocols |= (SecurityProtocolType)12288; } // TLS 1.3 on supported Windows / .NET 4.8
            catch { }
            try { ServicePointManager.SecurityProtocol = protocols; }
            catch { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
        }

        private static void Report(IProgress<string> progress, string message)
        {
            if (progress != null) progress.Report(message);
        }

        // Exclude VPN/Tunnel/TAP/Wintun/OpenVPN/WireGuard/Amnezia/Outline/Hiddify adapters
        private static bool IsAdapterExcluded(NetworkInterface adapter)
        {
            string name = adapter.Name ?? "";
            string description = adapter.Description ?? "";
            string combined = name + " " + description;
            return adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                combined.IndexOf("Teredo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Radmin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("vEthernet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Pseudo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Bluetooth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("TAP-", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("TAP Windows", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Wintun", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("OpenVPN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("WireGuard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Planet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Amnezia", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Outline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("Hiddify", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("VPN", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static IEnumerable<NetworkInterface> GetSelectedAdapters()
        {
            string selected = SettingsManager.Current.SelectedAdapter;
            return NetworkInterface.GetAllNetworkInterfaces().Where(delegate(NetworkInterface adapter)
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || IsAdapterExcluded(adapter)) return false;
                return String.IsNullOrEmpty(selected) || String.Equals(adapter.Name, selected, StringComparison.OrdinalIgnoreCase);
            });
        }

        public static string[] GetActiveAdapters()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(delegate(NetworkInterface adapter)
                {
                    return adapter.OperationalStatus == OperationalStatus.Up && !IsAdapterExcluded(adapter);
                })
                .Select(delegate(NetworkInterface adapter) { return adapter.Name; })
                .Where(delegate(string name) { return !String.IsNullOrWhiteSpace(name); })
                .ToArray();
        }

        public static string GetCurrentDnsSummary()
        {
            try
            {
                NetworkInterface adapter = GetSelectedAdapters().FirstOrDefault();
                if (adapter == null) return "Нет выбранной сети";
                string[] dns = adapter.GetIPProperties().DnsAddresses.Select(delegate(IPAddress ip)
                {
                    return ip.ToString();
                }).Take(2).ToArray();
                return dns.Length > 0 ? String.Join(", ", dns) : "DHCP (Авто)";
            }
            catch (Exception ex)
            {
                Logger.Warn("DNS", "Не удалось прочитать DNS", ex.Message);
                return "Неизвестно";
            }
        }

        private static void EnsureHostsFileSizeSafe()
        {
            if (!File.Exists(HostsPath)) return;
            long size = new FileInfo(HostsPath).Length;
            if (size > MaxSafeHostsBytes)
                throw new InvalidOperationException(
                    "Системный файл hosts повреждён или слишком велик (" + (size / (1024 * 1024)) +
                    " МБ, лимит 5 МБ). Очистите C:\\Windows\\System32\\drivers\\etc\\hosts вручную перед использованием Smart Hosts.");
        }

        public static bool IsHostsActive()
        {
            try
            {
                if (!File.Exists(HostsPath)) return false;
                if (new FileInfo(HostsPath).Length > MaxSafeHostsBytes) return false;
                Encoding encoding;
                string text = ReadHostsText(out encoding);
                return text.IndexOf(MarkerStart, StringComparison.Ordinal) >= 0 &&
                    text.IndexOf(MarkerEnd, StringComparison.Ordinal) >= 0;
            }
            catch { return false; }
        }

        public static bool IsTgRunning()
        {
            try
            {
                string expected = Path.GetFullPath(Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe"));
                foreach (Process process in Process.GetProcessesByName("TgWsProxy_windows"))
                {
                    using (process)
                    {
                        try
                        {
                            if (String.Equals(Path.GetFullPath(process.MainModule.FileName), expected, StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsSamePath(string left, string right)
        {
            try
            {
                return String.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static Process FindOwnedZapretProcess()
        {
            string expectedExe = Path.Combine(Program.BaseDir, "bin", "winws2.exe");
            Process[] candidates;
            try { candidates = Process.GetProcessesByName("winws2"); }
            catch { return null; }
            foreach (Process candidate in candidates)
            {
                try
                {
                    if (!candidate.HasExited && IsSamePath(candidate.MainModule.FileName, expectedExe))
                        return candidate;
                }
                catch { }
                candidate.Dispose();
            }
            return null;
        }

        private static Process GetOwnedZapretProcess()
        {
            int pid = _trackedZapretPid;
            if (pid <= 0 && File.Exists(PidPath))
            {
                try { Int32.TryParse(File.ReadAllText(PidPath).Trim(), out pid); }
                catch { pid = -1; }
            }

            if (pid > 0)
            {
                try
                {
                    Process process = Process.GetProcessById(pid);
                    if (!process.HasExited && IsSamePath(process.MainModule.FileName,
                        Path.Combine(Program.BaseDir, "bin", "winws2.exe")))
                        return process;
                    process.Dispose();
                }
                catch { }
            }

            return FindOwnedZapretProcess();
        }

        public static bool IsZapretRunning()
        {
            using (Process process = GetOwnedZapretProcess())
            {
                return process != null && !process.HasExited;
            }
        }

        public static void UnlockHosts()
        {
            try
            {
                if (File.Exists(HostsPath)) File.SetAttributes(HostsPath, FileAttributes.Normal);
            }
            catch (Exception ex) { Logger.Warn("Hosts", "Не удалось изменить атрибуты hosts", ex.Message); }
        }

        private static void WriteTextAtomic(string path, string contents)
        {
            WriteTextAtomic(path, contents, new UTF8Encoding(false));
        }

        private static void WriteTextAtomic(string path, string contents, Encoding encoding)
        {
            string directory = Path.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temp = path + ".szh.tmp";
            File.WriteAllText(temp, contents, encoding ?? new UTF8Encoding(false));
            try
            {
                if (File.Exists(path))
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    try { File.Replace(temp, path, null); }
                    catch
                    {
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                }
                else File.Move(temp, path);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch { }
            }
        }

        private static string ReadHostsText()
        {
            Encoding encoding;
            return ReadHostsText(out encoding);
        }

        private static string ReadHostsText(out Encoding detectedEncoding)
        {
            detectedEncoding = new UTF8Encoding(false);
            if (!File.Exists(HostsPath)) return "";
            EnsureHostsFileSizeSafe();
            byte[] bytes = File.ReadAllBytes(HostsPath);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                detectedEncoding = new UTF8Encoding(true);
                return detectedEncoding.GetString(bytes, 3, bytes.Length - 3);
            }
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                string utf8Text = strictUtf8.GetString(bytes);
                detectedEncoding = new UTF8Encoding(false);
                return utf8Text;
            }
            catch (DecoderFallbackException)
            {
                detectedEncoding = Encoding.Default;
                return detectedEncoding.GetString(bytes);
            }
        }

        private static string RemoveManagedHostsBlock(string text)
        {
            int start = text.IndexOf(MarkerStart, StringComparison.Ordinal);
            int end = text.IndexOf(MarkerEnd, StringComparison.Ordinal);
            if (start < 0 && end < 0) return text;
            if (start < 0 || end < start)
                throw new InvalidOperationException("В hosts найден неполный блок Smart-Zapret-Host. Автоматическое изменение отменено, чтобы не повредить файл.");
            int endAfter = end + MarkerEnd.Length;
            if (endAfter < text.Length && text[endAfter] == '\r') endAfter++;
            if (endAfter < text.Length && text[endAfter] == '\n') endAfter++;
            return text.Remove(start, endAfter - start);
        }

        private static string RemoveRobloxMappingsFromManagedBlock(string text)
        {
            int start = text.IndexOf(MarkerStart, StringComparison.Ordinal);
            int end = text.IndexOf(MarkerEnd, StringComparison.Ordinal);
            if (start < 0 && end < 0) return text;
            if (start < 0 || end < start)
                throw new InvalidOperationException("В hosts найден неполный блок Smart-Zapret-Host. Автоматическая очистка Roblox отменена, чтобы не повредить файл.");
            int endAfter = end + MarkerEnd.Length;
            if (endAfter < text.Length && text[endAfter] == '\r') endAfter++;
            if (endAfter < text.Length && text[endAfter] == '\n') endAfter++;
            string before = text.Substring(0, start);
            string managed = text.Substring(start, endAfter - start);
            string after = text.Substring(endAfter);
            List<string> cleanedLines = new List<string>();
            foreach (string rawLine in managed.Replace("\r", "").Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0)
                {
                    cleanedLines.Add("");
                    continue;
                }
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    cleanedLines.Add(line);
                    continue;
                }
                string[] parts = Regex.Split(line, @"\s+");
                IPAddress ip;
                if (parts.Length < 2 || !IPAddress.TryParse(parts[0], out ip))
                {
                    cleanedLines.Add(line);
                    continue;
                }
                List<string> domains = new List<string>();
                for (int i = 1; i < parts.Length; i++)
                {
                    string domain = parts[i].Trim();
                    if (!IsRobloxDomain(domain) || IsRobloxThumbnailDomain(domain)) domains.Add(domain);
                }
                if (domains.Count > 0)
                    cleanedLines.Add(ip + " " + String.Join(" ", domains.ToArray()));
            }
            return before + String.Join(Environment.NewLine, cleanedLines.ToArray()) + after;
        }

        public static void SuspendHosts()
        {
            try
            {
                if (!File.Exists(HostsPath)) return;
                Encoding hostsEncoding;
                string current = ReadHostsText(out hostsEncoding);
                string cleaned = RemoveManagedHostsBlock(current);
                if (!String.Equals(current, cleaned, StringComparison.Ordinal))
                {
                    UnlockHosts();
                    WriteTextAtomic(HostsPath, cleaned.TrimEnd() + Environment.NewLine, hostsEncoding);
                    RunCmd("ipconfig", "/flushdns");
                    Logger.Info("Hosts", "Собственный блок hosts удалён");
                }
            }
            catch (Exception ex) { Logger.Error("Hosts", "Не удалось удалить блок hosts", ex.Message); }
        }

        public static void RestoreHostsIfCached()
        {
            try
            {
                if (!File.Exists(CachePath) || IsHostsActive()) return;
                string block = File.ReadAllText(CachePath, Encoding.UTF8).Trim();
                if (String.IsNullOrWhiteSpace(block)) return;
                Encoding hostsEncoding;
                string current = ReadHostsText(out hostsEncoding);
                current = RemoveManagedHostsBlock(current);
                UnlockHosts();
                WriteTextAtomic(HostsPath, current.TrimEnd() + Environment.NewLine + block + Environment.NewLine, hostsEncoding);
                RunCmd("ipconfig", "/flushdns");
                Logger.Info("Hosts", "Сохранённый блок hosts восстановлен");
            }
            catch (Exception ex) { Logger.Error("Hosts", "Не удалось восстановить hosts", ex.Message); }
        }

        public static string GetUserHosts()
        {
            try { return File.Exists(UserHostsPath) ? File.ReadAllText(UserHostsPath, Encoding.UTF8) : ""; }
            catch (Exception ex) { Logger.Warn("Hosts", "Не удалось прочитать пользовательские hosts", ex.Message); return ""; }
        }

        public static void SaveUserHosts(string text)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(UserHostsPath, text ?? "", new UTF8Encoding(false));
                Logger.Info("Hosts", "Пользовательские записи сохранены");
            }
            catch (Exception ex) { Logger.Error("Hosts", "Не удалось сохранить пользовательские записи", ex.Message); throw; }
        }

        private static bool IsValidDomainToken(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return false;
            return DomainPattern.IsMatch(value.Trim());
        }

        private static bool IsRobloxDomain(string value)
        {
            string domain = value.Trim().TrimStart('^').ToLowerInvariant();
            return domain == "roblox.com" || domain.EndsWith(".roblox.com", StringComparison.Ordinal) ||
                domain == "rbxcdn.com" || domain.EndsWith(".rbxcdn.com", StringComparison.Ordinal);
        }

        private static bool IsSteamDownloadDomain(string value)
        {
            string domain = value.Trim().TrimStart('^').ToLowerInvariant();
            return domain == "steampowered.com" || domain.EndsWith(".steampowered.com", StringComparison.Ordinal) ||
                domain == "steamstatic.com" || domain.EndsWith(".steamstatic.com", StringComparison.Ordinal) ||
                domain == "steamcontent.com" || domain.EndsWith(".steamcontent.com", StringComparison.Ordinal) ||
                domain == "steamserver.net" || domain.EndsWith(".steamserver.net", StringComparison.Ordinal);
        }

        private static bool IsEpicOrEacDomain(string value)
        {
            string domain = value.Trim().TrimStart('^').ToLowerInvariant();
            return domain == "epicgames.com" || domain.EndsWith(".epicgames.com", StringComparison.Ordinal) ||
                domain == "epicgames.dev" || domain.EndsWith(".epicgames.dev", StringComparison.Ordinal) ||
                domain == "easy.ac" || domain.EndsWith(".easy.ac", StringComparison.Ordinal) ||
                domain == "eac-cdn.com" || domain.EndsWith(".eac-cdn.com", StringComparison.Ordinal) ||
                domain == "genoma-evrima.ru" || domain.EndsWith(".genoma-evrima.ru", StringComparison.Ordinal);
        }

        private static bool IsProtectedBypassDomain(string value)
        {
            string domain = value.Trim().TrimStart('^').ToLowerInvariant();
            return domain == "steamcommunity.com" || domain.EndsWith(".steamcommunity.com", StringComparison.Ordinal) ||
                domain == "findtheisle.com" || domain.EndsWith(".findtheisle.com", StringComparison.Ordinal);
        }

        private static void FilterDomainList(string path, Func<string, bool> shouldRemove)
        {
            if (!File.Exists(path)) return;
            List<string> output = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string trimmed = (raw ?? "").Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    if (seen.Add(trimmed)) output.Add(trimmed);
                    continue;
                }
                foreach (string token in Regex.Split(trimmed, @"[\s,;]+"))
                {
                    string domain = token.Trim();
                    if (domain.Length == 0) continue;
                    if (!IsValidDomainToken(domain)) continue;
                    if (shouldRemove(domain)) continue;
                    if (seen.Add(domain)) output.Add(domain);
                }
            }
            File.WriteAllLines(path, output.ToArray(), new UTF8Encoding(false));
        }

        private static bool IsRobloxThumbnailDomain(string value)
        {
            string target = "tr." + "rbxcdn.com";
            return String.Equals(value.Trim().TrimStart('^'), target, StringComparison.OrdinalIgnoreCase);
        }

        private static string[] GetManagedHostAddressesForDomain(string text, string wantedDomain)
        {
            List<string> addresses = new List<string>();
            int start = text.IndexOf(MarkerStart, StringComparison.Ordinal);
            int end = text.IndexOf(MarkerEnd, StringComparison.Ordinal);
            if (start < 0 || end < start) return addresses.ToArray();
            string managed = text.Substring(start, end - start);
            foreach (string rawLine in managed.Replace("\r", "").Split('\n'))
            {
                string[] parts = Regex.Split(rawLine.Trim(), @"\s+");
                IPAddress ip;
                if (parts.Length < 2 || !IPAddress.TryParse(parts[0], out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                for (int i = 1; i < parts.Length; i++)
                {
                    if (String.Equals(parts[i], wantedDomain, StringComparison.OrdinalIgnoreCase))
                    {
                        addresses.Add(ip.ToString());
                        break;
                    }
                }
            }
            return addresses.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static void MergeDomainList(string path, IEnumerable<string> requiredDomains, bool excludeRoblox)
        {
            List<string> output = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(path))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0) continue;
                    if (trimmed.StartsWith("#", StringComparison.Ordinal))
                    {
                        if (seen.Add(trimmed)) output.Add(trimmed);
                        continue;
                    }
                    foreach (string token in Regex.Split(trimmed, @"[\s,;]+"))
                    {
                        string domain = token.Trim();
                        if (!IsValidDomainToken(domain) || (excludeRoblox && IsRobloxDomain(domain))) continue;
                        if (seen.Add(domain)) output.Add(domain);
                    }
                }
            }
            foreach (string required in requiredDomains)
            {
                foreach (string token in Regex.Split(required ?? "", @"[\s,;]+"))
                {
                    string domain = token.Trim();
                    if (!IsValidDomainToken(domain) || (excludeRoblox && IsRobloxDomain(domain))) continue;
                    if (seen.Add(domain)) output.Add(domain);
                }
            }
            File.WriteAllLines(path, output.ToArray(), new UTF8Encoding(false));
        }

        public static void FixLists()
        {
            try
            {
                string lists = Path.Combine(Program.BaseDir, "lists");
                Directory.CreateDirectory(lists);
                string[] userListNames = new string[] { "ipset-exclude-user.txt", "list-exclude-user.txt", "list-general-user.txt" };
                foreach (string userListName in userListNames)
                {
                    string userListPath = Path.Combine(lists, userListName);
                    if (!File.Exists(userListPath)) File.WriteAllText(userListPath, "", new UTF8Encoding(false));
                }
                string generalUser = Path.Combine(lists, "list-general-user.txt");
                string excludeUser = Path.Combine(lists, "list-exclude-user.txt");
                FilterDomainList(generalUser, delegate(string domain)
                {
                    return IsRobloxDomain(domain) || IsSteamDownloadDomain(domain) || IsEpicOrEacDomain(domain);
                });
                FilterDomainList(excludeUser, IsProtectedBypassDomain);
                string[] required = new string[]
                {
                    "speedtest.net", "cdnst.net", "steamcommunity.com",
                    "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com", "gemini." + "google.com",
                    "twitch.tv", "ttvnw.net", "jtvnw.net", "twitchcdn.net", "ext-twitch.tv", "assets.twitch.tv",
                    "live-video.net", "gql.twitch.tv", "usher.ttvnw.net",
                    "cloudfront.net", "amazon-adsystem.com", "scorecardresearch.com",
                    "google.com", "github.com", "githubusercontent.com", "githubassets.com", "virustotal.com", "share.google",
                    "discord.com", "discord.gg", "gateway.discord.gg", "dl.discordapp.net",
                    "discordapp.com", "discordapp.net", "discord.media",
                    "modrinth.com", "api." + "modrinth.com", "cdn." + "modrinth.com", "staging-api." + "modrinth.com",
                    "curseforge.com", "api." + "curseforge.com", "www." + "curseforge.com", "edge.forgecdn.net", "mediafilez.forgecdn.net",
                    "findtheisle.com", "api." + "findtheisle.com",
                    "7tv.app", "7tv.io", "betterttv.net", "frankerfacez.com"
                };
                MergeDomainList(generalUser, required, true);
                MergeDomainList(excludeUser, new string[]
                {
                    "roblox.com", "thumbnails." + "roblox.com", "rbxcdn.com", "tr." + "rbxcdn.com", "images." + "rbxcdn.com",
                    "t0." + "rbxcdn.com", "t1." + "rbxcdn.com", "t2." + "rbxcdn.com", "t3." + "rbxcdn.com",
                    "t4." + "rbxcdn.com", "t5." + "rbxcdn.com", "t6." + "rbxcdn.com", "t7." + "rbxcdn.com",
                    "steamcontent.com", "steampowered.com", "steamstatic.com", "steamserver.net",
                    "genoma-evrima.ru", "epicgames.dev", "api." + "epicgames.dev",
                    "epicgames.com", "eos." + "epicgames.com", "onlineservices." + "epicgames.com", "ol." + "epicgames.com",
                    "easy.ac", "eac-cdn.com"
                }, false);
                Logger.Info("Lists", "Списки обновлены: Steam CDN, Epic/EOS, EAC и Genoma в исключениях; FindTheIsle и steamcommunity оставлены доступными");
            }
            catch (Exception ex) { Logger.Error("Lists", "Не удалось обновить списки", ex.Message); throw; }
        }

        public static string[] GetProfiles()
        {
            List<string> profiles = new List<string>
            {
                "The Isle Evrima (Sferum + MultiSplit)",
                "TURBO (Fast Start)",
                "Flowseal General",
                "ALT17 (BadSeq + Split2)",
                "ALT18 (Disorder + Fake)",
                "Twitch & Media"
            };
            try
            {
                Directory.CreateDirectory(ProfDir);
                foreach (string file in Directory.GetFiles(ProfDir, "*.txt"))
                    profiles.Add(Path.GetFileNameWithoutExtension(file));
            }
            catch (Exception ex) { Logger.Warn("Profiles", "Не удалось прочитать папку profiles", ex.Message); }
            return profiles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static void SaveCustomProfile(string name, string args)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("Укажите имя профиля.");
            string safeName = name.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars()) safeName = safeName.Replace(invalid, '_');
            safeName = safeName.TrimEnd('.', ' ');
            if (safeName.Length == 0 || safeName == "." || safeName == "..")
                throw new ArgumentException("Некорректное имя профиля.");
            try
            {
                Directory.CreateDirectory(ProfDir);
                File.WriteAllText(Path.Combine(ProfDir, safeName + ".txt"), args ?? "", new UTF8Encoding(false));
                Logger.Info("Profiles", "Сохранён пользовательский профиль: " + safeName);
            }
            catch (Exception ex) { Logger.Error("Profiles", "Не удалось сохранить профиль", ex.Message); throw; }
        }

        private static readonly string[] BuiltInProfiles = new string[]
        {
            "The Isle Evrima (Sferum + MultiSplit)",
            "TURBO (Fast Start)",
            "Flowseal General",
            "ALT17 (BadSeq + Split2)",
            "ALT18 (Disorder + Fake)",
            "Twitch & Media"
        };

        public static bool IsCustomProfile(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return false;
            string safeName = Path.GetFileName(name.Trim());
            string path = Path.Combine(ProfDir, safeName + ".txt");
            if (!File.Exists(path)) return false;
            return !Array.Exists(BuiltInProfiles, delegate(string b)
            {
                return String.Equals(b, safeName, StringComparison.OrdinalIgnoreCase);
            });
        }

        public static string GetProfileArguments(string profile)
        {
            if (String.IsNullOrWhiteSpace(profile)) return "";
            try
            {
                string profilePath = Path.Combine(ProfDir, Path.GetFileName(profile.Trim()) + ".txt");
                if (File.Exists(profilePath))
                {
                    string raw = File.ReadAllText(profilePath, Encoding.UTF8).Trim();
                    if (raw.Length > 0) return raw;
                }
            }
            catch { }
            return BuildDefaultArguments("%LISTS%", "%LUA%", profile);
        }

        public static void DeleteCustomProfile(string name)
        {
            if (!IsCustomProfile(name))
                throw new InvalidOperationException("Встроенный профиль нельзя удалить.");
            string path = Path.Combine(ProfDir, Path.GetFileName(name.Trim()) + ".txt");
            if (File.Exists(path))
            {
                File.Delete(path);
                Logger.Info("Profiles", "Удалён пользовательский профиль: " + name);
            }
        }

        public static string GetUserList(string fileName)
        {
            try
            {
                string safe = Path.GetFileName(fileName ?? "");
                if (safe != "list-general-user.txt" && safe != "list-exclude-user.txt" && safe != "ipset-exclude-user.txt")
                    return "";
                string path = Path.Combine(Program.BaseDir, "lists", safe);
                return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
            }
            catch (Exception ex)
            {
                Logger.Warn("Lists", "Не удалось прочитать список " + fileName, ex.Message);
                return "";
            }
        }

        public static void SaveUserList(string fileName, string content)
        {
            string safe = Path.GetFileName(fileName ?? "");
            if (safe != "list-general-user.txt" && safe != "list-exclude-user.txt" && safe != "ipset-exclude-user.txt")
                throw new ArgumentException("Недопустимый файл списка.");
            string dir = Path.Combine(Program.BaseDir, "lists");
            Directory.CreateDirectory(dir);
            WriteTextAtomic(Path.Combine(dir, safe), content ?? "");
            Logger.Info("Lists", "Сохранён пользовательский список: " + safe);
        }

        private static Version ParseVersion(string tag)
        {
            if (String.IsNullOrWhiteSpace(tag)) return new Version(0, 0, 0, 0);
            string clean = Regex.Replace(tag.Trim(), "^[vV]", "");
            int dash = clean.IndexOf('-');
            if (dash >= 0) clean = clean.Substring(0, dash);
            Version parsed;
            if (Version.TryParse(clean, out parsed)) return parsed;
            return new Version(0, 0, 0, 0);
        }

        // v2.8.1: build correct GitHub Releases API URL from SettingsManager.RepoUrl
        private static string ResolveReleasesApiUrl()
        {
            string repo = (SettingsManager.Current.RepoUrl ?? "").Trim().TrimEnd('/');
            Match m = Regex.Match(repo, @"github\.com/([^/\s]+)/([^/\s]+)", RegexOptions.IgnoreCase);
            string owner = m.Success ? m.Groups[1].Value : "Baseus-lab";
            string name = m.Success ? m.Groups[2].Value : "Smart-Zapret-Host";
            if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return "https://api.github.com/repos/" + owner + "/" + name + "/releases/latest";
        }

        public static async Task<ReleaseUpdateInfo> GetLatestReleaseAsync()
        {
            try
            {
                EnableModernTls();
                string apiUrl = ResolveReleasesApiUrl();
                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(apiUrl);
                request.UserAgent = AppUserAgent;
                request.Accept = "application/vnd.github+json";
                request.Headers["X-GitHub-Api-Version"] = "2022-11-28";
                request.Timeout = 9000;
                request.ReadWriteTimeout = 9000;
                using (WebResponse response = await request.GetResponseAsync())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    string json = await reader.ReadToEndAsync();
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = 4 * 1024 * 1024;
                    Dictionary<string, object> release = serializer.Deserialize<Dictionary<string, object>>(json);
                    if (release == null) return null;
                    object tagObj;
                    if (!release.TryGetValue("tag_name", out tagObj)) return null;
                    string tag = Convert.ToString(tagObj);
                    if (ParseVersion(tag) <= ParseVersion(AppVersion)) return null;

                    ReleaseUpdateInfo info = new ReleaseUpdateInfo { TagName = tag, DownloadUrl = "", AssetName = "", Sha256 = "" };
                    object assetsObj;
                    if (release.TryGetValue("assets", out assetsObj))
                    {
                        System.Collections.IEnumerable assets = assetsObj as System.Collections.IEnumerable;
                        if (assets != null)
                        {
                            foreach (object item in assets)
                            {
                                Dictionary<string, object> asset = item as Dictionary<string, object>;
                                if (asset == null) continue;
                                object nameObj, urlObj, sizeObj, digestObj;
                                if (!asset.TryGetValue("name", out nameObj) || !asset.TryGetValue("browser_download_url", out urlObj))
                                    continue;
                                string name = Convert.ToString(nameObj) ?? "";
                                if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                    name.IndexOf("Installer", StringComparison.OrdinalIgnoreCase) >= 0)
                                    continue;
                                info.AssetName = name;
                                info.DownloadUrl = Convert.ToString(urlObj) ?? "";
                                if (asset.TryGetValue("size", out sizeObj))
                                    info.Size = Convert.ToInt64(sizeObj);
                                if (asset.TryGetValue("digest", out digestObj))
                                {
                                    Match hm = Regex.Match(Convert.ToString(digestObj) ?? "", "^sha256:([0-9a-fA-F]{64})$", RegexOptions.IgnoreCase);
                                    if (hm.Success) info.Sha256 = hm.Groups[1].Value.ToLowerInvariant();
                                }
                                break;
                            }
                        }
                    }
                    return info;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Update", "Проверка обновлений недоступна", ex.Message);
                return null;
            }
        }

        public static async Task<string> CheckUpdateAsync()
        {
            ReleaseUpdateInfo info = await GetLatestReleaseAsync();
            return info != null ? info.TagName : null;
        }

        public static Task<bool> DownloadAndApplyUpdateAsync(ReleaseUpdateInfo release, IProgress<string> progress)
        {
            return Task.Run(delegate
            {
                if (release == null || String.IsNullOrWhiteSpace(release.DownloadUrl))
                    throw new InvalidOperationException("В релизе на GitHub не найден ZIP-архив для автообновления.");
                Uri uri;
                if (!Uri.TryCreate(release.DownloadUrl, UriKind.Absolute, out uri) ||
                    uri.Scheme != Uri.UriSchemeHttps ||
                    (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
                     !uri.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Недопустимый источник обновления: " + release.DownloadUrl);

                string workDir = Path.Combine(Path.GetTempPath(), "SmartZapretUpdate_" + Guid.NewGuid().ToString("N"));
                string zipPath = Path.Combine(workDir, "update.zip");
                string extDir = Path.Combine(workDir, "extracted");
                Directory.CreateDirectory(workDir);

                try
                {
                    EnableModernTls();
                    Report(progress, "Скачивание " + release.TagName + "...");
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(release.DownloadUrl);
                    req.Method = "GET";
                    req.UserAgent = AppUserAgent;
                    req.AllowAutoRedirect = true;
                    req.Timeout = 20000;
                    req.ReadWriteTimeout = 120000;
                    using (WebResponse resp = req.GetResponse())
                    using (Stream input = resp.GetResponseStream())
                    using (FileStream output = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        long totalExpected = release.Size > 0 ? release.Size : resp.ContentLength;
                        byte[] buf = new byte[65536];
                        long downloaded = 0;
                        int lastPct = -1;
                        int read;
                        while ((read = input.Read(buf, 0, buf.Length)) > 0)
                        {
                            downloaded += read;
                            if (downloaded > 150 * 1024 * 1024)
                                throw new InvalidDataException("Архив обновления превышает лимит 150 МБ.");
                            output.Write(buf, 0, read);
                            if (totalExpected > 0)
                            {
                                int pct = (int)((downloaded * 100) / totalExpected);
                                if (pct != lastPct && pct % 10 == 0)
                                {
                                    lastPct = pct;
                                    Report(progress, "Скачивание " + release.TagName + "... " + pct + "%");
                                }
                            }
                        }
                        output.Flush();
                    }

                    using (FileStream fs = File.OpenRead(zipPath))
                    {
                        if (fs.ReadByte() != 0x50 || fs.ReadByte() != 0x4B)
                            throw new InvalidDataException("Скачанный файл не является корректным ZIP-архивом.");
                    }

                    if (!String.IsNullOrWhiteSpace(release.Sha256))
                    {
                        Report(progress, "Проверка SHA-256 архива...");
                        string actual = ComputeFileSha256(zipPath);
                        if (!String.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Контрольная сумма SHA-256 обновления не совпала.");
                    }

                    Report(progress, "Распаковка обновления...");
                    string psArgs = "-NoProfile -ExecutionPolicy Bypass -Command \"Expand-Archive -LiteralPath '" +
                        zipPath.Replace("'", "''") + "' -DestinationPath '" + extDir.Replace("'", "''") + "' -Force\"";
                    if (!RunCmd("powershell.exe", psArgs, 45000))
                        throw new InvalidOperationException("Не удалось распаковать архив обновления.");

                    string newExe = Path.Combine(extDir, "Smart-Zapret-Host.exe");
                    if (!File.Exists(newExe))
                        throw new FileNotFoundException("В архиве обновления не найден Smart-Zapret-Host.exe.");
                    using (FileStream fs = File.OpenRead(newExe))
                    {
                        if (fs.ReadByte() != 0x4D || fs.ReadByte() != 0x5A)
                            throw new InvalidDataException("Обновлённый Smart-Zapret-Host.exe повреждён (нет PE/MZ).");
                    }

                    Report(progress, "Установка обновления и перезапуск...");
                    StopZapret(false);
                    StopTgProxy();

                    int currentPid = Process.GetCurrentProcess().Id;
                    string targetDir = Program.BaseDir;
                    string cmdPath = Path.Combine(workDir, "apply_update.cmd");
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("@echo off");
                    sb.AppendLine("chcp 65001 >nul");
                    sb.AppendLine("set \"SRC=" + extDir + "\"");
                    sb.AppendLine("set \"DST=" + targetDir + "\"");
                    sb.AppendLine(":waitloop");
                    sb.AppendLine("tasklist /FI \"PID eq " + currentPid + "\" 2>nul | find \"" + currentPid + "\" >nul");
                    sb.AppendLine("if not errorlevel 1 (");
                    sb.AppendLine("  timeout /t 1 /nobreak >nul");
                    sb.AppendLine("  goto waitloop");
                    sb.AppendLine(")");
                    sb.AppendLine("copy /Y \"%SRC%\\Smart-Zapret-Host.exe\" \"%DST%\\Smart-Zapret-Host.exe\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\README.md\" copy /Y \"%SRC%\\README.md\" \"%DST%\\README.md\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\CHANGELOG.md\" copy /Y \"%SRC%\\CHANGELOG.md\" \"%DST%\\CHANGELOG.md\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\THIRD_PARTY_NOTICES.md\" copy /Y \"%SRC%\\THIRD_PARTY_NOTICES.md\" \"%DST%\\THIRD_PARTY_NOTICES.md\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\lua\" xcopy /E /I /Y \"%SRC%\\lua\\*\" \"%DST%\\lua\\\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\profiles\" xcopy /E /I /Y \"%SRC%\\profiles\\*\" \"%DST%\\profiles\\\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\bin\" xcopy /E /I /Y \"%SRC%\\bin\\*\" \"%DST%\\bin\\\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\lists\\list-general.txt\" copy /Y \"%SRC%\\lists\\list-general.txt\" \"%DST%\\lists\\list-general.txt\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\lists\\list-exclude.txt\" copy /Y \"%SRC%\\lists\\list-exclude.txt\" \"%DST%\\lists\\list-exclude.txt\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\lists\\list-google.txt\" copy /Y \"%SRC%\\lists\\list-google.txt\" \"%DST%\\lists\\list-google.txt\" >nul");
                    sb.AppendLine("if exist \"%SRC%\\lists\\ipset-exclude.txt\" copy /Y \"%SRC%\\lists\\ipset-exclude.txt\" \"%DST%\\lists\\ipset-exclude.txt\" >nul");
                    sb.AppendLine("start \"\" \"%DST%\\Smart-Zapret-Host.exe\"");
                    sb.AppendLine("timeout /t 2 /nobreak >nul");
                    sb.AppendLine("rmdir /S /Q \"" + workDir + "\" >nul 2>&1");
                    File.WriteAllText(cmdPath, sb.ToString(), new UTF8Encoding(false));

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = "/c " + Quote(cmdPath),
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                    Logger.Info("Update", "Запущена установка обновления " + release.TagName);
                    return true;
                }
                catch
                {
                    try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
                    throw;
                }
            });
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string BuildDefaultArguments(string lists, string lua, string profile)
        {
            string ytStrategy = "--lua-desync=fake:blob=zero4:tcp_ts=-600000:ip_id=zero:repeats=5 --lua-desync=multisplit:pos=2,sld+2:seqovl=717:seqovl_pattern=tls_google2";
            string tlsStrategy = "--lua-desync=fake:blob=tls_sferum:tcp_ts=-600000:repeats=3 --lua-desync=multisplit:pos=1:seqovl=480:seqovl_pattern=stun2";
            string extraProfileArgs = "";
            if (!String.IsNullOrWhiteSpace(profile))
            {
                if (profile.Equals("TURBO (Fast Start)", StringComparison.OrdinalIgnoreCase))
                {
                    ytStrategy = "--lua-desync=fake:blob=tls_google:tcp_ts=-600000:repeats=2 --lua-desync=multisplit:pos=1";
                }
                else if (profile.Equals("Flowseal General", StringComparison.OrdinalIgnoreCase))
                {
                    ytStrategy = "--lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=5 --lua-desync=multisplit:pos=1,midsld";
                    tlsStrategy = "--lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=4 --lua-desync=multisplit:pos=1,midsld";
                }
                else if (profile.Equals("ALT17 (BadSeq + Split2)", StringComparison.OrdinalIgnoreCase))
                {
                    ytStrategy = "--lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=6 --lua-desync=multisplit:pos=2";
                    tlsStrategy = "--lua-desync=fake:blob=tls_google:tcp_seq=-10000:repeats=4 --lua-desync=multisplit:pos=2";
                }
                else if (profile.Equals("ALT18 (Disorder + Fake)", StringComparison.OrdinalIgnoreCase))
                {
                    ytStrategy = "--lua-desync=fake:blob=tls_google2:ip_ttl=4:repeats=4 --lua-desync=multidisorder:pos=1,midsld";
                    tlsStrategy = "--lua-desync=fake:blob=tls_google2:ip_ttl=4:repeats=3 --lua-desync=multidisorder:pos=1,midsld";
                }
                else if (profile.Equals("Twitch & Media", StringComparison.OrdinalIgnoreCase))
                {
                    extraProfileArgs = " --new --name=Twitch --filter-tcp=443 --hostlist-domains=twitch.tv,ttvnw.net,jtvnw.net,live-video.net,twitchcdn.net " +
                        "--payload=tls_client_hello --lua-desync=fake:blob=tls_google:tcp_ts=-600000:repeats=3 " +
                        "--lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google";
                }
            }

            StringBuilder args = new StringBuilder();
            args.Append("--wf-tcp-out=80,443,2053,2083,2087,2096,8443 ");
            args.Append("--wf-udp-out=443,19294-19344,50000-65535 ");
            args.Append("--blob=zero4:0x00000000 ");
            args.Append("--lua-init=@").Append(Quote(Path.Combine(lua, "blobs.lua"))).Append(' ');
            args.Append("--lua-init=@").Append(Quote(Path.Combine(lua, "zapret-lib.lua"))).Append(' ');
            args.Append("--lua-init=@").Append(Quote(Path.Combine(lua, "zapret-antidpi.lua"))).Append(' ');
            args.Append("--template=i --ipset-exclude=").Append(Quote(Path.Combine(lists, "ipset-exclude.txt"))).Append(' ');
            args.Append("--ipset-exclude=").Append(Quote(Path.Combine(lists, "ipset-exclude-user.txt"))).Append(' ');
            args.Append("--new --template=h --hostlist-exclude=").Append(Quote(Path.Combine(lists, "list-exclude.txt"))).Append(' ');
            args.Append("--hostlist-exclude=").Append(Quote(Path.Combine(lists, "list-exclude-user.txt"))).Append(' ');
            args.Append("--new --name=DiscordVoice --filter-udp=19294-19344,50000-65535 --import=i --filter-l7=discord ");
            args.Append("--payload=discord_ip_discovery --lua-desync=fake:blob=ACTIVE_DISCORD:repeats=5 ");
            args.Append("--new --name=DiscordStun --filter-udp=19294-19344 --import=i --filter-l7=stun ");
            args.Append("--payload=stun --lua-desync=fake:blob=ACTIVE_DISCORD:repeats=4 ");
            args.Append("--new --name=DiscordMedia --filter-tcp=2053,2083,2087,2096,8443 --hostlist-domains=discord.media --import=i ");
            args.Append("--payload=tls_client_hello --lua-desync=fake:blob=tls_google:tcp_ts=-600000:repeats=4 ");
            args.Append("--lua-desync=multisplit:pos=1:seqovl=681:seqovl_pattern=tls_google ");
            args.Append("--new --name=Quic --filter-l7=quic ");
            args.Append("--hostlist=").Append(Quote(Path.Combine(lists, "list-general.txt"))).Append(' ');
            args.Append("--hostlist=").Append(Quote(Path.Combine(lists, "list-general-user.txt"))).Append(' ');
            args.Append("--import=h --import=i --payload=quic_initial ");
            args.Append("--lua-desync=fake:blob=quic_google2:repeats=3:ip_id=zero ");
            args.Append("--new --name=YT --filter-tcp=443 --hostlist=").Append(Quote(Path.Combine(lists, "list-google.txt"))).Append(" --import=h --import=i ");
            args.Append("--payload=tls_client_hello ").Append(ytStrategy).Append(' ');
            args.Append("--new --name=TLS --filter-tcp=80,443 ");
            args.Append("--hostlist=").Append(Quote(Path.Combine(lists, "list-general.txt"))).Append(' ');
            args.Append("--hostlist=").Append(Quote(Path.Combine(lists, "list-general-user.txt"))).Append(' ');
            args.Append("--import=h --import=i --payload=tls_client_hello,http_req ");
            args.Append(tlsStrategy);
            args.Append(extraProfileArgs);
            return args.ToString();
        }

        private static string ExpandProfilePaths(string raw, string lists, string lua)
        {
            Regex pathOption = new Regex(@"(?<prefix>--(?:lua-init|hostlist(?:-exclude)?|ipset(?:-exclude)?)=@?)(?<root>%LISTS%|%LUA%)(?<file>[^\s""]+)", RegexOptions.IgnoreCase);
            return pathOption.Replace(raw, delegate(Match match)
            {
                string root = match.Groups["root"].Value.Equals("%LUA%", StringComparison.OrdinalIgnoreCase) ? lua : lists;
                string file = match.Groups["file"].Value.Trim('"');
                return match.Groups["prefix"].Value + Quote(Path.Combine(root, file));
            });
        }

        public static bool StartZapret(string profile, out string error)
        {
            error = "";
            if (String.IsNullOrWhiteSpace(profile))
            {
                error = "Не выбран профиль.";
                return false;
            }
            string bin = Path.Combine(Program.BaseDir, "bin", "winws2.exe");
            string lists = Path.Combine(Program.BaseDir, "lists");
            string lua = Path.Combine(Program.BaseDir, "lua");
            Directory.CreateDirectory(lists);
            string[] optionalUserLists = new string[] { "ipset-exclude-user.txt", "list-exclude-user.txt", "list-general-user.txt" };
            foreach (string userListName in optionalUserLists)
            {
                string userListPath = Path.Combine(lists, userListName);
                if (!File.Exists(userListPath)) File.WriteAllText(userListPath, "", new UTF8Encoding(false));
            }
            if (!File.Exists(bin)) { error = "Не найден bin/winws2.exe"; Logger.Error("Zapret", error); return false; }
            string[] requiredFiles = new string[]
            {
                Path.Combine(lua, "blobs.lua"), Path.Combine(lua, "zapret-lib.lua"), Path.Combine(lua, "zapret-antidpi.lua"),
                Path.Combine(lists, "ipset-exclude.txt"), Path.Combine(lists, "ipset-exclude-user.txt"),
                Path.Combine(lists, "list-exclude.txt"), Path.Combine(lists, "list-exclude-user.txt"),
                Path.Combine(lists, "list-general.txt"), Path.Combine(lists, "list-general-user.txt"),
                Path.Combine(lists, "list-google.txt")
            };
            string missing = requiredFiles.FirstOrDefault(delegate(string file) { return !File.Exists(file); });
            if (missing != null)
            {
                error = "Не найден обязательный файл: " + missing;
                Logger.Error("Zapret", error);
                return false;
            }
            try
            {
                string args = BuildDefaultArguments(lists, lua, profile);
                string profilePath = Path.Combine(ProfDir, Path.GetFileName(profile) + ".txt");
                if (File.Exists(profilePath))
                {
                    string raw = File.ReadAllText(profilePath, Encoding.UTF8).Trim();
                    if (raw.Length > 0) args = ExpandProfilePaths(raw, lists, lua);
                }
                StopZapret(false);
                ProcessStartInfo start = new ProcessStartInfo();
                start.FileName = bin;
                start.Arguments = args;
                start.WorkingDirectory = Path.Combine(Program.BaseDir, "bin");
                start.WindowStyle = ProcessWindowStyle.Hidden;
                start.CreateNoWindow = true;
                start.UseShellExecute = false;
                Process process = Process.Start(start);
                if (process == null) throw new InvalidOperationException("Windows не создала процесс winws2.exe.");
                _trackedZapretPid = process.Id;
                if (process.WaitForExit(1200))
                {
                    int exitCode = process.ExitCode;
                    process.Dispose();
                    _trackedZapretPid = -1;
                    error = "winws2.exe завершился сразу (код " + exitCode + "). Проверьте профиль и файлы bin/lua/lists.";
                    Logger.Error("Zapret", "Не удалось запустить профиль: " + profile, error);
                    return false;
                }
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(PidPath, process.Id.ToString(), Encoding.ASCII);
                process.Dispose();
                _zapretStartedAt = DateTime.UtcNow;
                RestoreHostsIfCached();
                Logger.Info("Zapret", "Запущен профиль: " + profile, "PID: " + _trackedZapretPid);
                return true;
            }
            catch (Exception ex)
            {
                _trackedZapretPid = -1;
                _zapretStartedAt = null;
                error = ex.Message;
                Logger.Error("Zapret", "Ошибка запуска", ex.ToString());
                return false;
            }
        }

        public static void StopZapret(bool clearHosts = true)
        {
            try
            {
                using (Process process = GetOwnedZapretProcess())
                {
                    if (process != null)
                    {
                        try
                        {
                            process.Kill();
                            process.WaitForExit(2500);
                            Logger.Info("Zapret", "Остановлен собственный процесс winws2", "PID: " + process.Id);
                        }
                        catch (Exception ex) { Logger.Warn("Zapret", "Не удалось остановить winws2", ex.Message); }
                    }
                }
            }
            catch (Exception ex) { Logger.Warn("Zapret", "Ошибка остановки winws2", ex.Message); }
            _trackedZapretPid = -1;
            _zapretStartedAt = null;
            try { if (File.Exists(PidPath)) File.Delete(PidPath); }
            catch (Exception ex) { Logger.Warn("Zapret", "Не удалось удалить PID-файл", ex.Message); }
            if (clearHosts) SuspendHosts();
            Logger.Info("Zapret", "Остановка Smart-Zapret-Host завершена");
        }

        public static async Task<int> PingDnsAsync(string server, string queryName, int timeoutMs = 1200)
        {
            IPAddress address;
            if (!IPAddress.TryParse(server, out address)) return -1;
            try
            {
                int id = System.Threading.Interlocked.Increment(ref _dnsQueryId) & 0xFFFF;
                List<byte> packet = new List<byte>();
                packet.Add((byte)(id >> 8)); packet.Add((byte)(id & 0xFF));
                packet.Add(0x01); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x01);
                packet.Add(0x00); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x00);
                foreach (string label in queryName.Split('.'))
                {
                    byte[] bytes = Encoding.ASCII.GetBytes(label);
                    if (bytes.Length == 0 || bytes.Length > 63) return -1;
                    packet.Add((byte)bytes.Length);
                    packet.AddRange(bytes);
                }
                packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x01);
                packet.Add(0x00); packet.Add(0x01);
                Stopwatch watch = Stopwatch.StartNew();
                using (UdpClient udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.Connect(new IPEndPoint(address, 53));
                    byte[] payload = packet.ToArray();
                    Task sent = udp.SendAsync(payload, payload.Length);
                    if (await Task.WhenAny(sent, Task.Delay(timeoutMs)) != sent) return -1;
                    await sent;
                    Task<UdpReceiveResult> receive = udp.ReceiveAsync();
                    if (await Task.WhenAny(receive, Task.Delay(timeoutMs)) != receive) return -1;
                    UdpReceiveResult result = await receive;
                    byte[] response = result.Buffer;
                    if (response == null || response.Length < 12) return -1;
                    int responseId = (response[0] << 8) | response[1];
                    bool isResponse = (response[2] & 0x80) != 0;
                    int responseCode = response[3] & 0x0F;
                    int answerCount = (response[6] << 8) | response[7];
                    if (responseId != id || !isResponse || responseCode != 0 || answerCount == 0) return -1;
                    watch.Stop();
                    return (int)watch.ElapsedMilliseconds;
                }
            }
            catch { return -1; }
        }

        private static int SkipDnsName(byte[] data, int offset)
        {
            while (offset < data.Length)
            {
                int length = data[offset++];
                if (length == 0) return offset;
                if ((length & 0xC0) == 0xC0)
                {
                    if (offset >= data.Length) return -1;
                    return offset + 1;
                }
                if ((length & 0xC0) != 0 || offset + length > data.Length) return -1;
                offset += length;
            }
            return -1;
        }

        private static async Task<string[]> QueryDnsARecordsAsync(string server, string queryName, int timeoutMs)
        {
            IPAddress address;
            if (!IPAddress.TryParse(server, out address) || address.AddressFamily != AddressFamily.InterNetwork)
                return new string[0];
            try
            {
                int id = System.Threading.Interlocked.Increment(ref _dnsQueryId) & 0xFFFF;
                List<byte> packet = new List<byte>();
                packet.Add((byte)(id >> 8)); packet.Add((byte)(id & 0xFF));
                packet.Add(0x01); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x01);
                packet.Add(0x00); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x00);
                foreach (string label in queryName.Split('.'))
                {
                    byte[] bytes = Encoding.ASCII.GetBytes(label);
                    if (bytes.Length == 0 || bytes.Length > 63) return new string[0];
                    packet.Add((byte)bytes.Length);
                    packet.AddRange(bytes);
                }
                packet.Add(0x00);
                packet.Add(0x00); packet.Add(0x01);
                packet.Add(0x00); packet.Add(0x01);
                using (UdpClient udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.Connect(new IPEndPoint(address, 53));
                    byte[] payload = packet.ToArray();
                    Task sendTask = udp.SendAsync(payload, payload.Length);
                    if (await Task.WhenAny(sendTask, Task.Delay(timeoutMs)) != sendTask) return new string[0];
                    await sendTask;
                    Task<UdpReceiveResult> receiveTask = udp.ReceiveAsync();
                    if (await Task.WhenAny(receiveTask, Task.Delay(timeoutMs)) != receiveTask)
                    {
                        udp.Close();
                        return new string[0];
                    }
                    byte[] response = (await receiveTask).Buffer;
                    if (response == null || response.Length < 12) return new string[0];
                    int responseId = (response[0] << 8) | response[1];
                    if (responseId != id || (response[2] & 0x80) == 0 || (response[3] & 0x0F) != 0)
                        return new string[0];
                    int questions = (response[4] << 8) | response[5];
                    int answers = (response[6] << 8) | response[7];
                    int offset = 12;
                    for (int i = 0; i < questions; i++)
                    {
                        offset = SkipDnsName(response, offset);
                        if (offset < 0 || offset + 4 > response.Length) return new string[0];
                        offset += 4;
                    }
                    List<string> result = new List<string>();
                    for (int i = 0; i < answers; i++)
                    {
                        offset = SkipDnsName(response, offset);
                        if (offset < 0 || offset + 10 > response.Length) break;
                        int type = (response[offset] << 8) | response[offset + 1];
                        int recordClass = (response[offset + 2] << 8) | response[offset + 3];
                        int dataLength = (response[offset + 8] << 8) | response[offset + 9];
                        offset += 10;
                        if (offset + dataLength > response.Length) break;
                        if (type == 1 && recordClass == 1 && dataLength == 4)
                        {
                            byte[] ipBytes = new byte[4];
                            Buffer.BlockCopy(response, offset, ipBytes, 0, 4);
                            result.Add(new IPAddress(ipBytes).ToString());
                        }
                        offset += dataLength;
                    }
                    return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("RobloxCDN", "DNS fallback не удался: " + server, ex.Message);
                return new string[0];
            }
        }

        private static async Task<HttpsProbeResult> ProbeHttpsAsync(string url, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            HttpWebRequest request = null;
            try
            {
                EnableModernTls();
                request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "SmartZapretHost-Diagnostics/" + AppVersion;
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.AllowAutoRedirect = true;
                request.KeepAlive = false;
                Task<WebResponse> responseTask = request.GetResponseAsync();
                if (await Task.WhenAny(responseTask, Task.Delay(timeoutMs + 300)) != responseTask)
                {
                    request.Abort();
                    Task ignored = responseTask.ContinueWith(delegate(Task task) { var ignoredError = task.Exception; },
                        System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                    return new HttpsProbeResult(false, 0, (int)watch.ElapsedMilliseconds, "timeout");
                }
                using (WebResponse response = await responseTask)
                {
                    HttpWebResponse http = response as HttpWebResponse;
                    int status = http == null ? 0 : (int)http.StatusCode;
                    return new HttpsProbeResult(true, status, (int)watch.ElapsedMilliseconds, "");
                }
            }
            catch (WebException ex)
            {
                if (ex.Response != null)
                {
                    using (WebResponse response = ex.Response)
                    {
                        HttpWebResponse http = response as HttpWebResponse;
                        int status = http == null ? 0 : (int)http.StatusCode;
                        return new HttpsProbeResult(true, status, (int)watch.ElapsedMilliseconds, "");
                    }
                }
                return new HttpsProbeResult(false, 0, (int)watch.ElapsedMilliseconds, ex.Status + ": " + ex.Message);
            }
            catch (Exception ex)
            {
                return new HttpsProbeResult(false, 0, (int)watch.ElapsedMilliseconds, ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (request != null) request.Abort();
            }
        }

        // v2.8.1: 6 checks with proper subdomains + Genoma Evrima
        private static async Task<HttpsProbeResult> ProbeHttpsWithRetryAsync(string url, int timeoutMs)
        {
            HttpsProbeResult first = await ProbeHttpsAsync(url, timeoutMs);
            if (first.HttpResponseReceived) return first;
            await Task.Delay(250);
            HttpsProbeResult second = await ProbeHttpsAsync(url, timeoutMs);
            if (second.HttpResponseReceived) return second;
            return new HttpsProbeResult(false, 0, first.ElapsedMilliseconds + second.ElapsedMilliseconds,
                "две попытки не получили HTTP-ответ; последняя ошибка: " + second.Error);
        }
        public static async Task<ServiceCheckResult[]> DiagnoseServicesStructuredAsync(IProgress<ServiceCheckResult> progress)
        {
            string[] labels = new string[]
            {
                "YouTube",
                "Discord",
                "Roblox thumbnails CDN",
                "The Isle directory API",
                "Epic Online Services",
                "Genoma Evrima"
            };
            string[] urls = new string[]
            {
                "https://www.youtube.com",
                "https://discord.com",
                "https://tr.rbxcdn.com",
                "https://api.findtheisle.com",
                "https://api.epicgames.dev/",
                "https://www.genoma-evrima.ru/"
            };
            ServiceCheckResult[] output = new ServiceCheckResult[urls.Length];
            Task[] tasks = new Task[urls.Length];
            for (int i = 0; i < urls.Length; i++)
            {
                int idx = i;
                tasks[i] = Task.Run(async delegate
                {
                    HttpsProbeResult probe = await ProbeHttpsWithRetryAsync(urls[idx], 3500);
                    ServiceCheckResult item = new ServiceCheckResult
                    {
                        Label = labels[idx],
                        Url = urls[idx],
                        Ok = probe.HttpResponseReceived,
                        StatusCode = probe.StatusCode,
                        ElapsedMs = probe.ElapsedMilliseconds,
                        Summary = probe.ToLogText(),
                        Error = probe.Error
                    };
                    output[idx] = item;
                    if (item.Ok)
                        Logger.Info("NetworkDiag", "HTTPS-проверка " + item.Label, item.Summary + " | " + item.Url);
                    else
                        Logger.Warn("NetworkDiag", "HTTPS-проверка " + item.Label + " не пройдена", item.Summary + " | " + item.Url);
                    if (progress != null) progress.Report(item);
                });
            }
            await Task.WhenAll(tasks);
            Logger.Warn("NetworkDiag", "The Isle game-server handshake не проверялся", "Для точной проверки нужен протокол игрового сервера; обычная отправка UDP-пакета не подтверждает доступность сервера.");
            return output;
        }

        public static async Task<string> DiagnoseServicesAsync(IProgress<string> progress)
        {
            ServiceCheckResult[] results = await DiagnoseServicesStructuredAsync(null);
            List<string> lines = new List<string>();
            for (int i = 0; i < results.Length; i++)
            {
                string line = results[i].Label + ": " + results[i].Summary;
                lines.Add(line);
                Report(progress, line);
            }
            string note = "The Isle: проверены только HTTPS-службы FindTheIsle/EOS и Genoma; подключение к игровому серверу по UDP не подтверждено.";
            lines.Add(note);
            Report(progress, note);
            return String.Join(Environment.NewLine, lines.ToArray());
        }

        public static string GetHostsBackupDirectory()
        {
            string dir = Path.Combine(DataDir, "backups", "hosts");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void BackupHosts()
        {
            if (!File.Exists(HostsPath)) return;
            string backupDirectory = GetHostsBackupDirectory();
            string backup = Path.Combine(backupDirectory, "hosts." + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".bak");
            File.Copy(HostsPath, backup, false);
            Logger.Info("Hosts", "Создана резервная копия", backup);
            try
            {
                string[] files = Directory.GetFiles(backupDirectory, "hosts.*.bak");
                if (files.Length > 20)
                {
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < files.Length - 20; i++)
                    {
                        try { File.Delete(files[i]); } catch { }
                    }
                }
            }
            catch { }
        }

        private static List<string> ValidateUserHosts(string raw)
        {
            List<string> valid = new List<string>();
            if (String.IsNullOrWhiteSpace(raw)) return valid;
            string[] lines = raw.Replace("\r", "").Split('\n');
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = Regex.Split(line, @"\s+");
                IPAddress ip;
                if (parts.Length < 2 || !IPAddress.TryParse(parts[0], out ip))
                {
                    Logger.Warn("Hosts", "Пропущена некорректная пользовательская запись", line);
                    continue;
                }
                bool validDomains = true;
                List<string> allowedDomains = new List<string>();
                for (int i = 1; i < parts.Length; i++)
                {
                    string domain = parts[i].Trim();
                    if (!IsValidDomainToken(domain))
                    {
                        validDomains = false;
                        break;
                    }
                    if (IsRobloxDomain(domain) && !IsRobloxThumbnailDomain(domain))
                    {
                        Logger.Warn("SmartHosts", "Игровые/API-домены Roblox исключены из пользовательских Hosts; разрешён только CDN миниатюр", domain);
                        continue;
                    }
                    allowedDomains.Add(domain);
                }
                if (validDomains && allowedDomains.Count > 0)
                    valid.Add(ip + " " + String.Join(" ", allowedDomains.ToArray()));
                else if (!validDomains)
                    Logger.Warn("Hosts", "Пропущена запись с некорректным доменом", line);
            }
            return valid;
        }

        private static async Task<int> PingTlsAsync(string ip, string serverName, int timeoutMs)
        {
            IPAddress address;
            if (!IPAddress.TryParse(ip, out address) || address.AddressFamily != AddressFamily.InterNetwork)
                return -1;
            Stopwatch watch = Stopwatch.StartNew();
            TcpClient client = new TcpClient(AddressFamily.InterNetwork);
            try
            {
                Task connectTask = client.ConnectAsync(address, 443);
                if (await Task.WhenAny(connectTask, Task.Delay(timeoutMs)) != connectTask)
                {
                    Task ignoredConnect = connectTask.ContinueWith(delegate(Task task) { var ignored = task.Exception; },
                        System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                    client.Close();
                    return -1;
                }
                await connectTask;
                using (SslStream ssl = new SslStream(client.GetStream(), false))
                {
                    int remaining = Math.Max(250, timeoutMs - (int)watch.ElapsedMilliseconds);
                    Task handshakeTask = ssl.AuthenticateAsClientAsync(serverName);
                    if (await Task.WhenAny(handshakeTask, Task.Delay(remaining)) != handshakeTask)
                    {
                        Task ignoredHandshake = handshakeTask.ContinueWith(delegate(Task task) { var ignored = task.Exception; },
                            System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                        return -1;
                    }
                    await handshakeTask;
                    if (!ssl.IsAuthenticated || !ssl.IsEncrypted) return -1;
                }
                watch.Stop();
                return (int)watch.ElapsedMilliseconds;
            }
            catch { return -1; }
            finally { client.Close(); }
        }

        public static async Task<string> ApplySmartHostsAsync(IProgress<string> progress)
        {
            Report(progress, "Проверка Smart Hosts через TLS/SNI...");
            Encoding hostsEncoding;
            string existingHostsText = ReadHostsText(out hostsEncoding);
            string rbxThumbHost = "tr." + "rbxcdn.com";
            string[] existingRobloxIps = GetManagedHostAddressesForDomain(existingHostsText, rbxThumbHost);
            List<string> robloxImageCandidates = new List<string>(existingRobloxIps);
            robloxImageCandidates.AddRange(new string[]
            {
                "23.73.2.78", "2.20.245.170", "18.64.211.78", "18.64.211.88",
                "18.64.211.103", "18.64.211.77", "13.33.235.105"
            });
            Task<string[]> dnsOpenDns1 = QueryDnsARecordsAsync("208.67.222.222", rbxThumbHost, 1800);
            Task<string[]> dnsOpenDns2 = QueryDnsARecordsAsync("208.67.220.220", rbxThumbHost, 1800);
            try
            {
                Task<IPAddress[]> systemDnsTask = Dns.GetHostAddressesAsync(rbxThumbHost);
                if (await Task.WhenAny(systemDnsTask, Task.Delay(2500)) == systemDnsTask)
                {
                    IPAddress[] systemRobloxDns = await systemDnsTask;
                    robloxImageCandidates.AddRange(systemRobloxDns.Where(delegate(IPAddress ip)
                    {
                        return ip.AddressFamily == AddressFamily.InterNetwork;
                    }).Select(delegate(IPAddress ip) { return ip.ToString(); }));
                }
                else
                {
                    Logger.Warn("RobloxCDN", "Системный DNS не ответил за 2,5 секунды", "Продолжается проверка через OpenDNS и TLS-кандидаты.");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("RobloxCDN", "Системный DNS не разрешил " + rbxThumbHost, ex.Message);
            }
            string[][] resolverResults = await Task.WhenAll(dnsOpenDns1, dnsOpenDns2);
            robloxImageCandidates.AddRange(resolverResults[0]);
            robloxImageCandidates.AddRange(resolverResults[1]);
            string[] distinctRobloxCandidates = robloxImageCandidates
                .Where(delegate(string ip) { IPAddress parsed; return IPAddress.TryParse(ip, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork; })
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            HostProbePool[] pools = new HostProbePool[]
            {
                new HostProbePool("YT", "i." + "ytimg.com", "i." + "ytimg.com", new string[] { "142.250.74.46", "142.250.74.142", "142.250.186.46", "172.217.22.14", "142.251.39.110" }),
                new HostProbePool("DC", "cdn." + "discordapp.com", "cdn." + "discordapp.com", new string[] { "162.159.136.232", "162.159.128.233", "162.159.133.233" }),
                new HostProbePool("RBX-IMG", rbxThumbHost, rbxThumbHost, distinctRobloxCandidates),
                new HostProbePool("GH", "release-assets." + "githubusercontent.com", "release-assets." + "githubusercontent.com", new string[] { "185.199.110.133", "185.199.108.133", "185.199.109.133" })
            };
            Dictionary<string, string> best = new Dictionary<string, string>();
            foreach (HostProbePool pool in pools)
            {
                Report(progress, "TLS/SNI-проверка узла " + pool.Key + " (" + pool.ServerName + ")...");
                string[] distinctPoolAddresses = pool.Addresses.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                string[] previousIps = GetManagedHostAddressesForDomain(existingHostsText, pool.ManagedHost);
                string[] allToProbe = distinctPoolAddresses.Concat(previousIps)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                Task<int>[] probes = allToProbe.Select(delegate(string ip)
                {
                    return PingTlsAsync(ip, pool.ServerName, 1800);
                }).ToArray();
                int[] results = await Task.WhenAll(probes);
                Dictionary<string, int> latencyByIp = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < allToProbe.Length; i++)
                {
                    latencyByIp[allToProbe[i]] = results[i];
                }
                string bestIp = null;
                int bestMs = Int32.MaxValue;
                foreach (string candidateIp in distinctPoolAddresses)
                {
                    int ms = latencyByIp[candidateIp];
                    if (ms >= 0 && ms < bestMs)
                    {
                        bestMs = ms;
                        bestIp = candidateIp;
                    }
                }
                string stableIp = null;
                int stableMs = Int32.MaxValue;
                foreach (string prevIp in previousIps)
                {
                    int ms;
                    if (latencyByIp.TryGetValue(prevIp, out ms) && ms >= 0 && ms < stableMs)
                    {
                        stableMs = ms;
                        stableIp = prevIp;
                    }
                }
                if (stableIp != null && (bestIp == null ||
                    (!String.Equals(bestIp, stableIp, StringComparison.OrdinalIgnoreCase) &&
                     bestMs + Math.Max(25, (int)Math.Ceiling(stableMs * 0.20)) >= stableMs)))
                {
                    bestIp = stableIp;
                    bestMs = stableMs;
                    Logger.Info("SmartHosts", "Сохранён стабильный TLS-узел " + pool.Key,
                        stableIp + " / " + stableMs + " мс; новый кандидат не дал достаточного улучшения.");
                }
                if (bestIp != null)
                {
                    best[pool.Key] = bestIp;
                    Logger.Info("SmartHosts", "Выбран TLS-проверенный узел " + pool.Key,
                        bestIp + " / " + bestMs + " мс TLS/SNI для " + pool.ServerName);
                }
                else
                {
                    Logger.Warn("SmartHosts", "Нет TLS-проверенного узла для " + pool.Key,
                        "Запись в hosts для этой группы не добавлена; TCP-подключение само по себе не считается достаточной проверкой.");
                }
            }
            List<string> userEntries = ValidateUserHosts(GetUserHosts());
            if (best.ContainsKey("RBX-IMG") || existingRobloxIps.Length > 0)
            {
                userEntries = userEntries.Where(delegate(string entry)
                {
                    string[] parts = Regex.Split(entry.Trim(), @"\s+");
                    return !parts.Skip(1).Any(IsRobloxThumbnailDomain);
                }).ToList();
            }
            if (best.Count == 0 && userEntries.Count == 0)
            {
                string cleanedRoblox = RemoveRobloxMappingsFromManagedBlock(existingHostsText);
                bool removedRoblox = !String.Equals(existingHostsText, cleanedRoblox, StringComparison.Ordinal);
                if (removedRoblox)
                {
                    BackupHosts();
                    UnlockHosts();
                    WriteTextAtomic(HostsPath, cleanedRoblox, hostsEncoding);
                    RunCmd("ipconfig", "/flushdns");
                    Logger.Info("SmartHosts", "Удалены только старые Roblox-записи", "Остальные записи managed-блока сохранены; новые узлы не добавлялись из-за неудачной TLS/SNI-проверки.");
                }
                if (File.Exists(CachePath))
                {
                    string oldCache = File.ReadAllText(CachePath, Encoding.UTF8);
                    string cleanCache = RemoveRobloxMappingsFromManagedBlock(oldCache);
                    if (!String.Equals(oldCache, cleanCache, StringComparison.Ordinal))
                        WriteTextAtomic(CachePath, cleanCache);
                }
                string message = "TLS/SNI-кандидаты не подтверждены; новые IP не добавлены. Игровые/API-домены Roblox удалены из managed-блока, " +
                    (removedRoblox ? "прежняя запись CDN миниатюр сохранена, если присутствовала" : "CDN миниатюр не найден") +
                    "; остальные hosts-записи сохранены.";
                Logger.Warn("SmartHosts", message);
                return message;
            }
            List<string> block = new List<string> { "", MarkerStart };
            if (best.ContainsKey("YT"))
                block.Add(best["YT"] + " ytimg.com i." + "ytimg.com i1." + "ytimg.com i2." + "ytimg.com ggpht.com yt3." + "ggpht.com yt4." + "ggpht.com yt3." + "googleusercontent.com lh3." + "googleusercontent.com");
            if (best.ContainsKey("DC"))
                block.Add(best["DC"] + " discordapp.com cdn." + "discordapp.com media.discordapp.net images-ext-1.discordapp.net");
            if (best.ContainsKey("RBX-IMG"))
                block.Add(best["RBX-IMG"] + " " + rbxThumbHost);
            else if (existingRobloxIps.Length > 0)
                block.Add(existingRobloxIps[0] + " " + rbxThumbHost);
            if (best.ContainsKey("GH"))
                block.Add(best["GH"] + " release-assets." + "githubusercontent.com objects." + "githubusercontent.com");
            block.AddRange(userEntries);
            block.Add(MarkerEnd);
            string newBlock = String.Join(Environment.NewLine, block);
            string cleaned = RemoveManagedHostsBlock(existingHostsText);
            string desiredText = cleaned.TrimEnd() + Environment.NewLine + newBlock + Environment.NewLine;
            bool hostsChanged = !String.Equals(existingHostsText, desiredText, StringComparison.Ordinal);
            if (hostsChanged)
            {
                BackupHosts();
                UnlockHosts();
                WriteTextAtomic(HostsPath, desiredText, hostsEncoding);
                RunCmd("ipconfig", "/flushdns");
                Logger.Info("Hosts", "Managed-блок hosts обновлён", "Создана резервная копия только потому, что содержимое действительно изменилось.");
            }
            else
            {
                Logger.Info("Hosts", "Содержимое hosts не изменилось", "Повторная резервная копия не создавалась.");
            }
            string cached = File.Exists(CachePath) ? File.ReadAllText(CachePath, Encoding.UTF8) : "";
            string cacheText = newBlock + Environment.NewLine;
            if (!String.Equals(cached, cacheText, StringComparison.Ordinal))
                WriteTextAtomic(CachePath, cacheText);
            string selectedNodes = best.Count == 0 ? "автоматические IP-узлы не выбраны" :
                String.Join(", ", best.Select(delegate(KeyValuePair<string, string> item)
                {
                    return item.Key + "=" + item.Value;
                }).ToArray());
            return "Hosts " + (hostsChanged ? "обновлён" : "не изменился") + ": " + selectedNodes +
                (userEntries.Count > 0 ? "; пользовательских записей: " + userEntries.Count : "") +
                "; Roblox hostnames находятся в hostlist-exclude; CDN миниатюр: " +
                (best.ContainsKey("RBX-IMG") ? "TLS-проверен и закреплён" : "сохранена прежняя запись или DNS используется напрямую") +
                "; " + (hostsChanged ? "резервная копия создана" : "новая резервная копия не нужна");
        }

        public static async Task<string> AutoTuneAsync(IProgress<string> progress)
        {
            Report(progress, "1/4 Проверка конфликтующих сетевых программ...");
            foreach (string processName in new string[] { "goodbyedpi", "ciadpi", "bdpi" })
            {
                Process[] conflicts = Process.GetProcessesByName(processName);
                if (conflicts.Length > 0)
                {
                    Logger.Warn("Conflict", "Обнаружен другой сетевой фильтр: " + processName,
                        "Он не был принудительно закрыт. При конфликте драйверов остановите его вручную.");
                    foreach (Process conflict in conflicts) conflict.Dispose();
                }
            }
            try { FixLists(); }
            catch (Exception ex) { Logger.Warn("AutoTune", "Не удалось обновить списки", ex.Message); }
            Report(progress, "2/4 Проверка DNS настоящими UDP-запросами...");
            int[] dnsResults = await Task.WhenAll(
                PingDnsAsync("77.88.8.8", "example.com", 1400),
                PingDnsAsync("83.220.169.155", "example.com", 1400));
            int yandexMs = dnsResults[0];
            int comssMs = dnsResults[1];
            string dnsLabel = "текущий DNS сохранён";
            if (yandexMs >= 0 || comssMs >= 0)
            {
                string primary;
                string secondary;
                if (comssMs >= 0 && (yandexMs < 0 || comssMs <= yandexMs + 25))
                {
                    primary = "83.220.169.155";
                    secondary = "212.109.195.93";
                    dnsLabel = "Comss (UDP DNS " + comssMs + " мс)";
                }
                else
                {
                    primary = "77.88.8.8";
                    secondary = "77.88.8.1";
                    dnsLabel = "Yandex (UDP DNS " + yandexMs + " мс)";
                }
                try { SetDns(primary, secondary); }
                catch (Exception ex)
                {
                    Logger.Warn("AutoTune", "Не удалось применить выбранный DNS; текущие настройки не менялись гарантированно", ex.Message);
                    dnsLabel = "DNS-проверка: " + dnsLabel + "; применение не подтверждено (" + ex.Message + ")";
                }
            }
            else Logger.Warn("AutoTune", "DNS-серверы не ответили; текущие DNS не менялись");
            Report(progress, "3/4 TLS/SNI-проверка Smart Hosts и CDN миниатюр Roblox...");
            string hostsResult = await ApplySmartHostsAsync(progress);
            string selectedProfile = String.IsNullOrWhiteSpace(SettingsManager.Current.SelectedProfile)
                ? "(профиль не выбран)"
                : SettingsManager.Current.SelectedProfile;
            bool zapretRunning = IsZapretRunning();
            Logger.Info("AutoTune", "Профиль Zapret сохранён без переключения",
                selectedProfile + "; процесс " + (zapretRunning ? "активен" : "не запущен"));
            await Task.Delay(1500);
            Report(progress, "4/4 Раздельная HTTPS-проверка YouTube, Discord, Roblox CDN, FindTheIsle, EOS и Genoma Evrima...");
            string serviceReport = await DiagnoseServicesAsync(progress);
            SettingsManager.Save();
            string summary = "AutoTune завершён без переключения профиля. DNS: " + dnsLabel +
                ". " + hostsResult + ". Профиль сохранён: " + selectedProfile +
                " (Zapret " + (zapretRunning ? "активен" : "не запущен") + "). Проверки сервисов: " +
                serviceReport.Replace(Environment.NewLine, "; ");
            Logger.Info("AutoTune", summary);
            return summary;
        }

        private static string GetOriginalDnsState(NetworkInterface adapter)
        {
            try
            {
                string path = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + adapter.Id;
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path, false))
                {
                    if (key == null) return null;
                    string staticDns = Convert.ToString(key.GetValue("NameServer", "")).Trim();
                    if (String.IsNullOrWhiteSpace(staticDns)) return "DHCP";
                    List<string> addresses = Regex.Split(staticDns, @"[,;\s]+")
                        .Where(delegate(string item)
                        {
                            IPAddress parsed;
                            return IPAddress.TryParse(item, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork;
                        })
                        .ToList();
                    return addresses.Count > 0 ? "STATIC:" + String.Join(",", addresses.ToArray()) : null;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("DNS", "Не удалось безопасно определить исходный DNS", adapter.Name + ": " + ex.Message);
                return null;
            }
        }

        private static bool SetAdapterDns(NetworkInterface adapter, string primary, string secondary)
        {
            string quotedName = Quote(adapter.Name);
            if (!RunCmd("netsh.exe", "interface ipv4 set dnsservers name=" + quotedName + " static " + primary + " primary validate=no", 10000))
                return false;
            if (!String.IsNullOrWhiteSpace(secondary))
            {
                if (!RunCmd("netsh.exe", "interface ipv4 add dnsservers name=" + quotedName + " address=" + secondary + " index=2 validate=no", 10000))
                    return false;
            }
            return true;
        }

        private static bool SetAdapterDhcp(NetworkInterface adapter)
        {
            return RunCmd("netsh.exe", "interface ipv4 set dnsservers name=" + Quote(adapter.Name) + " source=dhcp", 10000);
        }

        private static bool RestoreAdapterDnsState(NetworkInterface adapter, string state)
        {
            if (String.Equals(state, "DHCP", StringComparison.OrdinalIgnoreCase))
                return SetAdapterDhcp(adapter);
            if (String.IsNullOrWhiteSpace(state) || !state.StartsWith("STATIC:", StringComparison.OrdinalIgnoreCase))
                return false;
            List<string> addresses = state.Substring(7).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string value) { return value.Trim(); })
                .Where(delegate(string value)
                {
                    IPAddress parsed;
                    return IPAddress.TryParse(value, out parsed) && parsed.AddressFamily == AddressFamily.InterNetwork;
                }).ToList();
            if (addresses.Count == 0) return false;
            if (!SetAdapterDns(adapter, addresses[0], addresses.Count > 1 ? addresses[1] : "")) return false;
            for (int i = 2; i < addresses.Count; i++)
            {
                if (!RunCmd("netsh.exe", "interface ipv4 add dnsservers name=" + Quote(adapter.Name) + " address=" + addresses[i] + " index=" + (i + 1) + " validate=no", 10000))
                    return false;
            }
            return true;
        }
        public static void SetDns(string primary, string secondary)
        {
            IPAddress ip1, ip2;
            if (!IPAddress.TryParse(primary, out ip1) || ip1.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("Некорректный основной IPv4 DNS: " + primary);
            if (!String.IsNullOrWhiteSpace(secondary) &&
                (!IPAddress.TryParse(secondary, out ip2) || ip2.AddressFamily != AddressFamily.InterNetwork))
                throw new ArgumentException("Некорректный дополнительный IPv4 DNS: " + secondary);

            List<NetworkInterface> adapters = GetSelectedAdapters().ToList();
            if (adapters.Count == 0) throw new InvalidOperationException("Не найден активный сетевой адаптер для изменения DNS.");

            Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (NetworkInterface adapter in adapters)
            {
                string state = GetOriginalDnsState(adapter);
                if (String.IsNullOrEmpty(state))
                    throw new InvalidOperationException("Не удалось определить исходный DHCP/Static DNS для адаптера \"" + adapter.Name + "\". DNS не менялся.");
                before[adapter.Id] = state;
            }

            List<string> newlySaved = new List<string>();
            foreach (NetworkInterface adapter in adapters)
            {
                if (!SettingsManager.Current.SavedDnsByAdapter.ContainsKey(adapter.Id))
                {
                    SettingsManager.Current.SavedDnsByAdapter[adapter.Id] = before[adapter.Id];
                    newlySaved.Add(adapter.Id);
                }
            }
            try { SettingsManager.SaveOrThrow(); }
            catch
            {
                foreach (string id in newlySaved) SettingsManager.Current.SavedDnsByAdapter.Remove(id);
                throw;
            }

            List<NetworkInterface> attempted = new List<NetworkInterface>();
            try
            {
                foreach (NetworkInterface adapter in adapters)
                {
                    attempted.Add(adapter);
                    if (!SetAdapterDns(adapter, primary, secondary))
                        throw new InvalidOperationException("Не удалось назначить DNS для адаптера \"" + adapter.Name + "\".");
                    Logger.Info("DNS", "Назначен DNS", adapter.Name + ": " + primary + (String.IsNullOrWhiteSpace(secondary) ? "" : ", " + secondary));
                }
            }
            catch (Exception applyError)
            {
                List<string> rollbackErrors = new List<string>();
                for (int i = attempted.Count - 1; i >= 0; i--)
                {
                    NetworkInterface adapter = attempted[i];
                    string state;
                    if (!before.TryGetValue(adapter.Id, out state) || !RestoreAdapterDnsState(adapter, state))
                        rollbackErrors.Add(adapter.Name);
                    else
                        Logger.Info("DNS", "Автоматический откат DNS выполнен", adapter.Name + ": " + state);
                }
                if (rollbackErrors.Count == 0)
                {
                    foreach (string id in newlySaved) SettingsManager.Current.SavedDnsByAdapter.Remove(id);
                    SettingsManager.Save();
                    RunCmd("ipconfig.exe", "/flushdns");
                    throw new InvalidOperationException("Назначение DNS отменено; исходные настройки всех затронутых адаптеров восстановлены. Причина: " + applyError.Message, applyError);
                }
                SettingsManager.Save();
                RunCmd("ipconfig.exe", "/flushdns");
                throw new InvalidOperationException("Назначение DNS завершилось ошибкой, и откат не удалось подтвердить на адаптерах: " + String.Join(", ", rollbackErrors.ToArray()) + ". Исходные DNS сохранены в settings.ini для ручного повторного отката. Причина: " + applyError.Message, applyError);
            }
            RunCmd("ipconfig.exe", "/flushdns");
        }
        public static void ResetDnsOnly()
        {
            List<NetworkInterface> adapters = GetSelectedAdapters().ToList();
            if (adapters.Count == 0) throw new InvalidOperationException("Не найден активный сетевой адаптер.");
            bool changedSavedState = false;
            foreach (NetworkInterface adapter in adapters)
            {
                if (!SetAdapterDhcp(adapter))
                    throw new InvalidOperationException("Не удалось переключить DNS на DHCP для адаптера \"" + adapter.Name + "\".");
                if (SettingsManager.Current.SavedDnsByAdapter.Remove(adapter.Id))
                    changedSavedState = true;
                Logger.Info("DNS", "DNS переключён на DHCP", adapter.Name);
            }
            if (changedSavedState) SettingsManager.Save();
            RunCmd("ipconfig.exe", "/flushdns");
        }

        public static void ResetAll()
        {
            SuspendHosts();
            List<string> errors = new List<string>();
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                string state;
                if (!SettingsManager.Current.SavedDnsByAdapter.TryGetValue(adapter.Id, out state)) continue;
                bool ok = false;
                if (state == "DHCP") ok = SetAdapterDhcp(adapter);
                else if (state.StartsWith("STATIC:", StringComparison.OrdinalIgnoreCase))
                {
                    string[] dns = state.Substring(7).Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    if (dns.Length > 0)
                    {
                        ok = SetAdapterDns(adapter, dns[0], dns.Length > 1 ? dns[1] : "");
                        for (int i = 2; ok && i < dns.Length; i++)
                            ok = RunCmd("netsh.exe", "interface ipv4 add dnsservers name=" + Quote(adapter.Name) + " address=" + dns[i] + " index=" + (i + 1) + " validate=no", 10000);
                    }
                }
                if (ok)
                {
                    SettingsManager.Current.SavedDnsByAdapter.Remove(adapter.Id);
                    Logger.Info("Rollback", "Исходный DNS восстановлен", adapter.Name + ": " + state);
                }
                else errors.Add(adapter.Name);
            }
            if (!String.IsNullOrWhiteSpace(SettingsManager.Current.SavedOriginalDns))
            {
                NetworkInterface legacyAdapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(delegate(NetworkInterface adapter)
                {
                    return adapter.OperationalStatus == OperationalStatus.Up && !IsAdapterExcluded(adapter) &&
                        (String.IsNullOrEmpty(SettingsManager.Current.SelectedAdapter) || String.Equals(adapter.Name, SettingsManager.Current.SelectedAdapter, StringComparison.OrdinalIgnoreCase));
                });
                if (legacyAdapter != null)
                {
                    string[] legacyParts = SettingsManager.Current.SavedOriginalDns.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                    List<string> validLegacy = legacyParts.Where(delegate(string value) { IPAddress parsed; return IPAddress.TryParse(value.Trim(), out parsed); }).Select(delegate(string value) { return value.Trim(); }).ToList();
                    bool legacyRestored = validLegacy.Count == 0 ? SetAdapterDhcp(legacyAdapter) : SetAdapterDns(legacyAdapter, validLegacy[0], validLegacy.Count > 1 ? validLegacy[1] : "");
                    if (legacyRestored) SettingsManager.Current.SavedOriginalDns = "";
                    else errors.Add(legacyAdapter.Name);
                }
            }
            SettingsManager.Save();
            if (File.Exists(CachePath))
            {
                try { File.Delete(CachePath); }
                catch (Exception ex) { Logger.Warn("Rollback", "Не удалось удалить кэш hosts", ex.Message); }
            }
            RunCmd("ipconfig.exe", "/flushdns");
            if (errors.Count > 0)
                throw new InvalidOperationException("Не удалось восстановить DNS на адаптерах: " + String.Join(", ", errors.ToArray()) + ". Сохранённые данные оставлены для повторной попытки.");
            Logger.Info("Rollback", "Блок hosts удалён; сохранённые DNS восстановлены");
        }

        private sealed class TgProxyReleaseAsset
        {
            public string DownloadUrl;
            public long Size;
            public string Sha256;
        }

        private static bool HasValidCachedTgProxyMeta()
        {
            return String.Equals(SettingsManager.Current.TgProxyVerifiedTag, TgProxyReleaseTag, StringComparison.Ordinal) &&
                SettingsManager.Current.TgProxyVerifiedSize > 0 &&
                !String.IsNullOrWhiteSpace(SettingsManager.Current.TgProxyVerifiedSha256) &&
                Regex.IsMatch(SettingsManager.Current.TgProxyVerifiedSha256.Trim(), "^[0-9a-fA-F]{64}$");
        }

        private static void SaveVerifiedTgProxyMeta(TgProxyReleaseAsset release)
        {
            if (release == null) return;
            SettingsManager.Current.TgProxyVerifiedTag = TgProxyReleaseTag;
            SettingsManager.Current.TgProxyVerifiedSize = release.Size;
            SettingsManager.Current.TgProxyVerifiedSha256 = release.Sha256.ToLowerInvariant();
            SettingsManager.Save();
        }

        private static TgProxyReleaseAsset GetTgProxyReleaseAsset()
        {
            EnableModernTls();
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(
                "https://api.github.com/repos/Flowseal/tg-ws-proxy/releases/tags/" + TgProxyReleaseTag);
            request.Method = "GET";
            request.UserAgent = AppUserAgent;
            request.Accept = "application/vnd.github+json";
            request.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            request.Timeout = 12000;
            request.ReadWriteTimeout = 12000;
            using (WebResponse response = request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                string json = reader.ReadToEnd();
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> release = serializer.Deserialize<Dictionary<string, object>>(json);
                object tagValue;
                if (release == null || !release.TryGetValue("tag_name", out tagValue) || !String.Equals(Convert.ToString(tagValue), TgProxyReleaseTag, StringComparison.Ordinal))
                    throw new InvalidDataException("GitHub вернул неожиданный тег релиза TG WS Proxy.");
                object assetsValue;
                if (!release.TryGetValue("assets", out assetsValue)) throw new InvalidDataException("В GitHub Release отсутствует список assets.");
                System.Collections.IEnumerable assets = assetsValue as System.Collections.IEnumerable;
                if (assets == null) throw new InvalidDataException("Не удалось прочитать assets GitHub Release.");
                foreach (object assetObject in assets)
                {
                    Dictionary<string, object> asset = assetObject as Dictionary<string, object>;
                    if (asset == null) continue;
                    object nameValue;
                    if (!asset.TryGetValue("name", out nameValue) || !String.Equals(Convert.ToString(nameValue), "TgWsProxy_windows.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    object urlValue, sizeValue, digestValue;
                    if (!asset.TryGetValue("browser_download_url", out urlValue) || !asset.TryGetValue("size", out sizeValue) || !asset.TryGetValue("digest", out digestValue))
                        throw new InvalidDataException("GitHub API не предоставил URL, размер или SHA-256 для TgWsProxy_windows.exe.");
                    string url = Convert.ToString(urlValue);
                    string digest = Convert.ToString(digestValue);
                    long size = Convert.ToInt64(sizeValue);
                    Uri parsedUrl;
                    Match hash = Regex.Match(digest ?? "", "^sha256:([0-9a-fA-F]{64})$", RegexOptions.IgnoreCase);
                    if (!Uri.TryCreate(url, UriKind.Absolute, out parsedUrl) ||
                        !String.Equals(parsedUrl.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                        !parsedUrl.AbsolutePath.StartsWith("/Flowseal/tg-ws-proxy/releases/download/" + TgProxyReleaseTag + "/", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("URL TG WS Proxy не принадлежит ожидаемому официальному GitHub Release.");
                    if (!hash.Success) throw new InvalidDataException("GitHub Release не опубликовал корректный SHA-256 для TgWsProxy_windows.exe; загрузка отменена.");
                    if (size < 100000 || size > 100 * 1024 * 1024) throw new InvalidDataException("Неожиданный размер TG WS Proxy в GitHub Release API: " + size);
                    return new TgProxyReleaseAsset { DownloadUrl = url, Size = size, Sha256 = hash.Groups[1].Value.ToLowerInvariant() };
                }
                throw new FileNotFoundException("В официальном релизе " + TgProxyReleaseTag + " не найден TgWsProxy_windows.exe.");
            }
        }

        private static string ComputeFileSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static bool VerifyTgProxyFile(string path, TgProxyReleaseAsset release, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(path)) { error = "Файл не найден."; return false; }
                FileInfo info = new FileInfo(path);
                if (info.Length != release.Size) { error = "Размер файла не совпадает с GitHub Release API."; return false; }
                using (FileStream stream = File.OpenRead(path))
                {
                    if (stream.ReadByte() != 0x4D || stream.ReadByte() != 0x5A)
                    { error = "Отсутствует корректный заголовок PE/MZ."; return false; }
                }
                string actual = ComputeFileSha256(path);
                if (!String.Equals(actual, release.Sha256, StringComparison.OrdinalIgnoreCase))
                { error = "SHA-256 файла не совпадает с официальным GitHub Release."; return false; }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static bool VerifyInstalledTgProxyOffline(string path, out string verifiedHash, out string error)
        {
            verifiedHash = "";
            error = "";
            if (!HasValidCachedTgProxyMeta())
            {
                error = "Локальный кэш SHA-256 отсутствует.";
                return false;
            }
            TgProxyReleaseAsset cached = new TgProxyReleaseAsset
            {
                Size = SettingsManager.Current.TgProxyVerifiedSize,
                Sha256 = SettingsManager.Current.TgProxyVerifiedSha256.Trim().ToLowerInvariant()
            };
            if (!VerifyTgProxyFile(path, cached, out error)) return false;
            verifiedHash = cached.Sha256;
            return true;
        }

        private static void DownloadTgProxyAsset(TgProxyReleaseAsset release, string destination)
        {
            EnableModernTls();
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(release.DownloadUrl);
            request.Method = "GET";
            request.UserAgent = AppUserAgent;
            request.AllowAutoRedirect = true;
            request.Timeout = 20000;
            request.ReadWriteTimeout = 120000;
            using (WebResponse response = request.GetResponse())
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (response.ContentLength > 0 && response.ContentLength != release.Size)
                    throw new InvalidDataException("Размер ответа сервера не совпадает с размером GitHub Release API.");
                byte[] buffer = new byte[65536];
                long total = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > release.Size) throw new InvalidDataException("Загружаемый файл больше ожидаемого размера.");
                    output.Write(buffer, 0, read);
                }
                output.Flush();
                if (total != release.Size) throw new InvalidDataException("Загрузка завершилась с неполным размером файла.");
            }
        }

        public static Task<bool> DownloadTgProxyAsync(IProgress<string> progress)
        {
            return Task.Run(delegate
            {
                string exe = Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe");
                string temp = exe + ".download-" + Guid.NewGuid().ToString("N");
                try
                {
                    Report(progress, "Проверка официального релиза TG WS Proxy и SHA-256...");
                    TgProxyReleaseAsset release = GetTgProxyReleaseAsset();
                    string verifyError;
                    if (VerifyTgProxyFile(exe, release, out verifyError))
                    {
                        SaveVerifiedTgProxyMeta(release);
                        Logger.Info("TGProxy", "Установленный TgWsProxy прошёл проверку SHA-256", release.Sha256);
                        return true;
                    }
                    Report(progress, "Загрузка официального TgWsProxy " + TgProxyReleaseTag + "...");
                    DownloadTgProxyAsset(release, temp);
                    if (!VerifyTgProxyFile(temp, release, out verifyError))
                        throw new InvalidDataException("Загруженный TgWsProxy не прошёл проверку: " + verifyError);
                    if (File.Exists(exe))
                    {
                        string backup = exe + ".unverified-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                        File.Replace(temp, exe, backup);
                        Logger.Warn("TGProxy", "Старый непроверенный файл заменён после проверки нового", backup);
                    }
                    else File.Move(temp, exe);
                    SaveVerifiedTgProxyMeta(release);
                    Logger.Info("TGProxy", "TgWsProxy_windows.exe загружен и подтверждён по SHA-256", release.Sha256);
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.Error("TGProxy", "Не удалось скачать или проверить официальный TgWsProxy", ex.Message);
                    return false;
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            });
        }

        public static bool StartTgProxy(out string error)
        {
            error = "";
            string exe = Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe");
            string verifiedHash = "";
            string offlineError = "";
            bool verified = VerifyInstalledTgProxyOffline(exe, out verifiedHash, out offlineError);
            if (!verified)
            {
                try
                {
                    TgProxyReleaseAsset release = GetTgProxyReleaseAsset();
                    string verifyError;
                    if (!VerifyTgProxyFile(exe, release, out verifyError))
                    {
                        error = "TG WS Proxy не запущен: проверка официального файла не пройдена. " + verifyError + " Нажмите кнопку загрузки в приложении.";
                        Logger.Warn("TGProxy", error);
                        return false;
                    }
                    SaveVerifiedTgProxyMeta(release);
                    verifiedHash = release.Sha256;
                }
                catch (Exception ex)
                {
                    error = "Не удалось проверить TG WS Proxy через GitHub Release API: " + ex.Message;
                    Logger.Error("TGProxy", error);
                    return false;
                }
            }
            else
            {
                Logger.Info("TGProxy", "Использован локально подтверждённый SHA-256 TG WS Proxy", verifiedHash);
            }

            try
            {
                string expected = Path.GetFullPath(exe);
                foreach (Process process in Process.GetProcessesByName("TgWsProxy_windows"))
                {
                    using (process)
                    {
                        try
                        {
                            if (IsSamePath(process.MainModule.FileName, expected))
                            {
                                process.Kill();
                                process.WaitForExit(1500);
                            }
                        }
                        catch { }
                    }
                }
                Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = Program.BaseDir, UseShellExecute = false });
                Logger.Info("TGProxy", "TG WS Proxy запущен после проверки официального SHA-256", verifiedHash);
                return true;
            }
            catch (Exception ex)
            {
                error = "Не удалось запустить TG WS Proxy: " + ex.Message;
                Logger.Error("TGProxy", error);
                return false;
            }
        }

        public static bool StopTgProxy()
        {
            bool stopped = false;
            try
            {
                string expected = Path.GetFullPath(Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe"));
                foreach (Process process in Process.GetProcessesByName("TgWsProxy_windows"))
                {
                    using (process)
                    {
                        try
                        {
                            if (IsSamePath(process.MainModule.FileName, expected))
                            {
                                process.Kill();
                                process.WaitForExit(2000);
                                stopped = true;
                            }
                        }
                        catch { }
                    }
                }
                if (stopped) Logger.Info("TGProxy", "TG WS Proxy остановлен");
            }
            catch (Exception ex)
            {
                Logger.Warn("TGProxy", "Ошибка остановки TG WS Proxy", ex.Message);
            }
            return stopped;
        }
        public static void SetAutostart(bool enabled)
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            RunCmd("schtasks.exe", "/delete /tn SmartZapretHost /f", 5000);
            if (enabled)
            {
                string taskCommand = Quote(exe) + " -tray";
                bool ok = RunCmd("schtasks.exe", "/create /tn SmartZapretHost /tr " + Quote(taskCommand) +
                    " /sc onlogon /delay 0000:05 /rl highest /f", 10000);
                if (!ok) throw new InvalidOperationException("Не удалось создать задачу автозапуска SmartZapretHost.");
                Logger.Info("Settings", "Автозапуск в трей включён");
            }
            else Logger.Info("Settings", "Автозапуск отключён");
        }

        public static bool IsAutostartEnabled()
        {
            try
            {
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = "/query /tn SmartZapretHost",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (process == null) return false;
                    if (!process.WaitForExit(2500)) { process.Kill(); return false; }
                    return process.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        public static bool RunCmd(string fileName, string arguments, int timeoutMs = 8000)
        {
            try
            {
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = false
                }))
                {
                    if (process == null) return false;
                    if (!process.WaitForExit(timeoutMs))
                    {
                        try { process.Kill(); }
                        catch { }
                        Logger.Warn("Process", fileName + " превысил время ожидания", arguments);
                        return false;
                    }
                    if (process.ExitCode != 0)
                    {
                        Logger.Warn("Process", fileName + " завершился с ошибкой", "Код " + process.ExitCode + ": " + arguments);
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Process", "Не удалось выполнить " + fileName, ex.Message);
                return false;
            }
        }
    }
}