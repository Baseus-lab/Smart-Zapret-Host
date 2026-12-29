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

            WrapPanel topBtns = new WrapPanel { Margin = new Thickness(0, 0, 0, 16) };
            Button bRun = UiFactory.PrimaryButton("Запустить диагностику сервисов", 0, 36, Icons.Activity);
            bRun.Click += async delegate { await RunVisualDiagnosticsAsync(); };
            Button bCopy = UiFactory.SecondaryButton("Копировать отчёт", 0, 36, Icons.Copy);
            bCopy.Margin = new Thickness(10, 0, 0, 0);
            bCopy.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(_lastDiagReport)) { Toast("Сначала запустите диагностику", true); return; }
                CopyText(_lastDiagReport, "Отчёт диагностики скопирован");
            };
            topBtns.Children.Add(bRun);
            topBtns.Children.Add(bCopy);
            Button bWhy = UiFactory.SecondaryButton("Что не так?", 0, 36, Icons.Activity);
            bWhy.Margin = new Thickness(10, 0, 0, 0);
            bWhy.Click += async delegate { await ExplainProblemsAsync(); };
            Button bPick = UiFactory.SecondaryButton("Подобрать профиль", 0, 36, Icons.Activity);
            bPick.Margin = new Thickness(10, 0, 0, 0);
            bPick.Click += async delegate { await PickProfileAsync(); };
            topBtns.Children.Add(bWhy);
            topBtns.Children.Add(bPick);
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
                CopyText(GetFilteredLogText(), "Журнал скопирован в буфер");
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
    }
}
