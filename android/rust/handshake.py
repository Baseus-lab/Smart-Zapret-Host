"""Loopback-free TLS compatibility test with ephemeral keys and in-memory BIOs."""
import ctypes as c
import ssl,sys
split=c.CDLL(sys.argv[1]).part_tls
split.argtypes=[c.c_void_p,c.c_size_t,c.c_ssize_t,c.c_long]
split.restype=c.c_int
for ver in [ssl.TLSVersion.TLSv1_2,ssl.TLSVersion.TLSv1_3]:
    server=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    server.load_cert_chain(sys.argv[2],sys.argv[3])
    client=ssl.create_default_context(cafile=sys.argv[2])
    client.minimum_version=client.maximum_version=ver
    ci,co,si,so=[ssl.MemoryBIO() for _ in range(4)]
    a=client.wrap_bio(ci,co,server_hostname='example.org')
    b=server.wrap_bio(si,so,server_side=True)
    for step in range(10):
        try:a.do_handshake()
        except ssl.SSLWantReadError:pass
        data=co.read()
        if step==0:
            pos=data.index(b'example.org')-5+1
            buf=c.create_string_buffer(data,len(data)+5)
            assert split(buf,len(buf),len(data),pos)==5
            data=buf.raw
        si.write(data)
        try:b.do_handshake()
        except ssl.SSLWantReadError:pass
        ci.write(so.read())
        if a.version() and b.version():break
    assert a.version() and a.version()==b.version()
    a.write(b'ping')
    si.write(co.read())
    assert b.read(4)==b'ping'
    print(a.version(),'OK')
