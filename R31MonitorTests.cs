// Standalone regression fixture. Only synthetic readings, local timers and a temporary test profile.
using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace PawPing {
    partial class Probe {
        bool Card(Round owner){
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            object bubble=pet.notice;
            return typeof(PetBubble).GetField("source",flags).GetValue(bubble)==owner &&
                (bool)typeof(PetBubble).GetMethod("Current",flags).Invoke(bubble,null);
        }
        string Caption(){return (string)typeof(PetBubble).GetField("app",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(pet.notice);}
        int CardCount(){
            var field=typeof(PetBubble).GetField("count",BindingFlags.Instance|BindingFlags.NonPublic);
            return field==null?0:(int)field.GetValue(pet.notice);
        }
        bool Collapsed(){return (BubbleType)typeof(PetBubble).GetField("kind",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(pet.notice)==BubbleType.Badge;}
        void ReadTest(int i,Signal state,long at,string selection=null,bool active=true,uint input=1){
            ApplyReading(i,new Reading(state,"fixture",(IntPtr)(i+71),Prompt.Question){Selection=selection,ProcessId=7},at,new Activity(input,0),active,at);
        }
        void MonitorCases(string folder,Action<bool,string> check){
            tray.Visible=false;
            StartPet(tray.ContextMenuStrip,true,folder);
            for(int i=0;i<2;i++){
                samplers[i]=new Sampler(()=>new Reading(Signal.Offline,"fixture",IntPtr.Zero),r=>{});
                samplers[i].Restart(true);
            }
            ReadTest(0,Signal.Waiting,0);ReadTest(1,Signal.Waiting,1000);
            check(Card(rounds[0]),"P0-01 first request remains first");
            var ack=new Delivery("fixture","test","test",0);rounds[1].MarkQueued(ack);ack.Start(1);ack.Sent();ack.Acknowledge(true,0);
            pet.notice.Collapse();
            check(Collapsed() && CardCount()==2,"P0-01 collapsed marker shows two");
            ReadTest(0,Signal.Busy,2000);
            check(Card(rounds[1]) && !rounds[1].NeedsPhone(true),"P0-01 promote second without another phone delivery");
            check(Collapsed() && CardCount()==1,"P0-01 promotion preserves collapse and updates count");
            // Isolate flicker from the preceding promotion assertion even on the old implementation.
            pet.notice.Clear();ReadTest(1,Signal.Busy,2250);ReadTest(1,Signal.Waiting,2500);
            ack=new Delivery("fixture","test","test",0);rounds[1].MarkQueued(ack);ack.Start(1);ack.Sent();ack.Acknowledge(true,0);
            check(Card(rounds[1]),"P0-02 separate waiting fixture");
            ReadTest(1,Signal.Idle,3000);check(Card(rounds[1]),"P0-02 retain while confirming idle");
            ReadTest(1,Signal.Waiting,4000);check(Card(rounds[1]) && !rounds[1].WaitingNotice && !rounds[1].NeedsPhone(true),"P0-02 recover without a duplicate");
            ReadTest(1,Signal.Busy,5000,"A");ReadTest(1,Signal.Waiting,6000,"B");
            check(Card(rounds[1]) && rounds[1].WaitingNotice,"P0-03 new selection request immediately valid");
            ReadTest(1,Signal.Waiting,7000,"B");pet.notice.Collapse();ReadTest(1,Signal.Waiting,8000,"C");
            check(Card(rounds[1]) && rounds[1].WaitingNotice && !Collapsed(),"P0-03 same kind in different selection gets its own request");
            ReadTest(1,Signal.Waiting,9000,"C");var old=rounds[1];ResetSamples();
            check(!Card(old),"P0-04 old reference immediately invalidated");
            ReadTest(0,Signal.Waiting,10000);check(Card(rounds[0]),"P0-04 new request not blocked by retired source");
            ReadTest(0,Signal.Busy,11000);ReadTest(1,Signal.Busy,11000);pet.notice.Clear();
            SwitchSource(1);TogglePause();SwitchSource(1);
            check(paused && !samplers[0].Running && !samplers[1].Running,"P0-05 source changes preserve manual pause");
            if(paused)TogglePause();
            check(!paused && samplers[0].Running && samplers[1].Running,"P0-05 explicit resume restarts selected sources");
            ResetSamples();rules.FilterShort=false;
            for(int n=0;n<5;n++)for(int i=0;i<2;i++)ReadTest(i,n<2?Signal.Busy:Signal.Idle,2000*n+i*200,null,false);
            check(Caption().Contains("ChatGPT") && Caption().Contains("Cherry Studio"),"P1-01 merged bubble includes both origins");
            ReadTest(0,Signal.Waiting,9000);check(Card(rounds[0]),"P1-01 waiting takes priority over completion");
            preferencesUI.Wait=false;ApplySurface();check(!Card(rounds[0]),"muting dismisses pending reminder");
            preferencesUI.Wait=true;ApplySurface();ReadTest(0,Signal.Waiting,10000);
            check(Card(rounds[0]) && !rounds[0].WaitingNotice,"unmuting restores marker not the original event");
            ResetSamples();pet.notice.Clear();
            ReadTest(0,Signal.Busy,0);ReadTest(0,Signal.Idle,2000);ReadTest(0,Signal.Idle,4000,null,true,2);ReadTest(0,Signal.Idle,6000,null,false,2);
            check(!Card(rounds[0]),"foreground interaction during confirmation also suppresses pet");
            ReadTest(1,Signal.Waiting,7000);
            var submitted=new Delivery("fixture","test","test",0);rounds[1].MarkQueued(submitted);submitted.Start(1);submitted.Sent();submitted.Acknowledge(true,0);
            TogglePause();TogglePause();ReadTest(1,Signal.Waiting,8000);
            check(Card(rounds[1]) && !rounds[1].WaitingNotice && !rounds[1].NeedsPhone(true),"P0-04 same request after pause restores quietly");
            PowerChanged(true);PowerChanged(false);ReadTest(1,Signal.Busy,9000);ReadTest(1,Signal.Waiting,10000);
            check(Card(rounds[1]) && rounds[1].WaitingNotice && rounds[1].NeedsPhone(true),"P0-04 fresh work after wake alerts normally");
            ReadTest(1,Signal.Unknown,11000);check(Card(rounds[1]),"transient loss preserves request");
            ReadTest(1,Signal.Unknown,18000);check(!Card(rounds[1]) && rounds[1].State==Signal.Unknown,"sustained signal loss is unknown");
            ReadTest(1,Signal.Idle,19000);check(!rounds[1].Notify,"idle after signal loss is not completion");
            ResetSamples();ReadTest(1,Signal.Waiting,0);ReadTest(0,Signal.Waiting,100);
            check(Card(rounds[1]),"P0-01 request order independent of source order");
            var sibling=rounds[0];SwitchSource(1);
            check(Card(sibling) && rounds[0]==sibling && samplers[0].Running && !samplers[1].Running,"disconnect only the first source and promote the other");
            SwitchSource(1);ReadTest(1,Signal.Waiting,200);
            check(Card(sibling) && !rounds[1].WaitingNotice,"reconnect same live request without replay");
            pet.Hide();pet.Show();check(Card(sibling),"show restores current request without another sample");
            ResetSamples();ReadTest(0,Signal.Busy,0);ReadTest(1,Signal.Busy,0);
            ReadTest(1,Signal.Waiting,1000);
            for(int n=1;n<=3;n++)ReadTest(0,Signal.Idle,n*2000,null,false);
            check(Card(rounds[1]) && rounds[0].Notify,"completion cannot override active wait");
            ReadTest(1,Signal.Busy,6200);ReadTest(0,Signal.Busy,6400);ReadTest(0,Signal.Idle,6600);ReadTest(0,Signal.Busy,6800);
            check(!rounds[0].Notify && !Card(rounds[0]),"rapid restart cancels unconfirmed finish");
            ResetSamples();rules.FilterShort=true;
            ReadTest(0,Signal.Busy,0);for(int n=1;n<=3;n++)ReadTest(0,Signal.Idle,n*2000,null,false);
            check(!Card(rounds[0]) && !mergeTimer.Enabled,"short task suppressed for pet and scheduler");
            ResetSamples();rules.FilterShort=false;rules.Merge=false;
            for(int n=0;n<5;n++)for(int i=0;i<2;i++)ReadTest(i,n<2?Signal.Busy:Signal.Idle,2000*n+i*200,null,false);
            check(Caption()==Apps[1],"unmerged setting keeps latest individual bubble");
            preferencesUI.Done=false;ApplySurface();preferencesUI.Done=true;ApplySurface();
            ReadTest(1,Signal.Idle,9200);check(!Card(rounds[1]),"reenable done does not replay completed work");
            ReadTest(0,Signal.Waiting,9400);TogglePause();SwitchSource(0);SwitchSource(1);SwitchSource(0);
            check(paused && !samplers[0].Running && !samplers[1].Running,"manual pause survives removal of all sources and reselect");
            if(paused)TogglePause();
            check(samplers[0].Running && !samplers[1].Running,"resume runs only selected source");
            ReadTest(0,Signal.Idle,9600);ReadTest(0,Signal.Waiting,9800);
            check(rounds[0].WaitingNotice && Card(rounds[0]),"idle confirmed after reset releases old dedupe hint");
            // Capture the exact production sound decision without making noise. Only R3.1
            // exposes a replaceable sink; the baseline 35 cases still run against R3.
#if !R3_BASELINE
            SwitchSource(1);ResetSamples();int sounds=0;
            playSound=delegate{sounds++;};preferencesUI.Sound=true;rules.Merge=true;
            for(int n=0;n<5;n++)for(int i=0;i<2;i++)ReadTest(i,n<2?Signal.Busy:Signal.Idle,2000*n+i*200,null,false);
            check(sounds==1 && CardCount()==2,"one sound for merged finishes");
            ReadTest(0,Signal.Waiting,9000);ReadTest(1,Signal.Waiting,9200);
            check(sounds==3,"two distinct prompts each get one alert");
            pet.notice.Collapse();ReadTest(0,Signal.Busy,10000);ReadTest(1,Signal.Idle,10400);ReadTest(1,Signal.Waiting,11000);
            check(sounds==3 && CardCount()==1,"promotion and flicker do not play sound");
            for(int n=1;n<=3;n++)ReadTest(0,Signal.Idle,10000+2000*n,null,false);
            check(sounds==3 && Card(rounds[1]),"waiting suppresses finish sound");
            TogglePause();TogglePause();ReadTest(1,Signal.Waiting,17000);
            check(sounds==3,"same prompt on resume is silent");
            var group=new CompletionGroup();
            check(group.Add(0,0,true) && !group.Add(1,5000,true) && group.Mask==3,"inclusive merge boundary");
            group.Clear();check(group.Add(0,0,true) && group.Add(1,5001,true) && group.Mask==2,"outside merge window starts a fresh group");
            group.Clear();check(group.Add(0,0,true) && group.Add(1,20,false) && group.Mask==2,"disabled merge does not suppress distinct sounds");
#endif
        }
        internal static void VerifyMonitor(string folder,Action<bool,string> check){
            using(var f=new Probe(false,true,folder))try{f.MonitorCases(folder,check);}
            finally{
                f.exiting=true;f.StopMonitoring();f.ClearCompletions();f.mergeTimer.Dispose();
                if(f.pet!=null)f.pet.Dispose();f.tray.ContextMenuStrip.Dispose();f.tray.Dispose();if(f.pauseIcon!=null)f.pauseIcon.Dispose();
            }
        }
    }
    static class R31MonitorTests {
        [STAThread] static int Main(){
            Probe.UseEmbeddedQr();Application.EnableVisualStyles();
            string folder=Path.Combine(Path.GetTempPath(),"PawPing-r31-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            int passed=0,failed=0;
            try{
                Probe.VerifyMonitor(folder,delegate(bool ok,string label){if(ok)passed++;else failed++;Console.WriteLine((ok?"PASS ":"FAIL ")+label);});
                Console.WriteLine("passed={0} failed={1}",passed,failed);return failed==0?0:1;
            }catch(Exception e){Console.WriteLine(e);return 2;}
            finally{Directory.Delete(folder,true);}
        }
    }
}
