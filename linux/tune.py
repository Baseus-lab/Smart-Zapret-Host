"""User-scoped Linux AutoTune V2. No service changes or privileged operations."""
import contextlib, hashlib, http.client, ipaddress, json, os, socket, ssl
import subprocess, sys, tempfile, time, threading
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import core

ROOT=Path(__file__).resolve().parent
MODES={'fast':(60,3),'standard':(120,6),'deep':(180,9)}
NAMES=['record1','s1','recordS','sS','s2','recordSplit','d1','dS','d2']
SITES={'YT':('www.youtube.com','/generate_204'),'TG Web':('web.telegram.org','/'),
       't.me':('t.me','/'),'Discord':('discord.com','/')}
CHECKS={'RU':('ya.ru','/'),'Steam':('store.steampowered.com','/')}
FILES={'CF':('speed.cloudflare.com','/__down?bytes=262144'),'OVH':('proof.ovh.net','/files/1Mb.dat')}
MARKS=(1,8,16,20,32,64,128,256)
def catalog():
    raw=(ROOT/'catalog.json').read_bytes()
    if hashlib.sha256(raw).hexdigest()!='b93161001c734e5f4beae7a9c2f8166f277d87d6a7918cacbfecea9e9da70ef2':
        raise ValueError('Не совпадает SHA-256 каталога')
    return json.loads(raw)['recipes']

def network():
    h=hashlib.sha256()
    for name in ('/proc/net/route','/proc/net/ipv6_route','/proc/net/if_inet6','/etc/resolv.conf'):
        try:
            for row in Path(name).read_text().splitlines():
                p=row.split()
                if name.endswith('ipv6_route'): p=p[:6]+p[8:]
                if name.endswith('/route'): p=p[:4]+p[6:]
                h.update(str(p).encode())
        except OSError: pass
    return h.hexdigest()[:24]

def cache(key):
    return core.config_path().parent/('tune-'+key+'.json')
def saved(key):
    try:
        v=json.loads(cache(key).read_text())
        if v['id'] in NAMES+['direct'] and 0<=time.time()-v['at']<604800:
            return v['id']
    except (OSError,ValueError,TypeError,KeyError): pass

def save(key,name):
    f=cache(key)
    f.parent.mkdir(exist_ok=True,parents=True)
    with tempfile.NamedTemporaryFile('w',dir=f.parent,delete=False) as t:
        json.dump({'id':name,'at':time.time()},t)
        t.flush()
        os.fsync(t.fileno())
    os.replace(t.name,f)

@contextlib.contextmanager
def proxy(name,port=0,watch=None):
    if name=='direct':
        yield 0
        return
    if name not in NAMES: raise ValueError('Профиль вне каталога')
    if not port:
        with socket.socket() as s:
            s.bind(('127.0.0.1',0))
            port=s.getsockname()[1]
    args=catalog()[name]['implementations']['ciadpi']['argv']
    p=subprocess.Popen([str(ROOT/'ciadpi'),'-i127.0.0.1','-p'+str(port)]+args,
                       stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    try:
        for i in range(40):
            if p.poll() is not None: raise RuntimeError('ciadpi не запустился, проверьте порт')
            try:
                with socket.create_connection(('127.0.0.1',port),.1): break
            except OSError: time.sleep(.025)
        else: raise RuntimeError('ciadpi не готов')
        if p.poll() is not None: raise RuntimeError('ciadpi завершён')
        if watch is not None:watch.append(p)
        yield port
    finally:
        if p.poll() is None:
            p.terminate()
            try: p.wait(1)
            except subprocess.TimeoutExpired: p.kill(); p.wait()

def resolve(host):
    code='import socket,sys;print(*[i[4][0] for i in socket.getaddrinfo(sys.argv[1],443,0,socket.SOCK_STREAM)])'
    try:
        r=subprocess.run([sys.executable,'-I','-c',code,host],timeout=3,capture_output=True,text=True)
        a=[ipaddress.ip_address(s) for s in r.stdout.split()]
        return [next((ip for ip in a if ip.version==v and ip.is_global and not ip.is_multicast),None) for v in (4,6)]
    except (ValueError,OSError,subprocess.TimeoutExpired): return [None,None]

def socks(s,ip):
    def read(n):
        b=b''
        while len(b)<n:
            part=s.recv(n-len(b))
            if not part: raise ConnectionError('SOCKS EOF')
            b+=part
        return b
    s.sendall(bytes([5,1,0]))
    if read(2)!=bytes([5,0]): raise ConnectionError('SOCKS auth')
    s.sendall(bytes([5,1,0,1 if ip.version==4 else 4])+ip.packed+bytes([1,187]))
    r=read(4)
    if r[:2]!=bytes([5,0]): raise ConnectionError('SOCKS '+str(r[1]))
    read({1:4,4:16}[r[3]]+2)

def timeout_code(stage,n):
    if stage=='BODY' and 16384<=n<=20480:return 'STALL_16_20_KIB'
    if stage=='BODY' and 1024<=n<=2048:return 'STALL_1_2_KIB'
    return stage+'_TIMEOUT'

def probe(label,target,ip,port,live):
    host,path=target
    start=time.monotonic()
    elapsed=lambda:int(1000*(time.monotonic()-start))
    stage='TCP'
    n=0
    marks=[]
    def result(status,ok=False):
        info=(' %d Б '%n+'/'.join(map(str,marks+['–']*(8-len(marks)))) if label in FILES else '')
        return ok,status+info,elapsed()
    try:
        if not live():return result('NOT_TESTED')
        with socket.create_connection(('127.0.0.1',port) if port else (str(ip),443),3) as raw:
            if port:
                stage='SOCKS'
                socks(raw,ip)
            stage='TLS'
            with ssl.create_default_context().wrap_socket(raw,server_hostname=host) as s:
                stage='HTTP'
                if label in FILES:path+=('&' if '?' in path else '?')+'probe='+str(time.time_ns())
                s.sendall(('GET '+path+' HTTP/1.1\r\nHost: '+host+'\r\nAccept-Encoding: identity\r\nConnection: close\r\n\r\n').encode())
                with http.client.HTTPResponse(s) as resp:
                    resp.begin()
                    if label not in FILES:return result(str(resp.status),200<=resp.status<400)
                    if resp.status!=200 or resp.getheader('Content-Encoding','identity')!='identity' or resp.getheader('Content-Type','').startswith('text/'):
                        return result('BAD_OBJECT '+str(resp.status))
                    stage='BODY'
                    while n<262144:
                        if not live() or elapsed()>10000:return result('INCONCLUSIVE')
                        b=resp.read1(min(8192,262144-n))
                        if not b:return result('SHORT')
                        n+=len(b)
                        while len(marks)<8 and n>=1024*MARKS[len(marks)]:marks.append(elapsed())
                    return result('OK',True)
    except ssl.SSLCertVerificationError:return result('CERT_ERROR')
    except (socket.timeout,TimeoutError):return result(timeout_code(stage,n))
    except ConnectionResetError:return result('TCP_RST')
    except (OSError,http.client.HTTPException,KeyError,ValueError) as e:return result(stage+' '+type(e).__name__)

def eligible(hits,loads,veto):
    return not veto and loads>=2 and sum(n>=2 for n in hits.values())>=2

def choose(scores,current):
    best=max(scores,key=scores.get,default=None)
    if current in scores and scores[best]<scores[current]+8:return current
    return best

def tune(mode,stop,emit):
    if os.getuid()==0:raise ValueError('Запускайте от обычного пользователя')
    catalog()
    seconds,count=MODES[mode]
    end=time.monotonic()+seconds
    key=network()
    previous=saved(key)
    live=lambda:not stop.is_set() and time.monotonic()<end
    sites={**SITES,**CHECKS,**FILES}
    emit('AutoTune V2 · '+mode+' · 1/8/16/20/32/64/128/256 КиБ · исходная сеть включает активные службы')
    scores={}
    baseline=set()
    reference=None
    with ThreadPoolExecutor(12) as pool:
        ips=dict(zip(sites,pool.map(resolve,[v[0] for v in sites.values()])))
        for k,a in ips.items():
            if live() and not any(a):ips[k]=resolve(sites[k][0])
            for i,v in enumerate((4,6)):
                if not ips[k][i]:emit(k+' IPv'+str(v)+' · DNS нет адреса')
        if not any(any(a) for a in ips.values()):emit('DNS · нет доступных адресов');return
        order=NAMES[:count]
        if previous in order:order.remove(previous);order.insert(0,previous)
        for name in ['direct']+order:
            if network()!=key:emit('NETWORK_CHANGED · профиль сохранён без изменений');return
            if not live():break
            emit('▶ '+name)
            hits=dict.fromkeys(SITES,0)
            paths={}
            loads=0
            worst=0
            veto=False
            candidate_ref=reference
            rounds=0
            with proxy(name) as port:
                for trial in range(3):
                    if trial==2 and name!='direct' and not any(hits.values()):break
                    if not live() or network()!=key:break
                    tasks={(k,ip.version):pool.submit(probe,k,sites[k],ip,port,live)
                           for k in {**SITES,**CHECKS} for ip in ips[k] if ip}
                    rounds+=1
                    good=set()
                    for path,f in tasks.items():
                        ok,status,ms=f.result()
                        k,v=path
                        emit('%s IPv%d · %s · %d мс'%(k,v,status,ms))
                        if status.split()[0]=='CERT_ERROR':veto=True
                        if ok:
                            good.add(k)
                            paths[path]=paths.get(path,0)+1
                            if k in SITES:worst=max(worst,ms)
                    for k in hits:hits[k]+=int(k in good)
                    if veto or not live():break
                    if not good.intersection(SITES) and name!='direct':continue
                    targets=[candidate_ref] if candidate_ref else [(k,a) for k in FILES for a in ips[k] if a]
                    for k,ip in targets:
                        if not live():break
                        ok,status,ms=probe(k,sites[k],ip,port,live)
                        emit('%s IPv%d · %s · %d мс'%(k,ip.version,status,ms))
                        if status.split()[0]=='CERT_ERROR':veto=True;break
                        if ok:
                            candidate_ref=(k,ip)
                            loads+=1
                            break
                    if veto:break
            if network()!=key:emit('NETWORK_CHANGED · результат отброшен');return
            if not live():emit('CANCELLED' if stop.is_set() else 'INCONCLUSIVE · лимит времени');break
            passed={p for p,n in paths.items() if n>=2}
            if name=='direct':
                baseline=passed
                reference=candidate_ref
            missing=baseline-passed
            if missing:emit('Регрессия · '+str(sorted(missing)))
            veto=veto or bool(missing)
            value=int(subprocess.check_output([str(ROOT/'score'),str(sum(hits.values())),'12',str(loads),str(worst),str(int(veto))],timeout=2))
            valid=eligible(hits,loads,veto)
            emit(name+' · '+str(value)+'/100 · '+' · '.join('%s %d/%d'%(k,n,rounds) for k,n in hits.items())+
                 ' · 256 КиБ %d/3 · '%loads+('подтверждён' if valid else 'отклонён'))
            if valid:scores[name]=value
    if stop.is_set():emit('Отмена · без сохранения');return
    if network()!=key:emit('NETWORK_CHANGED');return
    if not live():emit('Лимит времени · неполный отчёт, без сохранения');return
    winner=choose(scores,previous or 'direct')
    if winner is None:emit('Нет подтверждённого профиля · без изменений');return
    save(key,winner)
    emit('Рекомендация · '+winner+' · '+str(scores[winner])+'/100 · '+('исходная сеть' if winner=='direct' else 'доступен локальный запуск SOCKS5'))

def serve(stop,emit):
    if os.getuid()==0:raise ValueError('Запускайте от обычного пользователя')
    key=network()
    name=saved(key)
    if name in (None,'direct'):emit('Для этой сети нет подтверждённой замены');return
    watch=[]
    with proxy(name,1088,watch) as port:
        emit(name+' · SOCKS5 127.0.0.1:1088 · укажите в приложении. Стоп для отключения.')
        while not stop.wait(.5):
            if watch[0].poll() is not None:emit('ciadpi завершён');break
            if key!=network():emit('NETWORK_CHANGED');break
    emit('SOCKS5 остановлен')
