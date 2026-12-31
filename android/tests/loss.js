// Faults are compiled into disposable test copies only, never a switch on a real listener.
const fs=require('fs'),os=require('os'),path=require('path'),cp=require('child_process'),readline=require('readline');
module.exports=async function loss(compileHost,jdk,core,dll){
    const root=path.resolve(__dirname,'../..'),dir=fs.mkdtempSync(path.join(os.tmpdir(),'loss-'));
    const source=name=>fs.readFileSync(path.join(root,name),'utf8');
    const write=(name,data)=>{const p=path.join(dir,name);fs.writeFileSync(p,data);return p;};
    const java=name=>path.resolve(jdk,'bin',name+'.exe');
    const active=new Set();
    function start(cmd,args,env){
        const child=cp.spawn(cmd,args,{stdio:'pipe',timeout:35000,env});active.add(child);
        child.stderr.resume();child.stdin.on('error',()=>child.kill());
        child.done=new Promise(resolve=>child.once('close',code=>{active.delete(child);resolve(code);}));
        return child;
    }
    try{
        const host=path.join(dir,'PairTest.exe');
        const lan=source('Lan.cs')
            .replace('void Run(){','void Run(){ int losses=int.Parse(Environment.GetEnvironmentVariable("TEST_LOSSES"));')
            .replace('writer.WriteLine("OK");','if(v3){Console.WriteLine("ordered");if(losses-->0)continue;}else Console.WriteLine("legacy");writer.WriteLine("OK");');
        if(!lan.includes('if(losses-->0)'))throw Error('OK injection not installed');
        write('Lan.cs',lan);
        for(const file of ['WindowsSources.rsp','PairTest.cs',...source('WindowsSources.rsp').trim().split(/\s+/)])
            if(file!=='Lan.cs')fs.copyFileSync(path.join(root,file),path.join(dir,file));
        compileHost(host,dll,false,dir);
        const stubs=require('./receiver/check')(dir);
        const doubles=source('android/tests/receiver/ReceiverTest.java').split('class Link {')[0];
        const link=source('android/src/dev/pawping/Link.java').replace('socket=new Socket();','socket=new LoopbackPair.LocalSocket();');
        if(!link.includes('LoopbackPair.LocalSocket'))throw Error('Missing loopback redirect');
        cp.execFileSync(java('javac'),['-encoding','UTF-8','-cp',path.resolve(core),'-d',dir,...stubs,
            write('Doubles.java',doubles),write('Link.java',link),path.join(root,'android/src/dev/pawping/Receiver.java'),
            path.join(__dirname,'LoopbackPair.java'),path.join(__dirname,'Loss.java')],{stdio:'inherit'});
        let failed=false;
        for(const n of [1,2]){
            const pc=start(host,[path.join(dir,'test'+n+'.bin'),'loss',String(n)],{...process.env,TEST_LOSSES:String(n)});
            const phone=start(java('java'),['-cp',dir+path.delimiter+path.resolve(core),'dev.pawping.Loss']);
            phone.stdout.resume();let first=true;const trace=[];
            readline.createInterface({input:pc.stdout}).on('line',line=>{
                if(first){first=false;phone.stdin.write(line+'\n');}
                else if(/^(ordered|legacy|pending\((before|after)Reset\)=\d)$/.test(line))trace.push(line);
            });
            const exit=await pc.done;phone.stdin.end();const client=await phone.done;
            const expected=n===1?'ordered ordered pending(beforeReset)=0 ordered pending(afterReset)=0':
                'ordered ordered legacy pending(beforeReset)=1 ordered pending(afterReset)=0';
            const pass=exit===0 && client===0 && trace.join(' ')===expected;
            console.log(pass?'PASS':'FAIL','lost OK x'+n,trace.join(' '),'host='+exit,'phone='+client);
            failed ||= !pass;
        }
        if(failed)throw Error('Recovery or compatible queue failed');
    }finally{
        for(const child of active)child.kill();
        fs.rmSync(dir,{recursive:true,force:true,maxRetries:5,retryDelay:100});
    }
};
