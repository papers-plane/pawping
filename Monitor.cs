using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace PawPing {
    enum Signal { Offline, Unknown, Idle, Busy, Waiting, Ending, Ended }

    class Reading {
        public Signal State;
        public string Hint;
        public IntPtr Window;
        public string Selection;
        public Reading(Signal state, string hint, IntPtr window) {
            State = state; Hint = hint; Window = window;
        }
    }

    class Round {
        public Signal State = Signal.Unknown;
        public long Elapsed;
        public bool Notify;
        public bool WaitingNotice;
        long start = -1, quiet = -1, last = -1;
        IntPtr window;
        bool asked;
        string selection;
        public bool Switched, Discontinuous;


        public void Update(Reading r, long now) {
            Notify = WaitingNotice = false;
            Switched = window==r.Window && selection!=r.Selection && last>=0 && State!=Signal.Unknown && r.State!=Signal.Unknown;
            selection=r.Selection;
            Discontinuous = Switched || window != r.Window || now - last > 12000 || r.State == Signal.Offline || r.State == Signal.Unknown;
            if (Discontinuous) {
                start = quiet = -1; Elapsed = 0; asked = false;
            }
            last = now; window = r.Window;
            State = r.State;
            if (State == Signal.Busy || State == Signal.Waiting) {
                quiet = -1;
                if (start < 0) start = now;
                WaitingNotice = State == Signal.Waiting && !asked;
                asked = State == Signal.Waiting;
            }
            if (start < 0) return;
            Elapsed = now - start;
            if (State != Signal.Idle) return;
            if (quiet < 0) quiet = now;
            Elapsed = quiet - start;
            if (now - quiet < 4000) { State = Signal.Ending; return; }
            State = Signal.Ended;
            Notify = !asked;
            start = quiet = -1; asked = false;
        }
    }

    // One unacknowledged return per app, discarded on any ambiguous observation.
    class Pending {
        bool pending;
        public bool Check(bool eligible, bool invalid, bool active, bool away){
            if(invalid || (active && !away)){pending=false; return false;}
            pending |= eligible;
            if(!pending || !away)return false;
            pending=false; return true;
        }
    }
    static class Sensor {
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint size, tick; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input input);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        public static uint AwaySeconds() {
            var input = new Input { size = (uint)Marshal.SizeOf(typeof(Input)) };
            return GetLastInputInfo(ref input) ? unchecked((uint)Environment.TickCount - input.tick) / 1000 : 0;
        }
        public static Signal Identify(string label, bool cherry) {
            switch (label.Trim().ToLowerInvariant()) {
                case "stop generating": case "stop response": case "stop streaming": case "stop":
                case "停止生成": case "停止响应": case "停止回答": case "停止回复": case "停止": return Signal.Busy;
                case "暂停": case "pause": return cherry ? Signal.Busy : Signal.Unknown;
                case "发送": case "发送消息": case "send": case "send message": return Signal.Idle;
                case "开始语音": case "start voice": case "start voice mode": case "使用语音模式":
                    return cherry ? Signal.Unknown : Signal.Idle;
                case "仅允许一次": case "允许一次": case "allow once": case "approve once": case "批准一次": return Signal.Waiting;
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
            } catch (Exception) { return new Reading(Signal.Unknown,"选中项暂不可用",result.Window); }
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
                var root = AutomationElement.FromHandle(h);
                var cache = new CacheRequest();
                cache.AutomationElementMode = AutomationElementMode.None;
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.IsOffscreenProperty);
                cache.Add(AutomationElement.IsEnabledProperty);
                var filter = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                string idle = null, busy = null, wait = null;
                bool minimized = IsIconic(h);
                using (cache.Activate()) {
                    var buttons = root.FindAll(TreeScope.Descendants,filter);
                    for (int i = buttons.Count-1; i >= 0; i--) {
                        var b = buttons[i].Cached;
                        if (b.IsOffscreen && !minimized) continue;
                        string n = b.Name ?? "";
                        var signal = Identify(n,app == "Cherry Studio");
                        if (signal == Signal.Waiting && b.IsEnabled) wait = n;
                        // The composer is normally near the end; ignore unrelated media controls in older messages.
                        if (i < buttons.Count-14) continue;
                        if (signal == Signal.Idle) idle = n;
                        if (signal == Signal.Busy && b.IsEnabled) busy = n;
                    }
                }
                if (wait != null) return new Reading(Signal.Waiting,wait,h);
                if (busy != null && idle != null) return new Reading(Signal.Unknown,"控件信号冲突",h);
                if (busy != null) return new Reading(Signal.Busy,busy,h);
                if (idle != null) return new Reading(Signal.Idle,idle,h);
                return new Reading(Signal.Unknown,minimized ? "最小化 · 无信号" : "等待可识别控件",h);
            } catch (Exception e) { return new Reading(Signal.Unknown,e.GetType().Name,h); }
        }
    }
}
