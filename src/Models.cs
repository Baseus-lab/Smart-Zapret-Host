using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

namespace SmartZapretHost
{
    static class ThemeManager
    {
        public static readonly Color BgWindow = Color.FromArgb(13, 15, 20);
        public static readonly Color BgSidebar = Color.FromArgb(17, 20, 27);
        public static readonly Color BgCard = Color.FromArgb(22, 26, 35);
        public static readonly Color BgCardHover = Color.FromArgb(28, 33, 45);
        public static readonly Color BgControl = Color.FromArgb(30, 35, 48);
        public static readonly Color BorderSubtle = Color.FromArgb(42, 49, 66);
        public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);
        public static readonly Color AccentBlue = Color.FromArgb(14, 165, 233);
        public static readonly Color SuccessGreen = Color.FromArgb(34, 197, 94);
        public static readonly Color WarningAmber = Color.FromArgb(245, 158, 11);
        public static readonly Color DangerRed = Color.FromArgb(239, 68, 68);
        public static readonly Color TextPrimary = Color.FromArgb(244, 246, 250);
        public static readonly Color TextSecondary = Color.FromArgb(156, 163, 175);
        public static readonly Font FontTitle = new Font("Segoe UI", 14f, FontStyle.Bold);
        public static readonly Font FontHeader = new Font("Segoe UI", 11f, FontStyle.Bold);
        public static readonly Font FontBody = new Font("Segoe UI", 9.5f);
        public static readonly Font FontSmall = new Font("Segoe UI", 8.5f);
        public static readonly Font FontMono = new Font("Consolas", 9f);
    }

    class AppSettings
    {
        public string SelectedProfile = "The Isle Evrima (Sferum + MultiSplit)";
        public string SelectedAdapter = "";
        // Kept for compatibility with settings.ini written by older releases.
        public string SavedOriginalDns = "";
        public string RepoUrl = "https://github.com/Baseus-lab/Smart-Zapret-Host";
        public string CfWorkerDomain = "";
        public bool StartMinimized = false;
        public string TgProxyVerifiedTag = "";
        public long TgProxyVerifiedSize = 0;
        public string TgProxyVerifiedSha256 = "";
        // Key: NetworkInterface.Id; value: DHCP or STATIC:ip1,ip2.
        public readonly Dictionary<string, string> SavedDnsByAdapter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    static class SettingsManager
    {
        private static readonly string CfgDir = Path.Combine(Program.BaseDir, "data");
        private static readonly string CfgPath = Path.Combine(CfgDir, "settings.ini");
        public static AppSettings Current = new AppSettings();

        public static void Load()
        {
            try
            {
                if (!File.Exists(CfgPath)) return;
                foreach (string line in File.ReadAllLines(CfgPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key == "SelectedProfile") Current.SelectedProfile = value;
                    else if (key == "SelectedAdapter") Current.SelectedAdapter = value;
                    else if (key == "SavedOriginalDns") Current.SavedOriginalDns = value;
                    else if (key == "RepoUrl")
                    {
                        Uri uri;
                        if (Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                            Current.RepoUrl = value;
                    }
                    else if (key == "CfWorkerDomain") Current.CfWorkerDomain = value;
                    else if (key == "StartMinimized") Current.StartMinimized = value.Equals("True", StringComparison.OrdinalIgnoreCase);
                    else if (key == "TgProxyVerifiedTag") Current.TgProxyVerifiedTag = value;
                    else if (key == "TgProxyVerifiedSize")
                    {
                        long parsedSize;
                        if (Int64.TryParse(value, out parsedSize) && parsedSize >= 0)
                            Current.TgProxyVerifiedSize = parsedSize;
                    }
                    else if (key == "TgProxyVerifiedSha256") Current.TgProxyVerifiedSha256 = value;
                    else if (key.StartsWith("SavedDns.", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            string id = Uri.UnescapeDataString(key.Substring(9));
                            string state = Encoding.UTF8.GetString(Convert.FromBase64String(value));
                            if (!String.IsNullOrWhiteSpace(id) && !String.IsNullOrWhiteSpace(state))
                                Current.SavedDnsByAdapter[id] = state;
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("Settings", "Не удалось прочитать settings.ini", ex.Message);
            }
        }

        public static void Save()
        {
            try { SaveCore(); }
            catch (Exception ex) { Logger.Warn("Settings", "Не удалось сохранить settings.ini", ex.Message); }
        }

        public static void SaveOrThrow()
        {
            try { SaveCore(); }
            catch (Exception ex)
            {
                Logger.Error("Settings", "Не удалось сохранить критичные настройки", ex.Message);
                throw;
            }
        }

        private static void SaveCore()
        {
            Directory.CreateDirectory(CfgDir);
            List<string> lines = new List<string>();
            lines.Add("SelectedProfile=" + (Current.SelectedProfile ?? ""));
            lines.Add("SelectedAdapter=" + (Current.SelectedAdapter ?? ""));
            lines.Add("SavedOriginalDns=" + (Current.SavedOriginalDns ?? ""));
            lines.Add("RepoUrl=" + (Current.RepoUrl ?? ""));
            lines.Add("CfWorkerDomain=" + (Current.CfWorkerDomain ?? ""));
            lines.Add("StartMinimized=" + Current.StartMinimized);
            lines.Add("TgProxyVerifiedTag=" + (Current.TgProxyVerifiedTag ?? ""));
            lines.Add("TgProxyVerifiedSize=" + Current.TgProxyVerifiedSize);
            lines.Add("TgProxyVerifiedSha256=" + (Current.TgProxyVerifiedSha256 ?? ""));
            foreach (KeyValuePair<string, string> item in Current.SavedDnsByAdapter)
            {
                string encodedId = Uri.EscapeDataString(item.Key);
                string encodedState = Convert.ToBase64String(Encoding.UTF8.GetBytes(item.Value));
                lines.Add("SavedDns." + encodedId + "=" + encodedState);
            }

            string temp = CfgPath + ".tmp";
            File.WriteAllLines(temp, lines.ToArray(), new UTF8Encoding(false));
            if (File.Exists(CfgPath))
            {
                try { File.Replace(temp, CfgPath, null); }
                catch
                {
                    File.Copy(temp, CfgPath, true);
                    File.Delete(temp);
                }
            }
            else File.Move(temp, CfgPath);
        }

    }

    class LogEntry
    {
        public DateTime Timestamp;
        public string Level, Operation, Message, Details;

        public override string ToString()
        {
            string text = String.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}: {3}", Timestamp, Level, Operation, Message);
            return String.IsNullOrEmpty(Details) ? text : text + " | " + Details;
        }
    }

    static class Logger
    {
        public static readonly List<LogEntry> Entries = new List<LogEntry>();
        public static event Action<LogEntry> OnNewEntry;

        public static void Add(string level, string operation, string message, string details = "")
        {
            LogEntry entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Level = level,
                Operation = operation,
                Message = message,
                Details = details
            };

            lock (Entries)
            {
                Entries.Add(entry);
                if (Entries.Count > 500) Entries.RemoveAt(0);
            }

            Action<LogEntry> handler = OnNewEntry;
            if (handler != null)
            {
                try { handler(entry); }
                catch { }
            }
        }

        public static void Info(string operation, string message, string details = "") { Add("INFO", operation, message, details); }
        public static void Warn(string operation, string message, string details = "") { Add("WARN", operation, message, details); }
        public static void Error(string operation, string message, string details = "") { Add("ERROR", operation, message, details); }
    }
}
