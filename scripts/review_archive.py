"""Local, offline review archives. No credentials, network, build or deployment steps."""
import collections
import csv
import hashlib
import io
import json
from pathlib import Path, PureWindowsPath
import posixpath
import re
import stat
import subprocess
import sys
from urllib.parse import unquote
import zipfile

REPO = Path(__file__).resolve().parents[1]
SUMS = 'SHA256SUMS.txt'
MANIFEST = 'MANIFEST.json'
SRC = '01-SOURCE/'
CHANGES = '02-GIT-CHANGES/'
MAX_BYTES = 512 * 1024 * 1024
SECRET = re.compile(rb'(?i)-----BEGIN [A-Z ]*PRIVATE KEY-----|gh[pousr]_[a-z0-9]{30,}|github_pat_[a-z0-9_]{40,}|sk-[a-z0-9_-]{24,}|PP[12]\|[0-9.]+\|[0-9]+\|[^\s|]{12,}|[a-z]:[\\/]Users[\\/]|https?://[^/\s]+:[^/\s]+@')


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def git(*args):
    return subprocess.check_output(['git', '-c', 'core.autocrlf=false', '-c', 'core.quotePath=false', *args], cwd=REPO)


def text(*args):
    return git(*args).decode('utf-8').strip()


def valid_path(name):
    for part in name.split('/'):
        require(part and not part.endswith(('.', ' ')) and not PureWindowsPath(part).is_reserved()
                and not re.search(r'[\x00-\x1f\\:*?"<>|]', part), 'Unsafe archive path: ' + name)


def inspect_file(name, data):
    valid_path(name)
    path = Path(name.lower())
    require(not set(path.parts) & {'.git', 'node_modules', 'bin', 'obj', 'dist', '__pycache__', '.ssh', '.aws'}, name)
    require(path.name not in {'auth.json', 'credentials.json', 'password', 'pair.bin', 'local.properties'}
            and not path.name.startswith('.env') and path.suffix not in {'.p12', '.jks', '.keystore', '.pfx', '.pem', '.key', '.apk', '.exe', '.zip', '.ini', '.db'}, name)
    require(not SECRET.search(data), 'Possible sensitive content: ' + name)
    if path.suffix == '.xlsx':
        with zipfile.ZipFile(io.BytesIO(data)) as book:
            require(sum(i.file_size for i in book.infolist()) <= MAX_BYTES, name)
            for item in book.namelist():
                require(not SECRET.search(book.read(item)) and not item.endswith('vbaProject.bin'), name)


def check_links(files):
    for path, data in files.items():
        if not path.lower().endswith('.md'):
            continue
        for ref in re.findall(r'\]\(([^)\n]+)\)', data.decode('utf-8-sig')):
            if ref.startswith(('https://', 'http://', '#', 'mailto:')):
                continue
            ref = unquote(ref.split('#')[0]).replace('\\', '/')
            target = posixpath.normpath(posixpath.join(posixpath.dirname(path), ref))
            require(target in files or any(p.startswith(target + '/') for p in files), f'{path}: broken link {ref}')


def classify(path, sources):
    if path.startswith('08-R4-PROTOTYPE/') and Path(path).suffix in {'.cs', '.js', '.mjs', '.py', '.ps1'}:
        return 'experiment'
    if not path.startswith(SRC):
        return 'review-material'
    name = path[len(SRC):]
    if name in sources or (name.startswith('android/src/') and name.endswith('.java')):
        return 'production'
    if name == 'SetupVisual.cs':
        return 'installer'
    if name in {'android/build.js', 'build.cmd', 'pack-windows.ps1', 'WindowsSources.rsp'} or name.startswith('scripts/'):
        return 'tooling'
    if name.endswith(('.cs', '.java', '.js', '.ps1')):
        return 'test'
    return 'resource' if name.endswith(('.xml', '.manifest', '.ico', '.png')) else 'documentation/config'


def source_snapshot(head):
    with zipfile.ZipFile(io.BytesIO(git('archive', '--format=zip', head))) as z:
        blobs = {n: z.read(n) for n in z.namelist() if not n.endswith('/')}
    entries = git('ls-tree', '-r', '-z', head).decode().rstrip('\0').split('\0')
    require(len(entries) == len(blobs), 'Some tracked files excluded')
    for entry in entries:
        info, name = entry.split('\t', 1)
        mode, kind, oid = info.split()
        require(mode in ('100644', '100755') and kind == 'blob', name)
        require(blobs[name] == git('cat-file', 'blob', oid), 'Archive filter changed: ' + name)
    return {SRC + k: v for k, v in blobs.items()}


def changes(c, head):
    base = c['base']
    require(re.fullmatch('[a-f0-9]{40}', base), 'Full base SHA required')
    git('merge-base', '--is-ancestor', base, head)
    branch = text('branch', '--show-current')
    require(branch == c['branch'] and head == c['head'], 'Wrong branch or commit')
    out = {}
    def add(name, value):
        out[CHANGES + name] = value.encode() if isinstance(value, str) else value
    add('BASELINE.md', f"""# 归档基线

- 仓库：{c['repository']}
- 基线：`{c['baseBranch']}` / `{base}` · {text('show','-s','--format=%cI',base)}
- 目标：`{branch}` / `{head}` · {text('show','-s','--format=%cI',head)}
- 版本：{c['version']}
- 已跟踪改动及非忽略未跟踪条目：无。未从本地工作目录补入源码。
- 忽略项复核：{c['ignoredReview']}
- 远端（由操作者核查，不由归档脚本访问）：{c['remoteStatus']}
- 差异方向为基线至目标；补丁不含二进制数据。清单状态取 Git A/M/D/R/C，重命名保留原路径，二进制行数为 -。
""")
    add('COMMITS.md', '# Commits\n\n' + text('log', '--reverse', '--format=## %H%n%n%cI%n%n%s%n%n%b', base+'..'+head) + '\n')
    diff = ('diff', '--no-ext-diff', '--no-textconv', '--find-renames', base, head)
    add('R3-to-R31.patch' if c['series']=='R31' else 'changes.patch', git(*diff, '--full-index'))
    add('DIFF-STAT.txt', git(*diff, '--stat', '--stat-width=160'))
    names = iter(git(*diff, '--name-status', '-z').decode().rstrip('\0').split('\0'))
    counts = iter(git(*diff, '--numstat', '-z').decode().rstrip('\0').split('\0'))
    table = io.StringIO(newline='')
    writer = csv.writer(table)
    writer.writerow(['文件路径','状态','增加行数','删除行数','所属模块','修改目的','需求或缺陷编号','原路径'])
    for status in names:
        previous = next(names) if status[0] in 'RC' else ''
        name = next(names)
        plus, minus, key = next(counts).split('\t', 2)
        if not key:
            require(next(counts) == previous, name)
            key = next(counts)
        require(key == name and len(c['labels'][name]) == 3, name)
        writer.writerow([name,status,plus,minus,*c['labels'][name],previous])
    require(next(counts, None) is None, 'Unmatched change')
    add('CHANGED-FILES.csv', table.getvalue().encode('utf-8-sig'))
    return out


def checksums(files):
    return ''.join(f'{sha(files[p])} *{p}\n' for p in sorted(files) if p != SUMS).encode()


def build_review(c, folder):
    require(not subprocess.check_output(['git','status','--porcelain','--untracked-files=all'], cwd=REPO), 'Commit or isolate changes first')
    head = text('rev-parse', 'HEAD')
    files = changes(c, head)
    files.update(source_snapshot(head))
    for name, expected in c['approved'].items():
        valid_path(name)
        require(name not in files and name not in {MANIFEST, SUMS} and not name.startswith((SRC, CHANGES)), name)
        path = folder / name
        require(path.resolve().is_relative_to(folder), name)
        files[name] = path.read_bytes()
        require(sha(files[name]) == expected, 'Review material changed: ' + name)
    for name in ['START-HERE.md','PROJECT-STATUS.md','REVIEW-GUIDE.md','SOURCE-MAP.md',
                 '04-DEVELOPMENT-REPORTS/REQUIREMENT-TRACEABILITY.csv','06-VISUAL-REVIEW/VISUAL-INDEX.md']:
        require(files.get(name), name)
    trace = files['04-DEVELOPMENT-REPORTS/REQUIREMENT-TRACEABILITY.csv'].decode('utf-8-sig')
    records = list(csv.reader(io.StringIO(trace)))
    require(len(records) > 1 and len(records[0]) >= 11 and all(len(r) == len(records[0]) for r in records), 'Incomplete requirement records')
    require(any(k.startswith('05-TEST-EVIDENCE/') and k.endswith(('.log','.json')) for k in files), 'Missing test records')
    sources = files[SRC+'WindowsSources.rsp'].decode('utf-8-sig').split()
    require(all(SRC + k in files for k in sources), 'Missing Windows source')
    windows = re.search(rb'set "VERSION=([^"\r\n]+)"', files[SRC+'build.cmd'])[1].decode()
    android = re.search(rb'android:versionName="([^"]+)"', files[SRC+'android/AndroidManifest.xml'])[1].decode()
    require(windows in c['version'] and android in c['version'], 'Incorrect version label')
    require({f'PawPing-Windows-x64-{windows}.zip', f'PawPing-{windows}-Setup-x64.exe', f'PawPing-{android}-parallel.apk'} <= c['releaseFiles'].keys(), 'Wrong release filenames')
    rows = []
    for path, data in sorted(files.items()):
        inspect_file(path, data)
        section = path.split('/')[0] if '/' in path else 'Review'
        label = c['labels'].get(path[len(SRC):]) if path.startswith(SRC) else None
        role = classify(path, sources)
        module, purpose = label[:2] if label else (section,c['sections'][section]+' / '+Path(path).name)
        rows.append(dict(path=path, size=len(data), sha256=sha(data), module=module, purpose=purpose,
                         role=role, version=c.get('versions',{}).get(section,c['version'])))
    manifest = dict(format=1, head=head, base=c['base'], version=c['version'], files=rows,
                    excluded=[MANIFEST, SUMS], counts=dict(collections.Counter(r['role'] for r in rows)))
    files[MANIFEST] = (json.dumps(manifest, ensure_ascii=False, indent=2)+'\n').encode()
    files[SUMS] = checksums(files)
    check_links(files)
    return files


def release(c, folder):
    result = {}
    for name, expected in c['releaseFiles'].items():
        valid_path(name)
        require('/' not in name and Path(name).suffix.lower() in {'.md','.txt','.apk','.exe','.zip'} and name != SUMS, name)
        path = folder / name
        require(path.resolve().is_relative_to(folder), name)
        result[name] = path.read_bytes()
        require(sha(result[name]) == expected, 'Candidate mismatch: ' + name)
    require({'.zip','.exe','.apk','.md'} <= {Path(p).suffix for p in result}, 'Incomplete candidates')
    result[SUMS] = checksums(result)
    check_links(result)
    return result


def verify(archive, target, expected):
    raw = archive.read_bytes()
    require(sha(raw) == expected.lower(), 'Outer SHA256 mismatch')
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        entries = z.infolist()
        require(0 < len(entries) <= 10000 and sum(i.file_size for i in entries) <= MAX_BYTES, 'Size limit')
        root = entries[0].filename.split('/')[0]
        require(re.fullmatch(r'PawPing-[\w.-]+-(Full-Review|Release-Candidate)', root), 'Unexpected root')
        files, seen = {}, set()
        for item in entries:
            valid_path(item.filename)
            require(item.filename.startswith(root+'/') and not stat.S_ISLNK(item.external_attr >> 16), 'Unsafe entry')
            name = item.filename[len(root)+1:]
            require(name.casefold() not in seen, name)
            seen.add(name.casefold())
            files[name] = z.read(item)  # includes CRC verification
    require(files.get(SUMS) == checksums(files), 'Missing, extra or changed payload')
    if root.endswith('-Full-Review'):
        rows = json.loads(files[MANIFEST])['files']
        require(len(rows) == len(files)-2 and {r['path'] for r in rows} == files.keys()-{MANIFEST,SUMS}, 'Manifest inventory')
        for r in rows:
            data = files[r['path']]
            require(len(data) == r['size'] and sha(data) == r['sha256'], r['path'])
            inspect_file(r['path'], data)
    check_links(files)
    if target is not None:
        target.mkdir(parents=True, exist_ok=False)
        for name, data in files.items():
            path = target / root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            with path.open('xb') as out:
                out.write(data)
        for name, data in files.items():
            require((target/root/name).read_bytes() == data, 'Disk mismatch: ' + name)
    print(archive.name, len(files), 'files,', len(raw), 'bytes, SHA256', expected)


def pack(config, dest):
    c = json.loads(config.read_text('utf-8-sig'))
    for key in ('series','reviewSeries','date'):
        require(re.fullmatch('[A-Za-z0-9.-]+', c[key]), key)
    review = build_review(c, (config.parent/c['materials']).resolve())
    rc = release(c, (config.parent/c['release']).resolve())
    dest.mkdir(parents=True, exist_ok=False)
    for root, files in [('PawPing-'+c['reviewSeries']+'-Full-Review',review), ('PawPing-'+c['series']+'-Release-Candidate',rc)]:
        output = dest / (root+'-'+c['date']+'.zip')
        with zipfile.ZipFile(output, 'x', zipfile.ZIP_DEFLATED, compresslevel=6) as z:
            for name, data in sorted(files.items()):
                z.writestr(root+'/'+name, data)
        verify(output, None, sha(output.read_bytes()))


if __name__ == '__main__':
    if sys.argv[1:2] == ['pack'] and len(sys.argv) == 4:
        pack(Path(sys.argv[2]).resolve(), Path(sys.argv[3]))
    elif sys.argv[1:2] == ['verify'] and len(sys.argv) == 5:
        verify(Path(sys.argv[2]), Path(sys.argv[3]), sys.argv[4])
    else:
        raise SystemExit('pack CONFIG NEW_OUTPUT | verify ARCHIVE NEW_DIRECTORY EXPECTED_SHA256')
