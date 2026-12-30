param([ValidateSet('Monitoring','Paused')][string]$Measure,
      [ValidateRange(10,3600)][int]$Samples=30)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class LocalTest {
    delegate bool Visitor(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor cb,IntPtr param);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int size);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")] static extern IntPtr ReadRow(IntPtr hwnd,int msg,IntPtr index,StringBuilder text);
    // WinForms can expose the list but not its items through UI Automation.
    public static bool HasEvent(IntPtr list,string suffix){
        int count=SendMessage(list,0x018B,IntPtr.Zero,IntPtr.Zero).ToInt32(); // LB_GETCOUNT
        var text=new StringBuilder(4096);
        for(int i=0;i<count;i++){
            int length=SendMessage(list,0x018A,(IntPtr)i,IntPtr.Zero).ToInt32(); // LB_GETTEXTLEN
            if(length<0 || length>=text.Capacity)continue;
            if(ReadRow(list,0x0189,(IntPtr)i,text).ToInt32()>=0 && text.ToString().EndsWith(suffix,StringComparison.Ordinal))return true;
        }
        return false;
    }
    // MainWindowHandle may be zero when minimized or refer to the always-on-top pet.
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr mode);
    public static void Press(IntPtr h,int x,int y){
        var before=SetThreadDpiAwarenessContext((IntPtr)(-4));
        try {
            Rect r;
            if(!GetClientRect(h,out r) || r.Right<1 || r.Bottom<1)throw new Exception("No settings client area");
            int cx=(int)Math.Round(x*r.Right/1054.0),cy=(int)Math.Round(y*r.Bottom/666.0);
            var point=(IntPtr)(cx+(cy<<16));
            SendMessage(h,0x201,(IntPtr)1,point);SendMessage(h,0x202,IntPtr.Zero,point);
        } finally { if(before!=IntPtr.Zero)SetThreadDpiAwarenessContext(before); }
    }
    public static IntPtr Panel(int processId,bool settings=false){
        IntPtr result=IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd,IntPtr param){
            int pid;GetWindowThreadProcessId(hwnd,out pid);
            if(pid==processId){
                var title=new StringBuilder(160);GetWindowText(hwnd,title,title.Capacity);
                if(settings ? title.ToString()=="PawPing · 设置" && IsWindowVisible(hwnd) : title.ToString().StartsWith("PawPing  ",StringComparison.Ordinal)){result=hwnd;return false;}
            }
            return true;
        },IntPtr.Zero);
        return result;
    }
}
'@
& (Join-Path $PSScriptRoot 'build.cmd') smoke
if($LASTEXITCODE){throw 'Smoke host build failed'}
$exe=Join-Path $PSScriptRoot 'bin\SmokeHost.exe'
$run=[guid]::NewGuid().ToString('N')
$profilePath=Join-Path ([IO.Path]::GetTempPath()) "PawPingSmoke-$run"
$null=New-Item -ItemType Directory -Path $profilePath
$p=Start-Process $exe -ArgumentList $run -WindowStyle Normal -PassThru
try {
  [void]$p.WaitForInputIdle(5000)
  $limit=[DateTime]::UtcNow.AddSeconds(8)
  do {
    $handle=[LocalTest]::Panel($p.Id)
    if($handle -ne [IntPtr]::Zero){break}
    Start-Sleep -Milliseconds 100
  } while(!$p.HasExited -and [DateTime]::UtcNow -lt $limit)
  if($handle -eq [IntPtr]::Zero){throw 'Panel not found'}
  [void][LocalTest]::ShowWindowAsync($handle,9)
  Start-Sleep -Milliseconds 500
  $root=[System.Windows.Automation.AutomationElement]::FromHandle($handle)
  # Only walk the panel started by this script. Re-query on page changes; handles are created lazily.
  function Visible-Controls {
    $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | Where-Object {!$_.Current.IsOffscreen}
  }
  function Button-ByLabel($label) {
    $deadline=[DateTime]::UtcNow.AddSeconds(3)
    do {
      $matchesFound=@(Visible-Controls | Where-Object {$_.Current.ClassName -like '*BUTTON*' -and $_.Current.Name -eq $label})
      if($matchesFound.Count -eq 1){return $matchesFound[0]}
      Start-Sleep -Milliseconds 100
    } while([DateTime]::UtcNow -lt $deadline)
    throw "Expected one visible button: $label"
  }
  function Click-Button($label) {
    $button=Button-ByLabel $label
    if(!$button.Current.IsEnabled){throw "Disabled: $label"}
    [void][LocalTest]::SendMessage($button.Current.NativeWindowHandle,245,0,0)
  }
  function Measure-Background($state) {
    # Minimize only the test process. Its Resize handler hides the panel but keeps the pet.
    [void][LocalTest]::ShowWindowAsync($handle,6)
    Start-Sleep -Seconds 3
    if([LocalTest]::IsWindowVisible($handle)){throw 'Panel was not hidden'}
    $p.Refresh();$cpu=$p.TotalProcessorTime;$watch=[Diagnostics.Stopwatch]::StartNew()
    $sampleCount=$Samples
    $handlesStart=$p.HandleCount
    $samples=for($i=0;$i -lt $sampleCount;$i++) {
      Start-Sleep -Milliseconds 1000
      $p.Refresh()
      if($p.HasExited -or [LocalTest]::IsWindowVisible($handle)){throw 'Interrupted measurement'}
      [PSCustomObject]@{Resident=$p.WorkingSet64/1MB;Private=$p.PrivateMemorySize64/1MB}
    }
    $ms=$watch.Elapsed.TotalMilliseconds;$used=($p.TotalProcessorTime-$cpu).TotalMilliseconds
    'Samples={0}, handles={1} -> {2}' -f $sampleCount,$handlesStart,$p.HandleCount
    $ws=$samples | Measure-Object -Property Resident -Average -Maximum
    $privateBytes=$samples | Measure-Object -Property Private -Average
    '{0}: {1:F1}s, CPU_ms={2:F1}, total_CPU={3:F3}% on {4} logical CPUs, working_set_avg={5:F1} MiB, sampled_max={6:F1} MiB, private_avg={7:F1} MiB' -f $state,($ms/1000),$used,(100*$used/$ms/[Environment]::ProcessorCount),[Environment]::ProcessorCount,$ws.Average,$ws.Maximum,$privateBytes.Average
  }
  [void](Button-ByLabel '暂停监控')
  if($Measure){
    # Separate processes give each measurement a clean startup. Do not attempt to restore a hidden WinForms panel via SW_RESTORE.
    if($Measure -eq 'Paused'){Click-Button '暂停监控'; [void](Button-ByLabel '继续监控')}
    Measure-Background $Measure
  } else {
  if(@(Visible-Controls | Where-Object {$_.Current.ClassName -like '*LISTBOX*'}).Count){throw 'History visible on home screen'}
  [void][LocalTest]::ShowWindowAsync($handle,6)
  Start-Sleep -Milliseconds 400
  if([LocalTest]::IsWindowVisible($handle)){throw 'First panel did not hide'}
  $second=Start-Process $exe -ArgumentList $run -PassThru
  try {
    if(!$second.WaitForExit(5000) -or $second.ExitCode -ne 0){throw 'Second process did not exit'}
    $deadline=[DateTime]::UtcNow.AddSeconds(4)
    while(![LocalTest]::IsWindowVisible($handle) -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 80}
    if($p.HasExited -or [LocalTest]::Panel($p.Id) -ne $handle -or ![LocalTest]::IsWindowVisible($handle)){throw 'Original panel not restored'}
    $root=[System.Windows.Automation.AutomationElement]::FromHandle($handle)
    Click-Button '关于'
    Click-Button '返回'
    'PASS second launch restores original panel, opens About and exits secondary process'
  } finally {
    if(!$second.HasExited){
      $extra=[LocalTest]::Panel($second.Id)
      if($extra -ne [IntPtr]::Zero){[void][LocalTest]::PostMessage($extra,16,0,0)}
    }
  }
  Click-Button '暂停监控'
  [void](Button-ByLabel '继续监控')
  Click-Button '设置'
  $deadline=[DateTime]::UtcNow.AddSeconds(4)
  do {
    $view=[LocalTest]::Panel($p.Id,$true)
    if($view -ne [IntPtr]::Zero){break}
    Start-Sleep -Milliseconds 75
  } while([DateTime]::UtcNow -lt $deadline)
  if($view -eq [IntPtr]::Zero){throw 'Six-page settings window not found'}
  # Custom-drawn controls: sidebar > 消息提醒 > 更多提醒设置. Only target our own HWND.
  [LocalTest]::Press($view,80,197)
  [LocalTest]::Press($view,933,611)
  if([LocalTest]::IsWindowVisible($view)){throw 'Advanced settings did not close the surface'}
  Click-Button '测试本机提醒'
  Click-Button '返回'
  Click-Button '继续监控'
  [void](Button-ByLabel '暂停监控')
  Click-Button '活动记录'
  $list=@(Visible-Controls | Where-Object {$_.Current.ClassName -like '*LISTBOX*'})
  if($list.Count -ne 1){throw 'Event list not found'}
  foreach($line in '手动暂停','测试 · 已请求本机提醒：本机通知测试，不是真实任务','重新监控，不补发旧通知'){
    if(![LocalTest]::HasEvent($list[0].Current.NativeWindowHandle,$line)){throw "Missing event: $line"}
  }
  Click-Button '返回'
  'PASS home, pause, settings, local request, resume, activity log'
  $entry=@(Visible-Controls | Where-Object {$_.Current.ClassName -like '*BUTTON*' -and $_.Current.Name -in '连接手机','管理连接'})
  if($entry.Count -ne 1){throw 'Phone entry missing'}
  Click-Button $entry[0].Current.Name
  [void](Button-ByLabel '返回')
  if(@(Visible-Controls | Where-Object {$_.Current.Name -in '开启局域网配对','重试原地址'}).Count -ne 1){throw 'Pairing guide missing'}
  Click-Button '返回'
  [void](Button-ByLabel '暂停监控')
  'PASS phone guide without starting network service'
  }
} finally {
  if(!$p.HasExited){
    $panel=[LocalTest]::Panel($p.Id)
    if($panel -ne [IntPtr]::Zero){[void][LocalTest]::PostMessage($panel,16,0,0)}
    if(!$p.WaitForExit(5000)){Write-Error 'Panel did not exit after WM_CLOSE'}
  }
  if($p.HasExited){Remove-Item -LiteralPath $profilePath -Recurse -Force}
}
if($p.ExitCode -ne 0){throw "Panel exit code: $($p.ExitCode)"}
'PASS panel closed and process exited'
