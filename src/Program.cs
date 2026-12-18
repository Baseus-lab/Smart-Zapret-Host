using System;using System.Diagnostics;using System.Linq;using System.Security.Principal;using System.Windows;
namespace SmartZapretHost {
static class Program {
public static string BaseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
[STAThread] static void Main(string[] args) {
if (!IsAdmin()) { try { Process.Start(new ProcessStartInfo { FileName = System.Reflection.Assembly.GetExecutingAssembly().Location, Arguments = string.Join(" ", args), Verb = "runas", UseShellExecute = true }); } catch {} return; }
SettingsManager.Load(); Logger.Info("App", "Приложение запущено (v2.3.0 Windows 11 Edition)");
bool tray = args.Any(a => a.Equals("-tray", StringComparison.OrdinalIgnoreCase)) || SettingsManager.Current.StartMinimized;
var app = new Application(); app.Run(new MainWindow(tray));
}
static bool IsAdmin() { using (var id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
}}
