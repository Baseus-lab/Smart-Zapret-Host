"""Exercise the actual relay on a socket pair with private loopback endpoints."""
import ctypes as c
import socket as s
import struct
import threading
import time
import sys
lib = c.CDLL("./relay-test.so")
def var(key): return c.c_int.in_dll(lib,key)
metrics = (c.c_uint * 8).in_dll(lib,"smart_fast")
settings = b"""tunnel:
  mtu: 1400
misc:
  task-stack-size: 81920
socks5:
  address: 127.0.0.1
  port: 1080
  udp: udp
"""
var("smart_fast_enabled").value = 1
tun, host = s.socketpair(s.AF_UNIX, s.SOCK_DGRAM)
tun.setblocking(False)
host.settimeout(2)
results=[]
def worker():
    results.append(lib.hev_socks5_tunnel_main_from_str(settings,len(settings),tun.fileno()))
t=threading.Thread(target=worker,daemon=True)
t.start()
time.sleep(.12)
def packet(v6,port,body):
    udp=struct.pack("!HHHH",port,443,len(body)+8,0)+body
    if v6:
        return struct.pack("!IHBB16s16s",6<<28,len(udp),17,64,
            s.inet_pton(s.AF_INET6,"fd00::1"),s.inet_pton(s.AF_INET6,"2001:db8::8"))+udp
    return struct.pack("!BBHHHBBH4s4s",69,0,len(udp)+20,1,0,64,17,0,
        s.inet_aton("10.10.10.10"),s.inet_aton("203.0.113.8"))+udp
try:
    for v6 in (False,True):
        echo=s.socket(s.AF_INET6 if v6 else s.AF_INET,s.SOCK_DGRAM)
        echo.bind(("::1" if v6 else "127.0.0.1",0))
        echo.settimeout(2)
        var("test_echo_port").value=echo.getsockname()[1]
        initial=(bytes.fromhex("d06b3343cf") if v6 else bytes.fromhex("c000000001"))+bytes(1195)
        def request(data):
            host.send(packet(v6,40001,data))
            r,peer=echo.recvfrom(2048)
            assert r==data
            return peer
        peer=request(initial)
        for i in range(72):
            if v6 and i==12: time.sleep(1.15)
            payload=bytes([i])*1200
            echo.sendto(payload,peer)
            reply=host.recv(2048)
            # During the intentional pause lwIP also sends IPv6 neighbour solicitations.
            for _ in range(4):
                if not (len(reply)>=64 and reply[0]>>4==6 and reply[6]==58 and reply[40]==135):
                    break
                reply=host.recv(2048)
            pos=40 if v6 else 20
            assert reply[6 if v6 else 9]==17
            assert reply[pos:pos+4]==struct.pack("!HH",443,40001)
            assert reply[pos+8:]==payload
        assert request(bytes(222))==peer
        echo.close()
    assert list(metrics[:3])==[2,0,0] and metrics[7]==2, list(metrics)
    assert c.c_uint64.in_dll(lib,"smart_fast_bytes").value==2*72*1200
    families = (c.c_uint * 6).in_dll(lib,"smart_udp_ip")
    assert list(families)[0:2]==[1,1] and list(families)[3:5]==[1,1],list(families)
    print("IPv4/IPv6 UDP counters passed",flush=True)
    bins=list((c.c_uint * 5).in_dll(lib,"smart_receive_hist"))
    assert sum(bins[:4])==2 and sum(bins[1:4])>=1 and bins[4]>=1, bins
    print("A30 measured two receive windows with a real pause",bins,flush=True)
    var("fail_setup").value=1
    host.send(packet(True,40003,initial))
    for _ in range(40):
        if metrics[1]: break
        time.sleep(.025)
    assert metrics[1]==1, list(metrics)
    host.send(packet(True,40004,bytes(1200)))
    time.sleep(.08)
    assert metrics[1]==1
finally:
    print("Fast path counters",list(metrics),flush=True)
    lib.hev_socks5_tunnel_quit()
    t.join(3)
assert results==[0], results
print("Fast UDP: IPv4 and IPv6 relay, endpoint reuse, fallback, exclusion and shutdown passed")
