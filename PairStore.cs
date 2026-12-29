using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace PawPing {
    // One profile per Windows user. Never write an unprotected PFX or QR to disk.
    sealed class PairStore {
        public readonly string FileName;
        public PairStore(string path){FileName=path;}
        public bool Exists {get{return File.Exists(FileName);}}
        public void Forget(){File.Delete(FileName);}
        internal static string Adapter(IPAddress ip){
            if(IPAddress.IsLoopback(ip))return "loopback"; // local integration tests
            if(Lan.Private(ip)) foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())
                if(nic.OperationalStatus==OperationalStatus.Up)
                    foreach(var a in nic.GetIPProperties().UnicastAddresses)if(a.Address.Equals(ip))return nic.Id;
            throw new IOException("Original address unavailable");
        }
        public byte[] Seal(IPAddress ip,int port,string key,byte[] pfx){
            using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
                w.Write(ip.ToString());w.Write(Adapter(ip));w.Write(port);w.Write(key);
                w.Write(pfx);w.Flush();
                return ProtectedData.Protect(m.ToArray(),null,DataProtectionScope.CurrentUser);
            }
        }
        public void Save(byte[] sealedProfile){
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string temp=FileName+"."+Guid.NewGuid().ToString("N");
            try{
                File.WriteAllBytes(temp,sealedProfile);
                File.Move(temp,FileName);
            } finally {File.Delete(temp);}
        }
        public X509Certificate2 Load(out IPAddress ip,out int port,out string key){
            byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser);
            using(var m=new MemoryStream(raw))using(var r=new BinaryReader(m)){
                ip=IPAddress.Parse(r.ReadString());
                if(r.ReadString()!=Adapter(ip))throw new IOException("Adapter changed");
                port=r.ReadInt32();key=r.ReadString();
                var cert=new X509Certificate2(r.ReadBytes((int)(m.Length-m.Position)));
                if(!cert.HasPrivateKey || cert.NotAfter<=DateTime.Now){cert.Dispose();throw new CryptographicException("Expired profile");}
                return cert;
            }
        }
    }
}
