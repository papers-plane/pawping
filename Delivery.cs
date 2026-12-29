using System;
using System.Threading;

namespace PawPing {
    enum Submission { Accepted, Offline, Full }
    enum Receipt { Queued, Writing, Sent, Received, Submitted, Rejected, Unknown, Dropped, Cancelled, Expired }

    // One attempt, local only. PP1 and PP2 serialize messages with exactly one ACK in flight.
    // The UI can withdraw work until the writer claims it. Never retry an uncertain write.
    sealed class Delivery {
        static int sequence;
        const int LifetimeMs=10000;
        readonly int created;
        int state=(int)Receipt.Queued;
        public readonly string Tag,Line;
        // Set before publishing to the queue. A new input while waiting for a previous ACK cancels this send.
        public uint? RequiredInput;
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
        public void Cancel(){Claim(Receipt.Cancelled);}
        public bool Start(int tick){
            if(unchecked((uint)(tick-created))>=LifetimeMs){Claim(Receipt.Expired);return false;}
            if(RequiredInput.HasValue && Sensor.LastActivity().Input!=RequiredInput){Cancel();return false;}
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
                case Receipt.Submitted:label="手机已提交系统通知";break;
                case Receipt.Rejected:label="手机已收到 · 未提交通知";break;
                case Receipt.Dropped:label="未发送 · 连接中断";break;
                case Receipt.Cancelled:label="未发送 · 提醒已取消";break;
                case Receipt.Expired:label="未发送 · 排队超时";break;
                default:label="未获完整回执 · 送达未知";break;
            }
            return label+Limits(flags)+" · "+Tag;
        }
    }
}
