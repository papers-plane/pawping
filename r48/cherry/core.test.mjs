import test from 'node:test'
import assert from 'node:assert/strict'
import { rpc, collector, Fault, grant } from './core.mjs'
import { acceptSecureChannel, connectSecureChannel, RemoteSocketStream, createDeviceIdentity, deviceIdentityId } from '@cherrystudio/remote-transport'

const version = {catalogEpoch:'e',catalogRevision:'42',attentionRevision:'32'}
const base = {agentId:'secret_agent',sessionTitle:'private_title',sessionId:'private_session'}
const active = {...base,kind:'execution',executionId:'private_exec',status:'running'}
const request = (interactionId,kind,executionId=active.executionId)=>({...base,kind:'interaction', interaction:{interactionId,kind,executionId,revision:'99999999999999999999',status:'pending',toolName:'private_tool'}})
const page = (items,extra={})=>({...version,items,nextCursor:null,summary:{pendingInteractionCount:items.filter(x=>x.kind==='interaction').length, activeExecutionCount:items.filter(x=>x.kind==='execution').length},...extra})
const stable = p=>({...version,...p.summary,changed:false})
const make = call=>collector(call,'fake-key','fake-peer')

test('two agents, multiple requests, unmatched and future kinds; privacy and stable cold start',async()=>{
  const items = [request('private_one','question'),request('two','decision'), request('three','future','pending:three'),active,{...active,sessionId:'b',agentId:'other'}]
  const p = page(items)
  const call = async(method,params)=> method==='agent.catalog.sync'?stable(p):!params.cursor?{...p,items:items.slice(0,2),nextCursor:'2'}:page(items.slice(2))
  const snapshot = await make(call)()
  assert.deepEqual(snapshot,await make(call)())
  assert.doesNotMatch(JSON.stringify(snapshot),/private|secret|future|fake/)
  assert.equal(snapshot.tasks.length,3)
  assert.deepEqual(snapshot.tasks[0].requests.map(x=>x.kind),['question','decision'])
  assert.equal(snapshot.tasks[0].requests[0].revision,'99999999999999999999')
  assert.equal(snapshot.tasks[1].run,'')
  assert.equal(snapshot.tasks[1].requests[0].kind,'unknown')
})
test('catalog unchanged reuses only sanitized snapshot; truncation/epoch switch refetch and remove just resolved request',async()=>{
  const first=page([active,request('one','decision'),request('two','question')])
  const second=page([active,request('two','question')],{catalogEpoch:'new'})
  const responses=[first,stable(first),stable(first),{...stable(first),truncated:true,catalogEpoch:'new'},second,{...stable(second),catalogEpoch:'new'}]
  const snapshot=make(async()=>responses.shift())
  const a=await snapshot(); assert.deepEqual(await snapshot(),a)
  const updated = await snapshot()
  assert.notEqual(a.instance,updated.instance)
  assert.equal(a.attentionRevision,'32')
  assert.equal(updated.tasks[0].status,'running')
  assert.deepEqual(updated.tasks[0].requests,[a.tasks[0].requests[1]])
  assert.equal(responses.length,0)
})
test('mixed revisions and expired cursor both restart at page one; no partial state',async()=>{
  const partial=page([active],{nextCursor:'1'}), valid=page([])
  const responses=[partial,{...valid,catalogRevision:'43'},partial,new Fault('RESTART_PAGE'),valid,stable(valid)]
  const snapshot=make(async()=>{const r=responses.shift();if (r instanceof Error) throw r; return r})
  assert.deepEqual((await snapshot()).tasks,[])
  assert.equal(responses.length,0)
})
test('persistent count mismatch fails without an empty snapshot', async()=>{
  await assert.rejects(make(async()=>page([],{summary:{pendingInteractionCount:1,activeExecutionCount:0}}))(),/UNSTABLE_SNAPSHOT/)
})
test('strict method and grant whitelist before any write; classify -32601, cursor and revocation',async()=>{
  let writes=0
  const channel={write(){writes++},read(){return {id:writes,jsonrpc:'2.0',error:{code:writes===1?-32601:1000,data:{reason:writes===2?'NOT_FOUND':'GRANT_REVOKED'},message:'private'}}}}
  const watch=rpc(channel), pair=rpc(channel,true)
  for(const method of ['agent.interactions.respond','agent.messages.send','configuration.export','pairing.claim','agent.interactions.get','connection.endpoints','constructor']) await assert.rejects(watch(method,{}),/METHOD_DENIED/)
  await assert.rejects(pair('pairing.claim',{platform:'desktop',capabilities:['configuration']}),/METHOD_DENIED/)
  await assert.rejects(pair('agent.attention.list',{}),/METHOD_DENIED/)
  assert.equal(writes,0)
  await assert.rejects(watch('agent.catalog.sync',{}),/METHOD_NOT_FOUND/)
  await assert.rejects(watch('agent.attention.list',{cursor:'1'}),/RESTART_PAGE/)
  await assert.rejects(watch('agent.attention.list',{}),/GRANT_REVOKED/)
})

test('reject changed or enlarged grants; an approval flag alone does not create a decision',async()=>{
  const auth = {authorization:{grants:[{domain:'agent',grantId:'one'}]}}
  assert.equal(grant(auth),'one')
  assert.throws(()=>grant(auth,'two'),/GRANT_REVOKED/)
  auth.authorization.grants.push({domain:'configuration',grantId:'other'})
  assert.throws(()=>grant(auth),/WRONG_GRANT/)
  const p=page([{...active,status:'awaiting-approval'}])
  const read=async(method)=>method==='agent.catalog.sync'?stable(p):p
  const a=await collector(read,'k','host','one')(), b=await collector(read,'k','host','two')()
  assert.notEqual(a.instance,b.instance)
  assert.equal(a.tasks[0].status,'awaiting-approval')
  assert.deepEqual(a.tasks[0].requests,[])
})

// Actual upstream encrypted records over two EventTargets, no network sockets.
class Pipe extends EventTarget {
  bufferedAmount=0; readyState=1
  send(bytes) {
    const data=Uint8Array.from(bytes).buffer
    setImmediate(()=>this.other.dispatchEvent(new MessageEvent('message',{data})))
  }
  close(){ this.readyState=3; this.dispatchEvent(new Event('close')) }
}
test('official Noise XX, pinned host and read-only JSON-RPC over memory transport', {timeout:6000}, async()=>{
  const client=new Pipe(), server=new Pipe()
  client.other=server; server.other=client
  const noop=()=>{}
  const log=Object.assign(noop,{trace:noop,debug:noop,error:noop,warn:noop,enabled:false,newScope:()=>log,forComponent:()=>log})
  const options={logger:log,protocolVersions:[1],signal:AbortSignal.timeout(4000)}
  const host=await createDeviceIdentity(), device=await createDeviceIdentity()
  try {
    const [c,s]=await Promise.all([
      connectSecureChannel(new RemoteSocketStream(client,log,'outbound'),{...options,identity:device,remoteIdentity:deviceIdentityId(host)}),
      acceptSecureChannel(new RemoteSocketStream(server,log,'inbound'),{...options,identity:host})
    ])
    assert.equal(c.remoteIdentity,deviceIdentityId(host))
    assert.equal(s.remoteIdentity,deviceIdentityId(device))
    const p=page([active,request('q','question')])
    const result=make(rpc(c))()
    for(const [method,r] of [['agent.attention.list',p],['agent.catalog.sync',stable(p)]]){
      const req=await s.read(options.signal)
      assert.equal(req.method,method)
      await s.write({jsonrpc:'2.0',id:req.id,result:r})
    }
    assert.equal((await result).tasks[0].requests[0].kind,'question')
    await Promise.all([c.close(),s.close()])
  } finally { client.close();server.close() }
})
