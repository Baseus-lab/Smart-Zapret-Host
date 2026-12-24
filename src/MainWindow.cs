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
using System.Windows.Threading;
using Microsoft.Win32;

namespace SmartZapretHost
{
    sealed class MinimalWindowAutomationPeer : WindowAutomationPeer
    {
        public MinimalWindowAutomationPeer(Window owner) : base(owner) { }
        protected override List<AutomationPeer> GetChildrenCore()
        {
            return new List<AutomationPeer>();
        }
    }

    class DarkCombo : Border
    {
        public string[] Items = new string[0];
        int idx = 0;
        TextBlock lbl;
        public event Action SelectionChanged;

        public int SelectedIndex
        {
            get { return idx; }
            set
            {
                if (value >= 0 && value < Items.Length)
                {
                    idx = value;
                    lbl.Text = Items[idx];
                    if (SelectionChanged != null) SelectionChanged();
                }
            }
        }

        public string SelectedItem
        {
            get { return (idx >= 0 && idx < Items.Length) ? Items[idx] : null; }
            set
            {
                int i = Array.IndexOf(Items, value);
                if (i >= 0) SelectedIndex = i;
            }
        }

        public void SetItems(string[] arr)
        {
            Items = arr ?? new string[0];
            if (Items.Length > 0) SelectedIndex = Math.Min(idx, Items.Length - 1);
        }

        public DarkCombo(double w, double h)
        {
            Width = w;
            Height = h;
            Background = new SolidColorBrush(Color.FromArgb(255, 22, 28, 40));
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 52, 64, 88));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Cursor = Cursors.Hand;

            var g = new Grid { Margin = new Thickness(12, 0, 10, 0) };
            lbl = new TextBlock { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            var arr = new TextBlock { Text = "▾", Foreground = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(lbl);
            g.Children.Add(arr);
            Child = g;

            MouseEnter += (s, ev) => BorderBrush = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248));
            MouseLeave += (s, ev) => BorderBrush = new SolidColorBrush(Color.FromArgb(255, 52, 64, 88));
            MouseLeftButtonUp += (s, ev) =>
            {
                if (Items.Length == 0) return;
                var cm = new ContextMenu
                {
                    Background = new SolidColorBrush(Color.FromArgb(255, 22, 28, 40)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(255, 56, 68, 92)),
                    BorderThickness = new Thickness(1)
                };
                for (int i = 0; i < Items.Length; i++)
                {
                    int cap = i;
                    var mi = new MenuItem
                    {
                        Header = Items[i],
                        Foreground = Brushes.White,
                        Background = new SolidColorBrush(Color.FromArgb(255, 22, 28, 40))
                    };
                    mi.Click += (s2, ev2) => SelectedIndex = cap;
                    cm.Items.Add(mi);
                }
                cm.Closed += (s3, ev3) =>
                {
                    cm.Items.Clear();
                    cm.PlacementTarget = null;
                };
                cm.PlacementTarget = this;
                cm.Placement = PlacementMode.Bottom;
                cm.IsOpen = true;
            };
        }
    }

    class MainWindow : Window
    {
        TextBlock lblTitle, lblToast, stZap, stHosts, stDns, stTg;
        Button btnMaster;
        TextBox txtWorker, txtRepo, txtDiag, txtLog, txtUserHosts, txtAltName, txtAltArgs;
        DarkCombo cmbProf, cmbAdap, cmbFilter;
        CheckBox chkAuto, chkMin;
        Dictionary<string, Button> navBtns = new Dictionary<string, Button>();
        Dictionary<string, UIElement> pages = new Dictionary<string, UIElement>();
        System.Windows.Forms.NotifyIcon tray;
        DispatcherTimer tmrToast, tmrStat;
        bool busy, allowClose;
        bool _statusRefreshBusy;
        bool _suppressAdapterSave;
        Task _statusRefreshTask, _showEventTask, _startupUpdateTask;
        int _logRefreshQueued;
        EventWaitHandle _showEv;

        static SolidColorBrush Br(byte a, byte r, byte g, byte b)
        {
            return new SolidColorBrush(Color.FromArgb(a, r, g, b));
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new MinimalWindowAutomationPeer(this);
        }

        public MainWindow(bool startMinimized, bool autoStartZapret)
        {
            if (startMinimized)
            {
                ShowInTaskbar = false;
                WindowState = WindowState.Minimized;
            }

            if (startMinimized || autoStartZapret)
            {
                Loaded += async (s, ev) =>
                {
                    if (startMinimized) HideToTray();
                    if (autoStartZapret)
                    {
                        string profile = String.IsNullOrEmpty(SettingsManager.Current.SelectedProfile)
                            ? "The Isle Evrima (Sferum + MultiSplit)"
                            : SettingsManager.Current.SelectedProfile;
                        string error = null;
                        bool started = await Task.Run(() => Engine.StartZapret(profile, out error));
                        if (!allowClose)
                        {
                            if (!started) Toast(error, true);
                            RefreshStat();
                        }
                    }
                };
            }

            bool _evCreated;
            _showEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\SmartZapretHost_ShowEvent", out _evCreated);
            _showEventTask = Task.Run(() =>
            {
                while (!allowClose && _showEv != null && _showEv.WaitOne())
                {
                    if (allowClose) break;
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!allowClose) RestoreFromTray();
                    });
                }
            });

            Title = "Smart-Zapret-Host";
            Width = 940;
            Height = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanMinimize;
            Background = Br(255, 13, 16, 23);
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");

            Closing += (s, ev) =>
            {
                if (!allowClose)
                {
                    ev.Cancel = true;
                    HideToTray();
                }
                else if (tray != null)
                {
                    tray.Visible = false;
                }
            };

            SystemEvents.SessionEnding += OnSystemSessionEnding;
            Closed += (s, ev) =>
            {
                allowClose = true;
                SystemEvents.SessionEnding -= OnSystemSessionEnding;
                Logger.OnNewEntry -= OnLoggerNewEntry;
                if (tmrToast != null) tmrToast.Stop();
                if (tmrStat != null) tmrStat.Stop();
                if (_showEv != null)
                {
                    try { _showEv.Set(); } catch { }
                    try { _showEv.Dispose(); } catch { }
                    _showEv = null;
                }
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                    tray = null;
                }
            };

            ApplyDarkStyles();

            var outer = new Border { BorderBrush = Br(255, 38, 46, 64), BorderThickness = new Thickness(1), Background = Br(255, 13, 16, 23) };
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var side = new Border { Background = Br(255, 17, 21, 30), BorderBrush = Br(255, 32, 39, 54), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(14, 20, 14, 14) };
            side.MouseLeftButtonDown += (s, ev) => DragMove();

            var spSide = new StackPanel();
            spSide.Children.Add(new TextBlock { Text = "SMART-ZAPRET", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Br(255, 56, 189, 248), Margin = new Thickness(8, 0, 0, 2) });
            spSide.Children.Add(new TextBlock { Text = Engine.AppVersion + " • Speed & Memory Optimized", FontSize = 11.5, Foreground = Br(255, 130, 145, 170), Margin = new Thickness(8, 0, 0, 20) });

            var navItems = new string[][]
            {
                new string[] { "Overview", "⌂  Overview" },
                new string[] { "Zapret", "⚡  Zapret & Alts" },
                new string[] { "Smart Hosts", "🌐  Smart Hosts" },
                new string[] { "DNS Manager", "🧭  DNS Manager" },
                new string[] { "Telegram Proxy", "✈  Telegram Proxy" },
                new string[] { "Diagnostics", "🩺  Diagnostics" },
                new string[] { "Activity Log", "📋  Activity Log" },
                new string[] { "Settings", "⚙  Settings" },
                new string[] { "About", "ℹ  About" }
            };
            foreach (var it in navItems)
            {
                string key = it[0];
                var b = NavBtn(it[1]);
                b.Click += (s, ev) => SwitchPage(key);
                spSide.Children.Add(b);
                navBtns[key] = b;
            }
            side.Child = spSide;
            Grid.SetColumn(side, 0);
            root.Children.Add(side);

            var right = new Grid { Margin = new Thickness(24, 16, 24, 20) };
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = new Grid { Background = Brushes.Transparent };
            topBar.MouseLeftButtonDown += (s, ev) => DragMove();
            lblTitle = new TextBlock { Text = "Overview", FontSize = 21, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            lblToast = new TextBlock
            {
                Visibility = Visibility.Collapsed,
                Foreground = Br(255, 56, 189, 248),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 420,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 88, 0)
            };
            var bMin = GlassBtn("—", 34, 30, Br(255, 26, 32, 44));
            bMin.HorizontalAlignment = HorizontalAlignment.Right;
            bMin.Margin = new Thickness(0, 0, 40, 0);
            bMin.Click += (s, ev) => HideToTray();
            var bCls = GlassBtn("✕", 34, 30, Br(255, 110, 32, 42));
            bCls.HorizontalAlignment = HorizontalAlignment.Right;
            bCls.Click += (s, ev) => HideToTray();
            topBar.Children.Add(lblTitle);
            topBar.Children.Add(lblToast);
            topBar.Children.Add(bMin);
            topBar.Children.Add(bCls);
            right.Children.Add(topBar);

            var host = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(host, 1);
            right.Children.Add(host);

            Grid.SetColumn(right, 1);
            root.Children.Add(right);

            outer.Child = root;
            Content = outer;

            BuildPages(host);
            InitTray();
            Logger.OnNewEntry += OnLoggerNewEntry;

            tmrToast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            tmrToast.Tick += (s, ev) => { lblToast.Visibility = Visibility.Collapsed; tmrToast.Stop(); };
            tmrStat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            tmrStat.Tick += (s, ev) => RefreshStat();
            tmrStat.Start();

            SwitchPage("Overview");
            RefreshStat();
        }

        void OnLoggerNewEntry(LogEntry entry)
        {
            QueueRefreshLog();
        }

        void HideToTray()
        {
            if (txtLog != null) txtLog.Clear();
            Hide();
            ShowInTaskbar = false;
            TrimMemory();
        }

        void RestoreFromTray()
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            RefreshStat();
            if (lblTitle != null && lblTitle.Text == "Activity Log") RefreshLog();
        }

        static void TrimMemory()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
            }
            catch { }
        }

        void OnSystemSessionEnding(object sender, SessionEndingEventArgs e)
        {
            allowClose = true;
        }

        void ApplyDarkStyles()
        {
            var cbStyle = new Style(typeof(ComboBox));
            cbStyle.Setters.Add(new Setter(Control.BackgroundProperty, Br(255, 24, 30, 42)));
            cbStyle.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            cbStyle.Setters.Add(new Setter(Control.BorderBrushProperty, Br(255, 48, 58, 80)));
            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Br(255, 22, 27, 38)));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            Resources.Add(typeof(ComboBox), cbStyle);
            Resources.Add(typeof(ComboBoxItem), itemStyle);
        }

        Button NavBtn(string t)
        {
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetValue(Border.PaddingProperty, new Thickness(12, 0, 10, 0));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var tr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, Br(255, 28, 35, 50), "bd"));
            tpl.Triggers.Add(tr);
            return new Button
            {
                Content = t,
                Height = 38,
                Margin = new Thickness(0, 2, 0, 2),
                Foreground = Br(255, 210, 220, 235),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Template = tpl
            };
        }

        Button GlassBtn(string t, double w, double h, Brush bg)
        {
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, Br(255, 56, 68, 92));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            var tr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BorderBrushProperty, Br(255, 56, 189, 248), "bd"));
            tpl.Triggers.Add(tr);
            return new Button
            {
                Content = t,
                Width = w,
                Height = h,
                Background = bg,
                Foreground = Brushes.White,
                FontWeight = FontWeights.Medium,
                Cursor = Cursors.Hand,
                Template = tpl
            };
        }

        Border Card(UIElement child, Thickness m)
        {
            return new Border
            {
                Background = Br(255, 20, 25, 36),
                BorderBrush = Br(255, 38, 47, 66),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16),
                Margin = m,
                Child = child
            };
        }

        TextBox DarkBox(string txt, double w, double h, bool multi = false)
        {
            return new TextBox
            {
                Text = txt,
                Width = w,
                Height = h,
                Background = Br(255, 15, 19, 28),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                BorderBrush = Br(255, 46, 56, 78),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                AcceptsReturn = multi,
                TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multi ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center,
                IsUndoEnabled = false,
                UndoLimit = 0
            };
        }

        void Toast(string m, bool err = false)
        {
            lblToast.Text = m;
            lblToast.ToolTip = String.IsNullOrWhiteSpace(m) ? null : m;
            lblToast.Foreground = err ? Br(255, 248, 113, 113) : Br(255, 56, 189, 248);
            lblToast.Visibility = Visibility.Visible;
            tmrToast.Stop();
            tmrToast.Start();
        }

        void RefreshAdapterList(bool logStale)
        {
            if (cmbAdap == null) return;
            var ads = new List<string> { "Все активные адаптеры" };
            ads.AddRange(Engine.GetActiveAdapters());
            _suppressAdapterSave = true;
            try
            {
                cmbAdap.SetItems(ads.ToArray());
                if (!String.IsNullOrWhiteSpace(SettingsManager.Current.SelectedAdapter))
                {
                    if (ads.Contains(SettingsManager.Current.SelectedAdapter, StringComparer.OrdinalIgnoreCase))
                        cmbAdap.SelectedItem = SettingsManager.Current.SelectedAdapter;
                    else
                    {
                        if (logStale)
                            Logger.Warn("Settings", "Сохранённый сетевой адаптер больше не доступен; выбран режим всех адаптеров", SettingsManager.Current.SelectedAdapter);
                        SettingsManager.Current.SelectedAdapter = "";
                        SettingsManager.Save();
                        cmbAdap.SelectedIndex = 0;
                    }
                }
                else
                {
                    cmbAdap.SelectedIndex = 0;
                }
            }
            finally
            {
                _suppressAdapterSave = false;
            }
        }

        async Task StartTgProxyFlowAsync()
        {
            string exePath = Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe");
            if (!File.Exists(exePath))
            {
                if (!await Engine.DownloadTgProxyAsync(new Progress<string>(m => Toast(m))))
                {
                    Toast("Не удалось проверить или скачать официальный TG WS Proxy. Проверьте доступ к GitHub.", true);
                    return;
                }
            }
            string err = null;
            bool started = await Task.Run(() => Engine.StartTgProxy(out err));
            if (started) Toast("TG Proxy запущен");
            else Toast(err, true);
            RefreshStat();
        }

        void SwitchPage(string n)
        {
            lblTitle.Text = n;
            foreach (var kv in navBtns)
            {
                kv.Value.Background = kv.Key == n ? Br(255, 24, 52, 76) : Brushes.Transparent;
                kv.Value.Foreground = kv.Key == n ? Br(255, 56, 189, 248) : Br(255, 205, 215, 230);
            }
            foreach (var kv in pages)
            {
                kv.Value.Visibility = kv.Key == n ? Visibility.Visible : Visibility.Collapsed;
            }
            if (n == "Activity Log") RefreshLog();
            else if (txtLog != null && txtLog.Text.Length > 0) txtLog.Clear();
            if (n == "Settings") RefreshAdapterList(false);
        }

        void BuildPages(Grid host)
        {
            var pOv = new StackPanel();
            var gHero = new Grid();
            gHero.Children.Add(new TextBlock { Text = "Комплексное управление обходом и сетевыми маршрутами", FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            btnMaster = GlassBtn("Start Zapret", 135, 36, Br(255, 14, 145, 210));
            btnMaster.HorizontalAlignment = HorizontalAlignment.Right;
            btnMaster.Click += async (s, ev) => await Guard(async () =>
            {
                string profile = SettingsManager.Current.SelectedProfile;
                if (String.IsNullOrWhiteSpace(profile))
                {
                    Toast("Сначала выберите профиль", true);
                    return;
                }
                bool stopped = false;
                string error = null;
                bool ok = await Task.Run(() =>
                {
                    if (Engine.IsZapretRunning())
                    {
                        Engine.StopZapret();
                        stopped = true;
                        return true;
                    }
                    return Engine.StartZapret(profile, out error);
                });
                if (stopped) Toast("Zapret и Smart Hosts остановлены");
                else if (ok) Toast("Запущен: " + profile);
                else Toast(String.IsNullOrEmpty(error) ? "Не удалось запустить Zapret" : error, true);
                await Task.Delay(100);
                RefreshStat();
            });
            gHero.Children.Add(btnMaster);
            pOv.Children.Add(Card(gHero, new Thickness(0, 0, 0, 12)));

            var ug = new UniformGrid { Columns = 2 };
            ug.Children.Add(MakeCard("Zapret DPI Engine", "Фильтрация пакетов winws2", out stZap, "Переключить", (s, ev) => btnMaster.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
            ug.Children.Add(MakeCard("Smart Hosts", "Быстрые маршруты + свои хосты", out stHosts, "Обновить IP", async (s, ev) => await Guard(async () =>
            {
                Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(m => Toast(m))));
                RefreshStat();
            })));
            ug.Children.Add(MakeCard("DNS Manager", "Быстрый выбор: 1.1.1.1 / 9.9.9.9", out stDns, "Cloudflare/Quad9", async (s, ev) => await Guard(async () =>
            {
                await Task.Run(() => Engine.SetDns("1.1.1.1", "9.9.9.9"));
                Toast("DNS обновлены (Cloudflare / Quad9)");
                RefreshStat();
            })));
            ug.Children.Add(MakeCard("Telegram Proxy", "Локальный туннель 1080", out stTg, "Запустить", async (s, ev) => await Guard(StartTgProxyFlowAsync)));
            pOv.Children.Add(ug);

            var bAutoTune = GlassBtn("⚡ Автоподбор настроек (IP + DNS + ALT)", 580, 38, Br(255, 16, 185, 129));
            bAutoTune.Margin = new Thickness(0, 12, 0, 0);
            bAutoTune.Click += async (s, ev) => await Guard(async () =>
            {
                string res = await Engine.AutoTuneAsync(new Progress<string>(m => Toast(m)));
                if (cmbProf != null) cmbProf.SelectedItem = SettingsManager.Current.SelectedProfile;
                Toast(res);
                RefreshStat();
            });
            pOv.Children.Add(bAutoTune);
            AddPage(host, "Overview", pOv);

            var pZap = new StackPanel();
            var spZ = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 10) };
            cmbProf = new DarkCombo(240, 32);
            cmbProf.SetItems(Engine.GetProfiles());
            cmbProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (cmbProf.SelectedIndex < 0) cmbProf.SelectedIndex = 0;
            cmbProf.SelectionChanged += () =>
            {
                if (cmbProf.SelectedItem != null)
                {
                    SettingsManager.Current.SelectedProfile = cmbProf.SelectedItem.ToString();
                    SettingsManager.Save();
                }
            };
            var bZS = GlassBtn("Запустить", 115, 32, Br(255, 14, 145, 210));
            bZS.Margin = new Thickness(10, 0, 0, 0);
            bZS.Click += async (s, ev) => await Guard(async () =>
            {
                string profile = cmbProf.SelectedItem;
                if (String.IsNullOrWhiteSpace(profile)) profile = SettingsManager.Current.SelectedProfile;
                if (String.IsNullOrWhiteSpace(profile))
                {
                    Toast("Сначала выберите профиль", true);
                    return;
                }
                string err = null;
                bool started = await Task.Run(() => Engine.StartZapret(profile, out err));
                if (started) Toast("Запущен: " + profile);
                else Toast(String.IsNullOrEmpty(err) ? "Не удалось запустить профиль" : err, true);
                RefreshStat();
            });
            var bZSt = GlassBtn("Остановить", 115, 32, Br(255, 140, 36, 48));
            bZSt.Margin = new Thickness(10, 0, 0, 0);
            bZSt.Click += async (s, ev) => await Guard(async () =>
            {
                await Task.Run(() => Engine.StopZapret());
                Toast("Остановлен");
                RefreshStat();
            });
            spZ.Children.Add(cmbProf);
            spZ.Children.Add(bZS);
            spZ.Children.Add(bZSt);

            var bFL = GlassBtn("Обновить списки (Twitch, Steam, AI, GitHub)", 490, 32, Br(255, 30, 37, 52));
            bFL.HorizontalAlignment = HorizontalAlignment.Left;
            bFL.Click += async (s, ev) => await Guard(async () =>
            {
                await Task.Run(() => Engine.FixLists());
                Toast("Списки обновлены");
            });

            var zIn = new StackPanel();
            zIn.Children.Add(new TextBlock { Text = "Выбор профиля (Альта)", FontSize = 15, FontWeight = FontWeights.SemiBold });
            zIn.Children.Add(spZ);
            zIn.Children.Add(bFL);
            pZap.Children.Add(Card(zIn, new Thickness(0, 0, 0, 12)));

            var cAlt = new StackPanel();
            cAlt.Children.Add(new TextBlock { Text = "Добавить свой профиль (Альт) для winws2", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            var spA = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            txtAltName = DarkBox("MyCustomAlt", 220, 30);
            var bAddA = GlassBtn("Сохранить Альт", 140, 30, Br(255, 14, 145, 210));
            bAddA.Margin = new Thickness(10, 0, 0, 0);
            bAddA.Click += (s, ev) =>
            {
                if (!string.IsNullOrWhiteSpace(txtAltName.Text) && !string.IsNullOrWhiteSpace(txtAltArgs.Text))
                {
                    try
                    {
                        Engine.SaveCustomProfile(txtAltName.Text.Trim(), txtAltArgs.Text.Trim());
                        cmbProf.SetItems(Engine.GetProfiles());
                        cmbProf.SelectedItem = txtAltName.Text.Trim();
                        Toast("Альт добавлен в список!");
                    }
                    catch (Exception ex) { Toast(ex.Message, true); }
                }
            };
            spA.Children.Add(txtAltName);
            spA.Children.Add(bAddA);
            txtAltArgs = DarkBox("--wf-tcp-out=80,443 --lua-init=@%LUA%blobs.lua --lua-init=@%LUA%zapret-lib.lua --lua-init=@%LUA%zapret-antidpi.lua --new --filter-tcp=443 --hostlist=%LISTS%list-general.txt --payload=tls_client_hello --lua-desync=multisplit:pos=1", 610, 74, true);
            cAlt.Children.Add(spA);
            cAlt.Children.Add(txtAltArgs);
            pZap.Children.Add(Card(cAlt, new Thickness(0)));
            AddPage(host, "Zapret", pZap);

            var pH = new StackPanel();
            var spH = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var bRH = GlassBtn("Проверить TLS/SNI и обновить Hosts", 250, 34, Br(255, 14, 145, 210));
            bRH.Click += async (s, ev) => await Guard(async () =>
            {
                Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(m => Toast(m))));
                RefreshStat();
            });
            var bRol = GlassBtn("Откатить Hosts и DNS", 200, 34, Br(255, 140, 36, 48));
            bRol.Margin = new Thickness(12, 0, 0, 0);
            bRol.Click += async (s, ev) =>
            {
                if (MessageBox.Show("Откатить hosts и восстановить DNS?", "Подтверждение", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    await Guard(async () =>
                    {
                        await Task.Run(() => Engine.ResetAll());
                        Toast("Откат выполнен");
                        RefreshStat();
                    });
                }
            };
            spH.Children.Add(bRH);
            spH.Children.Add(bRol);
            var hIn = new StackPanel();
            hIn.Children.Add(new TextBlock { Text = "Автоподбор быстрых IP-маршрутов", FontSize = 15, FontWeight = FontWeights.SemiBold });
            hIn.Children.Add(spH);
            pH.Children.Add(Card(hIn, new Thickness(0, 0, 0, 12)));

            var uhSp = new StackPanel();
            uhSp.Children.Add(new TextBlock { Text = "Пользовательские записи Hosts (формат: IP домен, по одной на строку)", FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            txtUserHosts = DarkBox(Engine.GetUserHosts(), 610, 130, true);
            var bSaveH = GlassBtn("Сохранить и применить свои хосты", 250, 32, Br(255, 30, 37, 52));
            bSaveH.HorizontalAlignment = HorizontalAlignment.Left;
            bSaveH.Margin = new Thickness(0, 8, 0, 0);
            bSaveH.Click += async (s, ev) => await Guard(async () =>
            {
                Engine.SaveUserHosts(txtUserHosts.Text);
                Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(m => Toast(m))));
                RefreshStat();
            });
            uhSp.Children.Add(txtUserHosts);
            uhSp.Children.Add(bSaveH);
            pH.Children.Add(Card(uhSp, new Thickness(0)));
            AddPage(host, "Smart Hosts", pH);

            var pD = new StackPanel();
            foreach (var pr in new string[][]
            {
                new string[] { "Cloudflare + Quad9 (1.1.1.1 / 9.9.9.9)", "1.1.1.1", "9.9.9.9" },
                new string[] { "Quad9 Secure (9.9.9.9 / 149.112.112.112)", "9.9.9.9", "149.112.112.112" },
                new string[] { "Google DNS (8.8.8.8 / 8.8.4.4)", "8.8.8.8", "8.8.4.4" },
                new string[] { "AdGuard DNS (94.140.14.14 / 94.140.15.15)", "94.140.14.14", "94.140.15.15" },
                new string[] { "Comss DNS (83.220.169.155 / 212.109.195.93)", "83.220.169.155", "212.109.195.93" },
                new string[] { "Yandex DNS (77.88.8.8 / 77.88.8.1)", "77.88.8.8", "77.88.8.1" }
            })
            {
                string t = pr[0], d1 = pr[1], d2 = pr[2];
                var b = GlassBtn(t, 580, 36, Br(255, 28, 35, 50));
                b.Margin = new Thickness(0, 0, 0, 8);
                b.Click += async (s, ev) => await Guard(async () =>
                {
                    await Task.Run(() => Engine.SetDns(d1, d2));
                    Toast("Применён " + t);
                    RefreshStat();
                });
                pD.Children.Add(b);
            }
            var bOffDns = GlassBtn("Отключить кастомный DNS (Авто / DHCP)", 580, 36, Br(255, 180, 50, 50));
            bOffDns.Margin = new Thickness(0, 6, 0, 0);
            bOffDns.Click += async (s, ev) => await Guard(async () =>
            {
                await Task.Run(() => Engine.ResetDnsOnly());
                Toast("DNS переключён на DHCP / Авто");
                RefreshStat();
            });
            pD.Children.Add(bOffDns);
            AddPage(host, "DNS Manager", Card(pD, new Thickness(0)));

            var pT = new StackPanel();
            txtWorker = DarkBox(SettingsManager.Current.CfWorkerDomain, 350, 32);
            var bSW = GlassBtn("Сохранить", 115, 32, Br(255, 30, 37, 52));
            bSW.Margin = new Thickness(8, 0, 0, 0);
            bSW.Click += (s, ev) =>
            {
                SettingsManager.Current.CfWorkerDomain = txtWorker.Text.Trim();
                SettingsManager.Save();
                Toast("Сохранено");
            };
            var spT = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 6) };
            spT.Children.Add(txtWorker);
            spT.Children.Add(bSW);
            var lblWorkerNote = new TextBlock
            {
                Text = "Примечание: домен сохраняется в settings.ini для совместимости; текущий бинарник TgWsProxy " + Engine.TgProxyReleaseTag + " не получает его автоматически.",
                FontSize = 11,
                Foreground = Br(255, 145, 160, 185),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            var spTgBtns = new StackPanel { Orientation = Orientation.Horizontal };
            var bSTg = GlassBtn("Запустить TG WS Proxy", 210, 36, Br(255, 14, 145, 210));
            bSTg.Click += async (s, ev) => await Guard(StartTgProxyFlowAsync);
            var bDlTg = GlassBtn("Скачать / проверить " + Engine.TgProxyReleaseTag, 240, 36, Br(255, 30, 37, 52));
            bDlTg.Margin = new Thickness(10, 0, 0, 0);
            bDlTg.Click += async (s, ev) => await Guard(async () =>
            {
                if (await Engine.DownloadTgProxyAsync(new Progress<string>(m => Toast(m))))
                    Toast("TgWsProxy " + Engine.TgProxyReleaseTag + " проверен и готов!");
                else
                    Toast("Ошибка проверки/загрузки (проверьте доступ к GitHub)", true);
            });
            spTgBtns.Children.Add(bSTg);
            spTgBtns.Children.Add(bDlTg);
            pT.Children.Add(new TextBlock { Text = "Локальный прокси Telegram (127.0.0.1:1080)", FontSize = 15, FontWeight = FontWeights.SemiBold });
            pT.Children.Add(spT);
            pT.Children.Add(lblWorkerNote);
            pT.Children.Add(spTgBtns);
            AddPage(host, "Telegram Proxy", Card(pT, new Thickness(0)));

            var pDg = new StackPanel();
            var bRD = GlassBtn("Запустить диагностику узлов", 240, 34, Br(255, 14, 145, 210));
            bRD.HorizontalAlignment = HorizontalAlignment.Left;
            txtDiag = DarkBox("", 610, 340, true);
            txtDiag.IsReadOnly = true;
            txtDiag.Margin = new Thickness(0, 10, 0, 0);
            txtDiag.FontFamily = new FontFamily("Consolas");
            bRD.Click += async (s, ev) => await Guard(async () =>
            {
                txtDiag.Clear();
                txtDiag.Text = "HTTPS-проверка YouTube, Discord, Roblox CDN, FindTheIsle, EOS и Genoma Evrima...\n\n";
                await Engine.DiagnoseServicesAsync(new Progress<string>(m => txtDiag.AppendText(m + Environment.NewLine)));
                txtDiag.ScrollToEnd();
            });
            pDg.Children.Add(bRD);
            pDg.Children.Add(txtDiag);
            AddPage(host, "Diagnostics", Card(pDg, new Thickness(0)));

            var pLg = new StackPanel();
            var spL = new StackPanel { Orientation = Orientation.Horizontal };
            cmbFilter = new DarkCombo(120, 30);
            cmbFilter.SetItems(new string[] { "ALL", "INFO", "WARN", "ERROR" });
            cmbFilter.SelectionChanged += () => RefreshLog();
            var bCL = GlassBtn("Копировать журнал", 160, 30, Br(255, 30, 37, 52));
            bCL.Margin = new Thickness(10, 0, 0, 0);
            bCL.Click += (s, ev) =>
            {
                RefreshLog();
                Clipboard.SetText(txtLog.Text);
                Toast("Скопировано");
            };
            spL.Children.Add(cmbFilter);
            spL.Children.Add(bCL);
            txtLog = DarkBox("", 610, 340, true);
            txtLog.IsReadOnly = true;
            txtLog.Margin = new Thickness(0, 10, 0, 0);
            txtLog.FontFamily = new FontFamily("Consolas");
            pLg.Children.Add(spL);
            pLg.Children.Add(txtLog);
            AddPage(host, "Activity Log", Card(pLg, new Thickness(0)));

            var pSt = new StackPanel();
            cmbAdap = new DarkCombo(320, 32) { HorizontalAlignment = HorizontalAlignment.Left };
            RefreshAdapterList(true);
            cmbAdap.SelectionChanged += () =>
            {
                if (_suppressAdapterSave) return;
                SettingsManager.Current.SelectedAdapter = cmbAdap.SelectedIndex == 0 ? "" : cmbAdap.SelectedItem.ToString();
                SettingsManager.Save();
                RefreshStat();
            };
            var bRefAdap = GlassBtn("↻", 36, 32, Br(255, 30, 37, 52));
            bRefAdap.Margin = new Thickness(8, 0, 0, 0);
            bRefAdap.ToolTip = "Обновить список сетевых адаптеров";
            bRefAdap.Click += (s, ev) =>
            {
                RefreshAdapterList(false);
                RefreshStat();
                Toast("Список адаптеров обновлён");
            };
            var spAdap = new StackPanel { Orientation = Orientation.Horizontal };
            spAdap.Children.Add(cmbAdap);
            spAdap.Children.Add(bRefAdap);
            chkAuto = new CheckBox { Content = "Автозапускать Zapret вместе с Windows (в трее)", Foreground = Brushes.White, IsChecked = Engine.IsAutostartEnabled(), Margin = new Thickness(0, 12, 0, 6) };
            chkAuto.Click += (s, ev) =>
            {
                try
                {
                    Engine.SetAutostart(chkAuto.IsChecked == true);
                    Toast("Автозапуск обновлён");
                }
                catch (Exception ex) { Toast(ex.Message, true); }
            };
            chkMin = new CheckBox { Content = "Сворачивать окно при запуске", Foreground = Brushes.White, IsChecked = SettingsManager.Current.StartMinimized, Margin = new Thickness(0, 0, 0, 12) };
            chkMin.Click += (s, ev) =>
            {
                SettingsManager.Current.StartMinimized = chkMin.IsChecked == true;
                SettingsManager.Save();
            };
            txtRepo = DarkBox(SettingsManager.Current.RepoUrl, 440, 32);
            var bSR = GlassBtn("Сохранить URL", 120, 32, Br(255, 30, 37, 52));
            bSR.Margin = new Thickness(8, 0, 0, 0);
            bSR.Click += (s, ev) =>
            {
                SettingsManager.Current.RepoUrl = txtRepo.Text.Trim();
                SettingsManager.Save();
                Toast("Сохранено");
            };
            var spR = new StackPanel { Orientation = Orientation.Horizontal };
            spR.Children.Add(txtRepo);
            spR.Children.Add(bSR);
            pSt.Children.Add(spAdap);
            pSt.Children.Add(chkAuto);
            pSt.Children.Add(chkMin);
            pSt.Children.Add(spR);
            AddPage(host, "Settings", Card(pSt, new Thickness(0)));

            var pAb = new StackPanel();
            pAb.Children.Add(new TextBlock { Text = "Smart-Zapret-Host " + Engine.AppVersion + " (Windows 11 Edition)", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Br(255, 56, 189, 248) });
            pAb.Children.Add(new TextBlock { Text = "Центр управления обходом DPI, Smart Hosts, DNS и пользовательскими профилями.", Foreground = Br(255, 175, 188, 210), Margin = new Thickness(0, 6, 0, 14) });
            var bOG = GlassBtn("Открыть репозиторий", 190, 34, Br(255, 14, 145, 210));
            bOG.HorizontalAlignment = HorizontalAlignment.Left;
            bOG.Click += (s, ev) => { try { Process.Start(SettingsManager.Current.RepoUrl); } catch { } };
            var spAb = new StackPanel { Orientation = Orientation.Horizontal };
            spAb.Children.Add(bOG);
            var bChkU = GlassBtn("Проверить обновления", 190, 34, Br(255, 30, 37, 52));
            bChkU.Margin = new Thickness(10, 0, 0, 0);
            bChkU.Click += async (s, ev) => await Guard(async () =>
            {
                Toast("Проверка обновлений...");
                string nv = await Engine.CheckUpdateAsync();
                if (!string.IsNullOrEmpty(nv)) Toast("Доступна новая версия: " + nv);
                else Toast("У вас актуальная версия (" + Engine.AppVersion + ")");
            });
            spAb.Children.Add(bChkU);
            pAb.Children.Add(spAb);
            AddPage(host, "About", Card(pAb, new Thickness(0)));

            _startupUpdateTask = Task.Run(async () =>
            {
                await Task.Delay(3000);
                if (allowClose) return;
                string nv = await Engine.CheckUpdateAsync();
                if (!string.IsNullOrEmpty(nv) && !allowClose)
                    Dispatcher.BeginInvoke((Action)delegate { if (!allowClose) Toast("Доступно обновление: " + nv + " (см. About)"); });
            });
        }

        void AddPage(Grid h, string n, UIElement e)
        {
            e.Visibility = Visibility.Collapsed;
            h.Children.Add(e);
            pages[n] = e;
        }

        Border MakeCard(string t, string d, out TextBlock st, string bt, RoutedEventHandler cl)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = t, FontSize = 14.5, FontWeight = FontWeights.SemiBold });
            st = new TextBlock { Text = "...", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 2) };
            sp.Children.Add(st);
            sp.Children.Add(new TextBlock { Text = d, FontSize = 12, Foreground = Br(255, 145, 160, 185), Margin = new Thickness(0, 0, 0, 12) });
            var b = GlassBtn(bt, 135, 32, Br(255, 30, 37, 52));
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Click += cl;
            sp.Children.Add(b);
            return Card(sp, new Thickness(0, 0, 12, 12));
        }

        async Task Guard(Func<Task> a)
        {
            if (busy) return;
            busy = true;
            try { await a(); }
            catch (Exception ex)
            {
                Toast(ex.Message.Contains("hosts") ? "Доступ к hosts закрыт антивирусом или правами!" : ex.Message, true);
            }
            finally { busy = false; }
        }

        sealed class StatusSnapshot
        {
            public bool ZapretRunning;
            public bool HostsActive;
            public bool TgRunning;
            public string DnsSummary;
        }

        void RefreshStat()
        {
            if (_statusRefreshBusy || allowClose || !IsVisible) return;
            _statusRefreshBusy = true;
            _statusRefreshTask = RefreshStatAsync();
        }

        async Task RefreshStatAsync()
        {
            try
            {
                StatusSnapshot state = await Task.Run(() => new StatusSnapshot
                {
                    ZapretRunning = Engine.IsZapretRunning(),
                    HostsActive = Engine.IsHostsActive(),
                    TgRunning = Engine.IsTgRunning(),
                    DnsSummary = Engine.GetCurrentDnsSummary()
                });
                if (allowClose) return;
                stZap.Text = state.ZapretRunning ? "● Активен (" + SettingsManager.Current.SelectedProfile + ")" : "○ Остановлен";
                stZap.Foreground = state.ZapretRunning ? Br(255, 74, 222, 128) : Br(255, 251, 191, 36);
                btnMaster.Content = state.ZapretRunning ? "Stop Zapret" : "Start Zapret";
                btnMaster.Background = state.ZapretRunning ? Br(255, 165, 38, 52) : Br(255, 14, 145, 210);
                stHosts.Text = state.HostsActive ? "● Маршруты активны" : "○ Не применены";
                stHosts.Foreground = state.HostsActive ? Br(255, 74, 222, 128) : Br(255, 145, 160, 185);
                stDns.Text = "● " + state.DnsSummary;
                stDns.Foreground = Br(255, 56, 189, 248);
                stTg.Text = state.TgRunning ? "● Работает (1080)" : "○ Выключен";
                stTg.Foreground = state.TgRunning ? Br(255, 74, 222, 128) : Br(255, 145, 160, 185);
            }
            catch (Exception ex)
            {
                Logger.Warn("UI", "Не удалось обновить состояние панели", ex.Message);
            }
            finally
            {
                _statusRefreshBusy = false;
            }
        }

        void QueueRefreshLog()
        {
            if (allowClose || !IsVisible) return;
            UIElement logPage;
            if (!pages.TryGetValue("Activity Log", out logPage) || logPage.Visibility != Visibility.Visible) return;
            if (Interlocked.Exchange(ref _logRefreshQueued, 1) != 0) return;
            Dispatcher.BeginInvoke((Action)delegate
            {
                Interlocked.Exchange(ref _logRefreshQueued, 0);
                if (!allowClose && IsVisible && logPage.Visibility == Visibility.Visible)
                    RefreshLog();
            });
        }

        void RefreshLog()
        {
            if (txtLog == null) return;
            string f = cmbFilter != null && cmbFilter.SelectedItem != null ? cmbFilter.SelectedItem.ToString() : "ALL";
            string[] lines;
            lock (Logger.Entries)
            {
                List<LogEntry> filtered = Logger.Entries.Where(x => f == "ALL" || x.Level == f).ToList();
                int skip = Math.Max(0, filtered.Count - 120);
                lines = filtered.Skip(skip).Select(x => x.ToString()).ToArray();
            }
            txtLog.Text = string.Join(Environment.NewLine, lines);
            txtLog.ScrollToEnd();
        }

        void InitTray()
        {
            var cms = new System.Windows.Forms.ContextMenuStrip { Renderer = new DarkTrayRenderer(), ShowImageMargin = false };
            cms.Items.Clear();
            cms.Items.Add("⌂  Открыть Smart-Zapret", null, (s, e) => RestoreFromTray());
            cms.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            cms.Items.Add("⚡  Запустить (" + SettingsManager.Current.SelectedProfile + ")", null, async (s, e) =>
            {
                string profile = SettingsManager.Current.SelectedProfile;
                if (String.IsNullOrWhiteSpace(profile))
                {
                    Dispatcher.BeginInvoke((Action)delegate { Toast("Сначала выберите профиль", true); });
                    return;
                }
                string err = null;
                bool started = false;
                try { started = await Task.Run(() => Engine.StartZapret(profile, out err)); }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke((Action)delegate
                {
                    if (started) Toast("Запущен: " + profile);
                    else Toast(String.IsNullOrEmpty(err) ? "Не удалось запустить профиль" : err, true);
                    RefreshStat();
                });
            });
            cms.Items.Add("■  Остановить Zapret", null, async (s, e) =>
            {
                try
                {
                    await Task.Run(() => Engine.StopZapret());
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!allowClose)
                        {
                            Toast("Zapret остановлен");
                            RefreshStat();
                        }
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke((Action)delegate { if (!allowClose) Toast(ex.Message, true); });
                }
            });
            cms.Items.Add("🌐  Обновить Smart Hosts", null, async (s, e) => await Guard(async () =>
            {
                Toast("Обновление Smart Hosts...");
                Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(_ => { })));
                RefreshStat();
            }));
            cms.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            cms.Items.Add("✕  Выход", null, async (s, e) =>
            {
                string stopError = null;
                try { await Task.Run(() => Engine.StopZapret()); }
                catch (Exception ex) { stopError = ex.Message; }
                Dispatcher.BeginInvoke((Action)delegate
                {
                    allowClose = true;
                    if (tray != null)
                    {
                        tray.Visible = false;
                        tray.Dispose();
                        tray = null;
                    }
                    if (!String.IsNullOrEmpty(stopError)) Logger.Warn("Tray", "Ошибка при остановке Zapret перед выходом", stopError);
                    Application.Current.Shutdown();
                });
            });

            System.Drawing.Icon appIcon = null;
            try { appIcon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); }
            catch { }
            if (appIcon == null) appIcon = (System.Drawing.Icon)System.Drawing.SystemIcons.Shield.Clone();

            tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = appIcon,
                Text = "Smart-Zapret-Host " + Engine.AppVersion,
                Visible = true,
                ContextMenuStrip = cms
            };
            tray.MouseClick += (s, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left) RestoreFromTray();
            };
        }
    }
}