// Windows: node android/pair-check.js <JDK> <tools> <android.jar> <zxing> <adb> emulator-5580 <QR_DLL>
// For a disposable, unpaired PawPingTest AVD only. No camera, physical phone or LAN listener.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process');
const assert=require('assert'),net=require('net'),readline=require('readline');
const [jdk,tools,android,core,adb,serial,qr]=process.argv.slice(2);
const run=(cmd,...args)=>cp.execFileSync(cmd,args,{encoding:'utf8',timeout:90000,stdio:'pipe'}).trim();
const root=path.dirname(__dirname);
function compileHost(output,dll,bench=false,cwd=root){
    if(!dll || !fs.existsSync(dll))throw Error('Specify QRCoder.dll or set QR_DLL');
    const fx=path.join(process.env.WINDIR,'Microsoft.NET/Framework64/v4.0.30319');
    cp.execFileSync(path.join(fx,'csc.exe'),['/nologo','/platform:x64','/codepage:65001',bench?'/main:PawPing.NoticeHost':'/main:PawPing.PairTest','/out:'+output,
        ...['UIAutomationClient','UIAutomationTypes','WindowsBase'].map(x=>'/r:'+path.join(fx,'WPF',x+'.dll')),
        '/r:System.Security.dll','/r:'+path.resolve(dll),'/resource:'+path.resolve(dll)+',QRCoder.dll',
        '@WindowsSources.rsp',bench?path.join(__dirname,'tests','NoticeHost.cs'):'PairTest.cs'],{cwd,stdio:'inherit',timeout:90000});
}
// node android/pair-check.js --compile-only [QRCoder.dll]  (no ADB, phone, JDK, signing or listener)
if(jdk==='--compile-only'){
    const dir=fs.mkdtempSync(path.join(os.tmpdir(),'pawping-compile-'));
    try{compileHost(path.join(dir,'PairTest.exe'),tools || process.env.QR_DLL);console.log('PASS PairTest.exe compiled from WindowsSources.rsp (no ADB)');}
    finally{fs.rmSync(dir,{recursive:true,force:true});}
    process.exit(0);
}
// node android/pair-check.js --loopback <JDK> <ZXing core.jar> [QRCoder.dll]
if(jdk==='--loopback' || jdk==='--loss'){
    require(jdk==='--loss'?'./tests/loss':'./tests/loopback')(compileHost,tools,android,core || process.env.QR_DLL)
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
const previousMulti=process.argv.includes('--previous-multi');
const source=legacyAt<0?__dirname:path.resolve(process.argv[legacyAt+1]);
const second=path.join(stage,'second.bin');
const r44=process.argv.includes('--r44');
if(r44){
    assert(serial==='emulator-5580' && legacyAt>=0 && previousMulti && !multi);
    assert(!shell('pm','list','packages',app),'PawPingTest must start unpaired without the app');
    assert(fs.readFileSync(path.join(source,'AndroidManifest.xml'),'utf8').includes('android:versionCode="12"'));
}
function build(){
    compileHost(host,qr);
    for(const f of ['src','res','build.js'])fs.cpSync(path.join(source,f),path.join(src,f),{recursive:true});
    fs.copyFileSync(path.join(__dirname,'PairFixture.java'),path.join(src,'src/dev/pawping/PairFixture.java'));
    const manifest=fs.readFileSync(path.join(source,'AndroidManifest.xml'),'utf8');
    fs.writeFileSync(path.join(src,'AndroidManifest.xml'),manifest.replace('</application>','<activity android:name=".PairFixture" android:exported="true"/></application>'));
    run(process.execPath,path.join(src,'build.js'),jdk,tools,android,core);
}
const sent=[];
function round(mode,store=profile,action=''){
    return new Promise((resolve,reject)=>{
        const child=cp.spawn(host,[store,mode,action],{stdio:['ignore','pipe','pipe']});
        readline.createInterface({input:child.stderr}).on('line',line=>{
            if(line==='Sent; awaiting ACK'){
                if(mode==='scoped')sent.push(Date.now());
                console.log(line);
            }else console.error('Test host diagnostic (withheld)');
        });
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
async function until(test,label,timeout=8000,interval=250){
    const end=Date.now()+timeout;
    do {
        if(test())return;
        await new Promise(resolve=>setTimeout(resolve,interval));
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
// Measures the whole synthetic path including local file markers and ADB polling.
async function benchmark(){
    const exe=path.join(stage,'NoticeHost.exe');compileHost(exe,qr,true);
    const launch=mode=>new Promise((resolve,reject)=>{
        const child=cp.spawn(exe,[profile,mode],{stdio:'ignore'});
        child.on('error',reject);child.on('close',code=>code===0?resolve():reject(Error(mode+' host exit '+code)));
    });
    const markers=[],waits=[],drops=[];
    const rows=()=>shell('cmd','notification','list').split(/\r?\n/).filter(x=>x.includes('|dev.pawping|2|pc0:wait:'));
    assert.strictEqual(rows().length,0);
    const verify=async()=>{
        for(let i=1;i<=20;i++){
            const m=profile+'.sample'+i;
            await until(()=>fs.existsSync(m) && fs.statSync(m).size===32,'WAIT ACK',i===1?95000:10000,20);
            const id=fs.readFileSync(m,'utf8');assert(!markers.includes(id));markers.push(id);
            await until(()=>{const active=rows();assert(active.length<=1);return active.some(x=>x.includes(':wait:'+id+'|'));},'exact WAIT',8000,20);
            waits.push(Math.round(Date.now()-fs.statSync(m+'.begin').mtimeMs));
            assert(received('pc1:PawPing'));
            const begin=Date.now();fs.writeFileSync(m+'.drop','');
            if(i===20)return begin;
            await until(()=>rows().length===0,'DROP',8000,20);
            drops.push(Date.now()-begin);assert(received('pc1:PawPing'));fs.writeFileSync(m+'.done','');
        }
    };
    const [,begin]=await Promise.all([launch('produce'),verify()]);
    assert.strictEqual(rows().length,1);console.log('METRIC disconnected residual',rows().length);
    await launch('resume');await until(()=>rows().length===0,'restart DROP',8000,20);
    console.log('METRIC restart recovery ms',Date.now()-begin);assert(received('pc1:PawPing'));
    for(const [name,times] of [['WAIT',waits],['DROP',drops]]){
        console.log('METRIC',name,'ms',times.join(','));times.sort((a,b)=>a-b);
        console.log('METRIC',name,'n',times.length,'P50',times[Math.ceil(times.length*.5)-1],'P95',times[Math.ceil(times.length*.95)-1]);
    }
    console.log('PASS observed 20 unique waits, 19 live drops, 1 persisted drop after Windows host restart; other PC retained');
}
async function main(){
    let installed=false;
    try {
        if(r44)console.log('STEP compile v12 fixture');
        build();
        const fixture=fs.readdirSync(path.join(stage,'bin')).find(x=>x.endsWith('.apk'));
        if(r44)console.log('STEP install v12 fixture');
        device('install','-r',path.join(stage,'bin',fixture));installed=true;
        if(r44)console.log('STEP test-only notification permission and initial pairing');
        shell('pm','grant',app,'android.permission.POST_NOTIFICATIONS');
        await round('new');await notified(legacyAt<0 || previousMulti?'pc0:PawPing':'PawPing');console.log('PASS QR -> TLS -> system notification');
        if(r44)return await require('../r44/mobile/run').run({stage,profile,qr,shell,device,until,apk,args:[jdk,tools,android,core]});
        if(multi){
            await round('new',second);await notified('pc1:PawPing');assert(received('pc0:PawPing'));
            console.log('PASS two saved PCs on one IP, no replacement of same-app notifications');
        }
        if(process.argv.includes('--scoped')){
            if(process.argv.includes('--normal-scoped')){
                assert(multi);
                shell('am','force-stop',app);device('install','-r',apk);
                shell('am','start','-W','-n',app+'/.Main');
                await round('upgrade',second);await notified('pc1:PawPing');
                console.log('PASS normal APK before scoped test');
                if(process.argv.includes('--benchmark')){await benchmark();return;}
            }
            shell('input','keyevent','HOME');
            const verify=async()=>{
                await until(()=>sent.length>0,'first scoped send',75000);
                for(let i=1;i<=2;i++){
                    await until(()=>shell('cmd','notification','list').split(/\r?\n/).filter(x=>x.includes('|dev.pawping|2|pc0:wait:')).length>=i,'WAIT active');
                    if(sent.length>=i)console.log('METRIC host stderr to observed WAIT ms',Date.now()-sent[i-1]);
                }
                await until(()=>fs.existsSync(profile+'.id2'),'two scoped ACKs',70000);
                const tag=n=>'pc0:wait:'+fs.readFileSync(profile+'.id'+n,'utf8');
                await until(()=>received(tag(1)) && received(tag(2)),'two active requests');
                await until(()=>fs.existsSync(profile+'.repeat'),'intentional reminder submitted');
                assert.strictEqual(shell('cmd','notification','list').split(/\r?\n/).filter(x=>x.includes('|dev.pawping|2|pc0:wait:')).length,2);
                console.log('PASS ordered explicit repeat ACK, same token, no extra card');
                const begin=Date.now();fs.writeFileSync(profile+'.retire','');
                await until(()=>!received(tag(1)) && received(tag(2)),'only first retired',30000);
                console.log('METRIC trigger to observed DROP including socket reconnect ms',Date.now()-begin);
                if(multi)assert(received('pc1:PawPing'));
            };
            await Promise.all([round('scoped'),verify()]);
            console.log('PASS background two same-app waits + socket reconnect + exact retirement; other PC preserved');
            shell('am','start','-W','-n',app+'/.Main');
        }
        if(legacyAt>=0){
            shell('am','force-stop',app);device('install','-r',apk);
            shell('am','start','-W','-n',app+'/.Main');
            const off=process.argv.includes('--screen-off');
            if(off)shell('input','keyevent','KEYCODE_SLEEP');
            try {
                if(off)await until(()=>shell('dumpsys','power').includes('mWakefulness=Asleep'),'asleep');
                assert(!received('pc0:PawPing'));
                await round('upgrade');await notified();
                if(off)console.log('PASS notification after sleep (not proof of lock-screen visibility)');
            } finally {
                if(off){shell('input','keyevent','KEYCODE_WAKEUP');shell('wm','dismiss-keyguard');}
            }
            console.log('PASS in-place '+(previousMulti?'multi-PC':'0.5')+' upgrade preserved pairing without scanning');return;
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
