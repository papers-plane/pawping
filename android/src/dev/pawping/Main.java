package dev.pawping;
import android.app.*;
import android.content.*;
import android.hardware.Camera;
import android.os.*;
import android.widget.*;
import android.view.*;
import android.graphics.SurfaceTexture;
import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;

public class Main extends Activity implements TextureView.SurfaceTextureListener {
    Camera camera; TextureView preview;TextView state;boolean scanning;long next;
    final Handler handler=new Handler(Looper.getMainLooper());
    LinearLayout computers;
    String drawn="";
    final Runnable refresh=new Runnable(){public void run(){if(!scanning){render();if(!lastTest.contentEquals(testResult.getText()))testResult.setText(lastTest);}handler.postDelayed(this,1000);}};
    void render(){
        state.setText(Receiver.status);
        java.util.List<Receiver.Row> rows=Receiver.rows(this);
        StringBuilder key=new StringBuilder("list");
        for(Receiver.Row r:rows)key.append('|').append(r.slot).append(':').append(r.name).append(':').append(r.detail).append(r.saved).append(r.enabled);
        if(drawn.equals(key.toString()))return;
        drawn=key.toString();computers.removeAllViews();
        if(rows.isEmpty())label(computers,"在电脑上打开「连接手机」，勾选「记住配对」后开启局域网配对。每台电脑扫码一次。",15);
        for(Receiver.Row r:rows){
            LinearLayout card=new LinearLayout(this);card.setOrientation(LinearLayout.VERTICAL);
            int pad=(int)(12*getResources().getDisplayMetrics().density);
            android.graphics.drawable.GradientDrawable bg=new android.graphics.drawable.GradientDrawable();
            bg.setCornerRadius(pad);bg.setColor(0xffeef5f2);card.setBackground(bg);card.setPadding(pad,pad/2,pad,pad/2);
            LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);lp.bottomMargin=pad;computers.addView(card,lp);
            TextView heading=label(card,r.name,18);heading.setTextColor(0xff185f54);heading.setTypeface(null,android.graphics.Typeface.BOLD);
            label(card,r.detail,14);
            LinearLayout actions=new LinearLayout(this);card.addView(actions);
            action(actions,"改名",v->rename(r));
            if(r.saved)action(actions,r.enabled?"暂停":"恢复",v->{
                try{
                    if(r.enabled)Receiver.remove(this,r.slot,false);
                    else if(new SavedPair(this,r.slot).enable(true))Receiver.restore(this);
                    else toast("恢复失败");
                }catch(Exception e){toast("未能保存暂停状态");}
                render();
            });
            action(actions,r.saved?"忘记":"断开",v->new AlertDialog.Builder(this).setTitle("移除「"+r.name+"」？")
                .setMessage("只移除手机上的这一台。要让旧二维码失效，请在相应电脑上撤销配对。")
                .setNegativeButton("取消",null).setPositiveButton("确定移除",(d,w)->{
                    try{Receiver.remove(this,r.slot,true);}catch(Exception e){toast("移除失败，请重试");}render();
                }).show());
        }
    }
    void action(LinearLayout row,String text,View.OnClickListener click){
        Button b=new Button(this,null,android.R.attr.borderlessButtonStyle);b.setText(text);b.setTextColor(0xff185f54);b.setOnClickListener(click);
        row.addView(b,new LinearLayout.LayoutParams(0,-2,1));
    }
    void rename(Receiver.Row row){
        EditText input=new EditText(this);input.setSingleLine();input.setText(row.name);input.selectAll();
        input.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(18)});
        AlertDialog dialog=new AlertDialog.Builder(this).setTitle("电脑名称 · 仅此手机使用").setView(input)
            .setNegativeButton("取消",null).setPositiveButton("保存",null).show();
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v->{
            String name=input.getText().toString().trim();
            if(name.isEmpty() || name.matches(".*[\\p{Cc}\\p{Cf}].*")){input.setError("请输入有效名称");return;}
            if(!Receiver.rename(this,row.slot,name)){input.setError("名称重复或保存失败");return;}
            dialog.dismiss();render();
        });
    }
    TextView label(LinearLayout root,String s,int size){TextView t=new TextView(this);t.setTextSize(size);t.setText(s);t.setPadding(0,12,0,12);root.addView(t);return t;}
    void button(LinearLayout root,String text,View.OnClickListener l){Button b=new Button(this);b.setText(text);b.setOnClickListener(l);root.addView(b);}
    public void onCreate(Bundle saved){super.onCreate(saved);
        int gap=(int)(24*getResources().getDisplayMetrics().density);
        LinearLayout root=new LinearLayout(this);root.setOrientation(LinearLayout.VERTICAL);root.setPadding(gap,gap*2,gap,gap*2);
        label(root,"PawPing",28);state=label(root,Receiver.status,18);
        ScrollView scroll=new ScrollView(this);options=scroll;root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout panel=new LinearLayout(this);panel.setOrientation(LinearLayout.VERTICAL);scroll.addView(panel);
        label(panel,"我的电脑  ·  仅连接获准的可信内网",15);
        button(panel,"扫码添加电脑",v->ask());
        computers=new LinearLayout(this);computers.setOrientation(LinearLayout.VERTICAL);panel.addView(computers);
        label(panel,"通知与声音",17);
        diagnostics=label(panel,"",15);
        button(panel,"启用声振提醒并测试（3 秒后）",v->test());
        button(panel,"工作提醒设置 · 悬浮与声音",v->settings());
        testResult=label(panel,lastTest,14);
        label(panel,"本机测试无需连接电脑。提醒遵循手机的音量和勿扰设置。",14);
        preview=new TextureView(this);preview.setSurfaceTextureListener(this);root.addView(preview,new LinearLayout.LayoutParams(-1,0,1));preview.setVisibility(View.GONE);setContentView(root);
    }
    View options;TextView diagnostics,testResult;
    static String lastTest="";
    static long nextTest;
    void test(){
        NotificationManager nm=getSystemService(NotificationManager.class);
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=0){requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"},3);return;}
        if(!nm.areNotificationsEnabled() || Alerts.channel(nm).getImportance()==0){settings();return;}
        if(SystemClock.elapsedRealtime()<nextTest)return;
        Alerts.enable(nm);diagnostics.setText(Alerts.describe(this));
        nextTest=SystemClock.elapsedRealtime()+4000;
        toast("3 秒后发送本机提醒，可以切到其他应用");
        testResult.setText(lastTest="等待发送本机通知…");
        Context ctx=getApplicationContext();handler.postDelayed(()->{
            try {
                lastTest=Alerts.post(ctx,"PawPing","本机测试 · 工作提醒使用同一通知通道")
                    ? "已请求系统发送通知，无法确认实际响铃或振动。" : "未发送：请检查通知权限和工作提醒通道。";
            } catch(SecurityException denied){lastTest="系统拒绝发送通知，请检查通知权限。";}
            testResult.setText(lastTest);
            diagnostics.setText(Alerts.describe(ctx));
        },3000);
    }
    void settings(){
        NotificationManager nm=getSystemService(NotificationManager.class);
        Intent i=new Intent("android.settings.APP_NOTIFICATION_SETTINGS").putExtra("android.provider.extra.APP_PACKAGE",getPackageName());
        if(nm.areNotificationsEnabled())try{
            startActivity(new Intent("android.settings.CHANNEL_NOTIFICATION_SETTINGS").putExtras(i).putExtra("android.provider.extra.CHANNEL_ID",Alerts.channel(nm).getId()));return;
        }catch(ActivityNotFoundException ignored){}
        startActivity(i);
    }
    void ask(){
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=0){requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"},1);return;}
        if(!getSystemService(NotificationManager.class).areNotificationsEnabled()){toast("请在系统设置允许通知");return;}
        if(checkSelfPermission("android.permission.CAMERA")!=0){requestPermissions(new String[]{"android.permission.CAMERA"},2);return;}
        scanning=true;options.setVisibility(View.GONE);preview.setVisibility(View.VISIBLE);state.setText("将电脑二维码对准下方画面中央");if(preview.isAvailable())open();
    }
    public void onRequestPermissionsResult(int id,String[] names,int[] results){super.onRequestPermissionsResult(id,names,results);if(results.length>0&&results[0]==0){if(id==3)test();else ask();}else if(id==3)settings();else toast("需要通知和扫码权限，请在系统设置中允许");}
    void toast(String msg){Toast.makeText(this,msg,Toast.LENGTH_LONG).show();}
    void open(){if(camera!=null||!scanning)return;
        try{camera=Camera.open();Camera.Parameters p=camera.getParameters();
            if(p.getSupportedFocusModes().contains("continuous-picture"))p.setFocusMode("continuous-picture");
            Camera.Size best=null;for(Camera.Size sz:p.getSupportedPreviewSizes())if(best==null||Math.abs(sz.width-1280)<Math.abs(best.width-1280))best=sz;
            p.setPreviewSize(best.width,best.height);camera.setParameters(p);camera.setDisplayOrientation(90);camera.setPreviewTexture(preview.getSurfaceTexture());
            camera.setPreviewCallback((data,c)->{
                if(!scanning||data==null||SystemClock.elapsedRealtime()<next)return;next=SystemClock.elapsedRealtime()+400;
                Camera.Size s=c.getParameters().getPreviewSize();String code;
                try{code=new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(new PlanarYUVLuminanceSource(data,s.width,s.height,0,0,s.width,s.height,false)))).getText();}
                catch(Exception ignored){return;}
                try{new Link(code).socket.close();}catch(Exception bad){toast("请扫 PawPing 局域网配对码");next+=2000;return;}
                release();
                if(code.startsWith("PP2|"))new AlertDialog.Builder(this).setTitle("记住这台电脑？")
                    .setMessage("仅限可信电脑。首次连接成功后加密保存配对，开机后尝试重连，并向电脑报告通知、勿扰和声振限制。可随时暂停或忘记。")
                    .setNegativeButton("取消",null).setPositiveButton("记住并连接",(d,w)->connect(code)).show();
                else connect(code);
            });camera.startPreview();
        }catch(Exception ex){release();toast("无法打开摄像头，请检查相机权限");}
    }
    void release(){scanning=false;if(camera!=null){camera.setPreviewCallback(null);camera.release();camera=null;}options.setVisibility(View.VISIBLE);preview.setVisibility(View.GONE);}
    void connect(String code){startForegroundService(new Intent(this,Receiver.class).putExtra("pair",code));}
    public void onResume(){super.onResume();Receiver.restore(this);diagnostics.setText(Alerts.describe(this));handler.post(refresh);}
    public void onPause(){handler.removeCallbacks(refresh);release();super.onPause();}
    public void onSurfaceTextureAvailable(SurfaceTexture t,int w,int h){open();}
    public boolean onSurfaceTextureDestroyed(SurfaceTexture t){release();return true;}
    public void onSurfaceTextureSizeChanged(SurfaceTexture t,int w,int h){} public void onSurfaceTextureUpdated(SurfaceTexture t){}
}
