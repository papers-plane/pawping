using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Standalone test entry point. No capture of the desktop, no connected devices,
// no UIA reads: both samplers start disabled. All injected readings are fixtures.
namespace PawPing {
#if !R3_BASELINE
    static partial class AlphaWindow {
        internal static Form Target;
        internal static string Output;
        static partial void LayerPresented(Form window,Bitmap image){
            if(window==Target && Output!=null){image.Save(Output,ImageFormat.Png);Output=null;}
        }
    }
#endif
    partial class Probe {
        [DllImport("user32.dll",EntryPoint="SendMessageW")]
        static extern IntPtr SendToSurface(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        static int passes,failures;
        static void VerifySurface(bool value,string name){
            if(value)passes++;else failures++;
            Console.WriteLine((value?"PASS ":"FAIL ")+name);
        }
        static void TapSurface(DeskSurface form,int x,int y){
            int width=form.Tab==7?216:form.Tab==8?336:1054;
            var point=(IntPtr)((int)Math.Round(x*(double)form.Width/width)+((int)Math.Round(y*(double)form.Width/width)<<16));
            SendToSurface(form.Handle,0x201,(IntPtr)1,point);
            SendToSurface(form.Handle,0x202,IntPtr.Zero,point);
        }
        static void CaptureSurface(Form form,string dir,string name){
            if(dir==null)return;
            if(!form.Visible || form.IsDisposed)throw new InvalidOperationException(name+" unavailable");
            form.Update();
            using(var image=new Bitmap(form.Width,form.Height)){
                form.DrawToBitmap(image,form.ClientRectangle);
                image.Save(Path.Combine(dir,name+".png"),ImageFormat.Png);
            }
        }
        void CheckSettingsFiles(string folder){
            ShowSettings(0);var view=settingsView;
            TapSurface(view,753,496);
            VerifySurface(preferencesUI.Theme==1 && SurfacePreferences.Load(surfaceFile).Theme==1,"light persisted");
            using(var locked=File.Open(surfaceFile,FileMode.Open,FileAccess.Read,FileShare.Read)){
                TapSurface(view,940,496);
                VerifySurface(preferencesUI.Theme==1 && saveIssue.Length>0,"failed theme write rolls back");
                TapSurface(view,510,550);
                VerifySurface(preferencesUI.Opacity==83,"failed live opacity commit rolls back");
                TapSurface(view,93,197);TapSurface(view,975,353);
                VerifySurface(preferencesUI.Wait && SurfacePreferences.Load(surfaceFile).Wait,"failed wait preference rolls back");
            }
            TapSurface(view,975,501);TapSurface(view,975,501);
            VerifySurface(!preferencesUI.Sound && saveIssue=="" && SurfacePreferences.Load(surfaceFile).Theme==1,"next save does not commit failed edits");
            pet.SetWidth(72);var before=pet.Bounds;
            using(var locked=File.Open(Path.Combine(folder,"desktop.ini"),FileMode.Open,FileAccess.Read,FileShare.Read)){
                pet.SetWidth(116);
                VerifySurface(desktopChoice.Logical==72 && pet.Bounds==before && saveIssue.Length>0,"failed size save restores exact bounds");
                pet.SetMode(Posture.Rest);
                VerifySurface(pet.Mode==Posture.Peek,"failed posture save rolls back");
            }
            pet.SetMode(Posture.Peek);pet.SetWidth(72);
            VerifySurface(saveIssue=="" && DesktopSettings.Load(Path.Combine(folder,"desktop.ini")).Logical==72,"desktop writes recover");
            view.Close();
        }
        void CheckSelectedSource(int row,int expected){
            OpenFlyout(8);TapSurface(flyout,98,85+row*65);
            var prop=typeof(DeskSurface).GetField("detailSource",BindingFlags.Instance|BindingFlags.NonPublic);
            VerifySurface(!Visible && flyout.Visible && prop!=null && (int)prop.GetValue(flyout)==expected,"row selects source "+expected);
            DismissFlyout();Hide();
        }
        static void SurfaceKey(DeskSurface view,Keys key){
            var cmd=typeof(DeskSurface).GetMethod("ProcessCmdKey",BindingFlags.Instance|BindingFlags.NonPublic);
            cmd.Invoke(view,new object[]{new Message(),key});view.Update();
        }
        void CheckSmallGesture(){
            pet.SetWidth(44);var point=(IntPtr)((pet.Height/2<<16)+pet.Width/2);
            SendToSurface(pet.Handle,0x201,(IntPtr)1,point);pet.Capture=false;
            SendToSurface(pet.Handle,0x202,IntPtr.Zero,point);
            VerifySurface(flyout==null || !flyout.Visible,"capture loss cannot open the list");DismissFlyout();
            SendToSurface(pet.Handle,0x201,(IntPtr)1,point);SendToSurface(pet.Handle,0x202,IntPtr.Zero,point);
            VerifySurface(flyout!=null && flyout.Visible && flyout.Tab==8,"small short tap opens list");DismissFlyout();
            SendToSurface(pet.Handle,0x201,(IntPtr)1,point);
            var when=typeof(Companion).GetField("pressedAt",BindingFlags.NonPublic|BindingFlags.Instance);
            when.SetValue(pet,(long)when.GetValue(pet)-501);
            SendToSurface(pet.Handle,0x202,IntPtr.Zero,point);
            VerifySurface(pet.Animating && pet.DisplayedFrame==29 && !flyout.Visible,"small long press strokes without click");
            pet.SetWidth(72);
        }
        void CheckRenderedSurface(string folder,string dir){
            VerifySurface(isolated && !samplers[0].Running && !samplers[1].Running && lan==null,"no real source or phone");
            CheckSettingsFiles(folder);
            CheckSelectedSource(0,0);CheckSelectedSource(1,1);CheckSmallGesture();
#if !R3_BASELINE
            for(int theme=1;theme<=2;theme++){
                preferencesUI.Theme=theme;SaveSurface();
                for(int i=0;i<6;i++){
                    ShowSettings(i);
                    VerifySurface(settingsView.Tab==i && Screen.FromControl(settingsView).WorkingArea.Contains(settingsView.Bounds) && !settingsView.HasCode,"fitted page "+i+" theme "+theme);
                    CaptureSurface(settingsView,dir,(theme==1?"light-":"dark-")+(i+1));
                }
            }
            foreach(var monitor in Screen.AllScreens){
                settingsView.FitTo(monitor,true);settingsView.Update();
                VerifySurface(monitor.WorkingArea.Contains(settingsView.Bounds),"settings fit "+monitor.DeviceName+" "+settingsView.Size);
            }
            settingsView.FitTo(Screen.FromControl(pet),true);settingsView.Update();
            preferencesUI.Theme=1;preferencesUI.Reduce=true;SaveSurface();settingsView.Close();
            VerifySurface(!pet.IsDisposed && !pet.Scheduled,"settings close keeps reduced motion cat");
            foreach(var pose in new[]{Posture.Peek,Posture.Sit,Posture.Rest}){
                if(dir!=null){AlphaWindow.Target=pet;AlphaWindow.Output=Path.Combine(dir,"pet-"+pose+".png");}
                pet.SetMode(pose);
                VerifySurface(pet.Presented && Screen.FromControl(pet).WorkingArea.Contains(pet.Bounds) && AlphaWindow.Output==null,"layered sprite "+pose);
            }
            pet.SetMode(Posture.Peek);OpenFlyout(7);
            TapSurface(flyout,174,166);VerifySurface(desktopChoice.Logical>72,"quick size increases");
            TapSurface(flyout,42,166);VerifySurface(desktopChoice.Logical==72,"quick size decreases");DismissFlyout();
            // These assignments feed the real controls without enabling background sampling.
            preferencesUI.Enabled[0]=preferencesUI.Enabled[1]=true;paused=true;
            ShowSettings(2);CaptureSurface(settingsView,dir,"paused-fixture");settingsView.Close();
            paused=false;rounds[0]=new Round{State=Signal.Busy,Elapsed=31000};
            OpenFlyout(8);SurfaceKey(flyout,Keys.Tab);SurfaceKey(flyout,Keys.Tab);
            rounds[1].Update(new Reading(Signal.Waiting,"fixture",(IntPtr)9,Prompt.Question),5000);
            RefreshPet();flyout.Update();SurfaceKey(flyout,Keys.Enter);
            var selected=typeof(DeskSurface).GetField("detailSource",BindingFlags.Instance|BindingFlags.NonPublic);
            VerifySurface((int)selected.GetValue(flyout)==0,"keyboard retains same source after priority change");
            SurfaceKey(flyout,Keys.Escape);VerifySurface(flyout.Visible && (int)selected.GetValue(flyout)==-1,"escape returns to list");
            DismissFlyout();OpenFlyout(7);CaptureSurface(flyout,dir,"quick-fixture");DismissFlyout();
            OpenFlyout(8);CaptureSurface(flyout,dir,"list-fixture");TapSurface(flyout,88,86);
            CaptureSurface(flyout,dir,"source-fixture");DismissFlyout();CheckSelectedSource(0,1);CheckSelectedSource(1,0);
            VerifySurface(WaitingCount==1,"one waiting window takes priority");
            pet.notice.Clear();RefreshPet();
            if(dir!=null){
                var display=typeof(PetBubble).GetMethod("Present",BindingFlags.Instance|BindingFlags.NonPublic);
                Action<string> capture=name=>{
                    AlphaWindow.Target=pet.notice;AlphaWindow.Output=Path.Combine(dir,name+"-fixture.png");
                    display.Invoke(pet.notice,null);
                    VerifySurface(pet.notice.Visible && pet.notice.ShownLayer && AlphaWindow.Output==null,"bubble layer "+name);
                };
                pet.Notify(Apps[1],rounds[1]);capture("wait");
                rounds[0].Update(new Reading(Signal.Waiting,"fixture",(IntPtr)8,Prompt.Approval),6000);
                RefreshPet();pet.notice.Collapse();capture("badge");
                VerifySurface(WaitingCount==2,"two requests after collapse");
                rounds[1]=new Round();rounds[0]=new Round{State=Signal.Ended,Elapsed=48000};
                pet.notice.Clear();RefreshPet();pet.Notify(Apps[0],rounds[0]);capture("idle");
                rounds[1]=new Round{State=Signal.Ended,Elapsed=61000};
                pet.notice.UpdateDone(3,rounds,Apps,true,()=>OpenFlyout(8));capture("merged");pet.notice.Clear();
            }
            VerifySurface(!samplers[0].Running && !samplers[1].Running && lan==null,"fixture never sampled or paired");
#endif
        }
        internal static int RunSurfaceTests(string[] args){
            var folder=Path.Combine(Path.GetTempPath(),"PawPingUI-"+Guid.NewGuid().ToString("N"));
            int preflight=SettingsFile.Preflight(folder);if(preflight!=0)return preflight;
            try{
                string dir=args.Length>0?Path.GetFullPath(args[0]):null;
                if(dir!=null){if(Directory.Exists(dir))throw new IOException("Use a new capture directory");Directory.CreateDirectory(dir);}
                var prefs=new SurfacePreferences();prefs.Enabled[0]=prefs.Enabled[1]=false;prefs.Save(Path.Combine(folder,"surface311.ini"));
                using(var probe=new Probe(false,true,folder)){
                    probe.Shown+=delegate{probe.BeginInvoke(new Action(delegate{
                        try{Console.WriteLine("Version: {0} DPI: {1}",VersionName,probe.pet.DisplayDpi);probe.CheckRenderedSurface(folder,dir);}
                        catch(Exception e){Console.Error.WriteLine(e);failures++;}
                        finally{probe.Close();}
                    }));};
                    Application.Run(probe);
                }
            }finally{Directory.Delete(folder,true);}
            Console.WriteLine("Passed: {0}; failed: {1}",passes,failures);return failures==0?0:1;
        }
    }
    static class SurfaceTests {
        [STAThread] static int Main(string[] args){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            return Probe.RunSurfaceTests(args);
        }
    }
}
