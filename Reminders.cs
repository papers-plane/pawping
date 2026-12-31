using System;
using System.IO;

namespace PawPing {
    sealed class ReminderSettings {
        public int AwaySeconds=90, MinimumSeconds=30, RepeatMinutes=5;
        public bool Always, FilterShort=true, Merge=true, Repeat, Desktop;
        public bool Eligible(Round t){return t.Notify && (!FilterShort || t.Elapsed>=MinimumSeconds*1000L);}
        public static ReminderSettings Load(string path){
            try{
                if(!File.Exists(path) || new FileInfo(path).Length>2048)return new ReminderSettings();
                var lines=File.ReadAllLines(path);var r=new ReminderSettings();
                bool legacy=lines.Length==8 && lines[0]=="PawPing reminders:1";
                bool current=lines.Length==9 && lines[0]=="PawPing reminders:2" && bool.TryParse(lines[8],out r.Desktop);
                if((legacy || current) &&
                    int.TryParse(lines[1],out r.AwaySeconds) && r.AwaySeconds>=5 && r.AwaySeconds<=3600 &&
                    int.TryParse(lines[2],out r.MinimumSeconds) && r.MinimumSeconds>=1 && r.MinimumSeconds<=3600 &&
                    int.TryParse(lines[3],out r.RepeatMinutes) && r.RepeatMinutes>=1 && r.RepeatMinutes<=60 &&
                    bool.TryParse(lines[4],out r.Always) && bool.TryParse(lines[5],out r.FilterShort) &&
                    bool.TryParse(lines[6],out r.Merge) && bool.TryParse(lines[7],out r.Repeat))return r;
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return new ReminderSettings();
        }
        public void Save(string path){
            SettingsFile.Write(path,new[]{"PawPing reminders:2",AwaySeconds.ToString(),MinimumSeconds.ToString(),
                RepeatMinutes.ToString(),Always.ToString(),FilterShort.ToString(),Merge.ToString(),Repeat.ToString(),Desktop.ToString()});
        }
    }

    // Input is a session-local tick, never a key, cursor coordinate or wall-clock timestamp.
    struct Activity {
        public readonly uint? Input;
        public readonly uint Seconds;
        public Activity(uint input,uint seconds){Input=input;Seconds=seconds;}
        public bool Away(ReminderSettings settings){return Input.HasValue && Seconds>=settings.AwaySeconds;}
    }

    // Immediate desktop projection of accepted completions. Delayed system/phone dispatch
    // continues through Pending.Due, so foreground activity can still withdraw a queued alert.
    sealed class CompletionGroup {
        long first;
        internal int Mask {get;private set;}
        internal void Forget(int i){Mask&=~(1<<i);}
        internal void Clear(){Mask=0;}
        internal bool Add(int i,long now,bool merge){
            bool join=merge && Mask!=0 && (Mask&(1<<i))==0 && now>=first && Pending.WithinWindow(first,now);
            if(!join){first=now;Mask=0;}
            Mask|=1<<i;
            return !join;
        }
    }

    // One candidate per client. All scheduling is on the UI thread; only Delivery crosses threads.
    sealed class Pending {
        internal const int MergeMs=5000;
        internal static bool WithinWindow(long a,long b){return Math.Abs(a-b)<=MergeMs;}
        // Only the same accepted observation can drive a pet action, sound or dispatch slot.
        internal bool PresentNow {get;private set;}
        uint? lastInput, stamp;
        bool pending, combined, seen;
        public bool Local {get;private set;}
        long readyAt=-1;
        Delivery submitted;
        public void Clear(){
            if(submitted!=null)submitted.Cancel();
            lastInput=stamp=null;pending=combined=seen=Local=PresentNow=false;readyAt=-1;submitted=null;
        }
        public void Observe(Round round,bool foreground,Activity input,ReminderSettings rules,long now){
            PresentNow=false;
            if(round.Discontinuous || (round.State!=Signal.Idle && round.State!=Signal.Ended && round.State!=Signal.Ending)){
                Clear();return;
            }
            if(round.State==Signal.Ending || round.State==Signal.Ended){
                // Keep positive evidence of interaction even if focus leaves before confirmation.
                if(foreground && lastInput.HasValue && input.Input.HasValue && lastInput!=input.Input)seen=true;
                lastInput=input.Input;
                if(round.State==Signal.Ending)return;
                if(!rules.Eligible(round) || (seen && !rules.Always)){Clear();return;}
                pending=true;stamp=input.Input;
                PresentNow=!foreground && !seen && !input.Away(rules);
                // Choose one destination. A local reminder never becomes a delayed phone push.
                Local=rules.Desktop && !rules.Always && !foreground && input.Input.HasValue && !input.Away(rules);
            }
            if(Local && foreground){Clear();return;}
            if(pending && readyAt<0 && (Local || rules.Always || input.Away(rules)))readyAt=now;
        }
        public void Submitted(Delivery item,bool merged){
            pending=false;submitted=item;combined=merged;
        }
        void Validate(Activity input,ReminderSettings rules,long now){
            if(!pending && submitted==null)return;
            if(!Local && !rules.Always && (!input.Input.HasValue || stamp!=input.Input || readyAt>=0 && !input.Away(rules))){Clear();return;}
            // A sibling starting new work may withdraw a shared, still unwritten notification.
            // The surviving completion is independent; never replay a disconnect or uncertain write.
            if(submitted!=null && submitted.State!=Receipt.Queued){
                if(combined && submitted.State==Receipt.Cancelled && now-readyAt<=12000){
                    pending=true;submitted=null; // retain combined to bypass a second merge delay
                }
                else {Clear();return;}
            }
            if(readyAt>=0 && now-readyAt>12000)Clear();
        }
        // Return a bit mask (ChatGPT=1, Cherry Studio=2) and a one-shot wakeup only when needed.
        public static int Due(Pending[] slots,Round[] rounds,Activity input,ReminderSettings rules,long now,out int delay,IntPtr foreground=default(IntPtr)){
            delay=0;
            for(int i=0;i<slots.Length;i++){
                if(slots[i].Local && rounds[i].IsForeground(foreground))slots[i].Clear();
                else slots[i].Validate(input,rules,now);
            }
            bool a=slots[0].pending && slots[0].readyAt>=0,b=slots[1].pending && slots[1].readyAt>=0;
            if(!a && !b)return 0;
            if(a && b && rules.Merge && slots[0].Local==slots[1].Local && WithinWindow(slots[0].readyAt,slots[1].readyAt))return 3;
            int first=a && (!b || slots[0].readyAt<=slots[1].readyAt)?0:1;
            var other=rounds[1-first].State;
            if(rules.Merge && !slots[first].combined && (other==Signal.Busy || other==Signal.Ending ||
                slots[1-first].pending && slots[first].Local==slots[1-first].Local)){
                long left=slots[first].readyAt+MergeMs-now;
                if(left>0){delay=(int)left;return 0;}
            }
            return 1<<first;
        }
        public static string Summary(string chat,string cherry){return "均已恢复空闲：ChatGPT "+chat+"、Cherry Studio "+cherry;}
    }
}
