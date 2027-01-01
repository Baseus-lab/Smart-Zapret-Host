import os,sys,unittest,tempfile
sys.path.insert(0,os.environ.get("APP_DIR",os.path.join(os.path.dirname(__file__),"app")))
from unittest.mock import patch, Mock
import core,ui
class Palette(unittest.TestCase):
 def test_color(self):
  with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,XDG_CONFIG_HOME=d):
   for c in ["#1AbB94","#000000","#FFFFFF",*core.ACCENTS]:
    core.save(dict(core.DEFAULTS,accent=c))
    p=ui.Panel.__new__(ui.Panel)
    p.settings=core.load()
    self.assertEqual(p.settings['accent'],c)
    self.assertEqual(len(p.colors()[-1]),7)
   for c in ["#GGHHII","#12345","red","#11223300"]:
    core.save(dict(core.DEFAULTS,accent=c))
    self.assertEqual(core.load(),core.DEFAULTS)
 def test_cancel(self):
  p=Mock(settings=core.DEFAULTS.copy())
  with patch.object(ui.colorchooser,"askcolor",return_value=(None,None)):
   ui.Panel.custom_color(p)
   p.choose.assert_not_called()
  with patch.object(ui.colorchooser,"askcolor",return_value=((51,34,170),"#3322aa")):
   ui.Panel.custom_color(p)
   p.choose.assert_called_once_with("accent","#3322AA")
