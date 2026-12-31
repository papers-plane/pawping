using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
namespace PawPing {
    static class Checks {
        static void Pass(bool result,string name){if(!result)throw new Exception(name);Console.WriteLine("PASS "+name);}
        static readonly DateTime now=DateTime.UtcNow;
        static Ask A(string id,string kind){return new Ask{id=id,kind=kind,revision="1"};}
        static TaskRow T(string session,params Ask[] asks){return new TaskRow{agent="main",session=session,run="r",requests=asks,status="running"};}
        static Snapshot S(string ver,params TaskRow[] tasks){return new Snapshot{instance="fixture",attentionRevision=ver,tasks=tasks};}
        static bool E(Board b,string session,string name,int delta=0,bool verified=true,string epoch="current",string run="1"){
            var e=new HookEvent{instance="desktop",session=session,run=run,epoch=epoch,verified=verified,utc=now.AddSeconds(delta).ToString("o"),@event=name};
            return b.Event(Board.Json.Deserialize<HookEvent>(Board.Json.Serialize(e)),"current",now);
        }
        [STAThread] static int Main(string[] args){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            string root=Path.Combine(Path.GetTempPath(),"paw48-check-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            try{
                var b=new Board("pc1");
                var s=S("8",T("one",A("q","question"),A("d","decision")),T("two",A("z","future")));
                b.Replace(Board.Json.Deserialize<Snapshot>(Board.Json.Serialize(s)),now);
                Pass(b.Cherry.Count==2 && b.Cherry.Values.Sum(t=>t.requests.Length)==3,"2 sessions / 3 requests");
                Pass(b.Cherry.Values.Single(t=>t.session=="two").requests[0].kind=="unknown","unknown is not approval or question");
                Pass(!E(b,"1","Stop",0,false)&&!E(b,"1","Stop",0,true,"old"),"unverified and expired epochs excluded");
                Pass(E(b,"1","UserPromptSubmit",-4)&&E(b,"2","PermissionRequest",-2)&&b.Visible.Count()==4 && b.Visible.Count(t=>t.Waiting)==2,"synthetic 2+2; permission event alone not confirmed");
                Pass(E(b,"1","Stop",-2)&&!E(b,"1","PermissionRequest",-3)&&b.Codex.Values.Any(t=>t.Status.Contains("未知")),"late event excluded; Stop not success");
                Pass(E(b,"1","UserPromptSubmit",0,true,"current","2")&&b.Visible.Count()==4,"next turn grouped");
                Pass(E(b,"2","Interrupt")&&b.Codex.Values.Any(t=>t.Status.Contains("中断")),"interrupt separate");
                b.Lost();Pass(!b.Healthy&&b.Cherry.Count==2&&!b.Visible.Any(t=>t.Waiting),"loss not resolution");
                try{b.Replace(S("7"),now);return 1;}catch(InvalidDataException){Pass(!b.Healthy&&b.Cherry.Count==2,"revision rollback rejected");}
                try{b.Replace(S("9",T("x"),T("x")),now);return 1;}catch(ArgumentException){Pass(!b.Healthy&&b.Cherry.Count==2,"duplicate row rejection atomic");}
                b.Replace(S("10",T("one",A("q","question"),A("d","decision"))),now);
                string file=Path.Combine(root,"test.cards");var p=new PhoneRequests(file);var owners=b.Cherry.Values.First().requests.Select(a=>a.Owner).ToArray();
                long first=p.Bind(b.Scope,owners[0]),second=p.Bind(b.Scope,owners[1]);bool added;
                string a1=p.Reserve(first,"fixture",out added,true),a2=p.Reserve(second,"fixture",out added,true);
                Pass(first>0 && second!=first && a1!=null && a2!=null && a1!=a2,"distinct phone tokens");
                p=new PhoneRequests(file);Pass(p.Snapshot("fixture").Contains("U"+a1),"restart does not claim active before source snapshot");Pass(p.Bind(b.Scope,owners[0])==first && p.Reserve(first,"fixture",out added,true)==a1 && !added,"DPAPI restart / idempotent");
                Pass(p.ReconcileScope(Board.Digest("another"),new HashSet<string>())&&p.Next("fixture")==null,"different instance cannot retire");
                Pass(p.ReconcileScope(b.Scope,new HashSet<string>{owners[1]})&&p.Next("fixture")==a1,"withdraw only one");
                p=new PhoneRequests(file);Pass(p.Next("fixture")==a1,"drop survives restart");p.Acknowledged(a1);
                Pass(p.Next("fixture")==null && p.Tracked(second,"fixture"),"sibling retained");
                File.WriteAllBytes(file,new byte[]{1,2,3});p=new PhoneRequests(file);Pass(p.Unavailable && p.Bind(b.Scope,owners[0])==0,"damaged ledger fail closed");
                using(var desk=new Desk(root)){
                    desk.Text="SYNTHETIC · 合成控件测试 / 非原版采集";desk.Show();Application.DoEvents();desk.CapturePanel(Path.Combine(args[0],"01-default.png"));
                    b=desk.TestBoard;b.Replace(S("1",T("x",A("one","question")),T("y",A("two","decision"))),now);
                    E(b,"aa","PermissionRequest");E(b,"bb","UserPromptSubmit");
                    desk.CapturePanel(Path.Combine(args[0],"02-synthetic.png"));
                    Pass(desk.Controls[0].Controls.OfType<Label>().First().Text.Contains("4 个任务  ·  2 个等你"),"rendered synthetic summary / no network");
                    b.Replace(S("2",T("x"),T("y",A("two","decision"))),now);
                    desk.CapturePanel(Path.Combine(args[0],"03-withdraw.png"));Pass(b.Visible.Count(t=>t.Waiting)==1,"one resolved / other remains");
                }
                Environment.SetEnvironmentVariable("LOCALAPPDATA",root);
                using(var desk=new Desk(root)){desk.Show();desk.CheckSources();Pass(true,"hide vs pause vs resume epoch");}
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);return 1;}
            finally{Directory.Delete(root,true);}
        }
    }
}
