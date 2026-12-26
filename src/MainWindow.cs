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
    sealed class MinimalWindowAutomationPeer : WindowAutomationPeer
    {
        public MinimalWindowAutomationPeer(Window owner) : base(owner) { }
        protected override List<AutomationPeer> GetChildrenCore()
        {
            return new List<AutomationPeer>();
        }
    }

    partial class MainWindow : Window
    {
        private sealed class NavEntry
        {
            public string Key;
            public Border Row;
            public SolidColorBrush BgBrush;
            public System.Windows.Shapes.Path Icon;
            public TextBlock Label;
            public int Index;
        }

        private sealed class DiagCardUi
        {
            public string Label;
            public Ellipse Dot;
            public TextBlock StatusBadge;
            public TextBlock DetailText;
        }

        private sealed class DnsRowUi
        {
            public string Title;
            public string Primary;
            public string Secondary;
            public TextBlock PingText;
        }

        private sealed class StatusSnapshot
        {
            public bool ZapretRunning;
            public bool HostsActive;
            public bool TgRunning;
            public string DnsSummary;
            public TimeSpan? Uptime;
        }

        // Shell & Navigation
        private TextBlock _lblPageTitle, _lblPageSub, _lblToast;
        private Border _toastBanner;
        private TranslateTransform _toastSlide;
        private Border _navIndicator;
        private TranslateTransform _navIndicatorMove;
        private SnowCanvas _snow;
        private Ellipse _sideStatusDot;
        private TextBlock _sideStatusText;

        // Overview (Wide Monochrome 2-Column Spec Layout)
        private Button _btnHeroToggle;
        private TextBlock _lblHeroStatus, _lblHeroSub;
        private DarkCombo _cmbHomeProf;
        private TextBlock _specZapret, _specProfile, _specUptime, _specHosts, _specDns, _specTg, _specAdapter;
        private TextBlock _actHostsBadge, _actDnsBadge, _actTgBadge, _actAutoBadge, _actBackupBadge;

        // Zapret & Lists page
        private DarkCombo _cmbProf, _cmbUserList;
        private TextBox _txtAltName, _txtAltArgs, _txtUserListContent;
        private Button _btnDelProf;

        // Hosts / DNS / TG / Diagnostics / Log / Settings
        private TextBox _txtUserHosts, _txtDns1, _txtDns2, _txtWorker, _txtRepo, _txtLogSearch;
        private Button _btnTgStop, _btnSideUpdate, _btnInstallUpdate;
        private ReleaseUpdateInfo _pendingUpdate;
        private DarkCombo _cmbAdap;
        private ToggleSwitch _swAuto, _swMin, _swSnow;
        private StackPanel _logItemsPanel;
        private readonly List<DiagCardUi> _diagCards = new List<DiagCardUi>();
        private readonly List<DnsRowUi> _dnsRows = new List<DnsRowUi>();
        private readonly Dictionary<string, NavEntry> _navEntries = new Dictionary<string, NavEntry>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private readonly Dictionary<string, Border> _logFilterPills = new Dictionary<string, Border>();

        private string _activePage = "Overview";
        private string _activeLogFilter = "ALL";
        private string _lastDiagReport = "";

        // Tray & Timers
        private System.Windows.Forms.NotifyIcon _tray;
        private System.Windows.Forms.ContextMenuStrip _trayMenu;
        private DispatcherTimer _tmrToast, _tmrStat;
        private bool _busy, _allowClose, _statusRefreshBusy, _suppressAdapterSave, _suppressProfileSync;
        private Task _statusRefreshTask, _showEventTask, _startupUpdateTask;
        private int _logRefreshQueued;
        private EventWaitHandle _showEv;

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
                Loaded += async delegate
                {
                    if (startMinimized) HideToTray();
                    if (autoStartZapret)
                    {
                        string profile = String.IsNullOrEmpty(SettingsManager.Current.SelectedProfile)
                            ? "The Isle Evrima (Sferum + MultiSplit)"
                            : SettingsManager.Current.SelectedProfile;
                        string error = null;
                        bool started = await Task.Run(delegate { return Engine.StartZapret(profile, out error); });
                        if (!_allowClose)
                        {
                            if (!started) Toast(error, true);
                            RefreshStat();
                        }
                    }
                };
            }

            bool evCreated;
            _showEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\SmartZapretHost_ShowEvent", out evCreated);
            _showEventTask = Task.Run(delegate
            {
                while (!_allowClose && _showEv != null && _showEv.WaitOne())
                {
                    if (_allowClose) break;
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!_allowClose) RestoreFromTray();
                    });
                }
            });

            Title = "Smart-Zapret-Host";
            Width = 1160;
            Height = 720;
            MinWidth = 960;
            MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            Background = UiTheme.BgBase;
            Foreground = UiTheme.TextPrimary;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            Win11Glass.AttachChrome(this);
            SourceInitialized += delegate
            {
                Win11Glass.ApplyDwm(this, UiTheme.BorderSubtleColor);
            };

            Resources.Add(typeof(ScrollBar), UiFactory.CreateDarkScrollBarStyle());

            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    HideToTray();
                }
                else if (_tray != null) _tray.Visible = false;
            };

            SystemEvents.SessionEnding += OnSystemSessionEnding;
            SystemEvents.SessionEnded += OnSystemSessionEnded;
            Closed += delegate
            {
                _allowClose = true;
                SystemEvents.SessionEnding -= OnSystemSessionEnding;
                SystemEvents.SessionEnded -= OnSystemSessionEnded;
                Logger.OnNewEntry -= OnLoggerNewEntry;
                if (_snow != null) _snow.Pause();
                if (_tmrToast != null) _tmrToast.Stop();
                if (_tmrStat != null) _tmrStat.Stop();
                if (_showEv != null)
                {
                    try { _showEv.Set(); } catch { }
                    try { _showEv.Dispose(); } catch { }
                    _showEv = null;
                }
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                    _tray = null;
                }
            };

            BuildShell();
            InitTray();
            Logger.OnNewEntry += OnLoggerNewEntry;

            _tmrToast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _tmrToast.Tick += delegate { HideToast(); _tmrToast.Stop(); };

            _tmrStat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _tmrStat.Tick += delegate { RefreshStat(); };
            _tmrStat.Start();

            SwitchPage("Overview", false);
            RefreshStat();

            Loaded += delegate
            {
                if (_snow != null) _snow.SetEnabled(SettingsManager.Current.SnowEnabled && IsVisible);
            };
        }

        private void BuildShell()
        {
            Grid windowLayers = new Grid { Background = UiTheme.BgBase };

            Border outerFrame = new Border
            {
                Background = UiTheme.BgBase,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1)
            };

            Grid mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(244) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // === LEFT SIDEBAR ===
            Border sidebar = new Border
            {
                Background = UiTheme.BgSidebar,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(16, 20, 16, 18)
            };
            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Minimal Monochrome Brand Header
            Grid brandBar = new Grid { Background = Brushes.Transparent, Margin = new Thickness(4, 2, 4, 24) };
            brandBar.MouseLeftButtonDown += OnHeaderDrag;
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(9),
                Background = UiTheme.PureWhite,
                Margin = new Thickness(0, 0, 12, 0),
                Child = Icons.Make(Icons.Shield, 17, UiTheme.PureBlack, 2.1)
            };
            StackPanel brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock
            {
                Text = "Smart Zapret",
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.PureWhite
            });
            brandText.Children.Add(new TextBlock
            {
                Text = Engine.AppVersion + " · Desktop",
                FontSize = 11,
                Foreground = UiTheme.TextMuted
            });
            brandRow.Children.Add(logoBox);
            brandRow.Children.Add(brandText);
            brandBar.Children.Add(brandRow);
            Grid.SetRow(brandBar, 0);
            sideGrid.Children.Add(brandBar);

            // Navigation items + crisp gliding white bar
            Grid navHost = new Grid();
            _navIndicatorMove = new TranslateTransform(0, 0);
            _navIndicator = new Border
            {
                Width = 2.5,
                Height = 18,
                CornerRadius = new CornerRadius(2),
                Background = UiTheme.PureWhite,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 11, 0, 0),
                RenderTransform = _navIndicatorMove
            };
            StackPanel navList = new StackPanel();
            string[][] navItems = new string[][]
            {
                new string[] { "Overview", "Обзор", Icons.Home },
                new string[] { "Zapret", "Профили и списки", Icons.Bolt },
                new string[] { "Smart Hosts", "Smart Hosts", Icons.Globe },
                new string[] { "DNS Manager", "DNS Серверы", Icons.Compass },
                new string[] { "Telegram Proxy", "Telegram Proxy", Icons.Send },
                new string[] { "Diagnostics", "Диагностика", Icons.Activity },
                new string[] { "Activity Log", "Журнал событий", Icons.List },
                new string[] { "Settings", "Настройки", Icons.Settings },
                new string[] { "About", "О приложении", Icons.Info }
            };
            for (int i = 0; i < navItems.Length; i++)
            {
                NavEntry entry = CreateNavEntry(navItems[i][0], navItems[i][1], navItems[i][2], i);
                _navEntries[entry.Key] = entry;
                navList.Children.Add(entry.Row);
            }
            navHost.Children.Add(navList);
            navHost.Children.Add(_navIndicator);
            Grid.SetRow(navHost, 1);
            sideGrid.Children.Add(navHost);

            // Sidebar footer: optional 1-click Update button + live status pill
            StackPanel sideBottom = new StackPanel();
            _btnSideUpdate = UiFactory.PrimaryButton("Обновить", 0, 34, Icons.Refresh);
            _btnSideUpdate.Margin = new Thickness(0, 0, 0, 8);
            _btnSideUpdate.Visibility = Visibility.Collapsed;
            _btnSideUpdate.Click += async delegate { await InstallUpdateFlowAsync(); };
            sideBottom.Children.Add(_btnSideUpdate);

            Border sideFooter = new Border
            {
                Background = UiTheme.BgSurface,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Cursor = Cursors.Hand
            };
            StackPanel sfSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _sideStatusDot = new Ellipse { Width = 7, Height = 7, Fill = UiTheme.TextMuted, Margin = new Thickness(0, 0, 9, 0) };
            _sideStatusText = new TextBlock { Text = "Остановлен", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary };
            sfSp.Children.Add(_sideStatusDot);
            sfSp.Children.Add(_sideStatusText);
            sideFooter.Child = sfSp;
            sideFooter.MouseLeftButtonUp += delegate { SwitchPage("Overview", true); };
            sideBottom.Children.Add(sideFooter);
            Grid.SetRow(sideBottom, 2);
            sideGrid.Children.Add(sideBottom);

            sidebar.Child = sideGrid;
            Grid.SetColumn(sidebar, 0);
            mainGrid.Children.Add(sidebar);

            // === RIGHT CONTENT AREA ===
            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(68) });
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Wide Clean Top Bar
            Border topBarBorder = new Border
            {
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(32, 0, 22, 0),
                Background = Brushes.Transparent
            };
            topBarBorder.MouseLeftButtonDown += OnHeaderDrag;
            Grid topBar = new Grid();

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            _lblPageTitle = new TextBlock { Text = "Обзор", FontSize = 21, FontWeight = FontWeights.Bold, Foreground = UiTheme.PureWhite };
            _lblPageSub = new TextBlock { Text = "Состояние обхода, маршрутов и сетевых параметров", FontSize = 12, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 1, 0, 0) };
            titleStack.Children.Add(_lblPageTitle);
            titleStack.Children.Add(_lblPageSub);
            topBar.Children.Add(titleStack);

            StackPanel winBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button btnMin = CreateWindowBtn("—");
            btnMin.ToolTip = "Свернуть";
            btnMin.Click += delegate { WindowState = WindowState.Minimized; };
            Button btnMax = CreateWindowBtn("□");
            btnMax.ToolTip = "Развернуть / восстановить";
            btnMax.Margin = new Thickness(4, 0, 0, 0);
            btnMax.Click += delegate
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
            Button btnClose = CreateWindowBtn("✕");
            btnClose.ToolTip = "Свернуть в системный трей";
            btnClose.Margin = new Thickness(4, 0, 0, 0);
            btnClose.Click += delegate { HideToTray(); };
            winBtns.Children.Add(btnMin);
            winBtns.Children.Add(btnMax);
            winBtns.Children.Add(btnClose);
            topBar.Children.Add(winBtns);
            topBarBorder.Child = topBar;

            Grid.SetRow(topBarBorder, 0);
            rightArea.Children.Add(topBarBorder);

            // Page Host inside ScrollViewer
            Grid pageHost = new Grid { Margin = new Thickness(32, 24, 32, 28) };
            BuildPages(pageHost);
            ScrollViewer pageScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = pageHost
            };
            Grid.SetRow(pageScroll, 1);
            rightArea.Children.Add(pageScroll);

            Grid.SetColumn(rightArea, 1);
            mainGrid.Children.Add(rightArea);

            outerFrame.Child = mainGrid;
            windowLayers.Children.Add(outerFrame);

            // === SNOWFLAKES OVERLAY ===
            _snow = new SnowCanvas();
            windowLayers.Children.Add(_snow);

            // === FLOATING MONOCHROME TOAST ===
            _toastSlide = new TranslateTransform(0, 18);
            _lblToast = new TextBlock
            {
                Foreground = UiTheme.PureWhite,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 440
            };
            _toastBanner = new Border
            {
                Background = UiTheme.Brush(248, 15, 15, 19),
                BorderBrush = UiTheme.BorderActive,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 10, 16, 10),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 26, 22),
                Visibility = Visibility.Collapsed,
                Opacity = 0,
                RenderTransform = _toastSlide,
                Child = _lblToast
            };
            _toastBanner.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 6, Opacity = 0.75 };
            windowLayers.Children.Add(_toastBanner);

            Content = windowLayers;
        }

        private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                return;
            }
            try { DragMove(); } catch { }
        }

        private Button CreateWindowBtn(string symbol)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger tr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.BgSurfaceHover, "bd"));
            tpl.Triggers.Add(tr);

            return new Button
            {
                Content = symbol,
                Width = 34,
                Height = 30,
                FontSize = 12,
                Foreground = UiTheme.TextSecondary,
                Cursor = Cursors.Hand,
                Template = tpl
            };
        }

        private NavEntry CreateNavEntry(string key, string title, string iconData, int index)
        {
            System.Windows.Shapes.Path ic = Icons.Make(iconData, 15.5, UiTheme.TextSecondary, 1.7);
            ic.Margin = new Thickness(0, 0, 12, 0);

            TextBlock lbl = new TextBlock
            {
                Text = title,
                FontSize = 13.5,
                Foreground = UiTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(ic);
            sp.Children.Add(lbl);

            SolidColorBrush bg = new SolidColorBrush(Colors.Transparent);
            Border row = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(14, 0, 10, 0),
                Margin = new Thickness(5, 2, 0, 2),
                Background = bg,
                Cursor = Cursors.Hand,
                Child = sp
            };

            NavEntry entry = new NavEntry { Key = key, Row = row, BgBrush = bg, Icon = ic, Label = lbl, Index = index };
            row.MouseEnter += delegate
            {
                if (_activePage != key)
                {
                    UiFactory.AnimateColor(bg, UiTheme.BgSurfaceColor, 140);
                    lbl.Foreground = UiTheme.PureWhite;
                    ic.Stroke = UiTheme.PureWhite;
                }
            };
            row.MouseLeave += delegate
            {
                if (_activePage != key)
                {
                    UiFactory.AnimateColor(bg, Colors.Transparent, 140);
                    lbl.Foreground = UiTheme.TextSecondary;
                    ic.Stroke = UiTheme.TextSecondary;
                }
            };
            row.MouseLeftButtonUp += delegate { SwitchPage(key, true); };
            return entry;
        }

        private void SwitchPage(string key, bool animate)
        {
            _activePage = key;
            NavEntry target;
            if (_navEntries.TryGetValue(key, out target))
            {
                _lblPageTitle.Text = target.Label.Text;
                _lblPageSub.Text = GetPageSubtitle(key);

                double targetY = target.Index * 44.0;
                if (animate)
                {
                    DoubleAnimation move = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(220));
                    move.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                    _navIndicatorMove.BeginAnimation(TranslateTransform.YProperty, move);
                }
                else
                {
                    _navIndicatorMove.BeginAnimation(TranslateTransform.YProperty, null);
                    _navIndicatorMove.Y = targetY;
                }
            }

            foreach (KeyValuePair<string, NavEntry> kv in _navEntries)
            {
                bool active = (kv.Key == key);
                UiFactory.AnimateColor(kv.Value.BgBrush, active ? UiTheme.SoftHighlightBgColor : Colors.Transparent, animate ? 160 : 0);
                kv.Value.Label.Foreground = active ? UiTheme.PureWhite : UiTheme.TextSecondary;
                kv.Value.Label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                kv.Value.Icon.Stroke = active ? UiTheme.PureWhite : UiTheme.TextSecondary;
            }

            foreach (KeyValuePair<string, UIElement> kv in _pages)
            {
                bool active = (kv.Key == key);
                kv.Value.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                if (active && animate) UiFactory.AnimatePageEnter(kv.Value);
            }

            if (key == "Activity Log") RefreshLog();
            if (key == "Settings") RefreshAdapterList(false);
        }

        private static string GetPageSubtitle(string key)
        {
            if (key == "Overview") return "Состояние обхода, маршрутов и быстрые действия";
            if (key == "Zapret") return "Профили winws2 и пользовательские списки доменов";
            if (key == "Smart Hosts") return "Подбор быстрых IP через TLS/SNI и управление системным hosts";
            if (key == "DNS Manager") return "Замер UDP-задержки и переключение DNS-серверов";
            if (key == "Telegram Proxy") return "Локальный WebSocket-прокси 127.0.0.1:1080 с проверкой SHA-256";
            if (key == "Diagnostics") return "Проверка доступности ключевых сервисов и API";
            if (key == "Activity Log") return "Журнал событий клиента с фильтрацией и поиском";
            if (key == "Settings") return "Снегопад, сетевые адаптеры и параметры запуска";
            return "Информация о клиенте и проверка обновлений";
        }

        private void BuildPages(Grid host)
        {
            BuildOverviewPage(host);
            BuildZapretPage(host);
            BuildHostsPage(host);
            BuildDnsPage(host);
            BuildTelegramPage(host);
            BuildDiagnosticsPage(host);
            BuildLogPage(host);
            BuildSettingsPage(host);
            BuildAboutPage(host);

            _startupUpdateTask = Task.Run(async delegate
            {
                await Task.Delay(3500);
                if (_allowClose) return;
                ReleaseUpdateInfo rel = await Engine.GetLatestReleaseAsync();
                if (rel != null && !_allowClose)
                {
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        if (!_allowClose)
                        {
                            ShowAvailableUpdate(rel);
                            Toast("Доступно обновление: " + rel.TagName + " — нажмите «Обновить»");
                        }
                    });
                }
            });
        }

        private void AddPage(Grid host, string key, UIElement page)
        {
            page.Visibility = Visibility.Collapsed;
            host.Children.Add(page);
            _pages[key] = page;
        }

        // ============================================================
        // ACTIONS, STATE SYNC & TRAY
        // ============================================================
        private void SelectProfileGlobal(string profile)
        {
            if (String.IsNullOrWhiteSpace(profile)) return;
            SettingsManager.Current.SelectedProfile = profile;
            SettingsManager.Save();
            _suppressProfileSync = true;
            try
            {
                if (_cmbHomeProf != null) _cmbHomeProf.SelectedItem = profile;
                if (_cmbProf != null) _cmbProf.SelectedItem = profile;
            }
            finally { _suppressProfileSync = false; }
            UpdateDeleteProfileButton();
            RefreshStat();
        }

        private void SyncProfileCombos(string[] items, string selected)
        {
            _suppressProfileSync = true;
            try
            {
                if (_cmbHomeProf != null) { _cmbHomeProf.SetItems(items); _cmbHomeProf.SelectedItem = selected; }
                if (_cmbProf != null) { _cmbProf.SetItems(items); _cmbProf.SelectedItem = selected; }
                SettingsManager.Current.SelectedProfile = selected;
                SettingsManager.Save();
            }
            finally { _suppressProfileSync = false; }
            UpdateDeleteProfileButton();
        }

        private async Task ToggleZapretFlowAsync()
        {
            await Guard(async delegate
            {
                string profile = SettingsManager.Current.SelectedProfile;
                if (String.IsNullOrWhiteSpace(profile)) { Toast("Сначала выберите профиль", true); return; }
                bool stopped = false;
                string error = null;
                bool ok = await Task.Run(delegate
                {
                    if (Engine.IsZapretRunning()) { Engine.StopZapret(); stopped = true; return true; }
                    return Engine.StartZapret(profile, out error);
                });
                if (stopped) Toast("Zapret и Smart Hosts остановлены");
                else if (ok) Toast("Запущен: " + profile);
                else Toast(String.IsNullOrEmpty(error) ? "Не удалось запустить Zapret" : error, true);
                await Task.Delay(120);
                RefreshStat();
            });
        }

        private async Task ToggleTgProxyFlowAsync()
        {
            bool running = await Task.Run(delegate { return Engine.IsTgRunning(); });
            if (running)
            {
                await Task.Run(delegate { Engine.StopTgProxy(); });
                Toast("TG Proxy остановлен");
                RefreshStat();
            }
            else await StartTgProxyFlowAsync();
        }

        private async Task StartTgProxyFlowAsync()
        {
            string exePath = System.IO.Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe");
            if (!File.Exists(exePath))
            {
                if (!await Engine.DownloadTgProxyAsync(new Progress<string>(delegate(string m) { Toast(m); })))
                {
                    Toast("Не удалось проверить или скачать официальный TG WS Proxy. Проверьте доступ к GitHub.", true);
                    return;
                }
            }
            string err = null;
            bool started = await Task.Run(delegate { return Engine.StartTgProxy(out err); });
            if (started) Toast("TG Proxy запущен (127.0.0.1:1080)");
            else Toast(err, true);
            RefreshStat();
        }

        private async Task Guard(Func<Task> action)
        {
            if (_busy) return;
            _busy = true;
            try { await action(); }
            catch (Exception ex)
            {
                Toast(ex.Message.IndexOf("hosts", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "Доступ к hosts закрыт антивирусом или правами!"
                    : ex.Message, true);
            }
            finally { _busy = false; }
        }

        private void Toast(string message, bool isError = false)
        {
            if (String.IsNullOrWhiteSpace(message)) return;
            _lblToast.Text = message;
            _toastBanner.BorderBrush = isError ? UiTheme.PureWhite : UiTheme.BorderActive;
            _toastBanner.Visibility = Visibility.Visible;

            DoubleAnimation fade = new DoubleAnimation(1, TimeSpan.FromMilliseconds(200));
            DoubleAnimation slide = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _toastBanner.BeginAnimation(UIElement.OpacityProperty, fade);
            _toastSlide.BeginAnimation(TranslateTransform.YProperty, slide);

            _tmrToast.Stop();
            _tmrToast.Start();
        }

        private void HideToast()
        {
            DoubleAnimation fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
            fade.Completed += delegate
            {
                if (_toastBanner.Opacity < 0.05) _toastBanner.Visibility = Visibility.Collapsed;
            };
            _toastBanner.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void RefreshAdapterList(bool logStale)
        {
            if (_cmbAdap == null) return;
            List<string> ads = new List<string> { "Все активные адаптеры" };
            ads.AddRange(Engine.GetActiveAdapters());
            _suppressAdapterSave = true;
            try
            {
                _cmbAdap.SetItems(ads.ToArray());
                if (!String.IsNullOrWhiteSpace(SettingsManager.Current.SelectedAdapter))
                {
                    if (ads.Contains(SettingsManager.Current.SelectedAdapter, StringComparer.OrdinalIgnoreCase))
                        _cmbAdap.SelectedItem = SettingsManager.Current.SelectedAdapter;
                    else
                    {
                        if (logStale)
                            Logger.Warn("Settings", "Сохранённый сетевой адаптер больше не доступен; выбран режим всех адаптеров", SettingsManager.Current.SelectedAdapter);
                        SettingsManager.Current.SelectedAdapter = "";
                        SettingsManager.Save();
                        _cmbAdap.SelectedIndex = 0;
                    }
                }
                else _cmbAdap.SelectedIndex = 0;
            }
            finally { _suppressAdapterSave = false; }
        }

        private void RefreshStat()
        {
            if (_statusRefreshBusy || _allowClose || !IsVisible) return;
            _statusRefreshBusy = true;
            _statusRefreshTask = RefreshStatAsync();
        }

        private async Task RefreshStatAsync()
        {
            try
            {
                StatusSnapshot st = await Task.Run(delegate
                {
                    return new StatusSnapshot
                    {
                        ZapretRunning = Engine.IsZapretRunning(),
                        HostsActive = Engine.IsHostsActive(),
                        TgRunning = Engine.IsTgRunning(),
                        DnsSummary = Engine.GetCurrentDnsSummary(),
                        Uptime = Engine.GetZapretUptime()
                    };
                });
                if (_allowClose) return;

                string prof = SettingsManager.Current.SelectedProfile;
                string adapter = String.IsNullOrWhiteSpace(SettingsManager.Current.SelectedAdapter)
                    ? "Все активные"
                    : SettingsManager.Current.SelectedAdapter;

                if (st.ZapretRunning)
                {
                    _lblHeroStatus.Text = "Защита активна";
                    _lblHeroSub.Text = "Движок winws2 работает в фоне · " + prof;
                    _btnHeroToggle.Background = UiTheme.BgSurfaceHover;
                    _btnHeroToggle.BorderBrush = UiTheme.BorderActive;
                    _btnHeroToggle.Foreground = UiTheme.PureWhite;
                    _btnHeroToggle.Content = "Остановить";
                    _sideStatusDot.Fill = UiTheme.PureWhite;
                    _sideStatusText.Text = "Защита активна";
                    _sideStatusText.Foreground = UiTheme.PureWhite;
                    Win11Glass.UpdateBorderColor(this, UiTheme.BorderActiveColor);
                }
                else
                {
                    _lblHeroStatus.Text = "Защита отключена";
                    _lblHeroSub.Text = "Выберите профиль и нажмите «Запустить» для активации winws2";
                    _btnHeroToggle.Background = UiTheme.PureWhite;
                    _btnHeroToggle.BorderBrush = UiTheme.PureWhite;
                    _btnHeroToggle.Foreground = UiTheme.PureBlack;
                    _btnHeroToggle.Content = "Запустить";
                    _sideStatusDot.Fill = UiTheme.TextMuted;
                    _sideStatusText.Text = "Остановлен";
                    _sideStatusText.Foreground = UiTheme.TextSecondary;
                    Win11Glass.UpdateBorderColor(this, UiTheme.BorderSubtleColor);
                }

                _specZapret.Text = st.ZapretRunning ? "Активен" : "Остановлен";
                _specZapret.Foreground = st.ZapretRunning ? UiTheme.PureWhite : UiTheme.TextSecondary;
                _specProfile.Text = prof;
                _specUptime.Text = st.Uptime.HasValue ? String.Format("{0:hh\\:mm\\:ss}", st.Uptime.Value) : "—";
                _specHosts.Text = st.HostsActive ? "Применены" : "Отключены";
                _specHosts.Foreground = st.HostsActive ? UiTheme.PureWhite : UiTheme.TextSecondary;
                _specDns.Text = st.DnsSummary;
                _specTg.Text = st.TgRunning ? "Работает (1080)" : "Выключен";
                _specTg.Foreground = st.TgRunning ? UiTheme.PureWhite : UiTheme.TextSecondary;
                _specAdapter.Text = adapter;

                _actTgBadge.Text = st.TgRunning ? "Остановить" : "Запустить";
                if (_btnTgStop != null) _btnTgStop.IsEnabled = st.TgRunning;
            }
            catch (Exception ex)
            {
                Logger.Warn("UI", "Не удалось обновить состояние панели", ex.Message);
            }
            finally { _statusRefreshBusy = false; }
        }

        private void OnLoggerNewEntry(LogEntry entry) { QueueRefreshLog(); }

        private void QueueRefreshLog()
        {
            if (_allowClose || !IsVisible) return;
            UIElement logPage;
            if (!_pages.TryGetValue("Activity Log", out logPage) || logPage.Visibility != Visibility.Visible) return;
            if (Interlocked.Exchange(ref _logRefreshQueued, 1) != 0) return;
            Dispatcher.BeginInvoke((Action)delegate
            {
                Interlocked.Exchange(ref _logRefreshQueued, 0);
                if (!_allowClose && IsVisible && logPage.Visibility == Visibility.Visible) RefreshLog();
            });
        }

        private void RefreshLog()
        {
            if (_logItemsPanel == null) return;
            string query = _txtLogSearch != null ? (_txtLogSearch.Text ?? "").Trim() : "";
            LogEntry[] items;
            lock (Logger.Entries)
            {
                List<LogEntry> filtered = Logger.Entries.Where(delegate(LogEntry x)
                {
                    if (_activeLogFilter != "ALL" && x.Level != _activeLogFilter) return false;
                    if (query.Length > 0 && x.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return false;
                    return true;
                }).ToList();
                int skip = Math.Max(0, filtered.Count - 100);
                items = filtered.Skip(skip).Reverse().ToArray();
            }

            _logItemsPanel.Children.Clear();
            if (items.Length == 0)
            {
                _logItemsPanel.Children.Add(new TextBlock
                {
                    Text = "Записей по текущему фильтру нет",
                    Foreground = UiTheme.TextMuted,
                    FontSize = 12.5,
                    Margin = new Thickness(8, 12, 8, 12)
                });
                return;
            }

            foreach (LogEntry e in items)
            {
                bool isErr = e.Level == "ERROR";
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                TextBlock ts = new TextBlock
                {
                    Text = e.Timestamp.ToString("HH:mm:ss"),
                    FontSize = 11.5,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = UiTheme.TextMuted,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                Border lvlTag = new Border
                {
                    Background = isErr ? UiTheme.PureWhite : UiTheme.BgBase,
                    BorderBrush = isErr ? UiTheme.PureWhite : UiTheme.BorderBright,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = e.Level,
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        Foreground = isErr ? UiTheme.PureBlack : UiTheme.TextSecondary
                    }
                };

                StackPanel msgSp = new StackPanel();
                msgSp.Children.Add(new TextBlock
                {
                    Text = "[" + e.Operation + "] " + e.Message,
                    FontSize = 12.5,
                    Foreground = UiTheme.TextPrimary,
                    TextWrapping = TextWrapping.Wrap
                });
                if (!String.IsNullOrEmpty(e.Details))
                {
                    msgSp.Children.Add(new TextBlock
                    {
                        Text = e.Details,
                        FontSize = 11.5,
                        Foreground = UiTheme.TextMuted,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                }

                Grid.SetColumn(ts, 0);
                Grid.SetColumn(lvlTag, 1);
                Grid.SetColumn(msgSp, 2);
                row.Children.Add(ts);
                row.Children.Add(lvlTag);
                row.Children.Add(msgSp);

                _logItemsPanel.Children.Add(new Border
                {
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(8, 9, 8, 9),
                    Child = row
                });
            }
        }

    }
}