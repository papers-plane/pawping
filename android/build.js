// Run from a clean directory: node <path>/android/build.js <JDK> <build-tools> <android.jar> <ZXing core.jar>
const path=require('path'),fs=require('fs'),cp=require('child_process'),crypto=require('crypto');
const [jdk,tools,android,core]=process.argv.slice(2,6).map(x=>path.resolve(x));
const parallel=process.argv.includes('--parallel');
const trial=process.argv.includes('--r48');
if(trial && parallel)throw new Error('Choose one package');
const out=path.resolve(__dirname,trial?'../r48/android/out':'../bin');fs.mkdirSync(out,{recursive:true});
const work=fs.mkdtempSync(path.join(out,'mobile-'));
const java=name=>path.join(jdk,'bin',name+'.exe'),tool=name=>path.join(tools,name+'.exe');
// Trial signing is disposable; never look up the normal local signing profile.
try {
function run(cmd,...args){cp.execFileSync(cmd,args,{stdio:'inherit',env:{...process.env,PP_PASS:pass}})}
const secrets=trial?work:path.join(process.env.LOCALAPPDATA,'PawPing','debug-signing');fs.mkdirSync(secrets,{recursive:true});
const pw=path.join(secrets,'password'),store=path.join(secrets,'local.p12');
if(!fs.existsSync(pw))fs.writeFileSync(pw,crypto.randomBytes(32).toString('hex'),{flag:'wx'});
const pass=fs.readFileSync(pw,'utf8');
if(!fs.existsSync(store))run(java('keytool'),'-genkeypair','-alias','local','-keystore',store,'-storepass:env','PP_PASS','-keyalg','RSA','-keysize','3072','-validity','3650','-dname','CN=PawPing Local Demo');
const dir=path.join(__dirname,'src/dev/pawping'),classes=path.join(work,'classes');fs.mkdirSync(classes);
run(java('javac'),'-encoding','UTF-8','-source','8','-target','8','-bootclasspath',path.join(tools,'core-lambda-stubs.jar')+';'+android,'-classpath',core,'-d',classes,...fs.readdirSync(dir).filter(x=>x.endsWith('.java')).map(x=>path.join(dir,x)));
const jar=path.join(work,'app.jar');run(java('jar'),'cf',jar,'-C',classes,'.');
run(java('java'),'-cp',path.join(tools,'lib/d8.jar'),'com.android.tools.r8.D8','--min-api','28','--lib',android,'--output',work,jar,core);
const raw=path.join(work,'raw.apk'),aligned=path.join(work,'aligned.apk');
let manifest=path.join(__dirname,'AndroidManifest.xml');
const version=fs.readFileSync(manifest,'utf8').match(/android:versionName="([\d.]+)"/)[1];
const apk=path.join(out,trial?'PawPeek-R48-trial.apk':'PawPing-'+version+(parallel?'-parallel.apk':'-local.apk'));
if(parallel || trial){
    // Different application ID; fully qualified components keep the same Java classes.
    const xml=fs.readFileSync(manifest,'utf8').replace('package="dev.pawping"',trial?'package="dev.pawpeek.r48trial"':'package="dev.pawping.multi"')
        .replace('android:label="PawPing"',trial?'android:label="PawPeek R4.8 试用"':'android:label="PawPing 多电脑"').replaceAll('android:name=".','android:name="dev.pawping.');
    manifest=path.join(work,'AndroidManifest.xml');
    fs.writeFileSync(manifest,trial?xml.replace(/android:versionCode="\d+"/, 'android:versionCode="48"')
        .replace(/android:versionName="[^"]+"/, 'android:versionName="4.8-trial"'):xml);
}
const res=path.join(work,'resources.zip');run(tool('aapt2'),'compile','--dir',path.join(__dirname,'res'),'-o',res);
run(tool('aapt2'),'link',res,'-I',android,'--manifest',manifest,'-o',raw);
run(java('jar'),'uf',raw,'-C',work,'classes.dex');run(tool('zipalign'),'-f','4',raw,aligned);
const signer=path.join(tools,'lib/apksigner.jar');run(java('java'),'-jar',signer,'sign','--ks',store,'--ks-pass','env:PP_PASS','--out',apk,aligned);
run(java('java'),'-jar',signer,'verify','--verbose',apk);
} finally { if(trial)fs.rmSync(work,{recursive:true,force:true}); }
