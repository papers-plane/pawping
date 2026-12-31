package dev.pawping;

import android.content.Context;
import android.database.Cursor;
import android.database.sqlite.*;

// Serialized by Receiver's slot ownership lock. No aliases, keys or message bodies.
final class NoticeDb extends SQLiteOpenHelper {
    NoticeDb(Context context){super(context,"waits.db",null,4);}
    public void onCreate(SQLiteDatabase db){
        createProgress(db);createSnapshots(db);
        db.execSQL("CREATE TABLE waits(peer TEXT NOT NULL, token TEXT NOT NULL, state INTEGER NOT NULL, binding TEXT NOT NULL DEFAULT '', PRIMARY KEY(peer,token))");
    }
    private void createProgress(SQLiteDatabase db){db.execSQL("CREATE TABLE progress(peer TEXT PRIMARY KEY, seq INTEGER NOT NULL)");}
    private void createSnapshots(SQLiteDatabase db){db.execSQL("CREATE TABLE snapshots(peer TEXT PRIMARY KEY, revision INTEGER NOT NULL)");}
    public void onUpgrade(SQLiteDatabase db,int from,int to){
        if(from<1 || from>3 || to!=4)throw new IllegalStateException("Unsupported wait ledger");
        if(from==1)createProgress(db);
        if(from<=2)createSnapshots(db);
        db.execSQL("ALTER TABLE waits ADD COLUMN binding TEXT NOT NULL DEFAULT ''");
    }
    long snapshot(String peer){return android.database.DatabaseUtils.longForQuery(getReadableDatabase(),"SELECT COALESCE(max(revision),0) FROM snapshots WHERE peer=?",new String[]{peer});}
    void snapshot(String peer,long revision){
        getWritableDatabase().execSQL("INSERT OR REPLACE INTO snapshots(peer,revision) VALUES (?,?)",new Object[]{peer,revision});
    }
    long last(String peer){return android.database.DatabaseUtils.longForQuery(getReadableDatabase(),"SELECT COALESCE(max(seq),0) FROM progress WHERE peer=?",new String[]{peer});}
    // One watermark replaces unbounded v3 tombstones. Legacy random tokens have no
    // causal order, so their old tombstones are retained, never expired on a timer.
    void advance(String peer,long seq,String drop){
        SQLiteDatabase db=getWritableDatabase();db.beginTransaction();
        try{
            db.execSQL("INSERT OR REPLACE INTO progress(peer,seq) VALUES (?,?)",new Object[]{peer,seq});
            if(drop!=null)db.delete("waits","peer=? AND token=?",new String[]{peer,drop});
            db.setTransactionSuccessful();
        }finally{db.endTransaction();}
    }
    java.util.Set<String> active(String peer){
        java.util.Set<String> ids=new java.util.HashSet<>();
        try(Cursor c=getReadableDatabase().rawQuery("SELECT token FROM waits WHERE peer=? AND state<>3",new String[]{peer})){
            while(c.moveToNext())ids.add(c.getString(0));
        }
        return ids;
    }
    int state(String peer,String token){
        try(Cursor c=getReadableDatabase().rawQuery("SELECT state FROM waits WHERE peer=? AND token=?",new String[]{peer,token})){
            return c.moveToFirst()?c.getInt(0):0;
        }
    }
    int size(String peer,boolean live){
        String query="SELECT count(*) FROM waits WHERE peer=?"+(live?" AND state<>3":"");
        return (int)android.database.DatabaseUtils.longForQuery(getReadableDatabase(),query,new String[]{peer});
    }
    String binding(String peer,String token){
        try(Cursor c=getReadableDatabase().rawQuery("SELECT binding FROM waits WHERE peer=? AND token=?",new String[]{peer,token})){
            return c.moveToFirst()?c.getString(0):"";
        }
    }
    void put(String peer,String token,int state){put(peer,token,state,"");}
    void put(String peer,String token,int state,String binding){
        getWritableDatabase().execSQL("INSERT OR REPLACE INTO waits(peer,token,state,binding) VALUES (?,?,?,?)",new Object[]{peer,token,state,binding});
    }
    void reject(String peer,String token){
        getWritableDatabase().delete("waits","peer=? AND token=? AND state=1",new String[]{peer,token});
    }
}
