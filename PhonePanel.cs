using System;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows.Forms;

namespace PawPing {
    partial class Probe {
        enum PhoneStage { Start, Scan, Online, Reconnect, Retry }
        sealed class NetworkChoice {
            internal readonly IPAddress Address;
            readonly string name;
            internal readonly string Adapter;
            public NetworkChoice(NetworkInterface nic,IPAddress ip):this(nic.Name,ip){Adapter=nic.Id;}
            public NetworkChoice(string adapter,IPAddress ip){name=adapter;Address=ip;}
            public override string ToString(){return name+"   ·   "+Address;}
        }
        readonly ComboBox ips=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="电脑所在的可信内网"};
        readonly CheckBox remember=new CheckBox{Text="记住配对并在启动时恢复（仅可信内网）"};
        readonly PictureBox qr=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="配对二维码，请勿分享",BackColor=Color.White};
        readonly Label stepTitle=new Label(),stepHelp=new Label(),pairHint=new Label(),linkStatus=new Label();
        readonly PanelButton toggle=new PanelButton("开启局域网配对",Mark.None,true),retry=new PanelButton("重试原地址"),send=new PanelButton("发一条手机测试");
        const int QrLifetime=60000;
        readonly Timer legacyQrTimer=new Timer{Interval=QrLifetime};
        Lan legacyQrOwner;
        PhoneStage stage;
        string lastPhoneEvent="";
        void SetupPhone(){
            legacyQrTimer.Tick+=delegate{ClearQr();Arrange();};
            Disposed+=delegate{legacyQrTimer.Dispose();};
            toggle.Name="PairButton";ips.Name="Network";remember.Name="Remember";retry.Name="RetryButton";send.Name="SendButton";
            toggle.Click+=delegate{
                if(lan!=null || profile.Exists){
                    if((profile.Exists || lan!=null && lan.Paired) && MessageBox.Show(this,
                        "停止电脑端连接并让旧二维码失效？下次需要重新扫码。","撤销配对",MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
                    RevokePair();
                }else{
                    var choice=ips.SelectedItem as NetworkChoice;
                    if(choice==null || suspended || exiting){OpenPhone();Arrange();return;}
                    try{
                        if(choice.Adapter!=null && PairStore.Adapter(choice.Address)!=choice.Adapter)throw new NetworkInformationException();
                        StartLan(choice.Address,remember.Checked);RevealLegacyCode();
                    }
                    catch(Exception){
                        const string problem="无法开启配对，请检查网络或更换地址";
                        Log(problem);linkStatus.Text=problem;
                    }
                }
            };
            retry.Click+=delegate{
                if(stage==PhoneStage.Scan){
                    if(qr.Image!=null){ClearQr();Arrange();}else RevealLegacyCode();
                }else if(lan==null && profile.Exists){networkTimer.Stop();retryIndex=0;restoreOnChange=true;RestorePair();}
                else {OpenPhone();Arrange();}
            };
            send.Click+=delegate{
                SendNotice(null,"PawPing","手机测试","连接成功，可以接收提醒了。");
            };
            ips.SelectedIndexChanged+=delegate{if(stage==PhoneStage.Start)toggle.Enabled=ips.SelectedItem!=null;};
            ShowPhone(PhoneStage.Start,0);
        }
        void RevokePair(){
            ConcealPairCode();
            restoreOnChange=false;networkTimer.Stop();
            var old=lan;lan=null;if(old!=null)old.Dispose();
            ClearCompletions();
            foreach(var t in rounds)t.CancelQueued();
            try{if(profile.Exists){profile.Forget();phoneRequests.ForgetProfile();}}
            catch(Exception){Status("未能删除配对，重启可能恢复");return;}
            remember.Checked=false;Status("已关闭局域网并撤销配对");
            if(page==Page.Phone){OpenPhone();Arrange();}
        }
        void OpenPhone(){
            if(lan==null && !profile.Exists){
                var previous=ips.SelectedItem as NetworkChoice;
                ips.Items.Clear();
                try{
                    foreach(var nic in NetworkInterface.GetAllNetworkInterfaces())if(nic.OperationalStatus==OperationalStatus.Up)
                        foreach(var a in nic.GetIPProperties().UnicastAddresses)if(Lan.Private(a.Address))ips.Items.Add(new NetworkChoice(nic,a.Address));
                }catch(NetworkInformationException){ips.Items.Clear();}
                // Never pick the first adapter, including after DHCP changes or a refresh.
                ips.SelectedIndex=-1;
                if(previous!=null)foreach(NetworkChoice candidate in ips.Items)
                    if(previous.Adapter==candidate.Adapter && previous.Address.Equals(candidate.Address)){ips.SelectedItem=candidate;break;}
            }
            RefreshPhone();
        }
        bool CanRevealQr(Lan owner,Form view){
            return owner!=null && owner==lan && !owner.Paired && !owner.Connected && !suspended && !exiting
                && !view.IsDisposed && view.Visible && view.WindowState!=FormWindowState.Minimized;
        }
        void ConcealPairCode(){
            ClearQr();
            if(settingsView!=null && !settingsView.IsDisposed)settingsView.ConcealCode();
        }
        void RevealLegacyCode(){
            var owner=lan;
            if(page!=Page.Phone || stage!=PhoneStage.Scan || !CanRevealQr(owner,this))return;
            ConcealPairCode();
            try{
                qr.Image=PairBitmap(owner.Pair);legacyQrOwner=owner;legacyQrTimer.Start();retry.Text="隐藏二维码";
                Arrange();
            }catch(Exception){ClearQr();linkStatus.Text="二维码生成失败，请重试";}
        }
        void ClearQr(){
            legacyQrTimer.Stop();legacyQrOwner=null;
            if(stage==PhoneStage.Scan)retry.Text="显示二维码";
            var image=qr.Image;qr.Image=null;if(image!=null)image.Dispose();
        }
        void Status(string message){
            lastPhoneEvent=message;Log(message);RefreshPhone();RefreshPet();
            if(page==Page.Phone)Arrange();
        }
        void RefreshPhone(){
            var state=lan==null?(profile.Exists?PhoneStage.Retry:PhoneStage.Start):lan.Connected?PhoneStage.Online:
                lan.Remembered && lan.Paired?PhoneStage.Reconnect:PhoneStage.Scan;
            if(page!=Page.Phone || state!=PhoneStage.Scan || !CanRevealQr(legacyQrOwner,this))ClearQr();
            if(settingsView!=null && !settingsView.IsDisposed)settingsView.ValidateCode();
            ShowPhone(state,lan==null?0:lan.Restrictions);
        }
        static string Restrictions(int flags){
            if((flags&1)!=0)return "通知已关闭";
            if((flags&6)==6)return "勿扰 · 声振受限";
            if((flags&2)!=0)return "勿扰已开启";
            return (flags&4)!=0?"声振受限":"";
        }
        void ShowPhone(PhoneStage state,int flags){
            stage=state;
            bool disconnected=state==PhoneStage.Scan && lan!=null && lan.Paired;
            string warning=Restrictions(flags);
            string name=state==PhoneStage.Start?"手机未连接":state==PhoneStage.Online?"手机在线":state==PhoneStage.Retry?"配对未恢复":state==PhoneStage.Scan && !disconnected?"等待扫码":"等待手机重连";
            string hint=state==PhoneStage.Start?"连接后可接收工作提醒":state==PhoneStage.Online?(warning!=""?warning:paused?"已暂停工作提醒":always?"在电脑前也会推送":"离开 "+awayLimit+" 秒后推送"):
                state==PhoneStage.Scan && !disconnected?"打开手机端扫码":state==PhoneStage.Retry?"请检查原网络":"请检查手机和网络";
            mobile.Present(name,hint,warning!="" || state==PhoneStage.Retry?Paper.Amber:Paper.Teal);
            phone.Text=state==PhoneStage.Start?"连接手机":state==PhoneStage.Scan?"查看配对":"管理连接";
            if(page!=Page.Phone)return;
            bool start=state==PhoneStage.Start,online=state==PhoneStage.Online;
            toggle.Text=start?"开启局域网配对":"停止并撤销配对";
            toggle.Enabled=!start || ips.SelectedItem!=null;
            linkStatus.Text=lastPhoneEvent;
            if(start){
                stepTitle.Text="1   让手机和电脑连到同一内网";
                stepHelp.Text="选择电脑正在使用的网络。只在获准的可信内网中开启配对。";
                pairHint.Text="2   开启后，在手机 PawPing 点「扫码添加电脑」，允许通知和相机权限。\n\n3   扫码连接后，发送一条手机测试。";
                linkStatus.Text=ips.Items.Count==0?"没找到可用的内网地址。连上网络后点「刷新网络」。":"多台电脑请分别勾选记住配对；手机端可改名和暂停。";
                retry.Text="刷新网络";
            }else if(state==PhoneStage.Scan){
                stepTitle.Text=disconnected?"等待手机重连":"2   用手机扫描二维码";
                stepHelp.Text=disconnected?"请检查手机网络。临时配对失效后，可在手机端重新扫码。":"打开手机 PawPing，点「扫码添加电脑」，允许通知和相机权限。";
                retry.Text=qr.Image==null?"显示二维码":"隐藏二维码";
                pairHint.Text=disconnected?"重配请先撤销原连接。":"二维码 60 秒后隐藏，请勿截图或分享。";
            }else{
                retry.Text="重试原地址";
                stepTitle.Text=online?"3   已连接，试试手机提醒":name;
                stepHelp.Text=online?"锁屏后发送测试，检查手机能否收到通知。系统回执不代表实际响铃或振动。":
                    state==PhoneStage.Retry?"请连回原来的内网，再重试原地址。如果地址已变更，撤销后重新配对。":"请让手机连回同一内网，打开 PawPing 并恢复接收。无需重新扫码。";
                pairHint.Text=warning!="" && online?"手机提示："+warning+"。请检查手机通知设置。":
                    lan==null?"不会自动改用其他网络。":(lan.Remembered?"已记住配对":"临时配对，电脑端退出后需重扫")+"\n当前内网地址："+lan.Address;
            }
        }
        void ArrangePhone(int w,int h,int pad,int inner){
            int bottom=h-60;
            bool start=stage==PhoneStage.Start;
            int left=pad+(start?16:0),width=w-2*left;
            stepTitle.BackColor=stepHelp.BackColor=remember.BackColor=linkStatus.BackColor=start?Color.White:Paper.Cream;
            pairHint.BackColor=start?Paper.Mint:Paper.Cream;
            Put(stepTitle,left,start?77:69,width,27);Put(stepHelp,left,start?105:98,width,45);
            if(start){
                Put(ips,left,153,width,32);Put(remember,left,188,width,28);
                Put(linkStatus,left,217,width,45);Put(pairHint,left,286,width,103);
                Put(retry,pad,bottom,103,39);Put(toggle,w-pad-159,bottom,159,39);
            }else if(stage==PhoneStage.Scan){
                int side=Math.Min(256,Math.Min(inner,bottom-194));
                if(qr.Image!=null)Put(qr,(w-side)/2,146,side,side);
                if(lan==null || !lan.Paired)Put(retry,pad,bottom,137,39);
                Put(pairHint,pad,147+side,inner,25);
                Put(linkStatus,pad,172+side,inner,bottom-172-side);Put(toggle,w-pad-159,bottom,159,39);
            }else{
                Put(pairHint,pad,161,inner,65);Put(linkStatus,pad,239,inner,70);
                if(stage==PhoneStage.Online)Put(send,pad,bottom,143,39);
                if(stage==PhoneStage.Retry)Put(retry,pad,bottom,137,39);
                Put(toggle,w-pad-159,bottom,159,39);
            }
        }
    }
}
