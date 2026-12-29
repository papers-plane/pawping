package dev.pawping;

public class ReminderStatusTest {
    static int count;
    static void check(String result, String... fragments) {
        for (String f:fragments) {
            boolean absent=f.startsWith("!");
            if (result.contains(absent?f.substring(1):f)==absent)
                throw new AssertionError(f+" : "+result);
        }
        count++;
    }
    public static void main(String[] args) {
        check(ReminderStatus.describe(false,0,false,false,0,0,3,false),"未获允许","!勿扰");
        check(ReminderStatus.describe(true,0,false,false,0,0,3,false),"已关闭","!勿扰");
        check(ReminderStatus.describe(true,4,true,true,2,5,1,false),"未发现明显","!已响铃");
        check(ReminderStatus.describe(true,3,true,true,2,5,1,false),"未发现明显");
        check(ReminderStatus.describe(true,2,true,true,2,5,1,false),"优先级低");
        check(ReminderStatus.describe(true,4,false,true,2,5,1,false),"未设置声音","!默认");
        check(ReminderStatus.describe(true,4,true,false,2,5,1,false),"未开启振动");
        check(ReminderStatus.describe(true,4,true,true,2,5,1,true),"默认通知铃声为空");
        check(ReminderStatus.describe(true,4,true,true,0,0,2,false),"静音模式","通知音量为零","仅允许优先通知","!振动模式");
        check(ReminderStatus.describe(true,4,true,true,1,5,3,false),"振动模式","禁止所有打扰","!静音模式","!音量为零");
        check(ReminderStatus.describe(true,4,true,true,2,0,4,false),"通知音量为零","仅允许闹钟","!静音模式","!振动模式");
        check(ReminderStatus.describe(true,4,true,true,2,5,0,false),"无法确认勿扰状态");
        System.out.println(count+" reminder checks passed");
    }
}
