"""Synthetic TUN, ordinary loopback SOCKS server, no Internet connection."""
import ctypes as c
import socket as s
import struct
import threading
import time
lib = c.CDLL("./relay-test.so")
metrics = (c.c_uint * 9).in_dll(lib, "smart_setup")
server=s.socket()
server.bind(("127.0.0.1",0))
server.listen(4)
server.settimeout(3)
config=("""tunnel:
  mtu: 1400
misc:
  task-stack-size: 81920
socks5:
  address: 127.0.0.1
  port: %d
  udp: udp
"""%server.getsockname()[1]).encode()
tun, host=s.socketpair(s.AF_UNIX,s.SOCK_DGRAM)
tun.setblocking(False)
host.settimeout(3)
results=[]
def worker():
    results.append(lib.hev_socks5_tunnel_main_from_str(config,len(config),tun.fileno()))
def packet(port,seq,ack,flags,payload=b""):
    tcp=struct.pack("!HHIIBBHHH",port,443,seq,ack,80,flags,32000,0,0)+payload
    ip=struct.pack("!BBHHHBBH4s4s",69,0,20+len(tcp),1,0,64,6,0,
        s.inet_aton("10.10.10.10"),s.inet_aton("203.0.113.8"))
    host.send(ip+tcp)
def get(sock,n):
    b=sock.recv(n,s.MSG_WAITALL)
    assert len(b)==n,b
    return b
def start(port):
    packet(port,100,0,2)
    while True:
        reply=host.recv(2048)
        if reply[0]==69 and reply[9]==6 and reply[20:24]==struct.pack("!HH",443,port) and reply[33]&2: break
    ack=(struct.unpack_from("!I",reply,24)[0]+1)&0xffffffff
    packet(port,101,ack,16)
    conn,_=server.accept()
    conn.settimeout(3)
    assert get(conn,3)==bytes.fromhex("050100")
    conn.sendall(bytes.fromhex("0500"))
    assert get(conn,10)==bytes.fromhex("05010001cb00710801bb")
    return conn,ack
def response(conn,ok):
    conn.sendall(bytes((5,0 if ok else 4,0,1))+bytes(6))
def wait_for(i):
    for _ in range(100):
        if metrics[i]: return
        time.sleep(.01)
    raise AssertionError(list(metrics))
t=threading.Thread(target=worker,daemon=True)
t.start()
time.sleep(.12)
try:
    with start(40401)[0] as empty:
        response(empty,False)
        time.sleep(.08)
        assert not any(metrics),list(metrics)
    c1,a=start(40402)
    with c1:
        packet(40402,101,a,24,b"one")
        time.sleep(.08)
        response(c1,True)
        assert get(c1,3)==b"one"
        wait_for(0)
        packet(40402,104,a,24,b"two")
        assert get(c1,3)==b"two"
    c2,a=start(40403)
    with c2:
        packet(40403,101,a,24,b"waiting")
        time.sleep(3.12)
        response(c2,False)
        wait_for(5)
    assert list(metrics)==[1,0,0,0,0,1,0,0,0],list(metrics)
    paced = c.c_uint.in_dll(lib,"smart_paced")
    def burst(port,ok):
        sock,ack=start(port)
        with sock:
            packet(port,101,ack,24,b"x")
            time.sleep(.025)
            response(sock,ok)
            if ok: assert get(sock,1)==b"x"
            else:
                try: assert sock.recv(1)==b""
                except ConnectionResetError: pass
    for i in range(3): burst(40410+i,False)
    assert paced.value==0
    burst(40413,False)
    assert paced.value==1, paced.value
    burst(40414,True)
    burst(40415,False)
    assert paced.value==1, paced.value
    print("Repeated failure pacing and recovery passed")
finally:
    print("Queue counters",list(metrics),flush=True)
    lib.hev_socks5_tunnel_quit()
    t.join(3)
assert results==[0],results
print("TCP queue: empty, early bytes, established connection and delayed failure passed")
