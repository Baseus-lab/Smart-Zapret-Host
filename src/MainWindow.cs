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
            public System.Windows.Shapes.Path Icon;
            public TextBlock Label;
            public int Index;
        }

        private sealed class DiagCardUi
        {
            public string Label;
            public Border Root;
            public Ellipse Dot;
            public TextBlock StatusBadge;
            public TextBlock DetailText;
            public Border BadgeBorder;
        }

        private sealed class DnsRowUi
        {
            public string Title;
            public string Primary;
            public string Secondary;
            public TextBlock PingText;
            public Border PingBadge;
        }

        private sealed class StatusSnapshot
        {
            public bool ZapretRunning;
            public bool HostsActive;
            public bool TgRunning;
            public string DnsSummary;
            public TimeSpan? Uptime;
        }

        // Core UI references
        private TextBlock _lblPageTitle, _lblPageSub, _lblToast;
        private Border _toastBanner;
        private TranslateTransform _toastSlide;
        private Border _navIndicator;
        private TranslateTransform _navIndicatorMove;
        private SnowCanvas _snow;

        // Sidebar status pill
        private Ellipse _sideStatusDot;
        private TextBlock _sideStatusText;

        // Overview hero & status cards
        private Border _powerOrb;
        private System.Windows.Shapes.Path _powerOrbIcon;
        private DropShadowEffect _powerOrbGlow;
        private TextBlock _lblHeroStatus, _lblHeroSub, _lblUptime;
        private TextBlock _stZap, _stHosts, _stDns, _stTg;
        private Ellipse _dotZap, _dotHosts, _dotDns, _dotTg;
        private Button _btnTgCard, _btnTgStart, _btnTgStop;
        private DarkCombo _cmbHomeProf;

        // Zapret & Lists page
        private DarkCombo _cmbProf, _cmbUserList;
        private TextBox _txtAltName, _txtAltArgs, _txtUserListContent;
        private Button _btnDelProf;

        // Hosts / DNS / TG / Diagnostics / Log / Settings
        private TextBox _txtUserHosts, _txtDns1, _txtDns2, _txtWorker, _txtRepo, _txtLogSearch;
        private DarkCombo _cmbAdap;
        private ToggleSwitch _swAuto, _swMin, _swSnow;
        private StackPanel _logItemsPanel;
        private readonly List<DiagCardUi> _diagCards = new List<DiagCardUi>();
        private readonly List<DnsRowUi> _dnsRows = new List<DnsRowUi>();
        private readonly Dictionary<string, NavEntry> _navEntries = new Dictionary<string, NavEntry>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private readonly Dictionary<string, Border> _logFilterPills = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _accentSwatches = new Dictionary<string, Border>();

        private string _activePage = "Overview";
        private string _activeLogFilter = "ALL";
        private string _lastDiagReport = "";

        // System tray & timers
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
            UiTheme.ApplyAccent(SettingsManager.Current.AccentTheme);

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
            Width = 1040;
            Height = 680;
            MinWidth = 900;
            MinHeight = 600;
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
                else if (_tray != null)
                {
                    _tray.Visible = false;
                }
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
            _tmrToast.Tick += delegate
            {
                HideToast();
                _tmrToast.Stop();
            };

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
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // === LEFT SIDEBAR ===
            Border sidebar = new Border
            {
                Background = UiTheme.BgSidebar,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(14, 18, 14, 16)
            };
            Grid sideGrid = new Grid();
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Brand header (draggable)
            Grid brandBar = new Grid { Background = Brushes.Transparent, Margin = new Thickness(4, 2, 4, 20) };
            brandBar.MouseLeftButtonDown += OnHeaderDrag;
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(10),
                Background = UiTheme.AccentSoftBg,
                BorderBrush = UiTheme.Accent,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 11, 0),
                Child = Icons.Make(Icons.Shield, 18, UiTheme.Accent, 2.0)
            };
            StackPanel brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock
            {
                Text = "Smart Zapret",
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.TextPrimary
            });
            brandText.Children.Add(new TextBlock
            {
                Text = "Desktop Client · " + Engine.AppVersion,
                FontSize = 11,
                Foreground = UiTheme.TextSecondary
            });
            brandRow.Children.Add(logoBox);
            brandRow.Children.Add(brandText);
            brandBar.Children.Add(brandRow);
            Grid.SetRow(brandBar, 0);
            sideGrid.Children.Add(brandBar);

            // Navigation items with animated left accent indicator
            Grid navHost = new Grid();
            _navIndicatorMove = new TranslateTransform(0, 0);
            _navIndicator = new Border
            {
                Width = 3,
                Height = 20,
                CornerRadius = new CornerRadius(2),
                Background = UiTheme.Accent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 0, 0),
                RenderTransform = _navIndicatorMove
            };
            StackPanel navList = new StackPanel();
            string[][] navItems = new string[][]
            {
                new string[] { "Overview", "Главная", Icons.Home },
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

            // Bottom sidebar live status badge
            Border sideFooter = new Border
            {
                Background = UiTheme.BgCard,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 10, 12, 10),
                Cursor = Cursors.Hand
            };
            StackPanel sfSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _sideStatusDot = new Ellipse { Width = 8, Height = 8, Fill = UiTheme.Warning, Margin = new Thickness(0, 0, 9, 0) };
            _sideStatusText = new TextBlock { Text = "Проверка...", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary };
            sfSp.Children.Add(_sideStatusDot);
            sfSp.Children.Add(_sideStatusText);
            sideFooter.Child = sfSp;
            sideFooter.MouseLeftButtonUp += delegate { SwitchPage("Overview", true); };
            Grid.SetRow(sideFooter, 2);
            sideGrid.Children.Add(sideFooter);

            sidebar.Child = sideGrid;
            Grid.SetColumn(sidebar, 0);
            mainGrid.Children.Add(sidebar);

            // === RIGHT CONTENT AREA ===
            Grid rightArea = new Grid();
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
            rightArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top titlebar
            Grid topBar = new Grid
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(26, 0, 18, 0)
            };
            topBar.MouseLeftButtonDown += OnHeaderDrag;

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            _lblPageTitle = new TextBlock { Text = "Главная", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = UiTheme.TextPrimary };
            _lblPageSub = new TextBlock { Text = "Центр управления обходом DPI и маршрутами", FontSize = 11.5, Foreground = UiTheme.TextSecondary };
            titleStack.Children.Add(_lblPageTitle);
            titleStack.Children.Add(_lblPageSub);
            topBar.Children.Add(titleStack);

            // Window controls (Minimize to taskbar, Close to tray)
            StackPanel winBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button btnMin = CreateWindowBtn("—", false);
            btnMin.ToolTip = "Свернуть";
            btnMin.Click += delegate { WindowState = WindowState.Minimized; };
            Button btnClose = CreateWindowBtn("✕", true);
            btnClose.ToolTip = "Свернуть в системный трей";
            btnClose.Margin = new Thickness(6, 0, 0, 0);
            btnClose.Click += delegate { HideToTray(); };
            winBtns.Children.Add(btnMin);
            winBtns.Children.Add(btnClose);
            topBar.Children.Add(winBtns);

            Grid.SetRow(topBar, 0);
            rightArea.Children.Add(topBar);

            // Page host inside ScrollViewer
            Grid pageHost = new Grid { Margin = new Thickness(26, 6, 26, 22) };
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

            // === FLOATING TOAST NOTIFICATION ===
            _toastSlide = new TranslateTransform(0, 20);
            _lblToast = new TextBlock
            {
                Foreground = UiTheme.TextPrimary,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420
            };
            _toastBanner = new Border
            {
                Background = UiTheme.Brush(245, 16, 20, 30),
                BorderBrush = UiTheme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 9, 14, 9),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 24, 20),
                Visibility = Visibility.Collapsed,
                Opacity = 0,
                RenderTransform = _toastSlide,
                Child = _lblToast
            };
            _toastBanner.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 20, ShadowDepth = 4, Opacity = 0.6 };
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

        private Button CreateWindowBtn(string symbol, bool isClose)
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
            tr.Setters.Add(new Setter(Border.BackgroundProperty, isClose ? UiTheme.Brush(255, 185, 36, 52) : UiTheme.BgCardHover, "bd"));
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
            System.Windows.Shapes.Path ic = Icons.Make(iconData, 16, UiTheme.TextSecondary, 1.8);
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

            Border row = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 0, 10, 0),
                Margin = new Thickness(4, 2, 0, 2),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = sp
            };

            NavEntry entry = new NavEntry { Key = key, Row = row, Icon = ic, Label = lbl, Index = index };
            row.MouseEnter += delegate
            {
                if (_activePage != key)
                {
                    row.Background = UiTheme.BgCard;
                    lbl.Foreground = UiTheme.TextPrimary;
                }
            };
            row.MouseLeave += delegate
            {
                if (_activePage != key)
                {
                    row.Background = Brushes.Transparent;
                    lbl.Foreground = UiTheme.TextSecondary;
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
                    DoubleAnimation move = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(200));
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
                kv.Value.Row.Background = active ? UiTheme.AccentSoftBg : Brushes.Transparent;
                kv.Value.Label.Foreground = active ? UiTheme.TextPrimary : UiTheme.TextSecondary;
                kv.Value.Label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                kv.Value.Icon.Stroke = active ? UiTheme.Accent : UiTheme.TextSecondary;
            }
            _navIndicator.Background = UiTheme.Accent;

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
            if (key == "Overview") return "Быстрое управление защитой, маршрутами и статусом сервисов";
            if (key == "Zapret") return "Управление профилями winws2 и пользовательскими списками доменов";
            if (key == "Smart Hosts") return "Подбор быстрых IP через TLS/SNI и управление файлом hosts";
            if (key == "DNS Manager") return "Замер задержки и переключение DNS-серверов с безопасным откатом";
            if (key == "Telegram Proxy") return "Локальный WebSocket-прокси 127.0.0.1:1080 с проверкой SHA-256";
            if (key == "Diagnostics") return "Визуальная проверка доступности ключевых сервисов и API";
            if (key == "Activity Log") return "История действий приложения с фильтрацией и поиском";
            if (key == "Settings") return "Персонализация интерфейса, снежинки, адаптеры и автозапуск";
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
                string nv = await Engine.CheckUpdateAsync();
                if (!String.IsNullOrEmpty(nv) && !_allowClose)
                    Dispatcher.BeginInvoke((Action)delegate { if (!_allowClose) Toast("Доступно обновление: " + nv + " (см. О приложении)"); });
            });
        }

        private void AddPage(Grid host, string key, UIElement page)
        {
            page.Visibility = Visibility.Collapsed;
            host.Children.Add(page);
            _pages[key] = page;
        }

        // ============================================================
        // 1. OVERVIEW PAGE (Desktop Client Hero + 4 Cards + AutoTune)
        // ============================================================
        private void BuildOverviewPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Hero Connection Card
            Grid heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _powerOrbGlow = new DropShadowEffect
            {
                Color = UiTheme.AccentColor,
                BlurRadius = 24,
                ShadowDepth = 0,
                Opacity = 0.45
            };
            _powerOrbIcon = Icons.Make(Icons.Power, 30, UiTheme.Accent, 2.3);
            _powerOrb = new Border
            {
                Width = 76,
                Height = 76,
                CornerRadius = new CornerRadius(38),
                Background = UiTheme.Brush(255, 13, 18, 28),
                BorderBrush = UiTheme.Accent,
                BorderThickness = new Thickness(2.2),
                Cursor = Cursors.Hand,
                Effect = _powerOrbGlow,
                Child = _powerOrbIcon,
                Margin = new Thickness(4, 2, 22, 2)
            };
            _powerOrb.MouseEnter += delegate { _powerOrb.Opacity = 0.90; };
            _powerOrb.MouseLeave += delegate { _powerOrb.Opacity = 1.0; };
            _powerOrb.MouseLeftButtonUp += async delegate { await ToggleZapretFlowAsync(); };
            Grid.SetColumn(_powerOrb, 0);
            heroGrid.Children.Add(_powerOrb);

            StackPanel heroInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _lblHeroStatus = new TextBlock { Text = "Защита отключена", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = UiTheme.TextPrimary };
            _lblHeroSub = new TextBlock { Text = "Нажмите на кнопку слева, чтобы запустить выбранный профиль", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 8) };
            _lblUptime = new TextBlock { Text = "Сессия не активна", FontSize = 11.5, Foreground = UiTheme.TextMuted };
            heroInfo.Children.Add(_lblHeroStatus);
            heroInfo.Children.Add(_lblHeroSub);
            heroInfo.Children.Add(_lblUptime);
            Grid.SetColumn(heroInfo, 1);
            heroGrid.Children.Add(heroInfo);

            StackPanel heroRight = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            heroRight.Children.Add(new TextBlock { Text = "Активный профиль", FontSize = 11, Foreground = UiTheme.TextMuted, Margin = new Thickness(2, 0, 0, 5) });
            _cmbHomeProf = new DarkCombo(240, 34);
            _cmbHomeProf.SetItems(Engine.GetProfiles());
            _cmbHomeProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbHomeProf.SelectedIndex < 0) _cmbHomeProf.SelectedIndex = 0;
            _cmbHomeProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbHomeProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbHomeProf.SelectedItem);
            };
            heroRight.Children.Add(_cmbHomeProf);
            Grid.SetColumn(heroRight, 2);
            heroGrid.Children.Add(heroRight);

            page.Children.Add(UiFactory.Card(heroGrid, new Thickness(0, 0, 0, 14), 22));

            // 2x2 Status & Quick Action Grid
            UniformGrid ug = new UniformGrid { Columns = 2 };
            ug.Children.Add(MakeOverviewCard(
                "Zapret DPI Engine",
                "Фильтрация пакетов через winws2",
                out _stZap, out _dotZap,
                "Переключить", Icons.Power,
                async delegate { await ToggleZapretFlowAsync(); },
                new Thickness(0, 0, 7, 14)));

            ug.Children.Add(MakeOverviewCard(
                "Smart Hosts",
                "Быстрые IP-маршруты с TLS/SNI",
                out _stHosts, out _dotHosts,
                "Обновить IP", Icons.Globe,
                async delegate
                {
                    await Guard(async delegate
                    {
                        Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                        RefreshStat();
                    });
                },
                new Thickness(7, 0, 0, 14)));

            ug.Children.Add(MakeOverviewCard(
                "DNS Серверы",
                "Быстрый пресет Cloudflare / Quad9",
                out _stDns, out _dotDns,
                "1.1.1.1 / 9.9.9.9", Icons.Compass,
                async delegate
                {
                    await Guard(async delegate
                    {
                        await Task.Run(delegate { Engine.SetDns("1.1.1.1", "9.9.9.9"); });
                        Toast("DNS применены (Cloudflare / Quad9)");
                        RefreshStat();
                    });
                },
                new Thickness(0, 0, 7, 14)));

            Border tgCard = MakeOverviewCard(
                "Telegram Proxy",
                "Локальный WebSocket-туннель 1080",
                out _stTg, out _dotTg,
                "Запустить", Icons.Send,
                async delegate { await Guard(ToggleTgProxyFlowAsync); },
                new Thickness(7, 0, 0, 14),
                out _btnTgCard);
            ug.Children.Add(tgCard);
            page.Children.Add(ug);

            // AutoTune Card
            Grid autoGrid = new Grid();
            StackPanel autoLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            autoLeft.Children.Add(new TextBlock { Text = "Умная автонастройка сети", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            autoLeft.Children.Add(new TextBlock { Text = "Проверка конфликтов, списков, UDP DNS, TLS/SNI Hosts и доступности узлов", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
            Button btnAuto = UiFactory.ActionButton("Запустить AutoTune", 195, 38, UiTheme.Brush(255, 16, 163, 117), UiTheme.Success, Icons.Sparkles);
            btnAuto.HorizontalAlignment = HorizontalAlignment.Right;
            btnAuto.Click += async delegate
            {
                await Guard(async delegate
                {
                    string res = await Engine.AutoTuneAsync(new Progress<string>(delegate(string m) { Toast(m); }));
                    Toast(res);
                    RefreshStat();
                });
            };
            autoGrid.Children.Add(autoLeft);
            autoGrid.Children.Add(btnAuto);
            page.Children.Add(UiFactory.Card(autoGrid, new Thickness(0), 18));

            AddPage(host, "Overview", page);
        }

        private Border MakeOverviewCard(string title, string desc, out TextBlock statusLbl, out Ellipse dot, string btnText, string icon, Action onClick, Thickness margin)
        {
            Button unused;
            return MakeOverviewCard(title, desc, out statusLbl, out dot, btnText, icon, onClick, margin, out unused);
        }

        private Border MakeOverviewCard(string title, string desc, out TextBlock statusLbl, out Ellipse dot, string btnText, string icon, Action onClick, Thickness margin, out Button btnOut)
        {
            StackPanel sp = new StackPanel();
            Grid head = new Grid();
            head.Children.Add(new TextBlock { Text = title, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
            Border pill = UiFactory.StatusPill("Проверка...", UiTheme.TextMutedColor, out statusLbl, out dot);
            pill.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(pill);

            sp.Children.Add(head);
            sp.Children.Add(new TextBlock { Text = desc, FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 8, 0, 14) });

            btnOut = UiFactory.ActionButton(btnText, 0, 34, UiTheme.BgCardHover, UiTheme.BorderBright, icon);
            btnOut.HorizontalAlignment = HorizontalAlignment.Left;
            btnOut.Click += delegate { onClick(); };
            sp.Children.Add(btnOut);

            return UiFactory.Card(sp, margin, 18);
        }

        // ============================================================
        // 2. ZAPRET & ALTS PAGE (Profiles + Editor + User Lists)
        // ============================================================
        private void BuildZapretPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Profile Control Card
            StackPanel pCtrl = new StackPanel();
            pCtrl.Children.Add(new TextBlock { Text = "Выбор и запуск профиля (Альта)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            StackPanel row1 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 12) };
            _cmbProf = new DarkCombo(290, 34);
            _cmbProf.SetItems(Engine.GetProfiles());
            _cmbProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbProf.SelectedIndex < 0) _cmbProf.SelectedIndex = 0;
            _cmbProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbProf.SelectedItem);
            };

            Button bStart = UiFactory.ActionButton("Запустить", 122, 34, UiTheme.AccentDark, UiTheme.Accent, Icons.Bolt);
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

            Button bStop = UiFactory.ActionButton("Остановить", 122, 34, UiTheme.Brush(255, 130, 30, 44), UiTheme.Danger);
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

            _btnDelProf = UiFactory.ActionButton("Удалить", 104, 34, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Trash);
            _btnDelProf.Margin = new Thickness(8, 0, 0, 0);
            _btnDelProf.Click += delegate
            {
                string prof = _cmbProf.SelectedItem;
                if (!Engine.IsCustomProfile(prof))
                {
                    Toast("Встроенный профиль нельзя удалить", true);
                    return;
                }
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
            Button bFixLists = UiFactory.ActionButton("Обновить системные списки (Twitch, Steam, AI, GitHub)", 0, 34, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Refresh);
            bFixLists.Click += async delegate
            {
                await Guard(async delegate
                {
                    await Task.Run(delegate { Engine.FixLists(); });
                    LoadSelectedUserList();
                    Toast("Списки доменов обновлены");
                });
            };
            Button bLoadToEdit = UiFactory.ActionButton("Загрузить текущий в редактор", 0, 34, UiTheme.BgCardHover, UiTheme.BorderBright);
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
            page.Children.Add(UiFactory.Card(pCtrl, new Thickness(0, 0, 0, 14), 18));

            // Custom Profile Editor Card
            StackPanel pEd = new StackPanel();
            pEd.Children.Add(new TextBlock { Text = "Редактор пользовательского профиля (winws2)", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, Margin = new Thickness(0, 0, 0, 10) });
            StackPanel edRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            _txtAltName = UiFactory.DarkInput("MyCustomAlt", 260, 34);
            Button bSaveAlt = UiFactory.ActionButton("Сохранить профиль", 160, 34, UiTheme.AccentDark, UiTheme.Accent);
            bSaveAlt.Margin = new Thickness(10, 0, 0, 0);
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
                0, 78, true, true);
            pEd.Children.Add(edRow);
            pEd.Children.Add(_txtAltArgs);
            page.Children.Add(UiFactory.Card(pEd, new Thickness(0, 0, 0, 14), 18));

            // User Domain Lists Editor Card
            StackPanel pLists = new StackPanel();
            Grid listHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            listHead.Children.Add(new TextBlock { Text = "Пользовательские списки доменов", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
            StackPanel listTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _cmbUserList = new DarkCombo(220, 32);
            _cmbUserList.SetItems(new string[] { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" });
            _cmbUserList.SelectedIndex = 0;
            _cmbUserList.SelectionChanged += delegate { LoadSelectedUserList(); };
            Button bSaveList = UiFactory.ActionButton("Сохранить список", 150, 32, UiTheme.BgCardHover, UiTheme.BorderBright);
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
            listHead.Children.Add(listTools);
            _txtUserListContent = UiFactory.DarkInput("", 0, 110, true, true);
            LoadSelectedUserList();
            pLists.Children.Add(listHead);
            pLists.Children.Add(_txtUserListContent);
            page.Children.Add(UiFactory.Card(pLists, new Thickness(0), 18));

            UpdateDeleteProfileButton();
            AddPage(host, "Zapret", page);
        }

        private void LoadSelectedUserList()
        {
            if (_txtUserListContent == null || _cmbUserList == null) return;
            string file = _cmbUserList.SelectedItem ?? "list-general-user.txt";
            _txtUserListContent.Text = Engine.GetUserList(file);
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
            topCard.Children.Add(new TextBlock { Text = "Автоподбор маршрутов с валидацией TLS/SNI", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            topCard.Children.Add(new TextBlock { Text = "Проверяет реальное TLS-рукопожатие и X.509 сертификат, сохраняет рабочий IP при малых колебаниях пинга.", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 14), TextWrapping = TextWrapping.Wrap });

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bApply = UiFactory.ActionButton("Проверить TLS/SNI и обновить Hosts", 0, 36, UiTheme.AccentDark, UiTheme.Accent, Icons.Globe);
            bApply.Click += async delegate
            {
                await Guard(async delegate
                {
                    Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                    RefreshStat();
                });
            };

            Button bBackupDir = UiFactory.ActionButton("Папка бэкапов", 0, 36, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Folder);
            bBackupDir.Margin = new Thickness(10, 0, 0, 0);
            bBackupDir.Click += delegate
            {
                try { Process.Start("explorer.exe", Engine.GetHostsBackupDirectory()); }
                catch (Exception ex) { Toast(ex.Message, true); }
            };

            Button bRollback = UiFactory.ActionButton("Откатить Hosts и DNS", 0, 36, UiTheme.Brush(255, 130, 30, 44), UiTheme.Danger);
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
            page.Children.Add(UiFactory.Card(topCard, new Thickness(0, 0, 0, 14), 18));

            StackPanel userCard = new StackPanel();
            userCard.Children.Add(new TextBlock { Text = "Пользовательские записи Hosts", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            userCard.Children.Add(new TextBlock { Text = "Формат: IP домен (по одной записи на строку). Добавляются внутрь управляемого блока.", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 10) });
            _txtUserHosts = UiFactory.DarkInput(Engine.GetUserHosts(), 0, 165, true, true);
            Button bSaveH = UiFactory.ActionButton("Сохранить и применить свои хосты", 0, 34, UiTheme.BgCardHover, UiTheme.BorderBright);
            bSaveH.HorizontalAlignment = HorizontalAlignment.Left;
            bSaveH.Margin = new Thickness(0, 10, 0, 0);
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
            page.Children.Add(UiFactory.Card(userCard, new Thickness(0), 18));

            AddPage(host, "Smart Hosts", page);
        }

        // ============================================================
        // 4. DNS MANAGER PAGE (Live UDP Ping Benchmark + Custom DNS)
        // ============================================================
        private void BuildDnsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel presetsCard = new StackPanel();
            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.Children.Add(new TextBlock { Text = "Пресеты DNS-серверов", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
            StackPanel headBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bBench = UiFactory.ActionButton("Протестировать пинг всех DNS", 0, 32, UiTheme.AccentDark, UiTheme.Accent, Icons.Activity);
            bBench.Click += async delegate { await BenchmarkAllDnsAsync(); };
            Button bDhcp = UiFactory.ActionButton("Сбросить на Авто (DHCP)", 0, 32, UiTheme.Brush(255, 130, 30, 44), UiTheme.Danger);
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
                left.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
                left.Children.Add(new TextBlock { Text = d1 + "  /  " + d2, FontSize = 11.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 0) });

                StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                TextBlock pingLbl = new TextBlock { Text = "—", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextMuted };
                Border pingBadge = new Border
                {
                    Background = UiTheme.BgInput,
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 10, 0),
                    Child = pingLbl
                };
                Button bUse = UiFactory.ActionButton("Применить", 104, 30, UiTheme.BgCardHover, UiTheme.BorderBright);
                bUse.Click += async delegate
                {
                    await Guard(async delegate
                    {
                        await Task.Run(delegate { Engine.SetDns(d1, d2); });
                        Toast("Применён " + title);
                        RefreshStat();
                    });
                };
                right.Children.Add(pingBadge);
                right.Children.Add(bUse);

                rowGrid.Children.Add(left);
                rowGrid.Children.Add(right);

                Border itemBorder = new Border
                {
                    Background = UiTheme.BgInput,
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = rowGrid
                };
                presetsCard.Children.Add(itemBorder);
                _dnsRows.Add(new DnsRowUi { Title = title, Primary = d1, Secondary = d2, PingText = pingLbl, PingBadge = pingBadge });
            }
            page.Children.Add(UiFactory.Card(presetsCard, new Thickness(0, 0, 0, 14), 18));

            // Custom IPv4 DNS Card
            StackPanel customCard = new StackPanel();
            customCard.Children.Add(new TextBlock { Text = "Свой IPv4 DNS", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, Margin = new Thickness(0, 0, 0, 10) });
            StackPanel cRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtDns1 = UiFactory.DarkInput("1.1.1.1", 180, 34, false, true);
            _txtDns2 = UiFactory.DarkInput("1.0.0.1", 180, 34, false, true);
            _txtDns2.Margin = new Thickness(10, 0, 0, 0);
            Button bApplyCustom = UiFactory.ActionButton("Назначить свой DNS", 175, 34, UiTheme.BgCardHover, UiTheme.BorderBright);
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
            page.Children.Add(UiFactory.Card(customCard, new Thickness(0), 18));

            AddPage(host, "DNS Manager", page);
        }

        private async Task BenchmarkAllDnsAsync()
        {
            await Guard(async delegate
            {
                Toast("Замер UDP-задержки всех DNS-серверов...");
                foreach (DnsRowUi row in _dnsRows)
                {
                    row.PingText.Text = "...";
                    row.PingText.Foreground = UiTheme.TextSecondary;
                }
                Task<int>[] tasks = _dnsRows.Select(delegate(DnsRowUi r)
                {
                    return Engine.PingDnsAsync(r.Primary, "example.com", 1400);
                }).ToArray();
                int[] results = await Task.WhenAll(tasks);
                int bestIdx = -1;
                int bestMs = Int32.MaxValue;
                for (int i = 0; i < _dnsRows.Count; i++)
                {
                    int ms = results[i];
                    DnsRowUi row = _dnsRows[i];
                    if (ms >= 0)
                    {
                        row.PingText.Text = ms + " мс";
                        row.PingText.Foreground = ms < 45 ? UiTheme.Success : (ms < 110 ? UiTheme.Warning : UiTheme.Danger);
                        if (ms < bestMs) { bestMs = ms; bestIdx = i; }
                    }
                    else
                    {
                        row.PingText.Text = "таймаут";
                        row.PingText.Foreground = UiTheme.Danger;
                    }
                }
                if (bestIdx >= 0) Toast("Самый быстрый DNS: " + _dnsRows[bestIdx].Title + " (" + bestMs + " мс)");
                else Toast("Ни один DNS не ответил по UDP:53", true);
            });
        }

        // ============================================================
        // 5. TELEGRAM PROXY PAGE (Start + Stop + Verify)
        // ============================================================
        private void BuildTelegramPage(Grid host)
        {
            StackPanel page = new StackPanel();
            StackPanel card = new StackPanel();

            card.Children.Add(new TextBlock { Text = "Локальный Telegram WebSocket Proxy (127.0.0.1:1080)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            card.Children.Add(new TextBlock { Text = "Официальный релиз " + Engine.TgProxyReleaseTag + " проверяется по SHA-256 и PE/MZ-заголовку перед запуском.", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 14) });

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            _btnTgStart = UiFactory.ActionButton("Запустить TG Proxy", 175, 36, UiTheme.AccentDark, UiTheme.Accent, Icons.Send);
            _btnTgStart.Click += async delegate { await Guard(StartTgProxyFlowAsync); };

            _btnTgStop = UiFactory.ActionButton("Остановить", 130, 36, UiTheme.Brush(255, 130, 30, 44), UiTheme.Danger);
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

            Button bVerify = UiFactory.ActionButton("Скачать / проверить " + Engine.TgProxyReleaseTag, 0, 36, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Refresh);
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

            btnRow.Children.Add(_btnTgStart);
            btnRow.Children.Add(_btnTgStop);
            btnRow.Children.Add(bVerify);
            card.Children.Add(btnRow);

            card.Children.Add(new TextBlock { Text = "Домен Cloudflare Worker (опционально, для совместимости settings.ini)", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 4, 0, 6) });
            StackPanel wRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtWorker = UiFactory.DarkInput(SettingsManager.Current.CfWorkerDomain, 380, 34);
            Button bSaveW = UiFactory.ActionButton("Сохранить", 115, 34, UiTheme.BgCardHover, UiTheme.BorderBright);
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

            page.Children.Add(UiFactory.Card(card, new Thickness(0), 20));
            AddPage(host, "Telegram Proxy", page);
        }

        // ============================================================
        // 6. DIAGNOSTICS PAGE (Visual 2x3 Service Cards, NOT Terminal)
        // ============================================================
        private void BuildDiagnosticsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            Grid topBar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel topBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bRun = UiFactory.ActionButton("Запустить диагностику сервисов", 0, 36, UiTheme.AccentDark, UiTheme.Accent, Icons.Activity);
            bRun.Click += async delegate { await RunVisualDiagnosticsAsync(); };

            Button bCopy = UiFactory.ActionButton("Копировать отчёт", 0, 36, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Copy);
            bCopy.Margin = new Thickness(10, 0, 0, 0);
            bCopy.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_lastDiagReport)) { Toast("Сначала запустите диагностику", true); return; }
                Clipboard.SetText(_lastDiagReport);
                Toast("Отчёт диагностики скопирован");
            };
            topBtns.Children.Add(bRun);
            topBtns.Children.Add(bCopy);
            topBar.Children.Add(topBtns);
            page.Children.Add(topBar);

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
                head.Children.Add(new TextBlock { Text = services[i][0], FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, VerticalAlignment = VerticalAlignment.Center });

                dc.BadgeBorder = UiFactory.StatusPill("Ожидание", UiTheme.TextMutedColor, out dc.StatusBadge, out dc.Dot);
                dc.BadgeBorder.HorizontalAlignment = HorizontalAlignment.Right;
                head.Children.Add(dc.BadgeBorder);

                sp.Children.Add(head);
                sp.Children.Add(new TextBlock { Text = services[i][1], FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 5, 0, 6) });
                dc.DetailText = new TextBlock { Text = "Нажмите «Запустить диагностику» для проверки", FontSize = 12, Foreground = UiTheme.TextSecondary, TextWrapping = TextWrapping.Wrap };
                sp.Children.Add(dc.DetailText);

                Thickness m = (i % 2 == 0) ? new Thickness(0, 0, 7, 12) : new Thickness(7, 0, 0, 12);
                dc.Root = UiFactory.Card(sp, m, 16);
                grid.Children.Add(dc.Root);
                _diagCards.Add(dc);
            }
            page.Children.Add(grid);

            TextBlock note = new TextBlock
            {
                Text = "Примечание: для The Isle проверяются HTTPS-службы каталога, EOS и Genoma; UDP-подключение к игровому серверу требует игрового клиента.",
                FontSize = 11.5,
                Foreground = UiTheme.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 4, 2, 0)
            };
            page.Children.Add(note);

            AddPage(host, "Diagnostics", page);
        }

        private async Task RunVisualDiagnosticsAsync()
        {
            await Guard(async delegate
            {
                foreach (DiagCardUi c in _diagCards)
                {
                    c.Dot.Fill = UiTheme.Accent;
                    c.StatusBadge.Text = "Проверка...";
                    c.DetailText.Text = "Выполняется HTTPS-запрос...";
                    c.DetailText.Foreground = UiTheme.TextSecondary;
                }
                Toast("Запущена параллельная диагностика 6 узлов...");

                ServiceCheckResult[] results = await Engine.DiagnoseServicesStructuredAsync(
                    new Progress<ServiceCheckResult>(delegate(ServiceCheckResult r)
                    {
                        DiagCardUi card = _diagCards.FirstOrDefault(delegate(DiagCardUi x) { return x.Label == r.Label; });
                        if (card == null) return;
                        card.Dot.Fill = r.Ok ? UiTheme.Success : UiTheme.Danger;
                        card.StatusBadge.Text = r.Ok ? ("HTTP " + r.StatusCode + " · " + r.ElapsedMs + " мс") : "Недоступен";
                        card.DetailText.Text = r.Summary;
                        card.DetailText.Foreground = r.Ok ? UiTheme.TextPrimary : UiTheme.Brush(255, 248, 130, 130);
                    }));

                int okCount = results.Count(delegate(ServiceCheckResult r) { return r != null && r.Ok; });
                _lastDiagReport = String.Join(Environment.NewLine, results.Where(delegate(ServiceCheckResult r) { return r != null; })
                    .Select(delegate(ServiceCheckResult r) { return r.Label + ": " + r.Summary; }).ToArray());
                Toast("Диагностика завершена: доступно " + okCount + " из " + results.Length);
            });
        }

        // ============================================================
        // 7. ACTIVITY LOG PAGE (Styled Visual Rows + Search + Pills)
        // ============================================================
        private void BuildLogPage(Grid host)
        {
            StackPanel page = new StackPanel();

            Grid toolbar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            StackPanel filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[] levels = new string[] { "ALL", "INFO", "WARN", "ERROR" };
            foreach (string lv in levels)
            {
                string cap = lv;
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 6, 0),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = lv, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary }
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
            _txtLogSearch = UiFactory.DarkInput("", 210, 32);
            _txtLogSearch.ToolTip = "Поиск по журналу";
            _txtLogSearch.TextChanged += delegate { RefreshLog(); };
            Button bCopyLog = UiFactory.ActionButton("Копировать", 122, 32, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Copy);
            bCopyLog.Margin = new Thickness(8, 0, 0, 0);
            bCopyLog.Click += delegate
            {
                string dump = GetFilteredLogText();
                Clipboard.SetText(dump);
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
                Height = 430,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _logItemsPanel
            };
            page.Children.Add(UiFactory.Card(logScroll, new Thickness(0), 12));

            AddPage(host, "Activity Log", page);
        }

        private void UpdateLogFilterPills()
        {
            foreach (KeyValuePair<string, Border> kv in _logFilterPills)
            {
                bool active = kv.Key == _activeLogFilter;
                kv.Value.Background = active ? UiTheme.AccentSoftBg : UiTheme.BgCard;
                kv.Value.BorderBrush = active ? UiTheme.Accent : UiTheme.BorderSubtle;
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
        // 8. SETTINGS PAGE (Themes + Snow + Adapters + Toggles)
        // ============================================================
        private void BuildSettingsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Appearance Card (Accent + Snowflakes)
            StackPanel appCard = new StackPanel();
            appCard.Children.Add(new TextBlock { Text = "Внешний вид и персонализация", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, Margin = new Thickness(0, 0, 0, 12) });

            Grid snowRow = MakeSettingToggleRow("Анимация снежинок на фоне", "Плавный лёгкий снегопад поверх чёрного интерфейса (при сворачивании в трей ставится на паузу)", SettingsManager.Current.SnowEnabled, out _swSnow);
            _swSnow.Toggled += delegate(bool on)
            {
                SettingsManager.Current.SnowEnabled = on;
                SettingsManager.Save();
                if (_snow != null) _snow.SetEnabled(on);
                Toast(on ? "Снежинки включены" : "Снежинки отключены");
            };
            appCard.Children.Add(snowRow);

            appCard.Children.Add(new TextBlock { Text = "Акцентный цвет клиента", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, Margin = new Thickness(0, 14, 0, 8) });
            StackPanel swatches = new StackPanel { Orientation = Orientation.Horizontal };
            string[][] themes = new string[][]
            {
                new string[] { "Cyan", "Неон Циан", "#38BDF8" },
                new string[] { "Emerald", "Изумруд", "#34D399" },
                new string[] { "Violet", "Аметист", "#A78BFA" },
                new string[] { "Crimson", "Рубин", "#FB7185" }
            };
            _accentSwatches.Clear();
            foreach (string[] th in themes)
            {
                string key = th[0];
                string label = th[1];
                Color c = (Color)ColorConverter.ConvertFromString(th[2]);
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = UiTheme.Brush(c), Margin = new Thickness(0, 0, 8, 0) });
                sp.Children.Add(new TextBlock { Text = label, FontSize = 12.5, Foreground = UiTheme.TextPrimary });
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 7, 14, 7),
                    Margin = new Thickness(0, 0, 10, 0),
                    Background = UiTheme.BgInput,
                    BorderThickness = new Thickness(1.5),
                    Cursor = Cursors.Hand,
                    Child = sp
                };
                chip.MouseLeftButtonUp += delegate
                {
                    SettingsManager.Current.AccentTheme = key;
                    SettingsManager.Save();
                    UiTheme.ApplyAccent(key);
                    UpdateAccentSwatches();
                    SwitchPage(_activePage, false);
                    RefreshStat();
                    if (_swAuto != null) _swAuto.RefreshTheme();
                    if (_swMin != null) _swMin.RefreshTheme();
                    if (_swSnow != null) _swSnow.RefreshTheme();
                    Toast("Акцентная тема изменена: " + label);
                };
                _accentSwatches[key] = chip;
                swatches.Children.Add(chip);
            }
            UpdateAccentSwatches();
            appCard.Children.Add(swatches);
            page.Children.Add(UiFactory.Card(appCard, new Thickness(0, 0, 0, 14), 18));

            // Network & Startup Card
            StackPanel sysCard = new StackPanel();
            sysCard.Children.Add(new TextBlock { Text = "Сеть и система", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, Margin = new Thickness(0, 0, 0, 12) });

            sysCard.Children.Add(new TextBlock { Text = "Сетевой адаптер для DNS Manager", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            StackPanel adapRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            _cmbAdap = new DarkCombo(350, 34);
            RefreshAdapterList(true);
            _cmbAdap.SelectionChanged += delegate
            {
                if (_suppressAdapterSave) return;
                SettingsManager.Current.SelectedAdapter = _cmbAdap.SelectedIndex == 0 ? "" : _cmbAdap.SelectedItem;
                SettingsManager.Save();
                RefreshStat();
            };
            Button bRefAdap = UiFactory.ActionButton("Обновить", 110, 34, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Refresh);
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
                try
                {
                    Engine.SetAutostart(on);
                    Toast(on ? "Автозапуск включён" : "Автозапуск отключён");
                }
                catch (Exception ex)
                {
                    _swAuto.SetState(!on, false);
                    Toast(ex.Message, true);
                }
            };
            sysCard.Children.Add(autoRow);

            Grid minRow = MakeSettingToggleRow("Сворачивать в трей при запуске", "Окно не будет мешать при открытии программы", SettingsManager.Current.StartMinimized, out _swMin);
            minRow.Margin = new Thickness(0, 12, 0, 16);
            _swMin.Toggled += delegate(bool on)
            {
                SettingsManager.Current.StartMinimized = on;
                SettingsManager.Save();
            };
            sysCard.Children.Add(minRow);

            sysCard.Children.Add(new TextBlock { Text = "URL репозитория обновлений (GitHub)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 0, 0, 6) });
            StackPanel repoRow = new StackPanel { Orientation = Orientation.Horizontal };
            _txtRepo = UiFactory.DarkInput(SettingsManager.Current.RepoUrl, 450, 34);
            Button bSaveRepo = UiFactory.ActionButton("Сохранить", 115, 34, UiTheme.BgCardHover, UiTheme.BorderBright);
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

            page.Children.Add(UiFactory.Card(sysCard, new Thickness(0), 18));
            AddPage(host, "Settings", page);
        }

        private Grid MakeSettingToggleRow(string title, string subtitle, bool initial, out ToggleSwitch swOut)
        {
            Grid g = new Grid();
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 60, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary });
            sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            swOut = new ToggleSwitch(initial);
            swOut.HorizontalAlignment = HorizontalAlignment.Right;
            swOut.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(sp);
            g.Children.Add(swOut);
            return g;
        }

        private void UpdateAccentSwatches()
        {
            string cur = SettingsManager.Current.AccentTheme ?? "Cyan";
            foreach (KeyValuePair<string, Border> kv in _accentSwatches)
            {
                bool active = kv.Key.Equals(cur, StringComparison.OrdinalIgnoreCase);
                kv.Value.BorderBrush = active ? UiTheme.Accent : UiTheme.BorderSubtle;
                kv.Value.Background = active ? UiTheme.AccentSoftBg : UiTheme.BgInput;
            }
        }

        // ============================================================
        // 9. ABOUT PAGE
        // ============================================================
        private void BuildAboutPage(Grid host)
        {
            StackPanel page = new StackPanel();
            StackPanel card = new StackPanel();

            StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            Border badge = new Border
            {
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(14),
                Background = UiTheme.AccentSoftBg,
                BorderBrush = UiTheme.Accent,
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 16, 0),
                Child = Icons.Make(Icons.Shield, 26, UiTheme.Accent, 2.0)
            };
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = "Smart-Zapret-Host " + Engine.AppVersion, FontSize = 19, FontWeight = FontWeights.Bold, Foreground = UiTheme.TextPrimary });
            info.Children.Add(new TextBlock { Text = "Desktop Edition · Windows 10 / 11 (x64)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(badge);
            head.Children.Add(info);
            card.Children.Add(head);

            card.Children.Add(new TextBlock
            {
                Text = "Единый десктопный центр управления обходом DPI (winws2), Smart Hosts с проверкой TLS/SNI, транзакционным DNS Manager, локальным Telegram WebSocket Proxy и визуальной диагностикой узлов.",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            });

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bGit = UiFactory.ActionButton("Открыть GitHub", 170, 36, UiTheme.AccentDark, UiTheme.Accent, Icons.Globe);
            bGit.Click += delegate { try { Process.Start(SettingsManager.Current.RepoUrl); } catch { } };

            Button bUpd = UiFactory.ActionButton("Проверить обновления", 195, 36, UiTheme.BgCardHover, UiTheme.BorderBright, Icons.Refresh);
            bUpd.Margin = new Thickness(10, 0, 0, 0);
            bUpd.Click += async delegate
            {
                await Guard(async delegate
                {
                    Toast("Проверка обновлений...");
                    string nv = await Engine.CheckUpdateAsync();
                    if (!String.IsNullOrEmpty(nv)) Toast("Доступна новая версия: " + nv);
                    else Toast("Установлена актуальная версия (" + Engine.AppVersion + ")");
                });
            };
            btns.Children.Add(bGit);
            btns.Children.Add(bUpd);
            card.Children.Add(btns);

            page.Children.Add(UiFactory.Card(card, new Thickness(0), 22));
            AddPage(host, "About", page);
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
                if (String.IsNullOrWhiteSpace(profile))
                {
                    Toast("Сначала выберите профиль", true);
                    return;
                }
                bool stopped = false;
                string error = null;
                bool ok = await Task.Run(delegate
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
            else
            {
                await StartTgProxyFlowAsync();
            }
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
            _toastBanner.BorderBrush = isError ? UiTheme.Danger : UiTheme.Accent;
            _toastBanner.Visibility = Visibility.Visible;

            DoubleAnimation fade = new DoubleAnimation(1, TimeSpan.FromMilliseconds(180));
            DoubleAnimation slide = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _toastBanner.BeginAnimation(UIElement.OpacityProperty, fade);
            _toastSlide.BeginAnimation(TranslateTransform.YProperty, slide);

            _tmrToast.Stop();
            _tmrToast.Start();
        }

        private void HideToast()
        {
            DoubleAnimation fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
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

                // Update Hero Power Orb & Window Border
                if (st.ZapretRunning)
                {
                    _powerOrb.BorderBrush = UiTheme.Success;
                    _powerOrbIcon.Stroke = UiTheme.Success;
                    _powerOrbGlow.Color = UiTheme.SuccessColor;
                    _powerOrbGlow.Opacity = 0.65;
                    _lblHeroStatus.Text = "Защита активна";
                    _lblHeroSub.Text = "Профиль: " + SettingsManager.Current.SelectedProfile;
                    _lblUptime.Text = st.Uptime.HasValue
                        ? String.Format("Аптайм сессии: {0:hh\\:mm\\:ss}", st.Uptime.Value)
                        : "Процесс winws2 работает в фоне";
                    _lblUptime.Foreground = UiTheme.Success;
                    _sideStatusDot.Fill = UiTheme.Success;
                    _sideStatusText.Text = "Zapret активен";
                    Win11Glass.UpdateBorderColor(this, UiTheme.SuccessColor);
                }
                else
                {
                    _powerOrb.BorderBrush = UiTheme.Accent;
                    _powerOrbIcon.Stroke = UiTheme.Accent;
                    _powerOrbGlow.Color = UiTheme.AccentColor;
                    _powerOrbGlow.Opacity = 0.35;
                    _lblHeroStatus.Text = "Защита отключена";
                    _lblHeroSub.Text = "Нажмите на кнопку слева для запуска " + SettingsManager.Current.SelectedProfile;
                    _lblUptime.Text = "Сессия не активна";
                    _lblUptime.Foreground = UiTheme.TextMuted;
                    _sideStatusDot.Fill = UiTheme.Warning;
                    _sideStatusText.Text = "Zapret остановлен";
                    Win11Glass.UpdateBorderColor(this, UiTheme.BorderSubtleColor);
                }

                // Update 4 Overview cards
                _stZap.Text = st.ZapretRunning ? "Активен" : "Остановлен";
                _dotZap.Fill = st.ZapretRunning ? UiTheme.Success : UiTheme.Warning;

                _stHosts.Text = st.HostsActive ? "Активны" : "Не применены";
                _dotHosts.Fill = st.HostsActive ? UiTheme.Success : UiTheme.TextMuted;

                _stDns.Text = st.DnsSummary;
                _dotDns.Fill = UiTheme.Accent;

                _stTg.Text = st.TgRunning ? "Работает (1080)" : "Выключен";
                _dotTg.Fill = st.TgRunning ? UiTheme.Success : UiTheme.TextMuted;
                if (_btnTgStop != null) _btnTgStop.IsEnabled = st.TgRunning;
            }
            catch (Exception ex)
            {
                Logger.Warn("UI", "Не удалось обновить состояние панели", ex.Message);
            }
            finally { _statusRefreshBusy = false; }
        }

        private void OnLoggerNewEntry(LogEntry entry)
        {
            QueueRefreshLog();
        }

        private void QueueRefreshLog()
        {
            if (_allowClose || !IsVisible) return;
            UIElement logPage;
            if (!_pages.TryGetValue("Activity Log", out logPage) || logPage.Visibility != Visibility.Visible) return;
            if (Interlocked.Exchange(ref _logRefreshQueued, 1) != 0) return;
            Dispatcher.BeginInvoke((Action)delegate
            {
                Interlocked.Exchange(ref _logRefreshQueued, 0);
                if (!_allowClose && IsVisible && logPage.Visibility == Visibility.Visible)
                    RefreshLog();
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
                Brush lvlBrush = e.Level == "ERROR" ? UiTheme.Danger : (e.Level == "WARN" ? UiTheme.Warning : UiTheme.Accent);
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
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
                    Background = UiTheme.BgBase,
                    BorderBrush = lvlBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 1, 6, 1),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Child = new TextBlock { Text = e.Level, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = lvlBrush }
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
                        Foreground = UiTheme.TextSecondary,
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
                    Background = UiTheme.BgInput,
                    BorderBrush = UiTheme.BorderSubtle,
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 0, 5),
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

        private void OnSystemSessionEnding(object sender, SessionEndingEventArgs e)
        {
            _allowClose = true;
        }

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

            // Quick profile switcher submenu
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
                    if (_tray != null)
                    {
                        _tray.Visible = false;
                        _tray.Dispose();
                        _tray = null;
                    }
                    Application.Current.Shutdown();
                });
            });
        }
    }
}