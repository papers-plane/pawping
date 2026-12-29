// Compiled ONLY in the disposable emulator fixture, never in src/ or the normal APK.
package dev.pawping;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.os.Bundle;
import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.net.Socket;

public final class PairFixture extends Main {
    public void onCreate(Bundle saved){
        super.onCreate(saved);
        int port=getIntent().getIntExtra("port",0);
        new Thread(()->{
            try(Socket s=new Socket("10.0.2.2",port)){
                s.setSoTimeout(8000);
                Bitmap bmp=BitmapFactory.decodeStream(s.getInputStream());
                int w=bmp.getWidth(),h=bmp.getHeight();int[] pixels=new int[w*h];
                bmp.getPixels(pixels,0,w,0,0,w,h);
                String pair=new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(new RGBLuminanceSource(w,h,pixels)))).getText();
                Link parsed=new Link(pair);parsed.socket.close();
                if(!parsed.remembered || !parsed.address.equals("10.0.2.2"))throw new IllegalArgumentException();
                runOnUiThread(()->connect(pair));
            }catch(Exception error){throw new IllegalStateException("Fixture failed",error);}
        }).start();
    }
}
