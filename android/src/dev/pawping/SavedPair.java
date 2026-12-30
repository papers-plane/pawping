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

// Slot zero uses the original 0.5 store and alias. No plaintext migration or key copying.
final class SavedPair {
    static final int LIMIT=8;
    final int slot;
    private final String alias;
    private final SharedPreferences prefs;
    SavedPair(Context c,int index){
        if(index<0 || index>=LIMIT)throw new IllegalArgumentException();
        slot=index;
        String suffix=index==0?"":"."+index;
        alias="PawPing.pair"+suffix;
        prefs=c.getSharedPreferences("pair"+suffix,Context.MODE_PRIVATE);
    }
    boolean exists(){return prefs.contains("data");}
    boolean enabled(){return exists() && prefs.getBoolean("enabled",false);}
    boolean enable(boolean value){return exists() && prefs.edit().putBoolean("enabled",value).commit();}
    String name(){return prefs.getString("name","电脑 "+(slot+1));}
    boolean rename(String value){return exists() && prefs.edit().putString("name",value).commit();}
    private static KeyStore store() throws Exception {
        KeyStore ks=KeyStore.getInstance("AndroidKeyStore");ks.load(null);return ks;
    }
    void save(String pair,String name) throws Exception {
        if(exists())throw new IOException("Occupied slot");
        SecretKey key=(SecretKey)store().getKey(alias,null);
        if(key==null){
            KeyGenerator gen=KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
            gen.init(new KeyGenParameterSpec.Builder(alias,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
            key=gen.generateKey();
        }
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");cipher.init(Cipher.ENCRYPT_MODE,key);
        String data=Base64.encodeToString(cipher.doFinal(pair.getBytes("UTF-8")),Base64.NO_WRAP);
        if(!prefs.edit().putString("data",data).putString("iv",Base64.encodeToString(cipher.getIV(),Base64.NO_WRAP))
            .putString("name",name).putBoolean("enabled",true).commit())throw new IOException();
    }
    String read() throws Exception {
        Cipher cipher=Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE,store().getKey(alias,null),new GCMParameterSpec(128,Base64.decode(prefs.getString("iv",""),Base64.NO_WRAP)));
        return new String(cipher.doFinal(Base64.decode(prefs.getString("data",""),Base64.NO_WRAP)),"UTF-8");
    }
    void forget() throws Exception {
        store().deleteEntry(alias);
        if(!prefs.edit().clear().commit())throw new IOException();
    }
}
