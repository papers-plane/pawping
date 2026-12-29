package dev.pawping;

import android.content.*;

public final class Boot extends BroadcastReceiver {
    public void onReceive(Context ctx,Intent intent){
        if(Intent.ACTION_BOOT_COMPLETED.equals(intent.getAction()))Receiver.restore(ctx);
    }
}
