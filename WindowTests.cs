using System;
using System.Windows.Forms;
using System.Threading;
using System.Reflection;
namespace PawPing {
    // Separate entry point: compile with /main:PawPing.WindowTests. No external apps are controlled.
    class WindowTests {
        static void Assert(bool ok,string label){if(!ok)throw new Exception(label); Console.WriteLine("PASS "+label);}
        [STAThread] static int Main(){
            Application.EnableVisualStyles();
            var form=new Form{Text="PawPing UIA test",ShowInTaskbar=false};
            var a=new Button{Text="暂停"};var b=new Button{Left=110};form.Controls.AddRange(new Control[]{a,b});
            int code=0;
            form.Shown+=delegate {
                var h=form.Handle;
                ThreadPool.QueueUserWorkItem(delegate {
                    try{
                        var round=new Round();
                        Action<string,string,long> step=(x,y,ms)=>{
                            form.Invoke(new Action(delegate{a.Text=x;b.Text=y;}));
                            Thread.Sleep(150);
                            var r=Sensor.Inspect(h,true);
                            Console.WriteLine(ms+" "+r.State+" "+r.Hint);
                            round.Update(r,ms);
                        };
                        step("暂停","",0);step("暂停","",2000);step("","",3500);
                        Assert(round.State==Signal.Recovering,"UIA loss");
                        step("暂停","",5000);Assert(round.Elapsed==5000,"UIA resumed timer");
                        step("拒绝","仅允许本次",6500);Assert(round.WaitingNotice,"UIA permission");
                        step("暂停","",8000);step("先讨论","提交",10000);Assert(round.WaitingNotice,"UIA question");
                        step("暂停","",12000);step("发送","",14000);step("发送","",19000);
                        Assert(round.Notify && round.Elapsed==14000,"UIA end");
                        step("发送","",21000);Assert(!round.Notify,"UIA no duplicate");
                    }catch(Exception e){code=1;Console.WriteLine("FAIL "+e.Message);}
                    finally{form.BeginInvoke(new Action(form.Close));}
                });
            };
            Application.Run(form);
            if(code!=0)return code;
            using(var probe=new Probe()){
                try{
                    var pause=(Button)probe.Controls["PauseButton"];var test=(Button)probe.Controls["TestButton"];
                    var list=(ListBox)typeof(Probe).GetField("events",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(probe);
                    probe.Shown+=delegate {
                        try{int n=list.Items.Count; pause.PerformClick();test.PerformClick();pause.PerformClick();
                            Assert(list.Items.Count>=n+3 && pause.Text=="暂停监控","pause, notification request, resume");}
                        catch(Exception e){Console.WriteLine("FAIL "+e.Message);code=1;}
                        probe.BeginInvoke(new Action(probe.Close));
                    };
                    Application.Run(probe);
                }catch(Exception e){Console.WriteLine(e.Message);return 1;}
            }
            return code;
        }
    }
}
