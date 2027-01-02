using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
            var w=new Window{Owner=this,Title="AutoTune V2.2 · TCP / TLS",Width=740,Height=550,MinWidth=540,MinHeight=400,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=UiTheme.BgBase};
            var panel=new DockPanel{Margin=new Thickness(18)};
            var top=new StackPanel();
            var bar=new StackPanel{Orientation=Orientation.Horizontal};
            var mode=new ComboBox{ItemsSource=new[]{"fast","standard","deep"},SelectedIndex=0,Width=125,Margin=new Thickness(0,0,10,0)};
            var start=new Button{Content="Начать",Padding=new Thickness(15,5,15,5)};
            var stop=new Button{Content="Отмена",IsEnabled=false,Margin=new Thickness(10,0,0,0),Padding=new Thickness(15,5,15,5)};
            var pin=new CheckBox{Content="Закрепить текущий профиль · только диагностика",Foreground=UiTheme.PureWhite,Margin=new Thickness(0,12,0,6)};
            var apply=new CheckBox{Content="Оставить победителя активным до остановки (по умолчанию откат)",Foreground=UiTheme.PureWhite,Margin=new Thickness(0,0,0,12)};
            var log=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Padding=new Thickness(10),Text="Сначала текущее подключение, затем TCP-части профилей и матрица.\r\nВо время проверки активный winws2 может кратковременно остановиться.\r\n"};
            bar.Children.Add(mode);bar.Children.Add(start);bar.Children.Add(stop);
            top.Children.Add(bar);top.Children.Add(pin);top.Children.Add(apply);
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
                bool pinned=pin.IsChecked==true,keep=apply.IsChecked==true;
                var ct=job.Token;
                start.IsEnabled=pin.IsEnabled=apply.IsEnabled=mode.IsEnabled=false;stop.IsEnabled=true;
                log.Clear();
                Action<string> update=delegate(string line)
                {
                    w.Dispatcher.BeginInvoke((Action)delegate{log.AppendText(line+Environment.NewLine);log.ScrollToEnd();});
                };
                try
                {
                    await Task.Run(delegate{return new AutoTuneCoordinator(update).Run(m,pinned,keep,ct);});
                }
                catch(Exception e){update("ERROR "+e.Message);}
                finally
                {
                    w.Dispatcher.Invoke((Action)delegate{
                        job.Dispose();job=null;_busy=false;
                        start.IsEnabled=pin.IsEnabled=apply.IsEnabled=mode.IsEnabled=true;
                        stop.IsEnabled=false;RefreshStat();
                    });
                }
            };
            _v2Open=true;
            try{w.ShowDialog();}finally{_v2Open=false;}
        }
    }
}
