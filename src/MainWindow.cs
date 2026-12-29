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
            public Border RowBorder;
            public Border ActiveBadge;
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
        private System.Windows.Shapes.Path _toastIcon;
        private Border _toastBanner;
        private TranslateTransform _toastSlide;
        private Border _navIndicator;
        private TranslateTransform _navIndicatorMove;
        private SnowCanvas _snow;
        private Ellipse _sideStatusDot;
        private TextBlock _sideStatusText;

        // Overview (Premium Monochrome Control Center)
        private Border _heroCard;
        private SolidColorBrush _heroBorderBrush;
        private StatusPill _heroStatusPill;
        private PowerOrbButton _powerOrb;
        private TextBlock _lblHeroStatus, _lblHeroSub, _heroUptimeText, _heroErrorText;
        private Border _heroUptimeBadge, _heroErrorBanner;
        private DarkCombo _cmbHomeProf;
        private TextBlock _specZapret, _specProfile, _specUptime, _specHosts, _specDns, _specTg, _specAdapter;
        private Ellipse _specZapretDot, _specHostsDot, _specTgDot;
        private TextBlock _actHostsBadge, _actDnsBadge, _actTgBadge, _actAutoBadge, _actBackupBadge;

        // Zapret & Lists page
        private DarkCombo _cmbProf, _cmbUserList;
        private TextBox _txtAltName, _txtAltArgs, _txtUserListContent;
        private Button _btnDelProf, _btnZapretStart, _btnZapretStop;
        private StatusPill _zapretStatusPill;

        // Hosts / DNS / TG / Diagnostics / Log / Settings
        private TextBox _txtUserHosts, _txtDns1, _txtDns2, _txtWorker, _txtRepo, _txtLogSearch;
        private Button _btnTgStop, _btnSideUpdate, _btnInstallUpdate;
        private StatusPill _hostsStatusPill, _dnsCurrentPill, _tgStatusPill, _diagSummaryPill;
        private TextBlock _tgFileStatusText, _logCountText, _logSearchPlaceholder;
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
        private string _lastZapretError = "";
        private DateTime? _activeUptimeStartUtc;
        private bool _isStartingZapret, _isStoppingZapret;
        private PowerOrbState? _lastVisualOrbState;

        // Tray & Timers
        private System.Windows.Forms.NotifyIcon _tray;
        private System.Windows.Forms.ContextMenuStrip _trayMenu;
        private DispatcherTimer _tmrToast, _tmrStat, _tmrUptime;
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
                            if (!started)
                            {
                                _lastZapretError = String.IsNullOrEmpty(error) ? "Не удалось автоматически запустить winws2." : error;
                                Toast(_lastZapretError, true);
                            }
                            else _lastZapretError = "";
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
                Win11Glass.ApplyDwm(this, UiTheme.DwmBorderSubtleColor);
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
                if (_tmrUptime != null) _tmrUptime.Stop();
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

            _tmrToast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
            _tmrToast.Tick += delegate { HideToast(); _tmrToast.Stop(); };

            _tmrStat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _tmrStat.Tick += delegate { RefreshStat(); };
            _tmrStat.Start();

            _tmrUptime = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _tmrUptime.Tick += delegate { UpdateLiveUptimeLabels(); };
            _tmrUptime.Start();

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
                Cursor = Cursors.Hand,
                ToolTip = "Текущее состояние winws2. Нажмите, чтобы перейти на страницу «Обзор»."
            };
            StackPanel sfSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _sideStatusDot = new Ellipse { Width = 7, Height = 7, Fill = UiTheme.TextMuted, Margin = new Thickness(0, 0, 9, 0) };
            _sideStatusText = new TextBlock { Text = "Остановлен", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary };
            sfSp.Children.Add(_sideStatusDot);
            sfSp.Children.Add(_sideStatusText);
            sideFooter.Child = sfSp;
            sideFooter.MouseEnter += delegate { sideFooter.BorderBrush = UiTheme.BorderBright; };
            sideFooter.MouseLeave += delegate { sideFooter.BorderBrush = UiTheme.BorderSubtle; };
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
            StackPanel toastContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _toastIcon = Icons.Make(Icons.Info, 15, UiTheme.PureWhite, 1.9);
            _toastIcon.Margin = new Thickness(0, 1, 10, 0);
            _toastIcon.VerticalAlignment = VerticalAlignment.Top;
            _lblToast = new TextBlock
            {
                Foreground = UiTheme.PureWhite,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420,
                VerticalAlignment = VerticalAlignment.Center
            };
            toastContent.Children.Add(_toastIcon);
            toastContent.Children.Add(_lblToast);
            _toastBanner = new Border
            {
                Background = UiTheme.Brush(248, 14, 14, 18),
                BorderBrush = UiTheme.BorderActive,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 11, 16, 11),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 26, 22),
                Visibility = Visibility.Collapsed,
                Opacity = 0,
                Cursor = Cursors.Hand,
                ToolTip = "Нажмите, чтобы закрыть уведомление",
                RenderTransform = _toastSlide,
                Child = toastContent
            };
            _toastBanner.MouseLeftButtonUp += delegate { _tmrToast.Stop(); HideToast(); };
            _toastBanner.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 26, ShadowDepth = 7, Opacity = 0.78 };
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
            if (_isStartingZapret || _isStoppingZapret) return;
            await Guard(async delegate
            {
                string profile = SettingsManager.Current.SelectedProfile;
                bool running = await Task.Run(delegate { return Engine.IsZapretRunning(); });
                if (running) await StopZapretFlowCoreAsync(profile);
                else await StartZapretFlowCoreAsync(profile);
            });
        }

        private async Task StartZapretFlowAsync(string profile)
        {
            if (_isStartingZapret || _isStoppingZapret) return;
            await Guard(async delegate
            {
                await StartZapretFlowCoreAsync(profile);
            });
        }

        private async Task StopZapretFlowAsync()
        {
            if (_isStartingZapret || _isStoppingZapret) return;
            await Guard(async delegate
            {
                await StopZapretFlowCoreAsync(SettingsManager.Current.SelectedProfile);
            });
        }

        private async Task StartZapretFlowCoreAsync(string profile)
        {
            if (String.IsNullOrWhiteSpace(profile))
            {
                _lastZapretError = "Сначала выберите профиль обхода.";
                ApplyZapretVisualState(PowerOrbState.Error, profile, _lastZapretError);
                Toast(_lastZapretError, true);
                return;
            }

            _isStartingZapret = true;
            _isStoppingZapret = false;
            _lastZapretError = "";
            ApplyZapretVisualState(PowerOrbState.Starting, profile, null);

            string error = null;
            bool ok = false;
            try
            {
                ok = await Task.Run(delegate { return Engine.StartZapret(profile, out error); });
            }
            catch (Exception ex)
            {
                ok = false;
                error = ex.Message;
            }
            finally
            {
                _isStartingZapret = false;
            }

            if (_allowClose) return;

            if (ok)
            {
                Toast("Защита активна · " + profile);
            }
            else
            {
                _lastZapretError = String.IsNullOrEmpty(error)
                    ? "Не удалось запустить winws2. Проверьте профиль и журнал событий."
                    : error;
                ApplyZapretVisualState(PowerOrbState.Error, profile, _lastZapretError);
                Toast(_lastZapretError, true);
            }

            await Task.Delay(120);
            RefreshStat();
        }

        private async Task StopZapretFlowCoreAsync(string profile)
        {
            _isStoppingZapret = true;
            _isStartingZapret = false;
            _lastZapretError = "";
            ApplyZapretVisualState(PowerOrbState.Stopping, profile, null);

            try
            {
                await Task.Run(delegate { Engine.StopZapret(); });
            }
            finally
            {
                _isStoppingZapret = false;
            }

            if (_allowClose) return;

            _activeUptimeStartUtc = null;
            Toast("Защита и Smart Hosts остановлены");
            await Task.Delay(120);
            RefreshStat();
        }

        private void ApplyZapretVisualState(PowerOrbState state, string profile, string errorText)
        {
            bool stateChanged = (!_lastVisualOrbState.HasValue || _lastVisualOrbState.Value != state);
            _lastVisualOrbState = state;
            bool busyTransition = (state == PowerOrbState.Starting || state == PowerOrbState.Stopping);
            string safeProf = String.IsNullOrWhiteSpace(profile) ? "—" : profile;

            if (_powerOrb != null) _powerOrb.SetState(state, true);
            if (_cmbHomeProf != null) _cmbHomeProf.IsEnabled = !busyTransition;
            if (_cmbProf != null) _cmbProf.IsEnabled = !busyTransition;
            if (_btnZapretStart != null) _btnZapretStart.IsEnabled = !busyTransition;
            if (_btnZapretStop != null) _btnZapretStop.IsEnabled = !busyTransition && state == PowerOrbState.Active;

            if (state == PowerOrbState.Starting)
            {
                if (_lblHeroStatus != null) _lblHeroStatus.Text = "Запуск защиты...";
                if (_lblHeroSub != null) _lblHeroSub.Text = "Инициализация winws2 и применение профиля «" + safeProf + "»";
                if (stateChanged && _heroStatusPill != null) _heroStatusPill.SetState("ЗАПУСК", false, true, false);
                if (stateChanged && _heroBorderBrush != null) UiFactory.AnimateColor(_heroBorderBrush, UiTheme.BorderActiveColor, 200);
                if (_heroUptimeBadge != null) _heroUptimeBadge.Visibility = Visibility.Collapsed;
                if (_heroErrorBanner != null) _heroErrorBanner.Visibility = Visibility.Collapsed;
                if (stateChanged && _zapretStatusPill != null) _zapretStatusPill.SetState("Запуск...", false, true, false);
                if (_sideStatusDot != null) _sideStatusDot.Fill = UiTheme.PureWhite;
                if (_sideStatusText != null) { _sideStatusText.Text = "Запуск..."; _sideStatusText.Foreground = UiTheme.PureWhite; }
                if (_specZapret != null) { _specZapret.Text = "Запуск..."; _specZapret.Foreground = UiTheme.PureWhite; }
                if (_specZapretDot != null) { _specZapretDot.Fill = UiTheme.PureWhite; _specZapretDot.Visibility = Visibility.Visible; }
            }
            else if (state == PowerOrbState.Stopping)
            {
                if (_lblHeroStatus != null) _lblHeroStatus.Text = "Остановка защиты...";
                if (_lblHeroSub != null) _lblHeroSub.Text = "Завершение работы winws2 и выгрузка управляемых маршрутов";
                if (stateChanged && _heroStatusPill != null) _heroStatusPill.SetState("ОСТАНОВКА", false, true, false);
                if (stateChanged && _heroBorderBrush != null) UiFactory.AnimateColor(_heroBorderBrush, UiTheme.BorderBrightColor, 260);
                if (_heroUptimeBadge != null) _heroUptimeBadge.Visibility = Visibility.Collapsed;
                if (_heroErrorBanner != null) _heroErrorBanner.Visibility = Visibility.Collapsed;
                if (stateChanged && _zapretStatusPill != null) _zapretStatusPill.SetState("Остановка...", false, true, false);
                if (_sideStatusDot != null) _sideStatusDot.Fill = UiTheme.TextSecondary;
                if (_sideStatusText != null) { _sideStatusText.Text = "Остановка..."; _sideStatusText.Foreground = UiTheme.TextSecondary; }
                if (_specZapret != null) { _specZapret.Text = "Остановка..."; _specZapret.Foreground = UiTheme.TextSecondary; }
                if (_specZapretDot != null) { _specZapretDot.Fill = UiTheme.TextSecondary; _specZapretDot.Visibility = Visibility.Visible; }
            }
            else if (state == PowerOrbState.Active)
            {
                if (_lblHeroStatus != null) _lblHeroStatus.Text = "Защита активна";
                if (_lblHeroSub != null) _lblHeroSub.Text = "Движок winws2 работает локально · " + safeProf;
                if (stateChanged && _heroStatusPill != null) _heroStatusPill.SetState("АКТИВНО", true, false, false);
                if (stateChanged && _heroBorderBrush != null) UiFactory.AnimateColor(_heroBorderBrush, UiTheme.BorderActiveColor, 260);
                if (_heroUptimeBadge != null) _heroUptimeBadge.Visibility = Visibility.Visible;
                if (_heroErrorBanner != null) _heroErrorBanner.Visibility = Visibility.Collapsed;
                if (_zapretStatusPill != null) _zapretStatusPill.SetState("Активен · " + safeProf, true, false, false);
                if (_sideStatusDot != null) _sideStatusDot.Fill = UiTheme.PureWhite;
                if (_sideStatusText != null) { _sideStatusText.Text = "Защита активна"; _sideStatusText.Foreground = UiTheme.PureWhite; }
                if (_specZapret != null) { _specZapret.Text = "Активен"; _specZapret.Foreground = UiTheme.PureWhite; }
                if (_specZapretDot != null) { _specZapretDot.Fill = UiTheme.PureWhite; _specZapretDot.Visibility = Visibility.Visible; }
                if (stateChanged) Win11Glass.UpdateBorderColor(this, UiTheme.DwmBorderActiveColor);
            }
            else if (state == PowerOrbState.Error)
            {
                if (_lblHeroStatus != null) _lblHeroStatus.Text = "Ошибка запуска";
                if (_lblHeroSub != null) _lblHeroSub.Text = "Защита остановлена. Проверьте причину ниже и повторите запуск.";
                if (stateChanged && _heroStatusPill != null) _heroStatusPill.SetState("ОШИБКА", false, false, true);
                if (stateChanged && _heroBorderBrush != null) UiFactory.AnimateColor(_heroBorderBrush, UiTheme.PureWhiteColor, 220);
                if (_heroUptimeBadge != null) _heroUptimeBadge.Visibility = Visibility.Collapsed;
                if (_heroErrorBanner != null && _heroErrorText != null)
                {
                    _heroErrorText.Text = String.IsNullOrEmpty(errorText) ? "Не удалось запустить winws2." : errorText;
                    _heroErrorBanner.Visibility = Visibility.Visible;
                }
                if (stateChanged && _zapretStatusPill != null) _zapretStatusPill.SetState("Ошибка запуска", false, false, true);
                if (_sideStatusDot != null) _sideStatusDot.Fill = UiTheme.PureWhite;
                if (_sideStatusText != null) { _sideStatusText.Text = "Ошибка"; _sideStatusText.Foreground = UiTheme.PureWhite; }
                if (_specZapret != null) { _specZapret.Text = "Ошибка запуска"; _specZapret.Foreground = UiTheme.PureWhite; }
                if (_specZapretDot != null) { _specZapretDot.Fill = UiTheme.PureWhite; _specZapretDot.Visibility = Visibility.Visible; }
                if (stateChanged) Win11Glass.UpdateBorderColor(this, UiTheme.DwmBorderSubtleColor);
            }
            else // Off
            {
                if (_lblHeroStatus != null) _lblHeroStatus.Text = "Защита отключена";
                if (_lblHeroSub != null) _lblHeroSub.Text = "Выберите профиль справа и нажмите кнопку питания для запуска winws2";
                if (stateChanged && _heroStatusPill != null) _heroStatusPill.SetState("ОТКЛЮЧЕНО", false, false, false);
                if (stateChanged && _heroBorderBrush != null) UiFactory.AnimateColor(_heroBorderBrush, UiTheme.BorderBrightColor, 260);
                if (_heroUptimeBadge != null) _heroUptimeBadge.Visibility = Visibility.Collapsed;
                if (_heroErrorBanner != null) _heroErrorBanner.Visibility = Visibility.Collapsed;
                if (stateChanged && _zapretStatusPill != null) _zapretStatusPill.SetState("Остановлен", false, false, false);
                if (_sideStatusDot != null) _sideStatusDot.Fill = UiTheme.TextMuted;
                if (_sideStatusText != null) { _sideStatusText.Text = "Остановлен"; _sideStatusText.Foreground = UiTheme.TextSecondary; }
                if (_specZapret != null) { _specZapret.Text = "Остановлен"; _specZapret.Foreground = UiTheme.TextSecondary; }
                if (_specZapretDot != null) { _specZapretDot.Fill = UiTheme.TextMuted; _specZapretDot.Visibility = Visibility.Visible; }
                if (stateChanged) Win11Glass.UpdateBorderColor(this, UiTheme.DwmBorderSubtleColor);
            }
            UpdateLiveUptimeLabels();
        }

        private void UpdateLiveUptimeLabels()
        {
            if (!IsVisible || _allowClose) return;
            if (_activeUptimeStartUtc.HasValue && !_isStoppingZapret)
            {
                TimeSpan elapsed = DateTime.UtcNow - _activeUptimeStartUtc.Value;
                if (elapsed.TotalSeconds < 0) elapsed = TimeSpan.Zero;
                string formatted = elapsed.TotalHours >= 24.0
                    ? String.Format("{0}д {1:00}:{2:00}:{3:00}", (int)elapsed.TotalDays, elapsed.Hours, elapsed.Minutes, elapsed.Seconds)
                    : String.Format("{0:00}:{1:00}:{2:00}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
                if (_specUptime != null) _specUptime.Text = formatted;
                if (_heroUptimeText != null) _heroUptimeText.Text = "Время работы: " + formatted;
            }
            else
            {
                if (_specUptime != null) _specUptime.Text = "—";
            }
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
            if (_toastIcon != null)
            {
                _toastIcon.Data = Geometry.Parse(isError ? Icons.Alert : Icons.Info);
                _toastIcon.Stroke = UiTheme.PureWhite;
            }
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
            DoubleAnimation slide = new DoubleAnimation(14, TimeSpan.FromMilliseconds(200));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            fade.Completed += delegate
            {
                if (_toastBanner.Opacity < 0.05) _toastBanner.Visibility = Visibility.Collapsed;
            };
            _toastBanner.BeginAnimation(UIElement.OpacityProperty, fade);
            _toastSlide.BeginAnimation(TranslateTransform.YProperty, slide);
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

                // Do not clobber active Starting/Stopping transition UI while Engine operation runs.
                if (!_isStartingZapret && !_isStoppingZapret)
                {
                    if (st.ZapretRunning)
                    {
                        _lastZapretError = "";
                        _activeUptimeStartUtc = st.Uptime.HasValue ? (DateTime?)(DateTime.UtcNow - st.Uptime.Value) : _activeUptimeStartUtc;
                        ApplyZapretVisualState(PowerOrbState.Active, prof, null);
                    }
                    else
                    {
                        _activeUptimeStartUtc = null;
                        if (!String.IsNullOrEmpty(_lastZapretError))
                            ApplyZapretVisualState(PowerOrbState.Error, prof, _lastZapretError);
                        else
                            ApplyZapretVisualState(PowerOrbState.Off, prof, null);
                    }
                }

                if (_specProfile != null) _specProfile.Text = String.IsNullOrWhiteSpace(prof) ? "—" : prof;
                if (_specHosts != null)
                {
                    _specHosts.Text = st.HostsActive ? "Применены" : "Отключены";
                    _specHosts.Foreground = st.HostsActive ? UiTheme.PureWhite : UiTheme.TextSecondary;
                }
                if (_specHostsDot != null)
                {
                    _specHostsDot.Fill = st.HostsActive ? UiTheme.PureWhite : UiTheme.TextMuted;
                    _specHostsDot.Visibility = Visibility.Visible;
                }
                if (_specDns != null) _specDns.Text = st.DnsSummary;
                if (_specTg != null)
                {
                    _specTg.Text = st.TgRunning ? "Работает (1080)" : "Выключен";
                    _specTg.Foreground = st.TgRunning ? UiTheme.PureWhite : UiTheme.TextSecondary;
                }
                if (_specTgDot != null)
                {
                    _specTgDot.Fill = st.TgRunning ? UiTheme.PureWhite : UiTheme.TextMuted;
                    _specTgDot.Visibility = Visibility.Visible;
                }
                if (_specAdapter != null) _specAdapter.Text = adapter;

                if (_actHostsBadge != null) _actHostsBadge.Text = st.HostsActive ? "Активны" : "TLS/SNI";
                if (_actTgBadge != null) _actTgBadge.Text = st.TgRunning ? "Остановить" : "Запустить";
                if (_btnTgStop != null) _btnTgStop.IsEnabled = st.TgRunning;

                // Sync cross-page status pills
                if (_hostsStatusPill != null) _hostsStatusPill.SetState(st.HostsActive ? "Применены" : "Отключены", st.HostsActive, false, false);
                if (_dnsCurrentPill != null) _dnsCurrentPill.SetState("Текущий: " + st.DnsSummary, !String.IsNullOrEmpty(st.DnsSummary) && st.DnsSummary.IndexOf("DHCP", StringComparison.OrdinalIgnoreCase) < 0 && st.DnsSummary.IndexOf("Нет ", StringComparison.OrdinalIgnoreCase) < 0 && st.DnsSummary != "Неизвестно", false, false);
                if (_tgStatusPill != null) _tgStatusPill.SetState(st.TgRunning ? "Работает · 127.0.0.1:1080" : "Выключен", st.TgRunning, false, false);
                if (_tgFileStatusText != null)
                {
                    string exePath = System.IO.Path.Combine(Program.BaseDir, "TgWsProxy_windows.exe");
                    _tgFileStatusText.Text = File.Exists(exePath)
                        ? ("Локальный файл TgWsProxy_windows.exe найден · целевой релиз " + Engine.TgProxyReleaseTag)
                        : ("Файл TgWsProxy_windows.exe ещё не загружен — скачается автоматически при запуске");
                }

                // Highlight matching active DNS preset row
                string primaryDns = "";
                if (!String.IsNullOrEmpty(st.DnsSummary))
                {
                    string[] parts = st.DnsSummary.Split(',');
                    if (parts.Length > 0) primaryDns = parts[0].Trim();
                }
                foreach (DnsRowUi dr in _dnsRows)
                {
                    bool isMatch = !String.IsNullOrEmpty(primaryDns) && String.Equals(dr.Primary, primaryDns, StringComparison.OrdinalIgnoreCase);
                    if (dr.ActiveBadge != null) dr.ActiveBadge.Visibility = isMatch ? Visibility.Visible : Visibility.Collapsed;
                    if (dr.RowBorder != null) dr.RowBorder.Background = isMatch ? UiTheme.Brush(12, 255, 255, 255) : Brushes.Transparent;
                }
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
            int totalMatched;
            int totalAll;
            lock (Logger.Entries)
            {
                totalAll = Logger.Entries.Count;
                List<LogEntry> filtered = Logger.Entries.Where(delegate(LogEntry x)
                {
                    if (_activeLogFilter != "ALL" && x.Level != _activeLogFilter) return false;
                    if (query.Length > 0 && x.ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) return false;
                    return true;
                }).ToList();
                totalMatched = filtered.Count;
                int skip = Math.Max(0, filtered.Count - 100);
                items = filtered.Skip(skip).Reverse().ToArray();
            }

            if (_logCountText != null)
            {
                _logCountText.Text = totalMatched == items.Length
                    ? ("Записей: " + totalMatched + " / " + totalAll)
                    : ("Показано последних: " + items.Length + " из " + totalMatched);
            }

            _logItemsPanel.Children.Clear();
            if (items.Length == 0)
            {
                _logItemsPanel.Children.Add(new TextBlock
                {
                    Text = "Записей по текущему фильтру нет",
                    Foreground = UiTheme.TextMuted,
                    FontSize = 12.5,
                    Margin = new Thickness(12, 18, 12, 18)
                });
                return;
            }

            foreach (LogEntry e in items)
            {
                bool isErr = e.Level == "ERROR";
                bool isWarn = e.Level == "WARN";
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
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
                    Background = isErr ? UiTheme.PureWhite : (isWarn ? UiTheme.Brush(22, 255, 255, 255) : UiTheme.BgBase),
                    BorderBrush = isErr ? UiTheme.PureWhite : (isWarn ? UiTheme.BorderActive : UiTheme.BorderBright),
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
                        Foreground = isErr ? UiTheme.PureBlack : (isWarn ? UiTheme.PureWhite : UiTheme.TextSecondary)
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

                SolidColorBrush rowBg = new SolidColorBrush(Colors.Transparent);
                Border rowBorder = new Border
                {
                    Background = rowBg,
                    BorderBrush = UiTheme.Brush(14, 255, 255, 255),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(10, 9, 10, 9),
                    CornerRadius = new CornerRadius(4),
                    Child = row
                };
                rowBorder.MouseEnter += delegate { UiFactory.AnimateColor(rowBg, UiTheme.BgSurfaceHoverColor, 110); };
                rowBorder.MouseLeave += delegate { UiFactory.AnimateColor(rowBg, Colors.Transparent, 120); };
                _logItemsPanel.Children.Add(rowBorder);
            }
        }

    }
}