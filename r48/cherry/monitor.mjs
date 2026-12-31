import { spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, unlinkSync, writeFileSync, statSync } from 'node:fs'
import { join, dirname } from 'node:path'
import { setTimeout as sleep } from 'node:timers/promises'
import jsQR from 'jsqr'
import { PNG } from 'pngjs'
import { pairingQrSchema, remoteConnectPath } from '@cherrystudio/remote-protocol'
import { createDeviceIdentity, connectSecureChannel, RemoteSocketStream } from '@cherrystudio/remote-transport'
import { collector, rpc, Fault, fail, grant } from './core.mjs'

const file = join(process.env.LOCALAPPDATA || '.', 'PawPeek','Cherry48','device.dpapi')
const output = value => process.stdout.write(JSON.stringify(value)+'\n')
const message = (e, fallback) => e instanceof Fault ? e.message : fallback
process.stdout.on('error', () => process.exit(1))
const noop = () => {}
const log = Object.assign(noop,{trace:noop,debug:noop,error:noop,warn:noop,enabled:false, newScope:()=>log, forComponent:()=>log})

// No credentials, invitation payloads or filenames in command lines or logs.
function ps(script, input='') {
  const text = `$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); ${script}`
  const result = spawnSync(join(process.env.SystemRoot,'System32','WindowsPowerShell','v1.0','powershell.exe'),
    ['-NoProfile','-STA','-NonInteractive','-EncodedCommand',Buffer.from(text,'utf16le').toString('base64')],
    {windowsHide:true,input,encoding:'utf8'})
  if (result.status !== 0) fail('WINDOWS_HELPER_FAILED')
  return result.stdout.trim()
}
function dpapi(data, action) {
  const value = ps(`Add-Type -AssemblyName System.Security; $x=[Convert]::FromBase64String([Console]::In.ReadToEnd()); [Convert]::ToBase64String([Security.Cryptography.ProtectedData]::${action}($x,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))`, data.toString('base64'))
  if (!value) fail('STORE_FAILED')
  return Buffer.from(value,'base64')
}
function confirm(text) {
  if (ps(`Add-Type -AssemblyName System.Windows.Forms; [Windows.Forms.MessageBox]::Show('${text}','PawPeek / Cherry','YesNo','Warning','Button2').ToString()`) !== 'Yes') fail('CANCELLED')
}
function invitation() {
  confirm('仅在您已自行允许 Cherry 网关局域网访问时继续。适配器只连本机，但原版网关可能向局域网开放。Agent 授权还允许发消息、处理审批；本程序只查执行与交互，收到的标题和摘要即丢弃。不会请求配置或调用模型。设备身份用当前用户 DPAPI 保存。可在原版设备列表撤权。是否选择仅含本机原版直连邀请二维码的 PNG？')
  const path = ps(`Add-Type -AssemblyName System.Windows.Forms; $d=New-Object Windows.Forms.OpenFileDialog; $d.Title='仅选择本机 Cherry 邀请二维码 PNG'; $d.Filter='PNG|*.png'; if ($d.ShowDialog() -eq 'OK') {$d.FileName}`)
  if (!path) fail('CANCELLED')
  if (!/^[A-Za-z]:\\.*\.png$/i.test(path) || statSync(path).size > 4000000) fail('INVALID_QR')
  const bytes = readFileSync(path)
  if (bytes.readUInt32BE(16)>2048 || bytes.readUInt32BE(20)>2048) fail('INVALID_QR')
  const {data,width,height} = PNG.sync.read(bytes)
  const qr = jsQR(new Uint8ClampedArray(data),width,height)
  const x = pairingQrSchema.parse(JSON.parse(qr.data))
  if (!x.protocolVersions.includes(1)) fail('UNSUPPORTED_PROTOCOL')
  if (x.v !== 2) fail('DIRECT_V2_REQUIRED')
  return x
}
async function pair(call, x, identity) {
  const claim = await call('pairing.claim',{platform:'desktop',deviceName:'PawPeek R4.8',capabilities:['agent'],invitationId:x.invitationId,invitationSecret:x.invitationSecret})
  const code = ps(`Add-Type -AssemblyName Microsoft.VisualBasic; [Microsoft.VisualBasic.Interaction]::InputBox('请在本机 Cherry 中检查设备名 PawPeek R4.8 和仅 Agent 权限，先输入原版显示的六位码，暂勿批准。','PawPeek / Cherry')`)
  if (!/^\d{6}$/.test(code) || code !== claim.verificationCode) fail('VERIFICATION_FAILED')
  confirm('校验匹配。请自行在原版 Cherry 中批准该设备的 Agent 权限，然后点是。若取消但已批准，请在原版撤销该设备。')
  for (let i=0;i<60;i++) {
    const r = await call('pairing.get',{claimId:claim.claimId})
    if (r.status === 'approved') {
      const grantId = grant(r)
      if (typeof r.deviceId !== 'string' || !r.deviceId) fail('INVALID_DEVICE')
      const protectedData = dpapi(Buffer.from(JSON.stringify({identity:identity.toString('base64'),peer:x.desktopIdentity,port:x.port,deviceId:r.deviceId,grantId})),'Protect')
      mkdirSync(dirname(file),{recursive:true})
      writeFileSync(file,protectedData,{flag:'wx'})
      return
    }
    if (r.status !== 'pending') fail(r.status === 'rejected' ? 'REJECTED':'INVITATION_EXPIRED')
    await sleep(1500)
  }
  fail('INVITATION_EXPIRED')
}

async function session(x, pairing) {
  let stage = 'CONNECT_FAILED', socket
  try {
    const identity = pairing ? Buffer.from(await createDeviceIdentity()) : Buffer.from(x.identity,'base64')
    if (!Number.isInteger(x.port) || x.port<1 || x.port>65535) fail('INVALID_PORT')
    socket = new WebSocket(`ws://127.0.0.1:${x.port}${remoteConnectPath}`)
    await new Promise((resolve,reject)=>{
      const timeout = setTimeout(reject,8000)
      socket.onopen = () => { clearTimeout(timeout); resolve() }
      socket.onerror = () => { clearTimeout(timeout); reject() }
    })
    stage = 'NOISE_FAILED'
    const channel = await connectSecureChannel(new RemoteSocketStream(socket,log,'outbound'),{
      logger:log, identity, remoteIdentity:pairing ? x.desktopIdentity : x.peer, protocolVersions:[1],signal:AbortSignal.timeout(8000)
    })
    const call = rpc(channel,pairing)
    stage = 'HELLO_FAILED'
    const hello = await call('connection.hello',{protocolVersions:[1]})
    if (hello.protocolVersion !== 1) fail('UNSUPPORTED_PROTOCOL')
    if (pairing) { stage='PAIR_FAILED'; await pair(call,x,identity); return }
    stage = 'AUTH_FAILED'
    const auth = await call('connection.authenticate',{deviceId:x.deviceId})
    if (!x.grantId) fail('WRONG_GRANT')
    grant(auth,x.grantId)
    if (auth.deviceId !== x.deviceId) fail('INVALID_DEVICE')
    let refreshed = Date.now()
    const snapshot = collector(call,identity,x.peer,x.grantId)
    stage = 'QUERY_FAILED'
    for (;;) {
      if (!existsSync(file)) fail('NOT_PAIRED')
      if (Date.now()-refreshed >= 480000) { grant(await call('connection.refresh',{}),x.grantId); refreshed = Date.now() }
      output(await snapshot())
      await sleep(10000)
    }
  } catch (e) { fail(message(e,stage)) }
  finally { socket?.close() }
}
async function main(mode) {
  if (process.platform !== 'win32' || !process.env.LOCALAPPDATA) fail('WINDOWS_REQUIRED')
  if (mode === '--forget') {
    confirm('仅删除本机 PawPeek 的 Cherry 凭据，不会在 Cherry 撤权。请先停止监控并在原版设备列表撤销 PawPeek R4.8。继续？')
    if (existsSync(file)) unlinkSync(file)
    return
  }
  if (mode === '--pair') {
    if (existsSync(file)) fail('ALREADY_PAIRED')
    let x
    try { x=invitation() } catch(e) {fail(message(e,'INVALID_QR'))}
    await session(x,true)
    return
  }
  if (mode !== '--watch') fail('MODE_REQUIRED')
  process.stdin.once('end',()=>process.exit(0)).once('error',()=>process.exit(1)).resume()
  for (;;) {
    if (!existsSync(file)) fail('NOT_PAIRED')
    const x = JSON.parse(dpapi(readFileSync(file),'Unprotect').toString())
    try { await session(x,false) } catch(e) {
      if (!['CONNECT_FAILED','NOISE_FAILED','HELLO_FAILED','AUTH_FAILED','DISCONNECTED','TOKEN_EXPIRED','QUERY_FAILED','UNSTABLE_SNAPSHOT','RESOURCE_EXHAUSTED','RPC_FAILED'].includes(e.message)) throw e
      output({error:e.message})
      await sleep(15000)
    }
  }
}
main(process.argv[2]).catch(e=>{ process.stdin.pause(); output({error:message(e,'STORE_FAILED')}); process.exitCode=1 })
