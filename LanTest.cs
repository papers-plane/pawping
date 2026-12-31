using System;
using System.Reflection;
using System.Net;
using System.Threading;
using System.IO;
using System.Drawing;
class LanTest {
 static int Main(string[] args){
  var asm=Assembly.LoadFrom(args[0]);
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){if(!e.Name.StartsWith("QRCoder,"))return null;using(var s=asm.GetManifestResourceStream("QRCoder.dll"))using(var m=new MemoryStream()){s.CopyTo(m);return Assembly.Load(m.ToArray());}};
  var type=asm.GetType("PawPing.Lan");var ack=new ManualResetEvent(false);var ready=new ManualResetEvent(false);
  int expected=args.Length>2?2:1;
  Action<string> status=delegate(string msg){Console.Error.WriteLine(msg);if(msg=="手机已连接" && --expected==0)ready.Set();if(msg.StartsWith("手机已收到 · 临时配对"))ack.Set();};
  using(var lan=(IDisposable)Activator.CreateInstance(type,IPAddress.Parse(args[1]),status)){
    var val=type.GetField("Pair").GetValue(lan);
    using(var pic=(Bitmap)asm.GetType("PawPing.Probe").GetMethod("PairBitmap",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{val}))using(var s=Console.OpenStandardOutput())using(var m=new MemoryStream()){pic.Save(m,System.Drawing.Imaging.ImageFormat.Png);m.WriteTo(s);}
    if(!ready.WaitOne(10000))return 1;
    type.GetMethod("Send").Invoke(lan,new object[]{"PawPing","连接测试"});
    return ack.WaitOne(6000)?0:2;
  }
 }
}
