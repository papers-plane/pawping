package dev.pawping;
import android.app.*;
import android.content.*;
import android.media.*;

final class Alerts {
    private static final String ID="work_sound";
    static NotificationChannel channel(NotificationManager nm){
        NotificationChannel c=nm.getNotificationChannel(ID);
        if(c!=null)return c;
        // Preserve existing notification choices until the user opts in to sound and vibration.
        c=nm.getNotificationChannel("alerts");
        return c!=null?c:enable(nm);
    }
    static NotificationChannel enable(NotificationManager nm){
        NotificationChannel c=new NotificationChannel(ID,"工作提醒 · 声音与振动",NotificationManager.IMPORTANCE_HIGH);
        c.setSound(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION),new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build());
        c.setVibrationPattern(new long[]{0,220,100,220});c.enableVibration(true);
        nm.createNotificationChannel(c);return nm.getNotificationChannel(ID);
    }
    static String describe(Context ctx){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        if(!nm.areNotificationsEnabled())return "系统未允许 PawPing 通知";
        NotificationChannel c=channel(nm);
        AudioManager audio=ctx.getSystemService(AudioManager.class);
        return "提醒通道："+(c.getImportance()==0?"关闭":c.getImportance()>=4?"高优先级":"非高优先级")+" · 声音"+(c.getSound()==null?"关":"开")+" · 振动"+(c.shouldVibrate()?"开":"关")
            +(audio.getRingerMode()!=AudioManager.RINGER_MODE_NORMAL||audio.getStreamVolume(AudioManager.STREAM_NOTIFICATION)==0?"\n手机静音、振动模式或通知音量为零":"")
            +(nm.getCurrentInterruptionFilter()>1?"\n系统勿扰模式已开启":"");
    }
    static boolean post(Context ctx,String app,String text){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        NotificationChannel c=channel(nm);
        if(!nm.areNotificationsEnabled()||c.getImportance()==0)return false;
        PendingIntent open=PendingIntent.getActivity(ctx,0,new Intent(ctx,Main.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        nm.notify(app,2,new Notification.Builder(ctx,c.getId()).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setCategory(Notification.CATEGORY_REMINDER).setContentTitle(app).setContentText(text)
            .setContentIntent(open).setVisibility(Notification.VISIBILITY_PRIVATE).setAutoCancel(true).build());
        return true;
    }
}
