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
        // ============================================================
        // 1. OVERVIEW PAGE (Premium Monochrome Control Center)
        // ============================================================
        private void BuildOverviewPage(Grid host)
        {
            StackPanel page = new StackPanel();

            // Cohesive Hero Control Card
            Grid heroGrid = new Grid { ClipToBounds = false };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel heroLeft = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 28, 4)
            };

            _heroStatusPill = new StatusPill("ОТКЛЮЧЕНО");
            _heroStatusPill.Margin = new Thickness(0, 0, 0, 12);
            heroLeft.Children.Add(_heroStatusPill);

            _lblHeroStatus = new TextBlock
            {
                Text = "Защита отключена",
                FontSize = 26,
                FontWeight = FontWeights.Bold,
                Foreground = UiTheme.PureWhite
            };
            _lblHeroSub = new TextBlock
            {
                Text = "Выберите профиль справа и нажмите кнопку питания для запуска winws2",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 430,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            heroLeft.Children.Add(_lblHeroStatus);
            heroLeft.Children.Add(_lblHeroSub);

            // Live Uptime pill (shown when Active)
            StackPanel uptimeSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path clkIc = Icons.Make(Icons.Clock, 13, UiTheme.PureWhite, 1.8);
            clkIc.Margin = new Thickness(0, 0, 7, 0);
            _heroUptimeText = new TextBlock
            {
                Text = "Время работы: 00:00:00",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Consolas"),
                Foreground = UiTheme.PureWhite,
                VerticalAlignment = VerticalAlignment.Center
            };
            uptimeSp.Children.Add(clkIc);
            uptimeSp.Children.Add(_heroUptimeText);
            _heroUptimeBadge = new Border
            {
                Background = UiTheme.Brush(18, 255, 255, 255),
                BorderBrush = UiTheme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 5, 11, 5),
                Margin = new Thickness(0, 14, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed,
                Child = uptimeSp
            };
            heroLeft.Children.Add(_heroUptimeBadge);

            // Inline error message banner (shown only if Engine.StartZapret fails)
            StackPanel errSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path errIc = Icons.Make(Icons.Alert, 13, UiTheme.PureWhite, 1.9);
            errIc.Margin = new Thickness(0, 1, 8, 0);
            errIc.VerticalAlignment = VerticalAlignment.Top;
            _heroErrorText = new TextBlock
            {
                Text = "",
                FontSize = 12,
                Foreground = UiTheme.PureWhite,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 410
            };
            errSp.Children.Add(errIc);
            errSp.Children.Add(_heroErrorText);
            _heroErrorBanner = new Border
            {
                Background = UiTheme.Brush(22, 255, 255, 255),
                BorderBrush = UiTheme.BorderActive,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 7, 12, 7),
                Margin = new Thickness(0, 14, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed,
                Child = errSp
            };
            heroLeft.Children.Add(_heroErrorBanner);

            Grid.SetColumn(heroLeft, 0);

            // Right zone: framed profile selector + centerpiece circular Power Orb
            StackPanel heroRight = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = false
            };

            StackPanel profBox = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 26, 0)
            };
            profBox.Children.Add(UiFactory.Eyebrow("Профиль обхода", new Thickness(2, 0, 0, 7)));
            _cmbHomeProf = new DarkCombo(244, 40);
            _cmbHomeProf.ToolTip = "Активный профиль аргументов для winws2. Если защита уже запущена, отключите и включите её для применения нового профиля.";
            _cmbHomeProf.SetItems(Engine.GetProfiles());
            _cmbHomeProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbHomeProf.SelectedIndex < 0) _cmbHomeProf.SelectedIndex = 0;
            _cmbHomeProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbHomeProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbHomeProf.SelectedItem);
            };
            profBox.Children.Add(_cmbHomeProf);
            profBox.Children.Add(new TextBlock
            {
                Text = "Локальный движок winws2 · не VPN",
                FontSize = 11,
                Foreground = UiTheme.TextMuted,
                Margin = new Thickness(2, 7, 0, 0)
            });

            _powerOrb = new PowerOrbButton();
            _powerOrb.Clicked += async delegate { await ToggleZapretFlowAsync(); };

            heroRight.Children.Add(profBox);
            heroRight.Children.Add(_powerOrb);
            Grid.SetColumn(heroRight, 1);

            heroGrid.Children.Add(heroLeft);
            heroGrid.Children.Add(heroRight);

            _heroBorderBrush = new SolidColorBrush(UiTheme.BorderBrightColor);
            LinearGradientBrush heroBg = new LinearGradientBrush(
                Color.FromRgb(18, 18, 23),
                Color.FromRgb(10, 10, 13),
                new Point(0.0, 0.0),
                new Point(1.0, 1.0));
            heroBg.Freeze();

            _heroCard = new Border
            {
                Background = heroBg,
                BorderBrush = _heroBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(28, 18, 28, 18),
                Margin = new Thickness(0, 0, 0, 26),
                ClipToBounds = false,
                Child = heroGrid
            };
            _heroCard.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 28,
                ShadowDepth = 8,
                Opacity = 0.55
            };
            page.Children.Add(_heroCard);

            // Two Wide Open Columns
            Grid cols = new Grid();
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            // Left Column: System State Specs + AutoTune card at bottom-left
            StackPanel leftCol = new StackPanel();
            leftCol.Children.Add(MakeSectionHeader(Icons.Cpu, "Состояние системы"));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Power, "Статус Zapret", out _specZapret, out _specZapretDot));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Bolt, "Активный профиль", out _specProfile));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Clock, "Время работы", out _specUptime));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Globe, "Smart Hosts", out _specHosts, out _specHostsDot));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Compass, "Текущий DNS", out _specDns));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Send, "Telegram Proxy", out _specTg, out _specTgDot));
            leftCol.Children.Add(UiFactory.SpecRow(Icons.Sliders, "Сетевой адаптер", out _specAdapter));

            Border autoTuneRow = UiFactory.InteractiveActionRow(
                Icons.Activity,
                "Автоподбор настроек (AutoTune)",
                "Проверка конфликтов, списков, DNS, Hosts и сервисов",
                async delegate
                {
                    await Guard(async delegate
                    {
                        _actAutoBadge.Text = "Работа...";
                        try
                        {
                            string res = await Engine.AutoTuneAsync(new Progress<string>(delegate(string m) { Toast(m); }));
                            Toast(res);
                            RefreshStat();
                        }
                        finally { _actAutoBadge.Text = "Запуск"; }
                    });
                },
                out _actAutoBadge,
                "Автоматически проверяет конфликты процессов, системные списки, DNS, Smart Hosts и доступность сервисов.");
            leftCol.Children.Add(UiFactory.Surface(autoTuneRow, new Thickness(0, 22, 0, 0), 6));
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
                        _actHostsBadge.Text = "Работа...";
                        try
                        {
                            Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                            RefreshStat();
                        }
                        finally { RefreshStat(); }
                    });
                },
                out _actHostsBadge,
                "Выполняет TLS/SNI-проверку IP-адресов и обновляет управляемый блок в системном файле hosts."));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Compass,
                "Назначить Cloudflare / Quad9",
                "Быстро применить DNS 1.1.1.1 / 9.9.9.9",
                async delegate
                {
                    await Guard(async delegate
                    {
                        _actDnsBadge.Text = "Работа...";
                        try
                        {
                            await Task.Run(delegate { Engine.SetDns("1.1.1.1", "9.9.9.9"); });
                            Toast("DNS применены (1.1.1.1 / 9.9.9.9)");
                            RefreshStat();
                        }
                        finally { _actDnsBadge.Text = "1.1.1.1"; }
                    });
                },
                out _actDnsBadge,
                "Назначает DNS 1.1.1.1 и 9.9.9.9 на выбранный сетевой адаптер с сохранением исходных настроек."));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Send,
                "Telegram WebSocket Proxy",
                "Запустить или остановить локальный туннель 1080",
                async delegate { await Guard(ToggleTgProxyFlowAsync); },
                out _actTgBadge,
                "Управляет локальным прокси TgWsProxy_windows.exe на адресе 127.0.0.1:1080."));

            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Folder,
                "Резервные копии Hosts",
                "Открыть папку data\\backups\\hosts",
                delegate
                {
                    try { Process.Start("explorer.exe", Engine.GetHostsBackupDirectory()); }
                    catch (Exception ex) { Toast(ex.Message, true); }
                },
                out _actBackupBadge,
                "Открывает каталог с автоматическими резервными копиями системного файла hosts в Проводнике."));

            TextBlock diagBadge;
            rightCol.Children.Add(UiFactory.InteractiveActionRow(
                Icons.Activity,
                "Перейти к диагностике",
                "Проверить доступность YouTube, Discord, EOS и API",
                delegate { SwitchPage("Diagnostics", true); },
                out diagBadge,
                "Открывает страницу параллельной HTTPS-диагностики ключевых сервисов."));
            diagBadge.Text = "6 узлов";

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

            UiFactory.AnimateCardAppear(_heroCard, 0);
            UiFactory.AnimateCardAppear(cols, 70);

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
            Grid head = new Grid();
            head.Children.Add(new TextBlock { Text = "Управление профилями (winws2)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });
            _zapretStatusPill = new StatusPill("Остановлен");
            _zapretStatusPill.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(_zapretStatusPill);
            pCtrl.Children.Add(head);

            pCtrl.Children.Add(new TextBlock
            {
                Text = "Выберите готовый или пользовательский профиль, запустите защиту или отредактируйте аргументы winws2.",
                FontSize = 12.5,
                Foreground = UiTheme.TextSecondary,
                Margin = new Thickness(0, 4, 0, 14),
                TextWrapping = TextWrapping.Wrap
            });

            pCtrl.Children.Add(UiFactory.FieldLabel("Активный профиль", new Thickness(0, 0, 0, 6)));
            WrapPanel row1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            _cmbProf = new DarkCombo(320, 38);
            _cmbProf.Margin = new Thickness(0, 0, 10, 8);
            _cmbProf.ToolTip = "Список встроенных и пользовательских профилей из папки profiles.";
            _cmbProf.SetItems(Engine.GetProfiles());
            _cmbProf.SelectedItem = SettingsManager.Current.SelectedProfile;
            if (_cmbProf.SelectedIndex < 0) _cmbProf.SelectedIndex = 0;
            _cmbProf.SelectionChanged += delegate
            {
                if (_suppressProfileSync || _cmbProf.SelectedItem == null) return;
                SelectProfileGlobal(_cmbProf.SelectedItem);
            };

            _btnZapretStart = UiFactory.PrimaryButton("Запустить", 132, 38, Icons.Power);
            _btnZapretStart.Margin = new Thickness(0, 0, 8, 8);
            _btnZapretStart.ToolTip = "Запускает выбранный профиль в движке winws2.";
            _btnZapretStart.Click += async delegate
            {
                string profile = _cmbProf.SelectedItem ?? SettingsManager.Current.SelectedProfile;
                await StartZapretFlowAsync(profile);
            };

            _btnZapretStop = UiFactory.SecondaryButton("Остановить", 124, 38);
            _btnZapretStop.Margin = new Thickness(0, 0, 8, 8);
            _btnZapretStop.ToolTip = "Останавливает собственный процесс winws2 и снимает управляемые записи Smart Hosts.";
            _btnZapretStop.Click += async delegate
            {
                await StopZapretFlowAsync();
            };

            _btnDelProf = UiFactory.SecondaryButton("Удалить", 110, 38, Icons.Trash);
            _btnDelProf.Margin = new Thickness(0, 0, 0, 8);
            _btnDelProf.ToolTip = "Удаляет выбранный пользовательский профиль. Встроенные профили защищены от удаления.";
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
            row1.Children.Add(_btnZapretStart);
            row1.Children.Add(_btnZapretStop);
            row1.Children.Add(_btnDelProf);
            pCtrl.Children.Add(row1);

            WrapPanel row2 = new WrapPanel();
            Button bFixLists = UiFactory.SecondaryButton("Обновить системные списки (Twitch, Steam, AI, GitHub)", 0, 34, Icons.Refresh);
            bFixLists.Margin = new Thickness(0, 0, 10, 6);
            bFixLists.ToolTip = "Восстанавливает и обновляет встроенные списки доменов в папке lists (пользовательские файлы сохраняются).";
            bFixLists.Click += async delegate
            {
                await Guard(async delegate
                {
                    await Task.Run(delegate { Engine.FixLists(); });
                    LoadSelectedUserList();
                    Toast("Списки доменов обновлены");
                });
            };
            Button bLoadToEdit = UiFactory.SecondaryButton("Загрузить текущий в редактор", 0, 34, Icons.Edit);
            bLoadToEdit.Margin = new Thickness(0, 0, 0, 6);
            bLoadToEdit.ToolTip = "Копирует аргументы выбранного профиля в форму редактора ниже для создания или правки копии.";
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
            page.Children.Add(UiFactory.Surface(pCtrl, new Thickness(0, 0, 0, 16), 22));

            // Two-column editor below: Profile Editor | User Lists Editor
            Grid editorsGrid = new Grid();
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            editorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel pEd = new StackPanel();
            pEd.Children.Add(new TextBlock { Text = "Редактор профиля", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 3) });
            pEd.Children.Add(new TextBlock { Text = "Создайте свой набор аргументов winws2 и сохраните под новым именем.", FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
            pEd.Children.Add(UiFactory.FieldLabel("Имя пользовательского профиля", new Thickness(0, 0, 0, 5)));
            Grid edRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            edRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            edRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _txtAltName = UiFactory.DarkInput("MyCustomAlt", 0, 35);
            _txtAltName.ToolTip = "Имя файла профиля (будет сохранён в папке profiles).";
            Grid.SetColumn(_txtAltName, 0);
            Button bSaveAlt = UiFactory.PrimaryButton("Сохранить", 112, 35);
            bSaveAlt.Margin = new Thickness(8, 0, 0, 0);
            bSaveAlt.ToolTip = "Сохраняет указанные аргументы как пользовательский профиль.";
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
            Grid.SetColumn(bSaveAlt, 1);
            edRow.Children.Add(_txtAltName);
            edRow.Children.Add(bSaveAlt);
            pEd.Children.Add(edRow);
            pEd.Children.Add(UiFactory.FieldLabel("Аргументы winws2", new Thickness(0, 0, 0, 5)));
            _txtAltArgs = UiFactory.DarkInput(
                "--wf-tcp-out=80,443 --lua-init=@%LUA%blobs.lua --lua-init=@%LUA%zapret-lib.lua --lua-init=@%LUA%zapret-antidpi.lua --new --filter-tcp=443 --hostlist=%LISTS%list-general.txt --payload=tls_client_hello --lua-desync=multisplit:pos=1",
                0, 155, true, true);
            _txtAltArgs.ToolTip = "Поддерживаются подстановки %LUA% и %LISTS%.";
            pEd.Children.Add(_txtAltArgs);
            Border edCard = UiFactory.Surface(pEd, new Thickness(0), 20);
            Grid.SetColumn(edCard, 0);

            StackPanel pLists = new StackPanel();
            pLists.Children.Add(new TextBlock { Text = "Пользовательские списки", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 3) });
            pLists.Children.Add(new TextBlock { Text = "Не перезаписываются при обновлении встроенных списков.", FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });
            pLists.Children.Add(UiFactory.FieldLabel("Файл списка", new Thickness(0, 0, 0, 5)));
            Grid listTools = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            listTools.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            listTools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _cmbUserList = new DarkCombo(0, 35);
            _cmbUserList.ToolTip = "list-general-user.txt — включить домены в обход; list-exclude-user.txt / ipset-exclude-user.txt — исключения.";
            _cmbUserList.SetItems(new string[] { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" });
            _cmbUserList.SelectedIndex = 0;
            _cmbUserList.SelectionChanged += delegate { LoadSelectedUserList(); };
            Grid.SetColumn(_cmbUserList, 0);
            Button bSaveList = UiFactory.SecondaryButton("Сохранить", 112, 35);
            bSaveList.Margin = new Thickness(8, 0, 0, 0);
            bSaveList.ToolTip = "Сохраняет изменения в выбранном пользовательском файле списка.";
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
            Grid.SetColumn(bSaveList, 1);
            listTools.Children.Add(_cmbUserList);
            listTools.Children.Add(bSaveList);
            pLists.Children.Add(listTools);
            pLists.Children.Add(UiFactory.FieldLabel("Записи (по одному домену или IP на строку)", new Thickness(0, 0, 0, 5)));
            _txtUserListContent = UiFactory.DarkInput("", 0, 155, true, true);
            _txtUserListContent.ToolTip = "Указывайте домены без https:// (например: example.com).";
            LoadSelectedUserList();
            pLists.Children.Add(_txtUserListContent);
            Border listCard = UiFactory.Surface(pLists, new Thickness(0), 20);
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
        // 5. TELEGRAM PROXY PAGE
        // ============================================================
        private void BuildTelegramPage(Grid host)
        {
            StackPanel page = new StackPanel();
            StackPanel card = new StackPanel();

            Grid head = new Grid();
            head.Children.Add(new TextBlock { Text = "Локальный Telegram WebSocket Proxy (127.0.0.1:1080)", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });
            _tgStatusPill = new StatusPill("Выключен");
            _tgStatusPill.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(_tgStatusPill);
            card.Children.Add(head);

            card.Children.Add(new TextBlock
            {
                Text = "Официальный релиз " + Engine.TgProxyReleaseTag + " проверяется по SHA-256 и PE/MZ-заголовку перед запуском.",
                FontSize = 12.5,
                Foreground = UiTheme.TextSecondary,
                Margin = new Thickness(0, 4, 0, 8),
                TextWrapping = TextWrapping.Wrap
            });

            _tgFileStatusText = new TextBlock
            {
                Text = "Проверка локального файла TgWsProxy_windows.exe...",
                FontSize = 11.5,
                Foreground = UiTheme.TextMuted,
                Margin = new Thickness(0, 0, 0, 16)
            };
            card.Children.Add(_tgFileStatusText);

            WrapPanel btnRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
            Button bStart = UiFactory.PrimaryButton("Запустить TG Proxy", 178, 38, Icons.Send);
            bStart.Margin = new Thickness(0, 0, 10, 8);
            bStart.ToolTip = "Запускает локальный WebSocket-прокси на 127.0.0.1:1080 (при необходимости скачает и проверит бинарник).";
            bStart.Click += async delegate { await Guard(StartTgProxyFlowAsync); };
            _btnTgStop = UiFactory.SecondaryButton("Остановить", 132, 38);
            _btnTgStop.Margin = new Thickness(0, 0, 10, 8);
            _btnTgStop.ToolTip = "Останавливает запущенный процесс TgWsProxy_windows.exe.";
            _btnTgStop.Click += async delegate
            {
                await Guard(async delegate
                {
                    bool stopped = await Task.Run(delegate { return Engine.StopTgProxy(); });
                    Toast(stopped ? "TG Proxy остановлен" : "TG Proxy не был запущен");
                    RefreshStat();
                });
            };
            Button bVerify = UiFactory.SecondaryButton("Скачать / проверить " + Engine.TgProxyReleaseTag, 0, 38, Icons.Refresh);
            bVerify.Margin = new Thickness(0, 0, 0, 8);
            bVerify.ToolTip = "Загружает релиз с GitHub или проверяет целостность уже скачанного файла по SHA-256.";
            bVerify.Click += async delegate
            {
                await Guard(async delegate
                {
                    if (await Engine.DownloadTgProxyAsync(new Progress<string>(delegate(string m) { Toast(m); })))
                        Toast("TgWsProxy " + Engine.TgProxyReleaseTag + " проверен и готов");
                    else
                        Toast("Ошибка проверки/загрузки (проверьте доступ к GitHub)", true);
                    RefreshStat();
                });
            };
            btnRow.Children.Add(bStart);
            btnRow.Children.Add(_btnTgStop);
            btnRow.Children.Add(bVerify);
            card.Children.Add(btnRow);

            Border sep = new Border { Height = 1, Background = UiTheme.Brush(16, 255, 255, 255), Margin = new Thickness(0, 4, 0, 16) };
            card.Children.Add(sep);

            card.Children.Add(UiFactory.FieldLabel("Домен Cloudflare Worker (опционально, для совместимости settings.ini)", new Thickness(0, 0, 0, 6)));
            Grid wRow = new Grid();
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _txtWorker = UiFactory.DarkInput(SettingsManager.Current.CfWorkerDomain, 0, 36);
            _txtWorker.MaxWidth = 460;
            _txtWorker.HorizontalAlignment = HorizontalAlignment.Stretch;
            _txtWorker.ToolTip = "Сохраняется в data\\settings.ini для совместимости со старыми конфигурациями.";
            Grid.SetColumn(_txtWorker, 0);
            Button bSaveW = UiFactory.SecondaryButton("Сохранить", 118, 36);
            bSaveW.Margin = new Thickness(10, 0, 0, 0);
            bSaveW.ToolTip = "Сохраняет указанный домен Worker в настройки.";
            bSaveW.Click += delegate
            {
                SettingsManager.Current.CfWorkerDomain = _txtWorker.Text.Trim();
                SettingsManager.Save();
                Toast("Домен Worker сохранён");
            };
            Grid.SetColumn(bSaveW, 1);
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

            Grid head = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            WrapPanel topBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            Button bRun = UiFactory.PrimaryButton("Запустить диагностику сервисов", 0, 36, Icons.Activity);
            bRun.Margin = new Thickness(0, 0, 10, 6);
            bRun.ToolTip = "Выполняет параллельную HTTPS-проверку 6 ключевых сервисов и API.";
            bRun.Click += async delegate { await RunVisualDiagnosticsAsync(); };
            Button bCopy = UiFactory.SecondaryButton("Копировать отчёт", 0, 36, Icons.Copy);
            bCopy.Margin = new Thickness(0, 0, 10, 6);
            bCopy.ToolTip = "Копирует результаты последней проверки в буфер обмена.";
            bCopy.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_lastDiagReport)) { Toast("Сначала запустите диагностику", true); return; }
                CopyText(_lastDiagReport, "Отчёт диагностики скопирован");
            };
            Button bWhy = UiFactory.SecondaryButton("Что не так?", 0, 36, Icons.Info);
            bWhy.Margin = new Thickness(0, 0, 10, 6);
            bWhy.ToolTip = "Проверяет конфликтующие процессы, файлы bin, DNS и доступность сайтов.";
            bWhy.Click += async delegate { await ExplainProblemsAsync(); };
            Button bPick = UiFactory.SecondaryButton("Подобрать профиль", 0, 36, Icons.Bolt);
            bPick.Margin = new Thickness(0, 0, 10, 6);
            bPick.ToolTip = "По очереди тестирует профили winws2 и выбирает лучший рабочий вариант.";
            bPick.Click += async delegate { await PickProfileAsync(); };
            topBtns.Children.Add(bRun);
            topBtns.Children.Add(bCopy);
            topBtns.Children.Add(bWhy);
            topBtns.Children.Add(bPick);
            Grid.SetColumn(topBtns, 0);

            _diagSummaryPill = new StatusPill("Ожидание проверки");
            _diagSummaryPill.VerticalAlignment = VerticalAlignment.Top;
            _diagSummaryPill.Margin = new Thickness(8, 5, 0, 0);
            Grid.SetColumn(_diagSummaryPill, 1);

            head.Children.Add(topBtns);
            head.Children.Add(_diagSummaryPill);
            page.Children.Add(head);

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
                Grid cardHead = new Grid();
                cardHead.Children.Add(new TextBlock { Text = services[i][0], FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });

                StackPanel pillSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                dc.Dot = new Ellipse { Width = 7, Height = 7, Fill = UiTheme.TextMuted, Margin = new Thickness(0, 0, 7, 0) };
                dc.StatusBadge = new TextBlock { Text = "Ожидание", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextSecondary };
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
                cardHead.Children.Add(badge);

                sp.Children.Add(cardHead);
                sp.Children.Add(new TextBlock { Text = services[i][1], FontSize = 11.5, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 5, 0, 8) });
                dc.DetailText = new TextBlock { Text = "Нажмите «Запустить диагностику сервисов» для проверки", FontSize = 12, Foreground = UiTheme.TextSecondary, TextWrapping = TextWrapping.Wrap };
                sp.Children.Add(dc.DetailText);

                Thickness m = (i % 2 == 0) ? new Thickness(0, 0, 8, 14) : new Thickness(8, 0, 0, 14);
                Border cardSurface = UiFactory.Surface(sp, m, 18);
                SolidColorBrush cBrd = new SolidColorBrush(UiTheme.BorderSubtleColor);
                cardSurface.BorderBrush = cBrd;
                cardSurface.MouseEnter += delegate { UiFactory.AnimateColor(cBrd, UiTheme.BorderBrightColor, 140); };
                cardSurface.MouseLeave += delegate { UiFactory.AnimateColor(cBrd, UiTheme.BorderSubtleColor, 140); };
                grid.Children.Add(cardSurface);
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

        private static Task<ServiceCheckResult[]> CheckSitesAsync()
        {
            return Engine.DiagnoseServicesStructuredAsync(new Progress<ServiceCheckResult>(delegate(ServiceCheckResult item) { }));
        }

        private async Task ExplainProblemsAsync()
        {
            await Guard(async delegate
            {
                Toast("Проверяю программу и сайты, подождите...");
                bool running = Engine.IsZapretRunning();
                List<string> problems = new List<string>();

                int engines = 0;
                foreach (string processName in new string[] { "winws", "winws2", "goodbyedpi" })
                {
                    Process[] found = Process.GetProcessesByName(processName);
                    engines += found.Length;
                    foreach (Process proc in found)
                    {
                        if (proc != null) proc.Dispose();
                    }
                }
                if (engines > (running ? 1 : 0))
                    problems.Add("Работает ещё один обход (zapret или GoodbyeDPI). Закройте его в диспетчере задач.");

                foreach (string file in new string[] { "winws2.exe", "WinDivert.dll", "WinDivert64.sys", "cygwin1.dll" })
                    if (!File.Exists(System.IO.Path.Combine(Program.BaseDir, "bin", file)))
                        problems.Add("Нет файла bin\\" + file + ". Возможно, его убрал антивирус: добавьте папку в исключения и распакуйте программу заново.");

                bool dns = await Task.Run(delegate
                {
                    try { return System.Net.Dns.GetHostAddresses("www.youtube.com").Length > 0; }
                    catch { return false; }
                });
                if (!dns) problems.Add("DNS не находит youtube.com. Проверьте интернет или смените DNS в программе.");

                ServiceCheckResult[] results = await CheckSitesAsync();
                string[] failed = results.Where(item => !item.Ok).Select(item => item.Label).ToArray();
                if (!running) problems.Add("Обход сейчас выключен. Включите его.");
                if (failed.Length > 0)
                    problems.Add("Не отвечают: " + String.Join(", ", failed) + (running ? ". Нажмите «Подобрать профиль»." : "."));

                string report = problems.Count == 0
                    ? "Проблем не найдено: обход включён, проверенные сайты отвечают."
                    : String.Join("\n\n", problems.ToArray());
                Logger.Info("Health", "Проверка «Что не так?»", report);
                MessageBox.Show(this, report, "Что не так?");
            });
        }

        private async Task PickProfileAsync()
        {
            await Guard(async delegate
            {
                if (MessageBox.Show(this, "Программа по очереди включит все профили и проверит сайты. Это займёт несколько минут, соединения могут прерываться. Начать?",
                        "Подбор профиля", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;

                bool wasRunning = Engine.IsZapretRunning();
                string previous = SettingsManager.Current.SelectedProfile;
                string best = null;
                int bestScore = 0;
                foreach (string profile in Engine.GetProfiles())
                {
                    if (_allowClose) return;
                    string name = profile;
                    Toast("Проверяю профиль: " + name);
                    bool started = await Task.Run(delegate { string error; return Engine.StartZapret(name, out error); });
                    if (!started) continue;
                    await Task.Delay(2000);
                    ServiceCheckResult[] results = await CheckSitesAsync();
                    // YouTube и Discord важнее остальных сайтов
                    int score = results.Where(item => item.Ok).Sum(item => item.Label == "YouTube" || item.Label == "Discord" ? 10 : 1);
                    Logger.Info("Health", "Профиль проверен: " + name, "баллы: " + score);
                    if (score > bestScore) { bestScore = score; best = name; }
                    if (results.All(item => item.Ok)) break;
                }

                string verdict;
                if (bestScore >= 10)
                {
                    string chosen = best;
                    SelectProfileGlobal(chosen);
                    bool ok = await Task.Run(delegate { string error; return Engine.StartZapret(chosen, out error); });
                    verdict = !ok ? "Лучший профиль «" + chosen + "» не удалось включить повторно. Нажмите «Что не так?»."
                        : bestScore >= 20 ? "Этот работает: «" + chosen + "». Включаю."
                        : "Работает частично: «" + chosen + "» открывает только YouTube или только Discord. Он включён.";
                }
                else
                {
                    await Task.Run(delegate
                    {
                        string error;
                        if (wasRunning) Engine.StartZapret(previous, out error);
                        else Engine.StopZapret();
                    });
                    verdict = "Ни один профиль не открыл YouTube и Discord. Нажмите «Что не так?».";
                }
                RefreshStat();
                MessageBox.Show(this, verdict, "Подбор профиля");
            });
        }

        private async Task RunVisualDiagnosticsAsync()
        {
            await Guard(async delegate
            {
                if (_diagSummaryPill != null) _diagSummaryPill.SetState("Проверка...", false, true, false);
                foreach (DiagCardUi c in _diagCards)
                {
                    c.Dot.Fill = UiTheme.PureWhite;
                    c.StatusBadge.Text = "Проверка...";
                    c.StatusBadge.Foreground = UiTheme.TextSecondary;
                    c.DetailText.Text = "Выполняется HTTPS-запрос...";
                    c.DetailText.Foreground = UiTheme.TextSecondary;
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
                if (_diagSummaryPill != null)
                    _diagSummaryPill.SetState("Доступно: " + okCount + " из " + results.Length, okCount == results.Length, false, okCount == 0);
                _lastDiagReport = String.Join(Environment.NewLine, results.Where(delegate(ServiceCheckResult r) { return r != null; })
                    .Select(delegate(ServiceCheckResult r) { return r.Label + ": " + r.Summary; }).ToArray());
                Toast("Диагностика завершена: доступно " + okCount + " из " + results.Length, okCount == 0);
            });
        }

        // ============================================================
        // 7. ACTIVITY LOG PAGE
        // ============================================================
        private void BuildLogPage(Grid host)
        {
            StackPanel page = new StackPanel();

            Grid toolbar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel filters = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[][] levels = new string[][]
            {
                new string[] { "ALL", "Показать все записи журнала" },
                new string[] { "INFO", "Только информационные события" },
                new string[] { "WARN", "Только предупреждения" },
                new string[] { "ERROR", "Только ошибки" }
            };
            foreach (string[] lv in levels)
            {
                string cap = lv[0];
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(13, 6, 13, 6),
                    Margin = new Thickness(0, 0, 6, 0),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = lv[1],
                    Child = new TextBlock { Text = cap, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite }
                };
                pill.MouseEnter += delegate
                {
                    if (_activeLogFilter != cap) pill.BorderBrush = UiTheme.BorderBright;
                };
                pill.MouseLeave += delegate
                {
                    if (_activeLogFilter != cap) pill.BorderBrush = UiTheme.BorderSubtle;
                };
                pill.MouseLeftButtonUp += delegate
                {
                    _activeLogFilter = cap;
                    UpdateLogFilterPills();
                    RefreshLog();
                };
                _logFilterPills[cap] = pill;
                filters.Children.Add(pill);
            }
            UpdateLogFilterPills();
            Grid.SetColumn(filters, 0);

            _logCountText = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = UiTheme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };
            Grid.SetColumn(_logCountText, 1);

            StackPanel rightTools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Grid searchBoxHost = new Grid { Width = 240, Height = 34 };
            _txtLogSearch = UiFactory.DarkInput("", 240, 34);
            _txtLogSearch.ToolTip = "Фильтрует записи по тексту, уровню или имени модуля.";
            _logSearchPlaceholder = new TextBlock
            {
                Text = "Поиск по журналу...",
                FontSize = 12.5,
                Foreground = UiTheme.TextMuted,
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _txtLogSearch.TextChanged += delegate
            {
                if (_logSearchPlaceholder != null)
                    _logSearchPlaceholder.Visibility = String.IsNullOrEmpty(_txtLogSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
                RefreshLog();
            };
            searchBoxHost.Children.Add(_txtLogSearch);
            searchBoxHost.Children.Add(_logSearchPlaceholder);

            Button bCopyLog = UiFactory.SecondaryButton("Копировать", 124, 34, Icons.Copy);
            bCopyLog.Margin = new Thickness(8, 0, 0, 0);
            bCopyLog.ToolTip = "Копирует все отфильтрованные записи в буфер обмена.";
            bCopyLog.Click += delegate
            {
                CopyText(GetFilteredLogText(), "Журнал скопирован в буфер");
            };
            rightTools.Children.Add(searchBoxHost);
            rightTools.Children.Add(bCopyLog);
            Grid.SetColumn(rightTools, 2);

            toolbar.Children.Add(filters);
            toolbar.Children.Add(_logCountText);
            toolbar.Children.Add(rightTools);
            page.Children.Add(toolbar);

            StackPanel logCardBody = new StackPanel();
            Grid colHdr = new Grid { Margin = new Thickness(10, 2, 10, 8) };
            colHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            colHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            colHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock hTime = UiFactory.Eyebrow("Время", new Thickness(0));
            TextBlock hLvl = UiFactory.Eyebrow("Уровень", new Thickness(0));
            TextBlock hMsg = UiFactory.Eyebrow("Событие", new Thickness(0));
            Grid.SetColumn(hTime, 0);
            Grid.SetColumn(hLvl, 1);
            Grid.SetColumn(hMsg, 2);
            colHdr.Children.Add(hTime);
            colHdr.Children.Add(hLvl);
            colHdr.Children.Add(hMsg);
            logCardBody.Children.Add(new Border
            {
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Margin = new Thickness(0, 0, 0, 4),
                Child = colHdr
            });

            _logItemsPanel = new StackPanel();
            ScrollViewer logScroll = new ScrollViewer
            {
                Height = 435,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _logItemsPanel
            };
            logCardBody.Children.Add(logScroll);
            page.Children.Add(UiFactory.Surface(logCardBody, new Thickness(0), 14));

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

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetOpenClipboardWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private static string ClipboardHolder()
        {
            try
            {
                IntPtr window = GetOpenClipboardWindow();
                if (window == IntPtr.Zero) return "неизвестно";
                uint id;
                GetWindowThreadProcessId(window, out id);
                using (Process holder = Process.GetProcessById((int)id)) return holder.ProcessName;
            }
            catch { return "неизвестно"; }
        }

        // Буфер обмена бывает занят другой программой: пробуем несколько раз, иначе открываем текст в Блокноте
        private void CopyText(string text, string done)
        {
            if (String.IsNullOrEmpty(text)) { Toast("Нечего копировать", true); return; }
            try
            {
                System.Windows.Forms.Clipboard.SetDataObject(text, true, 10, 100);
                Toast(done);
                return;
            }
            catch (Exception ex)
            {
                Logger.Warn("UI", "Не удалось скопировать", ex.Message + " | буфер держит: " + ClipboardHolder());
            }
            try
            {
                string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SmartZapretHost-copy.txt");
                File.WriteAllText(file, text, System.Text.Encoding.UTF8);
                Process.Start("notepad.exe", "\"" + file + "\"");
                Toast("Буфер обмена занят. Текст открыт в Блокноте.", true);
            }
            catch (Exception ex)
            {
                Logger.Warn("UI", "Не удалось открыть текст в Блокноте", ex.Message);
                Toast("Буфер обмена занят. Повторите позже.", true);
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
            appCard.Children.Add(MakeSectionHeader(Icons.Sliders, "Интерфейс"));
            Grid snowRow = MakeSettingToggleRow("Анимация снежинок на фоне", "Плавный минималистичный снегопад поверх чёрного интерфейса (в трее ставится на паузу)", SettingsManager.Current.SnowEnabled, out _swSnow);
            _swSnow.Toggled += delegate(bool on)
            {
                SettingsManager.Current.SnowEnabled = on;
                SettingsManager.Save();
                if (_snow != null) _snow.SetEnabled(on);
                Toast(on ? "Снежинки включены" : "Снежинки отключены");
            };
            appCard.Children.Add(snowRow);
            page.Children.Add(UiFactory.Surface(appCard, new Thickness(0, 0, 0, 16), 22));

            // System & Network card
            StackPanel sysCard = new StackPanel();
            sysCard.Children.Add(MakeSectionHeader(Icons.Settings, "Сеть и система"));

            sysCard.Children.Add(UiFactory.FieldLabel("Сетевой адаптер для DNS Manager", new Thickness(0, 0, 0, 6)));
            Grid adapRow = new Grid { Margin = new Thickness(0, 0, 0, 18) };
            adapRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            adapRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _cmbAdap = new DarkCombo(0, 36);
            _cmbAdap.MaxWidth = 460;
            _cmbAdap.HorizontalAlignment = HorizontalAlignment.Stretch;
            _cmbAdap.ToolTip = "Выберите сетевой адаптер, на котором DNS Manager будет менять серверы.";
            RefreshAdapterList(true);
            _cmbAdap.SelectionChanged += delegate
            {
                if (_suppressAdapterSave) return;
                SettingsManager.Current.SelectedAdapter = _cmbAdap.SelectedIndex == 0 ? "" : _cmbAdap.SelectedItem;
                SettingsManager.Save();
                RefreshStat();
            };
            Grid.SetColumn(_cmbAdap, 0);
            Button bRefAdap = UiFactory.SecondaryButton("Обновить", 118, 36, Icons.Refresh);
            bRefAdap.Margin = new Thickness(10, 0, 0, 0);
            bRefAdap.ToolTip = "Перечитывает список активных сетевых интерфейсов Windows.";
            bRefAdap.Click += delegate
            {
                RefreshAdapterList(false);
                RefreshStat();
                Toast("Список сетевых адаптеров обновлён");
            };
            Grid.SetColumn(bRefAdap, 1);
            adapRow.Children.Add(_cmbAdap);
            adapRow.Children.Add(bRefAdap);
            sysCard.Children.Add(adapRow);

            Border div1 = new Border { Height = 1, Background = UiTheme.Brush(16, 255, 255, 255), Margin = new Thickness(0, 0, 0, 16) };
            sysCard.Children.Add(div1);

            Grid autoRow = MakeSettingToggleRow("Автозапуск вместе с Windows", "Запускает клиент с правами администратора и сворачивает в трей", Engine.IsAutostartEnabled(), out _swAuto);
            _swAuto.Toggled += delegate(bool on)
            {
                try { Engine.SetAutostart(on); Toast(on ? "Автозапуск включён" : "Автозапуск отключён"); }
                catch (Exception ex) { _swAuto.SetState(!on, false); Toast(ex.Message, true); }
            };
            sysCard.Children.Add(autoRow);

            Border div2 = new Border { Height = 1, Background = UiTheme.Brush(16, 255, 255, 255), Margin = new Thickness(0, 14, 0, 14) };
            sysCard.Children.Add(div2);

            Grid minRow = MakeSettingToggleRow("Сворачивать в трей при запуске", "Окно запускается скрытым в системном трее", SettingsManager.Current.StartMinimized, out _swMin);
            minRow.Margin = new Thickness(0, 0, 0, 18);
            _swMin.Toggled += delegate(bool on)
            {
                SettingsManager.Current.StartMinimized = on;
                SettingsManager.Save();
                Toast(on ? "Запуск в трей включён" : "Запуск в трей отключён");
            };
            sysCard.Children.Add(minRow);

            Border div3 = new Border { Height = 1, Background = UiTheme.Brush(16, 255, 255, 255), Margin = new Thickness(0, 0, 0, 16) };
            sysCard.Children.Add(div3);

            sysCard.Children.Add(UiFactory.FieldLabel("URL репозитория обновлений (GitHub)", new Thickness(0, 0, 0, 6)));
            Grid repoRow = new Grid();
            repoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            repoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _txtRepo = UiFactory.DarkInput(SettingsManager.Current.RepoUrl, 0, 36);
            _txtRepo.MaxWidth = 540;
            _txtRepo.HorizontalAlignment = HorizontalAlignment.Stretch;
            _txtRepo.ToolTip = "Адрес GitHub-репозитория, из которого клиент проверяет и скачивает релизы.";
            Grid.SetColumn(_txtRepo, 0);
            Button bSaveRepo = UiFactory.SecondaryButton("Сохранить", 118, 36);
            bSaveRepo.Margin = new Thickness(10, 0, 0, 0);
            bSaveRepo.ToolTip = "Сохраняет URL репозитория обновлений в settings.ini.";
            bSaveRepo.Click += delegate
            {
                SettingsManager.Current.RepoUrl = _txtRepo.Text.Trim();
                SettingsManager.Save();
                Toast("URL репозитория сохранён");
            };
            Grid.SetColumn(bSaveRepo, 1);
            repoRow.Children.Add(_txtRepo);
            repoRow.Children.Add(bSaveRepo);
            sysCard.Children.Add(repoRow);

            page.Children.Add(UiFactory.Surface(sysCard, new Thickness(0), 22));
            AddPage(host, "Settings", page);
        }

        private Grid MakeSettingToggleRow(string title, string subtitle, bool initial, out ToggleSwitch swOut)
        {
            Grid g = new Grid();
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 64, 0) };
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            sp.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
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
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(14),
                Background = UiTheme.PureWhite,
                Margin = new Thickness(0, 0, 16, 0),
                Child = Icons.Make(Icons.Shield, 25, UiTheme.PureBlack, 2.1)
            };
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = "Smart-Zapret-Host " + Engine.AppVersion, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = UiTheme.PureWhite });
            info.Children.Add(new TextBlock { Text = "Monochrome Network Control Center · Windows 10 / 11 (x64)", FontSize = 12.5, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 0) });
            head.Children.Add(badge);
            head.Children.Add(info);
            card.Children.Add(head);

            card.Children.Add(new TextBlock
            {
                Text = "Десктопный центр управления обходом DPI (winws2), Smart Hosts с проверкой TLS/SNI, транзакционным DNS Manager, локальным Telegram WebSocket Proxy и диагностикой узлов.",
                FontSize = 13,
                Foreground = UiTheme.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            });

            UniformGrid meta = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 20) };
            meta.Children.Add(MakeAboutMetaCell("Версия", Engine.AppVersion, new Thickness(0, 0, 10, 0)));
            meta.Children.Add(MakeAboutMetaCell("Движок", "winws2 / WinDivert", new Thickness(5, 0, 5, 0)));
            meta.Children.Add(MakeAboutMetaCell("Платформа", ".NET 4.8 · WPF", new Thickness(10, 0, 0, 0)));
            card.Children.Add(meta);

            WrapPanel btns = new WrapPanel();
            _btnInstallUpdate = UiFactory.PrimaryButton("Установить обновление", 0, 36, Icons.Refresh);
            _btnInstallUpdate.Margin = new Thickness(0, 0, 10, 6);
            _btnInstallUpdate.Visibility = Visibility.Collapsed;
            _btnInstallUpdate.ToolTip = "Скачивает и устанавливает доступный релиз с сохранением ваших профилей и списков.";
            _btnInstallUpdate.Click += async delegate { await InstallUpdateFlowAsync(); };

            Button bUpd = UiFactory.PrimaryButton("Проверить обновления", 198, 36, Icons.Refresh);
            bUpd.Margin = new Thickness(0, 0, 10, 6);
            bUpd.ToolTip = "Проверяет наличие нового релиза на GitHub.";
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

            Button bGit = UiFactory.SecondaryButton("Открыть GitHub", 168, 36, Icons.Globe);
            bGit.Margin = new Thickness(0, 0, 0, 6);
            bGit.ToolTip = "Открывает страницу репозитория в браузере по умолчанию.";
            bGit.Click += delegate { try { Process.Start(SettingsManager.Current.RepoUrl); } catch { } };

            btns.Children.Add(_btnInstallUpdate);
            btns.Children.Add(bUpd);
            btns.Children.Add(bGit);
            card.Children.Add(btns);

            page.Children.Add(UiFactory.Surface(card, new Thickness(0), 24));
            AddPage(host, "About", page);
        }

        private static Border MakeAboutMetaCell(string label, string value, Thickness margin)
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(UiFactory.Eyebrow(label, new Thickness(0, 0, 0, 4)));
            sp.Children.Add(new TextBlock { Text = value, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            return new Border
            {
                Background = UiTheme.BgInput,
                BorderBrush = UiTheme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = margin,
                Child = sp
            };
        }

        private void ShowAvailableUpdate(ReleaseUpdateInfo rel)
        {
            _pendingUpdate = rel;
            if (rel == null) return;
            if (_btnSideUpdate != null)
            {
                UiFactory.SetButtonLabel(_btnSideUpdate, "Обновить до " + rel.TagName);
                _btnSideUpdate.Visibility = Visibility.Visible;
            }
            if (_btnInstallUpdate != null)
            {
                UiFactory.SetButtonLabel(_btnInstallUpdate, "Установить " + rel.TagName);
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
    }
}
