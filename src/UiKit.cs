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
        public static readonly Color BgSurfaceElevatedColor = Color.FromRgb(17, 17, 21);
        public static readonly Color BgSurfaceHoverColor = Color.FromRgb(22, 22, 28);
        public static readonly Color BgInputColor = Color.FromRgb(9, 9, 11);
        public static readonly Color BorderSubtleColor = Color.FromArgb(30, 255, 255, 255);
        public static readonly Color BorderBrightColor = Color.FromArgb(58, 255, 255, 255);
        public static readonly Color BorderActiveColor = Color.FromArgb(145, 255, 255, 255);
        // Opaque equivalents for Win32 DWM border color (COLORREF ignores alpha).
        public static readonly Color DwmBorderSubtleColor = Color.FromRgb(30, 30, 36);
        public static readonly Color DwmBorderActiveColor = Color.FromRgb(118, 118, 130);

        public static readonly Color PureWhiteColor = Color.FromRgb(255, 255, 255);
        public static readonly Color PureBlackColor = Color.FromRgb(6, 6, 8);
        public static readonly Color TextPrimaryColor = Color.FromRgb(245, 245, 248);
        public static readonly Color TextSecondaryColor = Color.FromRgb(150, 150, 162);
        public static readonly Color TextMutedColor = Color.FromRgb(94, 94, 106);
        public static readonly Color SoftHighlightBgColor = Color.FromRgb(23, 23, 29);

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
        public static SolidColorBrush BgSurfaceElevated { get { return Brush(BgSurfaceElevatedColor); } }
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
        public const string Check = "M20 6L9 17L4 12";
        public const string Search = "M11 19A8 8 0 1 0 11 3A8 8 0 0 0 11 19ZM21 21L16.65 16.65";
        public const string Alert = "M12 9V13M12 17H12.01M10.29 3.86L1.82 18A2 2 0 0 0 3.53 21H20.47A2 2 0 0 0 22.18 18L13.71 3.86A2 2 0 0 0 10.29 3.86Z";
        public const string Edit = "M12 20H21M16.5 3.5A2.12 2.12 0 0 1 19.5 6.5L7 19L3 20L4 16L16.5 3.5Z";
        public const string Close = "M18 6L6 18M6 6L18 18";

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

            MouseEnter += delegate
            {
                if (!_isOn) _track.BorderBrush = UiTheme.BorderActive;
            };
            MouseLeave += delegate
            {
                _track.BorderBrush = _isOn ? UiTheme.PureWhite : UiTheme.BorderBright;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (!IsEnabled) return;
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
            Color targetBg = _isOn ? UiTheme.PureWhiteColor : Color.FromRgb(22, 22, 28);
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
        private RotateTransform _arrowRot;
        private Popup _popup;
        private StackPanel _listPanel;
        private SolidColorBrush _borderBrushAnim;
        private SolidColorBrush _bgBrushAnim;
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
            _bgBrushAnim = new SolidColorBrush(UiTheme.BgInputColor);
            Background = _bgBrushAnim;
            BorderBrush = _borderBrushAnim;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Cursor = Cursors.Hand;

            Grid g = new Grid { Margin = new Thickness(13, 0, 11, 0) };
            _lbl = new TextBlock
            {
                Foreground = UiTheme.TextPrimary,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 20, 0)
            };
            _arrowRot = new RotateTransform(0);
            _arrow = new TextBlock
            {
                Text = "▾",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _arrowRot
            };
            g.Children.Add(_lbl);
            g.Children.Add(_arrow);
            Child = g;

            _listPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 270,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _listPanel
            };
            Border popBorder = new Border
            {
                Background = UiTheme.Brush(255, 11, 11, 14),
                BorderBrush = UiTheme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(5),
                Margin = new Thickness(0, 6, 8, 8),
                Child = sv
            };
            popBorder.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 26,
                ShadowDepth = 8,
                Opacity = 0.80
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
            _popup.Opened += delegate
            {
                AnimateArrow(180);
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderActiveColor, 150);
            };
            _popup.Closed += delegate
            {
                AnimateArrow(0);
                if (!IsMouseOver)
                {
                    UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderSubtleColor, 150);
                    UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgInputColor, 150);
                    _arrow.Foreground = UiTheme.TextSecondary;
                }
            };

            IsEnabledChanged += delegate
            {
                Opacity = IsEnabled ? 1.0 : 0.48;
                Cursor = IsEnabled ? Cursors.Hand : Cursors.Arrow;
                if (!IsEnabled && _popup.IsOpen) _popup.IsOpen = false;
            };

            MouseEnter += delegate
            {
                if (!IsEnabled) return;
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderActiveColor, 150);
                UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgSurfaceColor, 150);
                _arrow.Foreground = UiTheme.PureWhite;
            };
            MouseLeave += delegate
            {
                if (_popup.IsOpen) return;
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderSubtleColor, 150);
                UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgInputColor, 150);
                _arrow.Foreground = UiTheme.TextSecondary;
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (!IsEnabled || Items.Length == 0) return;
                if (_popup.IsOpen) { _popup.IsOpen = false; return; }
                RebuildPopupItems();
                popBorder.MinWidth = Math.Max(ActualWidth, 210);
                _popup.IsOpen = true;
            };
        }

        private void AnimateArrow(double angle)
        {
            DoubleAnimation rot = new DoubleAnimation(angle, TimeSpan.FromMilliseconds(180));
            rot.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _arrowRot.BeginAnimation(RotateTransform.AngleProperty, rot);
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
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = rowBg,
                    Cursor = Cursors.Hand
                };
                Grid rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock tb = new TextBlock
                {
                    Text = Items[i],
                    FontSize = 13,
                    Foreground = active ? UiTheme.PureWhite : UiTheme.TextSecondary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                Grid.SetColumn(tb, 0);
                rowGrid.Children.Add(tb);

                if (active)
                {
                    Path chk = Icons.Make(Icons.Check, 13, UiTheme.PureWhite, 2.0);
                    chk.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(chk, 1);
                    rowGrid.Children.Add(chk);
                }

                row.Child = rowGrid;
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

        public static Border ElevatedSurface(UIElement child, Thickness margin, double padding = 20)
        {
            LinearGradientBrush bg = new LinearGradientBrush(
                Color.FromRgb(18, 18, 22),
                Color.FromRgb(10, 10, 13),
                new Point(0, 0),
                new Point(1, 1));
            bg.Freeze();
            return new Border
            {
                Background = bg,
                BorderBrush = UiTheme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(padding),
                Margin = margin,
                Child = child
            };
        }

        public static TextBlock FieldLabel(string text, Thickness margin)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextSecondary,
                Margin = margin
            };
        }

        public static TextBlock Eyebrow(string text, Thickness margin)
        {
            return new TextBlock
            {
                Text = text.ToUpperInvariant(),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.TextMuted,
                Margin = margin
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

        public static void SetButtonLabel(Button btn, string text)
        {
            if (btn == null) return;
            StackPanel sp = btn.Content as StackPanel;
            if (sp != null)
            {
                for (int i = sp.Children.Count - 1; i >= 0; i--)
                {
                    TextBlock tb = sp.Children[i] as TextBlock;
                    if (tb != null)
                    {
                        tb.Text = text;
                        return;
                    }
                }
            }
            btn.Content = text;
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
            bd.SetValue(Border.PaddingProperty, new Thickness(15, 0, 15, 0));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (primary)
            {
                trHover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.90, "bd"));
            }
            else
            {
                trHover.Setters.Add(new Setter(Border.BackgroundProperty, UiTheme.BgSurfaceHover, "bd"));
                trHover.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.BorderActive, "bd"));
            }
            tpl.Triggers.Add(trHover);

            Trigger trPress = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            trPress.Setters.Add(new Setter(UIElement.OpacityProperty, 0.78, "bd"));
            tpl.Triggers.Add(trPress);

            Trigger trDisabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            trDisabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.36, "bd"));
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

            ScaleTransform pressScale = new ScaleTransform(1.0, 1.0);
            Button btn = new Button
            {
                Content = contentObj,
                Height = height,
                Background = primary ? UiTheme.PureWhite : UiTheme.BgSurfaceElevated,
                BorderBrush = primary ? UiTheme.PureWhite : UiTheme.BorderBright,
                Foreground = fg,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Template = tpl,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = pressScale
            };
            btn.PreviewMouseLeftButtonDown += delegate
            {
                if (!btn.IsEnabled) return;
                AnimateScale(pressScale, 0.965, 80);
            };
            btn.PreviewMouseLeftButtonUp += delegate { AnimateScale(pressScale, 1.0, 130); };
            btn.MouseLeave += delegate { AnimateScale(pressScale, 1.0, 130); };
            if (width > 0) btn.Width = width;
            return btn;
        }

        public static void AnimateScale(ScaleTransform st, double target, int ms)
        {
            if (st == null) return;
            DoubleAnimation anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(ms));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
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

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.BorderBright, "bd"));
            tpl.Triggers.Add(trHover);

            Trigger trFocus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            trFocus.Setters.Add(new Setter(Border.BorderBrushProperty, UiTheme.PureWhite, "bd"));
            tpl.Triggers.Add(trFocus);

            tb.Template = tpl;
            return tb;
        }

        public static Border SpecRow(string iconData, string label, out TextBlock valueOut, out Ellipse dotOut)
        {
            Grid g = new Grid { Margin = new Thickness(0, 9, 0, 9) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Path ic = Icons.Make(iconData, 15, UiTheme.TextSecondary, 1.65);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ic, 0);

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);

            StackPanel valSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            dotOut = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = UiTheme.TextMuted,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            valueOut = new TextBlock
            {
                Text = "—",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.PureWhite,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            valSp.Children.Add(dotOut);
            valSp.Children.Add(valueOut);
            Grid.SetColumn(valSp, 2);

            g.Children.Add(ic);
            g.Children.Add(lbl);
            g.Children.Add(valSp);
            return new Border
            {
                BorderBrush = UiTheme.Brush(16, 255, 255, 255),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = g
            };
        }

        public static Border SpecRow(string iconData, string label, out TextBlock valueOut)
        {
            Ellipse ignored;
            return SpecRow(iconData, label, out valueOut, out ignored);
        }

        public static Border InteractiveActionRow(string iconData, string title, string subtitle, Action onClick, out TextBlock badgeOut, string toolTip = null)
        {
            SolidColorBrush bg = new SolidColorBrush(Colors.Transparent);
            SolidColorBrush brd = new SolidColorBrush(Colors.Transparent);
            ScaleTransform st = new ScaleTransform(1.0, 1.0);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBox = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                Background = UiTheme.Brush(14, 255, 255, 255),
                BorderBrush = UiTheme.Brush(22, 255, 255, 255),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            Path ic = Icons.Make(iconData, 14, UiTheme.TextSecondary, 1.7);
            iconBox.Child = ic;
            Grid.SetColumn(iconBox, 0);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0) };
            TextBlock t = new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis };
            TextBlock s = new TextBlock { Text = subtitle, FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(t);
            sp.Children.Add(s);
            Grid.SetColumn(sp, 1);

            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border badgeHost = new Border
            {
                Background = UiTheme.BgInput,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            badgeOut = new TextBlock { Text = "", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            badgeHost.Child = badgeOut;
            Path chev = Icons.Make(Icons.ChevronRight, 14, UiTheme.TextMuted, 1.8);
            chev.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(badgeHost);
            right.Children.Add(chev);
            Grid.SetColumn(right, 2);

            g.Children.Add(iconBox);
            g.Children.Add(sp);
            g.Children.Add(right);

            Border row = new Border
            {
                Background = bg,
                BorderBrush = brd,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 3, 0, 3),
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = st,
                Child = g
            };
            if (!String.IsNullOrEmpty(toolTip)) row.ToolTip = toolTip;

            row.MouseEnter += delegate
            {
                AnimateColor(bg, UiTheme.BgSurfaceHoverColor, 140);
                AnimateColor(brd, UiTheme.BorderBrightColor, 140);
                ic.Stroke = UiTheme.PureWhite;
                chev.Stroke = UiTheme.PureWhite;
                badgeHost.BorderBrush = UiTheme.BorderBright;
            };
            row.MouseLeave += delegate
            {
                AnimateColor(bg, Colors.Transparent, 140);
                AnimateColor(brd, Colors.Transparent, 140);
                ic.Stroke = UiTheme.TextSecondary;
                chev.Stroke = UiTheme.TextMuted;
                badgeHost.BorderBrush = UiTheme.BorderSubtle;
                AnimateScale(st, 1.0, 120);
            };
            row.MouseLeftButtonDown += delegate { AnimateScale(st, 0.985, 80); };
            row.MouseLeftButtonUp += delegate
            {
                AnimateScale(st, 1.0, 120);
                onClick();
            };
            return row;
        }

        public static void AnimatePageEnter(UIElement element)
        {
            TranslateTransform tt = new TranslateTransform(0, 10);
            element.RenderTransform = tt;
            element.Opacity = 0;

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(220));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            element.BeginAnimation(UIElement.OpacityProperty, fade);
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        public static void AnimateCardAppear(UIElement element, int delayMs)
        {
            TranslateTransform tt = new TranslateTransform(0, 8);
            element.RenderTransform = tt;
            element.Opacity = 0;

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260));
            fade.BeginTime = TimeSpan.FromMilliseconds(delayMs);
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(260));
            slide.BeginTime = TimeSpan.FromMilliseconds(delayMs);
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            element.BeginAnimation(UIElement.OpacityProperty, fade);
            tt.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }

    class StatusPill : Border
    {
        private readonly Ellipse _dot;
        private readonly TextBlock _label;
        private readonly SolidColorBrush _bgBrush;
        private readonly SolidColorBrush _borderBrush;

        public StatusPill(string initialText)
        {
            _bgBrush = new SolidColorBrush(UiTheme.BgInputColor);
            _borderBrush = new SolidColorBrush(UiTheme.BorderSubtleColor);
            Background = _bgBrush;
            BorderBrush = _borderBrush;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(11);
            Padding = new Thickness(10, 4, 11, 4);
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Left;

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _dot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = UiTheme.TextMuted,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _label = new TextBlock
            {
                Text = initialText ?? "",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(_dot);
            sp.Children.Add(_label);
            Child = sp;
        }

        public void SetState(string text, bool active, bool processing, bool isError)
        {
            _label.Text = text ?? "";
            _dot.BeginAnimation(UIElement.OpacityProperty, null);
            _dot.Opacity = 1.0;

            if (isError)
            {
                UiFactory.AnimateColor(_bgBrush, Color.FromArgb(26, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.PureWhiteColor, 180);
                _dot.Fill = UiTheme.PureWhite;
                _label.Foreground = UiTheme.PureWhite;
            }
            else if (processing)
            {
                UiFactory.AnimateColor(_bgBrush, Color.FromArgb(18, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderActiveColor, 180);
                _dot.Fill = UiTheme.PureWhite;
                _label.Foreground = UiTheme.PureWhite;
                DoubleAnimation pulse = new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(520));
                pulse.AutoReverse = true;
                pulse.RepeatBehavior = RepeatBehavior.Forever;
                _dot.BeginAnimation(UIElement.OpacityProperty, pulse);
            }
            else if (active)
            {
                UiFactory.AnimateColor(_bgBrush, Color.FromArgb(24, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderActiveColor, 180);
                _dot.Fill = UiTheme.PureWhite;
                _label.Foreground = UiTheme.PureWhite;
            }
            else
            {
                UiFactory.AnimateColor(_bgBrush, UiTheme.BgInputColor, 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderSubtleColor, 180);
                _dot.Fill = UiTheme.TextMuted;
                _label.Foreground = UiTheme.TextSecondary;
            }
        }
    }

    enum PowerOrbState
    {
        Off,
        Starting,
        Active,
        Stopping,
        Error
    }

    // Centerpiece circular Power control inspired by Happ / INCY in pure OLED monochrome.
    // Visual state is strictly driven by MainWindow from real Engine status transitions.
    class PowerOrbButton : Grid
    {
        private const double CoreSize = 86.0;
        private const double StageSize = 152.0;

        private readonly Ellipse _halo;
        private readonly Ellipse _ringInner;
        private readonly Ellipse _ringMid;
        private readonly Ellipse _ringOuter;
        private readonly Ellipse _rippleFill;
        private readonly Ellipse[] _ripples;
        private readonly ScaleTransform[] _rippleScales;
        private readonly ScaleTransform _rippleFillScale;
        private readonly Path _progressArc;
        private readonly RotateTransform _arcRotate;
        private readonly Border _core;
        private readonly Border _coreBezel;
        private readonly SolidColorBrush _coreBorderBrush;
        private readonly ScaleTransform _coreScale;
        private readonly Path _powerIcon;
        private readonly TextBlock _caption;
        private readonly DispatcherTimer _waveLoopTimer;

        private PowerOrbState _state = PowerOrbState.Off;
        private bool _isHovered;

        public event Action Clicked;

        public PowerOrbState State { get { return _state; } }

        public PowerOrbButton()
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            ClipToBounds = false;

            RowDefinitions.Add(new RowDefinition { Height = new GridLength(StageSize) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid stage = new Grid
            {
                Width = StageSize,
                Height = StageSize,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = false
            };

            // 1. Soft radial white ambient halo (cheap GPU fill, crisp on OLED black)
            RadialGradientBrush haloBrush = new RadialGradientBrush();
            haloBrush.GradientOrigin = new Point(0.5, 0.5);
            haloBrush.Center = new Point(0.5, 0.5);
            haloBrush.RadiusX = 0.5;
            haloBrush.RadiusY = 0.5;
            haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(72, 255, 255, 255), 0.0));
            haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(30, 255, 255, 255), 0.52));
            haloBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
            haloBrush.Freeze();

            _halo = new Ellipse
            {
                Width = 148,
                Height = 148,
                Fill = haloBrush,
                Opacity = 0.0,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stage.Children.Add(_halo);

            // 2. Subtle architectural concentric rings
            _ringOuter = MakeAmbientRing(146, 1.0, Color.FromArgb(14, 255, 255, 255));
            _ringMid = MakeAmbientRing(126, 1.0, Color.FromArgb(24, 255, 255, 255));
            _ringInner = MakeAmbientRing(106, 1.0, Color.FromArgb(38, 255, 255, 255));
            stage.Children.Add(_ringOuter);
            stage.Children.Add(_ringMid);
            stage.Children.Add(_ringInner);

            // 3. Soft expanding light wash for White Ripple depth
            RadialGradientBrush washBrush = new RadialGradientBrush();
            washBrush.GradientOrigin = new Point(0.5, 0.5);
            washBrush.Center = new Point(0.5, 0.5);
            washBrush.RadiusX = 0.5;
            washBrush.RadiusY = 0.5;
            washBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.45));
            washBrush.GradientStops.Add(new GradientStop(Color.FromArgb(55, 255, 255, 255), 0.88));
            washBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
            washBrush.Freeze();

            _rippleFillScale = new ScaleTransform(1.0, 1.0);
            _rippleFill = new Ellipse
            {
                Width = CoreSize,
                Height = CoreSize,
                Fill = washBrush,
                Opacity = 0.0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _rippleFillScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stage.Children.Add(_rippleFill);

            // 4. Three staggered White Ripple stroke rings
            _ripples = new Ellipse[3];
            _rippleScales = new ScaleTransform[3];
            double[] thicknesses = new double[] { 2.0, 1.35, 0.95 };
            for (int i = 0; i < 3; i++)
            {
                ScaleTransform rs = new ScaleTransform(1.0, 1.0);
                Ellipse ring = new Ellipse
                {
                    Width = CoreSize,
                    Height = CoreSize,
                    Stroke = UiTheme.PureWhite,
                    StrokeThickness = thicknesses[i],
                    Opacity = 0.0,
                    IsHitTestVisible = false,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = rs,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _ripples[i] = ring;
                _rippleScales[i] = rs;
                stage.Children.Add(ring);
            }

            // 5. Rotating progress arc (visible only while Starting / Stopping)
            _arcRotate = new RotateTransform(0);
            _progressArc = new Path
            {
                Width = 98,
                Height = 98,
                Stroke = UiTheme.PureWhite,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = BuildArcGeometry(98.0, 46.0, -90.0, 28.0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _arcRotate,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stage.Children.Add(_progressArc);

            // 6. Core tactile circular Power button
            _coreBorderBrush = new SolidColorBrush(Color.FromArgb(195, 255, 255, 255));
            _coreScale = new ScaleTransform(1.0, 1.0);

            _core = new Border
            {
                Width = CoreSize,
                Height = CoreSize,
                CornerRadius = new CornerRadius(CoreSize / 2.0),
                Background = new LinearGradientBrush(
                    Color.FromRgb(24, 24, 30),
                    Color.FromRgb(9, 9, 12),
                    new Point(0.25, 0.0),
                    new Point(0.75, 1.0)),
                BorderBrush = _coreBorderBrush,
                BorderThickness = new Thickness(1.6),
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _coreScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _core.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 24,
                ShadowDepth = 6,
                Opacity = 0.72
            };

            _coreBezel = new Border
            {
                CornerRadius = new CornerRadius((CoreSize - 8) / 2.0),
                Margin = new Thickness(3),
                BorderBrush = UiTheme.Brush(22, 255, 255, 255),
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent
            };

            _powerIcon = Icons.Make(Icons.Power, 29, UiTheme.PureWhite, 2.0);
            _powerIcon.HorizontalAlignment = HorizontalAlignment.Center;
            _powerIcon.VerticalAlignment = VerticalAlignment.Center;
            _coreBezel.Child = _powerIcon;
            _core.Child = _coreBezel;
            stage.Children.Add(_core);

            Grid.SetRow(stage, 0);
            Children.Add(stage);

            _caption = new TextBlock
            {
                Text = "Включить",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = UiTheme.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -6, 0, 0)
            };
            Grid.SetRow(_caption, 1);
            Children.Add(_caption);

            _waveLoopTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1120) };
            _waveLoopTimer.Tick += delegate
            {
                if (_state == PowerOrbState.Starting)
                    PlayRippleBurst(true);
                else
                    _waveLoopTimer.Stop();
            };

            _core.MouseEnter += delegate
            {
                _isHovered = true;
                if (IsTransitioning()) return;
                UiFactory.AnimateScale(_coreScale, 1.045, 170);
                UiFactory.AnimateColor(_coreBorderBrush, UiTheme.PureWhiteColor, 160);
                AnimateOpacity(_halo, _state == PowerOrbState.Active ? 0.92 : 0.42, 180);
                AnimateOpacity(_ringInner, _state == PowerOrbState.Active ? 0.95 : 0.72, 180);
                AnimateOpacity(_ringMid, _state == PowerOrbState.Active ? 0.75 : 0.45, 180);
                _caption.Foreground = UiTheme.PureWhite;
            };
            _core.MouseLeave += delegate
            {
                _isHovered = false;
                if (IsTransitioning()) return;
                UiFactory.AnimateScale(_coreScale, 1.0, 180);
                ApplyIdleVisualsForState(true);
            };
            _core.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (IsTransitioning()) return;
                UiFactory.AnimateScale(_coreScale, 0.935, 85);
            };
            _core.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (IsTransitioning()) return;
                UiFactory.AnimateScale(_coreScale, _isHovered ? 1.045 : 1.0, 160);
                if (Clicked != null) Clicked();
            };

            SetState(PowerOrbState.Off, false);
        }

        private bool IsTransitioning()
        {
            return _state == PowerOrbState.Starting || _state == PowerOrbState.Stopping;
        }

        private static Ellipse MakeAmbientRing(double size, double thickness, Color stroke)
        {
            return new Ellipse
            {
                Width = size,
                Height = size,
                Stroke = UiTheme.Brush(stroke),
                StrokeThickness = thickness,
                Opacity = 0.6,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Geometry BuildArcGeometry(double size, double radius, double startDeg, double endDeg)
        {
            double cx = size / 2.0;
            double cy = size / 2.0;
            double sRad = startDeg * Math.PI / 180.0;
            double eRad = endDeg * Math.PI / 180.0;
            Point start = new Point(cx + radius * Math.Cos(sRad), cy + radius * Math.Sin(sRad));
            Point end = new Point(cx + radius * Math.Cos(eRad), cy + radius * Math.Sin(eRad));
            ArcSegment arc = new ArcSegment(end, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true);
            PathFigure fig = new PathFigure(start, new PathSegment[] { arc }, false);
            return new PathGeometry(new PathFigure[] { fig });
        }

        public void SetState(PowerOrbState nextState, bool animate)
        {
            PowerOrbState prev = _state;
            if (animate && prev == nextState) return;
            _state = nextState;

            if (nextState == PowerOrbState.Starting)
            {
                _core.Cursor = Cursors.Arrow;
                _caption.Text = "Запуск...";
                _caption.Foreground = UiTheme.PureWhite;
                _core.ToolTip = "Выполняется запуск winws2. Подождите...";
                UiFactory.AnimateColor(_coreBorderBrush, UiTheme.PureWhiteColor, 140);
                _powerIcon.Stroke = UiTheme.PureWhite;
                _coreBezel.BorderBrush = UiTheme.Brush(65, 255, 255, 255);
                AnimateOpacity(_halo, 0.72, 260);
                StartProgressArc(true);
                PlayRippleBurst(false);
                _waveLoopTimer.Stop();
                _waveLoopTimer.Start();
            }
            else if (nextState == PowerOrbState.Stopping)
            {
                _waveLoopTimer.Stop();
                StopRipplesImmediate(true);
                _core.Cursor = Cursors.Arrow;
                _caption.Text = "Остановка...";
                _caption.Foreground = UiTheme.TextSecondary;
                _core.ToolTip = "Выполняется остановка winws2. Подождите...";
                UiFactory.AnimateColor(_coreBorderBrush, UiTheme.BorderActiveColor, 200);
                _powerIcon.Stroke = UiTheme.TextSecondary;
                AnimateOpacity(_halo, 0.14, 340);
                AnimateOpacity(_ringInner, 0.35, 340);
                AnimateOpacity(_ringMid, 0.20, 340);
                AnimateOpacity(_ringOuter, 0.12, 340);
                StartProgressArc(false);
            }
            else if (nextState == PowerOrbState.Active)
            {
                _waveLoopTimer.Stop();
                StopProgressArc();
                _core.Cursor = Cursors.Hand;
                _caption.Text = "Отключить";
                _core.ToolTip = "Защита активна. Нажмите, чтобы остановить winws2.";
                _core.Background = new LinearGradientBrush(
                    Color.FromRgb(34, 34, 42),
                    Color.FromRgb(12, 12, 16),
                    new Point(0.25, 0.0),
                    new Point(0.75, 1.0));
                _powerIcon.Stroke = UiTheme.PureWhite;
                _coreBezel.BorderBrush = UiTheme.Brush(72, 255, 255, 255);
                ApplyIdleVisualsForState(animate);
                if (animate && prev != PowerOrbState.Active && prev != PowerOrbState.Starting)
                {
                    PlayRippleBurst(true);
                }
            }
            else if (nextState == PowerOrbState.Error)
            {
                _waveLoopTimer.Stop();
                StopProgressArc();
                StopRipplesImmediate(false);
                _core.Cursor = Cursors.Hand;
                _caption.Text = "Включить";
                _core.ToolTip = "Последняя попытка запуска завершилась ошибкой. Нажмите, чтобы повторить.";
                _core.Background = new LinearGradientBrush(
                    Color.FromRgb(24, 24, 30),
                    Color.FromRgb(9, 9, 12),
                    new Point(0.25, 0.0),
                    new Point(0.75, 1.0));
                _powerIcon.Stroke = UiTheme.PureWhite;
                _coreBezel.BorderBrush = UiTheme.Brush(22, 255, 255, 255);
                // Crisp brief white border flash to acknowledge abort without garish neon
                _coreBorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                _coreBorderBrush.Color = UiTheme.PureWhiteColor;
                UiFactory.AnimateColor(_coreBorderBrush, Color.FromArgb(_isHovered ? (byte)255 : (byte)170, 255, 255, 255), 420);
                ApplyIdleVisualsForState(true, true);
            }
            else // Off
            {
                _waveLoopTimer.Stop();
                StopProgressArc();
                if (prev == PowerOrbState.Starting) StopRipplesImmediate(false);
                _core.Cursor = Cursors.Hand;
                _caption.Text = "Включить";
                _core.ToolTip = "Защита отключена. Нажмите, чтобы запустить winws2.";
                _core.Background = new LinearGradientBrush(
                    Color.FromRgb(22, 22, 27),
                    Color.FromRgb(9, 9, 12),
                    new Point(0.25, 0.0),
                    new Point(0.75, 1.0));
                _powerIcon.Stroke = UiTheme.Brush(230, 255, 255, 255);
                _coreBezel.BorderBrush = UiTheme.Brush(20, 255, 255, 255);
                ApplyIdleVisualsForState(animate, false);
            }
        }

        private void ApplyIdleVisualsForState(bool animate, bool skipBorderAnim = false)
        {
            bool active = (_state == PowerOrbState.Active);
            Color borderTarget = active ? UiTheme.PureWhiteColor : Color.FromArgb(_isHovered ? (byte)255 : (byte)170, 255, 255, 255);
            double haloTarget = active ? (_isHovered ? 0.92 : 0.72) : (_isHovered ? 0.42 : 0.08);
            double r1Target = active ? 0.92 : (_isHovered ? 0.72 : 0.48);
            double r2Target = active ? 0.68 : (_isHovered ? 0.45 : 0.28);
            double r3Target = active ? 0.48 : (_isHovered ? 0.30 : 0.16);
            _caption.Foreground = active ? UiTheme.PureWhite : (_isHovered ? UiTheme.PureWhite : UiTheme.TextSecondary);

            if (animate)
            {
                if (!skipBorderAnim) UiFactory.AnimateColor(_coreBorderBrush, borderTarget, 260);
                AnimateOpacity(_halo, haloTarget, 320);
                AnimateOpacity(_ringInner, r1Target, 280);
                AnimateOpacity(_ringMid, r2Target, 300);
                AnimateOpacity(_ringOuter, r3Target, 320);
            }
            else
            {
                _coreBorderBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                _coreBorderBrush.Color = borderTarget;
                SetOpacityImmediate(_halo, haloTarget);
                SetOpacityImmediate(_ringInner, r1Target);
                SetOpacityImmediate(_ringMid, r2Target);
                SetOpacityImmediate(_ringOuter, r3Target);
            }
        }

        public void TriggerRipple()
        {
            PlayRippleBurst(false);
        }

        private void PlayRippleBurst(bool subtle)
        {
            CubicEase easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

            // Luminous expanding wash behind the rings for physical depth
            double washPeak = subtle ? 0.22 : 0.38;
            DoubleAnimation washScale = new DoubleAnimation(0.96, subtle ? 1.72 : 1.92, TimeSpan.FromMilliseconds(680));
            washScale.EasingFunction = easeOut;
            DoubleAnimation washOpacity = new DoubleAnimation(washPeak, 0.0, TimeSpan.FromMilliseconds(680));
            washOpacity.EasingFunction = easeOut;
            _rippleFillScale.BeginAnimation(ScaleTransform.ScaleXProperty, washScale);
            _rippleFillScale.BeginAnimation(ScaleTransform.ScaleYProperty, washScale);
            _rippleFill.BeginAnimation(UIElement.OpacityProperty, washOpacity);

            // Three staggered concentric white rings (500–800 ms Ease Out)
            int[] delays = new int[] { 0, 140, 280 };
            int[] durations = new int[] { 680, 720, 760 };
            double[] endScales = subtle ? new double[] { 1.88, 1.66, 1.48 } : new double[] { 2.15, 1.90, 1.68 };
            double[] startOpacities = subtle ? new double[] { 0.50, 0.36, 0.24 } : new double[] { 0.88, 0.62, 0.42 };

            for (int i = 0; i < 3; i++)
            {
                TimeSpan begin = TimeSpan.FromMilliseconds(delays[i]);
                TimeSpan dur = TimeSpan.FromMilliseconds(durations[i]);

                DoubleAnimation scaleAnim = new DoubleAnimation(0.96, endScales[i], dur);
                scaleAnim.BeginTime = begin;
                scaleAnim.EasingFunction = easeOut;

                DoubleAnimation opAnim = new DoubleAnimation(startOpacities[i], 0.0, dur);
                opAnim.BeginTime = begin;
                opAnim.EasingFunction = easeOut;

                _rippleScales[i].BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                _rippleScales[i].BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
                _ripples[i].BeginAnimation(UIElement.OpacityProperty, opAnim);
            }
        }

        private void StopRipplesImmediate(bool fadeOut)
        {
            if (fadeOut)
            {
                AnimateOpacity(_rippleFill, 0.0, 240);
                for (int i = 0; i < _ripples.Length; i++)
                    AnimateOpacity(_ripples[i], 0.0, 240);
                return;
            }

            SetOpacityImmediate(_rippleFill, 0.0);
            _rippleFillScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _rippleFillScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            for (int i = 0; i < _ripples.Length; i++)
            {
                SetOpacityImmediate(_ripples[i], 0.0);
                _rippleScales[i].BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _rippleScales[i].BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _rippleScales[i].ScaleX = 1.0;
                _rippleScales[i].ScaleY = 1.0;
            }
        }

        private void StartProgressArc(bool bright)
        {
            AnimateOpacity(_progressArc, bright ? 0.92 : 0.55, 180);
            DoubleAnimation spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1050));
            spin.RepeatBehavior = RepeatBehavior.Forever;
            _arcRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
        }

        private void StopProgressArc()
        {
            _arcRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _arcRotate.Angle = 0;
            AnimateOpacity(_progressArc, 0.0, 180);
        }

        private static void AnimateOpacity(UIElement el, double target, int ms)
        {
            DoubleAnimation anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(ms));
            anim.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            el.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        private static void SetOpacityImmediate(UIElement el, double value)
        {
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.Opacity = value;
        }
    }
}
