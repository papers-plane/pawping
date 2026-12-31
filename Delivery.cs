using System;
using System.Threading;

namespace PawPing {
    enum Submission { Accepted, Offline, Full }
    enum Receipt { Queued, Writing, Sent, Received, Submitted, Rejected, Unknown, Dropped, Cancelled, Expired, Blocked, Storage, Unsupported }

    // One attempt, local only. PP1 and PP2 serialize messages with exactly one ACK in flight.
    // The UI can withdraw work until the writer claims it. Never retry an uncertain write.
    sealed class Delivery {
        static int sequence;
        const int LifetimeMs=10000;
        readonly int created;
        int state=(int)Receipt.Queued;
        public readonly string Tag,Line;
        internal long NoticeId;
        internal string WireId;
        internal bool Again;
        internal string Operation;
        PhoneRequests blockedOn;
        internal bool DefinitelyUnsent {get{return SafeToRetry || State==Receipt.Blocked || State==Receipt.Storage;}}
        internal bool Recovered {get{return (State==Receipt.Blocked || State==Receipt.Storage) && blockedOn!=null && blockedOn.Room;}}
        internal string Frame {get{return Operation!=null?Operation+Line:WireId==null?Line:"WAIT|"+WireId+"|"+Line;}}
        // Set before publishing to the queue. A new input while waiting for a previous ACK cancels this send.
        public uint? RequiredInput=null;
        public Receipt State {get{return (Receipt)Volatile.Read(ref state);}}
        public bool SafeToRetry {get{
            var s=State;return s==Receipt.Dropped || s==Receipt.Cancelled || s==Receipt.Expired;
        }}
        public Delivery(string app,string kind,string text):this(app,kind,text,Environment.TickCount){}
        internal Delivery(string app,string kind,string text,int tick){
            created=tick;Line=app+"|"+text;
            Tag="#"+Interlocked.Increment(ref sequence)+" "+app+" · "+kind;
        }
        bool Claim(Receipt next){
            return Interlocked.CompareExchange(ref state,(int)next,(int)Receipt.Queued)==(int)Receipt.Queued;
        }
        internal void Block(PhoneRequests ledger){
            blockedOn=ledger;
            Claim(ledger.Unavailable?Receipt.Storage:Receipt.Blocked);
        }
        internal void Unsupported(){Claim(Receipt.Unsupported);}
        public void Cancel(){Claim(Receipt.Cancelled);}
        public bool Start(int tick){
            if(unchecked((uint)(tick-created))>=LifetimeMs){Claim(Receipt.Expired);return false;}
#if R48
            if(RequiredInput.HasValue){Cancel();return false;}
#else
            if(RequiredInput.HasValue && Sensor.LastActivity().Input!=RequiredInput){Cancel();return false;}
#endif
            return Claim(Receipt.Writing);
        }
        // Only the single connection writer calls the methods below.
        public void Sent(){Volatile.Write(ref state,(int)Receipt.Sent);}
        public void Acknowledge(bool detailed,int flags){
            Volatile.Write(ref state,(int)(!detailed?Receipt.Received:(flags&8)!=0?Receipt.Rejected:Receipt.Submitted));
        }
        public void Disconnect(){
            if(!Claim(Receipt.Dropped) && (State==Receipt.Writing || State==Receipt.Sent))Volatile.Write(ref state,(int)Receipt.Unknown);
        }
        public static string Limits(int flags){
            return ((flags&1)!=0?" · 通知关闭":"")+((flags&2)!=0?" · 勿扰":"")+((flags&4)!=0?" · 声振受限":"");
        }
        public string Describe(int flags=0){
            string label;
            switch(State){
                case Receipt.Queued:label="已排队";break;
                case Receipt.Sent:label="已发送，等待回执";break;
                case Receipt.Received:label="手机已收到 · 临时配对无通知详情";break;
                case Receipt.Submitted:label="手机已提交系统通知 · 显示和处理未知";break;
                case Receipt.Rejected:label="手机已收到 · 未提交通知";break;
                case Receipt.Dropped:label="未发送 · 连接中断";break;
                case Receipt.Cancelled:label="未发送 · 提醒已取消";break;
                case Receipt.Blocked:label="未发送 · 通知账本已满，等待空位";break;
                case Receipt.Storage:label="未发送 · 通知账本不可用";break;
                case Receipt.Unsupported:label="未发送 · 本连接不支持主动再次提醒";break;
                case Receipt.Expired:label="未发送 · 排队超时";break;
                default:label="未获完整回执 · 送达未知";break;
            }
            return label+Limits(flags)+" · "+Tag;
        }
    }
}
