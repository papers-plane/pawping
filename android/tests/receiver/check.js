// Compile the real service in a JVM. Android, transport and storage are test doubles,
// not claims about device permissions, Keystore, network or notification delivery.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process');
const jdk=process.argv[2];
const stub={
 'android.R':'public class R {public static class drawable {public static final int ic_dialog_info=1;}}',
 'android.os.IBinder':'public interface IBinder {}',
 'android.os.Looper':'public class Looper {public static Looper getMainLooper(){return null;}}',
 'android.os.Handler':'public class Handler { public Handler(Looper l){} public void post(Runnable r){r.run();} }',
 'android.content.Context':`public class Context {
    public <T> T getSystemService(Class<T> c){return c.cast(new android.app.NotificationManager());}
    public String getPackageName(){return "dev.pawpeek.r48trial";}
    public void startForegroundService(Intent i){}
 }`,
 'android.content.Intent':`public class Intent {
    final java.util.Map<String,Object> extras=new java.util.HashMap<>();
    public Intent(Context c,Class<?> cls){} public Intent putExtra(String k,Object v){extras.put(k,v);return this;}
    public String getStringExtra(String key){return (String)extras.get(key);}
    public int getIntExtra(String key,int fallback){return (int)extras.getOrDefault(key,fallback);}
 }`,
 'android.app.Service':`public class Service extends android.content.Context {
    public static final int STOP_FOREGROUND_REMOVE=1,START_NOT_STICKY=2,START_STICKY=1;
    public void onCreate(){} public void onDestroy(){} public void startForeground(int i,Notification n){}
    public void stopForeground(int i){} public void stopSelf(){} public void stopSelf(int i){}
 }`,
 'android.app.NotificationManager':`public class NotificationManager {
    public static final int IMPORTANCE_LOW=2; public boolean areNotificationsEnabled(){return true;}
    public void createNotificationChannel(NotificationChannel c){} public void notify(int i,Notification n){}
 }`,
 'android.app.NotificationChannel':'public class NotificationChannel {public NotificationChannel(String a,String b,int i){}}',
 'android.app.Notification':`public class Notification {
    public static final int VISIBILITY_PRIVATE=0;
    public static class Builder {
        public Builder(Object c,String id){} public Builder setSmallIcon(int i){return this;}
        public Builder setContentTitle(String s){return this;} public Builder setContentText(String s){return this;}
        public Builder setVisibility(int i){return this;} public Builder setOngoing(boolean b){return this;}
        public Builder setOnlyAlertOnce(boolean b){return this;} public Builder setContentIntent(Object p){return this;}
        public Notification build(){return new Notification();}
    }
 }`,
 'android.app.PendingIntent':`public class PendingIntent {
    public static final int FLAG_IMMUTABLE=1,FLAG_UPDATE_CURRENT=2;
    public static Object getActivity(Object a,int b,Object c,int d){return null;}
 }`,
 'android.widget.Toast':`public class Toast {public static final int LENGTH_LONG=1;
    public static Toast makeText(Object a,String b,int c){return new Toast();} public void show(){}
 }`
};
function stubs(tmp){
    return Object.entries(stub).map(([name,src])=>{
        const file=path.join(tmp,name.split('.').pop()+'.java');
        fs.writeFileSync(file,'package '+name.slice(0,name.lastIndexOf('.'))+';\n'+src);return file;
    });
}
module.exports=stubs;
if(require.main!==module)return;
const tmp=fs.mkdtempSync(path.join(os.tmpdir(),'receiver-test-'));
try{
    const files=stubs(tmp);
    const run=(cmd,...args)=>cp.execFileSync(path.join(jdk,'bin',cmd+'.exe'),args,{stdio:'inherit',timeout:30000});
    run('javac','-encoding','UTF-8','-d',tmp,...files,path.join(__dirname,'ReceiverTest.java'),
        path.resolve(__dirname,'../../src/dev/pawping/Receiver.java'));
    run('java','-cp',tmp,'dev.pawping.ReceiverTest');
}finally{fs.rmSync(tmp,{recursive:true,force:true});}
