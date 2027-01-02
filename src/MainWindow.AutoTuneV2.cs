using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;
using System.Text.RegularExpressions;
using System.Windows.Controls;

namespace SmartZapretHost
{
    partial class MainWindow
    {
        private bool _v2Open;
        private void OpenAutoTuneV2()
        {
            if(!Dispatcher.CheckAccess()){Dispatcher.BeginInvoke((Action)OpenAutoTuneV2);return;}
            if(_busy||_v2Open)return;
            var w=new Window{Owner=this,Title="AutoTune V2.5 · TCP / TLS",Width=820,Height=620,MinWidth=660,MinHeight=400,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=UiTheme.BgBase};
            var panel=new DockPanel{Margin=new Thickness(18)};
            var top=new StackPanel();
            var bar=new StackPanel{Orientation=Orientation.Horizontal};
            var mode=new ComboBox{ItemsSource=new[]{"fast","standard","deep"},SelectedIndex=0,Width=125,Margin=new Thickness(0,0,10,0)};
            var focus=new ComboBox{ItemsSource=new[]{"Баланс","YouTube","Discord","Telegram"},SelectedIndex=0,Width=130,Margin=new Thickness(0,0,10,0)};
            var status=new TextBlock{Foreground=UiTheme.PureWhite,Margin=new Thickness(0,6,0,6),Text="Баланс · два из трёх сервисов. Без применения сравниваем до лимита."};
            var start=new Button{Content="Начать",Padding=new Thickness(15,5,15,5)};
            var stop=new Button{Content="Отмена",IsEnabled=false,Margin=new Thickness(10,0,0,0),Padding=new Thickness(15,5,15,5)};
            var action=new ComboBox{ItemsSource=new[]{"Только диагностика","Тест с автооткатом","Применить победителя"},SelectedIndex=0,Width=194,Margin=new Thickness(10,0,0,0)};
            var log=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Padding=new Thickness(10),Text="Рейтинг учитывает успешные раунды, повторные попытки, среднее и максимальное время ответа и передачи 256 КиБ.\r\nВо время проверки активный winws2 может кратковременно остановиться.\r\n"};
            bar.Children.Add(mode);bar.Children.Add(focus);bar.Children.Add(start);bar.Children.Add(stop);
            top.Children.Add(bar);top.Children.Add(status);bar.Children.Add(action);
            top.Children.Add(new TextBlock{Foreground=UiTheme.TextSecondary,TextWrapping=TextWrapping.Wrap,Text="Применение оставит первое подтверждённое улучшение до остановки. TCP-рецепт V2 отличается от полного профиля .txt с UDP. Видео, игры и голос Discord не проверяются."});
            var tools=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,8)};
            var copy=new Button{Content="Копировать",Padding=new Thickness(9,4,9,4)};
            var history=new Button{Content="История",Padding=new Thickness(9,4,9,4),Margin=new Thickness(6,0,8,0)};
            copy.Click+=delegate{try{Clipboard.SetText(log.Text);}catch(Exception ex){status.Text=ex.Message;}};
            history.Click+=delegate{try{log.Text=AutoTuneCoordinator.History();log.ScrollToHome();}catch(Exception ex){status.Text=ex.Message;}};
            tools.Children.Add(copy);tools.Children.Add(history);top.Children.Add(tools);
            var chips=new TextBlock[2];
            for(int i=0;i<2;i++){
                chips[i]=new TextBlock{Text="IPv"+(4+i*2)+" · —",Padding=new Thickness(6),Background=UiTheme.BgSurfaceElevated,Foreground=UiTheme.TextPrimary,Margin=new Thickness(0,0,5,0)};
                tools.Children.Add(chips[i]);
            }
            var points=new TextBlock{Foreground=UiTheme.Accent,Padding=new Thickness(5),FontWeight=FontWeights.Bold};
            tools.Children.Add(points);
            var scale=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Margin=new Thickness(0,0,0,9)};
            var marks=new TextBlock[8];
            string[] labels={"1","8","16","20","32","64","128","256"};
            for(int i=0;i<8;i++){
                marks[i]=new TextBlock{Text=labels[i]+" КиБ",TextAlignment=TextAlignment.Center,Padding=new Thickness(3),Margin=new Thickness(1),Background=UiTheme.BgSurfaceElevated,Foreground=UiTheme.TextPrimary};
                scale.Children.Add(marks[i]);
            }
            top.Children.Add(scale);
            var count=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
            int score=0,frame=0;
            count.Tick+=delegate{points.Text="Лидер · "+(score*++frame/10)+"/100";if(frame>=10)count.Stop();};
            w.Closed+=delegate{count.Stop();};
            w.StateChanged+=delegate{if(w.WindowState==WindowState.Minimized){count.Stop();points.Text=score>0?"Лидер · "+score+"/100":"";}};
            Action<string> display=delegate(string line){
                var match=Regex.Match(line,@"^  ipv([46]) \S+ \S+ (\S+)");
                if(match.Success)chips[match.Groups[1].Value=="4"?0:1].Text="IPv"+match.Groups[1].Value+" · "+match.Groups[2].Value;
                match=Regex.Match(line,@"checkpoints=([\d/-]+)");
                if(match.Success || line==""){
                    string[] values=match.Groups[1].Value.Split('/');
                    for(int i=0;i<8;i++){
                        bool hit=i<values.Length && values[i]!="" && values[i]!="-";
                        bool stall=line.Contains("STALL_16_20_KIB") && (i==2||i==3);
                        marks[i].Background=stall?System.Windows.Media.Brushes.Orange:hit?UiTheme.Accent:UiTheme.BgSurfaceElevated;
                        marks[i].Foreground=hit||stall?UiTheme.PureBlack:UiTheme.TextPrimary;
                        marks[i].ToolTip=hit?values[i]+" мс":"нет замера";
                    }
                }
                match=Regex.Match(line,@"^Лидер проверенных . .*? . (\d+)/100");
                if(match.Success){
                    score=Int32.Parse(match.Groups[1].Value);frame=0;
                    points.Text="Лидер · "+score+"/100";
                    points.ToolTip=line;
                    if(SystemParameters.ClientAreaAnimation && w.IsVisible && w.WindowState!=WindowState.Minimized){
                        UiFactory.AnimatePageEnter(points);count.Start();
                    }
                }
            };
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);panel.Children.Add(log);w.Content=panel;
            CancellationTokenSource job=null;
            stop.Click+=delegate{if(job!=null)job.Cancel();};
            w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e)
            {
                if(job!=null){e.Cancel=true;job.Cancel();}
            };
            start.Click+=async delegate
            {
                if(job!=null||_busy)return;
                _busy=true;job=new CancellationTokenSource();
                string m=(string)mode.SelectedItem;
                string selected=(string)focus.SelectedItem;
                int index=0,total=0;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var ticker=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
                ticker.Tick+=delegate{
                    if(SystemParameters.ClientAreaAnimation) status.Opacity=.8+.2*Math.Cos(clock.ElapsedMilliseconds*.006);
                    status.Text=(index==0?"База → Проверки → Итог":"База ✓ → Профиль "+index+" из "+total)+" · "+selected+
                        " · осталось "+Math.Max(0,(AutoTuneCoordinator.Duration(m)-(int)clock.ElapsedMilliseconds+999)/1000)+" с";
                };
                EventHandler visibility=delegate{ticker.IsEnabled=w.WindowState!=WindowState.Minimized;};
                w.StateChanged+=visibility;
                ticker.Start();
                Action<int,int> step=delegate(int i,int n){w.Dispatcher.BeginInvoke((Action)delegate{index=i;total=n;});};
                bool pinned=action.SelectedIndex==0,keep=action.SelectedIndex==2;
                var ct=job.Token;
                start.IsEnabled=action.IsEnabled=history.IsEnabled=focus.IsEnabled=mode.IsEnabled=false;stop.IsEnabled=true;
                log.Clear();count.Stop();score=0;points.Text="";chips[0].Text="IPv4 · —";chips[1].Text="IPv6 · —";display("");
                Action<string> update=delegate(string line)
                {
                    w.Dispatcher.BeginInvoke((Action)delegate{display(line);log.AppendText(line+Environment.NewLine);log.ScrollToEnd();});
                };
                try
                {
                    await Task.Run(delegate{return new AutoTuneCoordinator(update).Run(m,pinned,keep,ct,selected,step);});
                }
                catch(Exception e){update("ERROR "+e.Message);}
                finally
                {
                    w.Dispatcher.Invoke((Action)delegate{
                        w.StateChanged-=visibility;ticker.Stop();status.Opacity=1;status.Text="Проверка завершена · "+selected+" · "+clock.ElapsedMilliseconds/1000+" с";
                        job.Dispose();job=null;_busy=false;
                        start.IsEnabled=action.IsEnabled=history.IsEnabled=focus.IsEnabled=mode.IsEnabled=true;
                        stop.IsEnabled=false;RefreshStat();
                    });
                }
            };
            _v2Open=true;
            try{w.ShowDialog();}finally{_v2Open=false;}
        }
    }
}
