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

    class MainWindow : Window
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
            Closed += delegate
            {
                _allowClose = true;
                SystemEvents.SessionEnding -= OnSystemSessionEnding;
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
        // 1. OVERVIEW PAGE (Wide Monochrome 2-Column Spec Sheet)
        // ============================================================
        private void BuildOverviewPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Top Control Strip (Clean Monochrome Header)
            Grid heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            _lblHeroStatus = new TextBlock { Text = "Защита отключена", FontSize = 22, FontWeight = FontWeights.Bold, Foreground = UiTheme.PureWhite };
            _lblHeroSub = new TextBlock { Text = "Выберите профиль и нажмите «Запустить» для активации winws2", FontSize = 13, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            heroLeft.Children.Add(_lblHeroStatus);
            heroLeft.Children.Add(_lblHeroSub);
            Grid.SetColumn(heroLeft, 0);

            StackPanel heroControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _cmbHomeProf = new DarkCombo(260, 38);
            _cmbHomeProf.SetItems(Engine.GetProfiles());
            _cmbHomeProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbHomeProf.SelectedIndex < 0) _cmbHomeProf.SelectedIndex = 0;
            _cmbHomeProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbHomeProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbHomeProf.SelectedItem);
            };

            _btnHeroToggle = UiFactory.PrimaryButton("Запустить", 148, 38, Icons.Power);
            _btnHeroToggle.Margin = new Thickness(12, 0, 0, 0);
            _btnHeroToggle.Click += async delegate { await ToggleZapretFlowAsync(); };

            heroControls.Children.Add(_cmbHomeProf);
            heroControls.Children.Add(_btnHeroToggle);
            Grid.SetColumn(heroControls, 1);

            heroGrid.Children.Add(heroLeft);
            heroGrid.Children.Add(heroControls);
            page.Children.Add(UiFactory.Surface(heroGrid, new Thickness(0, 0, 0, 26), 22));

            // Two Wide Open Columns (just like the reference system spec layout)
            Grid cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            // Left Column: System State Specs + AutoTune card at bottom-left
            StackPanel leftCol = new StackPanel();
            leftCol.Children.Add(MakeSectionHeader(Icons.Cpu, "Состояние системы"));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Power, "Статус Zapret", out _specZapret));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Bolt, "Активный профиль", out _specProfile));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Clock, "Время работы", out _specUptime));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Globe, "Smart Hosts", out _specHosts));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Compass, "Текущий DNS", out _specDns));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Send, "Telegram Proxy", out _specTg));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Sliders, "Сетевой адаптер", out _specAdapter));

            Border autoTuneRow = UiFactory.InteractiveActionRow(
                Icons.Activity,
                "Автоподбор настроек (AutoTune)",
                "Проверка конфликтов, списков, DNS, Hosts и сервисов",
                async delegate
                {
                    await Guard(async delegate
                    {
                        string res = await Engine.AutoTuneAsync(new Progress<string>(delegate(string m) { Toast(m); }));
                        Toast(res);
                        RefreshStat();
                    });
                },
                out _actAutoBadge);
            leftCol.Children.Add(UiFactory.Surface(autoTuneRow, new Thickness(0, 24, 0, 0), 6));
            Grid.SetColumn(leftCol, 0);

            // Subtle vertical hairline divider
            Border divider = new Border
            {
                Width = 1,
                Background = UiTheme.BorderSubtle,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
            Grid.SetColumn(divider, 1);

            // Right Column: Quick Monochrome Actions
            StackPanel rightCol = new StackPanel();
            rightCol.Children.Add(MakeSectionHeader(Icons.Sliders, "Быстрые действия"));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Globe,
                "Обновить Smart Hosts",
                "Проверка TLS/SNI и подбор быстрых IP-узлов",
                async delegate
                {
                    await Guard(async delegate
                    {
                        Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                        RefreshStat();
                    });
                },
                out _actHostsBadge));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Compass,
                "Назначить Cloudflare / Quad9",
                "Быстро применить DNS 1.1.1.1 / 9.9.9.9",
                async delegate
                {
                    await Guard(async delegate
                    {
                        await Task.Run(delegate { Engine.SetDns("1.1.1.1", "9.9.9.9"); });
                        Toast("DNS применены (1.1.1.1 / 9.9.9.9)");
                        RefreshStat();
                    });
                },
                out _actDnsBadge));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Send,
                "Telegram WebSocket Proxy",
                "Запустить или остановить локальный туннель 1080",
                async delegate { await Guard(ToggleTgProxyFlowAsync); },
                out _actTgBadge));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Folder,
                "Резервные копии Hosts",
                "Открыть папку data\\backups\\hosts",
                delegate
                {
                    try { Process.Start("explorer.exe", Engine.GetHostsBackupDirectory()); }
                    catch (Exception ex) { Toast(ex.Message, true); }
                },
                out _actBackupBadge));

            _actHostsBadge.Text = "TLS/SNI";
            _actDnsBadge.Text = "1.1.1.1";
            _actTgBadge.Text = "Выкл";
            _actAutoBadge.Text = "Запуск";
            _actBackupBadge.Text = "Открыть";

            Grid.SetColumn(rightCol, 2);

            cols.Children.Add(leftCol);
            cols.Children.Add(divider);
            cols.Children.Add(rightCol);
            page.Children.Add(cols);

            AddPage(host, "Overview", page);
        }

        private UIElement MakeSectionHeader(string iconData, string title)
        {
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 14)
            };
            System.Windows.Shapes.Path ic = Icons.Make(iconData, 16, UiTheme.PureWhite, 1.8);
            ic.Margin = new Thickness(0, 0, 10, 0);
            ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic);
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.PureWhite,
                VerticalAlignment = VerticalAlignment.Center
            });
            return sp;
        }

        // ============================================================
        // 2. ZAPRET & ALTS PAGE
        // ============================================================
        private void BuildZapretPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel pCtrl = new StackPanel();
            pCtrl.Children.Add(new TextBlock { Text = "Выбор и запуск профиля (winws2)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            StackPanel row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 12) };
            _cmbProf = new DarkCombo(320, 36);
            _cmbProf.SetItems(Engine.GetProfiles());
            _cmbProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbProf.SelectedIndex < 0) _cmbProf.SelectedIndex = 0;
            _cmbProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbProf.SelectedItem);
            };

            Button bStart = UiFactory.PrimaryButton("Запустить", 126, 36, Icons.Bolt);
            bStart.Margin = new Thickness(10, 0, 0, 0);
            bStart.Click += async delegate
            {
                await Guard(async delegate
                {
                    string profile = _cmbProf.SelectedItem ?? SettingsManager.Current.SelectedProfile;
                    string err = null;
                    bool ok = await Task.Run(delegate { return Engine.StartZapret(profile, out err); });
                    if (ok) Toast("Запущен профиль: " + profile);
                    else Toast(String.IsNullOrEmpty(err) ? "Не удалось запустить профиль" : err, true);
                    RefreshStat();
                });
            };

            Button bStop = UiFactory.SecondaryButton("Остановить", 120, 36);
            bStop.Margin = new Thickness(8, 0, 0, 0);
            bStop.Click += async delegate
            {
                await Guard(async delegate
                {
                    await Task.Run(delegate { Engine.StopZapret(); });
                    Toast("Zapret остановлен");
                    RefreshStat();
                });
            };

            _btnDelProf = UiFactory.SecondaryButton("Удалить", 106, 36, Icons.Trash);
            _btnDelProf.Margin = new Thickness(8, 0, 0, 0);
            _btnDelProf.Click += delegate
            {
                string prof = _cmbProf.SelectedItem;
                if (!Engine.IsCustomProfile(prof)) { Toast("Встроенный профиль нельзя удалить", true); return; }
                if (MessageBox.Show("Удалить пользовательский профиль \"" + prof + "\"?", "Удаление профиля", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    try
                    {
                        Engine.DeleteCustomProfile(prof);
                        string[] list = Engine.GetProfiles();
                        SyncProfileCombos(list, list.Length > 0 ? list[0] : "");
                        Toast("Профиль удалён");
                    }
                    catch (Exception ex) { Toast(ex.Message, true); }
                }
            };

            row1.Children.Add(_cmbProf);
            row1.Children.Add(bStart);
            row1.Children.Add(bStop);
            row1.Children.Add(_btnDelProf);
            pCtrl.Children.Add(row1);

            StackPanel row2 = new StackPanel { Orientation = Orientation.Horizontal };
            Button bFixLists = UiFactory.SecondaryButton("Обновить системные списки (Twitch, Steam, AI, GitHub)", 0, 34, Icons.Refresh);
            bFixLists.Click += async delegate
            {
                await Guard(async delegate
                {
                    await Task.Run(delegate { Engine.FixLists(); });
                    LoadSelectedUserList();
                    Toast("Списки доменов обновлены");
                });
            };
            Button bLoadToEdit = UiFactory.SecondaryButton("Загрузить текущий в редактор", 0, 34);
            bLoadToEdit.Margin = new Thickness(10, 0, 0, 0);
            bLoadToEdit.Click += delegate
            {
                string prof = _cmbProf.SelectedItem;
                if (String.IsNullOrWhiteSpace(prof)) return;
                _txtAltName.Text = Engine.IsCustomProfile(prof) ? prof : prof + " Custom";
                _txtAltArgs.Text = Engine.GetProfileArguments(prof);
                Toast("Аргументы профиля загружены в редактор");
            };
            row2.Children.Add(bFixLists);
            row2.Children.Add(bLoadToEdit);
            pCtrl.Children.Add(row2);
            page.Children.Add(UiFactory.Surface(pCtrl, new Thickness(0, 0, 0, 16), 20));

            // Two-column editor below: Profile Editor | User Lists Editor
            Grid editorsGrid = new Grid();
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel pEd = new StackPanel();
            pEd.Children.Add(new TextBlock { Text = "Редактор профиля", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 10) });
            StackPanel edRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            _txtAltName = UiFactory.DarkInput("MyCustomAlt", 210, 34);
            Button bSaveAlt = UiFactory.PrimaryButton("Сохранить", 118, 34);
            bSaveAlt.Margin = new Thickness(8, 0, 0, 0);
            bSaveAlt.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_txtAltName.Text) || String.IsNullOrWhiteSpace(_txtAltArgs.Text))
                {
                    Toast("Укажите имя и аргументы профиля", true);
                    return;
                }
                try
                {
                    string name = _txtAltName.Text.Trim();
                    Engine.SaveCustomProfile(name, _txtAltArgs.Text.Trim());
                    SyncProfileCombos(Engine.GetProfiles(), name);
                    Toast("Профиль \"" + name + "\" сохранён");
                }
                catch (Exception ex) { Toast(ex.Message, true); }
            };
            edRow.Children.Add(_txtAltName);
            edRow.Children.Add(bSaveAlt);
            _txtAltArgs = UiFactory.DarkInput(
                "--wf-tcp-out=80,443 --lua-init=@%LUA%blobs.lua --lua-init=@%LUA%zapret-lib.lua --lua-init=@%LUA%zapret-antidpi.lua --new --filter-tcp=443 --hostlist=%LISTS%list-general.txt --payload=tls_client_hello --lua-desync=multisplit:pos=1",
                0, 145, true, true);
            pEd.Children.Add(edRow);
            pEd.Children.Add(_txtAltArgs);
            Border edCard = UiFactory.Surface(pEd, new Thickness(0), 18);
            Grid.SetColumn(edCard, 0);

            StackPanel pLists = new StackPanel();
            pLists.Children.Add(new TextBlock { Text = "Пользовательские списки", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 10) });
            StackPanel listTools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            _cmbUserList = new DarkCombo(210, 34);
            _cmbUserList.SetItems(new string[] { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" });
            _cmbUserList.SelectedIndex = 0;
            _cmbUserList.SelectionChanged += delegate { LoadSelectedUserList(); };
            Button bSaveList = UiFactory.SecondaryButton("Сохранить", 118, 34);
            bSaveList.Margin = new Thickness(8, 0, 0, 0);
            bSaveList.Click += delegate
            {
                try
                {
                    string file = _cmbUserList.SelectedItem ?? "list-general-user.txt";
                    Engine.SaveUserList(file, _txtUserListContent.Text);
                    Toast("Список " + file + " сохранён");
                }
                catch (Exception ex) { Toast(ex.Message, true); }
            };
            listTools.Children.Add(_cmbUserList);
            listTools.Children.Add(bSaveList);
            _txtUserListContent = UiFactory.DarkInput("", 0, 145, true, true);
            LoadSelectedUserList();
            pLists.Children.Add(listTools);
            pLists.Children.Add(_txtUserListContent);
            Border listCard = UiFactory.Surface(pLists, new Thickness(0), 18);
            Grid.SetColumn(listCard, 2);

            editorsGrid.Children.Add(edCard);
            editorsGrid.Children.Add(listCard);
            page.Children.Add(editorsGrid);

            UpdateDeleteProfileButton();
            AddPage(host, "Zapret", page);
        }

        private void LoadSelectedUserList()
        {
            if (_txtUserListContent == null || _cmbUserList == null) return;
            _txtUserListContent.Text = Engine.GetUserList(_cmbUserList.SelectedItem ?? "list-general-user.txt");
        }

        private void UpdateDeleteProfileButton()
        {
            if (_btnDelProf != null && _cmbProf != null)
                _btnDelProf.IsEnabled = Engine.IsCustomProfile(_cmbProf.SelectedItem);
        }

        // ============================================================
        // 3. SMART HOSTS PAGE
        // ============================================================
        private void BuildHostsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel topCard = new StackPanel();
            topCard.Children.Add(new TextBlock { Text = "Автоподбор маршрутов с валидацией TLS/SNI", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            topCard.Children.Add(new TextBlock { Text = "Проверяет реальное TLS-рукопожатие и X.509 сертификат, сохраняет рабочий IP при малых колебаниях пинга.", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 16), TextWrapping = TextWrapping.Wrap });

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bApply = UiFactory.PrimaryButton("Проверить TLS/SNI и обновить Hosts", 0, 36, Icons.Globe);
            bApply.Click += async delegate
            {
                await Guard(async delegate
                {
                    Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                    RefreshStat();
                });
            };
            Button bBackupDir = UiFactory.SecondaryButton("Папка бэкапов", 0, 36, Icons.Folder);
            bBackupDir.Margin = new Thickness(10, 0, 0, 0);
            bBackupDir.Click += delegate
            {
                try { Process.Start("explorer.exe", Engine.GetHostsBackupDirectory()); }
                catch (Exception ex) { Toast(ex.Message, true); }
            };
            Button bRollback = UiFactory.SecondaryButton("Откатить Hosts и DNS", 0, 36);
            bRollback.Margin = new Thickness(10, 0, 0, 0);
            bRollback.Click += async delegate
            {
                if (MessageBox.Show("Удалить блок Smart-Zapret из hosts и восстановить исходные DNS?", "Подтверждение отката", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    await Guard(async delegate
                    {
                        await Task.Run(delegate { Engine.ResetAll(); });
                        Toast("Откат Hosts и DNS выполнен");
                        RefreshStat();
                    });
                }
            };
            btns.Children.Add(bApply);
            btns.Children.Add(bBackupDir);
            btns.Children.Add(bRollback);
            topCard.Children.Add(btns);
            page.Children.Add(UiFactory.Surface(topCard, new Thickness(0, 0, 0, 16), 20));

            StackPanel userCard = new StackPanel();
            userCard.Children.Add(new TextBlock { Text = "Пользовательские записи Hosts", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            userCard.Children.Add(new TextBlock { Text = "Формат: IP домен (по одной записи на строку). Добавляются внутрь управляемого блока.", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 12) });
            _txtUserHosts = UiFactory.DarkInput(Engine.GetUserHosts(), 0, 190, true, true);
            Button bSaveH = UiFactory.SecondaryButton("Сохранить и применить свои хосты", 0, 36);
            bSaveH.HorizontalAlignment = HorizontalAlignment.Left;
            bSaveH.Margin = new Thickness(0, 12, 0, 0);
            bSaveH.Click += async delegate
            {
                await Guard(async delegate
                {
                    Engine.SaveUserHosts(_txtUserHosts.Text);
                    Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                    RefreshStat();
                });
            };
            userCard.Children.Add(_txtUserHosts);
            userCard.Children.Add(bSaveH);
            page.Children.Add(UiFactory.Surface(userCard, new Thickness(0), 20));

            AddPage(host, "Smart Hosts", page);
        }

        // ============================================================
        // 4. DNS MANAGER PAGE
        // ============================================================
        private void BuildDnsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel presetsCard = new StackPanel();
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(new TextBlock { Text = "Пресеты DNS-серверов", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });
            StackPanel headBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bBench = UiFactory.PrimaryButton("Протестировать пинг", 0, 34, Icons.Activity);
            bBench.Click += async delegate { await BenchmarkAllDnsAsync(); };
            Button bDhcp = UiFactory.SecondaryButton("Сбросить на DHCP", 0, 34);
            bDhcp.Margin = new Thickness(8, 0, 0, 0);
            bDhcp.Click += async delegate
            {
                await Guard(async delegate
                {
                    await Task.Run(delegate { Engine.ResetDnsOnly(); });
                    Toast("DNS переключён на DHCP / Авто");
                    RefreshStat();
                });
            };
            headBtns.Children.Add(bBench);
            headBtns.Children.Add(bDhcp);
            head.Children.Add(headBtns);
            presetsCard.Children.Add(head);

            string[][] presets = new string[][]
            {
                new string[] { "Cloudflare + Quad9", "1.1.1.1", "9.9.9.9" },
                new string[] { "Quad9 Secure", "9.9.9.9", "149.112.112.112" },
                new string[] { "Google Public DNS", "8.8.8.8", "8.8.4.4" },
                new string[] { "AdGuard DNS", "94.140.14.14", "94.140.15.15" },
                new string[] { "Comss DNS", "83.220.169.155", "212.109.195.93" },
                new string[] { "Yandex DNS", "77.88.8.8", "77.88.8.1" }
            };

            _dnsRows.Clear();
            foreach (string[] pr in presets)
            {
                string title = pr[0], d1 = pr[1], d2 = pr[2];
                Grid rowGrid = new Grid();
                StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
                left.Children.Add(new TextBlock { Text = d1 + "  /  " + d2, FontSize = 12, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 2, 0, 0) });

                StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                TextBlock pingLbl = new TextBlock { Text = "—", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
                Button bUse = UiFactory.SecondaryButton("Применить", 108, 32);
                bUse.Click += async delegate
                {
                    await Guard(async delegate
                    {
                        await Task.Run(delegate { Engine.SetDns(d1, d2); });
                        Toast("Применён " + title);
                        RefreshStat();
                    });
                };
                right.Children.Add(pingLbl);
                right.Children.Add(bUse);

                rowGrid.Children.Add(left);
                rowGrid.Children.Add(right);

                presetsCard.Children.Add(new Border
                {
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(4, 11, 4, 11),
                    Child = rowGrid
                });
                _dnsRows.Add(new DnsRowUi { Title = title, Primary = d1, Secondary = d2, PingText = pingLbl });
            }
            page.Children.Add(UiFactory.Surface(presetsCard, new Thickness(0, 0, 0, 16), 20));

            StackPanel customCard = new StackPanel();
            customCard.Children.Add(new TextBlock { Text = "Свой IPv4 DNS", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 10) });
            StackPanel cRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtDns1 = UiFactory.DarkInput("1.1.1.1", 200, 36, false, true);
            _txtDns2 = UiFactory.DarkInput("1.0.0.1", 200, 36, false, true);
            _txtDns2.Margin = new Thickness(10, 0, 0, 0);
            Button bApplyCustom = UiFactory.SecondaryButton("Назначить свой DNS", 180, 36);
            bApplyCustom.Margin = new Thickness(10, 0, 0, 0);
            bApplyCustom.Click += async delegate
            {
                await Guard(async delegate
                {
                    string p1 = _txtDns1.Text.Trim();
                    string p2 = _txtDns2.Text.Trim();
                    await Task.Run(delegate { Engine.SetDns(p1, p2); });
                    Toast("Назначен кастомный DNS: " + p1);
                    RefreshStat();
                });
            };
            cRow.Children.Add(_txtDns1);
            cRow.Children.Add(_txtDns2);
            cRow.Children.Add(bApplyCustom);
            customCard.Children.Add(cRow);
            page.Children.Add(UiFactory.Surface(customCard, new Thickness(0), 20));

            AddPage(host, "DNS Manager", page);
        }

        private async Task BenchmarkAllDnsAsync()
        {
            await Guard(async delegate
            {
                Toast("Замер UDP-задержки всех DNS-серверов...");
                foreach (DnsRowUi row in _dnsRows) { row.PingText.Text = "..."; row.PingText.Foreground = UiTheme.TextSecondary; }
                Task<int>[] tasks = _dnsRows.Select(delegate(DnsRowUi r)
                {
                    return Engine.PingDnsAsync(r.Primary, "example.com", 1400);
                }).ToArray();
                int[] results = await Task.WhenAll(tasks);
                int bestIdx = -1, bestMs = Int32.MaxValue;
                for (int i = 0; i < _dnsRows.Count; i++)
                {
                    int ms = results[i];
                    DnsRowUi row = _dnsRows[i];
                    if (ms >= 0)
                    {
                        row.PingText.Text = ms + " мс";
                        row.PingText.Foreground = UiTheme.PureWhite;
                        if (ms < bestMs) { bestMs = ms; bestIdx = i; }
                    }
                    else
                    {
                        row.PingText.Text = "таймаут";
                        row.PingText.Foreground = UiTheme.TextMuted;
                    }
                }
                if (bestIdx >= 0) Toast("Самый быстрый DNS: " + _dnsRows[bestIdx].Title + " (" + bestMs + " мс)");
                else Toast("Ни один DNS не ответил по UDP:53", true);
            });
        }

        // ============================================================
        // 5. TELEGRAM PROXY PAGE
        // ============================================================
        private void BuildTelegramPage(Grid host)
        {
            StackPanel page = new StackPanel();
            StackPanel card = new StackPanel();

            card.Children.Add(new TextBlock { Text = "Локальный Telegram WebSocket Proxy (127.0.0.1:1080)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            card.Children.Add(new TextBlock { Text = "Официальный релиз " + Engine.TgProxyReleaseTag + " проверяется по SHA-256 и PE/MZ-заголовку перед запуском.", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 16) });

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            Button bStart = UiFactory.PrimaryButton("Запустить TG Proxy", 175, 36, Icons.Send);
            bStart.Click += async delegate { await Guard(StartTgProxyFlowAsync); };
            _btnTgStop = UiFactory.SecondaryButton("Остановить", 130, 36);
            _btnTgStop.Margin = new Thickness(10, 0, 0, 0);
            _btnTgStop.Click += async delegate
            {
                await Guard(async delegate
                {
                    bool stopped = await Task.Run(delegate { return Engine.StopTgProxy(); });
                    Toast(stopped ? "TG Proxy остановлен" : "TG Proxy не был запущен");
                    RefreshStat();
                });
            };
            Button bVerify = UiFactory.SecondaryButton("Скачать / проверить " + Engine.TgProxyReleaseTag, 0, 36, Icons.Refresh);
            bVerify.Margin = new Thickness(10, 0, 0, 0);
            bVerify.Click += async delegate
            {
                await Guard(async delegate
                {
                    if (await Engine.DownloadTgProxyAsync(new Progress<string>(delegate(string m) { Toast(m); })))
                        Toast("TgWsProxy " + Engine.TgProxyReleaseTag + " проверен и готов");
                    else
                        Toast("Ошибка проверки/загрузки (проверьте доступ к GitHub)", true);
                });
            };
            btnRow.Children.Add(bStart);
            btnRow.Children.Add(_btnTgStop);
            btnRow.Children.Add(bVerify);
            card.Children.Add(btnRow);

            card.Children.Add(new TextBlock { Text = "Домен Cloudflare Worker (опционально, для совместимости settings.ini)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 6) });
            StackPanel wRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtWorker = UiFactory.DarkInput(SettingsManager.Current.CfWorkerDomain, 400, 36);
            Button bSaveW = UiFactory.SecondaryButton("Сохранить", 118, 36);
            bSaveW.Margin = new Thickness(10, 0, 0, 0);
            bSaveW.Click += delegate
            {
                SettingsManager.Current.CfWorkerDomain = _txtWorker.Text.Trim();
                SettingsManager.Save();
                Toast("Домен Worker сохранён");
            };
            wRow.Children.Add(_txtWorker);
            wRow.Children.Add(bSaveW);
            card.Children.Add(wRow);

            page.Children.Add(UiFactory.Surface(card, new Thickness(0), 22));
            AddPage(host, "Telegram Proxy", page);
        }

        // ============================================================
        // 6. DIAGNOSTICS PAGE (Monochrome Service Matrix)
        // ============================================================
        private void BuildDiagnosticsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel topBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            Button bRun = UiFactory.PrimaryButton("Запустить диагностику сервисов", 0, 36, Icons.Activity);
            bRun.Click += async delegate { await RunVisualDiagnosticsAsync(); };
            Button bCopy = UiFactory.SecondaryButton("Копировать отчёт", 0, 36, Icons.Copy);
            bCopy.Margin = new Thickness(10, 0, 0, 0);
            bCopy.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_lastDiagReport)) { Toast("Сначала запустите диагностику", true); return; }
                Clipboard.SetText(_lastDiagReport);
                Toast("Отчёт диагностики скопирован");
            };
            topBtns.Children.Add(bRun);
            topBtns.Children.Add(bCopy);
            page.Children.Add(topBtns);

            string[][] services = new string[][]
            {
                new string[] { "YouTube", "https://www.youtube.com" },
                new string[] { "Discord", "https://discord.com" },
                new string[] { "Roblox thumbnails CDN", "https://tr.rbxcdn.com" },
                new string[] { "The Isle directory API", "https://api.findtheisle.com" },
                new string[] { "Epic Online Services", "https://api.epicgames.dev/" },
                new string[] { "Genoma Evrima", "https://www.genoma-evrima.ru/" }
            };

            UniformGrid grid = new UniformGrid { Columns = 2 };
            _diagCards.Clear();
            for (int i = 0; i < services.Length; i++)
            {
                DiagCardUi dc = new DiagCardUi { Label = services[i][0] };
                StackPanel sp = new StackPanel();
                Grid head = new Grid();
                head.Children.Add(new TextBlock { Text = services[i][0], FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });

                StackPanel pillSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                dc.Dot = new Ellipse { Width = 7, Height = 7, Fill = UiTheme.TextMuted, Margin = new Thickness(0, 0, 7, 0) };
                dc.StatusBadge = new TextBlock { Text = "Ожидание", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary };
                pillSp.Children.Add(dc.Dot);
                pillSp.Children.Add(dc.StatusBadge);
                Border badge = new Border
                {
                    Background = UiTheme.BgInput,
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 4, 10, 4),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Child = pillSp
                };
                head.Children.Add(badge);

                sp.Children.Add(head);
                sp.Children.Add(new TextBlock { Text = services[i][1], FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 5, 0, 8) });
                dc.DetailText = new TextBlock { Text = "Нажмите «Запустить диагностику» для проверки", FontSize = 12, Foreground = UiTheme.TextSecondary, TextWrapping = TextWrapping.Wrap };
                sp.Children.Add(dc.DetailText);

                Thickness m = (i % 2 == 0) ? new Thickness(0, 0, 8, 14) : new Thickness(8, 0, 0, 14);
                grid.Children.Add(UiFactory.Surface(sp, m, 18));
                _diagCards.Add(dc);
            }
            page.Children.Add(grid);

            page.Children.Add(new TextBlock
            {
                Text = "Примечание: для The Isle проверяются HTTPS-службы каталога, EOS и Genoma; UDP-подключение к игровому серверу требует игрового клиента.",
                FontSize = 11.5,
                Foreground = UiTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 4, 2, 0)
            });

            AddPage(host, "Diagnostics", page);
        }

        private async Task RunVisualDiagnosticsAsync()
        {
            await Guard(async delegate
            {
                foreach (DiagCardUi c in _diagCards)
                {
                    c.Dot.Fill = UiTheme.TextSecondary;
                    c.StatusBadge.Text = "Проверка...";
                    c.StatusBadge.Foreground = UiTheme.TextSecondary;
                    c.DetailText.Text = "Выполняется HTTPS-запрос...";
                }
                Toast("Запущена параллельная диагностика 6 узлов...");

                ServiceCheckResult[] results = await Engine.DiagnoseServicesStructuredAsync(
                    new Progress<ServiceCheckResult>(delegate(ServiceCheckResult r)
                    {
                        DiagCardUi card = _diagCards.FirstOrDefault(delegate(DiagCardUi x) { return x.Label == r.Label; });
                        if (card == null) return;
                        card.Dot.Fill = r.Ok ? UiTheme.PureWhite : UiTheme.TextMuted;
                        card.StatusBadge.Text = r.Ok ? ("HTTP " + r.StatusCode + " · " + r.ElapsedMs + " мс") : "Недоступен";
                        card.StatusBadge.Foreground = r.Ok ? UiTheme.PureWhite : UiTheme.TextMuted;
                        card.DetailText.Text = r.Summary;
                        card.DetailText.Foreground = r.Ok ? UiTheme.TextPrimary : UiTheme.TextMuted;
                    }));

                int okCount = results.Count(delegate(ServiceCheckResult r) { return r != null && r.Ok; });
                _lastDiagReport = String.Join(Environment.NewLine, results.Where(delegate(ServiceCheckResult r) { return r != null; })
                    .Select(delegate(ServiceCheckResult r) { return r.Label + ": " + r.Summary; }).ToArray());
                Toast("Диагностика завершена: доступно " + okCount + " из " + results.Length);
            });
        }

        // ============================================================
        // 7. ACTIVITY LOG PAGE
        // ============================================================
        private void BuildLogPage(Grid host)
        {
            StackPanel page = new StackPanel();

            Grid toolbar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] levels = new string[] { "ALL", "INFO", "WARN", "ERROR" };
            foreach (string lv in levels)
            {
                string cap = lv;
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(13, 6, 13, 6),
                    Margin = new Thickness(0, 0, 6, 0),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = lv, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite }
                };
                pill.MouseLeftButtonUp += delegate
                {
                    _activeLogFilter = cap;
                    UpdateLogFilterPills();
                    RefreshLog();
                };
                _logFilterPills[lv] = pill;
                filters.Children.Add(pill);
            }
            UpdateLogFilterPills();

            StackPanel rightTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _txtLogSearch = UiFactory.DarkInput("", 240, 34);
            _txtLogSearch.ToolTip = "Поиск по журналу";
            _txtLogSearch.TextChanged += delegate { RefreshLog(); };
            Button bCopyLog = UiFactory.SecondaryButton("Копировать", 124, 34, Icons.Copy);
            bCopyLog.Margin = new Thickness(8, 0, 0, 0);
            bCopyLog.Click += delegate
            {
                Clipboard.SetText(GetFilteredLogText());
                Toast("Журнал скопирован в буфер");
            };
            rightTools.Children.Add(_txtLogSearch);
            rightTools.Children.Add(bCopyLog);

            toolbar.Children.Add(filters);
            toolbar.Children.Add(rightTools);
            page.Children.Add(toolbar);

            _logItemsPanel = new StackPanel();
            ScrollViewer logScroll = new ScrollViewer
            {
                Height = 460,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _logItemsPanel
            };
            page.Children.Add(UiFactory.Surface(logScroll, new Thickness(0), 14));

            AddPage(host, "Activity Log", page);
        }

        private void UpdateLogFilterPills()
        {
            foreach (KeyValuePair<string, Border> kv in _logFilterPills)
            {
                bool active = kv.Key == _activeLogFilter;
                kv.Value.Background = active ? UiTheme.PureWhite : UiTheme.BgSurface;
                kv.Value.BorderBrush = active ? UiTheme.PureWhite : UiTheme.BorderSubtle;
                TextBlock tb = kv.Value.Child as TextBlock;
                if (tb != null) tb.Foreground = active ? UiTheme.PureBlack : UiTheme.TextSecondary;
            }
        }

        private string GetFilteredLogText()
        {
            string query = _txtLogSearch != null ? (_txtLogSearch.Text ?? "").Trim() : "";
            lock (Logger.Entries)
            {
                return String.Join(Environment.NewLine, Logger.Entries
                    .Where(delegate(LogEntry x)
                    {
                        if (_activeLogFilter != "ALL" && x.Level != _activeLogFilter) return false;
                        if (query.Length > 0 && x.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return false;
                        return true;
                    })
                    .Select(delegate(LogEntry x) { return x.ToString(); }).ToArray());
            }
        }

        // ============================================================
        // 8. SETTINGS PAGE
        // ============================================================
        private void BuildSettingsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Visuals card
            StackPanel appCard = new StackPanel();
            appCard.Children.Add(new TextBlock { Text = "Интерфейс", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 14) });
            Grid snowRow = MakeSettingToggleRow("Анимация снежинок на фоне", "Плавный минималистичный снегопад поверх чёрного интерфейса (в трее ставится на паузу)", SettingsManager.Current.SnowEnabled, out _swSnow);
            _swSnow.Toggled += delegate(bool on)
            {
                SettingsManager.Current.SnowEnabled = on;
                SettingsManager.Save();
                if (_snow != null) _snow.SetEnabled(on);
                Toast(on ? "Снежинки включены" : "Снежинки отключены");
            };
            appCard.Children.Add(snowRow);
            page.Children.Add(UiFactory.Surface(appCard, new Thickness(0, 0, 0, 16), 20));

            // System & Network card
            StackPanel sysCard = new StackPanel();
            sysCard.Children.Add(new TextBlock { Text = "Сеть и система", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 14) });

            sysCard.Children.Add(new TextBlock { Text = "Сетевой адаптер для DNS Manager", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            StackPanel adapRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            _cmbAdap = new DarkCombo(380, 36);
            RefreshAdapterList(true);
            _cmbAdap.SelectionChanged += delegate
            {
                if (_suppressAdapterSave) return;
                SettingsManager.Current.SelectedAdapter = _cmbAdap.SelectedIndex == 0 ? "" : _cmbAdap.SelectedItem;
                SettingsManager.Save();
                RefreshStat();
            };
            Button bRefAdap = UiFactory.SecondaryButton("Обновить", 114, 36, Icons.Refresh);
            bRefAdap.Margin = new Thickness(10, 0, 0, 0);
            bRefAdap.Click += delegate
            {
                RefreshAdapterList(false);
                RefreshStat();
                Toast("Список сетевых адаптеров обновлён");
            };
            adapRow.Children.Add(_cmbAdap);
            adapRow.Children.Add(bRefAdap);
            sysCard.Children.Add(adapRow);

            Grid autoRow = MakeSettingToggleRow("Автозапуск вместе с Windows", "Запускает клиент с правами администратора и сворачивает в трей", Engine.IsAutostartEnabled(), out _swAuto);
            _swAuto.Toggled += delegate(bool on)
            {
                try { Engine.SetAutostart(on); Toast(on ? "Автозапуск включён" : "Автозапуск отключён"); }
                catch (Exception ex) { _swAuto.SetState(!on, false); Toast(ex.Message, true); }
            };
            sysCard.Children.Add(autoRow);

            Grid minRow = MakeSettingToggleRow("Сворачивать в трей при запуске", "Окно запускается скрытым в системном трее", SettingsManager.Current.StartMinimized, out _swMin);
            minRow.Margin = new Thickness(0, 14, 0, 18);
            _swMin.Toggled += delegate(bool on)
            {
                SettingsManager.Current.StartMinimized = on;
                SettingsManager.Save();
            };
            sysCard.Children.Add(minRow);

            sysCard.Children.Add(new TextBlock { Text = "URL репозитория обновлений (GitHub)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            StackPanel repoRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtRepo = UiFactory.DarkInput(SettingsManager.Current.RepoUrl, 480, 36);
            Button bSaveRepo = UiFactory.SecondaryButton("Сохранить", 118, 36);
            bSaveRepo.Margin = new Thickness(10, 0, 0, 0);
            bSaveRepo.Click += delegate
            {
                SettingsManager.Current.RepoUrl = _txtRepo.Text.Trim();
                SettingsManager.Save();
                Toast("URL репозитория сохранён");
            };
            repoRow.Children.Add(_txtRepo);
            repoRow.Children.Add(bSaveRepo);
            sysCard.Children.Add(repoRow);

            page.Children.Add(UiFactory.Surface(sysCard, new Thickness(0), 20));
            AddPage(host, "Settings", page);
        }

        private Grid MakeSettingToggleRow(string title, string subtitle, bool initial, out ToggleSwitch swOut)
        {
            Grid g = new Grid();
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 64, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            swOut = new ToggleSwitch(initial);
            swOut.HorizontalAlignment = HorizontalAlignment.Right;
            swOut.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(sp);
            g.Children.Add(swOut);
            return g;
        }

        // ============================================================
        // 9. ABOUT PAGE
        // ============================================================
        private void BuildAboutPage(Grid host)
        {
            StackPanel page = new StackPanel();
            StackPanel card = new StackPanel();

            StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            Border badge = new Border
            {
                Width = 50,
                Height = 50,
                CornerRadius = new CornerRadius(13),
                Background = UiTheme.PureWhite,
                Margin = new Thickness(0, 0, 16, 0),
                Child = Icons.Make(Icons.Shield, 24, UiTheme.PureBlack, 2.1)
            };
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = "Smart-Zapret-Host " + Engine.AppVersion, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = UiTheme.PureWhite });
            info.Children.Add(new TextBlock { Text = "Monochrome Desktop Client · Windows 10 / 11 (x64)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(badge);
            head.Children.Add(info);
            card.Children.Add(head);

            card.Children.Add(new TextBlock
            {
                Text = "Десктопный центр управления обходом DPI (winws2), Smart Hosts с проверкой TLS/SNI, транзакционным DNS Manager, локальным Telegram WebSocket Proxy и диагностикой узлов.",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 20)
            });

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            _btnInstallUpdate = UiFactory.PrimaryButton("Установить обновление", 0, 36, Icons.Refresh);
            _btnInstallUpdate.Margin = new Thickness(0, 0, 10, 0);
            _btnInstallUpdate.Visibility = Visibility.Collapsed;
            _btnInstallUpdate.Click += async delegate { await InstallUpdateFlowAsync(); };

            Button bUpd = UiFactory.PrimaryButton("Проверить обновления", 195, 36, Icons.Refresh);
            bUpd.Click += async delegate
            {
                await Guard(async delegate
                {
                    Toast("Проверка обновлений на GitHub...");
                    ReleaseUpdateInfo rel = await Engine.GetLatestReleaseAsync();
                    if (rel != null)
                    {
                        ShowAvailableUpdate(rel);
                        Toast("Доступна новая версия " + rel.TagName + " — нажмите «Установить обновление»");
                    }
                    else
                    {
                        Toast("Установлена актуальная версия (" + Engine.AppVersion + ")");
                    }
                });
            };

            Button bGit = UiFactory.SecondaryButton("Открыть GitHub", 165, 36, Icons.Globe);
            bGit.Margin = new Thickness(10, 0, 0, 0);
            bGit.Click += delegate { try { Process.Start(SettingsManager.Current.RepoUrl); } catch { } };

            btns.Children.Add(_btnInstallUpdate);
            btns.Children.Add(bUpd);
            btns.Children.Add(bGit);
            card.Children.Add(btns);

            page.Children.Add(UiFactory.Surface(card, new Thickness(0), 22));
            AddPage(host, "About", page);
        }

        private void ShowAvailableUpdate(ReleaseUpdateInfo rel)
        {
            _pendingUpdate = rel;
            if (rel == null) return;
            if (_btnSideUpdate != null)
            {
                _btnSideUpdate.Content = "Обновить до " + rel.TagName;
                _btnSideUpdate.Visibility = Visibility.Visible;
            }
            if (_btnInstallUpdate != null)
            {
                _btnInstallUpdate.Content = "Установить " + rel.TagName;
                _btnInstallUpdate.Visibility = Visibility.Visible;
            }
        }

        private async Task InstallUpdateFlowAsync()
        {
            await Guard(async delegate
            {
                ReleaseUpdateInfo rel = _pendingUpdate;
                if (rel == null)
                {
                    Toast("Поиск последнего релиза на GitHub...");
                    rel = await Engine.GetLatestReleaseAsync();
                    if (rel == null)
                    {
                        Toast("Установлена актуальная версия (" + Engine.AppVersion + ")");
                        return;
                    }
                    ShowAvailableUpdate(rel);
                }

                if (MessageBox.Show(
                    "Скачать и установить Smart-Zapret-Host " + rel.TagName + " прямо сейчас?\n\nВаши настройки, пользовательские профили и списки будут сохранены, а клиент автоматически перезапустится.",
                    "Обновление Smart-Zapret-Host",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    return;
                }

                bool launched = await Engine.DownloadAndApplyUpdateAsync(rel, new Progress<string>(delegate(string m) { Toast(m); }));
                if (launched)
                {
                    _allowClose = true;
                    if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                    Application.Current.Shutdown();
                }
            });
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