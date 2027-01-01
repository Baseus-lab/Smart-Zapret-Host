using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SmartZapretHost
{
    internal sealed class ManagedAutoTuneBackend : IAutoTuneBackend
    {
        internal readonly NetworkFingerprint Net;
        internal readonly Winws2Adapter Adapter;
        internal readonly ProbeBudget Budget;
        internal readonly Dictionary<string,ProbeTarget> Targets;
        internal readonly CancellationToken Cancel;
        internal readonly bool Pinned;
        internal ManagedAutoTuneBackend(NetworkFingerprint net,Winws2Adapter adapter,ProbeBudget budget,
            ProbeTarget[] targets,CancellationToken cancel,bool pinned)
        { Net=net;Adapter=adapter;Budget=budget;Targets=targets.ToDictionary(t=>t.Id);Cancel=cancel;Pinned=pinned; }
        public IAutoTuneSession Begin(string runId,long epoch,int leaseMs)
        {
            if(epoch!=Net.Epoch||Net.Changed)throw new InvalidOperationException("NETWORK_CHANGED");
            if(leaseMs<=0||leaseMs>300000)throw new ArgumentOutOfRangeException("leaseMs");
            return new ManagedSession(this,runId,leaseMs);
        }
    }

    internal sealed class ManagedSession : IAutoTuneSession
    {
        static int busy;
        readonly object sync=new object();
        readonly ManagedAutoTuneBackend b;
        readonly DiagnosticProbe diagnostic;
        readonly string run,selected,original;
        readonly CancellationTokenSource lease;
        readonly CancellationTokenRegistration registration;
        readonly RollbackManager tx;
        RecoveryGuard guard;
        Process own;
        string active=Winws2Adapter.Current;
        bool dirty,closed;
        internal string Verified;
        internal bool Restored;
        internal bool InitiallyRunning {get{return original!=null;}}
        internal CancellationToken Token {get{return lease.Token;}}
        internal ManagedSession(ManagedAutoTuneBackend backend,string id,int ms)
        {
            if(Interlocked.CompareExchange(ref busy,1,0)!=0)throw new InvalidOperationException("BUSY");
            try
            {
                b=backend;run=id;selected=SettingsManager.Current.SelectedProfile;
                own=Engine.OwnedV2();Winws2Adapter.Conflicts(own);
                original=own==null?null:Engine.RunningV2Args;
                diagnostic=new DiagnosticProbe(b.Net,b.Budget);
                lease=CancellationTokenSource.CreateLinkedTokenSource(b.Cancel,b.Net.Token);
                tx=new RollbackManager(Restore);
                registration=lease.Token.Register(delegate{
                    ThreadPool.QueueUserWorkItem(delegate(object state){
                        try{Rollback();}catch(Exception e){Logger.Warn("AutoTune V2","ROLLBACK_FAILED",e.Message);}
                    });
                });
                lease.CancelAfter(ms);
            }
            catch{if(own!=null)own.Dispose();Interlocked.Exchange(ref busy,0);throw;}
        }
        void Check()
        {
            if(b.Net.Changed)throw new InvalidOperationException("NETWORK_CHANGED");
            Token.ThrowIfCancellationRequested();
            if(closed||b.Budget.Remaining==0||b.Budget.Left<=0)throw new InvalidOperationException("BUDGET");
            if(!b.Pinned&&System.IO.File.Exists(Winws2Adapter.Root("data/autotune-v2.pin")))throw new InvalidOperationException("PINNED");
            if(selected!=SettingsManager.Current.SelectedProfile)throw new InvalidOperationException("PROFILE_CHANGED");
        }
        void Stop()
        {
            if(own==null)return;
            var p=own;own=null;
            try{Engine.StopExactV2(p);}finally{p.Dispose();}
        }
        internal void Switch(string id)
        {
            lock(sync)
            {
                Check();
                if(id==active)return;
                if(b.Pinned||!b.Adapter.Plans.ContainsKey(id))throw new InvalidOperationException("PINNED_OR_UNKNOWN");
                b.Adapter.Verify(); Winws2Adapter.Conflicts(own);
                if(guard==null)guard=new RecoveryGuard(original);
                Check();
                dirty=true;
                Stop();
                Check();
                own=Engine.LaunchV2(Engine.ExpandV2(b.Adapter.Plans[id]),guard.Track);
                active=id;
                Check();
            }
        }
        public Task<ProbeResult> ProbeAsync(ProbeRequest q,CancellationToken token)
        {
            if(q.RunId!=run||q.Version!=1||q.CatalogSha256!=Winws2Adapter.Pin||q.NetworkEpoch!=b.Net.Epoch||
                q.RecipeId!=active||(q.Family!="ipv4"&&q.Family!="ipv6")||q.BudgetMs<=0||q.BudgetMs>18000||
                b.Targets[q.TargetId].Group!=q.Group)throw new ArgumentException("REQUEST");
            Check();
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(token,Token))
            {
                var worker=Task.Run(delegate{return diagnostic.Run(q,b.Targets[q.TargetId],linked.Token);});
                // Schannel chain retrieval may outlive socket cancellation. Never start another probe in that case.
                if(!worker.Wait(Math.Min(b.Budget.Remaining,q.BudgetMs+300),linked.Token))
                {
                    linked.Cancel();
                    throw new InvalidOperationException("PROBE_DEADLINE");
                }
                var result=worker.Result;
                lock(sync)
                {
                    if(!closed&&own!=null&&own.HasExited)throw new InvalidOperationException("WINWS_EXIT");
                }
                return Task.FromResult(result);
            }
        }
        public Task CommitAsync(string id,long epoch,CancellationToken token)
        {
            lock(sync)
            {
                Check();token.ThrowIfCancellationRequested();
                if(id!=Verified||id!=active||b.Pinned||epoch!=b.Net.Epoch||own==null||own.HasExited)
                    throw new InvalidOperationException("NOT_VERIFIED");
                b.Adapter.Verify();Winws2Adapter.Conflicts(own);b.Net.Verify();Check();
                tx.Commit(delegate{guard.Dispose();guard=null;closed=true;});
            }
            return Task.FromResult(true);
        }
        void Restore()
        {
            closed=true;
            if(dirty||(original!=null&&own!=null&&own.HasExited))
            {
                Stop();
                if(original!=null)
                {
                    try{own=Engine.LaunchV2(original);}
                    catch(Exception error){throw new InvalidOperationException("ROLLBACK_FAILED "+error.Message,error);}
                }
                dirty=false;
            }
            if(guard!=null){guard.Dispose();guard=null;}
            Restored=true;
        }
        public void Rollback(){lock(sync){tx.Dispose();}}
        public void Dispose()
        {
            registration.Dispose();
            try{Rollback();}
            finally
            {
                lock(sync)
                {
                    if(own!=null)own.Dispose();
                    if(guard!=null)guard.Dispose();
                    lease.Dispose();Interlocked.Exchange(ref busy,0);
                }
            }
        }
    }
}
