using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

[assembly:AssemblyTitle("PawPing")]
[assembly:AssemblyProduct("PawPing")]
[assembly:AssemblyDescription("桌面伙伴 · AI 工作提醒")]
[assembly:AssemblyVersion("0.14.0.4")]
[assembly:AssemblyFileVersion("0.14.0.4")]
[assembly:AssemblyInformationalVersion("0.14.0-visual.4")]

namespace PawPing {
    // All bookkeeping runs on the UI thread. Only the potentially blocking UIA read runs on an MTA worker.
    sealed class Sampler : IDisposable {
        readonly Timer timer=new Timer();
        readonly Func<Reading> read;
        readonly Action<Reading> publish;
        readonly Stopwatch elapsed=new Stopwatch();
        readonly int timeout;
        int outstanding,streak;
        object current;
        bool running;
        internal bool Running {get{return running;}}
        Signal previous;
        public Sampler(Func<Reading> sensor,Action<Reading> result,int timeoutMs=12000){
            read=sensor;publish=result;timeout=timeoutMs;timer.Tick+=Tick;
        }
        internal int Delay(Signal state){
            streak=state==previous?Math.Min(streak+1,10):1;previous=state;
            if(state==Signal.Unknown && streak<=2)return 450;
            if(state==Signal.Offline && streak>=3)return 6000;
            if((state==Signal.Idle || state==Signal.Unknown) && streak>=6)return 3400;
            return 1700;
        }
        void Arm(int ms){timer.Stop();timer.Interval=ms;timer.Start();}
        public void Restart(bool enabled){
            timer.Stop();running=enabled;current=null;streak=0;
            if(enabled)Arm(1);
        }
        void TimedOut(){
            current=null;Arm(450);
            publish(new Reading(Signal.Unknown,"采样超时",IntPtr.Zero));
        }
        void Tick(object sender,EventArgs args){
            timer.Stop();if(!running)return;
            if(current!=null){
                if(elapsed.ElapsedMilliseconds>=timeout)TimedOut();
                else Arm(Math.Max(1,timeout-(int)elapsed.ElapsedMilliseconds));
                return;
            }
            // A blocked provider may get one replacement, never an unbounded chain of threads.
            if(outstanding>=2){Arm(1700);return;}
            object ticket=current=new object();outstanding++;elapsed.Restart();Arm(timeout);
            var ui=SynchronizationContext.Current??new WindowsFormsSynchronizationContext();
            ThreadPool.QueueUserWorkItem(delegate {
                Reading result;
                try{result=read();}catch(Exception e){result=new Reading(Signal.Unknown,e.GetType().Name,IntPtr.Zero);}
                try{ui.Post(delegate{
                    outstanding--;
                    if(!running || current!=ticket)return;
                    if(elapsed.ElapsedMilliseconds>=timeout){TimedOut();return;}
                    current=null;Arm(Delay(result.State));publish(result);
                },null);}catch(InvalidOperationException){}catch(System.ComponentModel.InvalidAsynchronousStateException){} // UI already closed
            });
        }
        public void Dispose(){Restart(false);timer.Dispose();}
    }

    partial class Probe {
        static readonly string VersionName=typeof(Probe).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        readonly Sampler[] samplers=new Sampler[2];
        readonly Timer networkTimer=new Timer();
        bool restoreOnChange,watchingNetwork;
        // Wi-Fi/DHCP may not be ready yet even after the last address-change broadcast.
        static readonly int[] RetryDelays={5000,15000,30000,60000};
        int retryIndex;
        void StartMonitoring(bool restore){
            restoreOnChange=restore && profile.Exists;
            networkTimer.Tick+=delegate{CheckNetwork();};
            try{NetworkChange.NetworkAddressChanged+=AddressChanged;watchingNetwork=true;}
            catch(NetworkInformationException){Log("无法订阅网络变化，请手动检查手机连接");}
            if(restoreOnChange)RestorePair();
            for(int i=0;i<2;i++){
                int index=i;
                samplers[i]=new Sampler(()=>isolated?new Reading(Signal.Offline,"隔离测试",IntPtr.Zero):Sensor.Read(Apps[index]),
                    r=>Apply(index,r,clock.ElapsedMilliseconds));
                samplers[i].Restart(EnabledSource(i));
            }
        }
        void StopMonitoring(){
            if(watchingNetwork)NetworkChange.NetworkAddressChanged-=AddressChanged;
            networkTimer.Dispose();foreach(var sampler in samplers)if(sampler!=null)sampler.Dispose();
        }
        void AddressChanged(object sender,EventArgs args){
            try{if(!exiting)BeginInvoke(new Action(delegate{if(!exiting)ScheduleCheck(1200);}));}
            catch(InvalidOperationException){}
        }
        void ScheduleCheck(int ms){
            networkTimer.Stop();retryIndex=0;
            if(exiting || suspended || (lan==null && !restoreOnChange))return;
            networkTimer.Interval=ms;networkTimer.Start();
        }
        void CheckNetwork(){
            networkTimer.Stop();
            if(exiting || suspended)return;
            if(lan!=null && !lan.OriginalNetwork())DetachNetwork();
            if(lan==null && restoreOnChange && profile.Exists)RestorePair();
        }
        void DetachNetwork(){
            var old=lan;lan=null;old.Dispose();ClearCompletions();
            foreach(var t in rounds)t.CancelQueued();
            restoreOnChange=old.Remembered && old.Paired && profile.Exists;
            Status(restoreOnChange?"原网卡或地址不可用，等待原网络恢复":"网络已变化，临时配对已停止");
            if(page==Page.Phone){OpenPhone();Arrange();}
        }
        internal static int RunDesktop(string[] args,string sandbox=null){
            string name;
            using(var identity=WindowsIdentity.GetCurrent())name=@"Local\PawPing.Open."+identity.User.Value;
            if(sandbox!=null)name+=".Test."+Path.GetFileName(sandbox);
            bool first;
            // The event itself is the lifetime marker. A signal arriving before Shown stays pending.
            using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,name,out first)){
                if(!first){open.Set();return 0;}
                using(var form=new Probe(Array.IndexOf(args,"--no-restore")<0,Array.IndexOf(args,"--panel")<0,sandbox)){
                    RegisteredWaitHandle listener=null;
                    form.Shown+=delegate{
                        if(Array.IndexOf(args,"--settings")>=0)form.ShowSettings(0);
                        listener=ThreadPool.RegisterWaitForSingleObject(open,delegate{
                            try{form.BeginInvoke(new Action(delegate{if(!form.exiting)form.Restore();}));}
                            catch(InvalidOperationException){}
                        },null,Timeout.Infinite,false);
                    };
                    try{Application.Run(form);}finally{if(listener!=null)listener.Unregister(null);}
                }
            }
            return 0;
        }
        static string Notices(){
            using(var stream=typeof(Probe).Assembly.GetManifestResourceStream("Notices.txt")){
                if(stream==null)return "THIRD-PARTY-NOTICES.txt";
                using(var reader=new StreamReader(stream))return reader.ReadToEnd().Replace("\r\n","\n").Replace("\n","\r\n");
            }
        }
    }
}
