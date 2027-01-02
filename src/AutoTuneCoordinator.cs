using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SmartZapretHost
{
    internal sealed class AutoTuneCoordinator
    {
        internal static int Score(int passed,int total,int medianMs)
        {
            if(total<=0)return 0;
            return Math.Max(0,Math.Min(100,(int)Math.Round((80+20.0*Math.Max(0,1-Math.Max(0,medianMs)/4000.0))*passed/total)));
        }
        internal static bool Better(int current,int next,bool pinned)
        {return !pinned && (current<0||next>=current+8);}
        internal static bool Confirmed(int hits,int rounds){return hits>=2&&rounds>=2&&rounds<=3;}
        readonly string run=Guid.NewGuid().ToString("N");
        readonly StringBuilder report=new StringBuilder();
        readonly HashSet<string> required=new HashSet<string>();
        readonly Dictionary<string,int> stalls=new Dictionary<string,int>();
        readonly List<string> pending=new List<string>();
        readonly Action<string> progress;
        ManagedSession session;
        NetworkFingerprint net;
        ProbeBudget budget;
        ProbeTarget[] targets;
        string gateway;
        int stallCount,completedPayloads;
        bool baseline;
        string priority="Баланс";
        internal static int Duration(string mode){return mode=="fast"?60000:mode=="standard"?150000:300000;}
        internal static bool Meets(string focus,bool yt,bool dc,bool tg)
        {
            if(focus=="YouTube")return yt;
            if(focus=="Discord")return dc;
            if(focus=="Telegram")return tg;
            return focus=="Баланс" && (yt?1:0)+(dc?1:0)+(tg?1:0)>=2;
        }
        internal sealed class Row
        {
            internal string Id;
            internal int Rounds,Yt,Dc,Tg,Loads,Hits,Points;
            internal bool Finished,Veto;
            internal bool Valid {get{return Finished&&!Veto&&Confirmed(Hits,Rounds);}}
            internal bool Add(string focus,bool yt,bool dc,bool tg,bool load)
            {
                Rounds++;if(yt)Yt++;if(dc)Dc++;if(tg)Tg++;if(load)Loads++;
                bool ok=load&&Meets(focus,yt,dc,tg);
                if(ok)Hits++;
                return ok;
            }
            internal void Rate(int median)
            {
                if(Veto||Rounds==0){Points=0;return;}
                Points=(int)Math.Round((40.0*(Yt+Dc+Tg)/3+15*Loads+35*Hits)/Rounds+
                    (Hits==0?0:10*Math.Max(0,1-median/4000.0)));
            }
            internal string Summary()
            {
                string state=Veto?"отклонён":!Finished?"не завершён":Valid?"подтверждён по приоритету":"нет подтверждения";
                if(Rounds==0)return Id+" · "+state+" · нет полных раундов";
                return Id+" · "+state+" · "+Points+"/100 · YT "+Yt+"/"+Rounds+" · Discord "+Dc+"/"+Rounds+
                    " · Telegram "+Tg+"/"+Rounds+" · 256 КиБ "+Loads+"/"+Rounds;
            }
        }
        readonly List<Row> rows=new List<Row>();
        Row row;
        readonly HashSet<string> slow=new HashSet<string>();
        internal static bool Slow(string code){return code=="TCP_TIMEOUT"||code=="TLS_TIMEOUT";}
        internal static int WebLimit(bool repeated){return repeated?3000:5000;}
        internal static string SaveReport(string text)
        {
            string path=Path.Combine(Path.GetDirectoryName(ProfileCache.FileFor("report")),"last-report.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp,text,Encoding.UTF8);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
            return path;
        }
        void Board()
        {
            var list=rows.Where(x=>x.Id!=Winws2Adapter.Current).ToList();
            if(list.Count==0)return;
            Log("Рейтинг · "+priority+" · только HTTPS и контрольная передача");
            foreach(var r in list.OrderByDescending(x=>x.Valid).ThenByDescending(x=>x.Finished).ThenByDescending(x=>x.Points))
                Log(r.Summary());
            Leaders("YouTube",x=>x.Yt,list);
            Leaders("Discord",x=>x.Dc,list);
            Leaders("Telegram",x=>x.Tg,list);
        }
        void Leaders(string name,Func<Row,int> metric,List<Row> list)
        {
            var hits=list.Where(x=>x.Finished&&!x.Veto&&metric(x)>0).OrderByDescending(x=>metric(x)*1.0/x.Rounds)
                .ThenByDescending(x=>x.Points).Select(x=>x.Id+" "+metric(x)+"/"+x.Rounds).ToArray();
            Log("Веб · "+name+" · "+(hits.Length==0?"нет успешных раундов":String.Join(", ",hits)));
        }
        readonly Dictionary<string,string> controls=new Dictionary<string,string>();
        internal static bool Selected(Dictionary<string,string> map,string group,string id)
        {return !map.ContainsKey(group)||map[group]==id;}
        string lastStarted;
        string fixedObject;
        internal AutoTuneCoordinator(Action<string> log){progress=log;}
        void Log(string text){report.AppendLine(text);progress(text);}
        static bool Lan(string addr)
        {
            if(addr==null)return false;
            try{using(var ping=new Ping())return ping.Send(addr,350).Status==IPStatus.Success;}
            catch{return false;}
        }
        internal static ProbeTarget[] LoadTargets()
        {
            var a=new JavaScriptSerializer().Deserialize<ProbeTarget[]>(File.ReadAllText(Winws2Adapter.Root("shared/probe-targets.json")));
            if(a.Length>20||a.Any(t=>t.Address.Scheme!="https"||t.Address.Port!=443||t.Address.UserInfo!=""||
                t.Address.HostNameType!=UriHostNameType.Dns||t.Payload!=(t.Group=="payload")||
                t.Address.AbsoluteUri.Length>1024||String.IsNullOrEmpty(t.Id)))throw new InvalidDataException("TARGET_CONFIG");
            foreach(string g in new[]{"youtube","discord","general","game","ru","payload"})
                if(!a.Any(t=>t.Group==g))throw new InvalidDataException("NO_GROUP "+g);
            if(a.Where(t=>t.Payload).Select(t=>t.Address.Host).Distinct().Count()<2)throw new InvalidDataException("NO_FALLBACK");
            return a;
        }
        void Check()
        {
            if(net.Changed)throw new InvalidOperationException("NETWORK_CHANGED");
            session.Token.ThrowIfCancellationRequested();
            if(budget.Remaining<100||budget.Left<16384)throw new InvalidOperationException("BUDGET");
        }
        internal static bool Retry(string code)
        {
            return code=="TCP_RST"||code=="TCP_TIMEOUT"||code=="TLS_ERROR"||code=="TLS_TIMEOUT";
        }
        internal bool prefer12;
        internal ProbeResult WithRetry(Func<bool,ProbeResult> attempt,Func<bool> room,string host,bool deferTimeout=false)
        {
            bool first12=prefer12;
            var r=attempt(first12);
            if(!Retry(r.ErrorCode)||!room()||(deferTimeout&&Slow(r.ErrorCode)))return r;
            bool tls=first12||r.ErrorCode=="TLS_ERROR"||r.ErrorCode=="TLS_TIMEOUT";
            bool compatibility=r.SystemTlsArgumentError && r.ErrorCode=="TLS_ERROR";
            Log("Повтор · "+host+(tls?" · TLS 1.2":" · системный TLS"));
            var next=attempt(tls);
            if(compatibility && next.CertificateOk==true && next.TlsMs.HasValue)
            {
                prefer12=true;
                Log("TLS 1.2 · режим совместимости до конца проверки, включая загрузки");
            }
            return next;
        }
        ProbeResult Probe(string id,ProbeTarget t,string family)
        {
            string key=t.Id+"@"+family;
            bool web=!t.Payload && t.Group!="ru" && t.Group!="game" && !required.Contains(key);
            var result=WithRetry(use12=>Attempt(id,t,family,use12),()=>budget.Remaining>1800,t.Address.Host,web);
            if(web && Slow(result.ErrorCode))slow.Add(key);
            else if(result.Status=="OK")slow.Remove(key);
            return result;
        }
        ProbeResult Attempt(string id,ProbeTarget t,string family,bool tls12)
        {
            Check();
            if(budget.Remaining<1200)throw new InvalidOperationException("BUDGET");
            var q=new ProbeRequest{RunId=run,Version=1,NetworkEpoch=net.Epoch,Group=t.Group,RecipeId=id,
                Family=family,TargetId=t.Id,CatalogSha256=Winws2Adapter.Pin,Stack=tls12?"schannel12":"schannel",
                BudgetMs=Math.Min(budget.Remaining-650,t.Payload?(net.Mobile?18000:12000):WebLimit(slow.Contains(t.Id+"@"+family)))};
            var r=session.ProbeAsync(q,session.Token).GetAwaiter().GetResult();
            string result=r.ErrorCode??("HTTP "+r.HttpStatus);
            if(t.Payload)
            {
                result+=" "+r.BodyBytes+" B, idle="+r.MaxIdleMs+" ms, checkpoints="+String.Join("/",r.CheckpointsMs.Select(x=>x.HasValue?x.Value.ToString():"-"));
                if(r.Status=="OK")completedPayloads++;
                if(r.ErrorCode=="STALL_16_20_KIB")
                {
                    string k=id+" "+t.Id+" "+family;
                    int n;stalls.TryGetValue(k,out n);stalls[k]=n+1;stallCount++;
                }
            }
            Log("  "+family+" "+t.Id+" "+t.Address.Host+" "+result+
                (String.IsNullOrEmpty(r.ErrorDetail)?"":" ["+r.ErrorDetail+"]")+(r.TlsMs.HasValue?" "+r.Stack:"")+" TCP/TLS/TTFB "+r.ConnectMs+"/"+r.TlsMs+"/"+r.TtfbMs);
            Check();
            return r;
        }

        // Preserve baseline successes for each family. Score only complete rounds.
        bool Round(string id,List<int> times,out bool reject)
        {
            reject=false;
            bool yt=true,dc=true,tg=true;
            if(gateway!=null&&!Lan(gateway)&&!Lan(gateway)){reject=true;Log("LAN_REGRESSION");return false;}
            foreach(var t in targets.OrderBy(x=>x.Payload?2:x.Group=="ru"||x.Group=="game"?0:1))
            {
                if(t.Group=="telegram-extra" && (!baseline||row.Rounds!=0))continue;
                bool control=t.Group=="ru"||t.Group=="game";
                if(control&&!Selected(controls,t.Group,t.Id))continue;
                if(t.Payload&&fixedObject!=null&&t.Id!=fixedObject)continue;
                bool success=false;
                foreach(string family in new[]{"ipv4","ipv6"})
                {
                    if(family=="ipv4"?!net.V4:!net.V6)continue;
                    string key=t.Id+"@"+family;
                    ProbeResult r=Probe(id,t,family);
                    if(r.Status=="OK" && (control||t.Payload||t.Id=="thumbnail"||r.HttpStatus>=200&&r.HttpStatus<400))
                    {
                        if(baseline && t.Group!="telegram-extra")required.Add(key);
                        success=true;
                        if(t.Group!="telegram-extra")times.Add(t.Payload?(r.To64KiBMs??0):(r.ConnectMs??0)+(r.TlsMs??0)+(r.TtfbMs??0));
                    }
                    else if(r.ErrorCode=="CERT_ERROR"||r.ErrorCode=="DIGEST_ERROR"||(!baseline&&required.Contains(key)))
                    {
                        Log("REJECT "+key+" "+r.ErrorCode);reject=true;return false;
                    }
                }
                if(t.Group=="telegram-extra")continue;
                if(control)
                {
                    if(success)
                    {
                        if(!controls.ContainsKey(t.Group))Log("Контроль "+t.Group+" · "+t.Address.Host);
                        controls[t.Group]=t.Id;
                    }
                    else if(controls.ContainsKey(t.Group)){reject=true;return false;}
                    else Log("Нет ответа · "+t.Address.Host+" · продолжаем диагностику");
                    continue;
                }
                if(t.Payload)
                {
                    if(success){if(baseline)fixedObject=t.Id;return row.Add(priority,yt,dc,tg,true);}
                }
                else if(!success)
                {
                    if(t.Group=="youtube")yt=false;
                    if(t.Group=="discord")dc=false;
                    if(t.Group=="general")tg=false;
                }
            }
            return row.Add(priority,yt,dc,tg,false);
        }
        int Evaluate(string id)
        {
            row=new Row{Id=id};
            rows.Add(row);
            int hits=0;
            var times=new List<int>();
            for(int i=1;i<=3;i++)
            {
                Check();
                Log(id+" · "+i+"/3");
                bool reject;
                bool passed=Round(id,times,out reject);
                if(baseline && !reject && (!controls.ContainsKey("ru")||!controls.ContainsKey("game")))
                    throw new InvalidOperationException("BASELINE_CONTROL_FAILED · нет контроля "+(!controls.ContainsKey("ru")?"ru ":"")+(!controls.ContainsKey("game")?"game":""));
                if(passed)hits++;
                times.Sort();
                row.Rate(times.Count==0?4000:times[times.Count/2]);
                if(reject)
                {
                    row.Veto=true;row.Finished=true;row.Points=0;
                    if(baseline)throw new InvalidOperationException("BASELINE_CONTROL_FAILED");
                    return -1;
                }
                if(Confirmed(hits,i))
                {
                    row.Finished=true;
                    Log(row.Summary());
                    return row.Points;
                }
                if(hits+3-i<2)break;
            }
            row.Finished=true;
            Log(row.Summary());
            return -1;
        }
        internal string Run(string mode,bool pinned,bool apply,CancellationToken cancel,string focus="Баланс",Action<int,int> step=null)
        {
            priority=focus;
            int ms=Duration(mode);
            long bytes=(mode=="fast"?12:mode=="standard"?24:48)*1048576L;
            budget=new ProbeBudget(ms,bytes);
            try
            {
                using(net=new NetworkFingerprint())
                {
                    Log("AutoTune V2.4 · "+priority+" · "+mode+" · "+net.Description+" · epoch "+net.Epoch);
                    Log("Маршрут проверки · "+net.RouteNames);
                    if(!String.IsNullOrEmpty(net.VirtualNames))Log("Виртуальные адаптеры · "+net.VirtualNames+
                        (net.VPN?" · маршрут через туннель":" · вне выбранных маршрутов теста"));
                    if(net.VPN)
                    {
                        pinned=true; apply=false;
                        Log("VPN_ROUTE · только диагностика текущего подключения. Для сравнения профилей отключите VPN.");
                    }
                    pinned=pinned||File.Exists(Winws2Adapter.Root("data/autotune-v2.pin"));
                    targets=LoadTargets();
                    var adapter=new Winws2Adapter(mode);
                    string cacheKey=Winws2Adapter.Digest(net.Signature+"|v24|"+focus);
                    var cached=ProfileCache.Load(cacheKey);
                    if(cached!=null&&cached.Plan!=null&&adapter.Plans.ContainsKey(cached.Plan)&&
                        cached.Digest==Winws2Adapter.Digest(adapter.Plans[cached.Plan]))

                    {
                        adapter.Order.Remove(cached.Plan);
                        int idx=cached.Plan.StartsWith("preset/",StringComparison.Ordinal)?0:adapter.Order.TakeWhile(x=>x.StartsWith("preset/",StringComparison.Ordinal)).Count();
                        adapter.Order.Insert(idx,cached.Plan);
                    }
                    if(!pinned)pending.AddRange(adapter.Order);
                    if(step!=null)step(0,pending.Count);
                    Log("Telegram · оценка telegram.org. Web и t.me · отдельный исходный замер. HTTP 404/405 означает только связь.");
                    var backend=new ManagedAutoTuneBackend(net,adapter,budget,targets,cancel,pinned);
                    using(session=(ManagedSession)backend.Begin(run,net.Epoch,budget.Remaining))
                    {
                        gateway=net.Gateway;
                        if(!Lan(gateway)){gateway=null;Log("LAN INCONCLUSIVE · ICMP недоступен");}
                        Log("Baseline · "+(session.InitiallyRunning?"winws2 активен":"без winws2"));
                        baseline=true;
                        int old=Evaluate(Winws2Adapter.Current);
                        baseline=false;
                        Log("Baseline "+(old<0?"INCONCLUSIVE":old+"/100"));
                        if(pinned){Log(net.VPN?"VPN_ROUTE · подбор не запускался":"PINNED · только диагностика");}
                        else if(old>=93){Log("KEEP · перевес +8 невозможен");}
                        else
                        {
                            bool found=false;
                            foreach(string id in adapter.Order)
                            {
                                Check();
                                if(budget.Remaining<4500||budget.Left<600000)throw new InvalidOperationException("BUDGET");
                                if(step!=null)step(adapter.Order.Count-pending.Count+1,adapter.Order.Count);
                                Log("Проверка TCP · "+id);
                                session.Switch(id);lastStarted=id;
                                int points=Evaluate(id);
                                net.Verify();Check();adapter.Verify();
                                pending.Remove(id);
                                if(points<0){Log("REJECT "+id);continue;}
                                Log("Подтверждён "+id+" · "+points+"/100");
                                found=true;
                                if(!Better(old,points,pinned)){Log("KEEP · перевес меньше 8");continue;}
                                if(!apply)continue;
                                Check();
                                if(apply)
                                {
                                    session.Verified=id;
                                    session.CommitAsync(id,net.Epoch,cancel).GetAwaiter().GetResult();
                                    lastStarted=null;Log("COMMITTED · "+id+" · только текущий сеанс");
                                }
                                else Log("PREVIEW · восстановление исходного состояния");
                                try{new ProfileCache{Signature=cacheKey,Plan=id,Pin=Winws2Adapter.Pin,Score=points,
                                    Digest=Winws2Adapter.Digest(adapter.Plans[id]),UtcTicks=DateTime.UtcNow.Ticks}.Save();}
                                catch(Exception e){Log("CACHE_ERROR "+e.GetType().Name);}
                                break;
                            }
                            if(!found)Log("INCONCLUSIVE · нет подтверждённого кандидата");
                            else if(!apply)Log("PREVIEW · без применения");
                        }
                    }
                    if(lastStarted!=null){Log("ROLLBACK_OK · исходное состояние восстановлено");lastStarted=null;}
                }
            }
            catch(Exception e)
            {
                string reason=net!=null&&net.Changed?"NETWORK_CHANGED":cancel.IsCancellationRequested?"CANCELLED":
                    budget.Remaining<1000||e is OperationCanceledException||e.Message=="BUDGET"?"BUDGET":e.Message;
                Log("INCONCLUSIVE · "+reason);
                if(e.Message!=reason)Log(e.Message);
                if(session!=null&&session.Restored){Log("ROLLBACK_OK · исходное состояние восстановлено");lastStarted=null;}
            }
            if(lastStarted!=null)Log("Проверить исходный профиль после завершения · последний тест "+lastStarted);
            Board();
            if(pending.Count>0)Log("NOT_TESTED / незавершённые · "+String.Join(", ",pending));
            Log("Полных контрольных загрузок · "+completedPayloads);
            Log("16–20 КиБ · "+(stalls.Values.Any(x=>x>=2)?"повторная остановка":stallCount>0?"единичный признак":completedPayloads>0?"не наблюдалось":"нет данных"));
            Log("TLS I/O "+(bytes-budget.Left)+" B · "+budget.Clock.ElapsedMilliseconds+" ms");
            Log("HTTP не подтверждает Voice, игровые сессии и запуск видео. QUIC не тестируется.");
            try{Log("Отчёт · "+SaveReport(report.ToString()));}
            catch(Exception e){Log("Не удалось записать отчёт · "+e.GetType().Name);}
            return report.ToString();
        }
    }
}
