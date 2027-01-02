using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SmartZapretHost
{
    internal sealed class ProbeTarget
    {
        public string Id { get; set; }
        public string Url { get; set; }
        public string Group { get; set; }
        public string Sha256 { get; set; }
        public bool Payload { get; set; }
        public Uri Address { get { return new Uri(Url); } }
    }

    internal sealed class ProbeBudget
    {
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public readonly int LimitMs;
        public long Left;
        public ProbeBudget(int ms, long bytes) { LimitMs = ms; Left = bytes; }
        public int Remaining { get { return Math.Max(0, LimitMs - (int)Clock.ElapsedMilliseconds); } }
        public int Allow(int n)
        {
            if (Left <= 0 || Remaining == 0) throw new InvalidOperationException("BUDGET");
            return (int)Math.Min(Left,n);
        }
    }

    // One sequential session. Charge encrypted stream I/O, including handshake.
    internal sealed class MeteredStream : Stream
    {
        readonly Stream inner;
        readonly ProbeBudget budget;
        public MeteredStream(Stream s, ProbeBudget b) { inner=s; budget=b; }
        public override int Read(byte[] a,int i,int n)
        {
            int k=inner.Read(a,i,budget.Allow(n)); budget.Left-=k; return k;
        }
        public override void Write(byte[] a,int i,int n)
        {
            if (budget.Allow(n)!=n) throw new InvalidOperationException("BUDGET");
            budget.Left-=n; inner.Write(a,i,n);
        }
        public override bool CanRead { get {return true;} }
        public override bool CanWrite { get {return true;} }
        public override bool CanSeek { get {return false;} }
        public override long Length { get {throw new NotSupportedException();} }
        public override long Position { get {throw new NotSupportedException();} set {throw new NotSupportedException();} }
        public override long Seek(long x,SeekOrigin o){throw new NotSupportedException();}
        public override void SetLength(long x){throw new NotSupportedException();}
        public override void Flush(){inner.Flush();}
    }

    internal sealed class DiagnosticProbe
    {
        readonly Dictionary<string,IPAddress> addresses=new Dictionary<string,IPAddress>();
        readonly ProbeBudget budget;
        readonly NetworkFingerprint net;
        internal static readonly int[] KiB={1,8,16,20,32,64,128,256};
        internal DiagnosticProbe(NetworkFingerprint n,ProbeBudget b) { net=n; budget=b; }
        internal static string Hash(byte[] bytes)
        {
            using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        internal static bool Stall(int bytes,int idle,int threshold)
        { return bytes>=16384 && bytes<=20480 && idle>=threshold; }
        internal static bool HttpOk(int code,bool payload)
        { return payload ? code==200 : code>=200 && code<400 || code==404 || code==405; }

        static string Line(Stream stream,ref int remaining)
        {
            var sb=new StringBuilder();
            while (--remaining>=0)
            {
                int b=stream.ReadByte();
                if (b<0) throw new EndOfStreamException();
                if (b==10) return sb.ToString().TrimEnd('\r');
                sb.Append((char)b);
            }
            throw new InvalidDataException("HEADERS");
        }
        internal static string Details(Exception e,string policy)
        {
            var b=new StringBuilder(policy??"");
            for(int i=0;e!=null && i<5;i++,e=e.InnerException)
            {
                if(b.Length>0)b.Append(" / ");
                b.Append(e.GetType().Name).Append(" 0x").Append(e.HResult.ToString("X8"));
                var native=e as System.ComponentModel.Win32Exception;
                if(native!=null)b.Append(" native=0x").Append(native.NativeErrorCode.ToString("X8"));
                var socket=e as SocketException;
                if(socket!=null)b.Append(" ").Append(socket.SocketErrorCode);
            }
            return b.ToString(0,Math.Min(256,b.Length));
        }
        static void Fail(ProbeResult r,string code)
        { r.Status="FAIL"; r.ErrorCode=code; }

        internal ProbeResult Run(ProbeRequest q,ProbeTarget t,CancellationToken cancel)
        {
            var r=new ProbeResult {RunId=q.RunId, NetworkEpoch=q.NetworkEpoch, RecipeId=q.RecipeId,
                TargetId=q.TargetId, Family=q.Family, Stack="Schannel", Stage="DNS", Status="FAIL",
                CheckpointsMs=new int?[8], MaxIdleMs=0};
            var clock=Stopwatch.StartNew();
            int last=-1, idle=net.Mobile?4000:2500, fired=0;
            var u=t.Address;
            var af=q.Family=="ipv4"?AddressFamily.InterNetwork:AddressFamily.InterNetworkV6;
            int ms=Math.Min(q.BudgetMs,budget.Remaining);
            using(var client=new TcpClient(af))
            using(cancel.Register(delegate { client.Close(); }))
            using(var timer=new Timer(delegate(object state){Interlocked.Exchange(ref fired,1);client.Close();},null,Math.Max(ms,1),Timeout.Infinite))
            try
            {
                cancel.ThrowIfCancellationRequested();
                if(ms<1) throw new InvalidOperationException("BUDGET");
                string key=u.Host+"/"+q.Family;
                IPAddress ip;
                if(!addresses.TryGetValue(key,out ip))
                {
                    var dns=Dns.GetHostAddressesAsync(u.Host);
                    if(!dns.Wait(Math.Min(2500,ms),cancel)) { Fail(r,"DNS_TIMEOUT"); return r; }
                    ip=dns.Result.FirstOrDefault(x=>x.AddressFamily==af);
                    addresses[key]=ip;
                }
                if(ip==null) {Fail(r,"NO_ADDRESS"); return r;}
                if(!NetworkFingerprint.Public(ip)) {Fail(r,"NONPUBLIC_TARGET");return r;}
                r.Stage="TCP";
                int start=(int)clock.ElapsedMilliseconds;
                client.Connect(ip,443);
                r.ConnectMs=(int)clock.ElapsedMilliseconds-start;
                r.Stage="TLS"; start=(int)clock.ElapsedMilliseconds;
                using(var ssl=new SslStream(new MeteredStream(client.GetStream(),budget),false,
                    delegate(object sender,System.Security.Cryptography.X509Certificates.X509Certificate cert,
                        System.Security.Cryptography.X509Certificates.X509Chain chain,SslPolicyErrors errors)
                    { r.CertificateOk=errors==SslPolicyErrors.None; if(errors!=SslPolicyErrors.None) r.ErrorDetail=errors.ToString();
                      return r.CertificateOk==true; }))
                {
                    var protocols=q.Stack=="schannel12"?SslProtocols.Tls12:SslProtocols.None;
                    ssl.AuthenticateAsClient(u.IdnHost,new System.Security.Cryptography.X509Certificates.X509CertificateCollection(),protocols,true);
                    r.Stack=ssl.SslProtocol.ToString();
                    r.TlsMs=(int)clock.ElapsedMilliseconds-start;
                    r.Stage="HTTP";
                    string path=u.PathAndQuery;
                    if(t.Payload) path+=(path.Contains("?")?"&":"?")+"v2="+Guid.NewGuid().ToString("N");
                    var req=Encoding.ASCII.GetBytes("GET "+path+" HTTP/1.1\r\nHost: "+u.IdnHost+
                        "\r\nConnection: close\r\nAccept-Encoding: identity\r\nCache-Control: no-cache\r\nUser-Agent: SmartZapret-Diagnostics/2\r\n\r\n");
                    start=(int)clock.ElapsedMilliseconds;
                    ssl.Write(req,0,req.Length);
                    using(var stream=new BufferedStream(ssl,8192))
                    {
                        int remaining=32768, code;
                        int first=stream.ReadByte();
                        r.TtfbMs=(int)clock.ElapsedMilliseconds-start;
                        string[] status=Line(stream,ref remaining).Split(' ');
                        if(first!='H'||status.Length<2||!(status[0]=="TTP/1.1"||status[0]=="TTP/1.0")||!int.TryParse(status[1],out code)) throw new InvalidDataException();
                        r.HttpStatus=code;
                        bool chunk=false;
                        long length=-1;
                        for(;;)
                        {
                            string line=Line(stream,ref remaining);
                            if(line=="")break;
                            int colon=line.IndexOf(':');
                            if(colon<1)throw new InvalidDataException();
                            string val=line.Substring(colon+1).Trim().ToLowerInvariant();
                            switch(line.Substring(0,colon).ToLowerInvariant())
                            {
                                case "transfer-encoding": if(val!="chunked")throw new InvalidDataException();chunk=true;break;
                                case "content-length": if(length!=-1||!long.TryParse(val,out length)||length<0)throw new InvalidDataException();break;
                                case "content-encoding": if(t.Payload&&val!="identity")throw new InvalidDataException();break;
                            }
                        }
                        if(!HttpOk(code,t.Payload)){Fail(r,"HTTP_STATUS");return r;}
                        if(t.Payload)
                        {
                            if((chunk&&length!=-1)||(length>=0&&length<262144)){Fail(r,"INVALID_LENGTH");return r;}
                            r.Stage="BODY";
                            var body=new byte[262144];
                            last=(int)clock.ElapsedMilliseconds;
                            int left=0;
                            while(r.BodyBytes<body.Length)
                            {
                                cancel.ThrowIfCancellationRequested();
                                int available=ms-(int)clock.ElapsedMilliseconds;
                                if(available<=0||fired!=0)throw new TimeoutException();
                                timer.Change(Math.Min(available,idle),Timeout.Infinite);
                                if(chunk&&left==0)
                                {
                                    if(r.BodyBytes>0&&Line(stream,ref remaining)!="")throw new InvalidDataException();
                                    left=Convert.ToInt32(Line(stream,ref remaining).Split(';')[0],16);
                                    if(left<=0) throw new EndOfStreamException();
                                }
                                int count=Math.Min(8192,body.Length-r.BodyBytes);
                                int got=stream.Read(body,r.BodyBytes,chunk?Math.Min(count,left):count);
                                if(got==0) throw new EndOfStreamException();
                                if(chunk)left-=got;
                                int now=(int)clock.ElapsedMilliseconds;
                                r.MaxIdleMs=Math.Max(r.MaxIdleMs.Value,now-last);
                                last=now; r.BodyBytes+=got;
                                for(int j=0;j<KiB.Length;j++)
                                    if(!r.CheckpointsMs[j].HasValue&&r.BodyBytes>=KiB[j]*1024)r.CheckpointsMs[j]=now;
                                r.To64KiBMs=r.CheckpointsMs[5];
                            }
                            if(!String.IsNullOrEmpty(t.Sha256))
                            {
                                r.DigestOk=String.Equals(Hash(body),t.Sha256,StringComparison.OrdinalIgnoreCase);
                                if(r.DigestOk==false){Fail(r,"DIGEST_ERROR");return r;}
                            }
                        }
                        r.Stage="DONE"; r.Status="OK";
                    }
                }
            }
            catch(Exception e)
            {
                Exception root=e.GetBaseException();
                var sock=root as SocketException;
                int gap=last<0?0:(int)clock.ElapsedMilliseconds-last;
                r.MaxIdleMs=Math.Max(r.MaxIdleMs.Value,gap);
                r.ErrorDetail=Details(e,r.ErrorDetail);
                r.SystemTlsArgumentError=r.Stage=="TLS" && q.Stack=="schannel" &&
                    root is ArgumentException && root.HResult==unchecked((int)0x80070057) && r.CertificateOk==null;
                bool timed=fired!=0||root is TimeoutException||(sock!=null&&sock.SocketErrorCode==SocketError.TimedOut);
                if(r.CertificateOk==false)Fail(r,"CERT_ERROR");
                else if(root.Message=="BUDGET"||budget.Left==0)Fail(r,"BUDGET");
                else if(!timed&&sock!=null&&sock.SocketErrorCode==SocketError.ConnectionReset)Fail(r,"TCP_RST");
                else if(timed&&r.Stage=="BODY"&&Stall(r.BodyBytes,gap,idle))Fail(r,"STALL_16_20_KIB");
                else Fail(r,r.Stage+(timed?"_TIMEOUT":"_ERROR"));
            }
            finally
            {
                if(net.Changed)Fail(r,"NETWORK_CHANGED");
                else if(cancel.IsCancellationRequested)Fail(r,"CANCELLED");
            }
            return r;
        }
    }
}
