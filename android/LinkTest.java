package dev.pawping;
import com.google.zxing.*;
import com.google.zxing.qrcode.QRCodeReader;
import com.google.zxing.common.HybridBinarizer;
import javax.imageio.ImageIO;
import java.io.*;
public class LinkTest {
 public static void main(String[] args)throws Exception{
  java.awt.image.BufferedImage im=ImageIO.read(System.in);int w=im.getWidth(),h=im.getHeight();
  String qr=new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(w,h,im.getRGB(0,0,w,h,null,0,w))))).getText();
  System.out.println("QR decoded");
  if(args.length>0){
   Link first=new Link(qr);
   try{first.run(new Link.Events(){public void connected(){try{first.socket.close();}catch(IOException ex){throw new RuntimeException(ex);}} public void event(String a,String b)throws IOException{throw new IOException();}});}catch(IOException ex){if(!first.socket.isClosed())throw ex;}
  }
  final long start=System.nanoTime();
  boolean[] got={false};
  Link link=new Link(qr);
  link.run(new Link.Events(){public void connected(){System.out.println("TLS authenticated in "+(System.nanoTime()-start)/1000000+" ms");} public void event(String name,String msg)throws IOException{if(!name.equals("PawPing")||!msg.equals("连接测试"))throw new IOException();got[0]=true;System.out.println("UTF-8 event received");}});
  if(!got[0])throw new IOException("no event");
 }
}
