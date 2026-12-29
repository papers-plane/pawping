package dev.pawping;

// Pure policy: use Android's public importance, ringer mode and interruption filter values.
final class ReminderStatus {
    static String describe(boolean allowed, int importance, boolean sound, boolean vibration,
                           int mode, int volume, int filter, boolean defaultSilent) {
        if (!allowed) return "PawPing 通知未获允许，请在系统设置中开启通知。";
        if (importance == 0) return "工作提醒通道已关闭，请在工作提醒设置中开启。";
        StringBuilder reasons = new StringBuilder();
        if (filter == 2) reasons.append("\n勿扰模式：仅允许优先通知");
        else if (filter == 3) reasons.append("\n勿扰模式：禁止所有打扰");
        else if (filter == 4) reasons.append("\n勿扰模式：仅允许闹钟");
        else if (filter != 1) reasons.append("\n无法确认勿扰状态");
        if (mode == 0) reasons.append("\n手机处于静音模式");
        else if (mode == 1) reasons.append("\n手机处于振动模式");
        if (volume == 0) reasons.append("\n通知音量为零");
        if (importance < 3) reasons.append("\n工作提醒通道优先级低");
        if (!sound) reasons.append("\n工作提醒通道未设置声音");
        else if (defaultSilent) reasons.append("\n系统默认通知铃声为空");
        if (!vibration) reasons.append("\n工作提醒通道未开启振动");
        return reasons.length() == 0 ? "通知已允许，未发现明显的声振限制。"
            : "通知已允许，但声音或振动可能受限：" + reasons;
    }
}
