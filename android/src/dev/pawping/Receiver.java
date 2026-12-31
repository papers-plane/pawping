package dev.pawping;

import android.app.*;
import android.content.*;
import android.widget.Toast;
import java.io.IOException;
import java.util.*;

public class Receiver extends Service {
    private static Receiver active;
    static volatile String status="尚未连接";
    private NotificationManager nm;
    private NoticeDb db;
    private static final int PENDING=1,POSTED=2,DROPPED=3;
    private static final int MAX_LIVE=1024,MAX_ROWS=16384;
    private static String fingerprint(byte[] pin){
        try{return Base64.getEncoder().encodeToString(java.security.MessageDigest.getInstance("SHA-256").digest(pin));}
        catch(java.security.NoSuchAlgorithmException impossible){throw new AssertionError(impossible);}
    }
    // Service lifecycle and UI actions run on the main thread. Worker callbacks must
    // still own the slot before saving credentials, changing status or posting alerts.
    private final Map<Integer,Peer> peers=new HashMap<>();
    public android.os.IBinder onBind(Intent i){return null;}
    public void onCreate(){
        super.onCreate();db=new NoticeDb(this);nm=getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("service","电脑连接",NotificationManager.IMPORTANCE_LOW));
        Alerts.channel(nm);
    }
    private Notification message(){
        return new Notification.Builder(this,"service").setSmallIcon(android.R.drawable.ic_dialog_info)
            .setContentTitle("PawPing").setContentText(status).setVisibility(Notification.VISIBILITY_PRIVATE)
            .setOngoing(true).setOnlyAlertOnce(true)
            .setContentIntent(PendingIntent.getActivity(this,0,new Intent(this,Main.class),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT)).build();
    }
    static void restore(Context ctx){
        for(int i=0;i<SavedPair.LIMIT;i++){
            if(new SavedPair(ctx,i).enabled() && (active==null || !active.has(i))){
                if(!ctx.getSystemService(NotificationManager.class).areNotificationsEnabled()){
                    status="恢复连接前请允许通知";return;
                }
                try{ctx.startForegroundService(new Intent(ctx,Receiver.class));}
                catch(IllegalStateException|SecurityException denied){status="无法后台启动，请打开应用并检查权限";}
                return;
            }
        }
    }
    private synchronized boolean has(int slot){return peers.containsKey(slot);}
    static final class Row {
        final int slot;final String name,detail,revision;final boolean saved,enabled,replacing;
        Row(SavedPair s,Peer p){
            slot=s.slot;saved=s.exists();enabled=s.enabled();name=p==null?s.name():p.name;
            revision=s.revision();replacing=p!=null && p.replacement!=null;
            detail=p!=null?p.detail:enabled?"等待恢复":"已暂停";
        }
    }
    static List<Row> rows(Context c){
        List<Row> result=new ArrayList<>();Receiver service=active;
        if(service!=null){synchronized(service){service.collect(result);}}
        else for(int i=0;i<SavedPair.LIMIT;i++){
            SavedPair s=new SavedPair(c,i);if(s.exists())result.add(new Row(s,null));
        }
        return result;
    }
    private void collect(List<Row> result){
        for(int i=0;i<SavedPair.LIMIT;i++){
            SavedPair s=new SavedPair(this,i);Peer p=peers.get(i);
            if(p!=null || s.exists())result.add(new Row(s,p));
        }
    }
    static boolean rename(Context c,int slot,String name){
        for(Row row:rows(c))if(row.slot!=slot && row.name.equalsIgnoreCase(name))return false;
        if(active==null)return new SavedPair(c,slot).rename(name);
        synchronized(active){
            SavedPair s=new SavedPair(c,slot);Peer p=active.peers.get(slot);
            if(s.exists()?!s.rename(name):p==null)return false;
            if(p!=null)p.name=name;
            return true;
        }
    }
    static boolean resume(Context c,Row selected){
        SavedPair s=new SavedPair(c,selected.slot);
        if(!s.exists() || s.enabled() || !s.revision().equals(selected.revision) || active!=null && active.has(selected.slot))return false;
        if(!s.enable(true))return false;
        restore(c);return true;
    }
    // Re-check while holding the same lock as connected(): a late UI cancellation must
    // not pause or delete the newly authenticated generation.
    static void remove(Context c,Row row,boolean forget)throws Exception{
        Receiver service=active;
        synchronized(service!=null?service:Receiver.class){
            SavedPair s=new SavedPair(c,row.slot);
            if(!row.revision.equals(s.revision()) || s.enabled()!=row.enabled)throw new IOException("Slot changed");
            remove(c,row.slot,forget);
        }
    }
    private static void remove(Context c,int slot,boolean forget) throws Exception {
        SavedPair s=new SavedPair(c,slot);
        if(s.exists() && !forget && !s.enable(false))throw new IOException();
        if(active!=null)active.detach(slot);
        if(s.exists() && forget)s.forget();
        Alerts.clearDevice(c,slot);
    }
    private synchronized void detach(int slot){
        Peer p=peers.remove(slot);if(p!=null)p.close();
        if(peers.isEmpty()){
            status="暂无接收中的电脑";active=null;stopForeground(STOP_FOREGROUND_REMOVE);stopSelf();
        }else summary();
    }
    private void summary(){
        int online=0;for(Peer p:peers.values())if(p.online)online++;
        String next=online+" / "+peers.size()+" 台在线 · 仅限局域网";
        if(!next.equals(status)){status=next;nm.notify(1,message());}
    }
    public synchronized int onStartCommand(Intent i,int flags,int id){
        String scan=i==null?null:i.getStringExtra("pair");
        if(peers.isEmpty())status="正在连接";
        startForeground(1,message());active=this;
        for(int slot=0;slot<SavedPair.LIMIT;slot++){
            SavedPair s=new SavedPair(this,slot);
            if(!s.enabled() || peers.containsKey(slot))continue;
            try{startPeer(s,s.read(),s.name());}
            catch(Exception e){s.enable(false);notice(s.name()+" 配对暂不可读，请重试或替换配对");}
        }
        if(scan!=null)try{add(scan,i.getIntExtra("replace",-1),i.getStringExtra("revision"));}catch(Exception e){notice("配对码无效，请重新扫码");}
        if(peers.isEmpty()){active=null;stopSelf(id);status="尚未连接";return START_NOT_STICKY;}
        summary();
        for(Peer p:peers.values())if(p.remember)return START_STICKY;
        return START_NOT_STICKY;
    }
    private void notice(String text){Toast.makeText(this,text,Toast.LENGTH_LONG).show();}
    private static byte[] identity(String data) throws IOException {
        Link l=new Link(data);l.socket.close();return l.pin;
    }
    private void add(String data,int replace,String revision) throws Exception {
        SavedPair target=null;
        if(replace!=-1){
            target=new SavedPair(this,replace);
            if(!data.startsWith("PP2|") || !target.exists() || target.enabled() || peers.containsKey(replace)
                    || !target.revision().equals(revision)){
                notice("原电脑记录已变化，请暂停后重新选择");return;
            }
        }
        byte[] pin=identity(data);SavedPair free=null;
        Set<String> names=new HashSet<>();
        for(int i=0;i<SavedPair.LIMIT;i++){
            SavedPair s=new SavedPair(this,i);Peer p=peers.get(i);
            if(p==null && !s.exists()){if(free==null)free=s;continue;}
            names.add(p!=null?p.name:s.name());
            byte[] known;
            try{known=p!=null?p.pin:identity(s.read());}catch(Exception bad){continue;}
            if(Arrays.equals(known,pin) || (p!=null && p.replacement!=null && Arrays.equals(identity(s.read()),pin))){
                notice(p!=null?"这台电脑已在列表中":"这台电脑已暂停，请点恢复");return;
            }
        }
        if(target!=null){
            Peer candidate=new Peer(target,data,target.name());
            candidate.replacement=revision;candidate.detail="验证替换中 · 原配对仍暂停";
            peers.put(replace,candidate);candidate.thread.start();return;
        }
        if(free==null){notice("最多 8 台，请先移除不再使用的电脑");return;}
        int n=free.slot+1;while(names.contains("电脑 "+n))n++;
        Alerts.clearDevice(this,free.slot);
        startPeer(free,data,"电脑 "+n);
    }
    private void startPeer(SavedPair s,String data,String name)throws IOException{
        Peer p=new Peer(s,data,name);peers.put(s.slot,p);p.thread.start();
    }
    private final class Peer implements Runnable,Link.Events {
        final SavedPair store;final String data;final boolean remember;final byte[] pin;
        final String peer;final Thread thread;String name,detail="连接中";Link live;
        boolean online,rejected,legacy;
        String replacement; // only while a user-confirmed replacement awaits its first authenticated handshake
        Peer(SavedPair s,String code,String label)throws IOException{
            store=s;name=label;data=code;remember=data.startsWith("PP2|");pin=identity(data);peer=fingerprint(pin);
            thread=new Thread(this,"pawping-link-"+s.slot);
        }
        boolean current(){return peers.get(store.slot)==this;}
        void close(){thread.interrupt();if(live!=null)try{live.socket.close();}catch(IOException ignored){}}
        private void abandonReplacement(final String message){
            close();
            new android.os.Handler(android.os.Looper.getMainLooper()).post(()->{
                synchronized(Receiver.this){
                    if(!current())return;
                    detach(store.slot);notice(message);
                }
            });
        }
        public void connected(){
            synchronized(Receiver.this){
                if(!current())return;
                if(replacement!=null){
                    try{store.replace(data,replacement);}
                    catch(Exception error){abandonReplacement("保存替换失败，原配对仍暂停");return;}
                    replacement=null;
                }
                online=true;rejected=false;detail=remember?(legacy?"在线 · 旧版无主动再提醒":"在线"):"在线 · 临时";
                if(remember && !store.exists())try{store.save(data,name);}
                catch(Exception e){detail="在线 · 保存失败，仅本次有效";}
                summary();
            }
        }
        public boolean taskOnly(){return "dev.pawpeek.r48trial".equals(getPackageName());}
        public boolean scoped(){return true;}
        public boolean ordered(){return !legacy;}
        private int missedConfirmations;
        // A missing OK is ambiguous. Retry the ordered handshake once before
        // trying a legacy connection; do not cache its capabilities across links.
        public void fallback(){if(!taskOnly())legacy=++missedConfirmations>=2;}
        public String snapshot(String frame)throws IOException{
            synchronized(Receiver.this){
                if(!current() || !online || replacement!=null)throw new IOException();
                String[] parts=frame.split("\\|",-1);
                if(parts.length!=6 || !parts[3].equals("1") || !parts[2].matches("0|[1-9][0-9]{0,17}|1[0-9]{18}") || !parts[4].matches("0|[1-9][0-9]{0,3}"))throw new IOException();
                long revision=Long.parseLong(parts[2]),previous=db.snapshot(peer);
                if(revision<previous || revision<db.last(peer))throw new IOException();
                String[] rows=parts[5].isEmpty()?new String[0]:parts[5].split(",",-1);
                if(rows.length!=Integer.parseInt(parts[4]) || rows.length>MAX_LIVE)throw new IOException();
                Set<String> remaining=db.active(peer),seen=new HashSet<>();int missing=0,unknown=0;
                for(String row:rows){
                    if(!row.matches("[AUD](x[0-9a-f]{31}|[0-9a-f]{32})"))throw new IOException();
                    String id=row.substring(1);if(!seen.add(id))throw new IOException();
                    if(id.startsWith("x")){
                        long born=Long.parseLong(id.substring(1,16),16);
                        if(born==0 || born>revision)throw new IOException();
                    }
                    boolean exists=remaining.remove(id);
                    if(row.charAt(0)=='U')unknown++;
                    if(row.charAt(0)=='A' && (!exists || !Alerts.visible(Receiver.this,tag(id))))missing++;
                }
                // Commit only a fully validated inventory. This is not proof of any operation.
                if(revision>previous)db.snapshot(peer,revision);
                return missing+"|"+remaining.size()+"|"+unknown;
            }
        }
        public void operation(long seq,String action,String id,String app,String text)throws IOException{
            synchronized(Receiver.this){
                if(!current() || !online || replacement!=null || !id.matches("x[0-9a-f]{31}"))throw new IOException();
                long born=Long.parseLong(id.substring(1,16),16);
                if(born<=0 || (action.equals("W")?seq!=born:seq<=born))throw new IOException();
                int state=db.state(peer,id);
                long last=db.last(peer);
                if(action.equals("D")){
                    // Explicit retirement is terminal for this unique token. Reapply even
                    // behind the snapshot fence or after a crash between COMMIT and cancel.
                    if(seq>last || state!=0)db.advance(peer,Math.max(seq,last),id);
                    Alerts.retire(Receiver.this,tag(id));return;
                }
                // A replay/update cannot relabel the same request as another task or source.
                if(state==POSTED && !db.binding(peer,id).equals(binding(app,text))){rejected=true;return;}
                if(seq<=last || seq<=db.snapshot(peer)){
                    rejected=!action.equals("W") || state!=POSTED || !Alerts.visible(Receiver.this,tag(id));
                    return;
                }
                db.advance(peer,seq,null);
                if(action.equals("W")){request(id,app,text);return;}
                boolean visible=Alerts.visible(Receiver.this,tag(id));
                if(state!=POSTED || !visible && (action.equals("U") || !Alerts.room(Receiver.this))){rejected=true;return;}
                // U updates only an existing card silently. R is an explicit user-enabled reminder.
                try{rejected=!Alerts.post(Receiver.this,tag(id),name+" · "+app,text,action.equals("U"));}
                catch(SecurityException denied){rejected=true;}
            }
        }
        private String binding(String app,String text){
            if(!text.startsWith("任务 #"))return ""; // pre-R4.8 payloads
            return fingerprint((app+"|"+text).getBytes(java.nio.charset.StandardCharsets.UTF_8));
        }
        private String tag(String id){return "pc"+store.slot+":wait:"+id;}
        public void retire(String id)throws IOException{
            synchronized(Receiver.this){
                if(!current() || !online || replacement!=null)throw new IOException();
                // Persist before cancel. A crash before ACK makes the PC retry this exact cancel.
                int state=db.state(peer,id);
                if(state==0 && db.size(peer,false)>=MAX_ROWS)throw new IOException("Ledger full");
                if(state!=DROPPED)db.put(peer,id,DROPPED);
                Alerts.retire(Receiver.this,tag(id));
            }
        }
        public void event(String app,String text)throws IOException{request(null,app,text);}
        public void request(String id,String app,String text)throws IOException{
            synchronized(Receiver.this){
                if(!current() || !online || replacement!=null)throw new IOException();
                if(id!=null){
                    int state=db.state(peer,id);
                    if(state!=0){
                        // Never re-alert after ambiguous process death, dismissal or a late WAIT.
                        rejected=state!=POSTED || !Alerts.visible(Receiver.this,tag(id));
                        return;
                    }
                    if(db.size(peer,true)>=MAX_LIVE || (!id.startsWith("x") && db.size(peer,false)>=MAX_ROWS) || !Alerts.room(Receiver.this)){
                        rejected=true;return;
                    }
                    db.put(peer,id,PENDING);
                }
                try{rejected=!Alerts.post(Receiver.this,id==null?"pc"+store.slot+":"+app:tag(id),name+" · "+app,text);}
                catch(SecurityException denied){rejected=true;}
                if(id!=null){
                    if(rejected)db.reject(peer,id);
                    else db.put(peer,id,POSTED,binding(app,text));
                }
                if(rejected && !remember)throw new IOException();
            }
        }
        public int flags(){int result=Alerts.flags(Receiver.this)|(rejected?8:0);rejected=false;return result;}
        public void run(){
            int delay=2;
            while(!Thread.currentThread().isInterrupted()){
                Link l=null;
                try{
                    l=new Link(data);
                    int before=missedConfirmations;
                    synchronized(Receiver.this){if(!current())return;live=l;}
                    try{l.run(this);}catch(IOException failed){if(missedConfirmations>before)continue;throw failed;}
                }catch(Exception ignored){}finally{if(l!=null)try{l.socket.close();}catch(IOException ignored){}}
                legacy=false;missedConfirmations=0;
                synchronized(Receiver.this){
                    if(!current())return;
                    if(replacement!=null){
                        if(!Thread.currentThread().isInterrupted())abandonReplacement("新连接验证失败，原配对仍暂停");
                        return;
                    }
                    if(online)delay=2;
                    online=false;live=null;detail="离线 · 自动重试";summary();
                }
                try{Thread.sleep(delay*1000L);}catch(InterruptedException e){return;}
                delay=Math.min(delay*2,30);
            }
        }
    }
    public synchronized void onDestroy(){
        for(Peer p:peers.values())p.close();peers.clear();
        if(active==this){active=null;status="接收已停止";}
        db.close();super.onDestroy();
    }
}
