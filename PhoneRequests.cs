using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace PawPing {
    // PP2 scoped notifications. A local counter is valid only for this process.
    // On recovery only explicit pending drops can be acted on; other rows are unknown.
    sealed class PhoneRequests {
        sealed class Entry { internal long Id; internal string Pin, Token; internal bool Retired;
#if R48
            internal string Scope,Owner;
#endif
        }
#if R48
        // The trial uses its own DPAPI ledger. Scope and owner are full, opaque digests.
        // Restored entries are not evidence of live requests until their source reconciles.
        string visibleScope;
        internal void Offline(){lock(entries)visibleScope=null;}
        internal long Bind(string scope,string owner){
            lock(entries){
                if(Unavailable)return 0;
                foreach(var e in entries)if(e.Scope==scope && e.Owner==owner && !e.Retired)return e.Id;
                if(entries.Count>=Limit)return 0;
                var row=new Entry{Scope=scope,Owner=owner,Id=revision+1,Pin="-",Token=Guid.NewGuid().ToString("N")};
                entries.Add(row);if(Save())return row.Id;
                entries.Remove(row);return 0;
            }
        }
        internal bool ReconcileScope(string scope,HashSet<string> current){
            lock(entries){
                if(Unavailable)return false;
                visibleScope=scope;
                bool dirty=false;
                foreach(var e in entries)if(e.Scope==scope && !e.Retired && !current.Contains(e.Owner)){e.Retired=true;dirty=true;}
                entries.RemoveAll(e=>e.Retired && e.Pin=="-");
                return !dirty || Save();
            }
        }
#endif
        const int Limit=1024;
        readonly List<Entry> entries=new List<Entry>();
        readonly string file;
        long revision;
        bool loadFailed;
        int attempts, lastAttempt;
        internal bool Room {get{lock(entries)return !Unavailable && entries.Count<Limit;}}
        // Never overwrite a journal we could not read, or one another process advanced.
        internal bool Recover(int now){
            lock(entries){
                if(!Unavailable)return true;
                if(loadFailed || attempts>=3 || attempts>0 && unchecked((uint)(now-lastAttempt))<15000)return false;
                attempts++;lastAttempt=now;Unavailable=false;
                if(!Save())return false;
                attempts=0;return true;
            }
        }
        internal bool Unavailable {get; private set;}
        internal int Count {get {lock(entries)return entries.Count;}}
        internal PhoneRequests(string path=null){
            file=path;
            if(file==null)return;
            try {
                if(!File.Exists(file))return;
                using(var reader=Open()){
                    revision=Header(reader);
                    int n=reader.ReadInt32();
                    if(n<0 || n>Limit)throw new InvalidDataException();
                    var seen=new HashSet<string>();
                    for(int i=0;i<n;i++){
                        var e=new Entry{Pin=reader.ReadString(),Token=reader.ReadString(),Retired=reader.ReadBoolean()};
#if R48
                        e.Id=reader.ReadInt64();e.Scope=reader.ReadString();e.Owner=reader.ReadString();
                        if(e.Id<=0 || e.Id>revision || e.Scope.Length!=64 || e.Owner.Length!=64 || entries.Exists(x=>x.Id==e.Id))throw new InvalidDataException();
#endif
                        Guid id;
                        if(e.Pin.Length==0 || (!Guid.TryParseExact(e.Token,"N",out id) && !System.Text.RegularExpressions.Regex.IsMatch(e.Token,@"\Ax[0-9a-f]{31}\z")) || !seen.Add(e.Token))throw new InvalidDataException();
                        entries.Add(e);
                    }
                    if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException();
                }
            }catch(Exception){entries.Clear();Unavailable=loadFailed=true;}
        }
        BinaryReader Open(){
            if(new FileInfo(file).Length>512*1024)throw new InvalidDataException();
            return new BinaryReader(new MemoryStream(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser)));
        }
#if R48
        const string Format="PawPeek48/2";
#else
        const string Format="PP-notices/1";
#endif
        static long Header(BinaryReader reader){
            if(reader.ReadString()!=Format)throw new InvalidDataException();
            return reader.ReadInt64();
        }
        bool Save(){
            if(revision>=0x0ffffffffffffffeL){Unavailable=true;return false;}
            if(file==null){revision++;return true;}
            if(Unavailable)return false;
            string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None)){
                    bool exists=File.Exists(file);
                    if(exists){using(var old=Open())if(Header(old)!=revision)throw new IOException();}
                    else if(revision!=0)throw new IOException();
                    using(var buffer=new MemoryStream())using(var w=new BinaryWriter(buffer)){
                        w.Write(Format);w.Write(revision+1);w.Write(entries.Count);
                        foreach(var e in entries){w.Write(e.Pin);w.Write(e.Token);w.Write(e.Retired);
#if R48
                            w.Write(e.Id);w.Write(e.Scope);w.Write(e.Owner);
#endif
                        }
                        w.Flush();
                        var bytes=ProtectedData.Protect(buffer.ToArray(),null,DataProtectionScope.CurrentUser);
                        using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                            stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                        }
                    }
                    if(exists)SettingsFile.Replace(tmp,file);else File.Move(tmp,file);
                    revision++;return true;
                }
            }catch(Exception){Unavailable=true;return false;}
        }
        // This app owns a single remembered profile; called only after explicit removal.
        internal void ForgetProfile(){lock(entries){entries.Clear();Save();}}
        internal string Track(long id,string pin){bool added;return Reserve(id,pin,out added);}
        internal string Reserve(long id,string pin,out bool added,bool ordered=false){
            lock(entries){
                added=false;
                if(Unavailable || id<=0 || string.IsNullOrEmpty(pin))return null;
                foreach(var e in entries)if(e.Id==id && e.Pin==pin)return e.Retired?null:e.Token;
#if R48
                var bound=entries.Find(e=>e.Id==id && !e.Retired && e.Pin=="-");
                if(bound==null || !ordered)return null;
                bound.Pin=pin;bound.Token="x"+(revision+1).ToString("x15")+Guid.NewGuid().ToString("N").Substring(16);
                if(!Save()){bound.Pin="-";return null;}
                added=true;return bound.Token;
#else
                if(entries.Count>=Limit)return null;
                var row=new Entry{Id=id,Pin=pin,Token=ordered?"x"+(revision+1).ToString("x15")+Guid.NewGuid().ToString("N").Substring(16):Guid.NewGuid().ToString("N")};
                entries.Add(row);
                if(!Save()){entries.Remove(row);return null;}
                added=true;return row.Token;
#endif
            }
        }
        // The committed generation is also the durable operation sequence. The single
        // connection writer chooses wire order, including across process restarts.
        internal long Sequence(){lock(entries)return Save()?revision:0;}
        internal string Snapshot(string pin){
            lock(entries){
                if(Unavailable)return null;
                var rows=new List<string>();
                foreach(var e in entries)if(e.Pin==pin)
#if R48
                    rows.Add((e.Retired?"D":e.Scope==visibleScope?"A":"U")+e.Token);
#else
                    rows.Add((e.Retired?"D":e.Id==0?"U":"A")+e.Token);
#endif
                return "S3|"+pin+"|"+revision+"|1|"+rows.Count+"|"+string.Join(",",rows);
            }
        }
        internal bool Retire(long id){
            lock(entries){
                if(id<=0)return false;
                bool changed=false;
                foreach(var e in entries)if(e.Id==id && !e.Retired){e.Retired=true;changed=true;}
                return !changed || Save();
            }
        }
        internal bool Tracked(long id,string pin){
            lock(entries)return entries.Exists(e=>e.Id==id && e.Pin==pin);
        }
        internal string Next(string pin,bool ordered=true){
            lock(entries)if(!Unavailable)foreach(var e in entries)
                if(e.Pin==pin && e.Retired && (ordered || !e.Token.StartsWith("x")))return e.Token;
            return null;
        }
        // Only for a fresh reservation. A rejected repeat must not destroy an older card.
        internal void NotSent(string token){lock(entries)if(entries.RemoveAll(e=>e.Token==token)>0)Save();}
        internal void Acknowledged(string token){lock(entries)if(entries.RemoveAll(e=>e.Token==token && e.Retired)>0)Save();}
    }
}
