using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PawPing {
    partial class Probe {
        enum Page { Home, Settings, History, Phone, About }
        readonly PanelButton about=new PanelButton("关于",Mark.None,false,true);
        readonly Label appName=new Label{Text="PawPing   "+VersionName+"   ·   Windows x64",TextAlign=ContentAlignment.MiddleCenter},
            aboutNote=new Label{Text="只读识别 AI 窗口的按钮状态，不记录聊天正文。\n手机提醒通过局域网发送，不经过云端。",TextAlign=ContentAlignment.MiddleCenter},
            credits=new Label{Text="第三方组件与许可",TextAlign=ContentAlignment.MiddleLeft};
        readonly TextBox notices=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White,AccessibleName="第三方许可"};
        readonly PictureBox badge=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
        Page page;
        int dpi=96;
        bool ready,arranging;
        int Px(int n){return (int)Math.Round(n*dpi/96.0);}
        sealed class Sheet:Panel { public Sheet(){DoubleBuffered=true;} }
        readonly Panel viewport=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
        readonly Sheet sheet=new Sheet();
        readonly List<Control> shown=new List<Control>();
        readonly StatusTile brand=new StatusTile(StatusTile.Kind.Brand), mobile=new StatusTile(StatusTile.Kind.Phone);
        readonly StatusTile[] cards={new StatusTile(StatusTile.Kind.Chat),new StatusTile(StatusTile.Kind.Cherry)};
        readonly PanelButton pause=new PanelButton("暂停监控",Mark.Pause),phone=new PanelButton("连接手机",Mark.Next,true),
            settingsButton=new PanelButton("设置",Mark.Settings,false,true),history=new PanelButton("活动记录",Mark.History,false,true),
            back=new PanelButton("返回",Mark.Back),test=new PanelButton("测试本机提醒");
        readonly Label title=new Label{TextAlign=ContentAlignment.MiddleCenter},
            footer=new Label{TextAlign=ContentAlignment.MiddleRight,ForeColor=Paper.Muted},
            presence=new Label(),diagnosis=new Label(),historyNote=new Label{Text="仅保留最近 100 条，退出后清空。恢复空闲不代表任务成功。"};
        readonly string[] samples={"尚未采样","尚未采样"};
        readonly Label ruleTitle=new Label{Text="手机推送"},shortTitle=new Label{Text="任务结束提醒"},
            awayLabel=new Label{Text="键鼠空闲多久算离开（秒）"},
            rulesNote=new Label{Text="设置自动保存在本机。授权和提问不合并、不过滤。"},testNote=new Label();
        readonly CheckBox any=new CheckBox{Text="在电脑前也推送到手机"},
            desktop=new CheckBox{Name="DesktopFinish",Text="在电脑前也弹出后台任务结束通知"},
            merge=new CheckBox{Text="合并 5 秒内的两条结束提醒"},
            repeat=new CheckBox{Text="仍需授权或回答时，再提醒一次"};
        readonly Label repeatLabel=new Label{Text="再次提醒间隔（分钟）"};
        readonly NumericUpDown away=new NumericUpDown{Minimum=5,Maximum=3600},
            limit=new NumericUpDown{Minimum=1,Maximum=3600},minutes=new NumericUpDown{Minimum=1,Maximum=60};
        Font ui,strong,small,large;
        static string Duration(long ms){
            var span=TimeSpan.FromMilliseconds(ms);
            return ((long)span.TotalHours).ToString("00")+":"+span.Minutes.ToString("00")+":"+span.Seconds.ToString("00");
        }
        void RefreshHome(){
            int workers=0,requests=0,unreadable=0;bool question=false,needsRestore=false,unconfirmed=false;
            for(int i=0;i<rounds.Length;i++){
                var r=rounds[i];var state=r.State;
                string label=!preferencesUI.Enabled[i]?"已断开":suspended?"电脑休眠":paused?"已暂停":Names[(int)state];Color color=Paper.Muted;
                bool active=state==Signal.Busy || state==Signal.Waiting || state==Signal.Ending || state==Signal.Recovering;
                if(EnabledSource(i))switch(state){
                    case Signal.Waiting:
                        requests++;question=r.Request==Prompt.Question;
                        label=question?"等你回答":"等你授权";color=Paper.Amber;break;
                    case Signal.Busy:workers++;color=Paper.Teal;break;
                    case Signal.Recovering:case Signal.Ending:
                        if(r.HasRequest){requests++;unconfirmed=true;label="仍待核实";}
                        else label=state==Signal.Recovering?"信号中断，重试中":"正在确认结束";
                        color=Paper.Amber;break;
                    case Signal.Offline:label="未找到窗口";unreadable++;break;
                    case Signal.Unknown:
                        unreadable++;label="正在识别";
                        if(r.NeedsRestore){needsRestore=true;label="最小化，暂无信号";color=Paper.Amber;}
                        break;
                }
                bool timed=!paused && (active || r.Elapsed>0);
                string caption=timed?(active?"本轮用时":"上轮用时"):!paused && r.NeedsRestore?"请还原窗口":"";
                cards[i].Present(Apps[i],label,color,timed?Duration(r.Elapsed):"--:--:--",caption);
            }
            string summary=paused || suspended?MonitorState:unconfirmed?requests+" 项待处理，核实中":requests>1?"2 项待处理":requests==1?(question?"有问题等你回答":"有操作等你授权"):
                workers==2?"两个 AI 都在工作":workers==1?"一个 AI 正在工作":
                rounds[0].State==Signal.Ending || rounds[1].State==Signal.Ending?"正在确认结束":
                rounds[0].State==Signal.Recovering || rounds[1].State==Signal.Recovering?"正在重新检测":
                needsRestore?"请还原 AI 窗口":unreadable==2?"等待识别 AI 窗口":"暂时没有新任务";
            bool parallel;
            brand.Present("PawPing",summary,requests>0?Paper.Amber:Paper.Muted,"","",PetMotion.Resolve(rounds,paused,out parallel));
            footer.Text=paused || suspended?MonitorState:"只读监控";
            pause.Symbol=paused?Mark.Resume:Mark.Pause;
        }
        void EnableRules(){
            away.Enabled=awayLabel.Enabled=desktop.Enabled=!any.Checked;
            limit.Enabled=muteShort.Checked;
            minutes.Enabled=repeatLabel.Enabled=repeat.Checked;
        }
        bool bindingRules;
        void BindRules(){
            bindingRules=true;
            try{
                away.Value=awayLimit;limit.Value=minTime;minutes.Value=rules.RepeatMinutes;
                any.Checked=always;muteShort.Checked=rules.FilterShort;merge.Checked=rules.Merge;repeat.Checked=rules.Repeat;desktop.Checked=rules.Desktop;
                EnableRules();
            }finally{bindingRules=false;}
        }
        void ChangeRules(object sender,EventArgs args){
            if(bindingRules)return;
            // Don't cancel deliveries or flush a merge until the whole edit is durable.
            var next=new ReminderSettings{Desktop=desktop.Checked,Always=any.Checked,FilterShort=muteShort.Checked,
                Merge=merge.Checked,Repeat=repeat.Checked,AwaySeconds=(int)away.Value,
                MinimumSeconds=(int)limit.Value,RepeatMinutes=(int)minutes.Value};
            if(reminderFile!=null){
                try{next.Save(reminderFile);}
                catch(Exception ex){
                    BindRules();
                    rulesNote.Text="保存失败，已恢复原设置。请检查本机目录权限。";rulesNote.ForeColor=Paper.Amber;
                    Log("提醒设置未保存 · "+ex.GetType().Name);return;
                }
                rulesNote.Text="设置已保存到本机。授权和提问不合并、不过滤。";rulesNote.ForeColor=Paper.Muted;
            }
            rules.Desktop=next.Desktop;rules.Always=next.Always;rules.FilterShort=next.FilterShort;
            rules.Merge=next.Merge;rules.Repeat=next.Repeat;rules.AwaySeconds=next.AwaySeconds;
            rules.MinimumSeconds=next.MinimumSeconds;rules.RepeatMinutes=next.RepeatMinutes;
            EnableRules();
            if(sender==any || sender==away || sender==desktop || sender==muteShort || sender==limit)ClearCompletions();
            if(sender==any || sender==away)foreach(var t in rounds)t.CancelQueued();
            if(sender==repeat || sender==minutes)foreach(var t in rounds)t.CancelRepeat();
            if(sender==merge && !rules.Merge)FlushCompletions(Sensor.LastActivity(),clock.ElapsedMilliseconds);
        }
        void Setup(){
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            badge.Image=Icon.ToBitmap();notices.Text=Notices();
            about.Click+=delegate{Navigate(Page.About);};
            Text="PawPing  ·  桌面伙伴  "+VersionName;AutoScaleMode=AutoScaleMode.None;
            BackColor=Paper.Cream;ForeColor=Paper.Ink;DoubleBuffered=true;
            StartPosition=FormStartPosition.Manual;Location=Screen.FromPoint(Cursor.Position).WorkingArea.Location;
            Controls.Add(viewport);viewport.Controls.Add(sheet);
            sheet.Paint+=delegate(object sender,PaintEventArgs e){
                int w=(int)Math.Round(sheet.Width*96.0/dpi),pad=w<460?14:24;
                if(page==Page.Settings){
                    Paper.Box(e.Graphics,new Rectangle(Px(pad),Px(62),sheet.Width-2*Px(pad),Px(157)),Px(14),Color.White,Paper.Line);
                    Paper.Box(e.Graphics,new Rectangle(Px(pad),Px(227),sheet.Width-2*Px(pad),Px(136)),Px(14),Color.White,Paper.Line);
                }else if(page==Page.Phone && stage==PhoneStage.Start){
                    Paper.Box(e.Graphics,new Rectangle(Px(pad),Px(68),sheet.Width-2*Px(pad),Px(205)),Px(14),Color.White,Paper.Line);
                    Paper.Box(e.Graphics,new Rectangle(Px(pad),Px(284),sheet.Width-2*Px(pad),Px(107)),Px(14),Paper.Mint,Color.Transparent);
                }
            };
            foreach(var c in new Control[]{ruleTitle,shortTitle,any,awayLabel,repeatLabel,muteShort,merge,repeat,desktop})c.BackColor=Color.White;
            phone.BackColor=Paper.Mint;
            pause.Name="PauseButton";test.Name="TestButton";phone.Name="PhoneButton";
            settingsButton.Name="SettingsButton";history.Name="HistoryButton";back.Name="BackButton";
            cards[0].Name="ChatStatus";cards[1].Name="CherryStatus";mobile.Name="MobileStatus";
            phone.Click+=delegate{Navigate(Page.Phone);};settingsButton.Click+=delegate{if(pet==null)Navigate(Page.Settings);else ShowSettings(0);};
            history.Click+=delegate{Navigate(Page.History);};back.Click+=delegate{Navigate(Page.Home);};
            events.IntegralHeight=false;events.HorizontalScrollbar=true;events.BorderStyle=BorderStyle.FixedSingle;
            events.ForeColor=Paper.Ink;events.AccessibleName="活动记录";
            muteShort.Text="过滤短任务（最短秒数）";
            away.Name="AwaySeconds";limit.Name="ShortSeconds";any.Name="AlwaysSend";muteShort.Name="FilterShort";
            minutes.Name="RepeatMinutes";repeat.Name="RepeatOnce";merge.Name="MergeFinishes";
            away.AccessibleName=awayLabel.Text;limit.AccessibleName="最短任务时长（秒）";minutes.AccessibleName=repeatLabel.Text;
            BindRules();
            foreach(var box in new[]{any,muteShort,merge,repeat,desktop})box.CheckedChanged+=ChangeRules;
            foreach(var number in new[]{away,limit,minutes})number.ValueChanged+=ChangeRules;
            testNote.Text="由 Windows 决定如何展示";
            SetupPhone();RefreshHome();
            mobile.Controls.Add(phone);
            sheet.Controls.AddRange(new Control[]{brand,pause,cards[0],cards[1],mobile,settingsButton,history,footer,about,badge,appName,aboutNote,credits,notices,back,title,
                events,diagnosis,presence,historyNote,ruleTitle,shortTitle,awayLabel,repeatLabel,away,limit,any,muteShort,merge,repeat,desktop,minutes,rulesNote,test,testNote,
                ips,remember,stepTitle,stepHelp,pairHint,linkStatus,qr,toggle,retry,send});
            foreach(Control c in sheet.Controls)c.Visible=false;
            ClientSizeChanged+=delegate {Arrange();};
            VisibleChanged+=delegate{if(!Visible && page!=Page.Home && !Disposing && !exiting)Navigate(Page.Home);};
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys){
            if(keys==Keys.Escape && page!=Page.Home && !ips.DroppedDown){Navigate(Page.Home);return true;}
            return base.ProcessCmdKey(ref msg,keys);
        }
        void Navigate(Page next){
            if(page==Page.Phone && next!=page)ClearQr();
            var previous=page;page=next;viewport.AutoScrollPosition=Point.Empty;
            if(page==Page.Phone){if(settingsView!=null && !settingsView.IsDisposed)settingsView.ConcealCode();OpenPhone();}
            if(page==Page.Home){RefreshHome();RefreshPhone();}
            Arrange();
            if(Visible){
                Control focus=page!=Page.Home?back:previous==Page.Phone?phone:previous==Page.History?history:previous==Page.About?about:settingsButton;
                focus.Select();
            }
        }
        // Sizes are in logical pixels. A very short work area scrolls rather than hiding an action.
        void Put(Control c,int x,int y,int w,int h){
            c.SetBounds(Px(x),Px(y),Px(x+w)-Px(x),Px(y+h)-Px(y));
            c.TabIndex=shown.Count;shown.Add(c);
        }
        void Arrange(){
            if(!ready || arranging || WindowState==FormWindowState.Minimized || IsDisposed)return;
            arranging=true;viewport.SuspendLayout();sheet.SuspendLayout();
            try{
                int desired=page==Page.Home?394:page==Page.Phone?462:page==Page.Settings?468:375;
                int pixels=ClientSize.Width-(Px(desired)>ClientSize.Height?SystemInformation.VerticalScrollBarWidth:0);
                int w=Math.Max(354,Math.Min(710,(int)(pixels*96.0/dpi)));
                int h=Math.Max(desired,Math.Min(page==Page.History?1000:534,(int)(ClientSize.Height*96.0/dpi)));
                int pad=w<460?14:24,inner=w-pad*2;
                sheet.SetBounds(Math.Max(0,(pixels-Px(w))/2)+viewport.AutoScrollPosition.X,Math.Max(0,(ClientSize.Height-Px(h))/2)+viewport.AutoScrollPosition.Y,Px(w),Px(h));
                shown.Clear();
                if(page==Page.Home){
                    bool compact=inner<408;int action=compact?96:112;
                    int head=82+(h-394)/5,row=(h-head-98)/3,top=head+4;
                    Put(brand,pad,4,inner-action-6,head-4);
                    Put(pause,w-pad-action,(head-36)/2+2,action,38);
                    Put(cards[0],pad,top,inner,row);Put(cards[1],pad,top+row+10,inner,row);
                    int y=top+2*row+23;
                    Put(mobile,pad,y,inner,row+4);
                    phone.SetBounds(mobile.Width-Px((compact?12:18)+action),(mobile.Height-Px(38))/2,Px(action),Px(38));
                    Put(settingsButton,pad-5,h-55,110,38);Put(history,pad+108,h-55,110,38);Put(about,w-pad-62,h-55,62,38);
                    if(inner>=390)Put(footer,w-pad-160,h-55,94,38);
                }else{
                    title.Text=page==Page.Settings?"提醒设置":page==Page.History?"活动记录":page==Page.About?"关于":"连接手机";
                    Put(back,pad,16,82,36);Put(title,pad+86,14,inner-172,40);
                    if(page==Page.Settings){
                        int left=pad+16,bw=inner-32;
                        Put(ruleTitle,left,68,bw,24);Put(any,left,92,bw,26);
                        Put(awayLabel,left,119,bw-94,28);Put(away,w-left-84,120,84,28);
                        Put(repeat,left,151,bw,26);
                        Put(repeatLabel,left,178,bw-94,28);Put(minutes,w-left-84,179,84,28);
                        Put(shortTitle,left,234,bw,24);Put(desktop,left,259,bw,26);
                        Put(muteShort,left,287,bw-94,28);Put(limit,w-left-84,288,84,28);
                        Put(merge,left,321,bw,28);
                        Put(rulesNote,pad,365,inner,36);Put(test,pad,h-62,124,40);Put(testNote,pad+138,h-66,inner-138,48);
                    }else if(page==Page.History){
                        Put(presence,pad,68,inner,28);Put(diagnosis,pad,99,inner,52);
                        Put(events,pad,158,inner,h-222);Put(historyNote,pad,h-58,inner,48);
                    }else if(page==Page.About){
                        Put(badge,(w-64)/2,65,64,64);Put(appName,pad,132,inner,32);
                        Put(aboutNote,pad,165,inner,66);Put(credits,pad,234,inner,28);
                        Put(notices,pad,265,inner,h-285);
                    }else ArrangePhone(w,h,pad,inner);
                }
                foreach(Control c in sheet.Controls)c.Visible=shown.Contains(c);
                sheet.Invalidate();
            }finally{sheet.ResumeLayout(false);viewport.ResumeLayout(true);arranging=false;}
        }
        public static int LayoutTests(){
            int count=0;
            using(var f=new Probe(false)){
                f.tray.Visible=false;
                foreach(int d in new[]{96,120,144,168,192,216,240})foreach(int width in new[]{375,660}){
                    f.Fit(d,new Rectangle(0,0,3840,2160),Rectangle.Empty);
                    f.ClientSize=new Size(f.Px(width),f.Px(width==375?400:500));
                    foreach(Page view in Enum.GetValues(typeof(Page))){
                        f.page=view;
                        foreach(PhoneStage phase in Enum.GetValues(typeof(PhoneStage))){
                            if(view==Page.Phone)f.ShowPhone(phase,6);
                            f.Arrange();
                            foreach(Control a in f.shown){
                                if(!f.sheet.ClientRectangle.Contains(a.Bounds) || a.Width<=0 || a.Height<=0)throw new Exception("clipping "+view+" "+a.Name+" "+d);
                                if(a is PanelButton && TextRenderer.MeasureText(a.Text,a.Font,Size.Empty,TextFormatFlags.NoPadding).Width+
                                    (((PanelButton)a).Symbol==Mark.None?0:f.Px(22))>a.Width)throw new Exception("button width "+a.Name+" "+d);
                                if(a==f.mobile && !a.ClientRectangle.Contains(f.phone.Bounds))throw new Exception("phone action clipping");
                                foreach(Control b in f.shown)if(b!=a && a.Bounds.IntersectsWith(b.Bounds))
                                    throw new Exception("overlap "+view+" "+a.Name+" / "+b.Name+" "+d);
                            }
                            count++;if(view!=Page.Phone)break;
                        }
                    }
                }
                f.tray.Dispose();
            }
            return count;
        }
        void SetPanelFonts(int d){
            // WinForms may retain the old reference when assigned an equal Font.
            // On a same-DPI refit that reference must remain usable for the next paint.
            if(ui!=null && dpi==d)return;
            dpi=d;
            var old=new[]{ui,strong,small,large};
            Font=ui=new Font("Microsoft YaHei UI",14f*dpi/96,GraphicsUnit.Pixel);
            strong=new Font(ui,FontStyle.Bold);small=new Font(ui.FontFamily,13f*dpi/96,GraphicsUnit.Pixel);
            large=new Font(ui.FontFamily,19f*dpi/96,FontStyle.Bold,GraphicsUnit.Pixel);
            title.Font=large;appName.Font=credits.Font=strong;notices.Font=aboutNote.Font=small;ruleTitle.Font=shortTitle.Font=stepTitle.Font=strong;
            foreach(var c in new[]{rulesNote,historyNote,diagnosis,footer,testNote,linkStatus,stepHelp,pairHint}){c.Font=small;c.ForeColor=Paper.Muted;}
            foreach(var c in new[]{rulesNote,historyNote,footer,testNote,awayLabel,repeatLabel,ruleTitle,shortTitle,presence,diagnosis,stepTitle,stepHelp,pairHint,linkStatus})c.TextAlign=ContentAlignment.MiddleLeft;
            footer.TextAlign=ContentAlignment.MiddleRight;events.Font=small;
            foreach(var font in old)if(font!=null)font.Dispose();
        }
        void Fit(int d,Rectangle area,Rectangle proposed){
            ready=false;SetPanelFonts(d);
            MinimumSize=Size.Empty;
            Size min=SizeFromClientSize(new Size(Px(375),Px(400)));
            MinimumSize=new Size(Math.Min(area.Width,min.Width),Math.Min(area.Height,min.Height));
            Size desired=proposed.IsEmpty?SizeFromClientSize(new Size(Px(532),Px(470))):proposed.Size;
            int w=Math.Min(area.Width,Math.Max(MinimumSize.Width,desired.Width)),h=Math.Min(area.Height,Math.Max(MinimumSize.Height,desired.Height));
            int x=proposed.IsEmpty?area.Left+(area.Width-w)/2:proposed.Left;
            int y=proposed.IsEmpty?area.Top+(area.Height-h)/2:proposed.Top;
            if(WindowState==FormWindowState.Normal)Bounds=new Rectangle(Math.Max(area.Left,Math.Min(x,area.Right-w)),Math.Max(area.Top,Math.Min(y,area.Bottom-h)),w,h);
            ready=true;Arrange();
        }
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed){
                mergeTimer.Dispose();networkTimer.Dispose();ClearQr();
                if(badge.Image!=null)badge.Image.Dispose();if(Icon!=null)Icon.Dispose();
                foreach(var font in new[]{ui,strong,small,large})if(font!=null)font.Dispose();
            }
            base.Dispose(disposing);
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int L,T,R,B;}
        [DllImport("user32.dll")]static extern int GetDpiForWindow(IntPtr h);
        protected override void OnLoad(EventArgs e){
            base.OnLoad(e);
            int d;try{d=GetDpiForWindow(Handle);}catch(EntryPointNotFoundException){using(var g=CreateGraphics())d=(int)g.DpiX;}
            Fit(d,Screen.FromHandle(Handle).WorkingArea,Rectangle.Empty);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x0312 && m.WParam.ToInt32()==PetKey && shortcutActive && pet!=null && !pet.IsDisposed && !exiting){
                pet.ContextMenuStrip.Items[1].PerformClick();m.Result=IntPtr.Zero;return;
            }
            if(m.Msg==0x0218 && ready){ // WM_POWERBROADCAST: suspend, automatic or manual resume
                int reason=m.WParam.ToInt32();
                if(reason==4 || reason==18 || (reason==7 && suspended))PowerChanged(reason==4);
            }
            if(m.Msg==0x02E0 && ready){
                var r=(NativeRect)Marshal.PtrToStructure(m.LParam,typeof(NativeRect));
                var next=Rectangle.FromLTRB(r.L,r.T,r.R,r.B);
                Fit((int)(m.WParam.ToInt64()&65535),Screen.FromRectangle(next).WorkingArea,next);
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
            if(m.Msg==0x007E && ready && WindowState==FormWindowState.Normal)Fit(dpi,Screen.FromHandle(Handle).WorkingArea,Bounds);
        }
    }
}
