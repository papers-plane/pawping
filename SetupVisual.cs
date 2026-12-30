// Build separately from the desktop program. No elevation, registry entries, or automatic startup.
using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
[assembly:AssemblyTitle("PawPing · 小猫值班安装程序")]
[assembly:AssemblyFileVersion("0.14.0.4")]
[assembly:AssemblyVersion("0.14.0.4")]
class SetupVisual {
    const string App="PawPing-0.14.0-visual.4.exe";
    static readonly string[] Payload={App,"WINDOWS.txt","THIRD-PARTY-NOTICES.txt"};
    static void Install(string target){
        target=Path.GetFullPath(target);
        if(Directory.Exists(target) || File.Exists(target))throw new IOException("目标位置已存在，请选择新文件夹。不会覆盖旧版。");
        var parent=Path.GetDirectoryName(target);Directory.CreateDirectory(parent);
        string staging=Path.Combine(parent,"PawPing-setup-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try{
            foreach(string file in Payload)using(var stream=typeof(SetupVisual).Assembly.GetManifestResourceStream(file))
                using(var output=new FileStream(Path.Combine(staging,file),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    if(stream==null)throw new IOException("安装资源缺失。");stream.CopyTo(output);
                }
            if(AssemblyName.GetAssemblyName(Path.Combine(staging,App)).Version!=typeof(SetupVisual).Assembly.GetName().Version)throw new IOException("安装文件版本不一致。");
            Directory.Move(staging,target);
        }finally{
            if(Directory.Exists(staging)){
                foreach(var f in Payload)File.Delete(Path.Combine(staging,f));
                Directory.Delete(staging);
            }
        }
    }
    [STAThread] static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var f=new Form{Text="小猫值班   /   Windows 安装",FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterScreen,BackColor=Color.FromArgb(247,251,250),Font=new Font("Microsoft YaHei UI",10),AutoScaleMode=AutoScaleMode.None,Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)}){
            float scale;using(var g=f.CreateGraphics())scale=g.DpiX/96f;
            f.ClientSize=new Size(540,277);
            var title=new Label{Text="安装小猫值班",Left=24,Top=23,Width=470,Height=41,ForeColor=Color.FromArgb(25,67,61),Font=new Font(f.Font.FontFamily,17,FontStyle.Bold)};
            var note=new Label{Text="0.14.0-visual.4   ·   R3.1 稳定性试用版   ·   Windows x64",Left=26,Top=70,Width=493,Height=28};
            var location=new TextBox{Text=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","PawPing-0.14.0-visual.4"),Left=27,Top=114,Width=411,ReadOnly=true};
            var change=new Button{Text="更改",Left=446,Top=111,Width=68,Height=31};
            var help=new Label{Text="单独安装，不覆盖已有文件，不修改配对或开机启动。",Left=26,Top=155,Width=490,Height=42};
            var go=new Button{Text="安装",Left=385,Top=209,Width=129,Height=43,BackColor=Color.FromArgb(20,124,114),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
            var cancel=new Button{Text="取消",Left=268,Top=209,Width=102,Height=43};
            f.Controls.AddRange(new Control[]{title,note,location,change,help,go,cancel});
            f.Scale(new SizeF(scale,scale));cancel.Click+=delegate{f.Close();};
            change.Click+=delegate{using(var select=new FolderBrowserDialog{Description="选择存放安装目录的上级文件夹"})if(select.ShowDialog(f)==DialogResult.OK)location.Text=Path.Combine(select.SelectedPath,"PawPing-0.14.0-visual.4");};
            bool installed=false;
            go.Click+=delegate{
                try{
                    if(installed){System.Diagnostics.Process.Start(Path.Combine(location.Text,App));f.Close();return;}
                    Install(location.Text);installed=true;change.Enabled=false;go.Text="打开小猫";cancel.Text="关闭";title.Text="安装完成";help.Text="请先退出已运行的旧版，再打开小猫。";
                }catch(Exception e){MessageBox.Show(f,e.Message,"小猫值班",MessageBoxButtons.OK,MessageBoxIcon.Information);}
            };
            Application.Run(f);
        }
    }
}
