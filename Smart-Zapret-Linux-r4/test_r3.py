import os,subprocess,tempfile,sys,unittest,queue
from pathlib import Path
from unittest.mock import patch,Mock
import core,access,ui

class Check(unittest.TestCase):
    def test_slow(self):
        for action,states in [('start',['inactive','activating','active']),('stop',['active','deactivating','inactive']),('restart',['active','reloading','active'])]:
            with patch.object(core,'probe',side_effect=[('systemd',s,'') for s in states]),patch.object(core,'run',return_value=(0,'','')),patch('time.sleep'):
                self.assertTrue(core.change('zapret2',action)[0])
    def test_fallback(self):
        with patch.object(core,'probe',side_effect=[('systemd','inactive',''),('systemd','active','')]),patch.object(core,'binary',side_effect=lambda n:'/usr/bin/'+n),patch.object(core,'run',side_effect=[(1,'','Interactive authentication required.'),(0,'','')]) as run:
            self.assertTrue(core.change('zapret','start',gui=True)[0])
            self.assertEqual(run.call_args.args[0],['/usr/bin/pkexec','/usr/bin/systemctl','start','zapret.service'])
    def test_failed(self):
        with patch.object(core,'probe',side_effect=[('systemd','inactive',''),('systemd','failed','exit-code')]),patch.object(core,'run',return_value=(0,'','')):
            self.assertFalse(core.change('zapret','start')[0])
    def test_absent(self):
        with patch.object(core,'probe',return_value=('—','missing','')),patch.object(core,'run') as run:
            self.assertFalse(core.change('zapret','start')[0])
            run.assert_not_called()
    def test_tray_loss(self):
        p=object.__new__(ui.Panel)
        p.root=Mock()
        p.events=queue.Queue()
        p.results=queue.Queue()
        p.draw=Mock()
        p.tray_ready=True
        p.hide_or_close()
        p.events.put('lost')
        p.poll()
        p.root.deiconify.assert_called_once()
        self.assertFalse(p.hidden)
    def test_setup(self):
        with tempfile.TemporaryDirectory() as d:
            rule=Path(d)/'rule'
            state=['enabled']
            def fake(command,**kwargs):
                assert command[-1]=='zapret2.service'
                key=command[2]
                if key=='disable':state[0]='disabled'
                if key=='enable':state[0]='enabled'
                return Mock(stdout='loaded' if key=='show' else state[0])
            def worker(op):
                code=access.WORKER.replace('/etc/polkit-1/rules.d/50-smart-zapret-host.rules',str(rule))
                with patch.object(sys,'argv',['test',op,'zapret2','1000']),patch('os.geteuid',return_value=0),patch.dict(os.environ,PKEXEC_UID='1000'),patch('pwd.getpwuid',return_value=Mock(pw_name='tester')),patch('subprocess.run',side_effect=fake):
                    exec(code,{})
            worker('setup')
            self.assertEqual(state[0],'disabled')
            self.assertEqual(rule.stat().st_mode & 0o777,0o644)
            js="""let check;let polkit={addRule:f=>check=f,Result:{YES:true}};
            """+rule.read_text()+"""
            for(let user of ['tester','other'])for(let unit of ['zapret2.service','zapret.service','ssh.service'])
            for(let verb of ['start','stop','restart','reload','kill','set-property',undefined])
            for(let active of [true,false])for(let local of [true,false]){
              let v=check({id:'org.freedesktop.systemd1.manage-units',lookup:k=>({unit,verb})[k]},{active,local,user});
              if(!!v!==(active&&local&&user==='tester'&&unit==='zapret2.service'&&['start','stop','restart'].includes(verb)))throw Error('policy');
            }"""
            subprocess.run(['node','-e',js],check=True)
            worker('enable')
            self.assertEqual(state[0],'enabled')
            with self.assertRaises(SystemExit) as result: worker('remove')
            self.assertEqual(result.exception.code,0)
            self.assertFalse(rule.exists())
            rule.write_text('other')
            with self.assertRaises(SystemExit):worker('setup')
            self.assertEqual(rule.read_text(),'other')
if __name__=='__main__':unittest.main()
