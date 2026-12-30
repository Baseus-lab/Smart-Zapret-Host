"""Run against the source tree or set APP_DIR to the extracted Linux package."""
import os
from pathlib import Path
import shutil
import sys
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

sys.path.insert(0, os.environ.get("APP_DIR", str(Path(__file__).parent / "app")))
import core
import session


class Settings(unittest.TestCase):
    def setUp(self):
        directory = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, directory)
        env = patch.dict(os.environ, XDG_CONFIG_HOME=directory)
        env.start()
        self.addCleanup(env.stop)

    def test_roundtrip(self):
        self.assertEqual(core.load(), core.DEFAULTS)
        for theme in core.THEMES:
            for color in core.ACCENTS:
                prefs = dict(theme=theme, accent=color, service="zapret")
                core.save(prefs)
                self.assertEqual(core.load(), dict(prefs, scale="90%"))
        for scale in core.SCALES:
            core.save(dict(prefs, scale=scale))
            self.assertEqual(core.load()["scale"], scale)
        core.save({"theme": [], "accent": "bad", "service": "../other"})
        self.assertEqual(core.load(), core.DEFAULTS)
        core.config_path().write_text("{")
        self.assertEqual(core.load(), core.DEFAULTS)

    @unittest.skipUnless(os.environ.get("DISPLAY") or sys.platform == "win32", "no display")
    def test_panel(self):
        import ui
        root = ui.tk.Tk()
        self.addCleanup(root.destroy)
        if sys.platform == "win32":
            root.withdraw()
        errors = []
        root.report_callback_exception = lambda *exc: errors.append(exc)
        with patch.object(core, "probe", return_value=("systemd", "active", "")), \
             patch.object(core, "logs", return_value="sample journal"), \
             patch.object(core, "change", return_value=(True, "ok")) as action:
            panel = ui.Panel(root, core.load())

            def wait():
                limit = time.monotonic() + 4
                while (panel.busy or panel.timer) and time.monotonic() < limit:
                    root.update()
                    time.sleep(.015)
                self.assertFalse(panel.busy)
                self.assertIsNone(panel.timer)
                self.assertFalse(errors, errors)

            wait()
            self.assertEqual(ui.ui_scale("90%", 1280, 743), .9)
            self.assertEqual(ui.ui_scale("80%", 3840, 2160), .8)
            self.assertEqual(ui.ui_scale("110%", 672, 399), .7)
            with patch.object(session, "available", return_value=True):
                for scale in core.SCALES:
                    panel.choose("scale", scale)
                    for page in [3, 0]:
                        panel.navigate(page)
                        root.update()
                        for x, y, x2, y2, _ in panel.targets:
                            self.assertTrue(0 <= x < x2 <= max(960, panel.canvas.winfo_width()/panel.s)+1)
                            self.assertTrue(0 <= y < y2 <= max(570, panel.canvas.winfo_height()/panel.s)+1)
                self.assertEqual(panel.settings["scale"], "110%")
            self.assertEqual(panel.service[2], "active")
            panel.targets[-1][-1]()
            wait()
            action.assert_called_once_with("zapret2", "stop", gui=True)
            panel.navigate(1)
            panel.navigate(2)
            wait()
            self.assertEqual(panel.output.get("1.0", "end-1c"), "sample journal")
            panel.navigate(3)
            panel.choose("theme", "Хвоя")
            panel.choose("accent", "Мята")
            wait()
            self.assertEqual(panel.palette, panel.colors())
            self.assertEqual(core.load()["theme"], "Хвоя")
            panel.choose("service", "zapret")
            wait()
            self.assertEqual(panel.service[0], "zapret")
            panel.navigate(0)
            for state in core.STATE:
                panel.service = ("zapret", "systemd", state, "sample")
                panel.draw()


class Access(unittest.TestCase):
    def test_scoped_session(self):
        access = session.Session()
        proc = Mock()
        proc.poll.return_value = None
        with patch.object(session, "available", return_value=True), \
             patch.object(session, "clock", return_value=100) as now, \
             patch.object(session, "read_byte", side_effect=[b"R", b"S", b"S", b"S"]), \
             patch.object(session.subprocess, "Popen", return_value=proc) as prompt:
            self.assertTrue(access.unlock("zapret2")[0])
            self.assertEqual(access.remaining("zapret2"), 900)
            self.assertEqual(access.remaining("zapret"), 0)
            for operation in ("start", "restart", "stop"):
                self.assertEqual(access.command("zapret2", operation)[0], 0)
            with self.assertRaises(ValueError):
                access.command("zapret2", "enable")
            now.return_value = 1001
            self.assertNotEqual(access.command("zapret2", "start")[0], 0)
            prompt.assert_called_once()
            self.assertEqual(proc.stdin.write.call_count, 3)
            proc.stdin.close.assert_called_once()
            self.assertIsNone(access.process)

    def test_cancel(self):
        access = session.Session()
        with patch.object(session, "available", return_value=True), \
             patch.object(session, "read_byte", return_value=b""), \
             patch.object(session.subprocess, "Popen") as prompt:
            self.assertFalse(access.unlock("zapret")[0])
            prompt.assert_called_once()
            self.assertIsNone(access.process)
            with self.assertRaises(ValueError):
                access.unlock("unrelated")

    def test_no_retry_after_failure(self):
        access = Mock()
        access.command.return_value = (1, "", "expired")
        with patch.object(core, "probe", return_value=("systemd", "active", "")), \
             patch.object(core, "binary", return_value="/usr/bin/systemctl"), patch.object(core, "run") as run:
            self.assertEqual(core.change("zapret2", "stop", gui=True, session=access), (False, "expired"))
            run.assert_not_called()


class Services(unittest.TestCase):
    def test_whitelist(self):
        with self.assertRaises(ValueError):
            core.service_cmd("systemd", "other", "start")
        with self.assertRaises(ValueError):
            core.change("zapret", "disable")

    def test_auto(self):
        with patch.object(core, "probe", side_effect=[("systemd", "inactive", ""), ("systemd", "active", "")]):
            self.assertEqual(core.detect()[0], "zapret")

    @patch.object(core, "binary", return_value="/bin/systemctl")
    @patch.object(Path, "is_dir", return_value=True)
    def test_systemd(self, *_):
        with patch.object(core, "run") as run:
            run.return_value = (4, "LoadState=not-found\nActiveState=inactive", "")
            self.assertEqual(core.detect()[2], "missing")
            self.assertFalse(core.change("zapret2", "start")[0])
            run.side_effect = [(0, "ActiveState=inactive\nLoadState=loaded", ""), (0, "", ""),
                               (0, "ActiveState=active\nLoadState=loaded", "")]
            self.assertTrue(core.change("zapret2", "start")[0])
            self.assertEqual(run.call_args_list[-2].args[0], ["/bin/systemctl", "start", "zapret2.service"])

    @patch.object(Path, "is_file", return_value=True)
    @patch.object(os, "access", return_value=True)
    def test_init(self, *_):
        with patch.object(core, "binary", side_effect=lambda n: "/sbin/rc-service" if n=="rc-service" else None), \
             patch.object(core, "run", return_value=(3, "stopped", "")) as run:
            self.assertEqual(core.probe("zapret")[:2], ("OpenRC", "inactive"))
            run.assert_called_once_with(["/sbin/rc-service", "zapret", "status"])
        with patch.object(core, "binary", return_value=None), patch.object(core, "run", return_value=(0, "", "")):
            self.assertEqual(core.probe("zapret")[:2], ("SysV", "active"))
        with patch.object(core, "binary", side_effect=lambda n: "/bin/sv" if n=="sv" else None), \
             patch.object(core, "runit_path", return_value="/var/service/zapret"), \
             patch.object(core, "run", return_value=(0, "run: zapret", "")):
            self.assertEqual(core.probe("zapret")[:2], ("runit", "active"))

    def test_denied(self):
        with patch.object(core, "probe", return_value=("systemd", "active", "")), \
             patch.object(core, "binary", return_value="/bin/systemctl"), \
             patch.object(core, "run", return_value=(1, "", "denied")):
            self.assertEqual(core.change("zapret", "stop"), (False, "denied"))


if __name__ == "__main__":
    unittest.main(verbosity=2)
