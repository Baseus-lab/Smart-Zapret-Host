using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SmartZapretHost
{
    internal sealed class ProfileCache
    {
        public string Signature, Plan, Digest, Pin;
        public int Score;
        public long UtcTicks;
        internal static string FileFor(string key)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SmartZapretHost","AutoTuneV2",key+".json");
        }
        internal static ProfileCache Load(string key)
        {
            try
            {
                var p=FileFor(key);
                if(!File.Exists(p)||new FileInfo(p).Length>8192)return null;
                var c=new JavaScriptSerializer().Deserialize<ProfileCache>(File.ReadAllText(p));
                if(c!=null&&c.Pin==Winws2Adapter.Pin&&c.Signature==key&&c.Score>=0&&c.Score<=100&&
                    c.UtcTicks>=DateTime.UtcNow.AddDays(-14).Ticks&&c.UtcTicks<=DateTime.UtcNow.Ticks)return c;
            }catch(Exception){ }
            return null;
        }
        internal void Save()
        {
            string path=FileFor(Signature);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                byte[] bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {f.Write(bytes,0,bytes.Length);f.Flush(true);}
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
