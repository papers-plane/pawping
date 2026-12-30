// Windows: node android/pair-check.js <JDK> <tools> <android.jar> <zxing> <adb> emulator-5580 <QR_DLL>
// For a disposable, unpaired PawPingTest AVD only. No camera, physical phone or LAN listener.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process');
const assert=require('assert'),net=require('net'),readline=require('readline');
const [jdk,tools,android,core,adb,serial,qr]=process.argv.slice(2);
const run=(cmd,...args)=>cp.execFileSync(cmd,args,{encoding:'utf8',timeout:90000,stdio:'pipe'}).trim();
const root=path.dirname(__dirname);
function compileHost(output,dll){
    if(!dll || !fs.existsSync(dll))throw Error('Specify QRCoder.dll or set QR_DLL');
    const fx=path.join(process.env.WINDIR,'Microsoft.NET/Framework64/v4.0.30319');
    cp.execFileSync(path.join(fx,'csc.exe'),['/nologo','/platform:x64','/codepage:65001','/main:PawPing.PairTest','/out:'+output,
        ...['UIAutomationClient','UIAutomationTypes','WindowsBase'].map(x=>'/r:'+path.join(fx,'WPF',x+'.dll')),
        '/r:System.Security.dll','/r:'+path.resolve(dll),'/resource:'+path.resolve(dll)+',QRCoder.dll',
        '@WindowsSources.rsp','PairTest.cs'],{cwd:root,stdio:'inherit',timeout:90000});
}
// node android/pair-check.js --compile-only [QRCoder.dll]  (no ADB, phone, JDK, signing or listener)
if(jdk==='--compile-only'){
    const dir=fs.mkdtempSync(path.join(os.tmpdir(),'pawping-compile-'));
    try{compileHost(path.join(dir,'PairTest.exe'),tools || process.env.QR_DLL);console.log('PASS PairTest.exe compiled from WindowsSources.rsp (no ADB)');}
    finally{fs.rmSync(dir,{recursive:true,force:true});}
    process.exit(0);
}
// node android/pair-check.js --loopback <JDK> <ZXing core.jar> [QRCoder.dll]
if(jdk==='--loopback'){
    require('./tests/loopback')(compileHost,tools,android,core || process.env.QR_DLL)
        .catch(error=>{console.error(error.message);process.exitCode=1;});
    return;
}
const device=(...args)=>run(adb,'-s',serial,...args);
const shell=(...args)=>device('shell',...args);
assert(/^emulator-\d+$/.test(serial));
assert.strictEqual(shell('getprop','ro.kernel.qemu'),'1');
assert.strictEqual(device('emu','avd','name').split(/\r*\n/)[0],'PawPingTest');
assert.strictEqual(shell('settings','get','global','zen_mode'),'0');
const version=fs.readFileSync(path.join(__dirname,'AndroidManifest.xml'),'utf8').match(/android:versionName="([\d.]+)"/)[1];
const apk=path.join(root,'bin/PawPing-'+version+'-local.apk');
assert(fs.existsSync(apk));
const stage=fs.mkdtempSync(path.join(os.tmpdir(),'pawping-test-')),src=path.join(stage,'android');
const host=path.join(stage,'PairTest.exe'),profile=path.join(stage,'only-for-test.bin');
const app='dev.pawping';
const multi=process.argv.includes('--multi');
const legacyAt=process.argv.indexOf('--legacy-source');
const source=legacyAt<0?__dirname:path.resolve(process.argv[legacyAt+1]);
const second=path.join(stage,'second.bin');
function build(){
    compileHost(host,qr);
    for(const f of ['src','res','build.js'])fs.cpSync(path.join(source,f),path.join(src,f),{recursive:true});
    fs.copyFileSync(path.join(__dirname,'PairFixture.java'),path.join(src,'src/dev/pawping/PairFixture.java'));
    const manifest=fs.readFileSync(path.join(source,'AndroidManifest.xml'),'utf8');
    fs.writeFileSync(path.join(src,'AndroidManifest.xml'),manifest.replace('</application>','<activity android:name=".PairFixture" android:exported="true"/></application>'));
    run(process.execPath,path.join(src,'build.js'),jdk,tools,android,core);
}
function round(mode,store=profile,action=''){
    return new Promise((resolve,reject)=>{
        const child=cp.spawn(host,[store,mode,action],{stdio:['ignore','pipe','inherit']});
        const server=net.createServer();
        child.on('error',reject);
        child.on('close',code=>{server.close();if(code===0)resolve();else reject(Error(mode+' exit '+code));});
        if(mode==='new')readline.createInterface({input:child.stdout}).once('line',line=>{
            server.once('connection',s=>{
                server.close();
                // The fixture only reads an in-memory PNG. Its close may race EOF;
                // the host still has to authenticate and get the application ACK.
                s.on('error',err=>{
                    if(err.code!=='ECONNRESET' || !s.writableFinished){child.kill();reject(err);}
                });
                s.end(Buffer.from(line,'base64'));
            });
            server.on('error',err=>{child.kill();reject(err);});
            server.listen(0,'127.0.0.1',()=>{
                // Each simulated scan must create a new activity and consume its own one-shot port.
                try{shell('am','start','-W','--activity-clear-task','-n',app+'/.PairFixture','--ei','port',String(server.address().port));}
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
const received=tag=>shell('cmd','notification','list').includes('|dev.pawping|2|'+tag+'|');
const notified=(tag='pc0:PawPing')=>until(()=>received(tag),'Android notification '+tag);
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
        const fixture=fs.readdirSync(path.join(stage,'bin')).find(x=>x.endsWith('.apk'));
        device('install','-r',path.join(stage,'bin',fixture));installed=true;
        shell('pm','grant',app,'android.permission.POST_NOTIFICATIONS');
        await round('new');await notified(legacyAt<0?'pc0:PawPing':'PawPing');console.log('PASS QR -> TLS -> system notification');
        if(multi){
            await round('new',second);await notified('pc1:PawPing');assert(received('pc0:PawPing'));
            console.log('PASS two saved PCs on one IP, no replacement of same-app notifications');
        }
        if(legacyAt>=0){
            shell('am','force-stop',app);device('install','-r',apk);
            shell('am','start','-W','-n',app+'/.Main');await round('upgrade');await notified();
            console.log('PASS in-place 0.5 upgrade preserved pairing without scanning');return;
        }
        shell('cmd','notification','set_dnd','none');
        await until(()=>shell('settings','get','global','zen_mode')==='2','DND');
        await round('restore');await notified();console.log('PASS Windows process restart + DND report');
        shell('cmd','notification','set_dnd','off');
        shell('am','force-stop',app);device('install','-r',apk);
        shell('am','start','-W','-n',app+'/.Main');
        await round('restart');await notified();console.log('PASS normal APK restores from Keystore');
        await until(()=>{
            const rows=shell('cmd','notification','list').split(/\r?\n/).filter(x=>x.includes('|dev.pawping|2|'));
            return rows.some(x=>x.includes('|pc0:PawPing|')) && rows.some(x=>x.includes('|pc0:Cherry Studio|'));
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
            await Promise.all(multi?[round('boot'),round('boot',second)]:[round('boot')]);
            await notified();if(multi)await notified('pc1:PawPing');console.log('PASS boot without opening app');
            shell('input','keyevent','KEYCODE_WAKEUP');shell('wm','dismiss-keyguard');
            shell('am','start','-W','-n',app+'/.Main');
        }
        if(multi){
            tap('改名');shell('input','keyevent','KEYCODE_MOVE_END');shell('input','text','-A');tap('保存');
            const both=Promise.all([round('hold',profile,'paused'),round('hold',second,'active')]);
            const marker=(p,ext)=>p+ext;
            await until(()=>[profile,second].every(p=>fs.existsSync(marker(p,'.up'))),'simultaneous connections',75000);
            tap('暂停');
            for(const p of [profile,second])fs.writeFileSync(marker(p,'.go'),'');
            await both;await notified('pc1:ChatGPT');assert(!received('pc0:PawPing'));
            console.log('PASS simultaneous links, pausing first leaves second active');
            shell('am','force-stop',app);shell('am','start','-W','-n',app+'/.Main');
            await round('other',second);await notified('pc1:PawPing');
            shell('uiautomator','dump','/data/local/tmp/pawping.xml');
            const xml=shell('cat','/data/local/tmp/pawping.xml');assert(xml.includes('-A') && xml.includes('已暂停'));
            tap('忘记');tap('确定移除');await until(()=>service(),'second survives removal');
            await round('restart',second);await notified('pc1:Cherry Studio');
            console.log('PASS label and pause persisted, removal isolated to first device');
            tap('忘记');tap('确定移除');await until(()=>!service(),'last removal');return;
        }
        tap('暂停');await until(()=>!service(),'pause');
        shell('am','force-stop',app);shell('am','start','-W','-n',app+'/.Main');
        assert(!service());tap('恢复');
        await round('revoke');await notified();assert(!fs.existsSync(profile));
        console.log('PASS pause, manual resume and Windows revocation');
        tap('忘记');tap('确定移除');
        try{await until(()=>!service(),'forget');}
        catch(err){
            shell('uiautomator','dump','/data/local/tmp/pawping.xml');
            const screen=shell('cat','/data/local/tmp/pawping.xml');
            console.error('Confirmation still open:',screen.includes('确定移除'),'device row:',screen.includes('改名'),
                'running:',shell('dumpsys','activity','services',app).includes('ServiceRecord{'));
            throw err;
        }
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
