package dev.pawping;
import java.io.*;
import java.net.*;
import java.security.*;
import java.security.cert.*;
import javax.net.ssl.*;
import java.util.Base64;

final class Link {
    final String address,key; final int port; final byte[] pin;
    final boolean remembered;
    final Socket socket=new Socket();
    Link(String data) throws IOException {
        String[] p=data.split("\\|",-1);
        remembered=p[0].equals("PP2");
        if(p.length!=5 || (!remembered && !p[0].equals("PP1")) || !p[1].matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}") || !InetAddress.getByName(p[1]).isSiteLocalAddress())throw new IOException("LAN only");
        address=p[1];port=Integer.parseInt(p[2]);pin=Base64.getDecoder().decode(p[3]);key=p[4];
        if(port<1024||port>65535||pin.length!=32||Base64.getDecoder().decode(key).length!=32)throw new IOException("Invalid pairing");
    }
    interface Events {
        void connected();
        void event(String app,String message) throws IOException;
        default boolean taskOnly(){return false;}
        default boolean ordered(){return false;}
        default void fallback(){}
        default void operation(long order,String action,String id,String app,String text)throws IOException{throw new IOException();}
        default String snapshot(String frame)throws IOException{throw new IOException();}
        default boolean scoped(){return false;}
        default void request(String id,String app,String message)throws IOException{throw new IOException();}
        default void retire(String id)throws IOException{throw new IOException();}
        default int flags(){return 0;}
    }
    void run(Events events) throws Exception {
        if(events.taskOnly() && (!remembered || !events.ordered()))throw new IOException();
        SSLContext ctx=SSLContext.getInstance("TLSv1.2");
        ctx.init(null,new TrustManager[]{new X509TrustManager(){
            public X509Certificate[] getAcceptedIssuers(){return new X509Certificate[0];}
            public void checkClientTrusted(X509Certificate[] c,String a)throws CertificateException{throw new CertificateException();}
            public void checkServerTrusted(X509Certificate[] c,String a)throws CertificateException{
                try{if(c==null||c.length==0||!MessageDigest.isEqual(pin,MessageDigest.getInstance("SHA-256").digest(c[0].getEncoded())))throw new CertificateException("Pin mismatch");}
                catch(NoSuchAlgorithmException ex){throw new CertificateException(ex);}
            }
        }},null);
        socket.connect(new InetSocketAddress(address,port),5000);
        try(SSLSocket tls=(SSLSocket)ctx.getSocketFactory().createSocket(socket,address,port,true)){
            tls.setSoTimeout(28000);tls.setEnabledProtocols(new String[]{"TLSv1.2"});tls.startHandshake();
            BufferedReader r=new BufferedReader(new InputStreamReader(tls.getInputStream(),"UTF-8"));
            boolean ordered=remembered && events.ordered();
            Writer w=new OutputStreamWriter(tls.getOutputStream(),"UTF-8");
            try{
                w.write((ordered?"!3|":"")+key+"\n");w.flush();
                if(!"OK".equals(r.readLine()))throw new IOException("No confirmation");
            }catch(IOException failed){if(ordered)events.fallback();throw failed;}
            events.connected();String line;
            while((line=r.readLine())!=null){
                boolean ping=line.equals("PING");String summary=null;
                if(ordered && line.startsWith("S3|")){
                    if(line.length()>36000 || !line.startsWith("S3|"+Base64.getEncoder().encodeToString(pin)+"|"))throw new IOException();
                    summary=events.snapshot(line);
                }else if(ordered && line.startsWith("N3|")){
                    operation(line,events);
                }else if(!ping && events.taskOnly())throw new IOException();
                else if(remembered && events.scoped() && line.matches("DROP\\|[a-f0-9]{32}")){
                    events.retire(line.substring(5));
                }else if(remembered && events.scoped() && !ordered && line.startsWith("WAIT|")){
                    String[] p=line.split("\\|",4);
                    if(p.length!=4 || line.length()>200 || !p[1].matches("[a-f0-9]{32}") || !p[2].matches("ChatGPT|Cherry Studio"))throw new IOException();
                    events.request(p[1],p[2],p[3]);
                }else if(!ping){
                    String[] pair=line.split("\\|",2);
                    if(pair.length!=2 || !pair[0].matches("ChatGPT|Cherry Studio|PawPing") || line.length()>160)throw new IOException();
                    events.event(pair[0],pair[1]);
                }
                w.write("ACK\n");
                if(remembered){w.write('A'+(events.flags()|(ping && events.scoped()?8:0)));w.write('\n');}
                if(summary!=null)w.write(summary+"\n");
                w.flush();
            }
        }finally{socket.close();}
    }
    // R4.8 task cards require an ordered transport and never carry user content.
    static void operation(String line,Events events)throws IOException{
        String[] p=line.split("\\|",6);
        if(line.length()>230 || p.length<4 || !p[0].equals("N3") || !p[1].matches("[1-9][0-9]{0,18}") || !p[3].matches("x[a-f0-9]{31}"))throw new IOException();
        boolean drop=p[2].equals("D");
        if(drop?p.length!=4:p.length!=6 || !p[2].matches("W|R|U"))throw new IOException();
        if(!drop){
            if(events.taskOnly() || p[4].equals("Codex") || p[5].startsWith("任务 #")){
                if(!p[4].matches("Codex|Cherry Studio") || !p[5].matches("任务 #[A-Za-z0-9_-]{4,16} · (等待回答|待授权)"))throw new IOException();
            }else if(!p[4].matches("ChatGPT|Cherry Studio"))throw new IOException();
        }
        long seq;
        try{seq=Long.parseLong(p[1]);}catch(NumberFormatException invalid){throw new IOException();}
        events.operation(seq,p[2],p[3],drop?null:p[4],drop?null:p[5]);
    }
}
