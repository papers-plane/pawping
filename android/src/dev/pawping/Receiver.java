package dev.pawping;
import android.app.*;
import android.content.Intent;
import java.io.IOException;

public class Receiver extends Service {
    static volatile String status="尚未连接";
    NotificationManager nm;
    volatile Thread worker;
    volatile Link live;
    public android.os.IBinder onBind(Intent i){return null;}
    public void onCreate(){
        super.onCreate();nm=getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("service","电脑连接",NotificationManager.IMPORTANCE_LOW));
        Alerts.channel(nm);
    }
    Notification message(String channel,String title,String text){
        return new Notification.Builder(this,channel).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setContentTitle(title).setContentText(text).setVisibility(Notification.VISIBILITY_PRIVATE)
            .setOngoing(channel.equals("service")).setAutoCancel(channel.equals("alerts"))
            .setContentIntent(PendingIntent.getActivity(this,0,new Intent(this,Main.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT)).build();
    }
    private static Receiver active;
    static void restore(android.content.Context ctx){
        if(active!=null || !SavedPair.enabled(ctx))return;
        if(!ctx.getSystemService(NotificationManager.class).areNotificationsEnabled()){
            status="恢复连接前请允许通知";return;
        }
        try{ctx.startForegroundService(new Intent(ctx,Receiver.class));}
        catch(IllegalStateException denied){status="后台启动受限，请打开应用重试";}
    }
    static void pause(android.content.Context ctx){
        if(active!=null)active.stopWorker();
        if(!SavedPair.enable(ctx,false))status="无法保存暂停状态";
        else status="已暂停接收";
        ctx.stopService(new Intent(ctx,Receiver.class));
    }
    public int onStartCommand(Intent i,int flags,int id){
        String scanned=i==null?null:i.getStringExtra("pair");
        if(scanned==null && worker!=null)return START_STICKY;
        stopWorker();status="正在连接";
        startForeground(1,message("service","PawPing",status));
        final String data;
        try{
            if(scanned==null && !SavedPair.enabled(this)){stopSelf(id);return START_NOT_STICKY;}
            data=scanned!=null?scanned:SavedPair.read(this);
        }catch(Exception e){status="无法读取配对，请忘记后重新扫码";SavedPair.enable(this,false);stopSelf(id);return START_NOT_STICKY;}
        active=this;
        worker=new Thread(()->loop(data,scanned!=null),"pawping-link");worker.start();
        return data.startsWith("PP2|")?START_STICKY:START_NOT_STICKY;
    }
    synchronized void update(String s){if(worker==Thread.currentThread()){status=s;nm.notify(1,message("service","PawPing",s));}}
    synchronized void authenticated(String data,boolean scanned){
        if(worker!=Thread.currentThread())return;
        if(scanned && data.startsWith("PP2|") && !SavedPair.exists(this)){
            try{SavedPair.save(this,data);}catch(Exception e){update("已连接 · 保存失败，仅本次有效");return;}
        }
        update("已连接电脑 · 正在接收提醒");
    }
    void loop(String data,boolean scanned){
        int delay=2;
        while(Thread.currentThread()==worker){
            Link link=null;
            try{
                link=new Link(data);synchronized(this){if(Thread.currentThread()!=worker)return;live=link;}
                link.run(new Link.Events(){
                    boolean rejected;
                    public void connected(){authenticated(data,scanned);}
                    public void event(String app,String text)throws IOException{
                        if(Thread.currentThread()!=worker)throw new IOException();
                        try{rejected=!Alerts.post(Receiver.this,app,text);}catch(SecurityException e){rejected=true;}
                        if(rejected && !data.startsWith("PP2|"))throw new IOException();
                    }
                    public int flags(){
                        int result=Alerts.flags(Receiver.this)|(rejected?8:0);
                        rejected=false;return result;
                    }
                });
            }catch(Exception ignored){}finally{if(link!=null)try{link.socket.close();}catch(IOException ignored){}}
            if(Thread.currentThread()!=worker)return;
            if(status.startsWith("已连接"))delay=2;
            update("连接断开，正在重试 · 检查 Wi-Fi 或重新扫码");
            try{Thread.sleep(delay*1000L);}catch(InterruptedException ex){return;}delay=Math.min(delay*2,30);
        }
    }
    synchronized void stopWorker(){Thread t=worker;worker=null;if(t!=null)t.interrupt();if(live!=null)try{live.socket.close();}catch(IOException ignored){}live=null;}
    public void onDestroy(){stopWorker();if(active==this)active=null;super.onDestroy();}
}
