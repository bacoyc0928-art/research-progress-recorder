"""SRPRecorder2027 0.2.17. Python stdlib; packaged as a macOS .app in CI."""
from __future__ import annotations
import base64
import copy
import ctypes
import datetime as dt
from decimal import Decimal
import hashlib
import hmac
import json
import os
from pathlib import Path
import platform
import queue
import re
import shutil
import ssl
import subprocess
import sys
import tempfile
import threading
import urllib.error
import urllib.parse
import urllib.request
import uuid
import zipfile
from xml.sax.saxutils import escape
from file_channels import FileChannels, no_links, child, member_folder, candidate_files, upload_files, PUBLIC_DIR as PUBLIC_REMOTE_DIR, PublicNameTaken

VERSION = '0.2.17'
# Stable one-time data-cleanup marker introduced in 0.2.0. Do not bump this
# when publishing an ordinary app release; doing so would erase existing data.
DATA_VERSION = '0.2.0'
APP_ID = 'ResearchProgressRecorder'
RELEASE_REPO = 'bacoyc0928-art/research-progress-recorder'

HELP_TEXT = """SRPRecorder2027  ·  本地记录与团队协作
Local records and team collaboration

本机工作 / Work locally
无需登录。在「本地记录」选择专用文件夹，创建 Word 文档、输入名称片段筛选列表，或双击文件打开。更换文件夹不会移动旧文件。文档和上传候选都使用当前文件夹。若外置盘断开，请重新连接或选择其他目录。
No sign-in is needed. Choose a dedicated folder in Local Records. Create Word documents, filter by name or double-click a file. Changing the folder does not move old files. Reconnect an unavailable drive or choose another folder.

团队连接 / Connect a team
在「团队仓库」填入管理员提供的 owner/name，确认目标后再登录。请使用获准访问该团队的账号和最小必要权限。不要把凭据写进文档或帖子。更换团队将结束当前会话，不会自动连接新仓库。
Choose Team Repository and enter the owner/name supplied by your administrator. Confirm the destination before signing in. Use your own account with the minimum necessary access. Never paste credentials into documents or posts. Switching teams ends the session without automatically reconnecting.

成员与帖子 / Members and Quick Post
登录后，可以刷新成员列表并查看团队资料。发帖前核对内容；标记已阅后在历史记录中查看。只能删除自己发布的帖子。
Sign in to refresh the roster or view team files. Review posts before publishing. Read posts move to History. You can only delete your own posts.

文件传输 / File transfers
在「进度同步」里手动选择文件。保存不等于上传；每个文件最大 50 MiB。公共资料对所有成员可见，上传后不能撤回或覆盖。撤除个人参考资料只影响团队区，保留本机原件。临时下载的其他成员文件会在退出时清理。
Choose individual files on Progress Sync. Saving locally never uploads a file. Each file must be 50 MiB or smaller. Public uploads are visible to the whole team and cannot be withdrawn or overwritten. Removing your shared references keeps local originals. Temporary member downloads are cleared when you quit.

说明与更新 / Help and updates
团队说明草稿保存在本机。选择上传后才会与当前团队共享。请从公开发布页下载适合本机的版本；升级前备份重要文件。
Help drafts remain local until uploaded to the selected team. Use the official releases page to download the build for your device. Back up important files before upgrading.
https://github.com/bacoyc0928-art/research-progress-recorder/releases/latest"""


def team_name(value):
    """Only accept explicit owner/name pairs, never hosts, URLs or paths."""
    value=value.strip() if isinstance(value,str) else ''
    valid=re.fullmatch(r'[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?/[A-Za-z0-9_.-]{1,100}',value)
    if (not valid or value.split('/')[1] in ('.','..') or value.lower().endswith('.git')
            or value.casefold()==RELEASE_REPO.casefold()):
        raise ValueError('请使用独立的团队仓库 owner/name。 / Enter a separate team repository as owner/name.')
    return value


def version_key(value):
    try:
        parts = [int(part) for part in re.findall(r'\d+', value or '')]
        return tuple((parts + [0, 0, 0, 0])[:4])
    except (TypeError, ValueError):
        return (0, 0, 0, 0)

def now(): return dt.datetime.now(dt.timezone.utc).isoformat().replace('+00:00', 'Z')
def uid(): return uuid.uuid4().hex
def stamp(value):
    try:
        d = dt.datetime.fromisoformat((value or '').replace('Z', '+00:00'))
        if d.tzinfo is None: d=d.replace(tzinfo=dt.timezone.utc)
        fraction=re.search(r'\.(\d+)',value or '')
        return Decimal(int(d.replace(microsecond=0).timestamp())) + (Decimal('0.'+fraction[1]) if fraction else 0)
    except (ValueError, TypeError): return 0

def empty():
    return dict(Entries=[], Categories=[], Refs=[], Documents=[], DeletedEntries=[],
                DeletedCategories=[], CategoriesInitialized=True)

def normalize(s):
    if not isinstance(s, dict) or not any(k in s for k in ('Entries', 'Categories')):
        raise ValueError('Invalid research JSON: Entries or Categories is required.')
    for key in empty():
        if key == 'CategoriesInitialized': continue
        if not isinstance(s.get(key), list): s[key] = []
        s[key] = [x for x in s[key] if isinstance(x, dict)]
    for c in s['Categories']:
        c['Links'] = [x for x in (c.get('Links') or []) if isinstance(x, dict)]
    return s

def merge(local, remote, scope):
    out = normalize(copy.deepcopy(local)); remote = normalize(copy.deepcopy(remote))
    for key, deleted in [('Entries', 'DeletedEntries'), ('Categories', 'DeletedCategories')]:
        if key.lower() not in scope: continue
        tomb = {x.get('Id'): x for x in out[deleted] if x.get('Id')}
        for d in remote[deleted]:
            ident = d.get('Id')
            if ident and (ident not in tomb or stamp(d.get('At')) > stamp(tomb[ident].get('At'))): tomb[ident] = d
        items = {x.get('Id'): x for x in out[key] if x.get('Id')}
        for r in remote[key]:
            ident = r.get('Id'); old = items.get(ident)
            if not ident: continue
            if old is None or stamp(r.get('Updated')) > stamp(old.get('Updated')):
                if key == 'Categories' and old and old.get('Name') != r.get('Name'):
                    for e in out['Entries'] + out['Documents']:
                        if e.get('Category') == old.get('Name'): e['Category'] = r.get('Name', '')
                items[ident] = r
        if key == 'Categories':
            deleted_names = {x.get('Name') for ident, x in items.items() if ident in tomb}
            for e in out['Entries'] + out['Documents']:
                if e.get('Category') in deleted_names: e['Category'] = ''
        out[key] = [v for k, v in items.items() if k not in tomb]
        out[deleted] = list(tomb.values())
    return out

def payload(local, remote, scope):
    out = empty(); remote = normalize(copy.deepcopy(remote or empty()))
    for key, deleted in [('Entries', 'DeletedEntries'), ('Categories', 'DeletedCategories')]:
        src = local if key.lower() in scope else remote
        out[key] = copy.deepcopy(src.get(key) or []); out[deleted] = copy.deepcopy(src.get(deleted) or [])
    out['Refs'] = remote['Refs']; out['Documents'] = remote['Documents']
    return out

def atomic(path, data):
    path = Path(path); path.parent.mkdir(parents=True, exist_ok=True)
    text = json.dumps(data, ensure_ascii=False, indent=2)
    fd, name = tempfile.mkstemp(prefix=path.name, suffix='.tmp', dir=path.parent)
    try:
        with os.fdopen(fd, 'w', encoding='utf-8') as f: f.write(text); f.flush(); os.fsync(f.fileno())
        if path.exists():
            # Keep the last valid JSON file as a recovery copy.
            old = path.read_text(encoding='utf-8-sig'); json.loads(old)
            path.with_suffix(path.suffix + '.bak').write_text(old, encoding='utf-8')
        os.replace(name, path)
    finally:
        if os.path.exists(name): os.unlink(name)

class Keychain:
    """Use macOS Keychain directly; never pass a token through a shell or command line."""
    def __init__(self, service=b'SRLogbook.github_token', account=b'ResearchProgressRecorder'):
        self.service=service; self.account=account
        self.lib = ctypes.CDLL('/System/Library/Frameworks/Security.framework/Security')
        self.lib.SecKeychainFindGenericPassword.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_char_p, ctypes.c_uint32, ctypes.c_char_p, ctypes.POINTER(ctypes.c_uint32), ctypes.POINTER(ctypes.c_void_p), ctypes.POINTER(ctypes.c_void_p)]
        self.lib.SecKeychainAddGenericPassword.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_char_p, ctypes.c_uint32, ctypes.c_char_p, ctypes.c_uint32, ctypes.c_void_p, ctypes.c_void_p]
        self.lib.SecKeychainItemModifyAttributesAndData.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_uint32, ctypes.c_void_p]
        self.lib.SecKeychainItemDelete.argtypes = [ctypes.c_void_p]
        self.lib.SecKeychainItemFreeContent.argtypes = [ctypes.c_void_p, ctypes.c_void_p]
        self.cf = ctypes.CDLL('/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation'); self.cf.CFRelease.argtypes = [ctypes.c_void_p]
    def find(self):
        n = ctypes.c_uint32(); data = ctypes.c_void_p(); item = ctypes.c_void_p()
        code = self.lib.SecKeychainFindGenericPassword(None, len(self.service), self.service, len(self.account), self.account, ctypes.byref(n), ctypes.byref(data), ctypes.byref(item))
        if code == -25300: return '', None
        if code != 0: raise RuntimeError(f'Keychain error {code}')
        try: return ctypes.string_at(data, n.value).decode(), item
        finally: self.lib.SecKeychainItemFreeContent(None, data)
    def load(self):
        token, item = self.find()
        if item: self.cf.CFRelease(item)
        return token
    def save(self, token):
        _, item = self.find(); data = token.encode()
        try:
            code = self.lib.SecKeychainItemModifyAttributesAndData(item, None, len(data), data) if item else self.lib.SecKeychainAddGenericPassword(None, len(self.service), self.service, len(self.account), self.account, len(data), data, None)
            if code: raise RuntimeError(f'Keychain error {code}')
        finally:
            if item: self.cf.CFRelease(item)
    def delete(self):
        _, item = self.find()
        if not item: return
        try: self.lib.SecKeychainItemDelete(item)
        finally: self.cf.CFRelease(item)

REMEMBER_SERVICE = b'SRLogbook.remembered_login'
REMEMBER_ACCOUNT = b'ResearchProgressRecorder'
PIN_ITERATIONS = 120000

def valid_pin(pin):
    return bool(re.fullmatch(r'\d{6}', pin or ''))

def pin_hash(pin, salt, iterations=PIN_ITERATIONS):
    return hashlib.pbkdf2_hmac('sha256', pin.encode('utf-8'), salt, iterations, 32)

def remembered_save(login, token, pin):
    """把令牌存进钥匙串，并用 6 位 PIN 的 PBKDF2 校验值做应用层锁。"""
    if not valid_pin(pin) or not login or not token: return False
    salt=os.urandom(16)
    blob=dict(v=1, login=login, token=token,
              salt=base64.b64encode(salt).decode(),
              hash=base64.b64encode(pin_hash(pin,salt)).decode(),
              iter=PIN_ITERATIONS)
    try:
        Keychain(REMEMBER_SERVICE, REMEMBER_ACCOUNT).save(json.dumps(blob, ensure_ascii=False))
        return True
    except Exception:
        return False

def remembered_blob():
    try: raw=Keychain(REMEMBER_SERVICE, REMEMBER_ACCOUNT).load()
    except Exception: return None
    if not raw: return None
    try: return json.loads(raw)
    except Exception: return None

def remembered_unlock(pin):
    blob=remembered_blob()
    if not blob or not valid_pin(pin): return None
    try:
        salt=base64.b64decode(blob['salt']); expected=base64.b64decode(blob['hash'])
        actual=pin_hash(pin, salt, int(blob.get('iter', PIN_ITERATIONS)))
        return blob if hmac.compare_digest(expected, actual) else None
    except Exception:
        return None

def remembered_delete():
    try: Keychain(REMEMBER_SERVICE, REMEMBER_ACCOUNT).delete()
    except Exception: pass

def version_tuple(value):
    parts=[int(x) for x in re.findall(r'\d+', value or '')]
    return tuple((parts+[0,0,0])[:3])

def network_context():
    """Use verified HTTPS for both data sync and public updater requests."""
    context=ssl.create_default_context()
    if sys.platform=='darwin' and Path('/etc/ssl/cert.pem').is_file():
        context.load_verify_locations(cafile='/etc/ssl/cert.pem')
    return context

class UpdateError(ValueError):
    pass

def update_error_message(error,en=False):
    reason=getattr(error,'reason',error)
    if isinstance(reason,ssl.SSLCertVerificationError) or 'CERTIFICATE_VERIFY_FAILED' in str(reason):
        return ('HTTPS certificate verification failed while contacting GitHub. This is a network certificate issue, not an app-signing error. Check the date/time and HTTPS proxy, or download the update from the official release page in your browser. No update was installed.\n\n'
                if en else '连接 GitHub 时 HTTPS 证书校验失败。这是网络证书问题，不是应用未签名提示。请核对系统时间和 HTTPS 代理，或用浏览器从官方发布页下载更新。尚未安装更新。\n\n')+str(error)
    if isinstance(error,urllib.error.HTTPError):
        if error.code in (403,429):
            return ('GitHub refused the update check or rate-limited this connection. Retry later or use the official release page.\n\n' if en else 'GitHub 拒绝更新请求，或此网络触发了请求次数限制。请稍后重试，或从官方发布页下载。\n\n')+str(error)
    if isinstance(error,PermissionError):
        return ('The update location is not writable. Quit the app and install the official DMG manually.\n\n' if en else '更新位置没有写入权限。请退出程序后，用官方 DMG 手动安装。\n\n')+str(error)
    return ('Update failed; no successful installation has been confirmed.\n\n' if en else '更新失败，尚未确认安装成功。\n\n')+str(error)

RELEASE_ASSET=re.compile(r'research-progress-recorder-\d+\.\d+\.\d+-(?:Windows\.zip|macOS-(?:arm64|x64)\.dmg)')

def release_info():
    """公开 Release，无需令牌。GitHub API 对匿名请求按 IP 限流（共享出口网络常见）；
    遇到 403/429 时改走不受该额度限制的发布页与下载地址。"""
    req=urllib.request.Request('https://api.github.com/repos/'+RELEASE_REPO+'/releases/latest',
        headers={'User-Agent':APP_ID,'Accept':'application/vnd.github+json'})
    try:
        with urllib.request.urlopen(req,timeout=30,context=network_context()) as resp: return json.loads(resp.read().decode('utf-8'))
    except urllib.error.HTTPError as error:
        if error.code not in (403,429): raise
        return release_info_from_page()

def release_info_from_page():
    """从 github.com/<repo>/releases/latest 的跳转得到标签，再从同一 Release 的 SHA256SUMS.txt 得到安装包清单。
    返回与 API 相同结构（tag_name/assets），下载后仍按 SHA256SUMS 校验。"""
    base='https://github.com/'+RELEASE_REPO+'/releases'
    with urllib.request.urlopen(urllib.request.Request(base+'/latest',headers={'User-Agent':APP_ID}),timeout=30,context=network_context()) as resp:
        final=urllib.parse.urlparse(resp.geturl())
    match=re.fullmatch(r'/'+re.escape(RELEASE_REPO)+r'/releases/tag/(v\d+\.\d+\.\d+)',final.path)
    if final.scheme!='https' or final.netloc!='github.com' or not match:
        raise UpdateError('The public release page did not identify a version tag.')
    tag=match.group(1); download=base+'/download/'+tag+'/'
    with urllib.request.urlopen(urllib.request.Request(download+'SHA256SUMS.txt',headers={'User-Agent':APP_ID}),timeout=60,context=network_context()) as resp:
        lines=resp.read().decode('utf-8').splitlines()
    names=[]
    for line in lines:
        parts=line.split()
        if len(parts)>=2 and re.fullmatch(r'[0-9a-fA-F]{64}',parts[0]):
            name=parts[-1].lstrip('*')
            if RELEASE_ASSET.fullmatch(name) and name not in names: names.append(name)
    if not names: raise UpdateError('The public release checksum file lists no packages.')
    assets=[dict(name=name,browser_download_url=download+name) for name in names]
    assets.append(dict(name='SHA256SUMS.txt',browser_download_url=download+'SHA256SUMS.txt'))
    return dict(tag_name=tag,body='',assets=assets,source='release-page',html_url=base+'/tag/'+tag)

def update_asset(rel):
    arch='arm64' if platform.machine()=='arm64' else 'x64'
    for asset in rel.get('assets') or []:
        if str(asset.get('name','')).endswith('macOS-'+arch+'.dmg'): return asset
    return None

def download_update(rel, asset):
    """下载 DMG，并用同一 Release 的 SHA256SUMS.txt 校验；返回本地路径。"""
    if not any(x.get('name')=='SHA256SUMS.txt' for x in rel.get('assets') or []):
        raise ValueError('Release has no SHA256SUMS.txt; update cancelled.')
    name=str(asset.get('name') or '')
    if not name or Path(name).name!=name or '/' in name or '\\' in name:
        raise ValueError('Invalid update asset name')
    folder=Path(tempfile.mkdtemp(prefix='SRPRecorder2027-update-'))
    target=folder/name
    with urllib.request.urlopen(urllib.request.Request(asset['browser_download_url'],headers={'User-Agent':APP_ID}),timeout=120,context=network_context()) as resp, open(target,'wb') as out:
        shutil.copyfileobj(resp,out)
    sums=None
    for extra in rel.get('assets') or []:
        if str(extra.get('name',''))=='SHA256SUMS.txt': sums=extra
    if sums:
        with urllib.request.urlopen(urllib.request.Request(sums['browser_download_url'],headers={'User-Agent':APP_ID}),timeout=60,context=network_context()) as resp:
            lines=resp.read().decode('utf-8').splitlines()
        expected=None
        for line in lines:
            parts=line.split()
            if len(parts)>=2 and parts[-1].lstrip('*')==asset['name']: expected=parts[0].lower()
        digest=hashlib.sha256(target.read_bytes()).hexdigest()
        if not expected or digest!=expected:
            shutil.rmtree(folder,ignore_errors=True)
            raise ValueError('SHA-256 mismatch; the download was discarded.')
    return str(target)

def app_bundle_path():
    exe=Path(sys.executable).resolve()
    if exe.parent.name=='MacOS' and exe.parent.parent.name=='Contents' and exe.parents[2].suffix=='.app':
        return exe.parents[2]
    return None

def application_team(app):
    """Ad-hoc integrity signatures are not Developer ID distribution identities."""
    try:
        result=subprocess.run(['/usr/bin/codesign','-dv','--verbose=4',str(app)],capture_output=True,text=True,timeout=15)
    except (OSError,subprocess.SubprocessError): return None
    details=(result.stdout or '')+'\n'+(result.stderr or '')
    team=re.search(r'^TeamIdentifier=([A-Z0-9]{10})$',details,re.MULTILINE)
    if result.returncode or 'Authority=Developer ID Application:' not in details or not team: return None
    return team[1]

def update_install_plan(app):
    if app is None: return dict(automatic=False,reason='not-installed')
    app=Path(app)
    if 'AppTranslocation' in app.parts or app.as_posix().startswith('/Volumes/'):
        return dict(automatic=False,reason='disk-image')
    if not os.access(app.parent,os.W_OK): return dict(automatic=False,reason='not-writable')
    team=application_team(app)
    if not team: return dict(automatic=False,reason='unnotarized-build')
    return dict(automatic=True,reason='developer-id',team=team)

UPDATE_SCRIPT = r'''#!/bin/sh
set -eu
PID="$1"; DMG="$2"; APP="$3"; TEAM="$4"; STATUS="$5"; LOG="$6"
exec >>"$LOG" 2>&1
PHASE=waiting; MNT=""; MOVED=0; OLD="$APP.previous.$$"; NEW="$APP.new.$$"
report() { printf '%s\n' "$1" >"$STATUS.tmp"; mv "$STATUS.tmp" "$STATUS"; }
finish() {
  CODE=$?; trap - EXIT
  if [ "$CODE" -ne 0 ]; then
    if [ "$MOVED" -eq 1 ] && [ -d "$OLD" ]; then
      if [ -d "$APP" ]; then mv "$APP" "$APP.failed.$$" || true; fi
      mv "$OLD" "$APP" || true
    fi
    report "failed:$PHASE"
    open "$DMG" || true
  fi
  if [ -n "$MNT" ]; then hdiutil detach "$MNT" >/dev/null 2>&1 || true; rmdir "$MNT" 2>/dev/null || true; fi
  exit "$CODE"
}
trap finish EXIT
report pending
while kill -0 "$PID" 2>/dev/null; do sleep 0.5; done
PHASE=mount; MNT=$(mktemp -d)
hdiutil attach -nobrowse -readonly -mountpoint "$MNT" "$DMG" >/dev/null
SRC="$MNT/ResearchProgressRecorder.app"
[ -d "$SRC" ] && [ -d "$APP" ]
PHASE=signature
codesign --verify --deep --strict "$SRC"
codesign -dv --verbose=4 "$SRC" 2>&1 | grep -Fx "TeamIdentifier=$TEAM"
PHASE=gatekeeper
spctl --assess --type execute --verbose=2 "$SRC"
PHASE=copy
ditto "$SRC" "$NEW"
codesign --verify --deep --strict "$NEW"
PHASE=replace
mv "$APP" "$OLD"; MOVED=1
mv "$NEW" "$APP"
PHASE=launch
open "$APP"
report launched
'''

def install_update(dmg,log_directory=None):
    """Current ad-hoc builds use a visible manual install, preserving the running app."""
    app=app_bundle_path(); plan=update_install_plan(app)
    if not plan['automatic']:
        subprocess.run(['/usr/bin/open',str(dmg)],check=True,timeout=15)
        return plan
    directory=Path(log_directory or tempfile.mkdtemp(prefix='SRPRecorder2027-apply-'))
    directory.mkdir(parents=True,exist_ok=True)
    script=directory/('apply-update-'+uuid.uuid4().hex+'.sh')
    script.write_text(UPDATE_SCRIPT,encoding='utf-8'); script.chmod(0o755)
    status=directory/'last-update.txt'; log=directory/('update-'+uuid.uuid4().hex+'.log')
    subprocess.Popen(['/bin/sh',str(script),str(os.getpid()),str(dmg),str(app),plan['team'],str(status),str(log)],start_new_session=True)
    return dict(plan,log=str(log),status=str(status))

class GitHub:
    def __init__(self, config, token):
        self.repo = team_name(config.get('repo')); self.branch = config.get('branch') or 'main'; self.token = token
        if not token: raise ValueError('Enter your own GitHub token')
    def request(self, method, endpoint, data=None, raw=False, binary=False):
        url = 'https://api.github.com' + endpoint
        req = urllib.request.Request(url, data=None if data is None else json.dumps(data).encode(), method=method,
            headers={'Authorization': 'Bearer '+self.token, 'User-Agent': APP_ID,
                     'Accept': 'application/vnd.github.raw+json' if raw else 'application/vnd.github+json',
                     'X-GitHub-Api-Version': '2022-11-28', 'Content-Type': 'application/json'})
        context=network_context()
        with urllib.request.urlopen(req, timeout=120, context=context) as r:
            content = r.read(72_000_001)
            if len(content)>72_000_000: raise ValueError('GitHub response too large')
            if binary: return content
            text=content.decode('utf-8-sig')
            return text if raw else json.loads(text)
    def endpoint(self, path): return f'/repos/{self.repo}/contents/'+urllib.parse.quote(path, safe='/')
    def get(self, path):
        endpoint = self.endpoint(path)+'?ref='+urllib.parse.quote(self.branch, safe='')
        try: data = self.request('GET', endpoint)
        except urllib.error.HTTPError as e:
            if e.code == 404: return None, None
            raise
        if not isinstance(data, dict) or not data.get('sha'): raise ValueError('Not a readable GitHub file')
        text = self.request('GET', endpoint, raw=True) if data.get('encoding') == 'none' else base64.b64decode(data['content']).decode('utf-8-sig')
        return json.loads(text), data['sha']
    def put(self, path, data, sha):
        body = dict(message='sync: Research Progress Recorder '+VERSION, branch=self.branch,
                    content=base64.b64encode(json.dumps(data, ensure_ascii=False).encode()).decode())
        if sha: body['sha'] = sha
        self.request('PUT', self.endpoint(path), body)
    def login(self): return self.request('GET', '/user')['login']
    def members(self):
        try: return [x['name'] for x in self.request('GET', self.endpoint('team')+'?ref='+urllib.parse.quote(self.branch, safe='')) if x['type']=='dir']
        except urllib.error.HTTPError as e:
            if e.code == 404: return []
            raise
    def history(self, login, scope):
        for attempt in range(3):
            items, sha = self.get('sync/history.json'); items = items or []
            if not isinstance(items, list): raise ValueError('Invalid history JSON')
            items.append(dict(time=now(), user=login, scope=','.join(scope)))
            try: self.put('sync/history.json', items[-500:], sha); return
            except urllib.error.HTTPError as e:
                if attempt == 2 or e.code not in (409,422): raise
    def sync(self, local, scope, path, upload=True):
        for attempt in range(3):
            remote, sha = self.get(path); merged = merge(local, remote or empty(), scope)
            if not upload: return merged, 'Pulled'
            try: self.put(path, payload(merged, remote, scope), sha)
            except urllib.error.HTTPError as e:
                if attempt == 2 or e.code not in (409,422): raise
                continue
            note = 'Synced'
            try: self.history(self.login(), scope)
            except Exception as e: note += '; history update failed: '+str(e)
            return merged, note
    def personal(self, local, folder, research):
        folder = Path(folder)
        if not folder.is_dir(): raise ValueError('Choose a personal folder first')
        login = self.login(); profile, sha = self.get(f'team/{login}/profile.json')
        if profile is None:
            try: self.put(f'team/{login}/profile.json', dict(login=login, joined=now()), None)
            except urllib.error.HTTPError as e:
                if e.code not in (409,422): raise
        files = {'research.json':local['Entries'], 'documents.json':local['Documents']} if research else {'references.json':local['Refs']}
        for name, data in files.items():
            atomic(folder/name, data); _, sha = self.get(f'team/{login}/{name}'); self.put(f'team/{login}/{name}', data, sha)
        return 'Uploaded to team/'+login

def docx(folder, project, category, title, direct=False):
    folder = Path(folder) if direct else Path(folder)/'本地文档'; folder.mkdir(parents=True,exist_ok=True)
    safe = re.sub(r'[\x00-\x1f/\\:*?"<>|]', '_', title).strip(' .')[:100] or 'Untitled'
    while len(safe.encode('utf-8'))>230: safe=safe[:-1]
    target = folder/(safe+'.docx'); n=1
    while target.exists(): n+=1; target=folder/f'{safe} ({n}).docx'
    def para(text, bold=False):
        return '<w:p><w:r><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:cs="Times New Roman" w:eastAsia="楷体" w:hint="eastAsia"/>'+('<w:b/>' if bold else '')+'</w:rPr><w:t xml:space="preserve">'+escape(text)+'</w:t></w:r></w:p>'
    document = '<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>'+para(title,True)+para('项目 / Project：'+project)+para('日期 / Date：'+str(dt.date.today()))+para('')+para('此文档的目的 / Purpose',True)+para('')+''.join(para('') for _ in range(24))+'</w:body></w:document>'
    with zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED) as z:
        z.writestr('[Content_Types].xml','<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>')
        z.writestr('_rels/.rels','<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>')
        z.writestr('word/document.xml',document)
    return str(target)

def within(path, root):
    try: Path(path).resolve().relative_to(Path(root).resolve()); return True
    except ValueError: return False

def repo_problem_text(error, en):
    code=getattr(error,'code',None)
    if code==401:
        return 'Sign-in failed (401). Check your account and try again.' if en else '登录失败（401）。请核对账号后重试。'
    if code in (403,404):
        return ('Check the team repository and your access rights.' if en else '请核对团队仓库名称以及账号的访问权限。')+f' ({code})'
    return str(error)

def append_activity_to(api,path,login,action,detail,limit):
    for attempt in range(3):
        old,sha=api.get(path); rows=normalize_activity(old)
        rows.append(dict(time=now(),user=login,action=action,detail=detail))
        try: api.put(path,rows[-limit:],sha); return
        except urllib.error.HTTPError as error:
            if attempt==2 or error.code not in (409,422): raise

def append_activity(api, login, action, detail, to_public=True):
    targets=[(f'logs/private/{login}/activity.json',500)]
    if to_public: targets.append(('logs/public/activity.json',2000))
    for path,limit in targets: append_activity_to(api,path,login,action,detail,limit)

def normalize_activity(data):
    if not isinstance(data,list): return []
    return [{str(key).lower():value for key,value in row.items()}
            for row in data if isinstance(row,dict)]

def read_activity(api, path):
    data, sha = api.get(path)
    return normalize_activity(data)

def post_parse(name):
    if not name.endswith('.txt'): return None
    pid=name[:-4]
    if len(pid)<20 or not pid[:14].isdigit() or pid[14]!='-': return None
    rest=pid[15:]; dash=rest.rfind('-')
    if dash<=0: return None
    ts=pid[:14]
    return dict(id=pid,author=rest[:dash],time=f'{ts[:4]}-{ts[4:6]}-{ts[6:8]} {ts[8:10]}:{ts[10:12]}')

def list_posts(api, include_body=True):
    try: rows=api.request('GET',api.endpoint('posts')+'?ref='+urllib.parse.quote(api.branch,safe=''))
    except urllib.error.HTTPError as error:
        if error.code==404: return []
        raise
    out=[]
    for row in rows:
        if row.get('type')!='file' or not row.get('name','').endswith('.txt'): continue
        item=post_parse(row['name'])
        if not item: continue
        if include_body:
            try: item['body']=api.request('GET',api.endpoint('posts/'+row['name'])+'?ref='+urllib.parse.quote(api.branch,safe=''),raw=True)
            except urllib.error.HTTPError as error:
                if error.code==404: continue  # removed while the list was loading
                raise
        out.append(item)
    out.sort(key=lambda x:x['id'],reverse=True)
    return out

def read_ids(api,login):
    data,sha=api.get(f'posts/read/{login}.json')
    return set(data) if isinstance(data,list) else set()

def mark_read(api,login,pid):
    for attempt in range(3):
        data,sha=api.get(f'posts/read/{login}.json')
        ids=list(data) if isinstance(data,list) else []
        if pid not in ids: ids.append(pid)
        try: api.put(f'posts/read/{login}.json',ids[-2000:],sha); return
        except urllib.error.HTTPError as error:
            if attempt==2 or error.code not in (409,422): raise

def put_text(api,path,text):
    endpoint=api.endpoint(path); sha=None
    try: sha=api.request('GET',endpoint+'?ref='+urllib.parse.quote(api.branch,safe=''))['sha']
    except urllib.error.HTTPError as error:
        if error.code!=404: raise
    body={'message':'post: SRPRecorder2027 '+VERSION,'branch':api.branch,'content':base64.b64encode(text.encode()).decode()}
    if sha: body['sha']=sha
    api.request('PUT',endpoint,body)

def publish_post(api,login,body):
    pid=dt.datetime.utcnow().strftime('%Y%m%d%H%M%S')+'-'+login+'-'+uuid.uuid4().hex[:4]
    put_text(api,'posts/'+pid+'.txt',body); return pid

RELEASE_PAGE='https://github.com/'+RELEASE_REPO+'/releases/latest'

def write_update_log(folder,error):
    """保存一次更新失败的诊断信息（版本、系统、架构、错误原文与原始异常），不含令牌或用户资料。"""
    try:
        folder=Path(folder); folder.mkdir(parents=True,exist_ok=True)
        cause=getattr(error,'__cause__',None)
        lines=['SRPRecorder2027 update check',' time: '+now(),' version: '+VERSION,' platform: '+sys.platform+' '+platform.mac_ver()[0],
               ' architecture: '+platform.machine(),' message: '+str(error).replace('\n',' / '),
               ' cause: '+(type(cause).__name__+': '+str(cause) if cause else '-')]
        target=folder/('check-'+dt.datetime.now().strftime('%Y%m%d-%H%M%S')+'.log')
        target.write_text('\n'.join(lines)+'\n',encoding='utf-8'); return target
    except Exception: return None

def open_release_page():
    try:
        if sys.platform=='darwin': subprocess.run(['/usr/bin/open',RELEASE_PAGE],check=False,timeout=15)
        else:
            import webbrowser; webbrowser.open(RELEASE_PAGE)
    except Exception: pass

def legacy_data_present(home,marker_text=None):
    """0.1.x 及更早版本才有的文件或缓存结构；仅凭标记缺失不足以判定为旧版（与 Windows CleanUpgrade 一致）。"""
    if marker_text: return True
    home=Path(home)
    if (home/'personal.json').exists(): return True
    refs=home/'SRCRec'/'References'
    if not refs.is_dir(): return False
    if (refs/'references.json').exists() or (refs/'references').is_dir(): return True
    return any((d/'TeamConRef').is_dir() or (d/'references.json').exists() for d in refs.iterdir() if d.is_dir() and d.name!='Default')

def help_newlines(text):
    """使用说明统一为 LF 换行（Windows 客户端上传的是 CRLF）。"""
    return (text or '').replace('\r\n','\n').replace('\r','\n')

def delete_post(api,pid):
    endpoint=api.endpoint('posts/'+pid+'.txt')
    info=api.request('GET',endpoint+'?ref='+urllib.parse.quote(api.branch,safe=''))
    api.request('DELETE',endpoint,{'message':'post: delete','branch':api.branch,'sha':info['sha']})

def dialog_geometry(width,height,screen,parent):
    """计算弹窗尺寸和位置：screen 为 Tk 报告的主显示器 (x,y,w,h)，parent 为主窗口 (x,y,w,h)。
    Tk 在 macOS 上只知道主显示器；主窗口在副屏时改以主窗口自身为边界，避免把弹窗拉回主屏。"""
    sx,sy,sw,sh=screen; px,py,pw,ph=parent
    cx,cy=px+pw//2,py+ph//2
    if sx<=cx<sx+sw and sy<=cy<sy+sh:
        # 主显示器：为菜单栏、标题栏和 Dock 留出空间。
        bx,by,bw,bh,top_gap,bottom_gap,side_gap=sx,sy,sw,sh,28,48,32
    else:
        # 副显示器：主窗口一定完整落在某块屏幕上，以它为边界最安全。
        bx,by,bw,bh,top_gap,bottom_gap,side_gap=px,py,max(1,pw),max(1,ph),0,0,0
    width=max(1,min(width,bw-side_gap)); height=max(1,min(height,bh-top_gap-bottom_gap-24))
    left=max(bx,min(px+(pw-width)//2,bx+bw-width))
    top=max(by+top_gap,min(py+(ph-height)//2,by+bh-height-bottom_gap))
    return width,height,left,top

def records_folder(value, files_root, *, migrate=False, must_exist=True):
    """Resolve the active local directory, never silently switch a user's storage."""
    base=no_links(files_root)
    workspace=base/'PersonalWorkspaceSRRec'
    default=workspace/'Mat_Local'
    if not value:
        path=default
    else:
        if not Path(value).is_absolute(): raise ValueError('Choose an absolute records folder')
        path=no_links(value)
    if migrate and path==workspace: path=default
    if (path==base or path in base.parents or
            (base in path.parents and path!=default and default not in path.parents)):
        raise ValueError('请选择专用记录文件夹，而非程序目录或临时目录。 / Use a dedicated records folder, not app or temporary storage.')
    if must_exist and not path.is_dir():
        raise ValueError('记录文件夹不可用，请重新选择。 / Records folder unavailable. Please choose another folder.')
    return path

class Client:
    def clean_previous_data(self):
        """0.2.0 一次性迁移：清掉更早版本的软件数据（配置、日志、默认库副本、成员缓存），
        保留用户自己的本地进度文件夹。清理清单写到 upgrade_cleanup.log。"""
        marker=self.home/'data_version.txt'
        current=None
        try:
            if marker.exists():
                current=marker.read_text(encoding='utf-8-sig',errors='ignore').strip()
                if version_key(current) >= version_key(DATA_VERSION): return
        except Exception: pass
        refs=self.home/'SRCRec'/'References'
        if not legacy_data_present(self.home,current):
            # 没有 0.1.x 及更早版本的痕迹（例如新装后先放入了资料）：只记下版本，保留所有文件。
            try: marker.write_text(DATA_VERSION,encoding='utf-8')
            except Exception: pass
            return
        # 确认是旧版升级：移入 upgrade-backup-<时间>，不再直接删除，需要时可以找回。
        backup=self.home/('upgrade-backup-'+dt.datetime.now().strftime('%Y%m%d-%H%M%S')); moved=[]
        def keep(path):
            try:
                target=backup/path.relative_to(self.home); target.parent.mkdir(parents=True,exist_ok=True)
                shutil.move(str(path),str(target)); moved.append(str(path)+' -> '+str(target))
            except Exception: pass
        for name in ('config.json','research_log.json','progress.json','personal.json','workspace.json',
                     'sync_config.json','news.json','help_local.md','startup_error.txt'):
            if (self.home/name).exists(): keep(self.home/name)
        if refs.is_dir():
            default=refs/'Default'
            if default.is_dir():
                for f in [f for f in default.rglob('*') if f.is_file() and f.name.lower()!='readme.txt']: keep(f)
            for d in [d for d in refs.iterdir() if d.is_dir() and d.name!='Default']:
                if (d/'TeamConRef').is_dir(): keep(d/'TeamConRef')
                for f in list(d.glob('references.json')): keep(f)
        try: marker.write_text(DATA_VERSION,encoding='utf-8')
        except Exception: pass
        try: (self.home/'upgrade_cleanup.log').write_text('\n'.join(moved),encoding='utf-8')
        except Exception: pass
    def __init__(self, root, home=None, smoke=False):
        import tkinter as tk
        from tkinter import ttk, filedialog, messagebox, simpledialog
        self.tk,self.ttk,self.fd,self.mb,self.ask=tk,ttk,filedialog,messagebox,simpledialog
        self.root=root; self.home=Path(home or Path.home()/'Library'/'Application Support'/APP_ID)
        self.home.mkdir(parents=True,exist_ok=True)
        self.files_root=self.home/'SRCRec'; self.files_root.mkdir(exist_ok=True)
        self.default=self.files_root/'References'/'Default'; self.default.mkdir(parents=True,exist_ok=True)
        # 公共资料（PublicLib）：远端 public/ 的本机副本，永久保存（与 Windows 一致）。
        self.public_lib=self.files_root/'References'/'PublicLib'; self.public_lib.mkdir(parents=True,exist_ok=True)
        # 工作区：PersonalWorkspaceSRRec + Mat_Local / Reference / Public_Temp（与 Windows 同构）
        self.workspace=self.files_root/'PersonalWorkspaceSRRec'
        self.mat_local=self.workspace/'Mat_Local'
        self.reference_dir=self.workspace/'Reference'
        self.public_temp=self.workspace/'Public_Temp'
        for _folder in (self.workspace,self.mat_local,self.reference_dir,self.public_temp): _folder.mkdir(parents=True,exist_ok=True)
        self.clear_public_temp()
        self.migrate_legacy()
        self.configfile=self.home/'config.json'; self.datafile=self.home/'research_log.json'
        self.clean_previous_data()
        self.config=json.loads(self.configfile.read_text(encoding='utf-8-sig')) if self.configfile.exists() else {}
        # Keep legacy research JSON intact. 0.1.0 file channels never rewrite it.
        if self.datafile.exists(): normalize(json.loads(self.datafile.read_text(encoding='utf-8-sig')))
        self.en=self.config.get('language','zh')=='en'; self.busy=False; self.events=queue.Queue()
        try: self.team_repo=team_name(self.config.get('repo'))
        except ValueError: self.team_repo=''
        self._team_storage()
        self.smoke=smoke; self.disabled=[]; self.login=''
        self.session_token=''; self.session_login=''
        self.saved=None if smoke else remembered_blob(); self.use_token_mode=False
        self.background=queue.Queue()
        self._posts_pending=False; self._news_timer=None; self._result_timer=None
        self._closing=False; self._poll_timer=None
        # A disconnected external drive must not redirect work to another folder.
        try:
            progress=records_folder(self.config.get('progress'),self.files_root,migrate=True,must_exist=False)
        except (ValueError,OSError):
            progress=self.config.get('progress') or self.mat_local
        self.config['progress']=str(progress)
        atomic(self.configfile,self.config)
        root.title('SRPRecorder2027 · '+VERSION)
        screen=(root.winfo_screenwidth(),root.winfo_screenheight())
        available=(max(680,screen[0]-32),max(500,screen[1]-100))
        root.geometry(f'{min(1120,available[0])}x{min(760,available[1])}')
        root.minsize(min(880,available[0]),min(580,available[1]))
        self.build(); root.protocol('WM_DELETE_WINDOW',self.close)
        root.bind('<Destroy>',self._cancel_timers,add='+')
        self._poll_timer=root.after(100,self.poll)
        if not smoke: self._result_timer=root.after(300,self.show_update_result)
    def tr(self,zh,en):
        if not hasattr(self,'_translations'): self._translations={}
        self._translations[zh]=(zh,en); self._translations[en]=(zh,en)
        return en if getattr(self,'en',False) else zh
    def display_language(self,text):
        pairs=getattr(self,'_translations',{})
        pair=pairs.get(text)
        if pair: return pair[1 if self.en else 0]
        # Dynamic statuses append an account or count to a translated prefix.
        for source in sorted(pairs,key=len,reverse=True):
            if source and source[-1:] in (' ', '：', ':') and text.startswith(source):
                return pairs[source][1 if self.en else 0]+text[len(source):]
        return text
    def toggle_language(self):
        if self.busy: return
        self.en=not self.en
        self.config['language']='en' if self.en else 'zh'
        atomic(self.configfile,self.config)
        def translate(widget):
            kind=widget.winfo_class()
            if kind in ('TLabel','TButton','TCheckbutton','Label','Button','TLabelframe'):
                if hasattr(widget,'_captions'):
                    widget.configure(text=widget._captions[1 if self.en else 0])
                elif not getattr(widget,'_literal',False):
                    widget.configure(text=self.display_language(str(widget.cget('text'))))
            elif kind=='Treeview':
                for column in widget['columns']:
                    widget.heading(column,text=self.display_language(widget.heading(column,'text')))
            for child in widget.winfo_children(): translate(child)
        translate(self.root)
        for i,(zh,en) in enumerate(self.tab_labels):
            self.tab_base[i]=self.tr(zh,en)
            old=str(self.book.tab(i,'text'))
            self.book.tab(i,text=('🔴 ' if old.startswith('🔴') else '')+self.tab_base[i])
        self.lang_btn.configure(text='中文' if self.en else 'EN')
        self.status.set(self.display_language(self.status.get()))
        self.update_login_ui()
        self.personal_label.configure(text=self.personal_display())
        self.refresh_references()
        if hasattr(self,'progress_tree'): self.refresh_progress_files()
        # Button intrinsic widths change with the language even when the bar
        # itself has not resized. Re-measure hidden and visible bars once.
        for bar in getattr(self,'_bars',[]):
            if bar.winfo_exists(): bar._reflow()
        for item in self.members_tree.get_children():
            values=list(self.members_tree.item(item,'values'))
            if len(values)>1:
                values[1]=self.display_language(values[1]); self.members_tree.item(item,values=values)
    def button(self,parent,zh,en,command,primary=False):
        b=self.ttk.Button(parent,text=self.tr(zh,en),command=lambda:self.guarded(command))
        b._captions=(zh,en)
        # 主要操作用系统默认按钮样式（macOS 上为蓝色），与 Windows 的蓝底主要按钮对应。
        if primary: b.configure(default='active')
        if hasattr(parent,'_flow_buttons'):
            parent._flow_buttons.append(b); parent._reflow()
        else: b.pack(side='left',padx=4,pady=5)
        return b
    def flow_bar(self,parent,**pack_options):
        bar=self.ttk.Frame(parent,height=34); bar.pack(fill='x',**pack_options)
        bar._flow_buttons=[]; bar._flow_key=None
        if not hasattr(self,'_bars'): self._bars=[]
        self._bars=[b for b in self._bars if b.winfo_exists()]+[bar]
        def reflow(event=None):
            if not bar.winfo_exists(): return
            available=max(1,bar.winfo_width())
            key=(available,tuple((b.winfo_reqwidth(),b.winfo_reqheight()) for b in bar._flow_buttons))
            if key==bar._flow_key: return
            bar._flow_key=key; x=4; y=5; line=0
            for b in bar._flow_buttons:
                width=min(b.winfo_reqwidth(),max(1,available-8)); height=b.winfo_reqheight()
                if x>4 and x+width+4>available: x=4; y+=line+10; line=0
                b.place(x=x,y=y,width=width,height=height)
                x+=width+8; line=max(line,height)
            bar.configure(height=y+line+5)
        bar._reflow=reflow; bar.bind('<Configure>',reflow); bar.bind('<Map>',reflow)
        return bar
    def bottom_bar(self,win,flow=False,**pad):
        """弹窗按钮栏：放在底部并排在打包顺序最前，弹窗缩小时先压缩内容而不是按钮。"""
        bar=self.flow_bar(win) if flow else self.ttk.Frame(win)
        first=[w for w in win.pack_slaves() if w is not bar]
        bar.pack_configure(side='bottom',fill='x',**pad,**({'before':first[0]} if first else {}))
        return bar
    def wrapped_label(self,parent,text,pack_options=None,**options):
        label=self.ttk.Label(parent,text=text,wraplength=100,**options)
        label.pack(fill='x',**(pack_options or {}))
        label.bind('<Configure>',lambda e:label.configure(wraplength=max(100,e.width-4)))
        return label
    def guarded(self,fn):
        if self.busy: return
        try: fn()
        except Exception as error: self.mb.showerror(self.tr('操作失败','Operation failed'),str(error),parent=self.root)
    def _cancel_timers(self,event=None):
        if event is not None and event.widget is not self.root: return
        self._closing=True
        for key in ('_news_timer','_poll_timer','_result_timer'):
            timer=getattr(self,key,None)
            if timer:
                try: self.root.after_cancel(timer)
                except self.tk.TclError: pass
                setattr(self,key,None)
    def close(self):
        if self.busy:
            self.mb.showinfo('SRPRecorder2027',self.tr('请等待当前传输完成。','Wait for the current transfer to finish.'))
            return False
        try:
            if getattr(self,'help_dirty',False): self.save_help_draft()
        except OSError as error:
            self.mb.showerror('SRPRecorder2027',self.tr('未能保存草稿，窗口保持打开：','Draft not saved. The window was left open: ')+str(error),parent=self.root)
            return False
        self._cancel_timers()
        self.clear_public_temp()
        self.root.destroy()
        return True
    def poll(self):
        self._poll_timer=None
        if self._closing: return
        try:
            while not self.background.empty():
                account,folder,repo,sig=self.background.get_nowait()
                self.news_busy=False
                if account==self.session_login and folder==self.config.get('progress') and repo==self.team_repo:
                    self.apply_news(sig)
            if not self.events.empty():
                done,result,error=self.events.get_nowait(); self.busy=False
                for w,state in self.disabled:
                    try: w.configure(state=state)
                    except self.tk.TclError: pass
                self.disabled=[]
                if error:
                    self.status.set(self.tr('更新未完成，详见错误说明。','Update incomplete; see the error details.') if isinstance(error,UpdateError) else self.tr('操作未完成，请查看错误详情。','Action incomplete. See details.'))
                    if isinstance(error,UpdateError): self.update_failed(error)
                    else: self.mb.showerror('SRPRecorder2027',str(error),parent=self.root)
                else:
                    self.status.set(self.tr('就绪','Ready'))
                    done(result)
            # Sign-in starts a roster request. Do not lose Quick Post because
            # run() disallows simultaneous foreground tasks; start it when shown.
            if not self._closing and self._posts_pending and not self.busy and self.session_token and self.book.index(self.book.select())==1:
                self._posts_pending=False
                self.refresh_posts()
        except Exception as failure:
            if not self._closing: self.mb.showerror('SRPRecorder2027',str(failure),parent=self.root)
        finally:
            if not self._closing: self._poll_timer=self.root.after(100,self.poll)
    def run(self,work,done):
        if self.busy or self._closing: return
        self.busy=True; self.status.set(self.tr('正在处理…','Working…')); self.disabled=[]
        def disable(w):
            for child in w.winfo_children(): disable(child)
            try:
                state=w.cget('state'); self.disabled.append((w,state)); w.configure(state='disabled')
            except Exception: pass
        disable(self.root)
        def job():
            try: self.events.put((done,work(),None))
            except Exception as error: self.events.put((done,None,error))
        threading.Thread(target=job,daemon=True).start()
    def build(self):
        ttk=self.ttk
        # Keep the platform's native tab, button and focus rendering; use a
        # single, quiet hierarchy for the app header, section tools and status.
        import tkinter.font as tkfont
        line=tkfont.nametofont('TkDefaultFont').metrics('linespace')
        style=ttk.Style(self.root)
        style.configure('Treeview',rowheight=max(26,line+10))
        style.configure('Treeview.Heading',font='TkHeadingFont')
        style.configure('Section.TLabelframe.Label',font='TkHeadingFont')
        self.root.columnconfigure(0,weight=1); self.root.rowconfigure(1,weight=1)
        header=self.tk.Frame(self.root,bg='#142844',padx=18,pady=9)
        header.grid(row=0,column=0,sticky='ew'); header.columnconfigure(1,weight=1)
        self.tk.Label(header,text='SRPRecorder',font=('',17,'bold'),fg='#ffffff',bg='#142844').grid(row=0,column=0,sticky='w')
        self.tk.Label(header,text=self.tr('研究进度记录','Research Progress'),font=('',12),fg='#c1d3f3',bg='#142844').grid(row=0,column=1,sticky='w',padx=(12,0))
        self.lang_btn=ttk.Button(header,text=('中文' if self.en else 'EN'),command=self.toggle_language,width=6)
        self.repo_btn=ttk.Button(header,text=self.tr('团队仓库','Team Repository'),command=lambda:self.guarded(self.configure_repository))
        self.repo_btn.grid(row=0,column=2,padx=(6,10))
        self.lang_btn.grid(row=0,column=3,sticky='e')
        self.book=ttk.Notebook(self.root); self.book.grid(row=1,column=0,sticky='nsew',padx=14,pady=(12,6))
        self.book.bind('<<NotebookTabChanged>>', lambda e:self.on_tab_changed(e))
        for index in range(6):
            self.root.bind(('<Command-' if sys.platform=='darwin' else '<Control-')+str(index+1)+'>',
                lambda _,i=index:self.guarded(lambda:self.book.select(i)))
        self.tabs=[]; self.tab_base=[]
        self.tab_labels=[('成员资料','Members'),('Quick Post','Quick Post'),('参考资料','References'),('本地记录','Local Records'),('进度同步','Progress Sync'),('使用说明','Help')]
        for zh,en in self.tab_labels:
            label=('Quick Post' if zh=='Quick Post' else self.tr(zh,en))
            panel=ttk.Frame(self.book,padding=(14,10)); self.book.add(panel,text=label); self.tabs.append(panel); self.tab_base.append(label)
        self.news_seen=dict(self.config.get('news') or {})
        self.build_login_bar()
        self.status=self.tk.StringVar(value=self.tr('就绪','Ready'))
        bottom=ttk.Frame(self.root,padding=(12,4)); bottom.grid(row=3,column=0,sticky='ew')
        bottom.columnconfigure(1,weight=1)
        self.update_btn=ttk.Button(bottom,text=self.tr('检查更新','Check updates'),command=self.check_updates)
        self.update_btn.grid(row=0,column=0,pady=2,sticky='w')
        status_label=ttk.Label(bottom,textvariable=self.status,padding=(8,2),width=1)
        status_label.grid(row=0,column=1,sticky='ew')
        # Long status and path strings must not push action rows off-screen.
        self.version_label=ttk.Label(bottom,text='v'+VERSION,foreground='#8a93a3')
        self.version_label.grid(row=0,column=2,padx=6,sticky='e')
        self.build_team(); self.build_posts(); self.build_references(); self.build_progress(); self.build_sync(); self.build_help()
        self.update_login_ui()
    def build_login_bar(self):
        bar=self.ttk.Frame(self.root,padding=(16,6)); bar.grid(row=2,column=0,sticky='ew')
        self.account_bar=bar
        self.avatar=self.tk.Canvas(bar,width=40,height=40,highlightthickness=0)
        try: self.avatar.configure(bg=self.root.cget('bg'))
        except Exception: pass
        self.avatar.pack(side='left')
        info=self.ttk.Frame(bar); info.pack(side='left',padx=10,anchor='w')
        self.login_name=self.ttk.Label(info,text='',font=('',11,'bold')); self.login_name.pack(anchor='w')
        self.login_hint=self.ttk.Label(info,text='',foreground='#5e697a'); self.login_hint.pack(anchor='w')
        self.login_name._literal=True
        self.token_frame=self.ttk.Frame(bar)
        self.login_token=self.tk.StringVar()
        self.login_entry=self.ttk.Entry(self.token_frame,textvariable=self.login_token,show='●',width=16)
        self.login_entry.bind('<Return>',lambda _:self.guarded(self.sign_in))
        self.login_show=self.tk.BooleanVar(value=False)
        self.login_show_btn=self.ttk.Checkbutton(self.token_frame,text=self.tr('显示','Show'),variable=self.login_show,command=self.toggle_login_show)
        self.login_show_btn.pack(side='right',padx=3)
        self.remember_var=self.tk.BooleanVar(value=False)
        self.remember_btn=self.ttk.Checkbutton(self.token_frame,text=self.tr('记住登录','Remember'),variable=self.remember_var)
        self.remember_btn.pack(side='right',padx=3)
        self.login_btn=self.ttk.Button(self.token_frame,text=self.tr('登录','Sign In'),command=self.sign_in,default='active')
        self.login_btn.pack(side='right',padx=4,before=self.login_show_btn)
        self.login_entry.pack(side='left',padx=6,fill='x',expand=True)
        self.pin_frame=self.ttk.Frame(bar)
        self.login_pin=self.tk.StringVar()
        self.pin_entry=self.ttk.Entry(self.pin_frame,textvariable=self.login_pin,show='●',width=8,validate='key',validatecommand=(self.root.register(self.validate_pin),'%P'))
        self.pin_entry.pack(side='left',padx=6)
        self.pin_entry.bind('<Return>',lambda e:self.unlock_saved())
        self.unlock_btn=self.ttk.Button(self.pin_frame,text=self.tr('解锁','Unlock'),command=self.unlock_saved,default='active')
        self.unlock_btn.pack(side='left',padx=3)
        self.use_token_btn=self.ttk.Button(self.pin_frame,text=self.tr('改用令牌','Use token'),command=self.switch_to_token)
        self.use_token_btn.pack(side='left',padx=3)
        self.forget_btn=self.ttk.Button(self.pin_frame,text=self.tr('忘记','Forget'),command=self.forget_saved)
        self.forget_btn.pack(side='left',padx=3)
        self.logout_btn=self.ttk.Button(bar,text=self.tr('退出','Sign Out'),command=self.sign_out)
    def validate_pin(self,value):
        return value=='' or (value.isdigit() and len(value)<=6)
    def saved_login(self):
        return (self.saved or {}).get('login')
    def draw_avatar(self):
        if not hasattr(self,'avatar'): return
        c=self.avatar; c.delete('all')
        who=self.session_login or self.saved_login()
        initial=(who[:1].upper() if who else '?')
        color='#265fca' if who else '#53637c'
        c.create_oval(2,2,38,38,fill=color,outline='')
        c.create_text(20,20,text=initial,fill='white',font=('',13,'bold'))
    def update_login_ui(self):
        if not hasattr(self,'login_name'): return
        signed=bool(self.session_login)
        saved=(self.saved is not None) and not getattr(self,'use_token_mode',False) and not signed
        who=self.session_login if signed else (self.saved_login() if saved else None)
        self.login_name.configure(text=who if who else self.tr('未登录','Not signed in'))
        self.login_hint.configure(text=self.tr('已登录 GitHub','Signed in with GitHub') if signed else (self.tr('6 位 PIN 解锁','Unlock with PIN') if saved else self.tr('输入密钥后登录','Enter token, then Sign In')))
        if signed:
            self.token_frame.pack_forget(); self.pin_frame.pack_forget(); self.logout_btn.pack(side='left',padx=4)
        elif saved:
            self.token_frame.pack_forget(); self.logout_btn.pack_forget(); self.pin_frame.pack(side='left',padx=4)
            self.pin_entry.focus_set()
        else:
            self.pin_frame.pack_forget(); self.logout_btn.pack_forget(); self.token_frame.pack(side='left',padx=0,fill='x',expand=True)
        if hasattr(self,'help_text'): self.help_text.configure(state='normal' if signed else 'disabled')
        for action in getattr(self,'sync_actions',[])+getattr(self,'login_actions',[]): action.configure(state='normal' if signed else 'disabled')
        if hasattr(self,'post_text'): self.post_text.configure(state='normal' if signed else 'disabled')
        self.draw_avatar()
        self.update_github_state()
        if hasattr(self,'sync_header'):
            self.sync_header.configure(text=(self.tr('团队仓库 · ','Team · ')+self.team_repo) if self.team_repo else self.tr('先设置团队仓库，再登录 GitHub。','Choose a team repository, then sign in.'))
    def update_github_state(self):
        if not hasattr(self,'github_state'): return
        signed=bool(self.session_login)
        self.github_state.configure(text=(self.tr('已连接 GitHub：','Connected to GitHub: ')+self.session_login) if signed else self.tr('未连接 GitHub','Not connected'))
        self.github_state.configure(foreground='#1a8a56' if signed else '#5e697a')
    def toggle_login_show(self):
        self.login_entry.configure(show='' if self.login_show.get() else '●')
    def ask_pin(self,confirm=True):
        pin=self.ask.askstring(self.tr('设置 6 位 PIN','Set a 6-digit PIN'),self.tr('下次启动用这个 PIN 解锁；忘记只能重新输入令牌。','You will unlock with this PIN next time; if you forget it, sign in with your token again.'),show='●',parent=self.root)
        if pin is None: return None
        pin=pin.strip()
        if not valid_pin(pin):
            self.mb.showinfo('SRPRecorder2027',self.tr('请输入 6 位数字。','Enter exactly 6 digits.'),parent=self.root); return None
        if confirm:
            again=self.ask.askstring(self.tr('确认 PIN','Confirm PIN'),self.tr('再次输入 6 位 PIN','Enter the 6 digits again'),show='●',parent=self.root)
            if again is None: return None
            if again.strip()!=pin:
                self.mb.showinfo('SRPRecorder2027',self.tr('两次输入不一致。','The two PINs do not match.'),parent=self.root); return None
        return pin
    def sign_in(self):
        if self.busy or self.session_token: return
        token=self.login_token.get().strip()
        if not token:
            self.mb.showinfo('SRPRecorder2027',self.tr('请粘贴 GitHub 访问密钥。','Paste your GitHub token first.'),parent=self.root); return
        if not self.team_repo and not self.configure_repository(): return
        target=self.team_repo
        def work():
            try:
                api=GitHub({'repo':target,'branch':'main'},token)
                login=api.login(); api.login_cached=login
                return login,None
            except Exception as error:
                return None,str(error)
        def done(result):
            login,error=result
            if error:
                self.mb.showerror('SRPRecorder2027',self.tr('登录失败：','Sign-in failed: ')+error,parent=self.root)
                return
            self.session_login=login; self.session_token=token; self.login=login
            self.login_token.set(''); self.use_token_mode=False
            if self.remember_var.get():
                pin=self.ask_pin(True)
                if pin and remembered_save(login, token, pin):
                    self.saved=remembered_blob(); self.config['pin_fails']=0; atomic(self.configfile,self.config)
                    self.mb.showinfo('SRPRecorder2027',self.tr('已保存登录，下次用 6 位 PIN 解锁。','Saved; next time unlock with your 6-digit PIN.'),parent=self.root)
                elif pin:
                    self.mb.showwarning('SRPRecorder2027',self.tr('保存到钥匙串失败。','Could not save to the Keychain.'),parent=self.root)
                self.remember_var.set(False)
            self.update_login_ui(); self._after_login()
            self.status.set(self.tr('已登录 ','Signed in as ')+login)
        self.run(work,done)
    @staticmethod
    def verified_saved_identity(blob, target):
        token=blob.get('token','')
        expected=blob.get('login','')
        if not isinstance(expected,str) or not expected.strip() or not isinstance(token,str) or not token.strip():
            raise ValueError('The saved GitHub sign-in is incomplete')
        verified=GitHub({'repo':target,'branch':'main'},token).login()
        if not isinstance(verified,str) or expected.casefold()!=verified.casefold():
            raise ValueError('The saved token belongs to a different GitHub account')
        return verified,token
    def unlock_saved(self):
        if not self.saved or self.busy or self.session_token: return
        if not self.team_repo and not self.configure_repository(): return
        pin=self.login_pin.get().strip()
        if not valid_pin(pin):
            self.status.set(self.tr('请输入 6 位数字。','Enter 6 digits.')); return
        blob=remembered_unlock(pin)
        self.login_pin.set('')
        if not blob:
            fails=int(self.config.get('pin_fails',0))+1
            self.config['pin_fails']=fails; atomic(self.configfile,self.config)
            if fails>=5:
                remembered_delete(); self.saved=None; self.use_token_mode=False
                self.config['pin_fails']=0; atomic(self.configfile,self.config); self.update_login_ui()
                self.mb.showwarning('SRPRecorder2027',self.tr('连续 5 次 PIN 错误，已清除保存的登录。请改用令牌登录。','Too many wrong PINs; the saved sign-in was cleared. Sign in with your token.'),parent=self.root)
            else:
                self.login_hint.configure(text=self.tr('PIN 错误，还可尝试 ','Wrong PIN, tries left: ')+str(5-fails)+self.tr(' 次',''))
            return
        self.config['pin_fails']=0; atomic(self.configfile,self.config)
        # A local PIN is not proof of a valid server session. Verify on every unlock,
        # including when the team repository was already configured on a previous run.
        target=self.team_repo
        def work():
            try:
                return self.verified_saved_identity(blob,target),None
            except urllib.error.HTTPError as error:
                return None,'invalid' if error.code==401 else 'unverified'
            except Exception:
                return None,'unverified'
        def done(result):
            identity,error=result
            if error:
                self.session_login=''; self.session_token=''; self.login=''
                if error=='invalid':
                    self.saved=None; self.use_token_mode=True
                    message=self.tr('保存的 GitHub 令牌已失效。请用新的令牌登录。','Your saved GitHub token is no longer valid. Sign in with a new token.')
                else:
                    message=self.tr('无法验证保存的登录。请重试，或使用令牌登录。','Could not verify saved sign-in. Retry or sign in with a token.')
                self.update_login_ui(); self.status.set(message)
                return
            self.session_login,self.session_token=identity; self.login=self.session_login
            self.use_token_mode=False; self.update_login_ui()
            self._after_login()
            self.status.set(self.tr('已登录：','Signed in as ')+self.session_login)
        self.run(work,done)
    def _after_login(self):
        self._posts_pending=True
        self.post_status.configure(text=self.tr('打开本页即可刷新未读帖子。','Open this page to refresh unread posts.'))
        self.team()
        self._news_tick()
    def switch_to_token(self):
        self.use_token_mode=True; self.update_login_ui()
    def forget_saved(self):
        if not self.saved: return
        if not self.mb.askyesno('SRPRecorder2027',self.tr('忘记这台电脑上保存的登录？下次需要用令牌登录。','Forget the saved sign-in? You will need your token next time.'),parent=self.root): return
        remembered_delete(); self.saved=None; self.use_token_mode=False
        self.config['pin_fails']=0; atomic(self.configfile,self.config); self.update_login_ui()
    def sign_out(self):
        if getattr(self,'busy',False): return
        if not self.mb.askyesno('SRPRecorder2027',self.tr('退出登录将直接关闭程序，确定退出？','Signing out closes the app. Continue?'),parent=self.root): return
        if self.close() is not False:
            self.session_login=''; self.session_token=''; self.login=''
    def require_login(self):
        if self.session_token: return True
        self.mb.showinfo('SRPRecorder2027',self.tr('请先在窗口底部登录 GitHub 账号。','Sign in at the bottom first.'),parent=self.root)
        return False
    def on_tab_changed(self,event=None):
        try: index=self.book.index(self.book.select())
        except Exception: return
        self.mark_news_seen(index)
        if index==3 and hasattr(self,'progress_tree') and not self.busy: self.refresh_progress_files()
        if index==1 and getattr(self,'_posts_pending',False) and not self.busy:
            self._posts_pending=False
            self.refresh_posts()
    def news_state(self,session=None):
        repo,login,credential=session or (getattr(self,'team_repo',''),self.session_login,self.session_token)
        api=GitHub({'repo':repo,'branch':'main'},credential)
        posts=list_posts(api,include_body=False); read=set(read_ids(api,login))
        unread=len([p for p in posts if p.get('id') not in read])
        newest=max([str(p.get('id') or '') for p in posts] or ['-'])
        members=','.join(sorted(FileChannels(api).members()))
        def shas(path):
            # 远端文件夹的“名称=sha”清单；文件新增、删除或修改都会改变它（日志已取消，红点只看实际内容）。
            try:
                rows=api.request('GET',api.endpoint(path)+'?ref='+urllib.parse.quote(api.branch,safe=''))
                return ';'.join(sorted(f"{r.get('name')}={r.get('sha')}" for r in rows if isinstance(r,dict) and r.get('type')=='file')) or '-'
            except Exception: return '-'
        local=[]
        try:
            folder=records_folder(self.config.get('progress'),self.files_root) if hasattr(self,'files_root') else self.mat_local
            for folder in (folder,self.reference_dir):
                if folder.is_dir():
                    for file in candidate_files(folder):
                        stat=file.stat(); local.append((str(file),stat.st_size,stat.st_mtime_ns))
        except Exception: pass
        local_signature=hashlib.sha256(repr(sorted(local)).encode('utf-8')).hexdigest()
        help_sha='-'
        try: help_sha=api.request('GET',api.endpoint('help/help.md')+'?ref='+urllib.parse.quote(api.branch,safe='')).get('sha','-')
        except Exception: pass
        # 与 Windows 一致：成员目录、未读帖子、默认库与公共资料库文件、本机文件、help.md。
        return {0:'team:'+members,
                1:'posts:%d|%s'%(unread,newest),
                2:'refs:%s|%s'%(shas('default'),shas(PUBLIC_REMOTE_DIR)),
                3:'progress:'+local_signature,
                5:'help:'+help_sha}
    def update_news(self):
        """栏目未读红点：后台线程取状态（不禁用界面），完成后回到主线程更新标签。"""
        if not self.session_token or not getattr(self,'tab_base',None): return
        if getattr(self,'news_busy',False) or self._closing or self.smoke: return
        self.news_busy=True
        account,folder,repo=self.session_login,self.config.get('progress'),self.team_repo
        session=(repo,account,self.session_token)
        def job():
            try: sig=self.news_state(session)
            except Exception: sig=None
            # Never call Tk from a worker; discard stale results in poll().
            self.background.put((account,folder,repo,sig))
        threading.Thread(target=job,daemon=True).start()
    def apply_news(self,sig):
        self.news_busy=False
        if not sig: return
        self.news_sig=sig
        current=self.book.index(self.book.select())
        for idx,value in sig.items():
            seen=self.news_seen.get(str(idx))
            if seen is None or idx==current:
                self.news_seen[str(idx)]=value; self.book.tab(idx,text=self.tab_base[idx]); continue
            badge=(seen!=value and idx!=current)
            try: self.book.tab(idx,text=(('🔴  ' if badge else '')+self.tab_base[idx]))
            except Exception: pass
        self.config['news']=self.news_seen; atomic(self.configfile,self.config)
    def mark_news_seen(self,idx):
        if getattr(self,'tab_base',None):
            try: self.book.tab(idx,text=self.tab_base[idx])
            except Exception: pass
        sig=getattr(self,'news_sig',None)
        value=sig.get(idx,sig.get(str(idx))) if sig else None
        if value is not None and self.news_seen.get(str(idx))!=value:
            self.news_seen[str(idx)]=value; self.config['news']=self.news_seen; atomic(self.configfile,self.config)
    def _news_tick(self):
        try: self.update_news()
        finally:
            if not self.smoke and not self._closing:
                self._news_timer=self.root.after(90000,self._news_tick)
    def log_activity(self,api,login,action,detail):
        """活动日志已取消（用户 2026-11-05 要求）：不再写入任何日志，只在操作后刷新红点。"""
        try: self.update_news()
        except Exception: pass
    def _team_storage(self):
        self.team_id=hashlib.sha256(self.team_repo.casefold().encode()).hexdigest()[:24] if self.team_repo else ''
        root=self.files_root/'References'
        self._help_root=self.home
        if self.team_id:
            root=root/'Teams'/self.team_id
            self._help_root=self.home/'Teams'/self.team_id
        self.default=root/'Default'; self.public_lib=root/'PublicLib'
        for path in (self._help_root,self.default,self.public_lib):
            no_links(path).mkdir(parents=True,exist_ok=True)
    def help_file(self):
        return getattr(self,'_help_root',self.home)/'help_local.md'
    def draft_key(self):
        return 'help_draft_dirty'+(':'+self.team_id if getattr(self,'team_id',None) else '')
    def configure_repository(self):
        if self.busy: return False
        answer=self.ask.askstring(self.tr('团队仓库','Team Repository'),
             self.tr('输入团队提供的 owner/name，不要粘贴链接或登录凭据。','Enter owner/name, not a URL or a credential.'),
             initialvalue=self.team_repo,parent=self.root)
        if answer is None: return False
        try: name=team_name(answer)
        except ValueError as error:
            self.mb.showinfo('SRPRecorder2027',str(error),parent=self.root)
            return False
        if self.team_repo.casefold()==name.casefold(): return True
        if self.post_text.get('1.0','end-1c').strip():
            self.mb.showinfo('SRPRecorder2027',self.tr('请先保存或清空未发布的帖子。','Save or clear the unsent post before switching teams.'),parent=self.root)
            return False
        changing=bool(self.session_token or self.team_repo)
        if changing and not self.mb.askyesno('SRPRecorder2027',self.tr(
            '更换团队将退出当前会话。所有本地记录保留。继续切换到 ',
            'Switching teams signs you out and keeps local records. Switch to ')+name+'?',parent=self.root):
            return False
        if self.help_dirty: self.save_help_draft()
        # Commit only after validating the destination. Switching teams never
        # initiates network activity and never carries old access into a request.
        previous=self.team_repo
        self.team_repo=name
        try:
            self._team_storage()
            draft=self.help_file()
            content=help_newlines(draft.read_text(encoding='utf-8-sig')) if draft.exists() else HELP_TEXT
            config=dict(self.config,repo=name,news={}); config.pop('login',None)
            atomic(self.configfile,config)
        except Exception:
            self.team_repo=previous
            self._team_storage()
            raise
        self.config=config
        self.session_token=self.session_login=self.login=''
        if changing:
            self.login_pin.set(''); self.login_token.set(''); self.login_show.set(False); self.toggle_login_show()
        if self._news_timer: self.root.after_cancel(self._news_timer); self._news_timer=None
        self.news_seen={}; self.news_sig={}; self._posts_pending=False
        for index,text in enumerate(self.tab_base): self.book.tab(index,text=text)
        for child in self.root.winfo_children():
            if isinstance(child,self.tk.Toplevel): child.destroy()
        self.members_tree.delete(*self.members_tree.get_children())
        for card in self.post_inner.winfo_children(): card.destroy()
        self.post_status.configure(text=self.tr('登录后查看帖子。','Sign in to see posts.'))
        self._history_posts={}
        self.clear_public_temp()
        self.set_help_text(content); self.help_text.edit_reset()
        self.help_dirty=draft.exists() and bool(self.config.get(self.draft_key(),True))
        self.update_login_ui(); self.refresh_references()
        self.personal_label.configure(text=self.personal_display())
        self.status.set(self.tr('已选择团队仓库：','Team repository selected: ')+name)
        return True
    def choose_workspace(self):
        # Legacy menu entry now opens the one real local-folder chooser.
        self.choose_progress()
    def table(self,parent,columns):
        frame=self.ttk.Frame(parent); frame.pack(fill='both',expand=True)
        tree=self.ttk.Treeview(frame,columns=[str(i) for i in range(len(columns))],show='headings',selectmode='browse')
        for i,title in enumerate(columns): tree.heading(str(i),text=title); tree.column(str(i),width=240,stretch=True)
        scrollbar=self.ttk.Scrollbar(frame,orient='vertical',command=tree.yview); tree.configure(yscrollcommand=scrollbar.set)
        scrollbar.pack(side='right',fill='y'); tree.pack(fill='both',expand=True)
        return tree
    def api(self):
        if not self.session_token:
            raise ValueError(self.tr('请先在窗口底部登录 GitHub 账号。','Sign in at the bottom of the window first.'))
        config={'repo':getattr(self,'team_repo',''),'branch':'main'}
        return GitHub(config,self.session_token),config
    def remember(self,api,config):
        self.login=api.login_cached if hasattr(api,'login_cached') else self.login
        if self.login: self.config['login']=self.login
        atomic(self.configfile,self.config); self.personal_label.configure(text=self.personal_display())
    def channels(self,api): return FileChannels(api)
    def finish(self,api,config,message):
        self.remember(api,config); self.refresh_references(); self.status.set(message)
    def personal_display(self): return self.tr('本机参考资料 · ','Local references · ')+str(self.reference_dir)
    def personal_folder(self,login):
        # 0.2.2 规则：个人参考资料固定 PersonalWorkspaceSRRec/Reference，不再允许自选目录。
        self.reference_dir.mkdir(parents=True,exist_ok=True); return self.reference_dir
    def migrate_legacy(self):
        # Old member folders can contain local files. Hide them from the active
        # navigation instead of recursively deleting unknown directories at startup.
        return
    def team_destination(self,me,member): return child(self.public_temp,member)
    def clear_public_temp(self):
        # Public_Temp 只放本次临时下载的他人内容：启动与退出时都清空。
        try:
            for item in self.public_temp.iterdir():
                if item.is_dir(): shutil.rmtree(item,ignore_errors=True)
                else:
                    try: item.unlink()
                    except Exception: pass
        except Exception: pass
    def build_team(self):
        p=self.tabs[0]; bar=self.flow_bar(p)
        self.button(bar,'打开 Reference','Open Reference',self.open_personal)
        self.login_actions=[
            self.button(bar,'刷新成员','Refresh Members',self.team),
            self.button(bar,'打开成员文件','Open Member Files',self.member_research,primary=True),
            self.button(bar,'下载团队参考资料','Download Team References',self.team_references)]
        self.github_state=self.wrapped_label(p,'',pack_options={'pady':(2,0)})
        self.personal_label=self.ttk.Label(p,text=self.personal_display(),width=1,foreground='#5e697a')
        self.personal_label.pack(fill='x',pady=(4,12))
        self.personal_label._literal=True
        self.members_tree=self.table(p,[self.tr('GitHub 账号','GitHub login'),self.tr('状态','State')])
        self.members_tree.bind('<Double-1>',lambda _:self.guarded(self.member_research))
    def choose_personal(self):
        # 保留旧调用点：个人参考资料目录不可更换，直接打开 Reference。
        self.open_personal()
    def open_personal(self):
        self.reference_dir.mkdir(parents=True,exist_ok=True); self.open_path(self.reference_dir)
    def team(self):
        api,config=self.api()
        def work():
            files=self.channels(api); login=files.identity(); api.login_cached=login
            upload_names=files.members(); uploaded={m.lower() for m in upload_names}
            accepted=files.collaborators()
            invites=files.pending_invitations()
            names=sorted({m.lower():m for m in [*accepted,*invites,*upload_names,login]}.values(),key=str.lower)
            invited={m.lower() for m in invites}-{m.lower() for m in accepted}-uploaded
            # 活动日志已取消（用户 2026-11-05 要求）：状态只看是否上传、是否已加入、是否待接受邀请（与 Windows 一致）。
            states={}
            for name in names:
                if name.lower()==login.lower():
                    states[name]=self.tr('已连接 GitHub 账号','Connected to GitHub account'); continue
                if name.lower() in invited:
                    states[name]=self.tr('待接受邀请','Invitation pending')
                elif name.lower() in uploaded:
                    states[name]=self.tr('已上传资料','Uploaded files')
                else:
                    states[name]=self.tr('已加入 · 尚未上传','Joined · no uploads yet')
            return names,states
        def done(result):
            names,states=result
            self.remember(api,config); self.members_tree.delete(*self.members_tree.get_children())
            for name in names: self.members_tree.insert('', 'end',values=(name,states.get(name,'')))
            self.status.set(self.tr('成员已刷新；未上传数据。','Members refreshed; no data uploaded.'))
        self.run(work,done)
    def selected_member(self):
        selection=self.members_tree.selection()
        return self.members_tree.item(selection[0],'values')[0] if selection else None
    def member_research(self):
        member=self.selected_member()
        if not member: return
        api,config=self.api()
        def work():
            files=self.channels(api); me=files.identity(); api.login_cached=me
            if member.lower()==me.lower(): return self.reference_dir
            destination=self.team_destination(me,member)
            if not files.download_member(member,destination): return None
            return destination
        def done(destination):
            self.remember(api,config)
            if destination: self.show_member_files(member,destination)
            else: self.status.set(self.tr('该成员尚未上传文件；旧副本保留。','No files uploaded by this member; old copies preserved.'))
        self.run(work,done)
    def show_member_files(self,member,folder):
        dialog=self.tk.Toplevel(self.root); dialog.title(member+' · SRPRecorder2027'); self.fit_dialog(dialog,850,520)
        tree=self.table(dialog,[self.tr('文件','File'),self.tr('目录','Folder')]); paths={}
        # upload_files 返回解析后的真实路径（macOS 上 /var → /private/var），相对路径也要基于解析后的根目录。
        root=Path(folder).resolve()
        for file in upload_files(folder):
            try: where=str(file.parent.resolve().relative_to(root))
            except ValueError: where=str(file.parent)
            ident=tree.insert('', 'end',values=(file.name,where)); paths[ident]=file
        bar=self.bottom_bar(dialog,flow=True)
        def open_selected():
            selected=tree.selection()
            if selected: self.open_path(paths[selected[0]])
        self.button(bar,'打开文件','Open File',open_selected); self.button(bar,'打开文件夹','Open Folder',lambda:self.open_path(folder))
        self.button(bar,'关闭','Close',dialog.destroy); tree.bind('<Double-1>',lambda _:self.guarded(open_selected))
    def build_posts(self):
        p=self.tabs[1]
        self.post_text=self.tk.Text(p,height=3,wrap='word',padx=10,pady=8,undo=True,relief='flat',highlightthickness=1,highlightbackground='#a5b5c9',highlightcolor='#265fca')
        self.post_text.pack(fill='x')
        bar=self.ttk.Frame(p); bar.pack(fill='x',pady=6)
        # 与 Windows 一致：未登录时发帖、历史、刷新都禁用，输入框只读（update_login_ui 统一切换）。
        self.login_actions=getattr(self,'login_actions',[])
        self.login_actions+=[self.button(bar,'发布','Publish',self.publish_post,primary=True),
            self.button(bar,'历史记录','History',self.show_post_history),
            self.button(bar,'刷新','Refresh',self.refresh_posts)]
        self.post_status=self.ttk.Label(p,text=self.tr('登录后查看帖子。','Sign in to see posts.'))
        self.post_status.pack(anchor='w')
        wrap=self.ttk.Frame(p); wrap.pack(fill='both',expand=True)
        self.post_canvas=self.tk.Canvas(wrap,highlightthickness=0)
        sb=self.ttk.Scrollbar(wrap,orient='vertical',command=self.post_canvas.yview)
        self.post_canvas.configure(yscrollcommand=sb.set)
        sb.pack(side='right',fill='y'); self.post_canvas.pack(side='left',fill='both',expand=True)
        self.post_inner=self.ttk.Frame(self.post_canvas)
        item=self.post_canvas.create_window((0,0),window=self.post_inner,anchor='nw')
        self.post_canvas.bind('<Configure>',lambda e:self.post_canvas.itemconfigure(item,width=max(1,e.width)))
        self.post_inner.bind('<Configure>',lambda e:self.post_canvas.configure(scrollregion=self.post_canvas.bbox('all')))
        self._history_posts={}
    def refresh_posts(self):
        if not hasattr(self,'post_inner') or self.busy: return
        self._posts_pending=False
        if not self.session_token:
            for w in self.post_inner.winfo_children(): w.destroy()
            self.post_status.configure(text=self.tr('请先在窗口底部登录。','Sign in at the bottom first.')); return
        api,config=self.api()
        def work():
            login=api.login(); api.login_cached=login
            return login,list_posts(api),read_ids(api,login)
        def done(result):
            login,posts,read=result
            self.remember(api,config)
            for w in self.post_inner.winfo_children(): w.destroy()
            shown=0
            for post in posts:
                if post['id'] in read: continue
                self.add_post_card(post,login); shown+=1
            if shown:
                self.post_status.configure(text=self.tr('共 %d 条未读帖子' % shown,'%d unread post(s)' % shown))
            else:
                self.post_status.configure(text=self.tr('暂无未读帖子；已阅的在“历史记录”里。','No unread posts; see History for read ones.'))
            self.post_inner.update_idletasks(); self.post_canvas.configure(scrollregion=self.post_canvas.bbox('all'))
        self.run(work,done)
    def add_post_card(self,post,login):
        card=self.ttk.Frame(self.post_inner,relief='solid',borderwidth=1,padding=8)
        card.pack(fill='x',pady=4,padx=2)
        head=self.ttk.Label(card,text=post['author']+'  ·  '+post['time'],font=('',11,'bold'))
        head.pack(anchor='w')
        preview=' '.join(str(post.get('body','')).split())[:140]
        head._literal=True
        body=self.wrapped_label(card,preview or self.tr('(空)','(Empty)'),pack_options={'pady':(3,5)},foreground='#5e697a')
        body._literal=True
        bar=self.ttk.Frame(card); bar.pack(fill='x')
        self.ttk.Button(bar,text=self.tr('查看','Open'),command=lambda:self.view_post(post,login)).pack(side='left')
        self.ttk.Button(bar,text=self.tr('已阅','Mark Read'),command=lambda:self.mark_post_read(post,login)).pack(side='left',padx=4)
        if post['author'].lower()==login.lower():
            self.ttk.Button(bar,text=self.tr('删除','Delete'),command=lambda:self.delete_post(post,login)).pack(side='left',padx=4)
        for w in (card,head,body):
            w.bind('<Button-1>',lambda e,p=post:self.guarded(lambda:self.view_post(p,login)))
    def publish_post(self):
        if self.busy: return
        api,config=self.api()
        text=self.post_text.get('1.0','end-1c').strip()
        if not text:
            self.mb.showinfo('SRPRecorder2027',self.tr('请先写点内容。','Write something first.'),parent=self.root); return
        def work():
            login=api.login(); api.login_cached=login
            publish_post(api,login,text)
            return True
        def done(_):
            if self.post_text.get('1.0','end-1c').strip()==text: self.post_text.delete('1.0','end')
            self.finish(api,config,self.tr('已发布。','Published.'))
            self.refresh_posts()
        self.run(work,done)
    def view_post(self,post,login):
        win=self.tk.Toplevel(self.root); win.title(post['author']+' · '+post['time'])
        self.fit_dialog(win,720,520); win.transient(self.root); win.grab_set()
        box=self.tk.Text(win,wrap='word',padx=12,pady=12); box.pack(fill='both',expand=True)
        box.insert('1.0',post.get('body','')); box.configure(state='disabled')
        bar=self.bottom_bar(win,pady=6)
        self.ttk.Button(bar,text=self.tr('已阅','Mark Read'),command=lambda:(win.destroy(),self.mark_post_read(post,login))).pack(side='right',padx=6)
        self.ttk.Button(bar,text=self.tr('关闭','Close'),command=win.destroy).pack(side='right')
    def mark_post_read(self,post,login):
        api,config=self.api()
        def work():
            mark_read(api,login,post['id']); return True
        def done(_):
            self.remember(api,config); self.refresh_posts()
        self.run(work,done)
    def delete_post(self,post,login):
        if post['author'].lower()!=login.lower():
            self.mb.showinfo('SRPRecorder2027',self.tr('只能删除自己的帖子。','You can only delete your own posts.'),parent=self.root); return
        if not self.mb.askyesno('SRPRecorder2027',self.tr('确定删除这条帖子？','Delete this post?'),parent=self.root): return
        api,config=self.api()
        def work():
            delete_post(api,post['id'])
            return True
        def done(_):
            self.remember(api,config); self.refresh_posts()
        self.run(work,done)
    def show_post_history(self):
        api,config=self.api()
        def work():
            login=api.login(); api.login_cached=login
            return login,list_posts(api),read_ids(api,login)
        def done(result):
            login,posts,read=result
            self.remember(api,config)
            seen=[post for post in posts if post['id'] in read]
            if not seen:
                self.mb.showinfo('SRPRecorder2027',self.tr('还没有已阅的帖子。','No read posts yet.'),parent=self.root); return
            win=self.tk.Toplevel(self.root); win.title(self.tr('历史记录（已阅）','History (read posts)'))
            self.fit_dialog(win,820,480); win.transient(self.root); win.grab_set()
            tree=self.table(win,[self.tr('作者','Author'),self.tr('时间','Time'),self.tr('内容','Content')])
            self._history_posts={}
            for post in seen:
                iid=tree.insert('','end',values=(post['author'],post['time'],' '.join(str(post.get('body','')).split())[:120]))
                self._history_posts[iid]=post
            tree.bind('<Double-1>',lambda e:self.open_history_item(tree,login))
            bar=self.bottom_bar(win)
            self.ttk.Button(bar,text=self.tr('关闭','Close'),command=win.destroy).pack(side='right',padx=6,pady=8)
            # 历史记录中的帖子也可由发帖人本人删除（用户 2026-11-05 要求，与 Windows 一致）。
            remove=self.ttk.Button(bar,text=self.tr('删除','Delete'),state='disabled',command=lambda:self.delete_history_item(tree,login,remove))
            remove.pack(side='right',pady=8)
            def selected(_=None):
                sel=tree.selection(); post=self._history_posts.get(sel[0]) if sel else None
                remove.configure(state='normal' if post and post['author'].lower()==login.lower() else 'disabled')
            tree.bind('<<TreeviewSelect>>',selected)
        self.run(work,done)
    def delete_history_item(self,tree,login,button):
        sel=tree.selection(); post=self._history_posts.get(sel[0]) if sel else None
        if not post: return
        if post['author'].lower()!=login.lower():
            self.mb.showinfo('SRPRecorder2027',self.tr('只能删除自己的帖子。','You can only delete your own posts.'),parent=self.root); return
        if not self.mb.askyesno('SRPRecorder2027',self.tr('确定删除这条帖子？删除后其他人也看不到了。','Delete this post? Others will no longer see it.'),parent=tree.winfo_toplevel()): return
        api,config=self.api(); iid=sel[0]
        def work():
            delete_post(api,post['id']); return True
        def done(_):
            try: tree.delete(iid); self._history_posts.pop(iid,None); button.configure(state='disabled')
            except Exception: pass
            self.remember(api,config); self.refresh_posts()
        self.run(work,done)
    def open_history_item(self,tree,login):
        selection=tree.selection()
        if not selection: return
        post=self._history_posts.get(selection[0])
        if post: self.view_post(post,login)
    def build_references(self):
        """参考资料页（用户 2026-11-05 要求）：左边竖排文件夹，右边列出所选文件夹里的文件，可滚动（与 Windows 一致）。"""
        p=self.tabs[2]
        self.wrapped_label(p,self.tr('左边选择文件夹，右边查看其中的文件；参考资料只读，上传与下载在“进度同步”页。','Pick a folder on the left to see its files on the right. References are read-only; upload and download on Progress Sync.'),foreground='#5e697a',pack_options={'pady':(8,6)})
        body=self.ttk.Frame(p); body.pack(fill='both',expand=True)
        body.columnconfigure(1,weight=1); body.rowconfigure(0,weight=1)
        self.ref_folders=self.ttk.Treeview(body,show='tree',selectmode='browse')
        self.ref_folders.column('#0',width=240,stretch=False)
        self.ref_folders.grid(row=0,column=0,sticky='ns',padx=(0,12))
        folders_y=self.ttk.Scrollbar(body,orient='vertical',command=self.ref_folders.yview)
        self.ref_folders.configure(yscrollcommand=folders_y.set)
        folders_y.grid(row=0,column=0,sticky='nse')
        self.ref_folders.bind('<<TreeviewSelect>>',lambda _:self.show_ref_folder())
        right=self.ttk.Frame(body); right.grid(row=0,column=1,sticky='nsew')
        head=self.ttk.Frame(right); head.pack(fill='x')
        self.ref_title=self.ttk.Label(head,text='',font=('',13,'bold')); self.ref_title.pack(anchor='w')
        self.ref_path_label=self.ttk.Label(head,text='',foreground='#5e697a',width=1)
        self.ref_path_label.pack(fill='x',pady=(2,4)); self.ref_path_label._literal=True
        bar=self.flow_bar(head,pady=(0,6))
        self.ref_open_btn=self.button(bar,'打开文件','Open File',self.open_reference,primary=True)
        self.button(bar,'打开文件夹','Open Folder',self.open_ref_folder)
        self.button(bar,'刷新','Refresh',self.refresh_references)
        self.ref_tree=self.table(right,[self.tr('名称','Name'),self.tr('子文件夹','Subfolder'),self.tr('大小','Size'),self.tr('修改时间','Modified')])
        self.ref_tree.column('0',width=230,minwidth=145); self.ref_tree.column('1',width=120,minwidth=90)
        self.ref_tree.column('2',width=88,minwidth=72,stretch=False,anchor='e')
        self.ref_tree.column('3',width=152,minwidth=142,stretch=False,anchor='center')
        self.ref_tree.bind('<Double-1>',lambda _:self.guarded(self.open_reference))
        self.ref_empty=self.ttk.Label(right,text='',foreground='#5e697a',justify='center',anchor='center')
        self.ref_empty.bind('<Configure>',lambda e:self.ref_empty.configure(wraplength=max(100,e.width-20)))
        self.ref_paths={}; self.ref_folder_items=[]
        self.refresh_references()
    def ref_folder_list(self):
        items=[(self.tr('团队默认资料库','Team default library'),self.default,
                self.tr('还没有下载团队默认资料库。\n在“进度同步 → 从团队获取”点“下载默认资料库”。','The team default library has not been downloaded.\nUse Progress Sync → Get from the team → Download Default Library.')),
               (self.tr('公共资料','Public library'),self.public_lib,
                self.tr('还没有公共资料。\n在“进度同步”点“下载公共资料库”，文件会永久保存在这里。','No public files yet.\nUse Progress Sync → Download Public Library; files stay here permanently.')),
               (self.tr('我的参考资料','My references'),self.reference_dir,
                self.tr('这里放你自己的参考资料（PersonalWorkspaceSRRec/Reference）。','Put your own references here (PersonalWorkspaceSRRec/Reference).'))]
        if self.team_id:
            for label,leaf in ((self.tr('旧版资料 · 默认','Earlier · Default'),'Default'),(self.tr('旧版资料 · 公共','Earlier · Public'),'PublicLib')):
                prior=self.files_root/'References'/leaf
                if prior.is_dir() and any(prior.iterdir()): items.append((label,prior,''))
        if self.public_temp.is_dir():
            for d in sorted([d for d in self.public_temp.iterdir() if d.is_dir()],key=lambda d:d.name.lower()):
                items.append((self.tr('他人内容（临时）· ','Others (temp) · ')+d.name,d,self.tr('该成员还没有可查看的文件。','No files from this member.')))
        return items
    @staticmethod
    def ref_files(folder):
        folder=Path(folder)
        if not folder.is_dir(): return []
        out=[]
        for directory,dirs,names in os.walk(folder,followlinks=False):
            dirs[:]=[x for x in dirs if not (Path(directory)/x).is_symlink()]
            for name in names:
                path=Path(directory)/name
                if path.is_symlink() or name=='README.txt' or name.startswith('~$') or any(tag in name for tag in ('.bak-','.tmp-','.dl-')): continue
                out.append(path)
        return sorted(out,key=lambda x:str(x).lower())
    def refresh_references(self):
        if not hasattr(self,'ref_folders'): return
        keep=None
        sel=self.ref_folders.selection()
        if sel and sel[0] in getattr(self,'ref_folder_ids',{}): keep=str(self.ref_folder_ids[sel[0]][1])
        self.ref_folders.delete(*self.ref_folders.get_children()); self.ref_folder_ids={}
        pick=None
        for title,folder,empty in self.ref_folder_list():
            count=len(self.ref_files(folder))
            iid=self.ref_folders.insert('','end',text='  %s  (%d)'%(title,count))
            self.ref_folder_ids[iid]=(title,folder,empty)
            if keep==str(folder): pick=iid
        if pick is None and self.ref_folders.get_children(): pick=self.ref_folders.get_children()[0]
        if pick: self.ref_folders.selection_set(pick)
        self.show_ref_folder()
    def show_ref_folder(self):
        sel=self.ref_folders.selection()
        if not sel or sel[0] not in self.ref_folder_ids: return
        title,folder,empty=self.ref_folder_ids[sel[0]]
        self.ref_title.configure(text=title); self.ref_path_label.configure(text=str(folder))
        self.ref_tree.delete(*self.ref_tree.get_children()); self.ref_paths={}
        files=self.ref_files(folder)
        for path in files:
            stat=path.stat(); sub=str(path.parent.relative_to(folder)) if path.parent!=Path(folder) else ''
            ident=self.ref_tree.insert('','end',values=(path.name,sub,'%s KB'%format(max(1,stat.st_size//1024),','),dt.datetime.fromtimestamp(stat.st_mtime).strftime('%Y-%m-%d %H:%M')))
            self.ref_paths[ident]=path
        frame=self.ref_tree.master
        if files:
            self.ref_empty.pack_forget()
            if not frame.winfo_manager(): frame.pack(fill='both',expand=True)
        else:
            frame.pack_forget(); self.ref_empty.configure(text=empty); self.ref_empty.pack(fill='both',expand=True,pady=14)
        self.ref_open_btn.configure(state='normal' if files and not self.busy else 'disabled')
    def current_ref_folder(self):
        sel=self.ref_folders.selection()
        return self.ref_folder_ids[sel[0]][1] if sel and sel[0] in getattr(self,'ref_folder_ids',{}) else None
    def open_reference(self):
        selected=self.ref_tree.selection()
        if selected: self.open_path(self.ref_paths[selected[0]])
        elif self.ref_paths: self.status.set(self.tr('请先在右侧列表中选择一个文件。','Select a file first.'))
    def open_ref_folder(self):
        folder=self.current_ref_folder()
        if folder is not None:
            Path(folder).mkdir(parents=True,exist_ok=True); self.open_path(folder)
    def build_progress(self):
        p=self.tabs[3]; self.progress=self.tk.StringVar(value=self.config['progress'])
        title=self.ttk.Frame(p); title.pack(fill='x',pady=(2,8))
        self.ttk.Label(title,text=self.tr('本地记录','Local Records'),font=('',15,'bold')).pack(side='left')
        self.ttk.Label(title,text=self.tr('仅保存在本机，上传需单独选择。','Saved locally. Upload only what you select.'),foreground='#5e697a').pack(side='left',padx=14)
        path=self.ttk.Entry(p,textvariable=self.progress,state='readonly')
        path.pack(fill='x'); self.progress_path=path
        bar=self.flow_bar(p,pady=(6,4))
        self.button(bar,'新建文档','New Document',self.new_document,primary=True)
        self.button(bar,'打开文件夹','Open Folder',lambda:self.open_path(self.active_records()))
        self.button(bar,'选择文件夹','Choose Folder',self.choose_progress)
        self.button(bar,'恢复默认目录','Use Default Folder',lambda:self.use_progress(self.mat_local))
        self.button(bar,'刷新','Refresh',self.refresh_progress_files)
        search=self.ttk.Frame(p); search.pack(fill='x',pady=(0,8))
        self.ttk.Label(search,text=self.tr('筛选','Filter')).pack(side='left',padx=(0,8))
        self.record_filter=self.tk.StringVar()
        field=self.ttk.Entry(search,textvariable=self.record_filter,width=20)
        field.pack(side='left',fill='x',expand=True)
        field.bind('<Escape>',lambda _:self.record_filter.set(''))
        self.record_filter.trace_add('write',lambda *_:self._render_records())
        self.record_count=self.ttk.Label(search,text='',foreground='#5e697a')
        self.record_count.pack(side='right',padx=10)
        self.progress_tree=self.table(p,[self.tr('名称','Name'),self.tr('大小','Size'),self.tr('修改','Modified')])
        self.progress_tree.column('0',width=420); self.progress_tree.column('1',width=130,anchor='e',stretch=False)
        self.progress_tree.column('2',width=185,anchor='center',stretch=False)
        self.progress_tree.bind('<Double-1>',lambda _:self.guarded(self.open_progress_item))
        self.progress_tree.bind('<Return>',lambda _:self.guarded(self.open_progress_item))
        self.refresh_progress_files()
    def active_records(self):
        return records_folder(self.progress.get(),self.files_root)
    def refresh_progress_files(self):
        if not hasattr(self,'progress_tree'): return
        self._records=[]; self._records_error=False
        try:
            folder=self.active_records()
            for item in folder.iterdir():
                if item.name.startswith(('.', '~$')) or item.is_symlink(): continue
                try:
                    no_links(item); stat=item.stat()
                    directory=item.is_dir()
                    if not directory and not item.is_file(): continue
                    self._records.append((directory,item,stat.st_size,stat.st_mtime))
                except (ValueError,OSError): continue
            self._records.sort(key=lambda row:(not row[0],row[1].name.casefold()))
        except (ValueError,OSError) as error:
            self._records_error=True
            self.status.set(self.tr('读取文件夹失败：','Folder unavailable: ')+str(error))
        self._render_records()
        self.progress_path.xview_moveto(1.0)
    def _render_records(self):
        if not hasattr(self,'progress_tree'): return
        tree=self.progress_tree
        tree.delete(*tree.get_children()); self._record_paths={}
        query=self.record_filter.get().casefold().strip()
        for directory,path,size,modified in self._records:
            if query not in path.name.casefold(): continue
            pretty=self.tr('文件夹','Folder') if directory else ('%s KB'%format((size+1023)//1024,','))
            ident=tree.insert('','end',values=(path.name+('/' if directory else ''),pretty,dt.datetime.fromtimestamp(modified).strftime('%Y-%m-%d %H:%M')))
            self._record_paths[ident]=path
        count=len(self._record_paths)
        self.record_count.configure(text=self.tr('目录不可用','Unavailable') if self._records_error else self.tr(f'{count} 项',f'{count} items'))
    def open_progress_item(self):
        picked=self.progress_tree.selection()
        if picked:
            path=self._record_paths.get(picked[0])
            if path is not None and path.parent==self.active_records(): self.open_path(path)
    def use_progress(self,value):
        if self.busy: return
        path=records_folder(value,self.files_root)
        config=dict(self.config,progress=str(path)); atomic(self.configfile,config)
        self.config=config; self.progress.set(str(path)); self.record_filter.set('')
        self.status.set(self.tr('已选择本地记录文件夹。','Local records folder selected.'))
        self.refresh_progress_files()
    def choose_progress(self):
        if self.busy: return
        try: initial=self.active_records()
        except (ValueError,OSError): initial=self.mat_local
        value=self.fd.askdirectory(initialdir=str(initial),mustexist=True,parent=self.root)
        if value: self.use_progress(value)
    def new_document(self):
        if self.busy: return
        folder=self.active_records()
        project=self.ask.askstring(self.tr('新建文档','New Document'),self.tr('项目名称','Project name'),parent=self.root)
        if project is None: return
        project=project.strip()
        if not project or re.search(r'[\x00-\x1f]',project):
            self.mb.showinfo('SRPRecorder2027',self.tr('请输入有效的项目名称。','Enter a valid project name.'),parent=self.root)
            return
        if folder!=self.active_records(): return
        title=str(dt.date.today())+' '+project
        target=docx(str(folder),project,'',title,direct=True)
        self.record_filter.set(''); self.refresh_progress_files()
        for ident,path in self._record_paths.items():
            if path==Path(target):
                self.progress_tree.selection_set(ident); self.progress_tree.see(ident); break
        self.status.set(self.tr('已在本机创建：','Created locally: ')+Path(target).name)
        self.open_path(target)
    def build_sync(self):
        p=self.tabs[4]
        self.sync_actions=[]
        def action(parent,zh,en,command,primary=False):
            button=self.button(parent,zh,en,command,primary=primary); self.sync_actions.append(button)
        self.sync_header=self.ttk.Label(p,text='',font=('',11,'bold'),width=1)
        self.sync_header.pack(fill='x',pady=(0,4))
        # 与 Windows 一致：按用途分三组，每组一句话说明文件去向。
        def group(zh,en,note_zh,note_en):
            frame=self.ttk.LabelFrame(p,text=self.tr(zh,en),style='Section.TLabelframe',padding=(10,2,10,3)); frame.pack(fill='x',pady=(0,6))
            self.wrapped_label(frame,self.tr(note_zh,note_en),foreground='#5e697a')
            return self.flow_bar(frame,pady=(2,0))
        downloads=group('从团队获取','Get from the team','下载到本机，不会改动团队资料。公共资料长期保留。','Downloads stay local. Public files are kept permanently.')
        action(downloads,'从 GitHub 下载他人内容','Download Team Files',self.pull_others)
        action(downloads,'从 GitHub 下载默认资料库','Download Default Library',self.pull_default)
        action(downloads,'下载公共资料库','Download public library',self.pull_public)
        uploads=group('分享我的资料','Share my files','每个文件最多 50 MiB。公共资料全员可见，上传不可撤销。',
                      '50 MiB per file. Public uploads are visible to everyone and cannot be undone.')
        action(uploads,'上传参考资料','Upload References',self.upload_references,primary=True)
        action(uploads,'上传本地记录','Upload Local Records',self.upload_progress,primary=True)
        # 不可撤销的公共上传保持次要样式，避免误点（与 Windows 一致）。
        action(uploads,'上传至公共资料库','Upload to public library',self.upload_public)
        removals=group('管理我的上传','Manage my uploads','只从团队区撤除自己的参考资料，本机原件不变。','Only your uploaded references can be removed. Local files are kept.')
        action(removals,'撤除我上传的参考资料','Remove My Uploaded References',self.remove_my_references)
    def save_sync(self):
        api,config=self.api()
        def work():
            # Identity first: a valid token is kept even when the repository is not reachable,
            # so a wrong repository or a fine-grained token no longer looks like "not signed in".
            login=api.login()
            api.login_cached=login
            try:
                self.channels(api).identity()
                api.repo_problem=None
            except Exception as error:
                api.repo_problem=error
            return login
        def done(login):
            self.remember(api,config)
            problem=getattr(api,'repo_problem',None)
            if problem is None:
                self.status.set(self.tr('配置已验证并保存。','Configuration validated and saved.'))
                return
            self.status.set(self.tr('账号已登录，但访问仓库失败。','Signed in, but the repository is not reachable.'))
            self.mb.showwarning('SRPRecorder2027',self.tr('账号 ','Signed in as ')+login
                +self.tr(' 已登录，但访问仓库失败：\n\n',' but the repository is not reachable:\n\n')
                +repo_problem_text(problem,self.en),parent=self.root)
        self.run(work,done)
    def fit_dialog(self,win,width,height):
        self.root.update_idletasks()
        screen=(self.root.winfo_vrootx(),self.root.winfo_vrooty(),self.root.winfo_vrootwidth(),self.root.winfo_vrootheight())
        if screen[2]<=1 or screen[3]<=1: screen=(0,0,self.root.winfo_screenwidth(),self.root.winfo_screenheight())
        parent=(self.root.winfo_rootx(),self.root.winfo_rooty(),self.root.winfo_width(),self.root.winfo_height())
        width,height,left,top=dialog_geometry(width,height,screen,parent)
        win.geometry(f'{width}x{height}{left:+d}{top:+d}')
        win.minsize(min(420,width),min(290,height)); win.transient(self.root)
    def pick(self, title, hint, items, extra_files=False, labels=None):
        """先预览、再勾选：返回选中的条目（空列表表示取消）。"""
        result = {'picked': []}
        win = self.tk.Toplevel(self.root); win.title(title); self.fit_dialog(win,780,540)
        win.transient(self.root); win.grab_set()
        self.wrapped_label(win,hint,pack_options={'padx':12,'pady':8})
        body = self.ttk.Frame(win)
        box = self.tk.Listbox(body, selectmode='multiple', exportselection=False, height=16)
        sb = self.ttk.Scrollbar(body, orient='vertical', command=box.yview)
        horizontal=self.ttk.Scrollbar(body,orient='horizontal',command=box.xview)
        box.configure(yscrollcommand=sb.set,xscrollcommand=horizontal.set)
        horizontal.pack(side='bottom',fill='x'); sb.pack(side='right',fill='y'); box.pack(fill='both',expand=True)
        rows = list(items)
        def display(row):
            return (labels or {}).get(row,(Path(row).name+'  ·  '+str(Path(row).parent)) if extra_files else row)
        for row in rows: box.insert('end',display(row))
        if not extra_files: box.selection_set(0,'end')
        win.bind('<Escape>',lambda _:win.destroy())
        bar = self.bottom_bar(win,flow=True,padx=12,pady=8)
        def add_files():
            for path in self.fd.askopenfilenames(parent=win):
                if path not in rows:
                    rows.append(path); box.insert('end',display(path))
                index=rows.index(path); box.selection_set(index); box.see(index)
        def ok():
            result['picked'] = [rows[i] for i in box.curselection()]; win.destroy()
        if extra_files: self.button(bar,'添加文件','Add files',add_files)
        self.button(bar,'全选','Select all',lambda:box.selection_set(0,'end'))
        self.button(bar,'全不选','Select none',lambda:box.selection_clear(0,'end'))
        self.button(bar,'确定','OK',ok); self.button(bar,'取消','Cancel',win.destroy)
        body.pack(fill='both',expand=True,padx=12)
        self.root.wait_window(win)
        return result['picked']
    def pull_others(self):
        api,config=self.api()
        def work():
            files=self.channels(api); me=files.identity(); api.login_cached=me
            upload_names=files.members(); uploaded={m.lower() for m in upload_names}
            invites=files.pending_invitations()
            names={m.lower():m for m in [*files.collaborators(),*invites,*upload_names]}
            return me,sorted([m for m in names.values() if m.lower()!=me.lower()],key=str.lower),uploaded,{m.lower() for m in invites}
        def done(result):
            me,members,uploaded,invites=result
            if not members:
                self.status.set(self.tr('没有其他成员。','No other members.')); return
            picked=self.pick(self.tr('下载他人内容','Download team files'),
                self.tr('列出全部成员；未上传的标注“尚未上传”，只下载有内容的成员。','All members are listed; those without uploads are marked. Only members with files are downloaded.'),members,labels={m:m+(self.tr(' · 待接受邀请',' · Invitation pending') if m.lower() in invites and m.lower() not in uploaded else self.tr(' · 尚未上传',' · No upload yet') if m.lower() not in uploaded else '') for m in members})
            if not picked: return
            def work2():
                files=self.channels(api); count=0
                for member in picked:
                    if member.lower() not in uploaded: continue
                    if files.download_member(member,self.team_destination(me,member)): count+=1
                if count: self.log_activity(api,me,'下载他人内容 / Download team files',str(count)+' 位成员 / members')
                return count
            self.run(work2,lambda count:self.finish(api,config,self.tr('成员内容下载完成：','Team downloads completed: ')+str(count)))
        self.run(work,done)
    def pull_default(self):
        api,config=self.api()
        def work():
            files=self.channels(api); rows=files.listing('default',True)
            return sorted([x['name'] for x in rows if x.get('type')=='file'])
        def done(names):
            if not names:
                self.status.set(self.tr('远端默认资料库为空。','The remote default library is empty.')); return
            dest=Path(self.default)
            picked=self.pick(self.tr('下载默认资料库','Download default library'),
                self.tr('勾选要下载的文件；未勾选的不动，被覆盖的旧文件保留 .bak 备份。','Check files to download; unchecked files stay untouched, overwritten ones keep a .bak copy.'),names)
            if not picked: return
            def work2():
                files=self.channels(api); dest.mkdir(parents=True,exist_ok=True); count=0
                for name in picked:
                    data=files.get_bytes('default/'+name)
                    target=child(dest,name)
                    if target.exists(): target.replace(Path(str(target)+'.bak-'+dt.datetime.now().strftime('%Y%m%d%H%M%S')))
                    tmp=target.with_name(target.name+'.tmp-'+uuid.uuid4().hex[:8]); tmp.write_bytes(data); os.replace(tmp,target)
                    count+=1
                self.log_activity(api,self.session_login,'下载默认资料库 / Download default library',str(count)+' 个文件 / files')
                return count
            self.run(work2,lambda count:self.finish(api,config,self.tr('默认资料库已更新：','Default library updated: ')+str(count)))
        self.run(work,done)
    def pull_public(self):
        """下载公共资料库到 References/PublicLib，永久保存；已下载过的同名文件跳过（与 Windows 一致）。"""
        api,config=self.api()
        def work():
            return self.channels(api).public_names()
        def done(names):
            if not names:
                self.status.set(self.tr('公共资料库还是空的。','The public library is empty.')); return
            fresh=[n for n in names if not child(self.public_lib,n).exists()]
            if not fresh:
                self.status.set(self.tr('公共资料已全部下载。','All public files are already downloaded.')); return
            picked=self.pick(self.tr('下载公共资料库','Download public library'),
                self.tr('勾选要下载的公共资料；下载后永久保存在 References/PublicLib，不会在退出时清空。','Check public files to download; they stay in References/PublicLib permanently.'),fresh)
            if not picked: return
            def work2(): return self.channels(api).download_public(picked,self.public_lib)
            self.run(work2,lambda count:(self.refresh_references(),self.finish(api,config,self.tr('公共资料已下载：','Public files downloaded: ')+str(count))))
        self.run(work,done)
    def upload_public(self):
        """上传至公共资料库：全员可下载，不可撤销；远端已有同名文件时拒绝（不覆盖）。"""
        if not self.require_login(): return
        candidates=[str(p) for p in sorted(candidate_files(self.reference_dir))] if self.reference_dir.is_dir() else []
        picked=self.pick(self.tr('上传至公共资料库','Upload to public library'),
            self.tr('默认列出 Reference 里的文件，也可“添加文件”。上传后全员可下载，且不能撤除或覆盖。','Lists Reference by default. Uploaded files are shared with everyone and cannot be removed or replaced.'),
            candidates,extra_files=True)
        if not picked: return
        names='\n'.join(Path(p).name for p in picked)
        if not self.mb.askyesno(self.tr('上传至公共资料库（不可撤销）','Upload to public library (cannot be undone)'),
                self.tr('将把 %d 个文件上传到公共资料库：\n'%len(picked),'Upload %d file(s) to the public library:\n'%len(picked))+names+
                self.tr('\n\n所有成员都能下载这些文件。上传后不能撤除，也不能覆盖。确定上传吗？','\n\nEveryone can download them. The upload cannot be removed or replaced. Continue?'),
                icon='warning',parent=self.root): return
        api,config=self.api()
        def work():
            try: return self.channels(api).upload_public([Path(p) for p in picked],self.public_lib)
            except PublicNameTaken as taken:
                raise ValueError(self.tr('公共资料库里已有同名文件，公共文件不能覆盖。请改名后再上传：\n','A file with the same name already exists in the public library and cannot be replaced. Rename it first:\n')+'\n'.join(taken.names))
            except urllib.error.HTTPError as error:
                if error.code==422: raise ValueError(self.tr('上传被拒绝：公共资料库已有同名文件（可能有人刚刚上传）。','Rejected: a file with that name already exists in the public library.'))
                raise
        self.run(work,lambda count:(self.refresh_references(),self.finish(api,config,self.tr('已上传到公共资料库：','Uploaded to public library: ')+str(count))))
    def team_references(self):
        api,config=self.api()
        def work():
            files=self.channels(api); me=files.identity(); api.login_cached=me; count=0
            for member in files.members():
                if files.download_member(member,self.team_destination(me,member),references_only=True): count+=1
            return count
        self.run(work,lambda count:self.finish(api,config,self.tr('团队参考资料下载完成：','Team reference downloads completed: ')+str(count)))
    def upload_progress(self):
        if not self.require_login(): return
        root=self.active_records()
        local=list(candidate_files(root))
        picked=self.pick(self.tr('上传本地记录','Upload Local Records'),
            self.tr('点选要上传的文件。默认不选；可以从其他文件夹添加。','Select files to upload. Nothing is selected by default. You can also add files.'),
            [str(p) for p in local],extra_files=True)
        if not picked: return
        api,config=self.api()
        def work():
            files=self.channels(api)
            count=files.upload_selected_progress(root,[Path(p) for p in picked])
            login=files.identity(); api.login_cached=login
            self.log_activity(api,login,'上传本地进度 / Upload progress',str(count)+' 个文件 / files')
            return count
        self.run(work,lambda count:self.finish(api,config,self.tr('本地进度已上传：','Progress files uploaded: ')+str(count)))
    def upload_references(self):
        if not self.require_login(): return
        login=self.session_login or self.login
        candidates=[]
        if self.reference_dir.is_dir(): candidates=[str(p) for p in sorted(candidate_files(self.reference_dir))]
        picked=self.pick(self.tr('上传参考资料','Upload references'),
            self.tr('勾选要上传的文件，也可以用“添加文件”从别处挑选。','Check the files to upload, or add more from elsewhere.'),candidates,extra_files=True)
        if not picked: return
        api,config=self.api()
        def work():
            files=self.channels(api); me=files.identity(); api.login_cached=me
            result=files.upload_references([Path(p) for p in picked],self.personal_folder(me))
            self.log_activity(api,me,'上传参考资料 / Upload references',str(len(picked))+' 个文件 / files')
            return result
        self.run(work,lambda _:self.finish(api,config,self.tr('参考资料已上传，旧清单保留。','References uploaded; earlier manifest entries preserved.')))
    def remove_my_references(self):
        api,config=self.api()
        def work():
            files=self.channels(api); login,remote=files.remote_references(); return login,sorted(remote)
        def done(result):
            login,names=result
            if not names:
                self.status.set(self.tr('团队区里没有你上传的参考资料。','You have not uploaded any references.'))
                self.mb.showinfo('SRPRecorder2027',self.tr('团队区里没有你上传的参考资料。','You have not uploaded any references.'),parent=self.root); return
            self.choose_references_to_remove(api,config,login,names)
        self.run(work,done)
    def choose_references_to_remove(self,api,config,login,names):
        win=self.tk.Toplevel(self.root); win.title(self.tr('撤除我上传的参考资料','Remove My Uploaded References'))
        self.fit_dialog(win,560,420); win.transient(self.root); win.grab_set()
        # 换行宽度随弹窗宽度变化；固定 520 会在最小尺寸（约 360 宽）时截断提示文字。
        self.wrapped_label(win,self.tr('选择要从团队区永久删除的参考资料（其他人将无法再下载）：','Select uploaded references to remove permanently from the team area:'),pack_options={'padx':12,'pady':8})
        box=self.tk.Listbox(win,selectmode='multiple',exportselection=False,height=12); box.pack(fill='both',expand=True,padx=12)
        for name in names: box.insert('end',name)
        bar=self.bottom_bar(win,pady=8)
        def confirm():
            picked=[box.get(i) for i in box.curselection()]
            if not picked: return
            if not self.mb.askyesno('SRPRecorder2027',self.tr('将从团队区永久删除 %d 个参考资料。本机文件保留，继续？' % len(picked),'Remove %d uploaded reference(s)? Your local files will be kept.' % len(picked)),parent=win): return
            win.destroy()
            def work():
                count=self.channels(api).remove_references(picked)
                self.log_activity(api,login,'撤除参考资料 / Remove references',str(count)+' 个文件 / files: '+'、'.join(picked))
                return count
            self.run(work,lambda count:self.finish(api,config,self.tr('已撤除 %d 个参考资料。' % count,'Removed %d uploaded reference(s).' % count)))
        self.ttk.Button(bar,text=self.tr('撤除所选','Remove Selected'),command=confirm).pack(side='right',padx=4)
        self.ttk.Button(bar,text=self.tr('取消','Cancel'),command=win.destroy).pack(side='right',padx=4)
    def open_path(self,path):
        path=no_links(path)
        if not path.exists(): raise FileNotFoundError(str(path))
        if self.smoke: return
        if sys.platform=='darwin': subprocess.Popen(['open',str(path)])
        elif sys.platform=='win32': os.startfile(path)
        else: subprocess.Popen(['xdg-open',str(path)])
    def build_help(self):
        panel=self.tabs[5]
        bar=self.flow_bar(panel)
        # 使用说明未登录只读：三个工具按钮都需要登录（与 Windows 一致）；改动日志已随日志同步取消。
        self.login_actions=getattr(self,'login_actions',[])
        self.help_actions=[self.button(bar,'上传到 GitHub','Upload to GitHub',self.upload_help),
            self.button(bar,'读取云端版本','Load From GitHub',self.load_help),
            self.button(bar,'恢复默认','Restore Default',self.default_help)]
        self.login_actions+=self.help_actions
        body=self.ttk.Frame(panel); body.pack(fill='both',expand=True)
        self.help_text=self.tk.Text(body,wrap='word',padx=16,pady=16,undo=True,spacing3=2)
        scroll=self.ttk.Scrollbar(body,orient='vertical',command=self.help_text.yview)
        self.help_text.configure(yscrollcommand=scroll.set)
        scroll.pack(side='right',fill='y'); self.help_text.pack(side='left',fill='both',expand=True)
        self.help_text.bind('<<Modified>>',self.help_modified)
        text=self.help_text
        self.help_dirty=False
        zh=HELP_TEXT
        en=HELP_TEXT
        self._help_zh=zh; self._help_en=en
        draft=self.help_file()
        content=help_newlines(draft.read_text(encoding='utf-8-sig')) if draft.exists() else (en if self.en else zh)
        text.insert('1.0',content); text.edit_modified(False)
        # Older installs did not store a dirty flag, so treat their local
        # text conservatively as a draft rather than overwriting it silently.
        self.help_dirty=draft.exists() and bool(self.config.get(self.draft_key(),True))

    def help_modified(self,event=None):
        try:
            if self.help_text.edit_modified():
                self.help_dirty=True; self.help_text.edit_modified(False)
        except Exception: pass
    def default_help_text(self):
        return self._help_en if self.en else self._help_zh
    def show_update_result(self):
        path=self.home/'updates/last-update.txt'
        if not path.is_file(): return
        state=path.read_text(encoding='utf-8').strip()
        if state.startswith('failed:'):
            self.mb.showwarning('SRPRecorder2027',self.tr('上一次自动更新未完成，已尝试保留/恢复旧程序。请手动安装官方 DMG；诊断日志位于：','The previous automatic update failed; it attempted to preserve/restore the old app. Install the official DMG manually. Diagnostic logs: ')+str(path.parent),parent=self.root)
            path.rename(path.with_name('last-update-reported-'+uuid.uuid4().hex+'.txt'))
    def update_job(self,work):
        try: return work()
        except Exception as error: raise UpdateError(update_error_message(error,self.en)) from error
    def update_failed(self,error):
        """任何一步失败：写诊断记录，并提供用浏览器打开发布页手动下载（网络拦截、限流、旧版问题时的出路）。"""
        log=write_update_log(self.home/'updates',error)
        message=str(error)+self.tr('\n\n要用浏览器打开发布页，手动下载对应芯片的 DMG 吗？','\n\nOpen the release page in your browser to download the DMG for your chip manually?')
        if log: message+=self.tr('\n\n诊断记录已保存（反馈问题时请附上）：\n','\n\nA diagnostic record was saved (attach it when reporting):\n')+str(log)
        if self.mb.askyesno('SRPRecorder2027',message,icon='warning',parent=self.root):
            open_release_page()
    def check_updates(self):
        def done(rel):
            tag=str(rel.get('tag_name') or '')
            if version_tuple(tag)<=version_tuple(VERSION):
                self.mb.showinfo('SRPRecorder2027',self.tr('已是最新版本 ','Up to date: ')+VERSION,parent=self.root); return
            asset=update_asset(rel)
            if not asset:
                self.mb.showerror('SRPRecorder2027',self.tr('该版本没有适用于本机架构的安装包。','This release has no package for this architecture.'),parent=self.root); return
            notes=(rel.get('body') or '').strip()
            if not notes and rel.get('source')=='release-page':
                notes=self.tr('（GitHub 接口暂时限流，已改用发布页检查；更新说明见 ','(GitHub API is rate-limited; checked via the release page. Release notes: ')+str(rel.get('html_url',''))+self.tr('）',')')
            if len(notes)>1200: notes=notes[:1200]+'…'
            message=(self.tr('发现新版本 ','New version ')+tag+self.tr('（当前 ',' (current ')+VERSION+self.tr('）。\n\n',').\n\n')
                     +notes+self.tr('\n\n下载并校验更新？当前未公证测试版可能需要手动安装。本地资料不会被删除。','\n\nDownload and verify the update? Current unnotarized test builds may need manual installation. Local data is preserved.'))
            if not self.mb.askyesno('SRPRecorder2027',message,parent=self.root): return
            self.status.set(self.tr('正在下载更新…','Downloading update…'))
            def done2(path):
                self.status.set(self.tr('更新已下载并通过校验。','Update downloaded and verified.'))
                def installed(plan):
                    if plan['automatic']:
                        self.close(); return
                    reasons={
                        'unnotarized-build':self.tr('当前程序没有 Developer ID 分发签名，无法保证静默安装后获准启动。','The current app lacks a Developer ID distribution signature; an unattended launch cannot be guaranteed.'),
                        'disk-image':self.tr('当前程序正在 DMG 或系统转移位置运行。','The app is running from a disk image or App Translocation.'),
                        'not-writable':self.tr('当前安装目录不可写。','The installation directory is not writable.'),
                        'not-installed':self.tr('当前运行位置不是已安装的应用包。','This is not an installed application bundle.')}
                    self.status.set(self.tr('安装包已验证；等待手动安装，当前版本未改变。','Package verified; manual installation pending. The installed version is unchanged.'))
                    # 程序仍在运行时拖入替换会被 Finder 拒绝（“正在使用”），所以直接询问并代为退出。
                    message=reasons.get(plan['reason'],'')+self.tr(
                        '\n\n新版安装包已通过校验并已打开。\n\n接下来：\n1. 点“是”退出本程序（内容会自动保存）；\n2. 在打开的窗口中把 ResearchProgressRecorder.app 拖到 Applications，选择“替换”；\n3. 重新打开程序。若提示“无法验证开发者”，确认来自官方发布页后，到 系统设置 → 隐私与安全性 点“仍要打开”。\n若提示文件已损坏或会损害电脑，请停止并反馈原文。用户资料保留在 Application Support，不受影响。\n\n现在退出程序以便替换吗？',
                        '\n\nThe new package passed verification and is now open.\n\nNext:\n1. Press Yes to quit this app (your work is saved);\n2. In the opened window drag ResearchProgressRecorder.app to Applications and choose Replace;\n3. Reopen the app. If macOS cannot verify the developer, confirm the official source and choose Open Anyway in System Settings → Privacy & Security.\nStop and report any damaged-app or malware warning. Data in Application Support is preserved.\n\nQuit now so the app can be replaced?')
                    if self.mb.askyesno('SRPRecorder2027',message,parent=self.root): self.close()
                self.run(lambda:self.update_job(lambda:install_update(path,self.home/'updates')),installed)
            self.run(lambda:self.update_job(lambda:download_update(rel,asset)),done2)
        self.run(lambda:self.update_job(release_info),done)
    def save_help_draft(self):
        target=self.help_file(); content=self.help_text.get('1.0','end-1c')
        temporary=target.with_suffix('.md.'+uuid.uuid4().hex+'.tmp')
        try:
            temporary.write_text(content,encoding='utf-8')
            if target.exists(): shutil.copy2(target,str(target)+'.bak')
            os.replace(temporary,target)
        finally:
            if temporary.exists(): temporary.unlink()
        if hasattr(self,'config'):
            self.config[self.draft_key()]=self.help_dirty
            atomic(self.configfile,self.config)
    def default_help(self):
        if not self.require_login(): return
        if not self.mb.askyesno('SRPRecorder2027',self.tr('恢复默认会替换当前草稿，继续？','Replace the current draft with built-in help?'),parent=self.root): return
        if self.help_dirty: self.save_help_draft()
        self.set_help_text(self.default_help_text())
        self.help_dirty=True
        self.save_help_draft()
    def set_help_text(self,text):
        self.help_text.configure(state='normal')
        # Windows 客户端上传的 help.md 用 CRLF；统一成 LF，避免 Tk 中残留回车符。
        text=help_newlines(text)
        self.help_text.delete('1.0','end'); self.help_text.insert('1.0',text)
        self.help_text.edit_modified(False); self.help_dirty=False
        self.help_text.configure(state='normal' if self.session_login else 'disabled')
        self.status.set(self.tr('已恢复软件自带的使用说明。','Restored built-in help.'))
    def upload_help(self):
        api,config=self.api()
        text=self.help_text.get('1.0','end-1c')
        if not text.strip():
            self.mb.showinfo('SRPRecorder2027',self.tr('使用说明不能为空。','Help text cannot be empty.'),parent=self.root); return
        def work():
            login=api.login(); api.login_cached=login
            endpoint=api.endpoint('help/help.md'); sha=None
            try: sha=api.request('GET',endpoint+'?ref='+urllib.parse.quote(api.branch,safe=''))['sha']
            except urllib.error.HTTPError as error:
                if error.code!=404: raise
            body={'message':'help: SRPRecorder2027 '+VERSION,'branch':api.branch,'content':base64.b64encode(text.encode()).decode()}
            if sha: body['sha']=sha
            api.request('PUT',endpoint,body)
            return len(text)
        def done(_):
            self.help_dirty=self.help_text.get('1.0','end-1c')!=text
            self.save_help_draft()
            self.finish(api,config,self.tr('使用说明已上传，所有成员登录后都能读到。','Help uploaded for every member.'))
        self.run(work,done)
    def load_help(self,quiet=False):
        before=self.help_text.get('1.0','end-1c')
        if self.help_dirty and not quiet:
            if not self.mb.askyesno('SRPRecorder2027',self.tr('读取云端将替换当前草稿，继续？','Replace the current draft with cloud help?'),parent=self.root): return
        elif self.help_dirty: return
        api,config=self.api()
        def work():
            endpoint=api.endpoint('help/help.md')+'?ref='+urllib.parse.quote(api.branch,safe='')
            try: return api.request('GET',endpoint,raw=True)
            except urllib.error.HTTPError as error:
                if error.code==404: return None
                raise
        def done(text):
            self.remember(api,config)
            if text is None:
                if not quiet: self.mb.showinfo('SRPRecorder2027',self.tr('云端还没有上传过使用说明。','No uploaded help yet.'),parent=self.root)
                return
            if self.help_text.get('1.0','end-1c')!=before: return
            if self.help_dirty: self.save_help_draft()
            self.set_help_text(text)
            self.save_help_draft()
            self.status.set(self.tr('已读取云端使用说明。','Help loaded from GitHub.'))
        self.run(work,done)

def verify_update_runtime(output=None):
    """Release gate: test the bundled TLS runtime without opening a user workspace."""
    context=network_context()
    if not context.check_hostname or context.verify_mode!=ssl.CERT_REQUIRED:
        raise RuntimeError('Update runtime must verify TLS certificates and hostnames')
    release=release_info()
    sums=next((a for a in release.get('assets',[]) if a.get('name')=='SHA256SUMS.txt'),None)
    if not sums: raise RuntimeError('Public release has no checksum asset')
    req=urllib.request.Request(sums['browser_download_url'],headers={'User-Agent':APP_ID})
    with urllib.request.urlopen(req,timeout=60,context=context) as response:
        content=response.read().decode('utf-8')
    if not re.search(r'^[0-9a-fA-F]{64}\s+\S+',content,re.MULTILINE):
        raise RuntimeError('Public checksum asset is not readable')
    # 同时实测不受 API 额度限制的发布页回退路径，确保限流时更新检查仍可用。
    page=release_info_from_page()
    if page['tag_name']!=release.get('tag_name') or not update_asset(page):
        raise RuntimeError('Release-page fallback disagrees with the release information')
    plan=update_install_plan(app_bundle_path())
    result=dict(version=VERSION,platform=sys.platform,architecture=platform.machine(),
                tls_verified=True,release=release.get('tag_name'),checksum_download=True,
                release_source=release.get('source','api'),page_fallback=page['tag_name'],
                install_mode=plan['reason'])
    if output: Path(output).write_text(json.dumps(result,indent=2),encoding='utf-8')
    else: print(json.dumps(result))

def main():
    if '--verify-update-runtime' in sys.argv:
        index=sys.argv.index('--verify-update-runtime')
        verify_update_runtime(sys.argv[index+1] if len(sys.argv)>index+1 else None); return
    import tkinter as tk
    root=tk.Tk(); root.withdraw()
    try:
        smoke='--smoke-test' in sys.argv
        if smoke:
            with tempfile.TemporaryDirectory() as tmp:
                client=Client(root,tmp,smoke=True); root.update()
                assert len(client.tabs)==6
                for index in range(6): client.book.select(index); root.update()
                root.destroy(); print('SRPRecorder2027 '+VERSION+': six pages and the bilingual UI passed')
        else:
            Client(root); root.deiconify(); root.mainloop()
    except Exception as error:
        if '--smoke-test' in sys.argv: raise
        from tkinter import messagebox
        messagebox.showerror('SRPRecorder2027',str(error)+'\nExisting research data was preserved.')

if __name__=='__main__': main()
