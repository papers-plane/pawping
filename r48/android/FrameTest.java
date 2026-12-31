package dev.pawping;

import java.io.IOException;

// Calls the production parser without creating any socket, credential or Android profile.
public final class FrameTest implements Link.Events {
    static final String ID="x0000000000000010123456789abcdef";
    static final String W="N3|1|W|"+ID+"|";
    int accepted, rejected;
    public boolean taskOnly(){return true;}
    public void connected(){throw new AssertionError();}
    public void event(String app,String text){throw new AssertionError();}
    public void operation(long seq,String action,String id,String app,String text){
        if(!id.equals(ID) || seq<=0 || action.equals("D")!=(app==null && text==null))throw new AssertionError();
        accepted++;
    }
    void reject(String frame){
        try{Link.operation(frame,this);throw new AssertionError("invalid frame accepted");}
        catch(IOException expected){rejected++;}
    }
    public static void main(String[] args)throws Exception{
        FrameTest test=new FrameTest();
        for(String source:new String[]{"Cherry Studio","Codex"}){
            for(String kind:new String[]{"等待回答","待授权"}){
                String body=source+"|任务 #abcd0123 · "+kind;
                Link.operation(W+body,test);
                Link.operation("N3|2|R|"+ID+"|"+body,test);
            }
        }
        Link.operation("N3|3|D|"+ID,test);
        for(String bad:new String[]{"ChatGPT|任务 #abcd0123 · 待授权","Cherry Studio|free text","Codex|free text",
            "Codex|任务 #aaa · 待授权","Codex|任务 #12345678901234567 · 待授权","Codex|任务 #abcd · 继续",
            "Cherry Studio|任务 #abcd · 未知交互","Cherry Studio|任务 #abcd · 待授权|extra","Codex|任务 #abcd · 等待回答\nextra"})test.reject(W+bad);
        test.reject("N3|4|D|"+ID+"|extra");test.reject("N3|9999999999999999999|D|"+ID);
        if(test.accepted!=9 || test.rejected!=11)throw new AssertionError();
        System.out.println("PASS real N3 parser: 9 accepted, 11 malformed/unsafe payloads rejected");
    }
}
