// Windows: node android/pair-check.js <JDK> <tools> <android.jar> <zxing> <adb> emulator-5580 <QR_DLL>
// For a disposable, unpaired PawPingTest AVD only. No camera, physical phone or LAN listener.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process');
const assert=require('assert'),net=require('net'),readline=require('readline');
const [jdk,tools,android,core,adb,serial,qr]=process.argv.slice(2);
const run=(cmd,...args)=>cp.execFileSync(cmd,args,{encoding:'utf8',timeout:90000,stdio:'pipe'}).trim();
const device=(...args)=>run(adb,'-s',serial,...args);
const shell=(...args)=>device('shell',...args);
assert(/^emulator-\d+$/.test(serial));
assert.strictEqual(shell('getprop','ro.kernel.qemu'),'1');
assert.strictEqual(device('emu','avd','name').split(/\r*\n/)[0],'PawPingTest');
assert.strictEqual(shell('settings','get','global','zen_mode'),'0');
const root=path.dirname(__dirname),apk=path.join(root,'bin/PawPing-0.5.0-local.apk');
assert(fs.existsSync(apk));
const stage=fs.mkdtempSync(path.join(os.tmpdir(),'pawping-test-')),src=path.join(stage,'android');
const host=path.join(stage,'PairTest.exe'),profile=path.join(stage,'only-for-test.bin');
const app='dev.pawping';
function build(){
    const fx=path.join(process.env.WINDIR,'Microsoft.NET/Framework64/v4.0.30319');
    run(path.join(fx,'csc.exe'),'/nologo','/platform:x64','/codepage:65001','/main:PawPing.PairTest','/out:'+host,
        ...['UIAutomationClient','UIAutomationTypes','WindowsBase'].map(x=>'/r:'+path.join(fx,'WPF',x+'.dll')),
        '/r:System.Security.dll','/r:'+qr,'/resource:'+qr+',QRCoder.dll',
        ...['Runtime','Monitor','Delivery','Reminders','Program','Layout','PanelArt','PhonePanel','Lan','PairStore','Companion','DesktopSettings','PairTest'].map(x=>path.join(root,x+'.cs')));
    for(const f of ['src','res','build.js'])fs.cpSync(path.join(__dirname,f),path.join(src,f),{recursive:true});
    fs.copyFileSync(path.join(__dirname,'PairFixture.java'),path.join(src,'src/dev/pawping/PairFixture.java'));
    const manifest=fs.readFileSync(path.join(__dirname,'AndroidManifest.xml'),'utf8');
    fs.writeFileSync(path.join(src,'AndroidManifest.xml'),manifest.replace('</application>','<activity android:name=".PairFixture" android:exported="true"/></application>'));
    run(process.execPath,path.join(src,'build.js'),jdk,tools,android,core);
}
function round(mode){
    return new Promise((resolve,reject)=>{
        const child=cp.spawn(host,[profile,mode],{stdio:['ignore','pipe','inherit']});
        const server=net.createServer();
        child.on('error',reject);
        child.on('close',code=>{server.close();if(code===0)resolve();else reject(Error(mode+' exit '+code));});
        if(mode==='new')readline.createInterface({input:child.stdout}).once('line',line=>{
            server.once('connection',s=>{server.close();s.end(Buffer.from(line,'base64'));});
            server.listen(0,'127.0.0.1',()=>{
                try{shell('am','start','-n',app+'/.PairFixture','--ei','port',String(server.address().port));}
                catch(e){child.kill();reject(e);}
            });
        });
    });
}
async function until(test,label,timeout=8000){
    const end=Date.now()+timeout;
    do {
        if(test())return;
        await new Promise(resolve=>setTimeout(resolve,250));
    }while(Date.now()<end);
    throw Error('Timeout: '+label);
}
const notified=()=>until(()=>shell('cmd','notification','list').includes('|dev.pawping|2|PawPing|'),'Android notification list');
function tap(label){
    shell('uiautomator','dump','/data/local/tmp/pawping.xml');
    const xml=shell('cat','/data/local/tmp/pawping.xml');
    const bounds=xml.match(new RegExp('text="'+label+'"[^>]*?bounds="([^"]+)"'));
    assert(bounds,'Missing button '+label);
    const [x,y,r,b]=bounds[1].match(/\d+/g).map(Number);
    shell('input','tap',String((x+r)>>1),String((y+b)>>1));
}
async function main(){
    let installed=false;
    try {
        build();
        device('install','-r',path.join(stage,'bin',path.basename(apk)));installed=true;
        shell('pm','grant',app,'android.permission.POST_NOTIFICATIONS');
        await round('new');await notified();console.log('PASS QR -> TLS -> system notification');
        shell('cmd','notification','set_dnd','none');
        await until(()=>shell('settings','get','global','zen_mode')==='2','DND');
        await round('restore');await notified();console.log('PASS Windows process restart + DND report');
        shell('cmd','notification','set_dnd','off');
        shell('am','force-stop',app);device('install','-r',apk);
        shell('am','start','-W','-n',app+'/.Main');
        await round('restart');await notified();console.log('PASS normal APK restores from Keystore');
        await until(()=>{
            const rows=shell('cmd','notification','list').split(/\r?\n/).filter(x=>x.includes('|dev.pawping|2|'));
            return rows.length===2 && rows.some(x=>x.includes('|PawPing|')) && rows.some(x=>x.includes('|Cherry Studio|'));
        },'merged finish and separate follow-up');
        console.log('PASS combined result and separate follow-up in Android notification list');
        const service=()=>shell('cmd','notification','list').includes('|dev.pawping|1|null|');
        if(process.argv.includes('--reboot-avd')){
            const bootId=()=>shell('cat','/proc/sys/kernel/random/boot_id');
            // PackageManager persists the cleared force-stop bit asynchronously after launch.
            shell('input','keyevent','HOME');
            await new Promise(resolve=>setTimeout(resolve,12000));
            assert(shell('dumpsys','package',app).includes('stopped=false'));
            const before=bootId();device('reboot');
            await until(()=>{
                try{return shell('getprop','sys.boot_completed')==='1' && bootId()!==before;}
                catch{return false;}
            },'AVD reboot',120000);
            await round('boot');await notified();console.log('PASS boot without opening app');
            shell('input','keyevent','KEYCODE_WAKEUP');shell('wm','dismiss-keyguard');
            shell('am','start','-W','-n',app+'/.Main');
        }
        tap('暂停接收');await until(()=>!service(),'pause');
        shell('am','force-stop',app);shell('am','start','-W','-n',app+'/.Main');
        assert(!service());tap('恢复已配对的电脑');
        await round('revoke');await notified();assert(!fs.existsSync(profile));
        console.log('PASS pause, manual resume and Windows revocation');
        tap('忘记电脑');tap('忘记');await until(()=>!service(),'forget');
        console.log('PASS forget');
    } finally {
        if(installed){
            shell('cmd','notification','set_dnd','off');shell('am','force-stop',app);
            device('install','-r',apk);
            // Remove only this disposable AVD's test credentials and notifications.
            shell('pm','clear',app);
        }
        fs.rmSync(stage,{recursive:true,force:true});
    }
}
main().catch(e=>{console.error(e.message);process.exitCode=1;});
