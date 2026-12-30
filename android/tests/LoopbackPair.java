package dev.pawping;

import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.awt.image.BufferedImage;
import java.io.*;
import java.lang.reflect.Field;
import java.net.*;
import java.util.Base64;
import javax.imageio.ImageIO;

// Host JVM only. Keep production private-IP validation and TLS pinning intact.
// Redirect the fixture's emulator address to the listener on this machine, not the LAN.
public final class LoopbackPair {
    private static final class LocalSocket extends Socket {
        public void connect(SocketAddress address,int timeout)throws IOException{
            InetSocketAddress endpoint=(InetSocketAddress)address;
            if(!endpoint.getAddress().getHostAddress().equals("10.0.2.2"))throw new IOException("Unexpected test address");
            super.connect(new InetSocketAddress("127.0.0.1",endpoint.getPort()),timeout);
        }
    }
    public static void main(String[] args)throws Exception{
        BufferedImage im=ImageIO.read(Base64.getDecoder().wrap(System.in));int w=im.getWidth(),h=im.getHeight();
        BinaryBitmap image=new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(w,h,im.getRGB(0,0,w,h,null,0,w))));
        Link link=new Link(new QRCodeReader().decode(image).getText());
        if(!link.remembered)throw new AssertionError("PP2 required");
        Field socket=Link.class.getDeclaredField("socket");socket.setAccessible(true);link.socket.close();socket.set(link,new LocalSocket());
        if(!(link.socket instanceof LocalSocket))throw new AssertionError("Loopback-only socket required");
        boolean holding=args[0].equals("hold");int[] received={0};
        link.run(new Link.Events(){
            public void connected(){}
            public void event(String app,String text)throws IOException{
                if(!app.equals(holding?"ChatGPT":"PawPing") || !text.equals(holding?"独立连接测试":"自动重连验证"))throw new IOException("Unexpected event");
                received[0]++;
            }
            public int flags(){return 0;} // protocol fixture, not an Android system notification
        });
        if(received[0]!=1)throw new AssertionError("Expected one event");
    }
}
