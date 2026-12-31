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
    static boolean visible(Context ctx,String tag){
        for(android.service.notification.StatusBarNotification n:ctx.getSystemService(NotificationManager.class).getActiveNotifications())
            if(n.getId()==2 && tag.equals(n.getTag()))return true;
        return false;
    }
    static boolean room(Context ctx){
        // Leave headroom for legacy events and the foreground service. OEM limits vary.
        return ctx.getSystemService(NotificationManager.class).getActiveNotifications().length<32;
    }
    static void retire(Context ctx,String tag){ctx.getSystemService(NotificationManager.class).cancel(tag,2);}
    static void clearDevice(Context ctx,int slot){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        for(android.service.notification.StatusBarNotification n:nm.getActiveNotifications())
            if(n.getId()==2 && n.getTag()!=null && n.getTag().startsWith("pc"+slot+":wait:"))nm.cancel(n.getTag(),2);
        for(String app:new String[]{"ChatGPT","Cherry Studio","PawPing"})nm.cancel("pc"+slot+":"+app,2);
    }
    static boolean post(Context ctx,String app,String text){return post(ctx,app,app,text);}
    static boolean post(Context ctx,String tag,String title,String text){return post(ctx,tag,title,text,false);}
    static boolean post(Context ctx,String tag,String title,String text,boolean update){
        NotificationManager nm=ctx.getSystemService(NotificationManager.class);
        NotificationChannel c=channel(nm);
        if(!nm.areNotificationsEnabled()||c.getImportance()==0)return false;
        PendingIntent open=PendingIntent.getActivity(ctx,0,new Intent(ctx,Main.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        // A redacted lock-screen version contains neither the PC alias nor the app or event.
        Notification redacted=new Notification.Builder(ctx,c.getId()).setSmallIcon(android.R.drawable.ic_dialog_info)
            .setContentTitle("PawPing").setContentText("收到电脑提醒，请解锁查看").build();
        Notification.Builder card=new Notification.Builder(ctx,c.getId()).setSmallIcon(android.R.drawable.ic_dialog_info);
        if(android.os.Build.VERSION.SDK_INT>=29)card.setAllowSystemGeneratedContextualActions(false);
        nm.notify(tag,2,card
            .setOnlyAlertOnce(update).setCategory(Notification.CATEGORY_REMINDER).setContentTitle(title).setContentText(text)
            .setContentIntent(open).setVisibility(Notification.VISIBILITY_PRIVATE).setPublicVersion(redacted).setAutoCancel(true).build());
        return true;
    }
}
