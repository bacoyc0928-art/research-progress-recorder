import copy
import importlib.util
from pathlib import Path
import tempfile
import unittest
import io
import ssl
from unittest.mock import patch
from types import SimpleNamespace
import urllib.error
import zipfile
import xml.etree.ElementTree as ET

spec=importlib.util.spec_from_file_location('recorder',Path(__file__).with_name('mac-client.py'))
m=importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
OLD='2026-10-20T10:00:00.0000000Z'; NEW='2026-10-20T10:00:00.0000001Z'
def entry(ident,title='A',updated=OLD): return dict(Id=ident,Title=title,Updated=updated,Category='',Content='',Date='2026-10-20',Progress=0)
class SyncTests(unittest.TestCase):
    def test_frozen_update_probe_writes_result_without_console(self):
        with tempfile.TemporaryDirectory() as tmp:
            target=Path(tmp)/'result.json'
            context=SimpleNamespace(check_hostname=True,verify_mode=ssl.CERT_REQUIRED)
            release=dict(tag_name='v0.2.15',assets=[dict(name='SHA256SUMS.txt',browser_download_url='https://example.invalid/sums')])
            checksum=('a'*64+'  app.dmg').encode()
            page=dict(tag_name='v0.2.15',assets=[dict(name='research-progress-recorder-0.2.15-macOS-arm64.dmg'),dict(name='research-progress-recorder-0.2.15-macOS-x64.dmg')],source='release-page')
            with patch.object(m,'network_context',return_value=context), patch.object(m,'release_info',return_value=release), patch.object(m,'release_info_from_page',return_value=page), patch.object(m.urllib.request,'urlopen',return_value=io.BytesIO(checksum)), patch.object(m,'app_bundle_path',return_value=None):
                m.verify_update_runtime(target)
            result=m.json.loads(target.read_text())
            self.assertTrue(result['tls_verified']); self.assertTrue(result['checksum_download']); self.assertEqual(result['version'],m.VERSION)
            self.assertEqual(result['page_fallback'],'v0.2.15')

    class _Response(io.BytesIO):
        def __init__(self,body=b'',url=''):
            super().__init__(body); self._url=url
        def geturl(self): return self._url

    def _rate_limited(self):
        return urllib.error.HTTPError('https://api.github.com/x',403,'rate limit exceeded',{},None)

    def test_release_check_falls_back_to_release_page_when_api_rate_limited(self):
        tag_url='https://github.com/bacoyc0928-art/research-progress-recorder/releases/tag/v0.2.15'
        sums=('a'*64+'  research-progress-recorder-0.2.15-Windows.zip\n'+'b'*64+'  research-progress-recorder-0.2.15-macOS-arm64.dmg\n'
              +'c'*64+'  research-progress-recorder-0.2.15-macOS-x64.dmg\n'+'d'*64+'  ../evil.dmg\n').encode()
        calls=[]
        def fake(req,**kwargs):
            calls.append(req.full_url)
            if 'api.github.com' in req.full_url: raise self._rate_limited()
            if req.full_url.endswith('/releases/latest'): return self._Response(b'<html/>',tag_url)
            return self._Response(sums)
        with patch.object(m.urllib.request,'urlopen',side_effect=fake):
            rel=m.release_info()
        self.assertEqual(rel['tag_name'],'v0.2.15'); self.assertEqual(rel['source'],'release-page')
        names=[a['name'] for a in rel['assets']]
        self.assertNotIn('../evil.dmg',names); self.assertIn('SHA256SUMS.txt',names)
        self.assertTrue(all(a['browser_download_url'].startswith('https://github.com/bacoyc0928-art/research-progress-recorder/releases/download/v0.2.15/') for a in rel['assets']))
        with patch.object(m.platform,'machine',return_value='arm64'):
            self.assertEqual(m.update_asset(rel)['name'],'research-progress-recorder-0.2.15-macOS-arm64.dmg')
        self.assertEqual(len(calls),3)

    def test_release_page_fallback_rejects_unexpected_redirects(self):
        for url in ('https://evil.example/bacoyc0928-art/research-progress-recorder/releases/tag/v0.2.15',
                    'https://github.com/other/repo/releases/tag/v0.2.15',
                    'https://github.com/bacoyc0928-art/research-progress-recorder/releases/tag/v0.2.15-rc',
                    'https://github.com/login'):
            def fake(req,**kwargs): return self._Response(b'',url)
            with patch.object(m.urllib.request,'urlopen',side_effect=fake):
                with self.assertRaises(m.UpdateError): m.release_info_from_page()

    def test_help_newlines_strip_windows_carriage_returns(self):
        self.assertEqual(m.help_newlines('a\r\nb\rc\nd'),'a\nb\nc\nd')
        self.assertEqual(m.help_newlines(None),'')
        self.assertNotIn('\r',m.HELP_TEXT)

    def test_release_check_does_not_hide_other_api_errors(self):
        def fake(req,**kwargs): raise urllib.error.HTTPError(req.full_url,500,'server error',{},None)
        with patch.object(m.urllib.request,'urlopen',side_effect=fake):
            with self.assertRaises(urllib.error.HTTPError): m.release_info()

    def test_updater_and_sync_use_verified_system_ca_context_on_macos(self):
        with patch.object(m.sys,'platform','darwin'), patch.object(m.Path,'is_file',return_value=True), patch.object(m.ssl,'create_default_context') as create:
            context=m.network_context()
            self.assertIs(context,create.return_value)
            context.load_verify_locations.assert_called_once_with(cafile='/etc/ssl/cert.pem')
        context=ssl.create_default_context()
        self.assertTrue(context.check_hostname); self.assertEqual(context.verify_mode,ssl.CERT_REQUIRED)

    def test_release_check_passes_verified_tls_context(self):
        context=object()
        with patch.object(m,'network_context',return_value=context), patch.object(m.urllib.request,'urlopen',return_value=io.BytesIO(b'{"tag_name":"v0.2.15"}')) as request:
            self.assertEqual(m.release_info()['tag_name'],'v0.2.15')
            self.assertIs(request.call_args.kwargs['context'],context)

    def test_download_and_checksum_both_pass_verified_tls_context(self):
        with tempfile.TemporaryDirectory() as folder:
            content=b'isolated fake DMG'; name='test-macOS-arm64.dmg'
            digest=m.hashlib.sha256(content).hexdigest()
            asset=dict(name=name,browser_download_url='https://example.invalid/app.dmg')
            release=dict(assets=[asset,dict(name='SHA256SUMS.txt',browser_download_url='https://example.invalid/sums')])
            context=object()
            with patch.object(m.tempfile,'mkdtemp',return_value=folder), patch.object(m,'network_context',return_value=context), patch.object(m.urllib.request,'urlopen',side_effect=[io.BytesIO(content),io.BytesIO((digest+'  '+name).encode())]) as request:
                self.assertEqual(Path(m.download_update(release,asset)).read_bytes(),content)
                self.assertTrue(all(call.kwargs['context'] is context for call in request.call_args_list))

    def test_tls_error_is_distinguished_from_app_signing_error(self):
        error=urllib.error.URLError(ssl.SSLCertVerificationError(1,'CERTIFICATE_VERIFY_FAILED'))
        self.assertIn('网络证书',m.update_error_message(error))
        self.assertIn('not an app-signing error',m.update_error_message(error,True))

    def test_rate_limit_error_is_explicit(self):
        error=urllib.error.HTTPError('',403,'rate limited',{},None)
        self.assertIn('请求次数限制',m.update_error_message(error))

    def test_adhoc_signing_is_not_developer_id(self):
        result=SimpleNamespace(returncode=0,stdout='',stderr='Signature=adhoc\nTeamIdentifier=not set\n')
        with patch.object(m.subprocess,'run',return_value=result): self.assertIsNone(m.application_team(Path('/Applications/App.app')))
        result.stderr='Authority=Developer ID Application: Example\nTeamIdentifier=ABCDEFGHIJ\n'
        with patch.object(m.subprocess,'run',return_value=result): self.assertEqual(m.application_team(Path('/Applications/App.app')),'ABCDEFGHIJ')

    def test_adhoc_update_opens_dmg_without_closing_or_replacing_app(self):
        with patch.object(m,'app_bundle_path',return_value=Path('/Applications/ResearchProgressRecorder.app')), patch.object(m.os,'access',return_value=True), patch.object(m,'application_team',return_value=None), patch.object(m.subprocess,'run') as open_dmg, patch.object(m.subprocess,'Popen') as spawn:
            result=m.install_update('/tmp/verified.dmg')
            self.assertFalse(result['automatic']); self.assertEqual(result['reason'],'unnotarized-build')
            open_dmg.assert_called_once_with(['/usr/bin/open','/tmp/verified.dmg'],check=True,timeout=15)
            spawn.assert_not_called()

    def test_dmg_translocation_and_unwritable_installs_choose_manual_mode(self):
        for app in ('/Volumes/Recorder/ResearchProgressRecorder.app','/private/var/folders/a/AppTranslocation/x/d/ResearchProgressRecorder.app'):
            self.assertEqual(m.update_install_plan(Path(app))['reason'],'disk-image')
        with patch.object(m.os,'access',return_value=False):
            self.assertEqual(m.update_install_plan(Path('/Applications/ResearchProgressRecorder.app'))['reason'],'not-writable')

    def test_developer_id_update_stages_helper_with_diagnostics(self):
        with tempfile.TemporaryDirectory() as tmp:
            with patch.object(m,'app_bundle_path',return_value=Path('/Applications/ResearchProgressRecorder.app')), patch.object(m.os,'access',return_value=True), patch.object(m,'application_team',return_value='ABCDEFGHIJ'), patch.object(m.subprocess,'Popen') as spawn:
                plan=m.install_update('/tmp/verified.dmg',tmp)
                self.assertTrue(plan['automatic']); self.assertEqual(len(spawn.call_args.args[0]),8)
                self.assertTrue(Path(spawn.call_args.args[0][1]).is_file())
                self.assertEqual(Path(plan['status']).parent,Path(tmp))
                self.assertIn('spctl --assess',m.UPDATE_SCRIPT)
                self.assertNotIn('xattr',m.UPDATE_SCRIPT)

    def test_help_history_preserves_windows_entries_when_appending_with_retry(self):
        writes=[]
        def get(path):
            return [dict(Time=OLD,User='WindowsUser',Action='更新使用说明',Detail='old revision')],str(len(writes))
        def put(path,rows,sha):
            writes.append((path,rows,sha))
            if len(writes)==1: raise urllib.error.HTTPError('',409,'conflict',{},None)
        m.append_activity_to(SimpleNamespace(get=get,put=put),'help/changelog.json','MacUser','更新使用说明','new revision',200)
        self.assertEqual(len(writes),2)
        self.assertEqual([row['user'] for row in writes[-1][1]],['WindowsUser','MacUser'])
        self.assertEqual(writes[-1][2],'1')

    def test_activity_accepts_windows_and_mac_fields(self):
        api=SimpleNamespace(get=lambda path:([
            dict(Time=NEW,User='WindowsUser',Action='登录',Detail='PIN'),
            dict(time=OLD,user='MacUser',action='Sign in',detail='token'),None], 'sha'))
        rows=m.read_activity(api,'logs/public/activity.json')
        self.assertEqual([r['user'] for r in rows],['WindowsUser','MacUser'])
        self.assertEqual(rows[0]['action'],'登录')

    def test_team_roster_handles_invites_case_and_mixed_activity(self):
        client=m.Client.__new__(m.Client); client.en=False; results=[]
        client.api=lambda:(SimpleNamespace(),{})
        client.channels=lambda api:SimpleNamespace(identity=lambda:'ME',members=lambda:['Mixed'],
            collaborators=lambda:['me','mixed','NewMember'],pending_invitations=lambda:['Invited'])
        client.run=lambda work,done:results.append(work())
        # 活动日志已取消：成员状态不得再读取日志。
        with patch.object(m,'read_activity',side_effect=AssertionError('activity log must not be read')):
            client.team()
        names,states=results[0]
        self.assertEqual(len(names),4)
        self.assertEqual(states['Mixed'],'已上传资料')
        self.assertIn('已连接 GitHub',states['ME'])
        self.assertEqual(states['Invited'],'待接受邀请')
        self.assertEqual(states['NewMember'],'已加入 · 尚未上传')

    def test_download_picker_marks_invited_and_unuploaded_and_skips_them(self):
        client=m.Client.__new__(m.Client); client.en=False; downloaded=[]; labels=[]
        api=SimpleNamespace(); client.api=lambda:(api,{})
        client.channels=lambda _:SimpleNamespace(identity=lambda:'me',members=lambda:['HasFiles'],
            collaborators=lambda:['me','HasFiles','NewMember'],pending_invitations=lambda:['Invited'],
            download_member=lambda member,dest:downloaded.append(member) or True)
        client.team_destination=lambda *a:Path('unused'); client.log_activity=lambda *a:None; client.finish=lambda *a:None
        def pick(title,hint,items,**options): labels.append(options['labels']); return items
        client.pick=pick; client.run=lambda work,done:done(work())
        client.pull_others()
        self.assertEqual(downloaded,['HasFiles'])
        self.assertIn('尚未上传',labels[0]['NewMember'])
        self.assertIn('待接受邀请',labels[0]['Invited'])

    def test_own_member_files_use_local_reference_copy(self):
        client=m.Client.__new__(m.Client); results=[]; api=SimpleNamespace()
        client.selected_member=lambda:'ME'; client.api=lambda:(api,{})
        client.reference_dir=Path('local/Reference')
        client.channels=lambda _:SimpleNamespace(identity=lambda:'me')
        client.run=lambda work,done:results.append(work())
        client.member_research()
        self.assertEqual(results,[client.reference_dir])

    def test_update_rejects_missing_checksum_before_download(self):
        with patch.object(m.urllib.request,'urlopen') as request:
            with self.assertRaisesRegex(ValueError,'SHA256SUMS'):
                m.download_update({'assets':[]},{'name':'app.dmg','browser_download_url':'https://example.invalid'})
            request.assert_not_called()

    def test_help_draft_survives_close_with_backup(self):
        with tempfile.TemporaryDirectory() as tmp:
            client=m.Client.__new__(m.Client); client.home=Path(tmp); client.busy=False; client.help_dirty=True
            target=client.home/'help_local.md'; target.write_text('old draft')
            client.help_text=SimpleNamespace(get=lambda *a:'new draft')
            cleaned=[]; closed=[]; client.clear_public_temp=lambda:cleaned.append(True)
            client.root=SimpleNamespace(destroy=lambda:closed.append(True))
            client.close()
            self.assertEqual(target.read_text(),'new draft')
            self.assertEqual(Path(str(target)+'.bak').read_text(),'old draft')
            self.assertEqual((cleaned,closed),([True],[True]))

    def test_help_reload_does_not_replace_new_edits(self):
        client=m.Client.__new__(m.Client); client.en=False; client.help_dirty=False
        client.help_text=SimpleNamespace(get=lambda *a:'old text')
        client.api=lambda:(SimpleNamespace(request=lambda *a,**k:'cloud text',endpoint=lambda p:p,branch='main'),{})
        pending=[]; client.run=lambda work,done:pending.append((work,done))
        client.remember=lambda *a:None; client.set_help_text=lambda *a:self.fail('new edit replaced')
        client.load_help(quiet=True)
        client.help_text=SimpleNamespace(get=lambda *a:'new edit while downloading')
        pending[0][1](pending[0][0]())

    def test_language_switch_preserves_session_and_editors_without_restarting(self):
        class Widget:
            def __init__(self,kind='TLabel',text='',children=()): self.kind=kind; self.text=text; self.children=children
            def winfo_class(self): return self.kind
            def winfo_children(self): return self.children
            def configure(self,**kw): self.text=kw.get('text',self.text)
            def cget(self,key): return self.text
        client=m.Client.__new__(m.Client); client.en=False; client.busy=False; client.config={}; client.configfile=Path('unused')
        label=Widget(text=client.tr('成员资料','Members')); editor=Widget('Text','unsaved draft')
        client.root=Widget('Tk',children=[label,editor]); client.tab_labels=[('成员资料','Members')]; client.tab_base=['成员资料']
        tab=['成员资料']
        client.book=SimpleNamespace(tab=lambda i,*a,**k:tab.__setitem__(0,k['text']) if k else tab[0])
        client.lang_btn=Widget('TButton','EN'); status=['就绪']; client.tr('就绪','Ready')
        client.status=SimpleNamespace(get=lambda:status[0],set=lambda v:status.__setitem__(0,v))
        client.update_login_ui=lambda:None; client.personal_label=Widget(); client.personal_display=lambda:'me  /Reference'
        client.members_tree=SimpleNamespace(get_children=lambda:[])
        client.session_login='me'; client.session_token='private-in-memory'
        with patch.object(m,'atomic'), patch.object(m.subprocess,'Popen') as spawn:
            client.toggle_language(); self.assertEqual(label.text,'Members'); self.assertEqual(tab[0],'Members')
            self.assertEqual(status[0],'Ready'); self.assertEqual(editor.text,'unsaved draft')
            self.assertEqual(client.session_login,'me'); self.assertEqual(client.session_token,'private-in-memory')
            client.toggle_language(); self.assertEqual(label.text,'成员资料'); spawn.assert_not_called()

    def test_badges_use_the_module_github_client(self):
        with tempfile.TemporaryDirectory() as tmp:
            client=m.Client.__new__(m.Client); client.session_token='offline'; client.session_login='me'
            client.mat_local=client.reference_dir=Path(tmp)
            with patch.object(m,'GitHub',return_value=object()) as github, patch.object(m,'list_posts',return_value=[]), patch.object(m,'read_ids',return_value=[]), patch.object(m,'read_activity',side_effect=AssertionError('activity log must not be read')), patch.object(m,'FileChannels') as channels:
                channels.return_value.members.return_value=['me','colleague']
                # 进度同步栏目（4）原先只看活动日志，日志取消后不再有红点。
                self.assertEqual(set(client.news_state()),{0,1,2,3,5})
                github.assert_called_once()
    def test_sign_out_uses_normal_exit_cleanup(self):
        client=m.Client.__new__(m.Client); client.root=object(); client.mb=SimpleNamespace(askyesno=lambda *a,**k:True)
        client.session_login=client.login='me'; client.session_token='offline'; closed=[]
        client.close=lambda:closed.append(True)
        client.sign_out(); self.assertEqual(closed,[True]); self.assertEqual(client.session_token,'')
    def test_progress_picker_supports_external_files_and_custom_folder(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp); client=m.Client.__new__(m.Client); client.files_root=root/'SRCRec'; client.files_root.mkdir()
            client.session_token='offline'
            client.mat_local=client.files_root/'PersonalWorkspaceSRRec/Mat_Local'; client.mat_local.mkdir(parents=True)
            note=client.mat_local/'note.txt'; note.write_text('note')
            custom=root/'custom'; custom.mkdir(); chosen=custom/'selected.txt'; chosen.write_text('chosen'); extra=root/'extra.txt'; extra.write_text('extra')
            client.progress=SimpleNamespace(get=lambda:str(custom)); picked=[]; uploaded=[]
            def pick(title,hint,items,extra_files=False):
                picked.append(extra_files); return items+[str(extra)]
            client.pick=pick; api=SimpleNamespace(); client.api=lambda:(api,{})
            files=SimpleNamespace(identity=lambda:'me',upload_selected_progress=lambda folder,paths:uploaded.append((folder,paths)) or len(paths))
            client.channels=lambda _:files; client.log_activity=lambda *a:None; client.finish=lambda *a:None
            client.run=lambda work,done:done(work())
            client.upload_progress()
            self.assertEqual(picked,[True])
            self.assertEqual(uploaded[0][0].resolve(),custom.resolve())
            self.assertEqual([p.resolve() for p in uploaded[0][1]],[chosen.resolve(),extra.resolve()])

    def test_uploads_stop_before_picker_when_signed_out(self):
        client=m.Client.__new__(m.Client); client.require_login=lambda:False
        client.pick=lambda *a,**k:self.fail('Signed-out upload opened a file picker')
        client.upload_progress(); client.upload_references()

    def test_viewing_a_tab_persists_its_integer_key_signature(self):
        client=m.Client.__new__(m.Client); client.tab_base=['Team','Posts']; client.news_sig={1:'new-posts'}
        client.news_seen={'1':'old'}; client.config={}; client.configfile=Path('unused')
        client.book=SimpleNamespace(tab=lambda *a,**k:None)
        with patch.object(m,'atomic') as save:
            client.mark_news_seen(1)
            self.assertEqual(client.news_seen['1'],'new-posts'); save.assert_called_once()

    def test_local_badge_detects_an_edit_without_file_count_change(self):
        with tempfile.TemporaryDirectory() as tmp:
            client=m.Client.__new__(m.Client); client.session_token='offline'; client.session_login='me'
            client.mat_local=client.reference_dir=Path(tmp); note=Path(tmp)/'note.txt'; note.write_text('first')
            with patch.object(m,'GitHub',return_value=object()), patch.object(m,'list_posts',return_value=[]), patch.object(m,'read_ids',return_value=[]), patch.object(m,'read_activity',return_value=[]), patch.object(m,'FileChannels') as channels:
                channels.return_value.members.return_value=['me']
                before=client.news_state()[3]; note.write_text('edited content')
                self.assertNotEqual(before,client.news_state()[3])

    def test_021_upgrade_preserves_020_user_data(self):
        with tempfile.TemporaryDirectory() as tmp:
            home=Path(tmp)
            (home/'data_version.txt').write_text('0.2.0',encoding='utf-8')
            for name in ('config.json','research_log.json','workspace.json','sync_config.json'):
                (home/name).write_text('preserve-'+name,encoding='utf-8')
            default=home/'SRCRec'/'References'/'Default'; default.mkdir(parents=True)
            (default/'team-book.pdf').write_bytes(b'test')
            member=home/'SRCRec'/'References'/'alice'/'TeamConRef'; member.mkdir(parents=True)
            (member/'notes.txt').write_text('test',encoding='utf-8')
            (member.parent/'references.json').write_text('[]',encoding='utf-8')
            client=m.Client.__new__(m.Client); client.home=home
            client.clean_previous_data()
            self.assertEqual((home/'config.json').read_text(encoding='utf-8'),'preserve-config.json')
            self.assertEqual((home/'research_log.json').read_text(encoding='utf-8'),'preserve-research_log.json')
            self.assertTrue((default/'team-book.pdf').exists())
            self.assertTrue((member/'notes.txt').exists())
            self.assertTrue((member.parent/'references.json').exists())
            self.assertEqual((home/'data_version.txt').read_text(encoding='utf-8'),'0.2.0')
            self.assertFalse((home/'upgrade_cleanup.log').exists())

    def test_update_failure_saves_diagnostics_and_offers_release_page(self):
        with tempfile.TemporaryDirectory() as tmp:
            client=m.Client.__new__(m.Client); client.home=Path(tmp); client.en=False; client.root=None
            asked=[]
            client.mb=SimpleNamespace(askyesno=lambda title,message,**k:(asked.append(message),True)[1])
            cause=urllib.error.HTTPError('https://api.github.com/x',403,'rate limit exceeded',{},None)
            try: raise m.UpdateError(m.update_error_message(cause)) from cause
            except m.UpdateError as error: failure=error
            with patch.object(m,'open_release_page') as opened:
                client.update_failed(failure)
            opened.assert_called_once()
            logs=list((Path(tmp)/'updates').glob('check-*.log'))
            self.assertEqual(len(logs),1)
            text=logs[0].read_text(encoding='utf-8')
            self.assertIn('HTTPError',text); self.assertIn(m.VERSION,text); self.assertNotIn('Bearer',text)
            self.assertIn('发布页',asked[0]); self.assertIn(str(logs[0]),asked[0])
    def test_release_page_constant_points_to_public_repo(self):
        self.assertEqual(m.RELEASE_PAGE,'https://github.com/bacoyc0928-art/research-progress-recorder/releases/latest')

    def test_missing_marker_without_legacy_keeps_user_files(self):
        with tempfile.TemporaryDirectory() as tmp:
            home=Path(tmp)
            for name in ('config.json','research_log.json','help_local.md'):
                (home/name).write_text('keep-'+name,encoding='utf-8')
            client=m.Client.__new__(m.Client); client.home=home
            client.clean_previous_data()
            for name in ('config.json','research_log.json','help_local.md'):
                self.assertEqual((home/name).read_text(encoding='utf-8'),'keep-'+name)
            self.assertEqual((home/'data_version.txt').read_text(encoding='utf-8'),'0.2.0')
            self.assertFalse(list(home.glob('upgrade-backup-*')))

    def test_legacy_migration_moves_data_to_backup(self):
        with tempfile.TemporaryDirectory() as tmp:
            home=Path(tmp)
            (home/'personal.json').write_text('{}',encoding='utf-8')
            (home/'research_log.json').write_text('old-records',encoding='utf-8')
            cache=home/'SRCRec'/'References'/'alice'/'TeamConRef'; cache.mkdir(parents=True)
            (cache/'n.txt').write_text('cache',encoding='utf-8')
            client=m.Client.__new__(m.Client); client.home=home
            client.clean_previous_data()
            backups=list(home.glob('upgrade-backup-*'))
            self.assertEqual(len(backups),1)
            self.assertFalse((home/'research_log.json').exists())
            self.assertEqual((backups[0]/'research_log.json').read_text(encoding='utf-8'),'old-records')
            self.assertTrue((backups[0]/'SRCRec'/'References'/'alice'/'TeamConRef'/'n.txt').exists())

    def test_merge_and_subseconds(self):
        a=m.empty(); b=m.empty(); a['Entries']=[entry('a')]; b['Entries']=[entry('a','B',NEW),entry('b')]
        out=m.merge(a,b,['entries']); self.assertEqual([e['Title'] for e in out['Entries']],['B','A']); self.assertEqual(a['Entries'][0]['Title'],'A')
    def test_timezone(self): self.assertEqual(m.stamp(OLD),m.stamp('2026-10-20T11:00:00+01:00'))
    def test_deletion(self):
        a=m.empty(); b=m.empty(); a['DeletedEntries']=[dict(Id='a',At=NEW)]; b['Entries']=[entry('a')]
        self.assertEqual(m.merge(a,b,['entries'])['Entries'],[])
    def test_category_rename(self):
        a=m.empty(); b=m.empty(); a['Categories']=[dict(Id='c',Name='old',Updated=OLD)]; a['Entries']=[entry('e')]; a['Entries'][0]['Category']='old'
        b['Categories']=[dict(Id='c',Name='new',Updated=NEW)]
        self.assertEqual(m.merge(a,b,['categories'])['Entries'][0]['Category'],'new')
    def test_category_delete(self):
        a=m.empty(); b=m.empty(); a['Categories']=[dict(Id='c',Name='old',Updated=NEW)]; b['DeletedCategories']=[dict(Id='c',At=NEW)]
        self.assertEqual(m.merge(a,b,['categories'])['Categories'],[])
    def test_scope(self):
        a=m.empty(); b=m.empty(); a['Entries']=[entry('local')]; b['Entries']=[entry('remote')]
        out=m.payload(a,b,['categories']); self.assertEqual(out['Entries'][0]['Id'],'remote')
    def test_no_private_payload(self):
        a=m.empty(); a['ProjectRoot']='PRIVATE'; a['Refs']=[dict(Path='PRIVATE')]; a['Documents']=[dict(Path='PRIVATE')]
        self.assertNotIn('PRIVATE',str(m.payload(a,None,['entries','categories'])))
    def test_invalid_json(self):
        with self.assertRaises(ValueError): m.normalize({'garbage':[]})
    def test_atomic_backup(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'data.json'; m.atomic(p,{'v':1}); m.atomic(p,{'v':2}); self.assertIn('1',p.with_suffix('.json.bak').read_text())
    def test_corrupt_original_preserved(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'data.json'; p.write_text('{broken')
            with self.assertRaises(ValueError): m.atomic(p,{'v':2})
            self.assertEqual(p.read_text(),'{broken')
    def test_docx(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=m.docx(tmp,'A&B','C','../../title<>&')
            self.assertTrue(m.within(p,tmp))
            with zipfile.ZipFile(p) as z:
                for name in z.namelist(): ET.fromstring(z.read(name))
            self.assertNotEqual(p,m.docx(tmp,'A&B','C','../../title<>&'))
    def test_path_boundary(self): self.assertFalse(m.within('/a/b-other','/a/b'))
    def test_conflict_retry(self):
        class Fake(m.GitHub):
            calls=0
            def get(self,path):
                data=m.empty(); data['Entries']=[entry('remote'+str(self.calls))]; return data,str(self.calls)
            def put(self,path,data,sha):
                self.calls+=1
                if self.calls==1: raise urllib.error.HTTPError('',409,'conflict',{},None)
                self.upload=data
            def history(self,*args): pass
            def login(self): return 'person'
        api=Fake({'repo':'a/b'},'test'); a=m.empty(); a['Entries']=[entry('local')]
        out,_=api.sync(a,['entries'],'sync/research_log.json'); self.assertEqual(api.calls,2); self.assertEqual({x['Id'] for x in out['Entries']},{'remote1','local'})
    def test_auth_error_does_not_upload(self):
        class Fake(m.GitHub):
            def get(self,p): raise urllib.error.HTTPError('',401,'bad token',{},None)
            def put(self,*a): self.fail('must not upload')
        with self.assertRaises(urllib.error.HTTPError): Fake({'repo':'a/b'},'x').sync(m.empty(),['entries'],'sync/research_log.json')
    def test_missing_personal_folder(self):
        with tempfile.TemporaryDirectory() as tmp:
            with self.assertRaises(ValueError): m.GitHub({'repo':'a/b'},'x').personal(m.empty(),str(Path(tmp)/'missing'),True)

class LocalWorkflowTests(unittest.TestCase):
    def setUp(self):
        import tkinter as tk
        try: self.root=tk.Tk()
        except tk.TclError as error: self.skipTest('Tk unavailable: '+str(error))
        self.addCleanup(self.destroy)
        self.root.withdraw()
        self.temp=tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.home=Path(self.temp.name)
        self.client=m.Client(self.root,self.home,smoke=True)
        self.root.update()
    def destroy(self):
        try: self.root.destroy()
        except self.client.tk.TclError: pass
    def test_repository_is_explicit_and_rejects_non_team_destinations(self):
        c=self.client
        self.assertEqual(c.team_repo,'')
        for value in ('',None,'owner','https://host/owner/name','owner/name/sub','../name','owner/..','owner/name.git','owner/ name','owner/repo?x','/name','-owner/repo',m.RELEASE_REPO,m.RELEASE_REPO.upper()):
            with self.assertRaises(ValueError): m.team_name(value)
        self.assertEqual(m.team_name(' org-1/group.notes '),'org-1/group.notes')
        with patch.object(c.ask,'askstring',return_value='sample-org/project-alpha'),patch.object(m.GitHub,'request',side_effect=AssertionError('no automatic connection')):
            self.assertTrue(c.configure_repository())
        self.assertEqual(m.json.loads(c.configfile.read_text(encoding='utf8'))['repo'],'sample-org/project-alpha')
        self.assertFalse(c.session_token)
    def test_team_switch_never_reuses_the_previous_session_or_board(self):
        c=self.client
        with patch.object(c.ask,'askstring',return_value='sample-org/team-one'): self.assertTrue(c.configure_repository())
        c.login=c.session_login='sample-user'; c.session_token='synthetic'; c.update_login_ui()
        old=c.default/'local.txt'; old.write_text('old team content')
        c.members_tree.insert('','end',values=('sample','old team'))
        c.add_post_card(dict(id='p',author='sample',time='now',body='old post'),'sample')
        c.help_text.delete('1.0','end'); c.help_text.insert('1.0','team one draft'); c.help_dirty=True
        first=c.help_file()
        with patch.object(c.ask,'askstring',return_value='sample-org/team-two'),patch.object(c.mb,'askyesno',return_value=False):
            self.assertFalse(c.configure_repository())
        self.assertEqual(c.session_login,'sample-user')
        with patch.object(c.ask,'askstring',return_value='sample-org/team-two'),patch.object(c.mb,'askyesno',return_value=True),patch.object(m.GitHub,'request',side_effect=AssertionError('no automatic connection')):
            self.assertTrue(c.configure_repository())
        self.assertFalse(c.session_token); self.assertFalse(c.login)
        self.assertFalse(c.members_tree.get_children()); self.assertFalse(c.post_inner.winfo_children())
        self.assertNotEqual(c.default,old.parent); self.assertTrue(old.is_file())
        self.assertEqual(first.read_text(),'team one draft')
        self.assertNotIn('team one draft',c.help_text.get('1.0','end-1c'))
        self.assertEqual(str(c.help_text.cget('state')),'disabled')
        self.assertTrue(all(str(b.cget('state'))=='disabled' for b in c.sync_actions))
    def test_offline_active_records_are_consistent_and_remembered(self):
        c=self.client
        self.assertEqual(c.active_records().resolve(),c.mat_local.resolve())
        self.assertFalse(c.session_token)
        for page in (2,3):
            c.book.select(page); self.root.update()
            self.assertEqual(c.book.index(c.book.select()),page)
        selected=self.home/'selection'; selected.mkdir()
        (selected/'other.txt').write_text('note')
        (c.mat_local/'not here.txt').write_text('not selected')
        with patch.object(c.fd,'askdirectory',return_value=str(selected)):
            c.choose_progress()
        with patch.object(c.ask,'askstring',return_value='Project A'):
            c.new_document(); c.new_document()
        self.assertEqual(len(list(selected.glob('*.docx'))),2)
        self.assertFalse(list(c.mat_local.glob('*.docx')))
        self.assertEqual(len(c.progress_tree.get_children()),3)
        c.record_filter.set('PROJECT')
        self.assertEqual(len(c.progress_tree.get_children()),2)
        self.assertEqual(Path(m.json.loads(c.configfile.read_text(encoding='utf8'))['progress']).resolve(),selected.resolve())
        c.use_progress(c.mat_local)
        self.assertEqual(len(c.progress_tree.get_children()),1)
        self.assertEqual(c.record_filter.get(),'')
    def test_roots_disallow_broad_or_temporary_folders_and_missing_drive(self):
        c=self.client
        self.assertEqual(m.records_folder(c.workspace,c.files_root,migrate=True).resolve(),c.mat_local.resolve())
        for bad in (c.workspace,c.files_root,c.home,c.public_temp,c.default,c.reference_dir,c.home/'unmounted'):
            with self.assertRaises(ValueError): c.use_progress(bad)
        self.assertEqual(c.active_records().resolve(),c.mat_local.resolve())
        c.progress.set(str(c.home/'unmounted')); c.refresh_progress_files()
        self.assertTrue(c._records_error)
        c.session_token='fake'
        with patch.object(c,'pick',side_effect=AssertionError('unexpected fallback to another folder')):
            with self.assertRaises(ValueError): c.upload_progress()
    def test_unrelated_reference_directory_survives_upgrade(self):
        path=self.client.files_root/'References'/'Archive'/'local.txt'
        path.parent.mkdir(); path.write_text('owned by user')
        self.client.migrate_legacy()
        self.assertEqual(path.read_text(),'owned by user')
    def test_async_duplicate_submit_and_stale_results(self):
        c=self.client
        calls=[]
        c.run(lambda:1,lambda value:calls.append(value)); c.run(lambda:2,lambda value:calls.append(value))
        # Manual poll avoids a GUI main loop or any network I/O.
        result=c.events.get(timeout=3); c.events.put(result)
        c.root.after_cancel(c._poll_timer); c.poll()
        self.assertEqual(calls,[1]); self.assertFalse(c.busy)
        c.background.put(('stale-user',c.config['progress'],'',{0:'stale'}))
        c.root.after_cancel(c._poll_timer); c.poll()
        self.assertFalse(hasattr(c,'news_sig'))
    def test_missing_upload_preselection_and_cancel(self):
        c=self.client; seen=[]
        def inspect():
            win=next(w for w in self.root.winfo_children() if isinstance(w,c.tk.Toplevel))
            def visit(widget):
                if widget.winfo_class()=='Listbox': seen.append(tuple(widget.curselection()))
                for child in widget.winfo_children(): visit(child)
            visit(win); win.destroy()
        self.root.after(40,inspect)
        self.assertEqual(c.pick('Upload','Choose files',['a','b'],extra_files=True),[])
        self.assertEqual(seen,[()])
    def test_recovered_local_draft_demands_confirmation(self):
        c=self.client
        c.session_token='fake'; c.login=c.session_login='me'; c.update_login_ui()
        c.help_text.delete('1.0','end'); c.help_text.insert('1.0','local revision')
        c.help_dirty=True; c.save_help_draft()
        self.assertTrue(m.json.loads(c.configfile.read_text(encoding='utf8'))['help_draft_dirty'])
        with patch.object(c.mb,'askyesno',return_value=False) as dialog, patch.object(c,'run') as run:
            c.load_help(); dialog.assert_called_once(); run.assert_not_called()
        self.assertEqual(c.help_text.get('1.0','end-1c'),'local revision')
    def test_layout_across_languages_widths_and_account_modes(self):
        from tools.capture_macos_ui import action_issues
        c=self.client; errors=[]
        self.root.report_callback_exception=lambda *args:errors.append(str(args[1]))
        self.root.attributes('-alpha',0); self.root.deiconify()
        for signed in (False,True):
            if signed:
                c.session_login=c.login='sample-'+'x'*32
                c.session_token='fake'
            c.update_login_ui()
            for locale in (False,True):
                if c.en!=locale: c.toggle_language()
                for width,height in ((1120,760),(940,640),(880,580)):
                    self.root.geometry(f'{width}x{height}+10+10')
                    for page in range(6):
                        c.book.select(page); self.root.update()
                        issues=action_issues(self.root,c)
                        if issues: errors.append((width,height,page,locale,signed,issues))
        self.assertEqual(errors,[])

class DialogLayoutTests(unittest.TestCase):
    SCREEN=(0,0,1440,900)
    def test_dialog_fits_primary_screen_with_menu_and_dock_margins(self):
        w,h,left,top=m.dialog_geometry(900,520,self.SCREEN,(100,80,1120,760))
        self.assertEqual((w,h),(900,520))
        self.assertGreaterEqual(left,0); self.assertLessEqual(left+w,1440)
        self.assertGreaterEqual(top,28); self.assertLessEqual(top+h,900-48)
    def test_dialog_is_clamped_on_small_primary_screen(self):
        w,h,left,top=m.dialog_geometry(900,540,(0,0,800,600),(0,0,800,600))
        self.assertEqual((w,h),(768,500))
        self.assertGreaterEqual(left,0); self.assertLessEqual(left+w,800)
        self.assertGreaterEqual(top,28); self.assertLessEqual(top+h,600-48)
    def test_dialog_stays_on_secondary_display_right_of_primary(self):
        parent=(1440+200,100,1120,760)
        w,h,left,top=m.dialog_geometry(850,520,self.SCREEN,parent)
        self.assertGreaterEqual(left,parent[0]); self.assertLessEqual(left+w,parent[0]+parent[2])
        self.assertGreaterEqual(top,parent[1]); self.assertLessEqual(top+h,parent[1]+parent[3])
    def test_dialog_stays_on_secondary_display_left_of_or_above_primary(self):
        for parent in [(-1300,50,1120,760),(200,-900,940,640)]:
            w,h,left,top=m.dialog_geometry(780,540,self.SCREEN,parent)
            self.assertGreaterEqual(left,parent[0]); self.assertLessEqual(left+w,parent[0]+parent[2])
            self.assertGreaterEqual(top,parent[1]); self.assertLessEqual(top+h,parent[1]+parent[3])
    def test_dialog_larger_than_secondary_window_is_shrunk_to_window(self):
        parent=(2000,0,600,400)
        w,h,left,top=m.dialog_geometry(900,520,self.SCREEN,parent)
        self.assertLessEqual(w,600); self.assertLessEqual(h,400)
        self.assertEqual(left,2000)

class DialogBottomBarTkTests(unittest.TestCase):
    def setUp(self):
        try:
            import tkinter
            from tkinter import ttk
            self.root=tkinter.Tk(); self.root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        self.tk,self.ttk=tkinter,ttk
        ns=SimpleNamespace(ttk=ttk,root=self.root)
        ns.flow_bar=lambda win,**k:m.Client.flow_bar(ns,win,**k)
        self.client=ns
    def tearDown(self):
        if hasattr(self,'root'): self.root.destroy()
    def assert_button_visible(self,win,button):
        win.update()
        self.assertGreaterEqual(button.winfo_height(),button.winfo_reqheight()-2)
        self.assertLessEqual(button.winfo_rooty()+button.winfo_height(),win.winfo_rooty()+win.winfo_height()+1)
    def test_shrunken_dialog_keeps_close_button_after_tall_content(self):
        win=self.tk.Toplevel(self.root); win.geometry('360x220+40+40')
        self.ttk.Label(win,text='header',padding=8).pack(anchor='w')
        self.tk.Text(win,height=24).pack(fill='both',expand=True)
        button=self.ttk.Button(m.Client.bottom_bar(self.client,win),text='Close'); button.pack(pady=8)
        self.assert_button_visible(win,button)
    def test_flow_bar_variant_stays_at_bottom_below_list(self):
        win=self.tk.Toplevel(self.root); win.geometry('360x220+40+40')
        self.ttk.Label(win,text='hint').pack(fill='x')
        bar=m.Client.bottom_bar(self.client,win,flow=True,padx=12,pady=8)
        button=self.ttk.Button(bar,text='OK'); bar._flow_buttons.append(button)
        body=self.tk.Listbox(win,height=18); body.pack(fill='both',expand=True)
        win.update(); bar._reflow(); win.update()
        self.assertGreater(bar.winfo_y(),body.winfo_y())
        self.assert_button_visible(win,button)

class SavedPinSessionTests(unittest.TestCase):
    def setUp(self):
        self.client=c=m.Client.__new__(m.Client)
        c.en=True; c.busy=False; c.team_repo='fixture-owner/fixture-team'
        c.saved={'login':'fixture-user'}; c.use_token_mode=False
        c.session_login=c.session_token=c.login=''
        c.config={'pin_fails':2}; c.configfile=None
        self.pin='123456'; self.messages=[]; self.signed=[]
        c.login_pin=SimpleNamespace(get=lambda:self.pin,set=lambda value:setattr(self,'pin',value))
        c.status=SimpleNamespace(set=self.messages.append)
        c.login_hint=SimpleNamespace(configure=lambda **kwargs:self.messages.append(kwargs['text']))
        c.update_login_ui=lambda:None
        c._after_login=lambda:self.signed.append(c.session_login)
        self.pending=[]
        c.run=lambda work,done:self.pending.append((work,done))
        self.blob={'login':'fixture-user','token':'fixture-only'}
        self.unlock=self.enterContext(patch.object(m,'remembered_unlock',return_value=self.blob))
        self.enterContext(patch.object(m,'atomic'))
        self.enterContext(patch.object(m,'Keychain',side_effect=AssertionError('no real keychain')))
        self.request=self.enterContext(patch.object(m.GitHub,'request'))
    def finish(self):
        self.client.unlock_saved()
        self.assertEqual(self.pin,'')
        self.assertEqual(len(self.pending),1)
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
        work,done=self.pending.pop()
        response=work()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
        done(response)
        self.request.assert_called_once_with('GET','/user')
        self.assertEqual(self.client.config['pin_fails'],0)
        self.assertNotIn('fixture-only',' '.join(self.messages))
    def test_expired_or_revoked_token_cannot_sign_in_with_correct_pin(self):
        self.request.side_effect=urllib.error.HTTPError('https://api.github.com/user',401,'fixture-only',{},None)
        self.finish()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
        self.assertTrue(self.client.use_token_mode)
        self.assertIsNone(self.client.saved)
        self.assertIn('new token',self.messages[-1])
        self.client.unlock_saved()
        self.assertFalse(self.pending)
    def test_temporary_server_error_does_not_sign_in_or_forget_pin(self):
        self.request.side_effect=urllib.error.HTTPError('https://api.github.com/user',503,'fixture-only',{},None)
        self.finish()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
        self.assertFalse(self.client.use_token_mode)
        self.assertTrue(self.client.saved)
    def test_offline_never_bypasses_verification(self):
        self.request.side_effect=TimeoutError('fixture-only')
        self.finish()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
        self.assertTrue(self.client.saved)
    def test_account_mismatch_does_not_sign_in(self):
        self.request.return_value={'login':'different-user'}
        self.finish()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
    def test_incomplete_identity_does_not_sign_in(self):
        self.request.return_value={}
        self.finish()
        self.assertFalse(self.client.session_token or self.client.session_login or self.signed)
    def test_verified_identity_unlocks_after_online_check_only(self):
        self.request.return_value={'login':'FIXTURE-USER'}
        self.finish()
        self.assertEqual(self.signed,['FIXTURE-USER'])
        self.assertEqual(self.client.session_token,self.blob['token'])
        self.assertEqual(self.client.login,self.client.session_login)
    def test_wrong_pin_does_not_contact_server(self):
        self.unlock.return_value=None
        self.client.unlock_saved()
        self.assertEqual(self.client.config['pin_fails'],3)
        self.assertFalse(self.pending or self.signed)
        self.request.assert_not_called()

class SignedOutStateTkTests(unittest.TestCase):
    def test_rejected_pin_session_opens_token_entry_without_team_access(self):
        try:
            import tkinter
            root=tkinter.Tk(); root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        try:
            denied=urllib.error.HTTPError('https://api.github.com/user',401,'bad credentials',{},None)
            with tempfile.TemporaryDirectory() as home, patch.object(m,'Keychain',side_effect=AssertionError('no real keychain')), patch.object(m.GitHub,'request',side_effect=denied) as request:
                c=m.Client(root,home,smoke=True)
                c.run=lambda work,done:done(work())
                c.team_repo='fixture-owner/fixture-team'
                c.saved={'login':'fixture-user'}; c.update_login_ui()
                c.login_pin.set('123456')
                with patch.object(m,'remembered_unlock',return_value={'login':'fixture-user','token':'fixture-only'}):
                    c.unlock_btn.invoke()
                request.assert_called_once_with('GET','/user')
                self.assertFalse(c.session_token or c.session_login)
                self.assertEqual(c.pin_frame.winfo_manager(),'')
                self.assertEqual(c.token_frame.winfo_manager(),'pack')
                self.assertTrue(all(str(b.cget('state'))=='disabled' for b in c.sync_actions+c.login_actions))
        finally:
            root.destroy()

    def test_signed_out_disables_posts_help_and_sync_then_sign_in_restores(self):
        try:
            import tkinter
            root=tkinter.Tk(); root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        try:
            with tempfile.TemporaryDirectory() as home, patch.object(m,'remembered_blob',return_value=None), patch.object(m.GitHub,'request',side_effect=AssertionError('offline')):
                client=m.Client(root,home,smoke=True); client.run=lambda *a:None; client.load_help=lambda *a,**k:None
                root.update()
                actions=client.sync_actions+client.login_actions
                self.assertEqual(len(client.help_actions),3)   # 改动日志已取消
                self.assertTrue(all(str(b.cget('state'))=='disabled' for b in actions))
                self.assertEqual(str(client.post_text.cget('state')),'disabled')
                self.assertEqual(str(client.help_text.cget('state')),'disabled')
                client.session_login=client.login='offline-tester'; client.session_token='offline-not-a-credential'
                client.update_login_ui(); root.update()
                self.assertTrue(all(str(b.cget('state'))=='normal' for b in actions))
                self.assertEqual(str(client.post_text.cget('state')),'normal')
                client.toggle_language(); root.update()
                self.assertTrue(all(str(b.cget('state'))=='normal' for b in actions))
        finally:
            root.destroy()
    def test_sync_page_groups_actions_and_marks_primary_uploads(self):
        try:
            import tkinter
            root=tkinter.Tk(); root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        try:
            with tempfile.TemporaryDirectory() as home, patch.object(m,'remembered_blob',return_value=None), patch.object(m.GitHub,'request',side_effect=AssertionError('offline')):
                client=m.Client(root,home,smoke=True); client.run=lambda *a:None; client.load_help=lambda *a,**k:None
                root.update()
                frames=[w for w in client.tabs[4].winfo_children() if w.winfo_class()=='TLabelframe']
                self.assertEqual([str(f.cget('text')) for f in frames],['从团队获取','分享我的资料','管理我的上传'])
                primary=[str(b.cget('text')) for b in client.sync_actions if str(b.cget('default'))=='active']
                self.assertEqual(primary,['上传参考资料','上传本地记录'])
                self.assertEqual(len(client.sync_actions),7)   # +下载/上传公共资料库，-查看活动日志
                self.assertEqual([str(b.cget('text')) for b in client.sync_actions][-1],'撤除我上传的参考资料')
                client.toggle_language(); root.update()
                self.assertEqual(str(frames[1].cget('text')),'Share my files')
        finally:
            root.destroy()
    def test_references_page_lists_folders_vertically_and_keeps_publiclib(self):
        try:
            import tkinter
            root=tkinter.Tk(); root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        try:
            with tempfile.TemporaryDirectory() as home, patch.object(m,'remembered_blob',return_value=None), patch.object(m.GitHub,'request',side_effect=AssertionError('offline')):
                client=m.Client(root,home,smoke=True); client.run=lambda *a:None; client.load_help=lambda *a,**k:None
                (client.public_lib/'book.pdf').write_bytes(b'pdf')
                client.migrate_legacy()   # 启动清理不得删除 PublicLib
                self.assertTrue((client.public_lib/'book.pdf').exists())
                client.refresh_references(); root.update()
                titles=[client.ref_folders.item(i,'text') for i in client.ref_folders.get_children()]
                self.assertEqual(len(titles),3)
                self.assertIn('团队默认资料库',titles[0]); self.assertIn('公共资料',titles[1]); self.assertIn('(1)',titles[1])
                client.ref_folders.selection_set(client.ref_folders.get_children()[1]); root.update(); client.show_ref_folder()
                self.assertEqual([client.ref_tree.item(i,'values')[0] for i in client.ref_tree.get_children()],['book.pdf'])
                self.assertEqual(str(client.ref_open_btn.cget('state')),'normal')
        finally:
            root.destroy()
    def test_history_delete_only_for_own_posts(self):
        client=m.Client.__new__(m.Client); client.en=False; client.root=None
        deleted=[]; tree=SimpleNamespace(selection=lambda:['i1'],delete=lambda iid:None,winfo_toplevel=lambda:None)
        client._history_posts={'i1':{'id':'p1','author':'Other','time':'t'}}
        shown=[]; client.mb=SimpleNamespace(showinfo=lambda *a,**k:shown.append(a),askyesno=lambda *a,**k:True)
        client.api=lambda:(SimpleNamespace(),{}); client.run=lambda work,done:(work(),done(True))
        client.remember=lambda *a:None; client.refresh_posts=lambda:None
        with patch.object(m,'delete_post',side_effect=lambda api,pid:deleted.append(pid)):
            client.delete_history_item(tree,'me',SimpleNamespace(configure=lambda **k:None))
            self.assertEqual(deleted,[]); self.assertTrue(shown)
            client._history_posts={'i1':{'id':'p2','author':'ME','time':'t'}}
            client.delete_history_item(tree,'me',SimpleNamespace(configure=lambda **k:None))
            self.assertEqual(deleted,['p2'])
    def test_member_files_dialog_handles_unresolved_folder_path(self):
        # macOS 上临时目录 /var 是 /private/var 的链接；upload_files 返回解析后的路径，弹窗不能因此崩溃。
        try:
            import tkinter
            root=tkinter.Tk(); root.withdraw()
        except Exception as error:
            self.skipTest('Tk unavailable: '+str(error))
        try:
            with tempfile.TemporaryDirectory() as home, patch.object(m,'remembered_blob',return_value=None), patch.object(m.GitHub,'request',side_effect=AssertionError('offline')):
                client=m.Client(root,home,smoke=True); client.run=lambda *a:None; client.load_help=lambda *a,**k:None
                real=Path(home).resolve()/'member'; (real/'sub').mkdir(parents=True); (real/'sub'/'a.txt').write_text('x',encoding='utf-8')
                unresolved=Path(home)/'member'/'sub'/'..'
                before=set(root.winfo_children())
                client.show_member_files('sample',unresolved); root.update()
                win=[w for w in root.winfo_children() if w not in before][-1]
                trees=[]
                def collect(w):
                    if w.winfo_class()=='Treeview': trees.append(w)
                    for c in w.winfo_children(): collect(c)
                collect(win)
                rows=[trees[0].item(i,'values') for i in trees[0].get_children()]
                self.assertEqual([tuple(r) for r in rows],[('a.txt','sub')])
                win.destroy()
        finally:
            root.destroy()

if __name__=='__main__': unittest.main()
