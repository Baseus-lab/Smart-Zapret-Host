using System;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SmartZapretHost
{
    internal sealed class NetworkFingerprint : IDisposable
    {
        static long serial;
        readonly CancellationTokenSource changed=new CancellationTokenSource();
        readonly Timer poll;
        internal readonly long Epoch=Interlocked.Increment(ref serial);
        internal readonly string Signature, Description;
        internal string Gateway, VirtualNames, RouteNames;
        internal static bool TunnelName(string label)
        {
            return Regex.IsMatch(label,@"vpn|wintun|wireguard|openvpn|tailscale|zerotier|\btap\b|amnezia|hiddify|hamachi|stealthsurf",RegexOptions.IgnoreCase);
        }
        internal static bool UsesTunnel(IEnumerable<string> owners,IEnumerable<string> tunnels)
        {return owners.Intersect(tunnels).Any();}
        internal readonly bool Mobile, VPN, V4, V6;
        readonly string identity;
        internal CancellationToken Token { get {return changed.Token;} }
        internal bool Changed {get{return changed.IsCancellationRequested;}}
        internal static bool Public(IPAddress ip)
        {
            if(IPAddress.IsLoopback(ip)||ip.IsIPv6LinkLocal||ip.IsIPv6Multicast||ip.IsIPv6SiteLocal)return false;
            byte[] b=ip.GetAddressBytes();
            if(b.Length==16)return (b[0]&224)==32;
            return b[0]!=0&&b[0]!=10&&b[0]!=127&&b[0]<224&&!(b[0]==169&&b[1]==254)
                &&!(b[0]==172&&b[1]>=16&&b[1]<=31)&&!(b[0]==192&&b[1]==168)&&!(b[0]==100&&b[1]>=64&&b[1]<=127);
        }
        static string Hash(string s){return DiagnosticProbe.Hash(Encoding.UTF8.GetBytes(s));}
        static bool Virtual(NetworkInterface n)
        {
            return n.NetworkInterfaceType==NetworkInterfaceType.Tunnel ||
                TunnelName(n.Name+" "+n.Description);
        }
        internal static bool IsTeredo(string description,NetworkInterfaceType type,IPAddress address)
        {
            if(type!=NetworkInterfaceType.Tunnel || address==null ||
               address.AddressFamily!=AddressFamily.InterNetworkV6 || TunnelName(description))return false;
            return Regex.IsMatch(description,@"\bTeredo\b",RegexOptions.IgnoreCase);
        }
        internal static bool SkipTransition(bool direct4,bool soleTeredo6)
        {return direct4 && soleTeredo6;}
        static string Owners(NetworkInterface[] links)
        {return links.Length==0?"—":String.Join(", ",links.Select(x=>x.Name));}
        static IPAddress Route(bool v6)
        {
            // UDP connect selects a source locally. No datagram is sent.
            try
            {
                using(var s=new Socket(v6?AddressFamily.InterNetworkV6:AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
                {
                    s.Connect(IPAddress.Parse(v6?"2606:4700:4700::1111":"1.1.1.1"),443);
                    return ((IPEndPoint)s.LocalEndPoint).Address;
                }
            }catch(SocketException){return null;}
        }
        static string Read(out bool mobile,out bool vpn,out bool v4,out bool v6,out string desc,out string sig,out string names,out string routeNames)
        {
            var a=Route(false); var b=Route(true);
            var active=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up).ToArray();
            var tunnels=active.Where(Virtual).ToArray();
            var links=active.Where(n=>n.GetIPProperties().UnicastAddresses.Any(u=>u.Address.Equals(a)||u.Address.Equals(b))).OrderBy(n=>n.Id).ToArray();
            var four=links.Where(n=>n.GetIPProperties().UnicastAddresses.Any(u=>u.Address.Equals(a))).ToArray();
            var six=links.Where(n=>n.GetIPProperties().UnicastAddresses.Any(u=>u.Address.Equals(b))).ToArray();
            if(links.Length==0 || (a!=null&&four.Length==0) || (b!=null&&six.Length==0))
                throw new InvalidOperationException("NO_ROUTE");
            bool skip6=SkipTransition(four.Length==1 && !Virtual(four[0]),
                six.Length==1 && IsTeredo(six[0].Description,six[0].NetworkInterfaceType,b) && !TunnelName(six[0].Name));
            var selected=skip6?four:links;
            vpn=UsesTunnel(selected.Select(x=>x.Id),tunnels.Select(x=>x.Id));
            names=Owners(tunnels);
            if(tunnels.Length==0)names="";
            routeNames="IPv4 · "+Owners(four)+" · IPv6 · "+Owners(six)+
                (skip6?" · Teredo пропущен, проверяем только IPv4":"");
            v4=four.Length>0;v6=six.Length>0&&!skip6;
            mobile=links.Any(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wwanpp||n.NetworkInterfaceType==NetworkInterfaceType.Wwanpp2);
            desc=(mobile?"Mobile":links.Any(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211)?"Wi-Fi":"Ethernet/other")+
                (v4?" IPv4":"")+(v6?" IPv6":"")+(vpn?" VPN":"");
            string data=desc;
            foreach(var n in selected)
            {
                var p=n.GetIPProperties();
                data+="|"+n.Id+"|"+String.Join(",",p.GatewayAddresses.Select(x=>x.Address.ToString()).OrderBy(x=>x));
                foreach(var u in p.UnicastAddresses.Where(x=>x.Address.Equals(a)||x.Address.Equals(b)).OrderBy(x=>x.Address.ToString()))
                {
                    byte[] bytes=u.Address.GetAddressBytes();
                    if(bytes.Length==4)
                    {
                        byte[] mask=u.IPv4Mask.GetAddressBytes();
                        for(int i=0;i<4;i++)bytes[i]&=mask[i];
                    }
                    else Array.Clear(bytes,8,8);
                    data+="|"+new IPAddress(bytes);
                }
            }
            sig=Hash(data);
            return Hash(data+"|"+a+"|"+b+"|"+routeNames);
        }
        internal NetworkFingerprint()
        {
            identity=Read(out Mobile,out VPN,out V4,out V6,out Description,out Signature,out VirtualNames,out RouteNames);
            var route=Route(false)??Route(true);
            Gateway=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.GetIPProperties().UnicastAddresses.Any(u=>u.Address.Equals(route))).SelectMany(n=>n.GetIPProperties().GatewayAddresses).Select(g=>g.Address.ToString()).FirstOrDefault();
            NetworkChange.NetworkAddressChanged+=AddressChanged;
            NetworkChange.NetworkAvailabilityChanged+=Availability;
            poll=new Timer(delegate(object state){Verify();},null,500,500);
        }
        void AddressChanged(object sender,EventArgs e){Invalidate();}
        void Availability(object sender,NetworkAvailabilityEventArgs e){Invalidate();}
        void Invalidate(){try{changed.Cancel();}catch(ObjectDisposedException){}}
        internal void Verify()
        {
            try
            {
                bool m,v,a,b;string d,s,names,owners;
                if(Read(out m,out v,out a,out b,out d,out s,out names,out owners)!=identity)Invalidate();
            }catch{Invalidate();}
        }
        public void Dispose()
        {
            NetworkChange.NetworkAddressChanged-=AddressChanged;
            NetworkChange.NetworkAvailabilityChanged-=Availability;
            poll.Dispose();
        }
    }
}
