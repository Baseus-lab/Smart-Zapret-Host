using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SmartZapretHost
{
    static class UiTheme
    {
        // Deep Obsidian Black Client Palette
        public static readonly Color BgBaseColor = Color.FromRgb(7, 8, 11);
        public static readonly Color BgSidebarColor = Color.FromRgb(11, 13, 18);
        public static readonly Color BgCardColor = Color.FromRgb(16, 19, 27);
        public static readonly Color BgCardHoverColor = Color.FromRgb(22, 26, 37);
        public static readonly Color BgInputColor = Color.FromRgb(11, 13, 19);
        public static readonly Color BorderSubtleColor = Color.FromRgb(30, 35, 50);
        public static readonly Color BorderBrightColor = Color.FromRgb(48, 56, 78);

        public static readonly Color TextPrimaryColor = Color.FromRgb(243, 246, 252);
        public static readonly Color TextSecondaryColor = Color.FromRgb(148, 158, 178);
        public static readonly Color TextMutedColor = Color.FromRgb(96, 106, 126);

        public static readonly Color SuccessColor = Color.FromRgb(34, 197, 94);
        public static readonly Color WarningColor = Color.FromRgb(245, 158, 11);
        public static readonly Color DangerColor = Color.FromRgb(239, 68, 68);

        public static Color AccentColor = Color.FromRgb(56, 189, 248);
        public static Color AccentDarkColor = Color.FromRgb(14, 145, 210);
        public static Color AccentSoftBgColor = Color.FromRgb(16, 34, 48);

        public static void ApplyAccent(string name)
        {
            string key = (name ?? "Cyan").Trim();
            if (key.Equals("Emerald", StringComparison.OrdinalIgnoreCase))
            {
                AccentColor = Color.FromRgb(52, 211, 153);
                AccentDarkColor = Color.FromRgb(16, 163, 117);
                AccentSoftBgColor = Color.FromRgb(14, 38, 32);
            }
            else if (key.Equals("Violet", StringComparison.OrdinalIgnoreCase))
            {
                AccentColor = Color.FromRgb(167, 139, 250);
                AccentDarkColor = Color.FromRgb(124, 58, 237);
                AccentSoftBgColor = Color.FromRgb(28, 20, 50);
            }
            else if (key.Equals("Crimson", StringComparison.OrdinalIgnoreCase))
            {
                AccentColor = Color.FromRgb(251, 113, 133);
                AccentDarkColor = Color.FromRgb(225, 29, 72);
                AccentSoftBgColor = Color.FromRgb(46, 16, 26);
            }
            else
            {
                AccentColor = Color.FromRgb(56, 189, 248);
                AccentDarkColor = Color.FromRgb(14, 145, 210);
                AccentSoftBgColor = Color.FromRgb(16, 34, 48);
            }
        }

        public static SolidColorBrush Brush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        public static SolidColorBrush BgBase { get { return Brush(BgBaseColor); } }
        public static SolidColorBrush BgSidebar { get { return Brush(BgSidebarColor); } }
        public static SolidColorBrush BgCard { get { return Brush(BgCardColor); } }
        public static SolidColorBrush BgCardHover { get { return Brush(BgCardHoverColor); } }
        public static SolidColorBrush BgInput { get { return Brush(BgInputColor); } }
        public static SolidColorBrush BorderSubtle { get { return Brush(BorderSubtleColor); } }
        public static SolidColorBrush BorderBright { get { return Brush(BorderBrightColor); } }
        public static SolidColorBrush TextPrimary { get { return Brush(TextPrimaryColor); } }
        public static SolidColorBrush TextSecondary { get { return Brush(TextSecondaryColor); } }
        public static SolidColorBrush TextMuted { get { return Brush(TextMutedColor); } }
        public static SolidColorBrush Success { get { return Brush(SuccessColor); } }
        public static SolidColorBrush Warning { get { return Brush(WarningColor); } }
        public static SolidColorBrush Danger { get { return Brush(DangerColor); } }
        public static SolidColorBrush Accent { get { return Brush(AccentColor); } }
        public static SolidColorBrush AccentDark { get { return Brush(AccentDarkColor); } }
        public static SolidColorBrush AccentSoftBg { get { return Brush(AccentSoftBgColor); } }
    }

    static class Icons
    {
        // Crisp 24x24 Lucide-style vector icon paths
        public const string Shield = "M12 2L4 5V11C4 16.55 7.41 21.74 12 23C16.59 21.74 20 16.55 20 11V5L12 2Z";
        public const string Home = "M3 10.5L12 3L21 10.5V20A1 1 0 0 1 20 21H15V15H9V21H4A1 1 0 0 1 3 20Z";
        public const string Bolt = "M13 2L3 14H12L11 22L21 10H12L13 2Z";
        public const string Globe = "M12 2A10 10 0 1 0 22 12A10 10 0 0 0 12 2ZM2.5 12H21.5M12 2.5C14.8 5.5 16 8.6 16 12C16 15.4 14.8 18.5 12 21.5C9.2 18.5 8 15.4 8 12C8 8.6 9.2 5.5 12 2.5Z";
        public const string Compass = "M12 2A10 10 0 1 0 22 12A10 10 0 0 0 12 2ZM16.2 7.8L14.1 14.1L7.8 16.2L9.9 9.9Z";
        public const string Send = "M22 2L11 13M22 2L15 22L11 13L2 9L22 2Z";
        public const string Activity = "M22 12H18L15 21L9 3L6 12H2";
        public const string List = "M4 6H20M4 12H20M4 18H14";
        public const string Settings = "M12 15A3 3 0 1 0 12 9A3 3 0 0 0 12 15ZM19.4 15A1.65 1.65 0 0 0 19.73 16.82L19.79 16.88A2 2 0 1 1 16.96 19.71L16.9 19.65A1.65 1.65 0 0 0 15.08 19.32A1.65 1.65 0 0 0 14.08 20.83V21A2 2 0 1 1 10.08 21V20.91A1.65 1.65 0 0 0 9 19.4A1.65 1.65 0 0 0 7.18 19.73L7.12 19.79A2 2 0 1 1 4.29 16.96L4.35 16.9A1.65 1.65 0 0 0 4.68 15.08A1.65 1.65 0 0 0 3.17 14.08H3A2 2 0 1 1 3 10.08H3.09A1.65 1.65 0 0 0 4.6 9A1.65 1.65 0 0 0 4.27 7.18L4.21 7.12A2 2 0 1 1 7.04 4.29L7.1 4.35A1.65 1.65 0 0 0 8.92 4.68H9A1.65 1.65 0 0 0 10 3.17V3A2 2 0 1 1 14 3V3.09A1.65 1.65 0 0 0 15 4.6A1.65 1.65 0 0 0 16.82 4.27L16.88 4.21A2 2 0 1 1 19.71 7.04L19.65 7.1A1.65 1.65 0 0 0 19.32 8.92V9A1.65 1.65 0 0 0 20.83 10H21A2 2 0 1 1 21 14H20.91A1.65 1.65 0 0 0 19.4 15Z";
        public const string Info = "M12 2A10 10 0 1 0 22 12A10 10 0 0 0 12 2ZM12 16V12M12 8H12.01";
        public const string Power = "M12 2V12M18.36 6.64A9 9 0 1 1 5.64 6.64";
        public const string Refresh = "M21 12A9 9 0 1 1 18.36 5.64L21 8M21 3V8H16";
        public const string Folder = "M3 7A2 2 0 0 1 5 5H9L11 7H19A2 2 0 0 1 21 9V18A2 2 0 0 1 19 20H5A2 2 0 0 1 3 18Z";
        public const string Trash = "M3 6H21M8 6V4H16V6M19 6L18 20H6L5 6";
        public const string Copy = "M9 9H20V20H9ZM5 15H4A2 2 0 0 1 2 13V4A2 2 0 0 1 4 2H13A2 2 0 0 1 15 4V5";
        public const string Sparkles = "M12 3L14 9L20 11L14 13L12 19L10 13L4 11L10 9Z";

        public static Path Make(string data, double size, Brush stroke, double thickness = 1.75)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(data);
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.Stroke = stroke;
            p.StrokeThickness = thickness;
            p.StrokeStartLineCap = PenLineCap.Round;
            p.StrokeEndLineCap = PenLineCap.Round;
            p.StrokeLineJoin = PenLineJoin.Round;
            p.SnapsToDevicePixels = false;
            return p;
        }
    }

    class ToggleSwitch : Border
    {
        private bool _isOn;
        private Border _track;
        private Border _thumb;
        private TranslateTransform _thumbTransform;
        public event Action<bool> Toggled;

        public bool IsOn
        {
            get { return _isOn; }
            set { SetState(value, false); }
        }

        public ToggleSwitch(bool initial)
        {
            Width = 44;
            Height = 24;
            Cursor = Cursors.Hand;
            Background = Brushes.Transparent;

            _track = new Border();
            _track.Width = 44;
            _track.Height = 24;
            _track.CornerRadius = new CornerRadius(12);
            _track.BorderThickness = new Thickness(1);

            _thumbTransform = new TranslateTransform(initial ? 20 : 0, 0);
            _thumb = new Border();
            _thumb.Width = 18;
            _thumb.Height = 18;
            _thumb.CornerRadius = new CornerRadius(9);
            _thumb.Background = Brushes.White;
            _thumb.HorizontalAlignment = HorizontalAlignment.Left;
            _thumb.VerticalAlignment = VerticalAlignment.Center;
            _thumb.Margin = new Thickness(3, 0, 0, 0);
            _thumb.RenderTransform = _thumbTransform;

            _track.Child = _thumb;
            Child = _track;

            _isOn = initial;
            UpdateVisuals(false);

            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                SetState(!_isOn, true);
                if (Toggled != null) Toggled(_isOn);
            };
        }

        public void SetState(bool value, bool animate)
        {
            _isOn = value;
            UpdateVisuals(animate);
        }

        public void RefreshTheme()
        {
            UpdateVisuals(false);
        }

        private void UpdateVisuals(bool animate)
        {
            _track.Background = _isOn ? UiTheme.AccentDark : UiTheme.Brush(255, 24, 28, 40);
            _track.BorderBrush = _isOn ? UiTheme.Accent : UiTheme.BorderBright;
            double targetX = _isOn ? 20 : 0;
            if (animate)
            {
                DoubleAnimation anim = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(160));
                anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, anim);
            }
            else
            {
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _thumbTransform.X = targetX;
            }
        }
    }

    class DarkCombo : Border
    {
        public string[] Items = new string[0];
        private int _idx = -1;
        private TextBlock _lbl;
        private TextBlock _arrow;
        private Popup _popup;
        private StackPanel _listPanel;
        public event Action SelectionChanged;

        public int SelectedIndex
        {
            get { return _idx; }
            set
            {
                if (value >= 0 && value < Items.Length)
                {
                    bool changed = _idx != value;
                    _idx = value;
                    _lbl.Text = Items[_idx];
                    if (changed && SelectionChanged != null) SelectionChanged();
                }
            }
        }

        public string SelectedItem
        {
            get { return (_idx >= 0 && _idx < Items.Length) ? Items[_idx] : null; }
            set
            {
                int i = Array.IndexOf(Items, value);
                if (i >= 0) SelectedIndex = i;
            }
        }

        public void SetItems(string[] arr)
        {
            Items = arr ?? new string[0];
            if (Items.Length > 0)
            {
                int nextIdx = _idx < 0 ? 0 : Math.Min(_idx, Items.Length - 1);
                _idx = nextIdx;
                _lbl.Text = Items[_idx];
            }
            else
            {
                _idx = -1;
                _lbl.Text = "";
            }
        }

        public DarkCombo(double width, double height)
        {
            if (width > 0) Width = width;
            Height = height;
            Background = UiTheme.BgInput;
            BorderBrush = UiTheme.BorderSubtle;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(9);
            Cursor = Cursors.Hand;

            Grid g = new Grid { Margin = new Thickness(12, 0, 10, 0) };
            _lbl = new TextBlock
            {
                Foreground = UiTheme.TextPrimary,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 18, 0)
            };
            _arrow = new TextBlock
            {
                Text = "▾",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            g.Children.Add(_lbl);
            g.Children.Add(_arrow);
            Child = g;

            _listPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 240,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _listPanel
            };
            Border popBorder = new Border
            {
                Background = UiTheme.Brush(255, 14, 17, 25),
                BorderBrush = UiTheme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 4, 8, 8),
                Child = sv
            };
            popBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 4,
                Opacity = 0.65
            };

            _popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.Fade,
                Child = popBorder
            };

            MouseEnter += delegate { BorderBrush = UiTheme.Accent; _arrow.Foreground = UiTheme.Accent; };
            MouseLeave += delegate { BorderBrush = UiTheme.BorderSubtle; _arrow.Foreground = UiTheme.TextSecondary; };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (Items.Length == 0) return;
                if (_popup.IsOpen) { _popup.IsOpen = false; return; }
                RebuildPopupItems();
                popBorder.MinWidth = Math.Max(ActualWidth, 160);
                _popup.IsOpen = true;
            };
        }

        private void RebuildPopupItems()
        {
            _listPanel.Children.Clear();
            for (int i = 0; i < Items.Length; i++)
            {
                int cap = i;
                bool active = (i == _idx);
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = active ? UiTheme.AccentSoftBg : Brushes.Transparent,
                    Cursor = Cursors.Hand
                };
                TextBlock tb = new TextBlock
                {
                    Text = Items[i],
                    FontSize = 13,
                    Foreground = active ? UiTheme.Accent : UiTheme.TextPrimary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                };
                row.Child = tb;
                row.MouseEnter += delegate { if (cap != _idx) row.Background = UiTheme.BgCardHover; };
                row.MouseLeave += delegate { row.Background = (cap == _idx) ? UiTheme.AccentSoftBg : Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate(object s2, MouseButtonEventArgs ev2)
                {
                    ev2.Handled = true;
                    _popup.IsOpen = false;
                    SelectedIndex = cap;
                };
                _listPanel.Children.Add(row);
            }
        }
    }

    class SnowCanvas : Canvas
    {
        private sealed class Flake
        {
            public Ellipse Shape;
            public double X;
            public double Y;
            public double SpeedY;
            public double Phase;
            public double SwayAmp;
            public double SwayFreq;
            public double Size;
        }

        private readonly List<Flake> _flakes = new List<Flake>();
        private readonly Random _rng = new Random();
        private readonly DispatcherTimer _timer;
        private double _tick;
        private bool _enabled = true;

        public SnowCanvas()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            Background = Brushes.Transparent;

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(33); // ~30 FPS, ultra-lightweight
            _timer.Tick += OnTick;

            SizeChanged += delegate
            {
                if (_flakes.Count == 0 && ActualWidth > 40 && ActualHeight > 40)
                    InitFlakes();
            };
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            if (enabled)
            {
                if (_flakes.Count == 0 && ActualWidth > 40 && ActualHeight > 40)
                    InitFlakes();
                if (!_timer.IsEnabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        }

        public void Pause()
        {
            _timer.Stop();
        }

        public void Resume()
        {
            if (_enabled && !_timer.IsEnabled) _timer.Start();
        }

        private void InitFlakes()
        {
            Children.Clear();
            _flakes.Clear();
            double w = ActualWidth > 100 ? ActualWidth : 980;
            double h = ActualHeight > 100 ? ActualHeight : 660;
            int count = 30;
            for (int i = 0; i < count; i++)
            {
                double size = 1.8 + _rng.NextDouble() * 3.0;
                byte alpha = (byte)(35 + _rng.Next(75));
                Ellipse el = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = UiTheme.Brush(alpha, 225, 240, 255),
                    IsHitTestVisible = false
                };
                Flake f = new Flake
                {
                    Shape = el,
                    X = _rng.NextDouble() * w,
                    Y = _rng.NextDouble() * h,
                    SpeedY = 0.45 + _rng.NextDouble() * 0.95,
                    Phase = _rng.NextDouble() * Math.PI * 2.0,
                    SwayAmp = 0.25 + _rng.NextDouble() * 0.55,
                    SwayFreq = 0.025 + _rng.NextDouble() * 0.03,
                    Size = size
                };
                Canvas.SetLeft(el, f.X);
                Canvas.SetTop(el, f.Y);
                Children.Add(el);
                _flakes.Add(f);
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_enabled || ActualWidth < 10 || ActualHeight < 10) return;
            _tick += 1.0;
            double w = ActualWidth;
            double h = ActualHeight;
            for (int i = 0; i < _flakes.Count; i++)
            {
                Flake f = _flakes[i];
                f.Y += f.SpeedY;
                f.X += Math.Sin(_tick * f.SwayFreq + f.Phase) * f.SwayAmp;
                if (f.Y > h + 6)
                {
                    f.Y = -6;
                    f.X = _rng.NextDouble() * w;
                }
                if (f.X < -6) f.X = w + 4;
                else if (f.X > w + 6) f.X = -4;
                Canvas.SetLeft(f.Shape, f.X);
                Canvas.SetTop(f.Shape, f.Y);
            }
        }
    }

    static class UiFactory
    {
        public static Style CreateDarkScrollBarStyle()
        {
            Style style = new Style(typeof(ScrollBar));
            style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 6.0));
            style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 6.0));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));

            ControlTemplate thumbTpl = new ControlTemplate(typeof(Thumb));
            FrameworkElementFactory rect = new FrameworkElementFactory(typeof(Border));
            rect.Name = "thumbBd";
            rect.SetValue(Border.BackgroundProperty, UiTheme.Brush(120, 90, 104, 132));
            rect.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            thumbTpl.VisualTree = rect;
            Trigger hoverTr = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTr.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.Brush(200, 120, 138, 172), "thumbBd"));
            thumbTpl.Triggers.Add(hoverTr);

            ControlTemplate sbTpl = new ControlTemplate(typeof(ScrollBar));
            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Track));
            track.Name = "PART_Track";
            track.SetValue(Track.IsDirectionReversedProperty, true);
            FrameworkElementFactory thumb = new FrameworkElementFactory(typeof(Thumb));
            thumb.SetValue(Control.TemplateProperty, thumbTpl);
            track.SetValue(Track.ThumbProperty, thumb);
            sbTpl.VisualTree = track;

            style.Setters.Add(new Setter(Control.TemplateProperty, sbTpl));
            return style;
        }

        public static Border Card(UIElement child, Thickness margin, double padding = 18)
        {
            return new Border
            {
                Background = UiTheme.BgCard,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(padding),
                Margin = margin,
                Child = child
            };
        }

        public static Button ActionButton(string text, double width, double height, Brush bg, Brush border = null, string iconPath = null)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, border ?? UiTheme.BorderBright);
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.PaddingProperty, new Thickness(14, 0, 14, 0));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.Accent, "bd"));
            trHover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.94, "bd"));
            tpl.Triggers.Add(trHover);

            Trigger trPress = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            trPress.Setters.Add(new Setter(UIElement.OpacityProperty, 0.80, "bd"));
            tpl.Triggers.Add(trPress);

            Trigger trDisabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            trDisabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
            tpl.Triggers.Add(trDisabled);

            object contentObj = text;
            if (!String.IsNullOrEmpty(iconPath))
            {
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Path ic = Icons.Make(iconPath, 14, Brushes.White, 1.9);
                ic.Margin = new Thickness(0, 0, 8, 0);
                sp.Children.Add(ic);
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                contentObj = sp;
            }

            Button btn = new Button
            {
                Content = contentObj,
                Height = height,
                Background = bg,
                Foreground = Brushes.White,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Template = tpl
            };
            if (width > 0) btn.Width = width;
            return btn;
        }

        public static TextBox DarkInput(string text, double width, double height, bool multiline = false, bool mono = false)
        {
            TextBox tb = new TextBox
            {
                Text = text ?? "",
                Height = height,
                Background = UiTheme.BgInput,
                Foreground = UiTheme.TextPrimary,
                CaretBrush = UiTheme.Accent,
                SelectionBrush = UiTheme.AccentDark,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = mono ? 12.5 : 13,
                AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden,
                VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                IsUndoEnabled = true,
                UndoLimit = 20
            };
            if (width > 0) tb.Width = width;
            if (mono) tb.FontFamily = new FontFamily("Consolas");

            ControlTemplate tpl = new ControlTemplate(typeof(TextBox));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            FrameworkElementFactory sv = new FrameworkElementFactory(typeof(ScrollViewer));
            sv.Name = "PART_ContentHost";
            bd.AppendChild(sv);
            tpl.VisualTree = bd;

            Trigger trFocus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            trFocus.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.Accent, "bd"));
            tpl.Triggers.Add(trFocus);

            tb.Template = tpl;
            return tb;
        }

        public static Border StatusPill(string text, Color dotColor, out TextBlock labelOut, out Ellipse dotOut)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dotOut = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = UiTheme.Brush(dotColor),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            labelOut = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(dotOut);
            sp.Children.Add(labelOut);
            return new Border
            {
                Background = UiTheme.Brush(255, 19, 23, 33),
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 11, 4),
                Child = sp
            };
        }

        public static void AnimatePageEnter(UIElement element)
        {
            TranslateTransform tt = new TranslateTransform(0, 10);
            element.RenderTransform = tt;
            element.Opacity = 0;

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            element.BeginAnimation(UIElement.OpacityProperty, fade);
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }
}
