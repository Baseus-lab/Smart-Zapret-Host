using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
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
        internal sealed class Palette
        {
            public readonly string Id, Name;
            public readonly Color Base, Surface, Elevated;

            public Palette(string id, string name, int background, int surface, int elevated)
            {
                Id = id;
                Name = name;
                Base = Rgb(background);
                Surface = Rgb(surface);
                Elevated = Rgb(elevated);
            }
        }

        internal sealed class Swatch
        {
            public readonly string Id, Name;
            public readonly Color Color;

            public Swatch(string id, string name, int rgb)
            {
                Id = id;
                Name = name;
                Color = Rgb(rgb);
            }
        }

        public static readonly Palette[] Themes = {
            new Palette("Graphite", "Графит",  0x101113, 0x191B1E, 0x25282D),
            new Palette("Midnight", "Полночь", 0x0D111A, 0x171E2D, 0x252F43),
            new Palette("Pine",     "Хвоя",    0x0C1615, 0x162522, 0x243B35),
            new Palette("Obsidian", "Обсидиан", 0x0B0E14, 0x151A24, 0x222B38),
            new Palette("Ocean", "Океан", 0x071723, 0x102838, 0x16384C),
            new Palette("Amethyst", "Аметист", 0x160F24, 0x241933, 0x362748),
            new Palette("Plum",     "Слива",   0x161019, 0x241B2A, 0x36283F)
        };

        public static readonly Swatch[] Accents = {
            new Swatch("Cyan",     "Лёд",      0x89DEEF),
            new Swatch("Blue",     "Небо",     0x9DBEFF),
            new Swatch("Lavender", "Лаванда",  0xC2ADFF),
            new Swatch("Rose",     "Роза",     0xFFA9C9),
            new Swatch("Peach",    "Персик",   0xFFB896),
            new Swatch("Honey",    "Мёд",      0xF5D284),
            new Swatch("Mint",     "Мята",     0x86E2BC),
            new Swatch("White",    "Белый",    0xFFFFFF)
        };

        public static Palette CurrentTheme { get; private set; }
        public static Swatch CurrentAccent { get; private set; }

        // One set of live brushes for every page, including controls off screen.
        public static readonly SolidColorBrush BgBase = new SolidColorBrush();
        public static readonly SolidColorBrush BgSidebar = new SolidColorBrush();
        public static readonly SolidColorBrush BgSurface = new SolidColorBrush();
        public static readonly SolidColorBrush BgSurfaceElevated = new SolidColorBrush();
        public static readonly SolidColorBrush BgSurfaceHover = new SolidColorBrush();
        public static readonly SolidColorBrush BgInput = new SolidColorBrush();
        public static readonly SolidColorBrush SoftHighlightBg = new SolidColorBrush();
        public static readonly SolidColorBrush BorderActive = new SolidColorBrush();
        public static readonly SolidColorBrush Accent = new SolidColorBrush();
        public static readonly SolidColorBrush BorderSubtle = Brush(23, 255, 255, 255);
        public static readonly SolidColorBrush BorderBright = Brush(42, 255, 255, 255);
        public static readonly SolidColorBrush PureBlack = Brush(Rgb(0x080B12));
        public static readonly SolidColorBrush TextPrimary = Brush(Rgb(0xEEF0F4));
        public static readonly SolidColorBrush PureWhite = TextPrimary;
        public static readonly SolidColorBrush Error = Brush(Rgb(0xFFA39C));
        public static readonly SolidColorBrush TextSecondary = Brush(Rgb(0xB9BFCA));
        public static readonly SolidColorBrush TextMuted = Brush(Rgb(0x9EA7B7));

        public static Color DwmBorderSubtleColor { get { return CurrentTheme.Elevated; } }
        public static Color DwmBorderActiveColor { get { return Mix(CurrentTheme.Base, CurrentAccent.Color, 0.56); } }

        public static void Load(string themeId, string accentId)
        {
            Palette theme = Array.Find(Themes, p => String.Equals(p.Id, themeId, StringComparison.OrdinalIgnoreCase));
            Swatch accent = Array.Find(Accents, a => String.Equals(a.Id, accentId, StringComparison.OrdinalIgnoreCase));
            int rgb;
            if (accent == null && accentId != null && System.Text.RegularExpressions.Regex.IsMatch(accentId, @"\A#[a-fA-F0-9]{6}\z") &&
                Int32.TryParse(accentId.Substring(1), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out rgb)) accent = Custom(rgb);
            Apply(theme ?? Themes[0], accent ?? Accents[0], false);
        }

        public static Swatch Custom(int rgb)
        {
            string code = "#" + rgb.ToString("X6");
            return new Swatch(code, code, rgb);
        }

        public static void Apply(Palette theme, Swatch accent, bool animate)
        {
            CurrentTheme = theme;
            CurrentAccent = accent;
            int ms = animate && SystemParameters.ClientAreaAnimation ? 200 : 0;
            Color c = accent.Color;
            if (accent.Id.StartsWith("#"))
                while (c.R * .213 + c.G * .715 + c.B * .072 < 162)
                    c = Mix(c, Colors.White, .12);
            Set(BgBase, theme.Base, ms);
            Set(BgSidebar, Mix(theme.Base, Colors.Black, 0.16), ms);
            Set(BgSurface, theme.Surface, ms);
            Set(BgSurfaceElevated, theme.Elevated, ms);
            Set(BgSurfaceHover, Mix(theme.Surface, c, 0.10), ms);
            Set(BgInput, Mix(theme.Base, theme.Surface, 0.25), ms);
            Set(SoftHighlightBg, Mix(theme.Surface, c, 0.09), ms);
            Set(Accent, c, ms);
            Set(BorderActive, Color.FromArgb(148, c.R, c.G, c.B), ms);
        }

        private static Color Rgb(int rgb)
        {
            return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        private static void Set(SolidColorBrush brush, Color target, int ms)
        {
            Color from = brush.Color;
            if (ms > 0 && (Color)brush.GetAnimationBaseValue(SolidColorBrush.ColorProperty) == target) return;
            brush.Color = target;
            Transition(brush, from, ms);
        }

        // Start from the currently displayed colour, including interrupted transitions.
        // A From-only animation returns to the live base value instead of pinning a stale colour.
        public static void Transition(SolidColorBrush brush, Color from, int ms)
        {
            ColorAnimation anim = null;
            if (ms > 0 && SystemParameters.ClientAreaAnimation)
            {
                anim = new ColorAnimation {
                    From = from, Duration = TimeSpan.FromMilliseconds(ms), FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
            }
            brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }

        public static SolidColorBrush LiveCopy(SolidColorBrush source)
        {
            SolidColorBrush brush = new SolidColorBrush();
            UiFactory.AnimateColor(brush, source, 0);
            return brush;
        }

        public static GradientStop Stop(SolidColorBrush source, double offset)
        {
            GradientStop stop = new GradientStop { Offset = offset };
            BindingOperations.SetBinding(stop, GradientStop.ColorProperty, new Binding("Color") { Source = source });
            return stop;
        }

        public static LinearGradientBrush Gradient(SolidColorBrush start, SolidColorBrush end)
        {
            LinearGradientBrush brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            brush.GradientStops.Add(Stop(start, 0));
            brush.GradientStops.Add(Stop(end, 1));
            return brush;
        }

        public static SolidColorBrush Brush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
        {
            return Brush(Color.FromArgb(a, r, g, b));
        }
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

    sealed class AppearancePicker : StackPanel
    {
        public AppearancePicker(Action save)
        {
            Children.Add(UiFactory.FieldLabel("Тема окна", new Thickness(0, 0, 0, 8)));
            UniformGrid themes = new UniformGrid { Columns = 4, Margin = new Thickness(-6, 0, -6, 16) };
            foreach (UiTheme.Palette theme in UiTheme.Themes)
            {
                Path check = Icons.Make(Icons.Check, 14, UiTheme.Accent, 2.2);
                check.HorizontalAlignment = HorizontalAlignment.Right;
                Grid caption = new Grid { Margin = new Thickness(12, 8, 12, 8) };
                caption.Children.Add(new TextBlock {
                    Text = theme.Name, FontSize = 13, FontWeight = FontWeights.Medium, Foreground = UiTheme.TextPrimary
                });
                caption.Children.Add(check);
                StackPanel tile = new StackPanel();
                tile.Children.Add(WindowPreview(theme));
                tile.Children.Add(caption);
                Border frame = new Border {
                    Child = tile, Background = UiTheme.Brush(theme.Base), CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(2), Margin = new Thickness(6, 0, 6, 0)
                };
                RadioButton button = Choice(theme.Name, frame, check, theme == UiTheme.CurrentTheme, UiTheme.BorderBright);
                button.Checked += delegate {
                    UiTheme.Apply(theme, UiTheme.CurrentAccent, true);
                    save();
                };
                themes.Children.Add(button);
            }
            Children.Add(themes);

            Children.Add(UiFactory.FieldLabel("Акцентный цвет", new Thickness(0, 0, 0, 8)));
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            StackPanel colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0) };
            TextBlock label = new TextBlock {
                Text = UiTheme.CurrentAccent.Name, FontSize = 13, Foreground = UiTheme.Accent,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
            };
            foreach (UiTheme.Swatch swatch in UiTheme.Accents)
            {
                Path check = Icons.Make(Icons.Check, 14, UiTheme.PureBlack, 2.4);
                Border dot = new Border {
                    Background = UiTheme.Brush(swatch.Color), Child = check, CornerRadius = new CornerRadius(14)
                };
                Border frame = new Border {
                    Width = 36, Height = 36, Child = dot, CornerRadius = new CornerRadius(18),
                    BorderThickness = new Thickness(2), Padding = new Thickness(2),
                    Margin = new Thickness(0, 0, 8, 0), Background = Brushes.Transparent
                };
                RadioButton button = Choice(swatch.Name, frame, check, swatch == UiTheme.CurrentAccent, Brushes.Transparent);
                button.Checked += delegate {
                    label.Text = swatch.Name;
                    UiTheme.Apply(UiTheme.CurrentTheme, swatch, true);
                    save();
                };
                colors.Children.Add(button);
            }
            row.Children.Add(colors);
            row.Children.Add(label);
            Children.Add(row);
            Button custom = UiFactory.SecondaryButton("＋  Свой цвет", 156, 36);
            custom.HorizontalAlignment = HorizontalAlignment.Left;
            custom.Margin = new Thickness(0, 10, 0, 0);
            custom.Click += delegate {
                using (var dialog = new System.Windows.Forms.ColorDialog())
                {
                    Color raw = UiTheme.CurrentAccent.Color;
                    dialog.Color = System.Drawing.Color.FromArgb(raw.R, raw.G, raw.B);
                    dialog.FullOpen = true;
                    if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    UiTheme.Swatch chosen = UiTheme.Custom(dialog.Color.ToArgb() & 0xFFFFFF);
                    foreach (RadioButton item in colors.Children) item.IsChecked = false;
                    label.Text = chosen.Name;
                    UiTheme.Apply(UiTheme.CurrentTheme, chosen, true);
                    save();
                    UiFactory.AnimatePageEnter(label);
                }
            };
            var hex = new TextBox { Width=95, VerticalContentAlignment=VerticalAlignment.Center, Margin=new Thickness(10,10,0,0), MaxLength=7, ToolTip="#RRGGBB" };
            hex.Text = UiTheme.CurrentAccent.Color.ToString().Replace("#FF", "#");
            hex.TextChanged += delegate {
                int rgb;
                if (hex.Text.Length!=7 || hex.Text[0]!='#' || !Int32.TryParse(hex.Text.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out rgb))return;
                foreach(RadioButton item in colors.Children)item.IsChecked=false;
                UiTheme.Swatch chosen=UiTheme.Custom(rgb);
                label.Text=chosen.Name;
                UiTheme.Apply(UiTheme.CurrentTheme,chosen,true);
                save();
            };
            var customBar=new StackPanel{Orientation=Orientation.Horizontal};
            customBar.Children.Add(custom);customBar.Children.Add(hex);
            Children.Add(customBar);
            Children.Add(new Border { Background = UiTheme.BorderSubtle, Height = 1, Margin = new Thickness(0, 16, 0, 16) });
        }

        // Separate parent panels give each row its own native keyboard radio group.
        private static RadioButton Choice(string name, Border frame, Path check, bool selected, Brush idleBorder)
        {
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            RadioButton button = new RadioButton {
                Content = frame, ToolTip = name, Cursor = Cursors.Hand, IsChecked = selected,
                Template = new ControlTemplate(typeof(RadioButton)) { VisualTree = presenter }
            };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            Action refresh = delegate {
                bool active = button.IsChecked == true;
                check.Visibility = active ? Visibility.Visible : Visibility.Hidden;
                frame.BorderBrush = button.IsKeyboardFocused ? UiTheme.PureWhite :
                    active ? UiTheme.Accent : button.IsMouseOver ? UiTheme.BorderActive :
                    idleBorder;
            };
            button.Checked += delegate { refresh(); };
            button.Unchecked += delegate { refresh(); };
            button.MouseEnter += delegate { refresh(); };
            button.MouseLeave += delegate { refresh(); };
            button.IsKeyboardFocusedChanged += delegate { refresh(); };
            refresh();
            return button;
        }

        // Use the same brushes as the window for live accents. Only the base palette varies.
        private static UIElement WindowPreview(UiTheme.Palette theme)
        {
            Grid window = new Grid { Height = 84, Margin = new Thickness(6, 6, 6, 0), IsHitTestVisible = false };
            window.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            window.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            Brush surface = UiTheme.Brush(theme.Surface);
            Brush raised = UiTheme.Brush(theme.Elevated);
            StackPanel nav = new StackPanel { Margin = new Thickness(4, 8, 4, 0) };
            nav.Children.Add(new Border {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = UiTheme.TextSecondary,
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8)
            });
            for (int i = 0; i < 5; i++)
                nav.Children.Add(new Border {
                    Height = i == 0 ? 6 : 3, Background = i == 0 ? UiTheme.Accent : UiTheme.BorderBright,
                    CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, i % 2 * 4, 6)
                });
            window.Children.Add(new Border {
                Background = UiTheme.Brush(UiTheme.Mix(theme.Base, Colors.Black, 0.16)),
                CornerRadius = new CornerRadius(6, 0, 0, 6), Child = nav,
                BorderBrush = UiTheme.BorderSubtle, BorderThickness = new Thickness(0, 0, 1, 0)
            });
            StackPanel overview = new StackPanel { Margin = new Thickness(6, 8, 4, 0) };
            overview.Children.Add(new Border {
                Background = UiTheme.TextMuted, Height = 4, Width = 24, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8)
            });
            DockPanel status = new DockPanel { Margin = new Thickness(6) };
            Border key = new Border {
                Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = UiTheme.Accent,
                Child = Icons.Make(Icons.Power, 8, UiTheme.PureBlack, 1)
            };
            DockPanel.SetDock(key, Dock.Right);
            status.Children.Add(key);
            StackPanel info = new StackPanel { Margin = new Thickness(0, 2, 6, 0) };
            info.Children.Add(new Border { Background = UiTheme.TextSecondary, Height = 3, CornerRadius = new CornerRadius(2) });
            info.Children.Add(new Border { Background = raised, Height = 6, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 4, 0, 0) });
            status.Children.Add(info);
            overview.Children.Add(new Border { Background = surface, CornerRadius = new CornerRadius(4), Child = status });
            UniformGrid lists = new UniformGrid { Columns = 2, Rows = 3, Margin = new Thickness(0, 6, 0, 0) };
            for (int i = 0; i < 6; i++)
                lists.Children.Add(new Border {
                    Height = 4, Background = raised, CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(0, 2, i % 2 == 0 ? 8 : 0, 2)
                });
            overview.Children.Add(lists);
            Grid.SetColumn(overview, 1);
            window.Children.Add(overview);
            return window;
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
            Focusable = true;
            Background = Brushes.Transparent;

            _trackBg = new SolidColorBrush();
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

            IsKeyboardFocusedChanged += delegate { UpdateEdge(); };
            MouseEnter += delegate { UpdateEdge(); };
            MouseLeave += delegate { UpdateEdge(); };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                Toggle();
            };
            KeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key != Key.Space) return;
                ev.Handled = true;
                if (!ev.IsRepeat) Toggle();
            };
        }

        private void Toggle()
        {
            if (!IsEnabled) return;
            SetState(!_isOn, true);
            if (Toggled != null) Toggled(_isOn);
        }

        private void UpdateEdge()
        {
            _track.BorderBrush = IsKeyboardFocused ? UiTheme.TextPrimary :
                _isOn ? UiTheme.Accent : IsMouseOver ? UiTheme.BorderActive : UiTheme.BorderBright;
        }

        public void SetState(bool value, bool animate)
        {
            _isOn = value;
            UpdateVisuals(animate);
        }

        private void UpdateVisuals(bool animate)
        {
            UiFactory.AnimateColor(_trackBg, _isOn ? UiTheme.Accent : UiTheme.BgSurfaceHover, animate ? 180 : 0);
            UpdateEdge();
            _thumb.Background = _isOn ? UiTheme.PureBlack : UiTheme.TextSecondary;
            double targetX = _isOn ? 20 : 0;

            if (animate && SystemParameters.ClientAreaAnimation)
            {
                DoubleAnimation slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(180));
                slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _thumbTransform.BeginAnimation(TranslateTransform.XProperty, slide);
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
            _borderBrushAnim = UiTheme.LiveCopy(UiTheme.BorderSubtle);
            _bgBrushAnim = UiTheme.LiveCopy(UiTheme.BgInput);
            Background = _bgBrushAnim;
            BorderBrush = _borderBrushAnim;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Cursor = Cursors.Hand;

            Grid g = new Grid { Margin = new Thickness(12, 0, 12, 0) };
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
                Background = UiTheme.BgSurface,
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
                PopupAnimation = SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None,
                Child = popBorder
            };
            _popup.Opened += delegate
            {
                AnimateArrow(180);
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderActive, 150);
            };
            _popup.Closed += delegate
            {
                AnimateArrow(0);
                if (!IsMouseOver)
                {
                    UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderSubtle, 150);
                    UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgInput, 150);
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
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderActive, 150);
                UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgSurface, 150);
                _arrow.Foreground = UiTheme.PureWhite;
            };
            MouseLeave += delegate
            {
                if (_popup.IsOpen) return;
                UiFactory.AnimateColor(_borderBrushAnim, UiTheme.BorderSubtle, 150);
                UiFactory.AnimateColor(_bgBrushAnim, UiTheme.BgInput, 150);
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
            DoubleAnimation rot = new DoubleAnimation(angle, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 180 : 0));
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
                SolidColorBrush rowBg = UiTheme.LiveCopy(active ? UiTheme.SoftHighlightBg : Brushes.Transparent);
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
                    Foreground = active ? UiTheme.Accent : UiTheme.TextSecondary,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 0, 12, 0)
                };
                Grid.SetColumn(tb, 0);
                rowGrid.Children.Add(tb);

                if (active)
                {
                    Path chk = Icons.Make(Icons.Check, 13, UiTheme.Accent, 2.0);
                    chk.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(chk, 1);
                    rowGrid.Children.Add(chk);
                }

                row.Child = rowGrid;
                row.MouseEnter += delegate
                {
                    UiFactory.AnimateColor(rowBg, UiTheme.BgSurfaceHover, 120);
                    tb.Foreground = UiTheme.PureWhite;
                };
                row.MouseLeave += delegate
                {
                    UiFactory.AnimateColor(rowBg, cap == _idx ? UiTheme.SoftHighlightBg : Brushes.Transparent, 120);
                    tb.Foreground = cap == _idx ? UiTheme.Accent : UiTheme.TextSecondary;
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
            Unloaded+=delegate{Pause();};
            IsVisibleChanged+=delegate{if(IsVisible)Resume();else Pause();};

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
                Resume();
            }
            else _timer.Stop();
        }

        public void Pause() { _timer.Stop(); }

        public void Resume()
        {
            if (_enabled && IsVisible && SystemParameters.ClientAreaAnimation && !_timer.IsEnabled) _timer.Start();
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
        public static void AnimateColor(SolidColorBrush brush, SolidColorBrush target, int ms)
        {
            if (brush == null || brush.IsFrozen) return;
            Color from = brush.Color;
            // Keep the control linked to its current state even after a theme change.
            BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding("Color") { Source = target });
            UiTheme.Transition(brush, from, ms);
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
            LinearGradientBrush bg = UiTheme.Gradient(UiTheme.BgSurface, UiTheme.BgSurfaceElevated);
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
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextSecondary,
                Margin = margin
            };
        }

        public static TextBlock Eyebrow(string text, Thickness margin)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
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
            bd.SetValue(Border.PaddingProperty, new Thickness(16, 0, 16, 0));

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
                trHover.Setters.Add(new Setter(Border.BackgroundProperty, new Binding { Source = UiTheme.BgSurfaceHover }, "bd"));
                trHover.Setters.Add(new Setter(Border.BorderBrushProperty, new Binding { Source = UiTheme.BorderActive }, "bd"));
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
                Path ic = Icons.Make(iconPath, 16, fg, 1.5);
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
                Background = primary ? UiTheme.Accent : UiTheme.BgSurfaceElevated,
                BorderBrush = primary ? UiTheme.Accent : UiTheme.BorderBright,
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
                AnimateScale(pressScale, 0.97, 120);
            };
            btn.PreviewMouseLeftButtonUp += delegate { AnimateScale(pressScale, 1.0, 130); };
            btn.MouseLeave += delegate { AnimateScale(pressScale, 1.0, 130); };
            if (width > 0) btn.Width = width;
            return btn;
        }

        public static void AnimateScale(ScaleTransform st, double target, int ms)
        {
            if (st == null) return;
            DoubleAnimation anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 0));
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
                CaretBrush = UiTheme.Accent,
                SelectionBrush = UiTheme.BorderActive,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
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
            trHover.Setters.Add(new Setter(Border.BorderBrushProperty, new Binding { Source = UiTheme.BorderBright }, "bd"));
            tpl.Triggers.Add(trHover);

            Trigger trFocus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            trFocus.Setters.Add(new Setter(Border.BorderBrushProperty, new Binding { Source = UiTheme.Accent }, "bd"));
            tpl.Triggers.Add(trFocus);

            tb.Template = tpl;
            return tb;
        }

        public static Border SpecRow(string iconData, string label, out TextBlock valueOut, out Ellipse dotOut)
        {
            Grid row = new Grid { MinHeight = 39 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel key = new StackPanel {
                Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center
            };
            key.Children.Add(Icons.Make(iconData, 16, UiTheme.TextMuted, 1.5));
            key.Children.Add(new TextBlock {
                Text = label, FontSize = 13, Foreground = UiTheme.TextSecondary, Margin = new Thickness(8, 0, 0, 0)
            });
            DockPanel value = new DockPanel {
                Margin = new Thickness(0, 8, 0, 8),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right
            };
            dotOut = new Ellipse {
                Width = 6, Height = 6, Fill = UiTheme.TextMuted, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed
            };
            valueOut = new TextBlock {
                Text = "—", FontSize = 13, Foreground = UiTheme.TextPrimary,
                TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            };
            value.Children.Add(dotOut);
            value.Children.Add(valueOut);
            Grid.SetColumn(value, 1);
            row.Children.Add(key);
            row.Children.Add(value);
            return new Border { Child = row, BorderBrush = UiTheme.BorderSubtle, BorderThickness = new Thickness(0, 0, 0, 1) };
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
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Path ic = Icons.Make(iconData, 16, UiTheme.TextSecondary, 1.5);
            ic.HorizontalAlignment = HorizontalAlignment.Left;
            ic.VerticalAlignment = VerticalAlignment.Center;
            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            sp.Children.Add(new TextBlock {
                Text = title, FontSize = 14, FontWeight = FontWeights.Medium,
                Foreground = UiTheme.TextPrimary, TextWrapping = TextWrapping.Wrap
            });
            sp.Children.Add(new TextBlock {
                Text = subtitle, FontSize = 12, Foreground = UiTheme.TextMuted,
                Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(sp, 1);
            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            badgeOut = new TextBlock { FontSize = 12, Foreground = UiTheme.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            Path chev = Icons.Make(Icons.ChevronRight, 16, UiTheme.TextMuted, 1.5);
            chev.Margin = new Thickness(4, 0, 0, 0);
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
                CornerRadius = new CornerRadius(8),
                MinHeight = 60,
                Padding = new Thickness(8, 8, 8, 8),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = st,
                Child = g
            };
            if (!String.IsNullOrEmpty(toolTip)) row.ToolTip = toolTip;

            row.MouseEnter += delegate
            {
                AnimateColor(bg, UiTheme.BgSurfaceHover, 140);
                AnimateColor(brd, UiTheme.BorderBright, 140);
                ic.Stroke = UiTheme.Accent;
                chev.Stroke = UiTheme.Accent;
            };
            row.MouseLeave += delegate
            {
                AnimateColor(bg, Brushes.Transparent, 140);
                AnimateColor(brd, Brushes.Transparent, 140);
                ic.Stroke = UiTheme.TextSecondary;
                chev.Stroke = UiTheme.TextMuted;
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
            if (!SystemParameters.ClientAreaAnimation) return;
            var group = new TransformGroup();
            var scale = new ScaleTransform(1, 1);
            var move = new TranslateTransform();
            group.Children.Add(scale);
            group.Children.Add(move);
            element.RenderTransformOrigin = new Point(.5, .15);
            element.RenderTransform = group;
            element.Opacity = 1;
            var duration = TimeSpan.FromMilliseconds(200);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var zoom = new DoubleAnimation(.985, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
            move.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(12, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        public static void AnimateCardAppear(UIElement element, int delayMs)
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            TranslateTransform tt = new TranslateTransform(0, 8);
            element.RenderTransform = tt;
            element.Opacity = 0;

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(210));
            fade.BeginTime = TimeSpan.FromMilliseconds(delayMs);
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

            DoubleAnimation slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(210));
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
            _bgBrush = UiTheme.LiveCopy(UiTheme.BgInput);
            _borderBrush = UiTheme.LiveCopy(UiTheme.BorderSubtle);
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
                UiFactory.AnimateColor(_bgBrush, UiTheme.Brush(26, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.Accent, 180);
                _dot.Fill = UiTheme.Accent;
                _label.Foreground = UiTheme.PureWhite;
            }
            else if (processing)
            {
                UiFactory.AnimateColor(_bgBrush, UiTheme.Brush(18, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderActive, 180);
                _dot.Fill = UiTheme.Accent;
                _label.Foreground = UiTheme.PureWhite;
                DoubleAnimation pulse = new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(520));
                pulse.AutoReverse = true;
                pulse.RepeatBehavior = new RepeatBehavior(3);
                _dot.BeginAnimation(UIElement.OpacityProperty, SystemParameters.ClientAreaAnimation ? pulse : null);
            }
            else if (active)
            {
                UiFactory.AnimateColor(_bgBrush, UiTheme.Brush(24, 255, 255, 255), 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderActive, 180);
                _dot.Fill = UiTheme.Accent;
                _label.Foreground = UiTheme.PureWhite;
            }
            else
            {
                UiFactory.AnimateColor(_bgBrush, UiTheme.BgInput, 180);
                UiFactory.AnimateColor(_borderBrush, UiTheme.BorderSubtle, 180);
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

    // The accent key and one progress arc share the same centre. Only an actual
    // pending operation animates the arc. The caption always names the action.
    sealed class PowerOrbButton : StackPanel
    {
        private readonly Button _key;
        private readonly Border _face;
        private readonly Ellipse _edge;
        private readonly Path _arc;
        private readonly RotateTransform _rotation = new RotateTransform();
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly TextBlock _caption;
        private readonly SolidColorBrush _fill = new SolidColorBrush();
        private readonly SolidColorBrush _ink = new SolidColorBrush();

        public event Action Clicked;
        public PowerOrbState State { get; private set; }

        public PowerOrbButton()
        {
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Center;
            Grid dial = new Grid { Width = 112, Height = 112, Background = Brushes.Transparent };
            _edge = new Ellipse { StrokeThickness = 1, Margin = new Thickness(4) };
            dial.Children.Add(_edge);
            _arc = new Path {
                Data = Geometry.Parse("M56,4 A52,52 0 0 1 108,56"), StrokeThickness = 2,
                Stroke = UiTheme.Accent, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _rotation
            };
            dial.Children.Add(_arc);
            Path icon = Icons.Make(Icons.Power, 32, _ink, 2.4);
            _face = new Border {
                Width = 88, Height = 88, CornerRadius = new CornerRadius(44), Child = icon, Background = _fill,
                BorderThickness = new Thickness(1), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale
            };
            dial.Children.Add(_face);
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            _key = new Button {
                Content = dial, Cursor = Cursors.Hand,
                Template = new ControlTemplate(typeof(Button)) { VisualTree = presenter }
            };
            _key.Click += delegate { if (Clicked != null) Clicked(); };
            _key.IsKeyboardFocusedChanged += delegate { UpdateEdge(); };
            _key.LostMouseCapture += delegate { Press(1); };
            _key.MouseEnter += delegate { UpdateEdge(); };
            _key.MouseLeave += delegate { UpdateEdge(); Press(1); };
            _key.PreviewMouseLeftButtonDown += delegate { Press(0.97); };
            _key.PreviewMouseLeftButtonUp += delegate { Press(1); };
            Children.Add(_key);
            _caption = new TextBlock {
                FontSize = 14, FontWeight = FontWeights.Medium, Foreground = UiTheme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0)
            };
            Children.Add(_caption);
            SetState(PowerOrbState.Off, false);
        }

        private void Press(double scale)
        {
            if (SystemParameters.ClientAreaAnimation) UiFactory.AnimateScale(_scale, scale, 140);
        }

        private void UpdateEdge()
        {
            _edge.Stroke = _key.IsKeyboardFocused ? UiTheme.TextPrimary : UiTheme.BorderBright;
            _face.BorderBrush = _key.IsMouseOver || State == PowerOrbState.Active ? UiTheme.Accent : UiTheme.BorderSubtle;
            _face.Opacity = _key.IsMouseOver && _key.IsEnabled ? 0.88 : 1;
        }

        public void SetState(PowerOrbState state, bool animate)
        {
            if (animate && State == state) return;
            State = state;
            bool pending = state == PowerOrbState.Starting || state == PowerOrbState.Stopping;
            bool active = state == PowerOrbState.Active;
            _key.IsEnabled = !pending;
            _key.Cursor = pending ? Cursors.Arrow : Cursors.Hand;
            _caption.Text = state == PowerOrbState.Starting ? "Запуск…" :
                state == PowerOrbState.Stopping ? "Остановка…" :
                active ? "Отключить" : state == PowerOrbState.Error ? "Повторить" : "Включить";
            _key.ToolTip = _caption.Text + " · winws2";
            System.Windows.Automation.AutomationProperties.SetName(_key, _caption.Text);
            int ms = animate ? 180 : 0;
            UiFactory.AnimateColor(_fill, pending || active ? UiTheme.BgSurfaceElevated : UiTheme.Accent, ms);
            UiFactory.AnimateColor(_ink, pending || active ? UiTheme.Accent : UiTheme.PureBlack, ms);
            UpdateEdge();
            _arc.Visibility = pending ? Visibility.Visible : Visibility.Hidden;
            DoubleAnimation spin = null;
            if (pending && SystemParameters.ClientAreaAnimation)
            {
                spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1000)) { RepeatBehavior = new RepeatBehavior(3) };
            }
            _rotation.BeginAnimation(RotateTransform.AngleProperty, spin);
        }
    }
}

