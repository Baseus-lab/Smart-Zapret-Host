using System;
using System.Diagnostics;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;

namespace SmartZapretHost
{
    static class Program
    {
        public static string BaseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
        private static Mutex _mtx;

        public static bool IsAdmin
        {
            get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } }
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (!IsAdmin)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = string.Join(" ", args),
                        Verb = "runas",
                        UseShellExecute = true
                    });
                    return;
                }
                catch { }
            }

            bool createdNew;
            _mtx = new Mutex(true, "Local\\SmartZapretHost_v26_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("Smart-Zapret-Host уже запущен и находится в трее.", "Smart-Zapret-Host", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            bool startTray = Array.Exists(args, a => a.Equals("-tray", StringComparison.OrdinalIgnoreCase));
            var app = new Application();
            app.Run(new MainWindow(startTray));
        }
    }
}