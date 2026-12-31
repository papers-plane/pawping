"""Run with python -I; no client, network, credentials or real user data."""
import concurrent.futures, datetime, json, os, pathlib, re, struct, subprocess, tempfile, time

import ctypes, uuid
kernel = ctypes.WinDLL('kernel32', use_last_error=True)
kernel.CreateEventW.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int, ctypes.c_wchar_p]
kernel.CreateEventW.restype = ctypes.c_void_p
for method in [kernel.SetEvent, kernel.ResetEvent, kernel.CloseHandle]:
    method.argtypes = [ctypes.c_void_p]

def signal(epoch, state=True):
    h = kernel.CreateEventW(None, 1, int(state), 'Local\\PawPeek48-'+epoch)
    assert h and ctypes.get_last_error() != 183
    return h

base = pathlib.Path(__file__).resolve().parent
exe = base / 'CodexHook.exe'
pe = exe.read_bytes()
assert struct.unpack_from('<H', pe, struct.unpack_from('<I', pe, 60)[0]+4)[0] == 0x8664
spec = json.loads((base/'hooks.example.json').read_text())['hooks']
assert set(spec) == {'UserPromptSubmit', 'PermissionRequest', 'Stop', 'Interrupt'}
assert all(v == [{'hooks':[{'type':'command','command':'C:/PawPeek48/CodexHook.exe','timeout':3}]}] for v in spec.values())
secret = 'NEVER_COPY_THIS'
def fixture(event='UserPromptSubmit', session='session-a', turn='turn-1', **kw):
    return dict(hook_event_name=event, session_id=session, turn_id=turn, prompt=secret,
                transcript_path=secret, tool_input={'command':secret,'agent_id':secret},
                last_assistant_message=secret, **kw)

with tempfile.TemporaryDirectory(dir=base) as tmp:
    env = dict(os.environ, LOCALAPPDATA=tmp, TMP=tmp, TEMP=tmp)
    root = pathlib.Path(tmp)/'PawPeek48'/'codex'
    gate = root/'enabled'
    def invoke(payload, cmd=False):
        data = payload if isinstance(payload, bytes) else json.dumps(payload, indent=2).encode()
        argv = [str(exe)] if not cmd else [env['COMSPEC'],'/d','/c',exe.as_posix()]
        t = time.monotonic()
        p = subprocess.run(argv,input=data,cwd=tmp,env=env,capture_output=True,timeout=3)
        assert (p.returncode,p.stdout,p.stderr) == (0,b'',b'')
        return round((time.monotonic()-t)*1000)
    def events():
        assert not list(root.glob('*.tmp'))
        result = []
        for f in root.glob('*.json'):
            text = f.read_text('utf-8'); e = json.loads(text)
            assert set(e) == {'epoch','instance','session','run','event','utc','verified'}
            assert secret not in text and 'session-a' not in text and 'turn-1' not in text
            assert e['verified'] is False and e['event'] in spec
            assert all(re.fullmatch('[0-9a-f]{32}',e[k]) for k in ('epoch','instance','session','run'))
            assert datetime.datetime.fromisoformat(e['utc']).utcoffset() == datetime.timedelta(0)
            result.append(e)
        return result
    invoke(fixture()); assert not root.exists()
    root.mkdir(parents=True); gate.write_text('invalid'); invoke(fixture()); assert not events()
    first, second = uuid.uuid4().hex, uuid.uuid4().hex
    gate.write_text(first); invoke(fixture()); assert not events()
    h = signal(first,False); invoke(fixture()); assert not events()
    assert kernel.SetEvent(h)
    for invalid in [b'{', b'[]',b' '*2100000,fixture('SubagentStop'),fixture('SessionEnd'),
                    fixture(agent_id='child'),fixture(agent_type='child'),fixture(turn=None),fixture(session=''),
                    b'{"session_id":"x","session_id":"y","turn_id":"z","hook_event_name":"Stop"}']:
        invoke(invalid)
    assert not events()
    delay = invoke(fixture(agent_id=None),cmd=True)
    assert len(events()) == 1, 'template command or JSON parsing failed'
    seq = [fixture(session='session-b'),fixture('PermissionRequest'),fixture('Stop','session-b'),fixture('Interrupt'),fixture(turn='turn-2')]
    with concurrent.futures.ThreadPoolExecutor(5) as pool:
        times = list(pool.map(invoke,seq))
    observed = events(); assert len(observed)==6 and len({x['session'] for x in observed})==2
    a = next(x for x in observed if x['event']=='PermissionRequest')
    assert {x['event'] for x in observed if x['session']==a['session'] and x['run']==a['run']} == {'PermissionRequest','Interrupt','UserPromptSubmit'}
    assert len({x['run'] for x in observed if x['session']==a['session']})==2
    assert kernel.ResetEvent(h); invoke(fixture()); assert len(events())==6
    assert kernel.SetEvent(h); assert kernel.CloseHandle(h)
    invoke(fixture()); assert len(events())==6  # stale gate after consumer exit
    h = signal(second); gate.write_text(second); invoke(fixture()); assert len(events())==7
    assert next(x for x in events() if x['epoch']==second)['session'] != a['session']
    gate.unlink(); invoke(fixture()); assert len(events())==7
    assert kernel.CloseHandle(h)
    print('PASS x64 disabled/bad gate/filter/privacy/unverified caller/two sessions/four events/concurrency/epoch/revoke/liveness; cmd ms',delay,'parallel ms',times)
