package dev.pawping;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.IOException;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

final class SavedPair {
    private static final String ALIAS="PawPing.pair";
    private static SharedPreferences prefs(Context c){return c.getSharedPreferences("pair",Context.MODE_PRIVATE);}
    static boolean exists(Context c){return prefs(c).contains("data");}
    static boolean enabled(Context c){return exists(c) && prefs(c).getBoolean("enabled",false);}
    static boolean enable(Context c,boolean value){return prefs(c).edit().putBoolean("enabled",value).commit();}
    private static KeyStore store() throws Exception {
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");ks.load(null);return ks;
    }
    static void save(Context c,String pair) throws Exception {
        SecretKey key=(SecretKey)store().getKey(ALIAS,null);
        if(key==null){
            KeyGenerator gen=KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
            gen.init(new KeyGenParameterSpec.Builder(ALIAS,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
            key=gen.generateKey();
        }
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");cipher.init(Cipher.ENCRYPT_MODE,key);
        String data=Base64.encodeToString(cipher.doFinal(pair.getBytes("UTF-8")),Base64.NO_WRAP);
        if(!prefs(c).edit().putString("data",data).putString("iv",Base64.encodeToString(cipher.getIV(),Base64.NO_WRAP))
            .putBoolean("enabled",true).commit())throw new IOException();
    }
    static String read(Context c) throws Exception {
        SharedPreferences p=prefs(c);
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE,store().getKey(ALIAS,null),new GCMParameterSpec(128,Base64.decode(p.getString("iv",""),Base64.NO_WRAP)));
        return new String(cipher.doFinal(Base64.decode(p.getString("data",""),Base64.NO_WRAP)),"UTF-8");
    }
    static void forget(Context c) throws Exception {
        store().deleteEntry(ALIAS);
        if(!prefs(c).edit().clear().commit())throw new IOException();
    }
}
