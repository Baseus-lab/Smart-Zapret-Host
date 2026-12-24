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
        // Pure Monochrome Black & White Luxury Palette (OLED)
        public static readonly Color BgBaseColor = Color.FromRgb(5, 5, 6);
        public static readonly Color BgSidebarColor = Color.FromRgb(8, 8, 10);
        public static readonly Color BgSurfaceColor = Color.FromRgb(12, 12, 15);
        public static readonly Color BgSurfaceHoverColor = Color.FromRgb(20, 20, 25);
        public static readonly Color BgInputColor = Color.FromRgb(9, 9, 11);
        public static readonly Color BorderSubtleColor = Color.FromRgb(26, 26, 32);
        public static readonly Color BorderBrightColor = Color.FromRgb(46, 46, 56);
        public static readonly Color BorderActiveColor = Color.FromRgb(110, 110, 125);

        public static readonly Color PureWhiteColor = Color.FromRgb(255, 255, 255);
        public static readonly Color PureBlackColor = Color.FromRgb(6, 6, 8);
        public static readonly Color TextPrimaryColor = Color.FromRgb(245, 245, 248);
        public static readonly Color TextSecondaryColor = Color.FromRgb(142, 142, 154);
        public static readonly Color TextMutedColor = Color.FromRgb(88, 88, 98);
        public static readonly Color SoftHighlightBgColor = Color.FromRgb(22, 22, 27);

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
        public static SolidColorBrush BgSurface { get { return Brush(BgSurfaceColor); } }
        public static SolidColorBrush BgSurfaceHover { get { return Brush(BgSurfaceHoverColor); } }
        public static SolidColorBrush BgInput { get { return Brush(BgInputColor); } }
        public static SolidColorBrush BorderSubtle { get { return Brush(BorderSubtleColor); } }
        public static SolidColorBrush BorderBright { get { return Brush(BorderBrightColor); } }
        public static SolidColorBrush BorderActive { get { return Brush(BorderActiveColor); } }
        public static SolidColorBrush PureWhite { get { return Brush(PureWhiteColor); } }
        public static SolidColorBrush PureBlack { get { return Brush(PureBlackColor); } }
        public static SolidColorBrush TextPrimary { get { return Brush(TextPrimaryColor); } }
        public static SolidColorBrush TextSecondary { get { return Brush(TextSecondaryColor); } }
        public static SolidColorBrush TextMuted { get { return Brush(TextMutedColor); } }
        public static SolidColorBrush SoftHighlightBg { get { return Brush(SoftHighlightBgColor); } }
    }

    static class Icons
    {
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
        public const string Clock = "M12 2A10 10 0 1 0 22 12A10 10 0 0 0 12 2ZM12 6V12L16 14";
        public const string Sliders = "M4 21V14M4 10V3M12 21V12M12 8V3M20 21V16M20 12V3M1 14H7M9 8H15M17 16H23";
        public const string Cpu = "M6 6H18V18H6ZM9 2V6M15 2V6M9 18V22M15 18V22M2 9H6M2 15H6M18 9H22M18 15H22";
        public const string ChevronRight = "M9 18L15 12L9 6";

        public static Path Make(string data, double size, Brush stroke, double thickness = 1.65)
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
        private SolidColorBrush _trackBg;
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

            _trackBg = new SolidColorBrush(initial ? UiTheme.PureWhiteColor : Color.FromRgb(24, 24, 30));
            _track = new Border();
            _track.Width = 44;
            _track.Height = 24;
            _track.CornerRadius = new CornerRadius(12);
            _track.BorderThickness = new Thickness(1);
            _track.Background = _trackBg;

            _thumbTransform = new TranslateTransform(initial ? 20 : 0, 0);
            _thumb = new Border();
            _thumb.Width = 18;
            _thumb.Height = 18;
            _thumb.CornerRadius = new CornerRadius(9);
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

        private void UpdateVisuals(bool animate)
        {
            Color targetBg = _isOn ? UiTheme.PureWhiteColor : Color.FromRgb(24, 24, 30);
            _track.BorderBrush = _isOn ? UiTheme.PureWhite : UiTheme.BorderBright;
            _thumb.Background = _isOn ? UiTheme.PureBlack : UiTheme.TextSecondary;
            double targetX = _isOn ? 20 : 0;

            if (animate)
            {
                DoubleAnimation slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(180));
                slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, slide);

                ColorAnimation bgAnim = new ColorAnimation(targetBg, TimeSpan.FromMilliseconds(180));
                bgAnim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _trackBg.BeginAnimation(SolidColorBrush.ColorProperty, bgAnim);
            }
            else
            {
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _thumbTransform.X = targetX;
                _trackBg.BeginAnimation(SolidColorBrush.ColorProperty, null);
                _trackBg.Color = targetBg;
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
        private SolidColorBrush _borderBrushAnim;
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
            _borderBrushAnim = new SolidColorBrush(UiTheme.BorderSubtleColor);
            Background = UiTheme.BgInput;
            BorderBrush = _borderBrushAnim;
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
                MaxHeight = 250,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _listPanel
            };
            Border popBorder = new Border
            {
                Background = UiTheme.Brush(255, 11, 11, 14),
                BorderBrush = UiTheme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 5, 8, 8),
                Child = sv
            };
            popBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 22,
                ShadowDepth = 6,
                Opacity = 0.75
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

            MouseEnter += delegate
            {
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderActiveColor, 150);
                _arrow.Foreground = UiTheme.PureWhite;
            };
            MouseLeave += delegate
            {
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderSubtleColor, 150);
                _arrow.Foreground = UiTheme.TextSecondary;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (Items.Length == 0) return;
                if (_popup.IsOpen) { _popup.IsOpen = false; return; }
                RebuildPopupItems();
                popBorder.MinWidth = Math.Max(ActualWidth, 180);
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
                SolidColorBrush rowBg = new SolidColorBrush(active ? UiTheme.SoftHighlightBgColor : Colors.Transparent);
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = rowBg,
                    Cursor = Cursors.Hand
                };
                TextBlock tb = new TextBlock
                {
                    Text = Items[i],
                    FontSize = 13,
                    Foreground = active ? UiTheme.PureWhite : UiTheme.TextSecondary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                };
                row.Child = tb;
                row.MouseEnter += delegate
                {
                    UiFactory.AnimateColor(rowBg, UiTheme.BgSurfaceHoverColor, 120);
                    tb.Foreground = UiTheme.PureWhite;
                };
                row.MouseLeave += delegate
                {
                    UiFactory.AnimateColor(rowBg, cap == _idx ? UiTheme.SoftHighlightBgColor : Colors.Transparent, 120);
                    tb.Foreground = cap == _idx ? UiTheme.PureWhite : UiTheme.TextSecondary;
                };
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
            _timer.Interval = TimeSpan.FromMilliseconds(28); // ~35 FPS smooth & ultra-light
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
            else _timer.Stop();
        }

        public void Pause() { _timer.Stop(); }

        public void Resume()
        {
            if (_enabled && !_timer.IsEnabled) _timer.Start();
        }

        private void InitFlakes()
        {
            Children.Clear();
            _flakes.Clear();
            double w = ActualWidth > 100 ? ActualWidth : 1160;
            double h = ActualHeight > 100 ? ActualHeight : 720;
            int count = 34;
            for (int i = 0; i < count; i++)
            {
                double size = 1.6 + _rng.NextDouble() * 2.8;
                byte alpha = (byte)(32 + _rng.Next(78));
                Ellipse el = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = UiTheme.Brush(alpha, 255, 255, 255),
                    IsHitTestVisible = false
                };
                Flake f = new Flake
                {
                    Shape = el,
                    X = _rng.NextDouble() * w,
                    Y = _rng.NextDouble() * h,
                    SpeedY = 0.4 + _rng.NextDouble() * 0.85,
                    Phase = _rng.NextDouble() * Math.PI * 2.0,
                    SwayAmp = 0.22 + _rng.NextDouble() * 0.48,
                    SwayFreq = 0.02 + _rng.NextDouble() * 0.028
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
                if (f.Y > h + 6) { f.Y = -6; f.X = _rng.NextDouble() * w; }
                if (f.X < -6) f.X = w + 4;
                else if (f.X > w + 6) f.X = -4;
                Canvas.SetLeft(f.Shape, f.X);
                Canvas.SetTop(f.Shape, f.Y);
            }
        }
    }

    static class UiFactory
    {
        public static void AnimateColor(SolidColorBrush brush, Color target, int ms)
        {
            if (brush == null || brush.IsFrozen) return;
            ColorAnimation anim = new ColorAnimation(target, TimeSpan.FromMilliseconds(ms));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }

        public static Style CreateDarkScrollBarStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "<Setter Property='Width' Value='6'/>" +
                "<Setter Property='MinWidth' Value='6'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='ScrollBar'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.Thumb>" +
                "<Thumb>" +
                "<Thumb.Template>" +
                "<ControlTemplate TargetType='Thumb'>" +
                "<Border x:Name='bd' CornerRadius='3' Background='#48FFFFFF'/>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='bd' Property='Background' Value='#88FFFFFF'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Thumb.Template>" +
                "</Thumb>" +
                "</Track.Thumb>" +
                "</Track>" +
                "</ControlTemplate>" +
                "</Setter.Value>" +
                "</Setter>" +
                "</Style>";
            return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        public static Border Surface(UIElement child, Thickness margin, double padding = 20)
        {
            return new Border
            {
                Background = UiTheme.BgSurface,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(padding),
                Margin = margin,
                Child = child
            };
        }

        public static Button PrimaryButton(string text, double width, double height, string iconPath = null)
        {
            return BuildStyledButton(text, width, height, true, iconPath);
        }

        public static Button SecondaryButton(string text, double width, double height, string iconPath = null)
        {
            return BuildStyledButton(text, width, height, false, iconPath);
        }

        private static Button BuildStyledButton(string text, double width, double height, bool primary, string iconPath)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (primary)
            {
                trHover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "bd"));
            }
            else
            {
                trHover.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.BgSurfaceHover, "bd"));
                trHover.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.BorderActive, "bd"));
            }
            tpl.Triggers.Add(trHover);

            Trigger trPress = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            trPress.Setters.Add(new Setter(UIElement.OpacityProperty, 0.72, "bd"));
            tpl.Triggers.Add(trPress);

            Trigger trDisabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            trDisabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35, "bd"));
            tpl.Triggers.Add(trDisabled);

            Brush fg = primary ? UiTheme.PureBlack : UiTheme.TextPrimary;
            object contentObj = text;
            if (!String.IsNullOrEmpty(iconPath))
            {
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Path ic = Icons.Make(iconPath, 14, fg, 1.9);
                ic.Margin = new Thickness(0, 0, 8, 0);
                sp.Children.Add(ic);
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                contentObj = sp;
            }

            Button btn = new Button
            {
                Content = contentObj,
                Height = height,
                Background = primary ? UiTheme.PureWhite : UiTheme.BgSurface,
                BorderBrush = primary ? UiTheme.PureWhite : UiTheme.BorderBright,
                Foreground = fg,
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
                CaretBrush = UiTheme.PureWhite,
                SelectionBrush = UiTheme.BorderActive,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 7, 11, 7),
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
            trFocus.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.PureWhite, "bd"));
            tpl.Triggers.Add(trFocus);

            tb.Template = tpl;
            return tb;
        }

        public static Border SpecRow(string iconData, string label, out TextBlock valueOut)
        {
            Grid g = new Grid { Margin = new Thickness(0, 7, 0, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Path ic = Icons.Make(iconData, 15, UiTheme.TextSecondary, 1.65);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ic, 0);

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 13.5,
                Foreground = UiTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);

            valueOut = new TextBlock
            {
                Text = "—",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.PureWhite,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(valueOut, 2);

            g.Children.Add(ic);
            g.Children.Add(lbl);
            g.Children.Add(valueOut);
            return new Border { Child = g };
        }

        public static Border InteractiveActionRow(string iconData, string title, string subtitle, Action onClick, out TextBlock badgeOut)
        {
            SolidColorBrush bg = new SolidColorBrush(Colors.Transparent);
            SolidColorBrush brd = new SolidColorBrush(Colors.Transparent);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Path ic = Icons.Make(iconData, 16, UiTheme.TextSecondary, 1.65);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ic, 0);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            TextBlock t = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis };
            TextBlock s = new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(t);
            sp.Children.Add(s);
            Grid.SetColumn(sp, 1);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            badgeOut = new TextBlock { Text = "", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            Path chev = Icons.Make(Icons.ChevronRight, 14, UiTheme.TextMuted, 1.8);
            chev.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(badgeOut);
            right.Children.Add(chev);
            Grid.SetColumn(right, 2);

            g.Children.Add(ic);
            g.Children.Add(sp);
            g.Children.Add(right);

            Border row = new Border
            {
                Background = bg,
                BorderBrush = brd,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                Child = g
            };
            row.MouseEnter += delegate
            {
                AnimateColor(bg, UiTheme.BgSurfaceHoverColor, 140);
                AnimateColor(brd, UiTheme.BorderSubtleColor, 140);
                ic.Stroke = UiTheme.PureWhite;
                chev.Stroke = UiTheme.PureWhite;
            };
            row.MouseLeave += delegate
            {
                AnimateColor(bg, Colors.Transparent, 140);
                AnimateColor(brd, Colors.Transparent, 140);
                ic.Stroke = UiTheme.TextSecondary;
                chev.Stroke = UiTheme.TextMuted;
            };
            row.MouseLeftButtonUp += delegate { onClick(); };
            return row;
        }

        public static void AnimatePageEnter(UIElement element)
        {
            TranslateTransform tt = new TranslateTransform(0, 10);
            element.RenderTransform = tt;
            element.Opacity = 0;

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(210));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            element.BeginAnimation(UIElement.OpacityProperty, fade);
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }
}
