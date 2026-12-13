import base64
import json
from pathlib import Path
import tempfile
import unittest
import urllib.error
import urllib.parse
import file_channels as f

class Fake:
    repo='owner/fixture-team'; branch='main'
    def __init__(self): self.files={}; self.calls=[]; self.conflict=False; self.force_raw=set()
    def endpoint(self,path): return '/repos/'+self.repo+'/contents/'+urllib.parse.quote(path,safe='/')
    def login(self): return 'me'
    def get(self,path):
        if path not in self.files: return None,None
        return json.loads(self.files[path]), 'sha'
    def put(self,path,data,sha):
        if self.conflict: self.conflict=False; raise urllib.error.HTTPError('',409,'conflict',{},None)
        self.files[path]=json.dumps(data).encode()
    def request(self,method,endpoint,data=None,raw=False,binary=False):
        self.calls.append((method,endpoint))
        if '/contents/' not in endpoint: return {}
        path=urllib.parse.unquote(endpoint.split('/contents/',1)[1].split('?',1)[0])
        if method=='PUT':
            if self.conflict: self.conflict=False; raise urllib.error.HTTPError('',409,'conflict',{},None)
            self.files[path]=base64.b64decode(data['content']); return {}
        if method=='DELETE':
            del self.files[path]; return {}
        if path in self.files:
            if raw: return self.files[path] if binary else self.files[path].decode()
            return dict(sha='sha',encoding='none' if path in self.force_raw else 'base64',content=base64.b64encode(self.files[path]).decode())
        rows={}
        for file in self.files:
            if file.startswith(path+'/'):
                suffix=file[len(path)+1:]; name=suffix.split('/')[0]
                rows[name]=dict(name=name,type='dir' if '/' in suffix else 'file')
        if rows: return list(rows.values())
        raise urllib.error.HTTPError('',404,'missing',{},None)

class FileChannelTests(unittest.TestCase):
    def test_roster_paginates_and_deduplicates_logins(self):
        self.files._login='me'
        first=[{'login':'Person'+str(i)} for i in range(100)]
        pages=[first,[{'login':'PERSON0'},{'login':'Person100'}]]
        seen=[]
        def request(method,path,*args,**kwargs):
            seen.append(path); return pages[len(seen)-1]
        self.api.request=request
        result=self.files.collaborators()
        self.assertEqual(len(result),101); self.assertIn('page=2',seen[1])

    def test_pending_invitations_and_regular_member_permissions(self):
        self.files._login='me'
        self.api.request=lambda *a,**k:[{'invitee':{'login':'NewPerson'}}]
        self.assertEqual(self.files.pending_invitations(),['NewPerson'])
        def forbidden(*a,**k): raise urllib.error.HTTPError('',403,'forbidden',{},None)
        self.api.request=forbidden
        self.assertEqual(self.files.pending_invitations(),[])
        self.assertEqual(self.files.collaborators(),[])

    def setUp(self): self.tmp=tempfile.TemporaryDirectory(); self.root=f.no_links(Path(self.tmp.name)); self.api=Fake(); self.files=f.FileChannels(self.api)
    def tearDown(self): self.tmp.cleanup()
    def test_names(self):
        for name in ('..','../x','a/b','a\\b','CON','x:stream','trailing.','trailing '):
            with self.subTest(name=name),self.assertRaises(ValueError): f.child(self.root,name)
        self.assertEqual(f.child(self.root,'实验.pdf').name,'实验.pdf')
    def test_reserved_member(self):
        self.assertNotEqual(f.member_folder(self.root,'Default'),self.root/'References'/'Default')
        self.assertNotEqual(f.member_folder(self.root,'Default'),f.member_folder(self.root,'member-Default'))
        self.assertNotEqual(f.member_folder(self.root,'CON'),f.member_folder(self.root,'member-CON'))
    def test_symlink(self):
        target=self.root/'target'; target.mkdir(); link=self.root/'link'
        try: link.symlink_to(target,target_is_directory=True)
        except OSError: self.skipTest('symlink creation unavailable on this Windows host')
        with self.assertRaises(ValueError): f.upload_files(link)
    @unittest.skipUnless(f.sys.platform == 'darwin', 'macOS system aliases only')
    def test_macos_system_alias(self):
        self.assertEqual(f.no_links('/var/folders'), Path('/private/var/folders'))
    def test_failed_download_preserves(self):
        dest=self.root/'dest'; dest.mkdir(); (dest/'old').write_text('old')
        def interrupted(stage): (stage/'partial').write_text('partial'); raise OSError('offline')
        with self.assertRaises(OSError): f.replace_download(dest,interrupted)
        self.assertEqual((dest/'old').read_text(),'old')
    def test_empty_download_preserves(self):
        dest=self.root/'dest'; dest.mkdir(); (dest/'old').write_text('old')
        with self.assertRaises(ValueError): f.replace_download(dest,lambda stage:None)
        self.assertTrue((dest/'old').exists())
    def test_successful_download_backup(self):
        dest=self.root/'dest'; dest.mkdir(); (dest/'old').write_text('old')
        backup=f.replace_download(dest,lambda stage:(stage/'new').write_text('new'))
        self.assertEqual((backup/'old').read_text(),'old'); self.assertEqual((dest/'new').read_text(),'new')
    def test_binary_raw(self):
        self.api.files['default/large.pdf']=b'\x00\xff\x80'; self.api.force_raw.add('default/large.pdf')
        self.assertEqual(self.files.get_bytes('default/large.pdf'),b'\x00\xff\x80')
    def test_nested_member_download(self):
        self.api.files['team/alice/progress/nested/result.docx']=b'\xffdata'
        self.api.files['team/alice/references/a.pdf']=b'pdf'
        dest=self.root/'alice'; self.assertTrue(self.files.download_member('alice',dest))
        self.assertEqual((dest/'progress/nested/result.docx').read_bytes(),b'\xffdata')
        self.assertFalse((dest/'profile.json').exists())
    def test_member_without_files(self):
        self.api.files['team/alice/profile.json']=b'{}'; dest=self.root/'alice'; dest.mkdir(); (dest/'old').write_text('old')
        self.assertFalse(self.files.download_member('alice',dest)); self.assertTrue((dest/'old').exists())
    def test_missing_default(self):
        dest=self.root/'default'; dest.mkdir(); (dest/'old').write_text('old')
        with self.assertRaises(urllib.error.HTTPError): self.files.default_library(dest)
        self.assertTrue((dest/'old').exists())
    def test_reference_download_preserves_progress(self):
        self.api.files['team/alice/references/new.pdf']=b'new'; dest=self.root/'alice'; (dest/'progress').mkdir(parents=True); (dest/'progress/old.docx').write_bytes(b'old')
        self.files.download_member('alice',dest,references_only=True)
        self.assertEqual((dest/'progress/old.docx').read_bytes(),b'old')
    def test_remote_path_traversal(self):
        self.api.request=lambda *a,**k:[dict(name='../escape',type='file')] if '/contents/' in a[1] else {}
        with self.assertRaises(ValueError): self.files.download_dir('default',self.root/'default')
        self.assertFalse((self.root/'escape').exists())
    def test_large_file_preflight(self):
        p=self.root/'large';
        with p.open('wb') as stream: stream.truncate(f.MAX_FILE+1)
        with self.assertRaises(ValueError): f.upload_files(self.root)
    def test_upload_dedicated_progress(self):
        progress=self.root/'progress'; (progress/'nested').mkdir(parents=True); (progress/'nested/note.docx').write_bytes(b'docx')
        self.assertEqual(self.files.upload_progress(progress,self.root),1)
        self.assertEqual(self.api.files['team/me/progress/nested/note.docx'],b'docx')
    def test_upload_refuses_root(self):
        with self.assertRaises(ValueError): self.files.upload_progress(self.root,self.root)
        self.assertFalse(self.api.calls)
    def test_binary_conflict_retry(self):
        self.api.conflict=True; self.files.upload_bytes('team/me/progress/a',b'\xff\x00')
        self.assertEqual(self.api.files['team/me/progress/a'],b'\xff\x00')
        self.assertEqual(len([x for x in self.api.calls if x[0]=='PUT']),2)
    def test_reference_manifest_keeps_previous(self):
        self.api.files['team/me/profile.json']=b'{}'
        self.api.files['team/me/references.json']=json.dumps([dict(Path='team/me/references/old.pdf')]).encode()
        file=self.root/'new.pdf'; file.write_bytes(b'pdf')
        rows=self.files.upload_references([file],self.root/'personal')
        self.assertEqual({x['Path'] for x in rows},{'team/me/references/old.pdf','team/me/references/new.pdf'})
    def test_reference_upload_same_source_target(self):
        folder=self.root/'Reference'; folder.mkdir(); file=folder/'new.pdf'; file.write_bytes(b'pdf')
        self.files.upload_references([file],folder); self.assertEqual(file.read_bytes(),b'pdf')
        self.assertFalse((folder/'references').exists())
    def test_reference_copy_matches_windows_directory(self):
        file=self.root/'source.pdf'; file.write_bytes(b'pdf')
        folder=self.root/'Reference'; self.files.upload_references([file],folder)
        self.assertEqual((folder/'source.pdf').read_bytes(),b'pdf')
        self.assertFalse((folder/'references').exists())
    def test_unpublish_keeps_direct_and_legacy_reference_copies(self):
        folder=self.root/'Reference'; (folder/'references').mkdir(parents=True)
        for name,local in (('direct.pdf',folder/'direct.pdf'),('legacy.pdf',folder/'references/legacy.pdf')):
            local.write_bytes(b'pdf'); self.api.files['team/me/references/'+name]=b'pdf'
            self.assertEqual(self.files.remove_references([name],folder),1)
            self.assertEqual(local.read_bytes(),b"pdf"); self.assertNotIn('team/me/references/'+name,self.api.files)
    def test_picker_skips_hidden_temporary_and_oversized_without_losing_valid_files(self):
        folder=self.root/'records'; (folder/'.hidden').mkdir(parents=True)
        for name in ('.hidden/secret','.DS_Store','~$draft.docx','old.pdf.bak-123','draft.tmp-88','my note.txt'):
            (folder/name).write_text('example')
        with (folder/'huge').open('wb') as file: file.truncate(f.MAX_FILE+1)
        self.assertEqual(list(f.candidate_files(folder)),[folder/'my note.txt'])
        with self.assertRaises(ValueError): f.progress_uploads(folder,[folder/'huge'])
    def test_external_reference_never_overwrites_earlier_local_copy(self):
        folder=self.root/'Reference'; folder.mkdir()
        target=folder/'note.txt'; target.write_text('local only')
        source=self.root/'note.txt'; source.write_text('from outside')
        with self.assertRaisesRegex(ValueError,'already contains'):
            self.files.upload_references([source],folder)
        self.assertEqual(target.read_text(),'local only'); self.assertFalse(self.api.calls)
    def test_selected_progress_maps_nested_and_external_paths(self):
        folder=self.root/'Mat_Local'; (folder/'nested').mkdir(parents=True)
        nested=folder/'nested/note.txt'; nested.write_bytes(b'note')
        external=self.root/'added.txt'; external.write_bytes(b'external')
        self.assertEqual(self.files.upload_selected_progress(folder,[nested,external]),2)
        self.assertEqual(self.api.files['team/me/progress/nested/note.txt'],b'note')
        self.assertEqual(self.api.files['team/me/progress/added.txt'],b'external')
    def test_selected_progress_duplicate_destinations_preflight(self):
        folder=self.root/'Mat_Local'; folder.mkdir(); a=folder/'same.txt'; a.write_bytes(b'a')
        b=self.root/'same.txt'; b.write_bytes(b'b')
        with self.assertRaises(ValueError): self.files.upload_selected_progress(folder,[a,b])
        self.assertFalse(self.api.calls)
    def test_duplicate_reference_names(self):
        a=self.root/'a'; b=self.root/'b'; a.mkdir(); b.mkdir(); (a/'same.pdf').write_bytes(b'a'); (b/'same.pdf').write_bytes(b'b')
        with self.assertRaises(ValueError): self.files.upload_references([a/'same.pdf',b/'same.pdf'],self.root/'personal')
        self.assertFalse(self.api.calls)
    def test_metadata_list_merge(self):
        rows=f.merge_references([dict(Path='old')],[dict(Path='new')]); self.assertEqual(len(rows),2)
        with self.assertRaises(ValueError): f.merge_references({'bad':True},[])
    def test_read_only_members(self):
        self.api.files['team/alice/profile.json']=b'{}'; self.assertEqual(self.files.members(),['alice'])
        self.assertFalse(any(method=='PUT' for method,_ in self.api.calls))

    # 公共资料库：上传不可撤销、不覆盖；下载永久保存并跳过已有文件。
    def test_public_upload_creates_new_files_without_sha_and_keeps_local_copy(self):
        book=self.root/'book.pdf'; book.write_bytes(b'pdf'); local=self.root/'PublicLib'
        bodies=[]; original=self.api.request
        def spy(method,endpoint,data=None,**k):
            if method=='PUT': bodies.append(dict(data))
            return original(method,endpoint,data,**k)
        self.api.request=spy
        self.assertEqual(self.files.upload_public([book],local),1)
        self.assertEqual(self.api.files['public/book.pdf'],b'pdf')
        self.assertNotIn('sha',bodies[0])
        self.assertEqual((local/'book.pdf').read_bytes(),b'pdf')
    def test_public_upload_refuses_existing_names_before_any_upload(self):
        self.api.files['public/Book.pdf']=b'old'
        a=self.root/'book.pdf'; a.write_bytes(b'new'); b=self.root/'other.pdf'; b.write_bytes(b'x')
        with self.assertRaises(f.PublicNameTaken) as caught: self.files.upload_public([b,a])
        self.assertEqual(caught.exception.names,['book.pdf'])
        self.assertEqual(self.api.files['public/Book.pdf'],b'old')
        self.assertNotIn('public/other.pdf',self.api.files)
    def test_public_download_is_permanent_and_skips_existing(self):
        self.api.files['public/a.pdf']=b'A'; self.api.files['public/b.pdf']=b'B'
        dest=self.root/'PublicLib'; dest.mkdir(); (dest/'a.pdf').write_bytes(b'mine')
        self.assertEqual(self.files.public_names(),['a.pdf','b.pdf'])
        self.assertEqual(self.files.download_public(['a.pdf','b.pdf'],dest),1)
        self.assertEqual((dest/'a.pdf').read_bytes(),b'mine'); self.assertEqual((dest/'b.pdf').read_bytes(),b'B')
    def test_public_names_empty_when_folder_missing(self):
        self.assertEqual(self.files.public_names(),[])

if __name__=='__main__': unittest.main()
