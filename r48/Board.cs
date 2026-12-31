using System;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Globalization;
using System.IO;

namespace PawPing {
    // A Round is only a one-frame pose input. It owns no source state or notification.
    enum Signal { Unknown, Busy, Waiting, Recovering, Ending, Ended, Idle }
    enum Prompt { None, Question, Approval }
    sealed class Round {
        internal Signal State;
        internal Prompt Request {get{return Prompt.None;}}
        internal bool HasRequest {get{return State==Signal.Waiting;}}
        internal long RequestId {get{return 0;}}
        internal bool Discontinuous {get{return true;}}
    }
    sealed class SurfacePreferences {
        public bool Dark=PetBubble.DarkTheme(); public int Seconds=5,Opacity=96;
    }
    sealed class Ask {
        public string id{get;set;} public string revision{get;set;} public string kind{get;set;}
        internal string Owner;
        internal string Label {get{return kind=="question"?"等待回答":kind=="decision"?"待授权":"未知交互";}}
    }
    sealed class TaskRow {
        public string status{get;set;} public string agent{get;set;} public string session{get;set;} public string run{get;set;} public Ask[] requests{get;set;}
        internal string Key,Code,Source,Status,CodeForGroup;
        internal DateTime Seen;
        internal bool Live=true,Terminal;
        internal bool Waiting {get{return Live && requests.Length!=0;}}
        internal string Detail {get{return (!Live?"状态未知 · 上次 ":"")+(requests.Length==0?Status:string.Join("、",requests.Select(x=>x.Label+" #"+x.Owner.Substring(0,5))));}}
        internal Round Pose(){return new Round{State=!Live?Signal.Unknown:Waiting?Signal.Waiting:Source=="Cherry"?Signal.Busy:Signal.Unknown};}
    }
    sealed class Snapshot {
        public string instance{get;set;} public string attentionRevision{get;set;} public TaskRow[] tasks{get;set;} public string error{get;set;}
    }
    sealed class HookEvent {
        public string instance{get;set;} public string epoch{get;set;} public string session{get;set;} public string run{get;set;}
        public string @event{get;set;} public string utc{get;set;} public bool verified{get;set;}
    }
    sealed class Board {
        internal static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=12};
        readonly string pc;
        internal Board(string machine){pc=machine;}
        internal static string Digest(params string[] parts){
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Concat(parts.Select(x=>x.Length+":"+x))))).Replace("-","");
        }
        internal Dictionary<string,TaskRow> Cherry=new Dictionary<string,TaskRow>();
        internal readonly Dictionary<string,TaskRow> Codex=new Dictionary<string,TaskRow>();
        internal string Scope;
        internal bool Healthy;
        internal string Version;
        internal static bool Older(string value,string old){return value.Length<old.Length || (value.Length==old.Length && string.CompareOrdinal(value,old)<0);}
        internal IEnumerable<TaskRow> Rows {get{return Cherry.Values.Concat(Codex.Values).OrderByDescending(t=>t.Waiting).ThenByDescending(t=>t.Live).ThenByDescending(t=>t.Seen).ThenBy(t=>t.Key);}}
        static string Check(string id){if(string.IsNullOrWhiteSpace(id)||id.Length>512||id.Any(char.IsControl))throw new InvalidDataException();return id;}
        internal void Lost(){Healthy=false;foreach(var t in Cherry.Values)t.Live=false;}
        // Commit only a fully validated snapshot; on any fault, retain the last view as unknown.
        internal void Replace(Snapshot s,DateTime now){
            Lost();
            string scope=Digest(pc,"Cherry",Check(s.instance));
            if(!System.Text.RegularExpressions.Regex.IsMatch(Check(s.attentionRevision),@"\A(0|[1-9][0-9]{0,39})\z") || (scope==Scope && Older(s.attentionRevision,Version)))throw new InvalidDataException();
            if(s.tasks==null||s.error!=null)throw new InvalidDataException();
            var next=new Dictionary<string,TaskRow>();var owners=new HashSet<string>();
            foreach(var t in s.tasks){
                string session=Digest(scope,Check(t.agent),Check(t.session));
                t.CodeForGroup=session;t.Key=Digest(session,t.run??"");t.Code=session.Substring(0,8);t.Seen=now;t.Source="Cherry";t.Status=t.status=="awaiting-approval"?"执行等待审批 · 无请求细节":t.status=="finalizing"?"收尾中":t.status=="running"?"活跃执行":"仅见交互";t.Live=true;
                if(t.requests==null || (string.IsNullOrEmpty(t.run)&&t.requests.Length==0))throw new InvalidDataException();
                foreach(var a in t.requests){
                    if(!owners.Add(Digest(session,Check(a.id))))throw new InvalidDataException();
                    if(a.kind!="question" && a.kind!="decision")a.kind="unknown";
                    // Do not change phone identity when an execution ceases to be listed but its interaction remains.
                    a.Owner=Digest(session,a.id,Check(a.revision),a.kind);
                }
                next.Add(t.Key,t);
            }
            Cherry=next;Scope=scope;Healthy=true;Version=s.attentionRevision;
        }
        internal bool Event(HookEvent e,string epoch,DateTime now){
            DateTime when;
            if(!e.verified||string.IsNullOrEmpty(epoch)||e.epoch!=epoch||!DateTime.TryParse(e.utc,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out when)||when.Kind!=DateTimeKind.Utc||when>now.AddSeconds(5)||when<now.AddMinutes(-5))return false;
            string session=Digest(pc,"Codex",Check(e.instance),Check(e.session));string key=Digest(session,Check(e.run));
            TaskRow old;
            if(Codex.TryGetValue(key,out old)&&(old.Terminal||old.Seen>when||(old.Seen==when && e.@event!="Stop" && e.@event!="Interrupt")))return false;
            string status;bool end=false;
            switch(e.@event){
                case "UserPromptSubmit":status="已提交 · 当前状态待核";break;
                case "PermissionRequest":status="曾申请权限 · 待核实";break;
                case "Stop":status="停止事件 · 结果未知";end=true;break;
                case "Interrupt":status="中断事件";end=true;break;
                default:return false;
            }
            Codex[key]=new TaskRow{Key=key,CodeForGroup=session,Code=session.Substring(0,8),Source="Codex",Seen=when,Status=status,Terminal=end,requests=new Ask[0]};return true;
        }
        internal IEnumerable<TaskRow> Visible {get{return Rows.Where(x=>x.Source=="Cherry").Concat(Codex.Values.GroupBy(x=>x.CodeForGroup).Select(g=>g.OrderByDescending(t=>t.Seen).First())).OrderByDescending(x=>x.Waiting).ThenByDescending(x=>x.Live&&!x.Terminal).ThenByDescending(x=>x.Seen).ThenBy(x=>x.Key);}}
    }
}
