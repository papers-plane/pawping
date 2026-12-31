package dev.pawping;

import android.content.*;
import java.io.IOException;
import java.net.Socket;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.BooleanSupplier;

// No network or keys. Pin numbers are identifiers, NOT pairing strings.
class Main {}
class SavedPair {
    static final int LIMIT=8;final int slot;
    static class Record {String name,data,revision;boolean enabled;}
    static final Record[] records=new Record[LIMIT];
    static boolean fail;
    SavedPair(Context c,int slot){this.slot=slot;}
    boolean exists(){return records[slot]!=null;}
    boolean enabled(){return exists() && records[slot].enabled;}
    boolean enable(boolean value){records[slot].enabled=value;return true;}
    String name(){return records[slot].name;}
    String revision(){return exists()?records[slot].revision:"";}
    boolean rename(String name){records[slot].name=name;return true;}
    void forget(){records[slot]=null;}
    String read(){return records[slot].data;}
    void save(String data,String name)throws IOException{if(exists())throw new IOException();write(data,name);}
    void replace(String data,String token)throws IOException{
        if(fail || !exists() || enabled() || !revision().equals(token))throw new IOException();write(data,name());
    }
    void write(String data,String name){Record r=new Record();r.data=data;r.name=name;r.enabled=true;r.revision=UUID.randomUUID().toString();records[slot]=r;}
}
class NoticeDb {
    static final Map<String,Map<String,Integer>> all=new HashMap<>();
    NoticeDb(Context ctx){}
    Map<String,Integer> rows(String peer){return all.computeIfAbsent(peer,k->new HashMap<>());}
    int state(String peer,String id){return rows(peer).getOrDefault(id,0);}
    int size(String peer,boolean live){return (int)rows(peer).values().stream().filter(v->!live || v!=3).count();}
    void put(String peer,String id,int state){rows(peer).put(id,state);}
    void reject(String peer,String id){rows(peer).remove(id,1);}
    static final Map<String,String> bindings=new HashMap<>();
    String binding(String peer,String id){return bindings.getOrDefault(peer+":"+id,"");}
    void put(String peer,String id,int state,String binding){put(peer,id,state);bindings.put(peer+":"+id,binding);}
    static final Map<String,Long> clocks=new HashMap<>();
    static final Map<String,Long> snapshots=new HashMap<>();
    long snapshot(String peer){return snapshots.getOrDefault(peer,0L);}
    void snapshot(String peer,long n){snapshots.put(peer,n);}
    long last(String peer){return clocks.getOrDefault(peer,0L);}
    void advance(String peer,long n,String id){clocks.put(peer,n);if(id!=null)rows(peer).remove(id);}
    Set<String> active(String peer){Set<String> out=new HashSet<>();rows(peer).forEach((id,state)->{if(state!=3)out.add(id);});return out;}
    void close(){}
}
class Alerts {
    static int posts,updates;static String lastTitle,lastText;
    static boolean post(Context c,String tag,String title,String text,boolean update){if(update){updates++;return true;}return post(c,tag,title,text);}
    static boolean visible(Context c,String tag){return tags.contains(tag);}
    static boolean room(Context c){return true;}
    static final Set<String> tags=new HashSet<>();static boolean allowed=true;
    static void channel(Object n){} static int flags(Context c){return allowed?0:1;}
    static void retire(Context c,String tag){tags.remove(tag);}
    static void clearDevice(Context c,int slot){tags.removeIf(t->t.startsWith("pc"+slot+":"));}
    static boolean post(Context c,String tag,String title,String text){if(allowed){lastTitle=title;lastText=text;tags.add(tag);posts++;}return allowed;}
}
class Link {
    interface Events {String snapshot(String line)throws IOException;void operation(long seq,String op,String id,String app,String text)throws IOException;boolean scoped();void retire(String id)throws IOException;void request(String id,String app,String text)throws IOException;void connected();void event(String app,String text)throws IOException;int flags();}
    static final Map<Integer,Events> listeners=new ConcurrentHashMap<>();
    final Socket socket=new Socket();final byte[] pin;
    Link(String test){pin=new byte[]{Byte.parseByte(test.substring(test.lastIndexOf('|')+1))};}
    void run(Events e)throws Exception{
        listeners.put((int)pin[0],e);
        if(pin[0]==99)throw new IOException("no handshake");
        if(pin[0]!=98)e.connected();
        new CountDownLatch(1).await();
    }
}
public class ReceiverTest {
    static Receiver service;static int checks;
    static void check(boolean ok,String name){if(!ok)throw new AssertionError(name);System.out.println("PASS "+name);checks++;}
    static void waitFor(BooleanSupplier condition)throws Exception{
        for(int i=0;i<200;i++){if(condition.getAsBoolean())return;Thread.sleep(10);}throw new AssertionError("timeout");
    }
    static String code(int pin){return "PP2|same-ip|"+pin;}
    static SavedPair store(int slot){return new SavedPair(service,slot);}
    static List<Receiver.Row> rows(){return Receiver.rows(service);}
    static Receiver.Row row(int slot){return rows().stream().filter(r->r.slot==slot).findFirst().get();}
    static void start(){service=new Receiver();service.onCreate();service.onStartCommand(null,0,1);}
    static void scan(int pin,int slot,String revision){
        Intent i=new Intent(service,Receiver.class).putExtra("pair",code(pin));
        if(slot>=0)i.putExtra("replace",slot).putExtra("revision",revision);
        service.onStartCommand(i,0,1);
    }
    static void add(int pin,int slot)throws Exception{scan(pin,-1,null);waitFor(()->row(slot).enabled);}
    static String token(long n){String s=Long.toHexString(n);return "x"+"000000000000000".substring(s.length())+s+"0000000000000000";}
    static void test()throws Exception{
        start();add(1,0);add(2,1);
        check(rows().size()==2,"same address, independent PCs");
        check(Receiver.rename(service,0,"Home") && Receiver.rename(service,1,"Office"),"rename both");
        check(!Receiver.rename(service,0,"Office"),"duplicate alias refused");
        Link.Events old=Link.listeners.get(1),other=Link.listeners.get(2);
        old.event("ChatGPT","test");other.event("ChatGPT","test");other.event("ChatGPT","test");
        check(Alerts.tags.size()==2,"same app coalesces within a slot, not across PCs");
        old.request("a","ChatGPT","test");other.request("a","ChatGPT","test");old.request("b","ChatGPT","test");
        check(Alerts.tags.size()==5,"two requests same app and token reused on other PC");
        old.retire("a");old.retire("a");
        check(Alerts.tags.size()==4 && Alerts.tags.contains("pc1:wait:a") && Alerts.tags.contains("pc0:wait:b"),"idempotent cancellation only for exact PC + request");
        other.retire("a");
        int before=Alerts.posts;
        old.request("b","ChatGPT","test");check(old.flags()==0 && Alerts.posts==before,"lost ACK retry does not repost");
        old.request("a","ChatGPT","test");check(old.flags()==8 && Alerts.posts==before,"late WAIT cannot revive retired token");
        old.retire("c");old.request("c","ChatGPT","test");check(old.flags()==8 && Alerts.posts==before,"DROP before WAIT");
        Alerts.allowed=false;old.request("d","ChatGPT","test");check(old.flags()==9,"blocked WAIT rejected");
        Alerts.allowed=true;old.request("d","ChatGPT","test");check(old.flags()==0 && Alerts.posts==before+1,"retry after permission restored");old.retire("d");
        Alerts.allowed=false;other.event("ChatGPT","test");check(other.flags()==9 && other.flags()==1,"rejection flag scoped to one receipt");Alerts.allowed=true;
        Receiver.remove(service,row(0),false);
        check(!row(0).enabled && row(1).enabled && Alerts.tags.size()==1,"pause one only");
        if(!Receiver.resume(service,row(0)))throw new AssertionError("resume rejected");service.onStartCommand(null,0,2);waitFor(()->row(0).detail.equals("在线"));
        check(row(1).name.equals("Office") && other==Link.listeners.get(2),"resume one only");
        Receiver.remove(service,row(0),false);String previous=store(0).revision();Receiver.Row stale=row(0);
        scan(3,0,previous);waitFor(()->row(0).enabled || rows().size()>2);
        check(rows().size()==2 && store(0).read().equals(code(3)) && row(0).name.equals("Home"),"confirmed replacement reuses paused slot and alias");
        check(row(1).name.equals("Office") && other==Link.listeners.get(2),"other link unchanged");
        boolean rejected=false;try{Receiver.remove(service,stale,true);}catch(IOException changed){rejected=true;}
        check(rejected && store(0).read().equals(code(3)),"stale remove cannot delete replacement");
        Receiver.remove(service,row(0),false);scan(4,0,previous);
        check(rows().size()==2 && !row(0).enabled && store(0).read().equals(code(3)),"stale replacement refused");
        scan(2,0,store(0).revision());check(!row(0).enabled && rows().size()==2,"duplicate pin cannot replace another PC");
        scan(99,0,store(0).revision());waitFor(()->row(0).detail.equals("已暂停"));
        check(store(0).read().equals(code(3)),"authentication failure keeps original");
        SavedPair.fail=true;scan(5,0,store(0).revision());waitFor(()->row(0).detail.equals("已暂停"));SavedPair.fail=false;
        check(store(0).read().equals(code(3)),"storage failure keeps original");
        scan(98,0,store(0).revision());waitFor(()->Link.listeners.containsKey(98));
        Link.Events pending=Link.listeners.get(98);Receiver.remove(service,row(0),true);
        check(rows().size()==1 && row(1).enabled,"forget one and cancel pending replacement");
        add(6,0);pending.connected();old.connected();boolean refused=false;
        try{old.event("ChatGPT","late");}catch(IOException expected){refused=true;}
        check(refused && store(0).read().equals(code(6)) && !Alerts.tags.contains("pc0:ChatGPT"),"late callbacks cannot mutate reused slot");
        Link.listeners.get(6).request("a","ChatGPT","test");
        try{old.retire("a");throw new AssertionError("stale retirement accepted");}catch(IOException expected){}
        check(Alerts.tags.contains("pc0:wait:a"),"retired peer cannot cancel replacement notification");
        for(int i=2;i<8;i++)add(10+i,i);
        Link.Events ordered=Link.listeners.get(12),second=Link.listeners.get(13);String key=token(1);
        ordered.operation(1,"W",key,"ChatGPT","test");second.operation(1,"W",key,"ChatGPT","test");
        int count=Alerts.posts;
        ordered.operation(1,"W",key,"ChatGPT","test");ordered.operation(2,"R",key,"ChatGPT","test");ordered.operation(2,"R",key,"ChatGPT","test");
        check(Alerts.posts==count+1,"network replay idempotent; intentional repeat once");ordered.flags();
        ordered.operation(3,"U",key,"ChatGPT","test");check(Alerts.updates==1 && Alerts.posts==count+1,"silent status update");
        check(ordered.snapshot("S3|test|3|1|0|").equals("0|1|0") && Alerts.tags.contains("pc2:wait:"+key),"empty set never cancels");
        check(ordered.snapshot("S3|test|3|1|1|A"+key).equals("0|0|0"),"active inventory");
        for(String bad:new String[]{"S3|test|1|1|0|","S3|test|3|0|0|","S3|test|3|1|2|A"+key}){
            try{ordered.snapshot(bad);throw new AssertionError("bad snapshot");}catch(IOException expected){}
        }
        check(Alerts.tags.contains("pc2:wait:"+key),"partial stale truncated snapshots have no effect");
        Link.Events fenced=Link.listeners.get(14);
        fenced.operation(3,"W",token(3),"ChatGPT","test");
        Map<String,Long> submitted=new HashMap<>(NoticeDb.clocks);
        String complete="S3|test|100|1|1|D"+token(3);
        fenced.snapshot(complete);
        boolean rollback=false;
        try{fenced.snapshot("S3|test|4|1|0|");}catch(IOException expected){rollback=true;}
        int prior=Alerts.posts;fenced.operation(5,"W",token(5),"ChatGPT","test");
        boolean blocked=fenced.flags()==8 && Alerts.posts==prior;
        check(rollback && blocked,"W3 S100 S4 W5: rollbackRejected="+rollback+" stalePostBlocked="+blocked);
        check(fenced.snapshot(complete).equals("0|0|0") && Alerts.tags.contains("pc4:wait:"+token(3)),"duplicate snapshot, D inventory alone does not cancel");
        check(NoticeDb.clocks.equals(submitted),"complete snapshot not an operation receipt");
        fenced.operation(8,"R",token(3),"ChatGPT","test");check(fenced.flags()==8 && Alerts.posts==prior,"stale R blocked");
        fenced.operation(100,"U",token(3),"ChatGPT","test");check(fenced.flags()==8 && Alerts.updates==1,"U at snapshot boundary blocked");
        fenced.operation(7,"D",token(3),null,null);fenced.operation(7,"D",token(3),null,null);
        check(fenced.flags()==0 && !Alerts.tags.contains("pc4:wait:"+token(3)),"older explicit pending D and replay converge");
        for(String bad:new String[]{"S3|test|200|1|2|A"+key+",A"+key,"S3|test|200|1|1|A"+token(201)}){
            try{fenced.snapshot(bad);throw new AssertionError("bad full inventory");}catch(IOException expected){}
        }
        check(fenced.snapshot(complete).equals("0|0|0"),"invalid inventory does not advance snapshot");
        second.operation(5,"W",token(5),"ChatGPT","test");check(second.flags()==0 && Alerts.tags.contains("pc3:wait:"+token(5)),"other PC same W5 allowed");
        ordered.operation(4,"D",key,null,null);
        for(int i=5;i<=33005;i+=2){ordered.operation(i,"W",token(i),"ChatGPT","test");ordered.operation(i+1,"D",token(i),null,null);}
        count=Alerts.posts;ordered.operation(1,"W",key,"ChatGPT","test");
        check(Alerts.posts==count && ordered.flags()==8 && ordered.snapshot("S3|test|33006|1|0|").equals("0|0|0"),"16501 tombstones compressed without revival");
        check(Alerts.tags.contains("pc3:wait:"+key),"watermarks isolated by PC");
        Link.Events tasks=Link.listeners.get(15);
        String question="任务 #0123abcd · 等待回答",approval="任务 #0123abcd · 待授权";
        tasks.operation(1,"W",token(1),"Cherry Studio",question);
        check(Alerts.lastTitle.endsWith(" · Cherry Studio") && Alerts.lastText.equals(question),"Cherry task label + question");
        tasks.operation(2,"W",token(2),"Codex",approval);
        check(Alerts.lastTitle.endsWith(" · Codex") && Alerts.lastText.equals(approval),"Codex task label + approval");
        tasks.operation(3,"W",token(3),"Cherry Studio",approval);
        check(tasks.snapshot("S3|test|3|1|3|A"+token(1)+",A"+token(2)+",A"+token(3)).equals("0|0|0"),"same short code, three separate requests");
        prior=Alerts.posts;tasks.operation(2,"W",token(2),"Codex",approval);
        check(tasks.flags()==0 && Alerts.posts==prior,"Codex lost ACK replay");
        tasks.operation(4,"R",token(2),"Cherry Studio",approval);
        check(tasks.flags()==8 && Alerts.posts==prior,"reject cross-source relabel");
        tasks.operation(5,"R",token(2),"Codex",question);
        check(tasks.flags()==8 && Alerts.posts==prior,"reject approval to question relabel");
        tasks.operation(6,"R",token(2),"Codex",approval);tasks.operation(6,"R",token(2),"Codex",approval);
        check(Alerts.posts==prior+1 && tasks.flags()==8,"explicit Codex reminder once");
        tasks.operation(7,"D",token(1),null,null);
        check(!Alerts.tags.contains("pc5:wait:"+token(1)) && Alerts.tags.contains("pc5:wait:"+token(2)) && Alerts.tags.contains("pc5:wait:"+token(3)),"withdraw only the Cherry question");
        scan(20,-1,null);check(rows().size()==8 && !Link.listeners.containsKey(20),"eighth allowed, ninth rejected");
        Link.listeners.get(6).retire("before-restart");
        Receiver.remove(service,row(1),false);service.onDestroy();Link.listeners.clear();start();waitFor(()->row(0).detail.equals("在线"));
        check(!row(1).enabled && row(1).name.equals("Office") && !Link.listeners.containsKey(2),"service restart restores only enabled records");
        waitFor(()->row(2).detail.equals("在线") && row(3).detail.equals("在线"));
        waitFor(()->row(5).detail.equals("在线"));tasks=Link.listeners.get(15);
        check(tasks.snapshot("S3|test|8|1|2|U"+token(2)+",U"+token(3)).equals("0|0|2") && Alerts.tags.contains("pc5:wait:"+token(2)),"unknown after PC restart does not cancel");
        tasks.operation(9,"R",token(2),"Codex","任务 #1234abcd · 待授权");
        check(tasks.flags()==8,"restarted service rejects changed task code");
        Alerts.tags.remove("pc5:wait:"+token(2));
        check(tasks.snapshot("S3|test|10|1|2|A"+token(2)+",A"+token(3)).equals("1|0|0"),"lost system card reported, not silently rebuilt");
        tasks.operation(11,"R",token(2),"Codex",approval);
        check(tasks.flags()==0 && Alerts.tags.contains("pc5:wait:"+token(2)),"user-triggered reminder restores missing card");
        waitFor(()->row(4).detail.equals("在线"));fenced=Link.listeners.get(14);
        try{fenced.snapshot("S3|test|99|1|0|");throw new AssertionError("snapshot rollback after restart");}catch(IOException expected){}
        fenced.operation(99,"W",token(99),"ChatGPT","test");check(fenced.flags()==8,"snapshot fence survives service restart");
        fenced.operation(101,"W",token(101),"ChatGPT","test");check(fenced.flags()==0 && Alerts.tags.contains("pc4:wait:"+token(101)),"future W allowed");
        fenced.operation(102,"D",token(101),null,null);
        ordered=Link.listeners.get(12);second=Link.listeners.get(13);
        ordered.operation(1,"W",key,"ChatGPT","test");second.operation(1,"W",key,"ChatGPT","test");
        check(ordered.flags()==8 && second.flags()==0,"restart with two PCs and independent replay fences");
        Link.Events live=Link.listeners.get(6);before=Alerts.posts;
        live.request("a","ChatGPT","test");check(live.flags()==0 && Alerts.posts==before,"service restart does not repost active token");
        live.request("before-restart","ChatGPT","test");check(live.flags()==8 && Alerts.posts==before,"tombstone survives service restart");
        Alerts.tags.remove("pc0:wait:a");live.request("a","ChatGPT","test");
        check(live.flags()==8 && Alerts.posts==before,"dismissed card not automatically rebuilt");
        Alerts.tags.add("pc0:wait:a");
        for(int i=2;i<=1024;i++){
            live.request("token"+i,"ChatGPT","test");if(live.flags()!=0)throw new AssertionError("premature capacity rejection");
            if(Arrays.asList(2,127,128,129,256,1000).contains(i))check(Alerts.tags.contains("pc0:wait:a"),"first retained at "+i);
        }
        live.request("overflow","ChatGPT","test");check(live.flags()==8,"live limit fails closed");
        live.retire("a");live.request("overflow","ChatGPT","test");check(live.flags()==0 && !Alerts.tags.contains("pc0:wait:a"),"retired releases live capacity");
        scan(21,1,store(1).revision());waitFor(()->row(1).enabled);
        check(rows().size()==8 && row(1).name.equals("Office") && store(1).read().equals(code(21)),"replacement works at capacity");
    }
    public static void main(String[] args)throws Exception{try{test();System.out.println("PASS "+checks+" service checks (JVM doubles)");}finally{if(service!=null)service.onDestroy();}}
}
