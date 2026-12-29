$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type 'using System;using System.Runtime.InteropServices; public class LocalTest { [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l); }'
$p=Start-Process (Join-Path $PSScriptRoot 'bin\PawPing-0.4.1.exe') -PassThru
try {
  Start-Sleep 5
  $p.Refresh()
  $root=[System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
  $all=$root.FindAll([System.Windows.Automation.TreeScope]::Children,[System.Windows.Automation.Condition]::TrueCondition)
  $buttons=@($all|Where-Object {$_.Current.ClassName -like '*BUTTON*' -and $_.Current.Name.Length -le 6 -and $_.Current.Name.Length -ne 0})
  $list=@($all |Where-Object {$_.Current.ClassName -like '*LISTBOX*'})
  if ($buttons.Count -ne 3 -or $list.Count -ne 1){$all | ForEach-Object {$_.Current.ClassName};throw 'Unexpected control layout'}
  function Logs { [LocalTest]::SendMessage($list[0].Current.NativeWindowHandle,395,0,0).ToInt32() }
  foreach($i in 1,2,1){
    $count=Logs
    [void][LocalTest]::SendMessage($buttons[$i].Current.NativeWindowHandle,245,0,0)
    Start-Sleep -Milliseconds 350
    if((Logs) -le $count){throw "No event for button $i"}
  }
  'PASS pause, local notification request, resume'
} finally { if(!$p.HasExited){[void]$p.CloseMainWindow(); if(!$p.WaitForExit(4000)){throw 'Close failed'}} }
