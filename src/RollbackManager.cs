using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SmartZapretHost
{
    internal sealed class RollbackManager : IDisposable
    {
        readonly Action restore;
        readonly object sync=new object();
        bool done;
        internal RollbackManager(Action undo){restore=undo;}
        internal void Commit(Action finish)
        {
            lock(sync)
            {
                if(done)throw new InvalidOperationException("SESSION_CLOSED");
                finish();done=true;
            }
        }
        public void Dispose()
        {
            lock(sync){if(!done){restore();done=true;}}
        }
    }

    // The guard never receives a profile from a file, command line or public IPC endpoint.
    // Only the already elevated application starts it with inherited private pipes.
    internal sealed class RecoveryGuard : IDisposable
    {
        Process child;
        internal RecoveryGuard(string original)
        {
            var info=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"--autotune-guard "+Process.GetCurrentProcess().Id){
                RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false,CreateNoWindow=true};
            child=Process.Start(info);
            try{Send("BEGIN "+Convert.ToBase64String(Encoding.UTF8.GetBytes(original??"")));}
            catch{Dispose();throw;}
        }
        void Send(string value)
        {
            child.StandardInput.WriteLine(value);
            child.StandardInput.Flush();
            var ack=child.StandardOutput.ReadLineAsync();
            if(!ack.Wait(2000)||ack.Result!="OK")throw new IOException("GUARD_NOT_READY");
        }
        internal void Track(Process p){Send("PID "+p.Id+" "+p.StartTime.ToUniversalTime().Ticks);}
        public void Dispose()
        {
            if(child==null)return;
            try{child.StandardInput.WriteLine("DONE");child.StandardInput.Close();}
            finally{child.Dispose();child=null;}
        }
        [DllImport("kernel32.dll")]
        static extern IntPtr GetStdHandle(int id);
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetNamedPipeServerProcessId(IntPtr handle,out uint id);
        internal static void Watch(string pid)
        {
            try
            {
                if(!Program.IsAdmin||!Console.IsInputRedirected||!Console.IsOutputRedirected)return;
                using(var parent=Process.GetProcessById(Int32.Parse(pid)))
                {
                    uint server;
                    if(!GetNamedPipeServerProcessId(GetStdHandle(-10),out server)||server!=(uint)parent.Id)return;
                    if(!String.Equals(parent.MainModule.FileName,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))return;
                    string msg=Console.ReadLine();
                    if(msg==null||!msg.StartsWith("BEGIN ",StringComparison.Ordinal))return;
                    string original=Encoding.UTF8.GetString(Convert.FromBase64String(msg.Substring(6)));
                    int id=-1; long ticks=0;
                    while(true)
                    {
                        Console.WriteLine("OK");Console.Out.Flush();
                        msg=Console.ReadLine();
                        if(msg=="DONE")return;
                        if(msg==null)break;
                        var pair=msg.Split(' ');
                        if(pair.Length!=3||pair[0]!="PID")return;
                        id=Int32.Parse(pair[1]);ticks=Int64.Parse(pair[2]);
                    }
                    if(!parent.WaitForExit(3000))return;
                    if(id>0)
                    {
                        try
                        {
                            using(var p=Process.GetProcessById(id))
                            {
                                var h=p.Handle;
                                if(p.StartTime.ToUniversalTime().Ticks!=ticks||!String.Equals(p.MainModule.FileName,Winws2Adapter.Exe,StringComparison.OrdinalIgnoreCase))return;
                                p.Kill();p.WaitForExit(2500);Thread.Sleep(180);
                            }
                        }catch(ArgumentException){}
                    }
                    if(original.Length>0)using(Engine.LaunchV2(original)){}
                }
            }catch(Exception e){Logger.Warn("AutoTune V2","GUARD_RECOVERY_FAILED",e.Message);}
        }
    }
}
