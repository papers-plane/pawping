package dev.pawping;

import android.content.Intent;
import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.awt.image.BufferedImage;
import java.io.*;
import java.util.Base64;
import javax.imageio.ImageIO;

// Real Receiver.Peer, Link and TLS; same storage and Android doubles as ReceiverTest.
public final class Loss {
    public static void main(String[] args)throws Exception{
        BufferedReader pipe=new BufferedReader(new InputStreamReader(System.in,"US-ASCII"));
        BufferedImage im=ImageIO.read(new ByteArrayInputStream(Base64.getDecoder().decode(pipe.readLine())));
        int w=im.getWidth(),h=im.getHeight();
        BinaryBitmap image=new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(w,h,im.getRGB(0,0,w,h,null,0,w))));
        String scan=new QRCodeReader().decode(image).getText();
        Receiver receiver=new Receiver();receiver.onCreate();
        try{
            receiver.onStartCommand(new Intent(receiver,Receiver.class).putExtra("pair",scan),0,1);
            pipe.readLine();
        }finally{receiver.onDestroy();}
    }
}
