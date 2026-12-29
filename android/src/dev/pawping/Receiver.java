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
    public int onStartCommand(Intent i,int flags,int id){
        final String data=i.getStringExtra("pair");stopWorker();status="正在连接";
        startForeground(1,message("service","PawPing",status));
        worker=new Thread(()->loop(data),"pawping-link");worker.start();return START_NOT_STICKY;
    }
    synchronized void update(String s){if(worker==Thread.currentThread()){status=s;nm.notify(1,message("service","PawPing",s));}}
    void loop(String data){
        int delay=2;
        while(Thread.currentThread()==worker){
            Link link=null;
            try{
                link=new Link(data);synchronized(this){if(Thread.currentThread()!=worker)return;live=link;}
                link.run(new Link.Events(){
                    public void connected(){update("已连接电脑 · 正在接收提醒");}
                    public void event(String app,String text)throws IOException{
                        if(Thread.currentThread()!=worker || !Alerts.post(Receiver.this,app,text))throw new IOException();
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
    public void onDestroy(){stopWorker();status="已断开";super.onDestroy();}
}
