import os, unittest,tempfile,threading,ipaddress,socket
from unittest.mock import patch
from contextlib import nullcontext
import tune
class Test(unittest.TestCase):
    def test_selection(self):
        self.assertEqual(tune.choose({'a':73,'b':80},'a'),'a')
        self.assertEqual(tune.choose({'a':72,'b':80},'a'),'b')
        self.assertFalse(tune.eligible({'yt':3},3,False))
        self.assertFalse(tune.eligible({'yt':3,'tg':2},1,False))
        self.assertFalse(tune.eligible({'yt':3,'tg':2},3,True))
        self.assertTrue(tune.eligible({'yt':3,'tg':2},2,False))
        self.assertEqual(tune.timeout_code('BODY',1373),'STALL_1_2_KIB')
        self.assertEqual(tune.timeout_code('BODY',18000),'STALL_16_20_KIB')
    def test_cycle(self):
        stop=threading.Event()
        def probe(k,t,i,p,live):
            return (p=='record1' or k in tune.CHECKS or k in tune.FILES,'OK',200)
        with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,XDG_CONFIG_HOME=d),patch('tune.resolve',return_value=[ipaddress.ip_address('192.0.2.5'),None]),patch('tune.probe',probe),patch('tune.proxy',nullcontext),patch('tune.network',return_value='net') as net,patch('os.getuid',return_value=1000):
            tune.tune('fast',stop,lambda s:None)
            self.assertEqual(tune.saved('net'),'record1')
            self.assertIsNone(tune.saved('other'))
            with patch('tune.save') as save:
                tune.tune('fast',stop,lambda s:stop.set())
                save.assert_not_called()
                stop.clear()
                net.side_effect=['net','other']
                tune.tune('fast',stop,lambda s:None)
                save.assert_not_called()
    def test_process(self):
        for name in tune.NAMES:
            with tune.proxy(name) as port:
                with socket.create_connection(('127.0.0.1',port),1) as s:
                    s.sendall(bytes([5,1,0]))
                    self.assertEqual(s.recv(2),bytes([5,0]))
            with self.assertRaises(OSError):socket.create_connection(('127.0.0.1',port),1)
