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
    // PP2 sends only coarse limits, never the ringtone, volume or other notification content.
    static int flags(Context ctx){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        NotificationChannel c=channel(nm);
        AudioManager audio=ctx.getSystemService(AudioManager.class);
        int flags=(!nm.areNotificationsEnabled()||c.getImportance()==0)?1:0;
        if(nm.getCurrentInterruptionFilter()>1)flags|=2;
        if(c.getImportance()<3 || c.getSound()==null || !c.shouldVibrate() ||
            audio.getRingerMode()!=AudioManager.RINGER_MODE_NORMAL || audio.getStreamVolume(AudioManager.STREAM_NOTIFICATION)==0)flags|=4;
        return flags;
    }
    static String describe(Context ctx){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        NotificationChannel c=channel(nm);
        AudioManager audio=ctx.getSystemService(AudioManager.class);
        boolean defaultSilent=false;
        if(RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION).equals(c.getSound())){
            try { defaultSilent=RingtoneManager.getActualDefaultRingtoneUri(ctx,RingtoneManager.TYPE_NOTIFICATION)==null; }
            catch(SecurityException ignored) { /* Some devices restrict ringtone lookup. */ }
        }
        return ReminderStatus.describe(nm.areNotificationsEnabled(),c.getImportance(),c.getSound()!=null,
            c.shouldVibrate(),audio.getRingerMode(),audio.getStreamVolume(AudioManager.STREAM_NOTIFICATION),
            nm.getCurrentInterruptionFilter(),defaultSilent);
    }
    static void clearDevice(Context ctx,int slot){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        for(String app:new String[]{"ChatGPT","Cherry Studio","PawPing"})nm.cancel("pc"+slot+":"+app,2);
    }
    static boolean post(Context ctx,String app,String text){return post(ctx,app,app,text);}
    static boolean post(Context ctx,String tag,String title,String text){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        NotificationChannel c=channel(nm);
        if(!nm.areNotificationsEnabled()||c.getImportance()==0)return false;
        PendingIntent open=PendingIntent.getActivity(ctx,0,new Intent(ctx,Main.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        // A redacted lock-screen version contains neither the PC alias nor the app or event.
        Notification redacted=new Notification.Builder(ctx,c.getId()).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setContentTitle("PawPing").setContentText("收到电脑提醒，请解锁查看").build();
        nm.notify(tag,2,new Notification.Builder(ctx,c.getId()).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setCategory(Notification.CATEGORY_REMINDER).setContentTitle(title).setContentText(text)
            .setContentIntent(open).setVisibility(Notification.VISIBILITY_PRIVATE).setPublicVersion(redacted).setAutoCancel(true).build());
        return true;
    }
}
