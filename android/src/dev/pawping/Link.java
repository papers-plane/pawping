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
        default int flags(){return 0;}
    }
    void run(Events events) throws Exception {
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
            Writer w=new OutputStreamWriter(tls.getOutputStream(),"UTF-8");w.write(key+"\n");w.flush();
            if(!"OK".equals(r.readLine()))throw new IOException("No confirmation");
            events.connected();String line;
            while((line=r.readLine())!=null){
                if(!line.equals("PING")){
                    String[] pair=line.split("\\|",2);
                    if(pair.length!=2 || !pair[0].matches("ChatGPT|Cherry Studio|PawPing") || line.length()>160)throw new IOException();
                    events.event(pair[0],pair[1]);
                }
                w.write("ACK\n");
                if(remembered){w.write('A'+events.flags());w.write('\n');}
                w.flush();
            }
        }finally{socket.close();}
    }
}
