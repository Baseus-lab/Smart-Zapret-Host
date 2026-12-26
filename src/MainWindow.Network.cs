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
    }
}
