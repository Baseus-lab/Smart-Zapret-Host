using System;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;

[assembly: System.Reflection.AssemblyVersion("3.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("3.1.0.0")]
namespace SmartZapretHost
{
    static class Program
    {
        public static string BaseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
        private static Mutex _mtx;

        public static bool IsAdmin
        {
            get
            {
                try
                {
                    WindowsPrincipal principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch { return false; }
            }
        }


        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--autotune-guard") { RecoveryGuard.Watch(args[1]); return; }
            if (!IsAdmin)
            {
                try
                {
                    ProcessStartInfo start = new ProcessStartInfo();
                    start.FileName = Assembly.GetExecutingAssembly().Location;
                    string[] quotedArgs = new string[args.Length];
                    for (int i = 0; i < args.Length; i++)
                    {
                        string a = args[i] ?? "";
                        quotedArgs[i] = a.IndexOf(' ') >= 0 ? "\"" + a.Replace("\"", "\\\"") + "\"" : a;
                    }
                    start.Arguments = String.Join(" ", quotedArgs);
                    start.Verb = "runas";
                    start.UseShellExecute = true;
                    Process.Start(start);
                    return;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Для управления DNS, hosts и сетевым драйвером нужны права администратора.\n\n" + ex.Message,
                        "Smart-Zapret-Host", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            // Settings must be loaded before the selected profile, adapter and startup mode are read.
            SettingsManager.Load();
            string[] availableProfiles = Engine.GetProfiles();
            bool profileExists = Array.Exists(availableProfiles, delegate(string name)
            {
                return String.Equals(name, SettingsManager.Current.SelectedProfile, StringComparison.OrdinalIgnoreCase);
            });
            if (!profileExists)
            {
                string oldProfile = SettingsManager.Current.SelectedProfile;
                SettingsManager.Current.SelectedProfile = availableProfiles.Length > 0
                    ? availableProfiles[0] : "The Isle Evrima (Sferum + MultiSplit)";
                SettingsManager.Save();
                Logger.Warn("Settings", "Сохранённый профиль отсутствует; выбран профиль по умолчанию", oldProfile);
            }

            bool createdNew;
            _mtx = new Mutex(true, "Local\\SmartZapretHost_v26_Mutex", out createdNew);
            if (!createdNew)
            {
                try { EventWaitHandle.OpenExisting("Local\\SmartZapretHost_ShowEvent").Set(); }
                catch { }
                return;
            }

            bool autoStartZapret = Array.Exists(args, delegate(string arg)
            {
                return arg.Equals("-tray", StringComparison.OrdinalIgnoreCase);
            });
            bool startMinimized = autoStartZapret || SettingsManager.Current.StartMinimized;

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            // Ошибка в обработчике кнопки не должна молча закрывать программу
            app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                Logger.Error("App", "Необработанная ошибка", e.Exception.ToString());
                MessageBox.Show("Произошла ошибка: " + e.Exception.Message + "\n\nПодробности в журнале событий.",
                    "Smart-Zapret-Host", MessageBoxButton.OK, MessageBoxImage.Warning);
            };
            app.Run(new MainWindow(startMinimized, autoStartZapret));
        }
    }
}
