// node android/check.js <jdk> [<adb> emulator-PORT] -- only use a disposable test AVD.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process'),assert=require('assert');
const [jdk,adb,serial]=process.argv.slice(2);
const run=(cmd,...args)=>cp.execFileSync(cmd,args,{encoding:'utf8',timeout:60000}).trim();
const temp=fs.mkdtempSync(path.join(os.tmpdir(),'reminder-check-'));
try {
    run(path.join(jdk,'bin/javac.exe'),'-encoding','UTF-8','-d',temp,
        path.join(__dirname,'src/dev/pawping/ReminderStatus.java'),path.join(__dirname,'ReminderStatusTest.java'));
    console.log(run(path.join(jdk,'bin/java.exe'),'-cp',temp,'dev.pawping.ReminderStatusTest'));
} finally { fs.rmSync(temp,{recursive:true,force:true}); }
cp.execFileSync(process.execPath,[path.join(__dirname,'tests/receiver/check.js'),jdk],{stdio:'inherit',timeout:60000});
if(!adb) process.exit(0);
assert(/^emulator-\d+$/.test(serial));
const device=(...args)=>run(adb,'-s',serial,...args);
const shell=(...args)=>device('shell',...args);
assert.strictEqual(shell('getprop','ro.kernel.qemu'),'1');
assert.strictEqual(device('emu','avd','name').split(/\r*\n/)[0],'PawPingTest');
const app='dev.pawping',permission='android.permission.POST_NOTIFICATIONS';
const wait=()=>Atomics.wait(new Int32Array(new SharedArrayBuffer(4)),0,0,500);
function until(fn,label){for(let i=0;i<20;i++){const result=fn();if(result)return result;wait();}throw Error('Timeout: '+label);}
function screen(){shell('uiautomator','dump','/data/local/tmp/pawping.xml');return shell('cat','/data/local/tmp/pawping.xml');}
function open(text){shell('am','start','-W','-n',app+'/.Main');return until(()=>{const xml=screen();return xml.includes(text)&&xml;},text);}
const version=fs.readFileSync(path.join(__dirname,'AndroidManifest.xml'),'utf8').match(/android:versionName="([\d.]+)"/)[1];
console.log(device('install','-r',path.join(__dirname,'../bin/PawPing-'+version+'-local.apk')));
shell('pm','revoke',app,permission);
open('通知未获允许');console.log('PASS permission denied');
shell('am','force-stop',app);shell('pm','grant',app,permission);
function testNotification(expected){
    const xml=open(expected);
    const match=xml.match(/text="启用声振提醒并测试[^>]*?bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"/);
    assert(match,'test button not visible');
    const [,x,y,r,b]=match.map(Number);
    const active=()=>shell('cmd','notification','list').includes('|dev.pawping|2|PawPing|');
    assert(!active(),'previous notification still present');
    shell('input','tap',String((x+r)>>1),String((y+b)>>1));shell('input','keyevent','HOME');
    until(active,'notification posted in background');console.log('PASS active notification after Home');
    open('已请求系统发送通知');console.log('PASS request feedback:',expected);
    shell('am','force-stop',app);
}
const zen=()=>shell('settings','get','global','zen_mode');
assert.strictEqual(zen(),'0','Start with DND off on PawPingTest');
testNotification('通知已允许');
try {
    shell('cmd','notification','set_dnd','none');
    until(()=>zen()==='2','enable DND');
    testNotification('禁止所有打扰');
} finally {
    shell('cmd','notification','set_dnd','off');
    until(()=>zen()==='0','restore DND');
}
