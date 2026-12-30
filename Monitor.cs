using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace PawPing {
    enum Signal { Offline, Unknown, Idle, Busy, Waiting, Ending, Ended, Recovering }

    enum Prompt { None, Approval, Question }
    class Reading {
        public Signal State;
        public readonly Prompt Request;
        public string Hint;
        public bool MinimizedWithoutSignal;
        public IntPtr Window;
        public uint ProcessId;
        public string Selection;
        public Reading(Signal state, string hint, IntPtr window, Prompt request=Prompt.Approval) {
            State = state; Hint = hint; Window = window;
            Request = state==Signal.Waiting ? request : Prompt.None;
        }
    }

    class Round {
        public Signal State = Signal.Unknown;
        public long Elapsed;
        public bool Notify;
        public bool WaitingNotice;
        public bool NeedsRestore {get;private set;}
        long start = -1, quiet = -1, last = -1;
        IntPtr window;
        public bool IsForeground(IntPtr handle){return handle!=IntPtr.Zero && window==handle;}
        uint processId;
        public Prompt Request {get;private set;}
        // Local identity only: not an AI task ID. The same card survives inconclusive samples.
        static long nextRequest;
        internal long RequestId {get;private set;}
        internal bool HasRequest {get{return Request!=Prompt.None &&
            (State==Signal.Waiting || State==Signal.Ending || State==Signal.Recovering);}}
        // A reset may carry a dedupe hint, never a live Round, control or Delivery reference.
        sealed class Previous {
            internal IntPtr Window;
            internal uint Process;
            internal string Selection;
            internal Prompt Kind;
            internal bool WrittenOrUnknown;
        }
        Previous previous;
        bool suppressPhone;
        internal Round Restart(){
            CancelQueued();
            var next=new Round();
            next.previous=HasRequest?new Previous{Window=window,Process=processId,Selection=selection,Kind=Request,
                WrittenOrUnknown=suppressPhone || queued!=null && !queued.SafeToRetry}:previous;
            return next;
        }
        Delivery queued,repeat;
        string lastSkip;
        int idleSamples;
        long confirmSince,confirmedAt=-1;
        public bool NeedsPhone(bool eligible){return eligible && State==Signal.Waiting && !suppressPhone && (queued==null || queued.SafeToRetry);}
        public bool NeedsRepeat(bool eligible,ReminderSettings rules,long now){
            // Only a positive first ACK can start a new interval. Never treat an uncertain send as a first ACK.
            if(!eligible || !rules.Repeat || State!=Signal.Waiting || queued==null ||
               (queued.State!=Receipt.Submitted && queued.State!=Receipt.Received)){
                CancelRepeat();return false;
            }
            if(confirmedAt<0)confirmedAt=now;
            return now-confirmedAt>=rules.RepeatMinutes*60000L && (repeat==null || repeat.SafeToRetry);
        }
        public void MarkQueued(Delivery item,bool again=false){
            if(again)repeat=item;else {queued=item;confirmedAt=-1;}
            lastSkip=null;
        }
        public bool FirstSkip(string reason){if(lastSkip==reason)return false;lastSkip=reason;return true;}
        public void CancelRepeat(){if(repeat!=null)repeat.Cancel();confirmedAt=-1;}
        public void CancelQueued(){if(queued!=null)queued.Cancel();CancelRepeat();}
        void ResetDelivery(){CancelQueued();queued=repeat=null;lastSkip=null;}
        void SetPrompt(Prompt next){
            if(next!=Request){
                ResetDelivery();suppressPhone=false;
                RequestId=next==Prompt.None?0:System.Threading.Interlocked.Increment(ref nextRequest);
            }
            Request=next;
        }
        long lostAt = -1;
        const int GraceMs=6000;
        string selection;
        public bool Switched, Discontinuous;


        public void Update(Reading r, long now) {
            Notify = WaitingNotice = NeedsRestore = false;
            Switched = Discontinuous = false;
            var prior=previous;
            if(r.State!=Signal.Unknown)previous=null;
            bool changedProcess=processId!=r.ProcessId;
            bool sameWindow = !changedProcess && window!=IntPtr.Zero && window==r.Window && now-last<=12000;
            // A missing sample is never positive evidence of either work or completion.
            if (r.State==Signal.Unknown && sameWindow && start>=0 && lostAt<0 && now-last<=GraceMs)
                lostAt=last;
            if (lostAt>=0) {
                bool recent=sameWindow && now-lostAt<=GraceMs;
                if(recent && r.State==Signal.Unknown){
                    CancelQueued();State=Signal.Recovering;
                    return;
                }
                // Resume only on a positive signal from the original selection.
                if(!recent || (r.State!=Signal.Busy && r.State!=Signal.Waiting)) Discontinuous=true;
                lostAt=-1;
            }
            Switched = window==r.Window && selection!=r.Selection && last>=0 && State!=Signal.Unknown && r.State!=Signal.Unknown;
            selection=r.Selection;
            Discontinuous |= changedProcess || Switched || window != r.Window || now - last > 12000 || r.State == Signal.Offline || r.State == Signal.Unknown;
            if (Discontinuous) {
                ResetDelivery();start = quiet = -1; Elapsed = 0; SetPrompt(Prompt.None);
            }
            // No stale queue entries after a new round, or once a request has disappeared.
            if(r.State==Signal.Busy)ResetDelivery();
            if(r.State==Signal.Idle && Request!=Prompt.None)CancelQueued();
            // A blocked UIA call must not count as several observations of idle.
            if(now-last>3500)idleSamples=0;
            last = now; window = r.Window;processId=r.ProcessId;
            State = r.State;
            NeedsRestore = State==Signal.Unknown && r.MinimizedWithoutSignal;
            if (State == Signal.Busy || State == Signal.Waiting) {
                quiet = -1;
                if (start < 0) start = now;
                WaitingNotice = State == Signal.Waiting && Request!=r.Request;
                SetPrompt(r.Request);
                if(WaitingNotice && prior!=null && window!=IntPtr.Zero && prior.Window==window &&
                    prior.Process==processId && prior.Selection==selection && prior.Kind==Request){
                    WaitingNotice=false;suppressPhone=prior.WrittenOrUnknown;
                }
            }
            if (start < 0) return;
            Elapsed = now - start;
            if (State != Signal.Idle) return;
            if (quiet < 0) {quiet = now;idleSamples=0;}
            if(idleSamples==0)confirmSince=now;
            Elapsed = quiet - start;
            if (++idleSamples < 3 || now - confirmSince < 4000) { State = Signal.Ending; return; }
            State = Signal.Ended;
            Notify = Request==Prompt.None;
            start = quiet = -1; SetPrompt(Prompt.None);
        }
    }

    class Signals {
        bool approval, question, dictation;
        int deny=-100, allow=-100, discuss=-100, answer=-100;
        int position;
        const int ComposerButtons=14, PromptButtons=32, PairDistance=6;
        string idle, busy, wait;
        readonly bool cherry;
        public Signals(bool cherryApp){cherry=cherryApp;}
        public void Add(string label,bool enabled){
            string n=label.Trim().ToLowerInvariant();
            if(Sensor.IsJump(n))return;
            if(++position>PromptButtons)return;
            if(cherry){
                if(enabled && (n=="拒绝" || n=="deny"))deny=position;
                if(enabled && (n=="允许" || n=="执行" || n=="allow" || n=="run"))allow=position;
                if(enabled && (n=="先讨论" || n=="discuss first"))discuss=position;
                // Submit may be disabled until the first option is selected.
                if(n=="提交" || n=="下一个" || n=="submit" || n=="next" || n=="跳过访谈，直接制定计划")answer=position;
                approval |= deny>0 && Math.Abs(deny-allow)<=PairDistance;
                question |= discuss>0 && Math.Abs(discuss-answer)<=PairDistance;
            }
            Signal signal=Sensor.Identify(n,cherry);
            if(signal==Signal.Waiting && enabled)wait=n;
            // The composer stop control can briefly be disabled while sending.
            if(position>ComposerButtons)return;
            if(!cherry && (n=="听写" || n=="dictate"))dictation=true;
            if(signal==Signal.Idle)idle=n;
            if(signal==Signal.Busy && (enabled || !cherry))busy=n;
        }
        public Reading Result(IntPtr h,bool minimized){
            if(question && (wait!=null || approval))return new Reading(Signal.Unknown,"请求类型冲突",h);
            if(wait!=null || approval)return new Reading(Signal.Waiting,wait??"授权选择",h);
            if(question)return new Reading(Signal.Waiting,"等待回答",h,Prompt.Question);
            if(busy!=null && idle!=null)return new Reading(Signal.Unknown,"控件信号冲突",h);
            if(busy!=null)return new Reading(Signal.Busy,busy,h);
            if(idle!=null)return new Reading(Signal.Idle,idle,h);
            return new Reading(Signal.Unknown,minimized?"最小化 · 无信号":dictation?"输入区未就绪":"等待可识别控件",h){MinimizedWithoutSignal=minimized};
        }
    }
    static class Sensor {
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint size, tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input input);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
        public static Activity LastActivity() {
            var input = new Input { size = (uint)Marshal.SizeOf(typeof(Input)) };
            if(!GetLastInputInfo(ref input))return new Activity();
            int elapsed=unchecked(Environment.TickCount-(int)input.tick);
            return new Activity(input.tick,elapsed>0?(uint)elapsed/1000:0);
        }
        public static bool IsJump(string name) {
            return name.StartsWith("跳转到用户消息 ",StringComparison.Ordinal) ||
                name.StartsWith("Jump to user message ",StringComparison.OrdinalIgnoreCase);
        }
        public static Signal Identify(string label, bool cherry) {
            switch (label.Trim().ToLowerInvariant()) {
                case "stop generating": case "stop response": case "stop streaming": case "stop":
                case "停止生成": case "停止响应": case "停止回答": case "停止回复": case "停止": return Signal.Busy;
                case "暂停": case "pause": return cherry ? Signal.Busy : Signal.Unknown;
                case "发送": case "发送消息": case "send": case "send message": return Signal.Idle;
                case "开启语音聊天": case "开始语音": case "start voice": case "start voice mode": case "使用语音模式":
                    return cherry ? Signal.Unknown : Signal.Idle;
                case "仅允许本次": case "仅允许一次": case "允许一次": case "allow once": case "approve once": case "批准一次": return Signal.Waiting;
                default: return Signal.Unknown;
            }
        }
        public static Reading Read(string app) {
            var result = Sample(app);
            if(app!="Cherry Studio" || result.State==Signal.Offline || result.State==Signal.Unknown) return result;
            try {
                // A change invalidates timing; a runtime id is NOT a persistent conversation id.
                var selected = AutomationElement.FromHandle(result.Window).FindAll(TreeScope.Descendants,
                    new AndCondition(new PropertyCondition(SelectionItemPattern.IsSelectedProperty,true),
                                     new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)));
                if(selected.Count==1) result.Selection=string.Join(":",selected[0].GetRuntimeId());
            } catch (Exception) { return new Reading(Signal.Unknown,"选中项暂不可用",result.Window){ProcessId=result.ProcessId}; }
            return result;
        }
        static Reading Sample(string app) {
            IntPtr h = IntPtr.Zero;
            try {
                int count = 0;
                foreach (var p in Process.GetProcessesByName(app)) using (p) {
                    if (p.MainWindowHandle != IntPtr.Zero) { h = p.MainWindowHandle; count++; }
                }
                if (count == 0) return new Reading(Signal.Offline,"未找到主窗口",h);
                if (count > 1) return new Reading(Signal.Unknown,"多个主窗口",h);
                uint pid,after;GetWindowThreadProcessId(h,out pid);
                if(pid==0)return new Reading(Signal.Offline,"窗口已关闭",IntPtr.Zero);
                if(IsHungAppWindow(h))return new Reading(Signal.Unknown,"窗口无响应",h){ProcessId=pid};
                var reading=Inspect(h,app=="Cherry Studio");
                GetWindowThreadProcessId(h,out after);
                if(after!=pid)return new Reading(Signal.Unknown,"窗口已变化",IntPtr.Zero);
                reading.ProcessId=pid;return reading;
            } catch (Exception e) { return new Reading(Signal.Unknown,e.GetType().Name,h); }
        }
        internal static Reading Inspect(IntPtr h,bool cherry) {
            try {
                var root = AutomationElement.FromHandle(h);
                var cache = new CacheRequest();
                cache.AutomationElementMode = AutomationElementMode.None;
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.IsOffscreenProperty);
                cache.Add(AutomationElement.IsEnabledProperty);
                var filter = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                var signals = new Signals(cherry);
                bool minimized = IsIconic(h);
                using (cache.Activate()) {
                    var buttons = root.FindAll(TreeScope.Descendants,filter);
                    for (int i = buttons.Count-1; i >= 0; i--) {
                        var b = buttons[i].Cached;
                        if (b.IsOffscreen && !minimized) continue;
                        signals.Add(b.Name ?? "",b.IsEnabled);
                    }
                }
                return signals.Result(h,minimized);
            } catch (Exception e) { return new Reading(Signal.Unknown,e.GetType().Name,h); }
        }
    }
}
