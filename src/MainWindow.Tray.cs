using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace SmartZapretHost
{
    partial class MainWindow
    {
        private void HideToTray()
        {
            if (_snow != null) _snow.Pause();
            if (_logItemsPanel != null) _logItemsPanel.Children.Clear();
            Hide();
            ShowInTaskbar = false;
            TrimMemory();
        }

        private void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            if (_snow != null) _snow.Resume();
            RefreshStat();
            if (_activePage == "Activity Log") RefreshLog();
        }

        private static void TrimMemory()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
            }
            catch { }
        }

        private void OnSystemSessionEnding(object sender, SessionEndingEventArgs e) { _allowClose = true; }

        // Как и при выходе из трея: не оставляем свой блок в hosts после выключения Windows.
        // SessionEnded, а не Ending: завершение сеанса ещё могут отменить.
        private void OnSystemSessionEnded(object sender, SessionEndedEventArgs e) { Engine.SuspendHosts(); }

        private void InitTray()
        {
            _trayMenu = new System.Windows.Forms.ContextMenuStrip
            {
                Renderer = new DarkTrayRenderer(),
                ShowImageMargin = false
            };
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };

            System.Drawing.Icon appIcon = null;
            try { appIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); }
            catch { }
            if (appIcon == null) appIcon = (System.Drawing.Icon)System.Drawing.SystemIcons.Shield.Clone();

            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = appIcon,
                Text = "Smart-Zapret-Host " + Engine.AppVersion,
                Visible = true,
                ContextMenuStrip = _trayMenu
            };
            _tray.MouseClick += delegate(object s, System.Windows.Forms.MouseEventArgs e)
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left) RestoreFromTray();
            };
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();
            bool zapRunning = Engine.IsZapretRunning();
            bool tgRunning = Engine.IsTgRunning();
            string currentProf = SettingsManager.Current.SelectedProfile;

            _trayMenu.Items.Add("Открыть Smart-Zapret", null, delegate { RestoreFromTray(); });
            _trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

            System.Windows.Forms.ToolStripMenuItem statusItem = new System.Windows.Forms.ToolStripMenuItem(
                zapRunning ? ("● Активен: " + currentProf) : "○ Zapret остановлен");
            statusItem.Enabled = false;
            _trayMenu.Items.Add(statusItem);

            if (zapRunning)
            {
                _trayMenu.Items.Add("Остановить Zapret", null, async delegate
                {
                    await Task.Run(delegate { Engine.StopZapret(); });
                    Dispatcher.BeginInvoke((Action)delegate { if (!_allowClose) { Toast("Zapret остановлен"); RefreshStat(); } });
                });
            }
            else
            {
                _trayMenu.Items.Add("Запустить (" + currentProf + ")", null, async delegate
                {
                    string err = null;
                    bool ok = await Task.Run(delegate { return Engine.StartZapret(currentProf, out err); });
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!_allowClose)
                        {
                            Toast(ok ? ("Запущен: " + currentProf) : (String.IsNullOrEmpty(err) ? "Ошибка запуска" : err), !ok);
                            RefreshStat();
                        }
                    });
                });
            }

            System.Windows.Forms.ToolStripMenuItem profSub = new System.Windows.Forms.ToolStripMenuItem("Переключить профиль");
            foreach (string p in Engine.GetProfiles())
            {
                string cap = p;
                string label = String.Equals(p, currentProf, StringComparison.OrdinalIgnoreCase) ? ("✓ " + p) : ("   " + p);
                profSub.DropDownItems.Add(label, null, async delegate
                {
                    Dispatcher.BeginInvoke((Action)delegate { SelectProfileGlobal(cap); });
                    if (Engine.IsZapretRunning())
                    {
                        string err = null;
                        bool ok = await Task.Run(delegate { return Engine.StartZapret(cap, out err); });
                        Dispatcher.BeginInvoke((Action)delegate
                        {
                            if (!_allowClose) { Toast(ok ? ("Переключено на " + cap) : err, !ok); RefreshStat(); }
                        });
                    }
                });
            }
            _trayMenu.Items.Add(profSub);

            _trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            _trayMenu.Items.Add("Обновить Smart Hosts", null, async delegate
            {
                await Guard(async delegate
                {
                    Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { })));
                    RefreshStat();
                });
            });
            _trayMenu.Items.Add(tgRunning ? "Остановить TG Proxy" : "Запустить TG Proxy", null, async delegate
            {
                await Guard(ToggleTgProxyFlowAsync);
            });

            _trayMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            _trayMenu.Items.Add("Выход", null, async delegate
            {
                try { await Task.Run(delegate { Engine.StopZapret(); }); } catch { }
                Dispatcher.BeginInvoke((Action)delegate
                {
                    _allowClose = true;
                    if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                    Application.Current.Shutdown();
                });
            });
        }
    }
}
