import { createHmac } from 'node:crypto'

export class Fault extends Error {}
export const fail = code => { throw new Fault(code) }
const check = (ok, code = 'INVALID_RESPONSE') => { if (!ok) fail(code) }
const id = s => typeof s === 'string' && s.length > 0 && s.length <= 256 && s.isWellFormed()
const revision = s => typeof s === 'string' && /^(0|[1-9][0-9]{0,39})$/.test(s)
const list = 'agent.attention.list', sync = 'agent.catalog.sync'
const permitted = new Set([list, sync, 'connection.hello', 'connection.authenticate', 'connection.refresh'])
const reasons = new Set(['TOKEN_EXPIRED','GRANT_REVOKED','UNAUTHENTICATED','FORBIDDEN','CONFLICT','RESOURCE_EXHAUSTED','NOT_FOUND','METHOD_NOT_FOUND'])

// Only this closure owns channel.write. Pairing never shares the watcher channel.
export function rpc(channel, pairing = false) {
  let seq = 0
  return async (method, params) => {
    const allowed = pairing ? ['connection.hello','pairing.claim','pairing.get'].includes(method) : permitted.has(method)
    check(allowed, 'METHOD_DENIED')
    if (method === 'pairing.claim') check(params.platform === 'desktop' && params.capabilities?.length === 1 && params.capabilities[0] === 'agent', 'METHOD_DENIED')
    const signal = AbortSignal.timeout(9000)
    const token = ++seq
    await channel.write({jsonrpc:'2.0', id:token, method, params}, signal)
    const r = await channel.read(signal)
    if (r?.method === 'connection.closed') fail(reasons.has(r.params?.reason) ? r.params.reason : 'DISCONNECTED')
    check(r?.jsonrpc === '2.0' && r.id === token)
    if (r.error) {
      const reason = r.error.data?.reason
      if (r.error.code === -32601) fail('METHOD_NOT_FOUND')
      if (method === list && params.cursor && (r.error.code === -32602 || reason === 'NOT_FOUND')) fail('RESTART_PAGE')
      fail(reasons.has(reason) ? reason : 'RPC_FAILED')
    }
    check(r.result && typeof r.result === 'object')
    return r.result
  }
}

export function grant(x, expected) {
  const grants = x.authorization?.grants
  check(grants?.length === 1 && grants[0]?.domain === 'agent' && id(grants[0].grantId), 'WRONG_GRANT')
  if (expected !== undefined) check(grants[0].grantId === expected,'GRANT_REVOKED')
  return grants[0].grantId
}

function stamp(r) {
  check(id(r.catalogEpoch) && revision(r.catalogRevision) && revision(r.attentionRevision))
  return {catalogEpoch:r.catalogEpoch, sinceRevision:r.catalogRevision, attention:r.attentionRevision}
}
function same(a,b) {
  return a.catalogEpoch === b.catalogEpoch && a.sinceRevision === b.sinceRevision && a.attention === b.attention
}
function counts(r, n, m) {
  return r?.pendingInteractionCount === n && r?.activeExecutionCount === m
}

export function collector(call, key, peer, grantId) {
  const alias = (domain, value) => createHmac('sha256', key).update(JSON.stringify([peer, domain, value])).digest('hex').slice(0,32)
  let previous
  async function unchanged({version, pending, active}) {
    const {catalogEpoch, sinceRevision} = version
    const r = await call(sync,{catalogEpoch,sinceRevision})
    return same(version,stamp(r)) && r.changed === false && (r.truncated ?? false) === false && counts(r,pending,active)
  }
  async function full() {
    let version, cursor, pending = 0, active = 0, summary
    const tasks = new Map(), seen = new Set(), cursors = new Set()
    do {
      const page = await call(list,cursor ? {limit:100,cursor} : {limit:100})
      if (!version) { version = stamp(page); summary = page.summary }
      check(same(version,stamp(page)), 'RESTART_PAGE')
      check(Array.isArray(page.items) && page.items.length <= 100)
      for (const item of page.items) {
        check(id(item?.agentId) && id(item.sessionId))
        const agent = alias('agent',item.agentId), session = alias('session',item.sessionId)
        let run, request
        if (item.kind === 'execution') {
          check(id(item.executionId) && ['running','finalizing','awaiting-approval'].includes(item.status))
          run = alias('run',item.executionId)
          active++
        } else {
          const x = item.interaction
          check(item.kind === 'interaction' && id(x?.interactionId) && revision(x.revision) && x.status === 'pending')
          check(x.executionId == null || id(x.executionId))
          // The registry emits pending:<approvalId> as a placeholder, not an execution.
          run = !x.executionId || x.executionId === `pending:${x.interactionId}` ? '' : alias('run',x.executionId)
          request = {id:alias('interaction',x.interactionId),revision:x.revision,kind:['question','decision'].includes(x.kind) ? x.kind : 'unknown'}
          pending++
        }
        const name = `${agent}:${session}:${run}`
        const row = request ? `i:${request.id}` : `e:${name}`
        check(!seen.has(row), 'RESTART_PAGE')
        seen.add(row)
        if (!tasks.has(name)) tasks.set(name,{agent,session,run,status:null,requests:[]})
        if (request) tasks.get(name).requests.push(request)
        else tasks.get(name).status = item.status
      }
      cursor = page.nextCursor
      check(cursor === null || (id(cursor) && page.items.length && !cursors.has(cursor)), 'RESTART_PAGE')
      cursors.add(cursor)
    } while (cursor !== null)
    const instance = alias('instance',[version.catalogEpoch,grantId])
    const snapshot = {instance,attentionRevision:version.attention,tasks:[...tasks.values()]}
    const result = {version,pending,active,snapshot,time:Date.now()}
    check(counts(summary,pending,active) && await unchanged(result), 'RESTART_PAGE')
    return result
  }
  return async () => {
    if (previous && Date.now()-previous.time < 60000 && await unchanged(previous)) return previous.snapshot
    previous = null
    for (let retry=0; retry<3; retry++) {
      try { previous = await full(); return previous.snapshot }
      catch (e) { if (!(e instanceof Fault && e.message === 'RESTART_PAGE')) throw e }
    }
    fail('UNSTABLE_SNAPSHOT')
  }
}
