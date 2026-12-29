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
        // 3. SMART HOSTS PAGE
        // ============================================================
        private void BuildHostsPage(Grid host)
        {
            StackPanel page = new StackPanel();

            StackPanel topCard = new StackPanel();
            Grid head = new Grid();
            head.Children.Add(new TextBlock { Text = "Автоподбор маршрутов с валидацией TLS/SNI", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });
            _hostsStatusPill = new StatusPill("Отключены");
            _hostsStatusPill.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(_hostsStatusPill);
            topCard.Children.Add(head);

            topCard.Children.Add(new TextBlock
            {
                Text = "Проверяет реальное TLS-рукопожатие и X.509 сертификат, сохраняет рабочий IP при малых колебаниях пинга.",
                FontSize = 12.5,
                Foreground = UiTheme.TextSecondary,
                Margin = new Thickness(0, 4, 0, 16),
                TextWrapping = TextWrapping.Wrap
            });

            WrapPanel btns = new WrapPanel();
            Button bApply = UiFactory.PrimaryButton("Проверить TLS/SNI и обновить Hosts", 0, 38, Icons.Globe);
            bApply.Margin = new Thickness(0, 0, 10, 6);
            bApply.ToolTip = "Тестирует IP-узлы по TLS/SNI и записывает проверенный блок Smart-Zapret в системный файл hosts.";
            bApply.Click += async delegate
            {
                await Guard(async delegate
                {
                    if (_hostsStatusPill != null) _hostsStatusPill.SetState("Проверка...", false, true, false);
                    try
                    {
                        Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                    }
                    finally { RefreshStat(); }
                });
            };
            Button bBackupDir = UiFactory.SecondaryButton("Папка бэкапов", 0, 38, Icons.Folder);
            bBackupDir.Margin = new Thickness(0, 0, 10, 6);
            bBackupDir.ToolTip = "Открывает папку data\\backups\\hosts с автоматическими копиями файла hosts.";
            bBackupDir.Click += delegate
            {
                try { Process.Start("explorer.exe", Engine.GetHostsBackupDirectory()); }
                catch (Exception ex) { Toast(ex.Message, true); }
            };
            Button bRollback = UiFactory.SecondaryButton("Откатить Hosts и DNS", 0, 38, Icons.Trash);
            bRollback.Margin = new Thickness(0, 0, 0, 6);
            bRollback.ToolTip = "Удаляет управляемый блок Smart-Zapret из hosts и восстанавливает исходные DNS-серверы адаптеров.";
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
            page.Children.Add(UiFactory.Surface(topCard, new Thickness(0, 0, 0, 16), 22));

            StackPanel userCard = new StackPanel();
            userCard.Children.Add(new TextBlock { Text = "Пользовательские записи Hosts", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            userCard.Children.Add(new TextBlock { Text = "Формат: IP домен (по одной записи на строку). Добавляются внутрь управляемого блока и очищаются при остановке.", FontSize = 12, Foreground = UiTheme.TextSecondary, Margin = new Thickness(0, 3, 0, 12), TextWrapping = TextWrapping.Wrap });
            userCard.Children.Add(UiFactory.FieldLabel("Свои строки (пример: 1.2.3.4 example.com)", new Thickness(0, 0, 0, 5)));
            _txtUserHosts = UiFactory.DarkInput(Engine.GetUserHosts(), 0, 190, true, true);
            _txtUserHosts.ToolTip = "Строки, начинающиеся с #, воспринимаются как комментарии.";
            Button bSaveH = UiFactory.SecondaryButton("Сохранить и применить свои хосты", 0, 36, Icons.Check);
            bSaveH.HorizontalAlignment = HorizontalAlignment.Left;
            bSaveH.Margin = new Thickness(0, 12, 0, 0);
            bSaveH.ToolTip = "Сохраняет пользовательские записи и обновляет управляемый блок hosts.";
            bSaveH.Click += async delegate
            {
                await Guard(async delegate
                {
                    if (_hostsStatusPill != null) _hostsStatusPill.SetState("Применение...", false, true, false);
                    try
                    {
                        Engine.SaveUserHosts(_txtUserHosts.Text);
                        Toast(await Engine.ApplySmartHostsAsync(new Progress<string>(delegate(string m) { Toast(m); })));
                    }
                    finally { RefreshStat(); }
                });
            };
            userCard.Children.Add(_txtUserHosts);
            userCard.Children.Add(bSaveH);
            page.Children.Add(UiFactory.Surface(userCard, new Thickness(0), 22));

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
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel headLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            headLeft.Children.Add(new TextBlock { Text = "Пресеты DNS-серверов", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite });
            _dnsCurrentPill = new StatusPill("Текущий: —");
            _dnsCurrentPill.Margin = new Thickness(0, 6, 0, 0);
            headLeft.Children.Add(_dnsCurrentPill);
            Grid.SetColumn(headLeft, 0);

            WrapPanel headBtns = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Button bBench = UiFactory.PrimaryButton("Протестировать пинг", 0, 34, Icons.Activity);
            bBench.Margin = new Thickness(0, 0, 8, 4);
            bBench.ToolTip = "Измеряет UDP-задержку (порт 53) до каждого пресета параллельно.";
            bBench.Click += async delegate { await BenchmarkAllDnsAsync(); };
            Button bDhcp = UiFactory.SecondaryButton("Сбросить на DHCP", 0, 34);
            bDhcp.Margin = new Thickness(0, 0, 0, 4);
            bDhcp.ToolTip = "Возвращает автоматическое получение DNS-серверов от роутера/провайдера.";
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
            Grid.SetColumn(headBtns, 1);

            head.Children.Add(headLeft);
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
                StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                titleRow.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, VerticalAlignment = VerticalAlignment.Center });

                Border activeBadge = new Border
                {
                    Background = UiTheme.PureWhite,
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed,
                    Child = new TextBlock { Text = "АКТИВЕН", FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = UiTheme.PureBlack }
                };
                titleRow.Children.Add(activeBadge);

                left.Children.Add(titleRow);
                left.Children.Add(new TextBlock { Text = d1 + "  /  " + d2, FontSize = 12, FontFamily = new FontFamily("Consolas"), Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 2, 0, 0) });

                StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                TextBlock pingLbl = new TextBlock { Text = "—", FontSize = 12, FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.SemiBold, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
                Button bUse = UiFactory.SecondaryButton("Применить", 110, 32);
                bUse.ToolTip = "Назначить DNS " + d1 + " / " + d2 + " на выбранный сетевой адаптер.";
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

                Border rowBorder = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = UiTheme.Brush(16, 255, 255, 255),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 11, 10, 11),
                    Child = rowGrid
                };
                rowBorder.MouseEnter += delegate
                {
                    if (activeBadge.Visibility != Visibility.Visible) rowBorder.Background = UiTheme.Brush(10, 255, 255, 255);
                };
                rowBorder.MouseLeave += delegate
                {
                    rowBorder.Background = activeBadge.Visibility == Visibility.Visible ? UiTheme.Brush(12, 255, 255, 255) : Brushes.Transparent;
                };
                presetsCard.Children.Add(rowBorder);
                _dnsRows.Add(new DnsRowUi { Title = title, Primary = d1, Secondary = d2, PingText = pingLbl, RowBorder = rowBorder, ActiveBadge = activeBadge });
            }
            page.Children.Add(UiFactory.Surface(presetsCard, new Thickness(0, 0, 0, 16), 22));

            StackPanel customCard = new StackPanel();
            customCard.Children.Add(new TextBlock { Text = "Свой IPv4 DNS", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = UiTheme.PureWhite, Margin = new Thickness(0, 0, 0, 3) });
            customCard.Children.Add(new TextBlock { Text = "Укажите собственные адреса IPv4 (резервный DNS можно оставить пустым).", FontSize = 12, Foreground = UiTheme.TextMuted, Margin = new Thickness(0, 0, 0, 12) });

            WrapPanel cRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Bottom };
            StackPanel d1Box = new StackPanel { Margin = new Thickness(0, 0, 10, 4) };
            d1Box.Children.Add(UiFactory.FieldLabel("Основной DNS (IPv4)", new Thickness(0, 0, 0, 5)));
            _txtDns1 = UiFactory.DarkInput("1.1.1.1", 190, 36, false, true);
            _txtDns1.ToolTip = "Основной IPv4-адрес DNS-сервера.";
            d1Box.Children.Add(_txtDns1);

            StackPanel d2Box = new StackPanel { Margin = new Thickness(0, 0, 10, 4) };
            d2Box.Children.Add(UiFactory.FieldLabel("Резервный DNS (IPv4)", new Thickness(0, 0, 0, 5)));
            _txtDns2 = UiFactory.DarkInput("1.0.0.1", 190, 36, false, true);
            _txtDns2.ToolTip = "Дополнительный IPv4-адрес DNS-сервера.";
            d2Box.Children.Add(_txtDns2);

            Button bApplyCustom = UiFactory.SecondaryButton("Назначить свой DNS", 184, 36);
            bApplyCustom.VerticalAlignment = VerticalAlignment.Bottom;
            bApplyCustom.Margin = new Thickness(0, 0, 0, 4);
            bApplyCustom.ToolTip = "Применяет указанные IPv4-адреса на выбранном сетевом адаптере.";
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
            cRow.Children.Add(d1Box);
            cRow.Children.Add(d2Box);
            cRow.Children.Add(bApplyCustom);
            customCard.Children.Add(cRow);
            page.Children.Add(UiFactory.Surface(customCard, new Thickness(0), 22));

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
    }
}
