using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Drawing;
using System.Windows.Forms;

namespace PawPing {
    sealed class Mobile : IDisposable {
        readonly PairStore pair;
        readonly PhoneRequests ledger;
        readonly Dictionary<string,Delivery> attempts=new Dictionary<string,Delivery>();
        Lan lan;
        Form qr;
        volatile string message="未开启 · 仅局域网 · 不可回复";
        internal string Message {get{return ledger.Unavailable?"通知账本不可用 · 暂停发送":message;}}
        internal bool Online {get{return lan!=null && lan.Connected;}}
        internal Mobile(string root){pair=new PairStore(Path.Combine(root,"trial.pair"));ledger=new PhoneRequests(Path.Combine(root,"trial.cards"));}
        internal void Connect(Form parent){
            if(lan!=null){if(qr!=null&&!qr.IsDisposed)qr.Activate();return;}
            IPAddress address=null;
            if(!pair.Exists){
                var list=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up).SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(x=>x.Address).Where(Lan.Private).Distinct().ToArray();
                using(var form=new Form{Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel),Text="选择可信私网 · 将开启入站 TLS 监听",ClientSize=new Size(425,115),StartPosition=FormStartPosition.CenterParent}){
                    var box=new ComboBox{Left=18,Top=16,Width=385,DropDownStyle=ComboBoxStyle.DropDownList};box.Items.AddRange(list);
                    var ok=new Button{Text="仅在所选地址监听并显示配对码",Left=18,Top=58,Width=385,Height=35,DialogResult=DialogResult.OK};form.Controls.AddRange(new Control[]{box,ok});
                    if(form.ShowDialog(parent)!=DialogResult.OK||box.SelectedIndex<0)return;address=list[box.SelectedIndex];
                }
            }else if(MessageBox.Show(parent,"重新在上次的私网地址和端口启动 TLS 监听，并同步当前已核实等待？","恢复试用手机配对",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            int token=++generation;
            lan=new Lan(address,delegate(string v){if(token==generation)message=v;},pair,ledger);message="监听中 · 等待手机连接";
            if(address!=null){
                qr=new Form{Text="仅用试用 APK 扫描 · 勿分享 · 关闭取消未完成配对",ClientSize=new Size(480,480),StartPosition=FormStartPosition.CenterParent};
                var image=TrialQr.PairBitmap(lan.Pair);qr.Controls.Add(new PictureBox{Dock=DockStyle.Fill,Image=image,SizeMode=PictureBoxSizeMode.Zoom});
                qr.FormClosed+=delegate{image.Dispose();qr=null;if(lan!=null&&!lan.Paired)Dispose();};qr.Show(parent);
            }
        }
        volatile int generation;
        internal void Sync(Board b,bool again){
            if(lan!=null && lan.Paired && qr!=null)qr.Close();
            if(!b.Healthy){Cancel();return;}
            var waiting=b.Cherry.Values.SelectMany(t=>t.requests.Where(a=>a.kind!="unknown").Select(a=>new {Task=t,Item=a})).ToArray();
            var current=new HashSet<string>(waiting.Select(x=>x.Item.Owner));
            foreach(string key in attempts.Keys.Where(k=>!current.Contains(k)).ToArray()){
                if(lan!=null)lan.Withdraw(attempts[key]);attempts.Remove(key);
            }
            if(!ledger.ReconcileScope(b.Scope,current)||!Online)return;
            foreach(var w in waiting){
                string owner=w.Item.Owner;Delivery old;
                if(attempts.TryGetValue(owner,out old)&&!old.DefinitelyUnsent && (!again || (old.State!=Receipt.Submitted && old.State!=Receipt.Received)))continue;
                long id=ledger.Bind(b.Scope,owner);if(id<=0){message="账本已满或不可写";return;}
                bool sent=ledger.Tracked(id,lan.NoticeScope);
                if(sent&&!again)continue;
                var d=new Delivery("Cherry Studio",w.Item.Label,"任务 #"+w.Task.Code+" · "+w.Item.Label){NoticeId=id,Again=sent};
                if(lan.Submit(d)==Submission.Accepted)attempts[owner]=d;
            }
        }
        internal void Cancel(){ledger.Offline();if(lan!=null)foreach(var d in attempts.Values)lan.Withdraw(d);attempts.Clear();}
        internal void Forget(){Dispose();pair.Forget();ledger.ForgetProfile();message="已删除试用配对 · 旧卡请在手机清理";}
        public void Dispose(){generation++;Cancel();var old=lan;lan=null;if(old!=null)old.Dispose();if(qr!=null)qr.Close();message="未监听 · 仅局域网";}
    }
}
