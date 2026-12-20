using System;using System.Collections.Generic;using System.Drawing;using System.IO;using System.Text;
namespace SmartZapretHost {
static class ThemeManager {
public static readonly Color BgWindow = Color.FromArgb(13, 15, 20), BgSidebar = Color.FromArgb(17, 20, 27), BgCard = Color.FromArgb(22, 26, 35), BgCardHover = Color.FromArgb(28, 33, 45), BgControl = Color.FromArgb(30, 35, 48), BorderSubtle = Color.FromArgb(42, 49, 66);
public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248), AccentBlue = Color.FromArgb(14, 165, 233), SuccessGreen = Color.FromArgb(34, 197, 94), WarningAmber = Color.FromArgb(245, 158, 11), DangerRed = Color.FromArgb(239, 68, 68);
public static readonly Color TextPrimary = Color.FromArgb(244, 246, 250), TextSecondary = Color.FromArgb(156, 163, 175);
public static readonly Font FontTitle = new Font("Segoe UI", 14f, FontStyle.Bold), FontHeader = new Font("Segoe UI", 11f, FontStyle.Bold), FontBody = new Font("Segoe UI", 9.5f), FontSmall = new Font("Segoe UI", 8.5f), FontMono = new Font("Consolas", 9f);
}
class AppSettings { public string SelectedProfile = "The Isle Evrima (Sferum + MultiSplit)", SelectedAdapter = "", SavedOriginalDns = "", RepoUrl = "https://github.com/Baseus-lab/Smart-Zapret-Host", CfWorkerDomain = ""; public bool StartMinimized = false; }
static class SettingsManager {
static string CfgDir = Path.Combine(Program.BaseDir, "data"), CfgPath = Path.Combine(CfgDir, "settings.ini"); public static AppSettings Current = new AppSettings();
public static void Load() { try { if (!File.Exists(CfgPath)) return; foreach (var line in File.ReadAllLines(CfgPath, Encoding.UTF8)) { int eq = line.IndexOf('='); if (eq <= 0) continue; string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim(); if (k == "SelectedProfile") Current.SelectedProfile = v; else if (k == "SelectedAdapter") Current.SelectedAdapter = v; else if (k == "SavedOriginalDns") Current.SavedOriginalDns = v; else if (k == "RepoUrl" && v.StartsWith("http")) Current.RepoUrl = v; else if (k == "CfWorkerDomain") Current.CfWorkerDomain = v; else if (k == "StartMinimized") Current.StartMinimized = (v == "True"); } } catch {} }
public static void Save() { try { Directory.CreateDirectory(CfgDir); File.WriteAllLines(CfgPath, new[] { "SelectedProfile=" + Current.SelectedProfile, "SelectedAdapter=" + Current.SelectedAdapter, "SavedOriginalDns=" + Current.SavedOriginalDns, "RepoUrl=" + Current.RepoUrl, "CfWorkerDomain=" + Current.CfWorkerDomain, "StartMinimized=" + Current.StartMinimized }, new UTF8Encoding(false)); } catch {} }
}
class LogEntry { public DateTime Timestamp; public string Level, Operation, Message, Details; public override string ToString() { string b = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}: {3}", Timestamp, Level, Operation, Message); return string.IsNullOrEmpty(Details) ? b : b + " | " + Details; } }
static class Logger {
public static readonly List<LogEntry> Entries = new List<LogEntry>(); public static event Action<LogEntry> OnNewEntry;
public static void Add(string lvl, string op, string msg, string det = "") { var e = new LogEntry { Timestamp = DateTime.Now, Level = lvl, Operation = op, Message = msg, Details = det }; lock (Entries) { Entries.Add(e); if (Entries.Count > 500) Entries.RemoveAt(0); } if (OnNewEntry != null) OnNewEntry(e); }
public static void Info(string op, string msg, string det = "") { Add("INFO", op, msg, det); }
public static void Warn(string op, string msg, string det = "") { Add("WARN", op, msg, det); }
public static void Error(string op, string msg, string det = "") { Add("ERROR", op, msg, det); }
}}
