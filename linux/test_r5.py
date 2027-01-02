import os, unittest, subprocess, threading
from unittest.mock import patch
import core, profiles, tune, updater
class Integration(unittest.TestCase):
    def test_commands(self):
        helptext=subprocess.check_output(['./smart-zapret-host','--help'],text=True)
        for word in ('auto-profile','autotune','socks','tg-start','service-autostart-off','probe'):
            self.assertIn(word,helptext)
        self.assertTrue(profiles.list_profiles())
        self.assertTrue(tune.catalog())
        self.assertIn('subject.local',core.POLKIT_RULE_TEXT)
        self.assertNotIn('smartzaprethost.helper',core.POLKIT_RULE_TEXT)
        with self.assertRaises(updater.UpdateError):
            updater.download_and_apply_update(None)
    @unittest.skipUnless(os.environ.get('DISPLAY'),'X display')
    def test_gui(self):
        import tkinter as tk, ui, tune_ui
        root=tk.Tk()
        try:
            with patch.object(ui.tray.TrayController,'start'), patch.object(ui.Panel,'refresh'), patch.object(ui.Panel,'check_update_startup'):
                p=ui.Panel(root,core.load())
                root.update()
                for n in range(4):
                    p.navigate(n)
                    root.update()
                tune_ui.show(p)
                root.update()
                self.assertTrue(p.tune_win.winfo_exists())
                p.quit_app()
                self.assertTrue(p.tune_stop.is_set())
        finally:
            try: root.destroy()
            except tk.TclError: pass

class ReleaseTests(unittest.TestCase):
    def test_history(self):
        import tune_ui, tempfile
        with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,XDG_CONFIG_HOME=d):
            for i in range(22):
                line=tune_ui.history(['Рекомендация · demo · %d/100'%i],'fast')
            self.assertEqual(len(tune_ui.history()),20)
            self.assertIn('20/100 → Рекомендация · demo · 21/100',line)
            self.assertIn('нет данных',tune_ui.history(['CANCELLED'],'deep'))
    def test_unreadable(self):
        with patch('pathlib.Path.is_file',side_effect=PermissionError()):
            self.assertFalse(core.polkit_rule_installed())
