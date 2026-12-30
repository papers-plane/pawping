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
class Alerts {
    static final Set<String> tags=new HashSet<>();static boolean allowed=true;
    static void channel(Object n){} static int flags(Context c){return allowed?0:1;}
    static void clearDevice(Context c,int slot){tags.removeIf(t->t.startsWith("pc"+slot+":"));}
    static boolean post(Context c,String tag,String title,String text){if(allowed)tags.add(tag);return allowed;}
}
class Link {
    interface Events {void connected();void event(String app,String text)throws IOException;int flags();}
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
    static void test()throws Exception{
        start();add(1,0);add(2,1);
        check(rows().size()==2,"same address, independent PCs");
        check(Receiver.rename(service,0,"Home") && Receiver.rename(service,1,"Office"),"rename both");
        check(!Receiver.rename(service,0,"Office"),"duplicate alias refused");
        Link.Events old=Link.listeners.get(1),other=Link.listeners.get(2);
        old.event("ChatGPT","test");other.event("ChatGPT","test");other.event("ChatGPT","test");
        check(Alerts.tags.size()==2,"same app coalesces within a slot, not across PCs");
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
        for(int i=2;i<8;i++)add(10+i,i);
        scan(20,-1,null);check(rows().size()==8 && !Link.listeners.containsKey(20),"eighth allowed, ninth rejected");
        Receiver.remove(service,row(1),false);service.onDestroy();Link.listeners.clear();start();waitFor(()->row(0).detail.equals("在线"));
        check(!row(1).enabled && row(1).name.equals("Office") && !Link.listeners.containsKey(2),"service restart restores only enabled records");
        scan(21,1,store(1).revision());waitFor(()->row(1).enabled);
        check(rows().size()==8 && row(1).name.equals("Office") && store(1).read().equals(code(21)),"replacement works at capacity");
    }
    public static void main(String[] args)throws Exception{try{test();System.out.println("PASS "+checks+" service checks (JVM doubles)");}finally{if(service!=null)service.onDestroy();}}
}
