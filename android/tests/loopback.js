// Two Windows hosts + production Java Link. QR bytes only traverse child pipes and memory.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process'),assert=require('assert');
const {setTimeout:delay}=require('timers/promises');
module.exports=async function loopback(compileHost,jdk,core,dll){
    const dir=fs.mkdtempSync(path.join(os.tmpdir(),'pair-loopback-'));
    const host=path.join(dir,'PairTest.exe');
    const pcs=['first','second'].map(name=>({profile:path.join(dir,name+'.bin')}));
    const java=name=>path.resolve(jdk,'bin',name+'.exe');
    const children=new Set();
    function launch(command,args){
        const child=cp.spawn(command,args,{stdio:['pipe','pipe','pipe'],timeout:30000});
        children.add(child);
        const done=new Promise((resolve,reject)=>{
            child.once('error',reject);child.once('close',code=>{
                children.delete(child);
                if(code!==0)reject(Error(path.basename(command)+' failed ('+code+')'));else resolve();
            });
        });
        // Do not forward process streams; pairing material is never logged on failure.
        child.stderr.resume();return {child,done};
    }
    async function round(pc,mode){
        const server=launch(host,[pc.profile,mode,'active']);
        const client=launch(java('java'),['-cp',dir+path.delimiter+path.resolve(core),'dev.pawping.LoopbackPair',mode]);
        client.child.stdout.resume();client.child.stdin.on('error',e=>{if(e.code!=='EPIPE')client.child.kill();});
        if(mode==='new'){
            let buffer='';
            server.child.stdout.setEncoding('ascii').on('data',chunk=>{
                buffer+=chunk;
                if(buffer.includes('\n') && !pc.code){pc.code=buffer.trim();client.child.stdin.end(pc.code);}
            });
        }else client.child.stdin.end(pc.code);
        await Promise.all([server.done,client.done]);
        assert.strictEqual(fs.existsSync(pc.profile),mode!=='revoke');
    }
    async function barrier(){
        for(let i=0;i<250;i++){
            if(pcs.every(pc=>fs.existsSync(pc.profile+'.up'))){
                for(const pc of pcs)fs.writeFileSync(pc.profile+'.go','');
                return;
            }
            if(children.size===0)throw Error('Hosts exited before barrier');
            await delay(50);
        }
        throw Error('Both PCs must be connected at the same time');
    }
    try{
        compileHost(host,dll);
        cp.execFileSync(java('javac'),['-encoding','UTF-8','-cp',path.resolve(core),'-d',dir,
            path.join(__dirname,'../src/dev/pawping/Link.java'),path.join(__dirname,'LoopbackPair.java')],{stdio:'inherit'});
        await Promise.all(pcs.map(p=>round(p,'new')));
        assert(pcs[0].code && pcs[1].code && pcs[0].code!==pcs[1].code);
        console.log('PASS two isolated PP2 hosts: distinct QR -> Java ZXing -> TLS -> UTF-8 event and protocol ACK');
        await Promise.all([...pcs.map(p=>round(p,'hold')),barrier()]);
        console.log('PASS both Windows profiles restored, simultaneous authenticated links and one message each');
        await Promise.all(pcs.map(p=>round(p,'revoke')));
        console.log('PASS both Windows hosts revoked their temporary profiles (not Android UI or Keystore)');
    }finally{
        for(const child of children)child.kill();
        fs.rmSync(dir,{recursive:true,force:true,maxRetries:5,retryDelay:100});
    }
};
