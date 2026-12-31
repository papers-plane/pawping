// Test-only host for disposable PawPingTest. No production profile or message input.
using System;
using System.IO;
using System.Threading;
namespace PawPing {
    class NoticeHost {
        static int Main(string[] args){
            string path=args[0];
            var requests=new PhoneRequests(path+".journal");
            var ready=new ManualResetEvent(false);
            using(var server=new Lan(null,msg=>{if(msg=="手机已连接")ready.Set();},new PairStore(path),requests)){
                if(!ready.WaitOne(90000))return 1;
                if(args[1]=="resume")return SpinWait.SpinUntil(()=>requests.Count==0,10000)?0:2;
                for(int i=1;i<=20;i++){
                    var item=new Delivery("ChatGPT","等待回答","合成延迟测试"){NoticeId=i};
                    string marker=path+".sample"+i;
                    File.WriteAllText(marker+".begin","");
                    if(server.Submit(item)!=Submission.Accepted || !SpinWait.SpinUntil(()=>item.State==Receipt.Submitted,8000))return 3;
                    File.WriteAllText(marker,item.WireId);
                    if(!SpinWait.SpinUntil(()=>File.Exists(marker+".drop"),10000))return 4;
                    if(i==20)server.ResetConnection();
                    if(!requests.Retire(i))return 5;
                    if(i==20)return requests.Count==1?0:6;
                    if(!SpinWait.SpinUntil(()=>requests.Count==0,8000))return 7;
                    if(!SpinWait.SpinUntil(()=>File.Exists(marker+".done"),10000))return 8;
                }
                return 9;
            }
        }
    }
}
