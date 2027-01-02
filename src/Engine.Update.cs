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
    static partial class Engine
    {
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
                                    name.IndexOf("Installer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("android", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("linux", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("source", StringComparison.OrdinalIgnoreCase) >= 0)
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

                    if (String.IsNullOrWhiteSpace(release.Sha256))
                        throw new InvalidDataException("GitHub не передал SHA-256 архива, обновление отменено.");
                    Report(progress, "Проверка SHA-256 архива...");
                    if (!String.Equals(ComputeFileSha256(zipPath), release.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Контрольная сумма SHA-256 обновления не совпала.");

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
                    UnloadWinDivertIfOwned();
                    StopTgProxy();

                    int currentPid = Process.GetCurrentProcess().Id;
                    string targetDir = Program.BaseDir;
                    string cmdPath = Path.Combine(workDir, "apply_update.cmd");
                    string script = BuildUpdateScript(extDir, targetDir, workDir, currentPid);
                    File.WriteAllText(cmdPath, script, new UTF8Encoding(false));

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

        private static string BuildUpdateScript(string extDir, string targetDir, string workDir, int currentPid)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("set \"SRC=" + extDir + "\"");
            sb.AppendLine("set \"DST=" + targetDir + "\"");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + currentPid + "\" 2>nul | find \"" + currentPid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (");
            sb.AppendLine("  ping -n 2 127.0.0.1 >nul");
            sb.AppendLine("  goto waitloop");
            sb.AppendLine(")");
            string backupDir = Path.Combine(workDir, "backup");
            List<string> files = new List<string>();
            foreach (string folder in new string[] { "bin", "lua", "profiles", "shared" })
            {
                string source = Path.Combine(extDir, folder);
                if (Directory.Exists(source))
                    foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                        files.Add(file.Substring(extDir.Length + 1));
            }
            files.AddRange(new string[] {
                "lists\\list-general.txt", "lists\\list-exclude.txt", "lists\\list-google.txt", "lists\\ipset-exclude.txt",
                "README.md", "CHANGELOG.md", "THIRD_PARTY_NOTICES.md", "Smart-Zapret-Host.exe" });
            foreach (string file in files)
            {
                if (!File.Exists(Path.Combine(extDir, file))) continue;
                if (file.StartsWith("profiles\\", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(targetDir,file))) continue;
                if (String.Equals(file, "shared\\probe-targets.json", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(targetDir, file))) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(backupDir, file)));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(targetDir, file)));
                sb.AppendLine("call :put \"" + file + "\"");
                sb.AppendLine("if errorlevel 1 goto rollback");
            }
            sb.AppendLine("start \"\" \"%DST%\\Smart-Zapret-Host.exe\"");
            sb.AppendLine("ping -n 3 127.0.0.1 >nul");
            sb.AppendLine("rmdir /S /Q \"" + workDir + "\" >nul 2>&1");
            sb.AppendLine("exit /b 0");

            // Копируем только изменившиеся файлы: занятый, но одинаковый драйвер не мешает
            sb.AppendLine(":put");
            sb.AppendLine("if not exist \"%DST%\\%~1\" goto put_new");
            sb.AppendLine("fc /b \"%SRC%\\%~1\" \"%DST%\\%~1\" >nul 2>&1");
            sb.AppendLine("if not errorlevel 1 exit /b 0");
            sb.AppendLine("copy /Y \"%DST%\\%~1\" \"" + backupDir + "\\%~1\" >nul");
            sb.AppendLine("if errorlevel 1 exit /b 1");
            sb.AppendLine("goto put_copy");
            sb.AppendLine(":put_new");
            sb.AppendLine(">>\"" + workDir + "\\new.txt\" echo \"%~1\"");
            sb.AppendLine(":put_copy");
            sb.AppendLine("copy /Y \"%SRC%\\%~1\" \"%DST%\\%~1\" >nul");
            sb.AppendLine("exit /b %errorlevel%");

            sb.AppendLine(":rollback");
            sb.AppendLine("xcopy /E /Y /C /I \"" + backupDir + "\\*\" \"%DST%\\\" >nul");
            sb.AppendLine("if exist \"" + workDir + "\\new.txt\" for /f \"usebackq delims=\" %%F in (\"" + workDir + "\\new.txt\") do del /q \"%DST%\\%%~F\"");
            sb.AppendLine(">\"%DST%\\update_error.log\" echo Обновление не установлено, выполнен откат. Перезагрузите ПК и повторите. Копия файлов: " + backupDir);
            sb.AppendLine("start \"\" notepad \"%DST%\\update_error.log\"");
            sb.AppendLine("start \"\" \"%DST%\\Smart-Zapret-Host.exe\"");
            return sb.ToString();
        }
    }
}
