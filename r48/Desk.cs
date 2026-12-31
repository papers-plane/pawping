using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Reflection;
using EventHandle=System.Threading.EventWaitHandle;
[assembly:AssemblyTitle("PawPeek 4.8 Trial")]
[assembly:AssemblyVersion("4.8.0.0")]
namespace PawPing {
    sealed class Desk : Form {
        readonly Board board;
        readonly Mobile phone;
        readonly string root,dir,gate;
        readonly Timer pulse=new Timer{Interval=750};
        readonly FlowLayoutPanel stack=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(20,13,0,0)};
        readonly ListView list=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false,Width=810,Height=216,BorderStyle=BorderStyle.FixedSingle,HeaderStyle=ColumnHeaderStyle.Nonclickable};
        readonly Label summary=new Label(),cx=new Label(),ch=new Label(),ph=new Label();
        readonly CheckBox mute=new CheckBox{Text="静音",Checked=true,AutoSize=true,Margin=new Padding(12,9,0,0)};
        readonly Companion cat;
        readonly NotifyIcon tray;
        readonly string home=AppDomain.CurrentDomain.BaseDirectory;
        Process watcher,admin;
        string epoch,problem="未连接",previous="",priorAlerts="";
        int ignored;
        DateTime cherryAt,codexAt;
        bool exit,resumeCherry,resumeCodex;
        EventHandle live;
        [STAThread] static void Main(){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
                if(new AssemblyName(e.Name).Name!="QRCoder")return null;
                using(var s=typeof(Desk).Assembly.GetManifestResourceStream("QRCoder.dll"))using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}
            };
            bool first;
            using(var only=new System.Threading.Mutex(true,@"Local\PawPeek-R48-Trial",out first)){
                if(!first){MessageBox.Show("试用版已在运行，请单击小猫或托盘图标。");return;}
                try{using(var desk=new Desk(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PawPeek48")))Application.Run(desk);}
                catch(Exception ex){MessageBox.Show("试用版未能运行："+ex.GetType().Name);}
            }
        }
        internal Desk(string path){
            root=path;dir=Path.Combine(root,"codex");gate=Path.Combine(dir,"enabled");Directory.CreateDirectory(dir);
            string machine=Path.Combine(root,"installation.id");if(!File.Exists(machine))File.WriteAllText(machine,Guid.NewGuid().ToString("N"));
            board=new Board(Guid.ParseExact(File.ReadAllText(machine),"N").ToString("N"));phone=new Mobile(root);
            Text="PawPeek    /    R4.8  ·  本机试用";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);StartPosition=FormStartPosition.CenterScreen;
            SuspendLayout();AutoScaleMode=AutoScaleMode.None;
            Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel);BackColor=Color.FromArgb(245,248,247);ForeColor=Color.FromArgb(35,59,60);ClientSize=new Size(870,695);Controls.Add(stack);
            summary.Font=new Font(Font.FontFamily,22,FontStyle.Bold,GraphicsUnit.Pixel);Line(summary,43);
            Line(new Label{Text="仅看可验证范围  ·  点击小猫查看列表，× 只收起列表。短码仅在本机使用，不能在原客户端搜索。"},26);
            var top=Bar();Add(top,"暂停全部",Pause);Add(top,"恢复已暂停来源",Resume);Add(top,"记录人工对照",Sample);Add(top,"收起列表",Hide);Add(top,"完全退出",Quit);top.Controls.Add(mute);
            list.Columns.Add("来源",90);list.Columns.Add("会话 / 轮次",182);list.Columns.Add("最近证据（非完整状态）",380);list.Columns.Add("本机观测时间",140);stack.Controls.Add(list);
            Line(cx,31);var a=Bar();Add(a,"接收 Codex 新事件",StartCodex);Add(a,"暂停",delegate{resumeCodex|=epoch!=null;StopCodex();});Add(a,"断开",delegate{resumeCodex=false;StopCodex();board.Codex.Clear();});Add(a,"查看本机配置片段",PreviewHook);Add(a,"接入与撤权说明",delegate{Open("Codex接入.txt");});
            Line(ch,31);var b=Bar();Add(b,"配对 Cherry",Pair);Add(b,"连接 / 重试",StartCherry);Add(b,"暂停",delegate{resumeCherry|=watcher!=null;StopCherry();});Add(b,"断开",delegate{resumeCherry=false;StopCherry();board.Cherry.Clear();});Add(b,"忘记本机凭据",Forget);Add(b,"权限与撤权",delegate{Open("Cherry接入.txt");});
            Line(ph,31);var c=Bar();Add(c,"手机配对 / 恢复",delegate{phone.Connect(this);});Add(c,"再次提醒已核实项",delegate{Tick();phone.Sync(board,true);});Add(c,"停止监听",phone.Dispose);Add(c,"删除试用配对",delegate{if(Confirm("删除本机试用配对及撤销队列？已发卡片须在手机清理。"))phone.Forget();});
            Line(new Label{Text="仅局域网 · 无快捷回复  |  请在原客户端核对并处理；停止采集不表示已回答，也不会清除旧通知。"},32);
            var menu=new ContextMenuStrip();menu.Items.Add("查看已观察到的任务",null,delegate{Reveal();});menu.Items.Add("暂停全部",null,delegate{Guard(Pause);});menu.Items.Add("恢复来源",null,delegate{Guard(Resume);});menu.Items.Add("静音 / 取消静音",null,delegate{mute.Checked=!mute.Checked;});menu.Items.Add("完全退出",null,delegate{Quit();});
            string prefs=Path.Combine(root,"cat.ini");var settings=DesktopSettings.Load(prefs);
            cat=new Companion(Reveal,Hide,menu,settings,delegate{Guard(delegate{settings.Save(prefs);});}){TapForList=true};cat.QuickMenu=delegate{menu.Show(Cursor.Position);};
            tray=new NotifyIcon{Icon=Icon,Text="PawPeek R4.8 · 试用",ContextMenuStrip=menu};tray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)Reveal();};
            Shown+=delegate{tray.Visible=true;cat.RestorePosition(Screen.FromControl(this),96);cat.Show();pulse.Start();};
            pulse.Tick+=delegate{Tick();};
            float factor;using(var g=CreateGraphics())factor=Math.Max(1,g.DpiX/96f);
            var area=Screen.FromControl(this).WorkingArea;
            factor=Math.Max(1,Math.Min(factor,Math.Min((area.Width-50)/870f,(area.Height-100)/695f)));
            if(factor>1){
                Scale(new SizeF(factor,factor));Font=new Font(Font.FontFamily,13*factor,GraphicsUnit.Pixel);summary.Font=new Font(Font.FontFamily,22*factor,FontStyle.Bold,GraphicsUnit.Pixel);
                int i=0;foreach(ColumnHeader col in list.Columns)col.Width=(int)(new[]{90,182,380,140}[i++]*factor);
            }
            ResumeLayout(true);Render();
        }
        void Line(Label l,int height){l.Width=812;l.Height=height;l.TextAlign=ContentAlignment.MiddleLeft;stack.Controls.Add(l);}
        FlowLayoutPanel Bar(){var bar=new FlowLayoutPanel{Width=814,Height=43,WrapContents=false,Margin=Padding.Empty};stack.Controls.Add(bar);return bar;}
        void Add(FlowLayoutPanel p,string text,Action action){var button=new Button{Text=text,AutoSize=true,Height=34,FlatStyle=FlatStyle.Flat,BackColor=Color.White,Padding=new Padding(5,1,5,1)};button.FlatAppearance.BorderColor=Color.FromArgb(192,213,208);button.Click+=delegate{Guard(action);Render();};p.Controls.Add(button);}
        bool Confirm(string text){return MessageBox.Show(this,text,"PawPeek · 确认范围",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)==DialogResult.OK;}
        void Guard(Action f){try{f();}catch(Exception e){MessageBox.Show(this,"操作未完成："+e.GetType().Name);}}
        void Open(string name){Process.Start(Path.Combine(home,name));}
        void PreviewHook(){
            string path=Path.Combine(home,"CodexHook.exe").Replace('\\','/');
            if(!File.Exists(path)||!Regex.IsMatch(path,@"\A[A-Za-z]:/[A-Za-z0-9_/-]+/CodexHook\.exe\z")){
                MessageBox.Show(this,"请解压到本人可写、无空格或特殊字符的固定英文目录。未生成片段。");return;
            }
            using(var f=new Form{Text="仅预览 · 请先备份并手动合并，不覆盖原配置",ClientSize=new Size(760,540),StartPosition=FormStartPosition.CenterParent}){
                var code=File.ReadAllText(Path.Combine(home,"hooks.example.json")).Replace("C:/PawPeek48/CodexHook.exe",path);
                f.Controls.Add(new TextBox{Multiline=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Both,ReadOnly=true,WordWrap=false,Text=code.Replace("\r\n","\n").Replace("\n","\r\n")});f.ShowDialog(this);
            }
        }
        void Reveal(){Tick();Show();WindowState=FormWindowState.Normal;Activate();}
        void Pause(){resumeCherry|=watcher!=null;resumeCodex|=epoch!=null;StopCherry();StopCodex();phone.Dispose();}
        void Resume(){if(resumeCodex)StartCodex();if(resumeCherry)StartCherry();}
        void StartCodex(){
            if(epoch!=null)return;
            string next=Guid.NewGuid().ToString("N");var handle=new EventHandle(true,System.Threading.EventResetMode.ManualReset,@"Local\PawPeek48-"+next);
            try{File.WriteAllText(gate,next,Encoding.ASCII);}catch{handle.Dispose();throw;}
            live=handle;epoch=next;resumeCodex=false;board.Codex.Clear();ignored=0;codexAt=default(DateTime);
        }
        void StopCodex(){
            if(epoch==null)return;live.Reset();live.Dispose();live=null;epoch=null;
            foreach(var t in board.Codex.Values)t.Live=false;
            try{File.Delete(gate);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Drain(){
            if(epoch==null)return;
            foreach(string f in Directory.EnumerateFiles(dir,"*.json").Take(256)){
                Guid id;if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(f),"N",out id))continue;
                try{
                    if(new FileInfo(f).Length>2048)throw new InvalidDataException();
                    var e=Board.Json.Deserialize<HookEvent>(File.ReadAllText(f));
                    if(board.Event(e,epoch,DateTime.UtcNow))codexAt=DateTime.UtcNow;else ignored++;
                }catch(IOException){continue;}catch{ignored++;}
                File.Delete(f);
            }
        }
        void Pair(){if(Confirm("原版远程访问要求网关对局域网监听；Agent 授权可能含发送及处理交互能力。此适配器只查 attention 和 catalog。请先审阅说明，手动开启原版功能；不接受请取消。"))Launch("--pair");}
        void Forget(){if(Confirm("仅删除本适配器本机凭据。请另在原版 Cherry 设备管理撤销此设备。")){resumeCherry=false;board.Cherry.Clear();Launch("--forget");}}
        void StartCherry(){Launch("--watch");resumeCherry=false;}
        void StopCherry(){
            var p=watcher;watcher=null;board.Lost();phone.Cancel();problem="已断开";
            if(p!=null){try{p.StandardInput.Close();if(!p.WaitForExit(350))p.Kill();}catch(InvalidOperationException){}finally{p.Dispose();}}
        }
        void Post(Action f){try{BeginInvoke(f);}catch(InvalidOperationException){}}
        void Launch(string op){
            if(admin!=null)throw new InvalidOperationException();StopCherry();
            string cwd=Path.Combine(home,"cherry");bool watch=op=="--watch";
            var info=new ProcessStartInfo(Path.Combine(cwd,"node.exe"),"monitor.mjs "+op){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,RedirectStandardInput=true,RedirectStandardError=true};
            info.EnvironmentVariables.Remove("NODE_OPTIONS");info.EnvironmentVariables.Remove("NODE_PATH");
            var p=new Process{StartInfo=info};
            p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){string line=e.Data;Post(delegate{
                if(exit || (p!=watcher && p!=admin))return;
                if(line==null){
                    if(p==admin){if(!p.WaitForExit(1500)){problem="操作未结束";return;}if(p.ExitCode==0)problem=op=="--pair"?"已配对，请点连接":"已忘记 · 请在原版撤权";else if(problem=="操作中")problem="未完成";admin=null;}
                    else {watcher=null;board.Lost();phone.Cancel();if(problem=="查询中"||problem=="已连接")problem="连接中断";}
                    p.Dispose();Render();return;
                }
                try{
                    var s=Board.Json.Deserialize<Snapshot>(line);
                    if(s.error!=null){problem=Regex.IsMatch(s.error,@"\A[A-Za-z0-9_.-]{1,64}\z")?s.error:"查询失败";board.Lost();}
                    else if(watch){board.Replace(s,DateTime.UtcNow);cherryAt=DateTime.UtcNow;problem="已连接";}
                }catch{board.Lost();problem="快照校验失败";}
                Tick();
            });};
            p.Start();if(watch)watcher=p;else admin=p;problem=watch?"查询中":"操作中";p.BeginErrorReadLine();p.BeginOutputReadLine();
        }
        void Tick(){
            if(exit)return;
            if(board.Healthy && DateTime.UtcNow-cherryAt>TimeSpan.FromSeconds(35)){board.Lost();problem="快照过期";}
            try{Drain();phone.Sync(board,false);}catch{ph.Text="同步失败 · 请检查试用目录和手机连接";board.Lost();phone.Cancel();problem="同步失败";}
            Render();
        }
        static string Time(DateTime d){return d==default(DateTime)?"尚无":d.ToLocalTime().ToString("MM-dd HH:mm:ss");}
        void Render(){
            if(exit)return;
            var rows=board.Visible.ToArray();int n=rows.Where(t=>t.Live&&!t.Terminal).Select(t=>t.CodeForGroup).Distinct().Count(),w=rows.Where(t=>t.Waiting).Select(t=>t.CodeForGroup).Distinct().Count();
            summary.Text="已观察到 "+n+" 个任务  ·  "+w+" 个等你   /   非全量";
            cx.Text="Codex   /   "+(epoch==null?"未接收":"仅接入后事件 · 不覆盖普通提问")+"    最近核验 "+Time(codexAt)+"   已排除 "+ignored+" 条";
            ch.Text="Cherry   /   "+problem+"    最近快照 "+Time(cherryAt)+"    仅授权 Agent 主会话 · 不含本地审批";
            ph.Text="Android   /   "+phone.Message;
            string stamp=string.Join(";",rows.Select(x=>x.Key+x.Detail+x.Seen.Ticks));
            if(stamp!=previous){
                string selected=list.SelectedItems.Count==0?null:list.SelectedItems[0].Name;list.BeginUpdate();list.Items.Clear();
                foreach(var x in rows){var item=new ListViewItem(new[]{x.Source,"#"+x.Code+" / "+x.Key.Substring(0,6),x.Detail,Time(x.Seen)}){Name=x.Key,ForeColor=x.Waiting?Color.FromArgb(164,76,25):x.Live?ForeColor:Color.DimGray,ToolTipText=x.Detail};list.Items.Add(item);item.Selected=x.Key==selected;}
                list.ShowItemToolTips=true;list.EndUpdate();previous=stamp;
            }
            string alerts=string.Join(";",rows.Where(t=>t.Waiting).SelectMany(t=>t.requests.Select(a=>a.Owner)).OrderBy(v=>v));
            if(!mute.Checked && alerts.Split(';').Except(priorAlerts.Split(';')).Any(v=>v.Length>0))System.Media.SystemSounds.Asterisk.Play();priorAlerts=alerts;
            cat.UpdateView(rows.Select(x=>x.Pose()).ToArray(),epoch==null && watcher==null,false,phone.Online,summary.Text);
            cat.notice.Summary(n,w,alerts,Reveal);
        }
        void Sample(){
            using(var f=new Form{Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel),Text="人工对照 · 请按原版独立观察记录，不录正文",ClientSize=new Size(520,188),StartPosition=FormStartPosition.CenterParent}){
                var p=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(14)};f.Controls.Add(p);
                var boxes=new List<ComboBox>();
                foreach(var choices in new[]{"来源|Codex|Cherry","原版观察|等待回答|待授权|恢复|中断|失败|完成","小猫结果|归属正确|漏报|误报|重复|错归属","手机|未测|收卡|漏卡|正确撤销|误撤","比原生少切回|未计|0|1"}){
                    var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=152};box.Items.AddRange(choices.Split('|'));box.SelectedIndex=0;p.Controls.Add(box);boxes.Add(box);
                }
                var save=new Button{Text="仅保存本次选择到本机",Width=235,Height=34};p.Controls.Add(save);
                save.Click+=delegate{if(boxes.Take(3).Any(x=>x.SelectedIndex==0))return;Guard(delegate{File.AppendAllText(Path.Combine(root,"manual.tsv"),DateTime.UtcNow.ToString("o")+"\t"+string.Join("\t",boxes.Select(x=>x.Text))+"\r\n",Encoding.UTF8);f.Close();});};f.ShowDialog(this);
            }
        }
        #if TRIAL_TEST
        internal void CheckSources(){
            StartCodex();string id=epoch;
            using(var h=EventHandle.OpenExisting(@"Local\PawPeek48-"+id)){
                if(!h.WaitOne(0))throw new Exception("gate");
                Hide();if(!h.WaitOne(0))throw new Exception("hidden");Pause();if(h.WaitOne(0)||File.Exists(gate))throw new Exception("pause");
            }
            Resume();if(epoch==null||epoch==id)throw new Exception("epoch reuse");StopCodex();
            if(Environment.GetEnvironmentVariable("PAWPEEK_EMPTY_PROFILE_TEST")=="1" && Environment.GetEnvironmentVariable("LOCALAPPDATA")==root){
                StartCherry();var time=Stopwatch.StartNew();while(watcher!=null&&time.ElapsedMilliseconds<5000){Application.DoEvents();System.Threading.Thread.Sleep(30);}
                if(problem!="NOT_PAIRED" || watcher!=null || board.Healthy)throw new Exception("watch failure "+problem);
                Console.WriteLine("PASS bundled watcher NOT_PAIRED under empty profile");
            }
        }
        internal Board TestBoard {get{return board;}}
        internal void CapturePanel(string file){
            Render(); CreateControl();PerformLayout();stack.PerformLayout();
            using(var image=new Bitmap(Width,Height)){DrawToBitmap(image,new Rectangle(0,0,Width,Height));image.Save(file,System.Drawing.Imaging.ImageFormat.Png);}
        }
#endif
        void Quit(){exit=true;Close();}
        protected override void OnFormClosing(FormClosingEventArgs e){if(!exit&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}base.OnFormClosing(e);}
        protected override void Dispose(bool disposing){
            if(disposing && !IsDisposed){exit=true;pulse.Dispose();StopCodex();StopCherry();if(admin!=null){try{admin.Kill();}catch{}admin.Dispose();}phone.Dispose();tray.Dispose();cat.Dispose();}base.Dispose(disposing);
        }
    }
}
