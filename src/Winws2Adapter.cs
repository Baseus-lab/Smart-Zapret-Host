using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace SmartZapretHost
{
    internal sealed class Winws2Adapter
    {
        internal const string Pin="b93161001c734e5f4beae7a9c2f8166f277d87d6a7918cacbfecea9e9da70ef2";
        internal const string Current="baseline";
        internal readonly Dictionary<string,string> Plans=new Dictionary<string,string>();
        internal readonly List<string> Order=new List<string>();
        internal readonly string Exclusions;
        internal static string Root(string p){return Path.Combine(Program.BaseDir,p);}
        internal static string Exe {get{return Root(@"bin\winws2.exe");}}
        internal static string Digest(string s){return DiagnosticProbe.Hash(Encoding.UTF8.GetBytes(s));}
        static string Read(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("LINK "+path);
            return File.ReadAllText(path).Replace("\r\n","\n");
        }
        static readonly string[] Lists={"list-exclude.txt","list-exclude-user.txt","ipset-exclude.txt","ipset-exclude-user.txt"};
        internal static string Snapshot()
        {
            return Digest(String.Join("|",Lists.Select(n=>File.Exists(Root("lists/"+n))?Digest(Read(Root("lists/"+n))):"-")));
        }
        internal sealed class Impl
        {
            public string status { get; set; }
            public string[] argv { get; set; }
            public string[] init { get; set; }
        }
        internal sealed class Recipe
        {
            public string scope { get; set; }
            public int risk { get; set; }
            public Dictionary<string,Impl> implementations { get; set; }
        }
        internal sealed class Group
        {
            public string[] candidates { get; set; }
        }
        internal sealed class Catalog
        {
            public Dictionary<string,string> lua_sha256 { get; set; }
            public Dictionary<string,Recipe> recipes { get; set; }
            public Dictionary<string,Group> groups { get; set; }
            public Dictionary<string,string[]> @base { get; set; }
        }
        internal const string CatalogResource="SmartZapretHost.shared.catalog.json";
        internal const string TargetsResource="SmartZapretHost.shared.probe-targets.json";
        internal static void EnsureSharedFile(string relativePath,string resourceName,string expectedSha256)
        {
            string path=Root(relativePath.Replace('/',Path.DirectorySeparatorChar));
            string dir=Path.GetDirectoryName(path);
            if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("LINK "+dir);
            if(File.Exists(path))
            {
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("LINK "+path);
                return;
            }
            using(Stream stream=typeof(Winws2Adapter).Assembly.GetManifestResourceStream(resourceName))
            {
                if(stream==null)return;
                byte[] data;
                using(var ms=new MemoryStream())
                {
                    stream.CopyTo(ms);
                    data=ms.ToArray();
                }
                if(!String.IsNullOrEmpty(expectedSha256)&&DiagnosticProbe.Hash(data)!=expectedSha256)
                    throw new InvalidDataException("EMBEDDED_PIN "+relativePath);
                Directory.CreateDirectory(dir);
                string tmp=Path.Combine(dir,".tmp-"+Guid.NewGuid().ToString("N"));
                try
                {
                    File.WriteAllBytes(tmp,data);
                    if(!File.Exists(path))File.Move(tmp,path);
                }
                catch(IOException)
                {
                    if(!File.Exists(path))throw;
                }
                finally
                {
                    if(File.Exists(tmp))try{File.Delete(tmp);}catch{}
                }
            }
        }
        static readonly string[] Init={"blobs","zapret-lib","zapret-antidpi"};
        static readonly Dictionary<string,string> Extras=new Dictionary<string,string>{
            {"retry","wssize-retry"},{"compensate","wssize-compensate"},{"upgrade","quic-upgrade"}};
        const string LuaPrefix="--lua-init=@%LUA%";
        static Catalog Check()
        {
            EnsureSharedFile("shared/catalog.json",CatalogResource,Pin);
            string catalogPath=Root("shared/catalog.json");
            if((File.GetAttributes(catalogPath)&FileAttributes.ReparsePoint)!=0)throw new IOException("LINK "+catalogPath);
            byte[] raw=File.ReadAllBytes(catalogPath);
            if(DiagnosticProbe.Hash(raw)!=Pin)throw new InvalidDataException("CATALOG_PIN");
            var c=new JavaScriptSerializer().Deserialize<Catalog>(Encoding.UTF8.GetString(raw));
            if(!c.@base["winws2"].SequenceEqual(Init.Select(n=>LuaPrefix+n+".lua")))throw new InvalidDataException("INIT");
            if((File.GetAttributes(Root("lua"))&FileAttributes.ReparsePoint)!=0)throw new IOException("LINK lua");
            foreach(string name in Init.Concat(Extras.Values))
            {
                string key=name+".lua",code=Read(Root("lua/"+key)),hash=c.lua_sha256[key];
                if(Digest(code)!=hash&&Digest(code.Replace("\n","\r\n"))!=hash)throw new InvalidDataException("LUA_PIN "+key);
            }
            foreach(var pair in c.recipes)
            {
                var i=pair.Value.implementations["winws2"];
                if(Extras.ContainsKey(pair.Key)?i.init==null||!i.init.SequenceEqual(new[]{LuaPrefix+Extras[pair.Key]+".lua"}):i.init!=null)
                    throw new InvalidDataException("INIT "+pair.Key);
            }
            return c;
        }
        static readonly string[] Hosts={"www.youtube.com,i.ytimg.com","discord.com","telegram.org"};
        static readonly string[] Groups={"youtube_googlevideo","discord","general_tls_stall"};
        static string Project(string[] yt,string[] dc,string[] general)
        {
            var args=new List<string>{"--wf-tcp-out=443"};
            args.AddRange(Init.Select(n=>LuaPrefix+n+".lua"));
            string[][] rules={yt,dc,general};
            for(int j=0;j<3;j++)
            {
                if(j>0)args.Add("--new");
                args.Add("--filter-tcp=443");
                args.Add("--hostlist-domains="+Hosts[j]);
                foreach(string n in Lists)
                    if(File.Exists(Root("lists/"+n)))args.Add((n.StartsWith("ipset",StringComparison.Ordinal)?"--ipset-exclude=":"--hostlist-exclude=")+"%LISTS%"+n);
                args.Add("--payload=tls_client_hello");
                foreach(string action in rules[j])
                {
                    if(!Regex.IsMatch(action,@"\A--lua-desync=(fake|multisplit|multidisorder):[a-zA-Z0-9_,=+:\-]+\z"))
                        throw new InvalidDataException("ACTION");
                    args.Add(action);
                }
            }
            return String.Join(" ",args);
        }
        void Add(string id,string raw){Plans.Add(id,raw);Order.Add(id);}
        internal Winws2Adapter(string mode)
        {
            var c=Check();
            Exclusions=Snapshot();
            if((File.GetAttributes(Root("bin"))&FileAttributes.ReparsePoint)!=0||!File.Exists(Exe)||(File.GetAttributes(Exe)&FileAttributes.ReparsePoint)!=0||!File.Exists(Root("lists/ipset-exclude.txt")))throw new IOException("MISSING_BIN_OR_IPSET");
            var ranges=Read(Root("lists/ipset-exclude.txt")).Split('\n').Select(x=>x.Trim()).ToArray();
            foreach(string prefix in "10.0.0.0/8 127.0.0.0/8 172.16.0.0/12 192.168.0.0/16 ::1/128 fc00::/7 fe80::/10".Split(' '))
                if(!ranges.Contains(prefix))throw new InvalidDataException("MISSING_LAN_EXCLUSION "+prefix);
            var exclude=Read(Root("lists/list-exclude.txt")).Split('\n').Select(x=>x.Trim()).ToArray();
            foreach(string host in "mos.ru mesh.edu.ru steamcontent.com steampowered.com steamstatic.com steamserver.net epicgames.dev epicgames.com easyanticheat.net easy.ac eac-cdn.com genoma-evrima.ru".Split(' '))
                if(!exclude.Contains(host))throw new InvalidDataException("MISSING_EXCLUSION "+host);
            int cap=new Dictionary<string,int>{{"fast",2},{"standard",3},{"deep",4}}[mode];
            // Only project reviewed actions. Never execute the source profile or its UDP sections.
            foreach(string name in Engine.GetProfiles().OrderBy(x=>x.StartsWith("ALT17 ")?0:x.StartsWith("ALT18 ")?1:x=="Flowseal General"?2:3))
            {
                string raw=Engine.GetProfileArguments(name);
                if(Regex.Split(raw,@"\s+").Any(x=>x.StartsWith("--lua-init",StringComparison.Ordinal)
                    &&!c.@base["winws2"].Contains(x)))continue;
                string[] parts=Regex.Split(raw,@"\s+--new\s+");
                var yt=Actions(parts,"YT");var tls=Actions(parts,"TLS");
                if(yt!=null&&tls!=null) Add("preset/"+name,Project(yt,tls,tls));
            }
            foreach(string id in c.groups[Groups[0]].candidates)
            {
                Recipe r=c.recipes[id]; Impl w=r.implementations["winws2"];
                if(r.scope!="tls"||r.risk>cap||w.status!="mapped"||w.argv.Length==0||w.init!=null)continue;
                // Timestamp negotiation and path TTL cannot be attested by Schannel.
                if(w.argv.Any(x=>x.Contains("tcp_ts=")||x.Contains("ip_ttl=")||x.Contains("ip_id=")))continue;
                string[] fallback=c.recipes["s1"].implementations["winws2"].argv;
                var dc=c.groups[Groups[1]].candidates.Contains(id)?w.argv:fallback;
                var general=c.groups[Groups[2]].candidates.Contains(id)?w.argv:fallback;
                Add("matrix/"+id,Project(w.argv,dc,general));
            }
        }
        static string[] Actions(string[] parts,string name)
        {
            string row=parts.FirstOrDefault(x=>x.StartsWith("--name="+name+" ",StringComparison.Ordinal));
            if(row==null||!row.Contains("tls_client_hello"))return null;
            var a=Regex.Split(row,@"\s+").Where(x=>x.StartsWith("--lua-desync=",StringComparison.Ordinal)).ToArray();
            if(a.Length==0||a.Length>2)return null;
            foreach(string x in a)
                if(!Regex.IsMatch(x,@"\A--lua-desync=(fake:blob=tls_google:tcp_seq=-10000:repeats=[456]|fake:blob=tls_google2:ip_ttl=4:repeats=[34]|multi(split|disorder):pos=(1|2|1,midsld|1,host\+1))\z"))return null;
            return a;
        }
        internal void Verify()
        {
            Check();
            if(Snapshot()!=Exclusions)throw new InvalidOperationException("EXCLUSIONS_CHANGED");
        }
        internal static void Conflicts(Process own)
        {
            foreach(string name in new[]{"goodbyedpi","ciadpi","bdpi","winws","winws2"})
                foreach(Process p in Process.GetProcessesByName(name))
                    using(p)
                        if(own==null||own.HasExited||p.Id!=own.Id||name!="winws2")
                            throw new InvalidOperationException("CONFLICT "+name+" PID "+p.Id);
        }
    }

    static partial class Engine
    {
        [ThreadStatic] static Process exactV2;
        internal static string RunningV2Args;
        internal static long RunningV2Ticks;
        internal static void RememberV2(Process p,string args)
        {
            RunningV2Ticks=p.StartTime.ToUniversalTime().Ticks;
            RunningV2Args=args;
        }
        internal static Process OwnedV2()
        {
            if(TrackedZapretPid<=0||RunningV2Args==null)return null;
            Process p;
            try{p=Process.GetProcessById(TrackedZapretPid);}catch(ArgumentException){return null;}
            if(p.StartTime.ToUniversalTime().Ticks!=RunningV2Ticks||!IsSamePath(p.MainModule.FileName,Winws2Adapter.Exe))
            {p.Dispose();throw new InvalidOperationException("CONFLICT PID");}
            var handle=p.Handle;
            return p;
        }
        internal static void StopExactV2(Process p)
        {
            if(p==null||p.HasExited)return;
            if(TrackedZapretPid!=p.Id||RunningV2Ticks!=p.StartTime.ToUniversalTime().Ticks)throw new InvalidOperationException("PID_CHANGED");
            exactV2=p;
            try{StopZapret(false);}finally{exactV2=null;}
            using(var check=FindOwnedZapretProcess())
                if(check!=null)throw new InvalidOperationException("STOP_FAILED_OR_CONFLICT");
            Thread.Sleep(180);
        }
        internal static string ExpandV2(string raw)
        {return ExpandProfilePaths(raw,Path.Combine(Program.BaseDir,"lists"),Path.Combine(Program.BaseDir,"lua"));}
        internal static Process LaunchV2(string args,Action<Process> track=null)
        {
            Winws2Adapter.Conflicts(null);
            var p=Process.Start(new ProcessStartInfo(Winws2Adapter.Exe,args){
                WorkingDirectory=Path.GetDirectoryName(Winws2Adapter.Exe),UseShellExecute=false,CreateNoWindow=true});
            if(p==null)throw new InvalidOperationException("START_FAILED");
            try
            {
                if(track!=null)track(p);
                if(p.WaitForExit(450))throw new InvalidOperationException("WINWS_EXIT "+p.ExitCode);
                RememberV2(p,args);
                TrackedZapretPid=p.Id;
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(PidPath,p.Id.ToString(),Encoding.ASCII);
                _zapretStartedAt=DateTime.UtcNow;
                return p;
            }
            catch{try{if(!p.HasExited)p.Kill();}finally{p.Dispose();}throw;}
        }
    }
}
