"""Offline v1.1 validation. No subprocess, capture or profile activation."""
import argparse, hashlib, json, sys, tempfile
from pathlib import Path
from copy import deepcopy
PIN = 'b93161001c734e5f4beae7a9c2f8166f277d87d6a7918cacbfecea9e9da70ef2'
BASE = ['blobs.lua','zapret-lib.lua','zapret-antidpi.lua']
EXTRA = {'retry':'wssize-retry.lua','compensate':'wssize-compensate.lua','upgrade':'quic-upgrade.lua'}
PREFIX = '--lua-init=@%LUA%'
CAPS = {'fast':2,'standard':3,'deep':4}
HAND = {'winws2':['--wf-tcp-out=443','--wf-tcp-in=443','--filter-tcp=443','--ipset=%LISTS%{probe_ipset}'],
        'nfqws1':['--filter-tcp=443','--ipset={probe_ipset}']}
def require(ok, msg):
    if not ok: raise ValueError(msg)
def unique(pairs):
    out = dict(pairs)
    require(len(out)==len(pairs),'duplicate key')
    return out
def tokens(a):
    return type(a) is list and all(type(t) is str and t.startswith('-') and t.isascii() and t.isprintable() and ' ' not in t and not t.startswith('--lua-init') for t in a)
def lua_file(root, name, hashes):
    folder=root/'lua'
    path=folder/name
    require(not folder.is_symlink() and not path.is_symlink() and path.is_file() and path.resolve().parent==folder.resolve(),'missing or linked Lua '+name)
    blob=path.read_bytes()
    require(any(hashlib.sha256(b).hexdigest()==hashes[name] for b in (blob,blob.replace(b'\r\n',b'\n'),blob.replace(b'\r\n',b'\n').replace(b'\n',b'\r\n'))),'Lua digest '+name)
def check(c):
    require(c['version']=='1.1' and c['policy']['risk_caps']==CAPS,'version/policy')
    require(c['base']['winws2']==[PREFIX+n for n in BASE],'base init')
    require(set(c['lua_sha256'])==set(BASE+list(EXTRA.values())),'Lua whitelist')
    rec=c['recipes']; seen=set()
    for name,g in c['groups'].items():
        ids=g['candidates']
        require(type(ids) is list and 12<=len(ids)<=32 and ids[0]=='direct' and len(set(ids))==len(ids),'group '+name)
        risk=[rec[k]['risk'] for k in ids]
        require(risk==sorted(risk),'risk order')
        seen.update(ids)
        if name=='discord':
            require(all(rec[k]['scope'] in ('tls','any') for k in ids),'Discord UDP')
            require(all(tokens(a) and not any('udp' in t.lower() for t in a) for a in g['media']['selectors'].values()),'media selector')
    require(seen==set(rec),'unreferenced')
    for key,r in rec.items():
        require('init' not in r and set(r['implementations'])==set(c['base']),'recipe fields')
        for eng,v in r['implementations'].items():
            if eng=='winws2' and key in EXTRA:
                require(v.get('init')==[PREFIX+EXTRA[key]],'init '+key)
            else: require('init' not in v,'unexpected init '+key)
            status=v['status']
            require(status in ('mapped','unsupported','[CHECK]'),'status')
            if status=='unsupported':
                require('argv' not in v,'unsupported argv')
                continue
            args=v['argv']
            require(tokens(args) and bool(args)==(key not in ('direct','quicBase')),'argv '+key)
            if args:
                scope=r['scope']
                sel=c['selectors'][eng].get(scope)
                require(v.get('requires_selector') is True and tokens(sel) and (sel or eng=='ciadpi'),'selector '+eng+' '+scope)
                if scope=='handshake':
                    require(sel==HAND[eng] and status=='[CHECK]','handshake '+eng)
                if scope=='tls':
                    require(not any('udp' in t.lower() for t in args+sel),'TLS UDP')
def validate(raw,root=Path('.')):
    obj=json.loads(raw.decode('utf-8'),object_pairs_hook=unique)
    check(obj)
    require(hashlib.sha256(raw).hexdigest()==PIN,'PIN mismatch')
    for name in BASE+list(EXTRA.values()): lua_file(Path(root),name,obj['lua_sha256'])
    return obj
def tests(obj,raw):
    def reject(label,fn,reason):
        try: fn()
        except ValueError as exc:
            if reason not in str(exc): raise
            print('REJECT',label,'-',exc)
            return
        raise RuntimeError('accepted '+label)
    def trial(label,mut,reason):
        c=deepcopy(obj)
        mut(c)
        reject(label,lambda:check(c),reason)
    for x in ('bad',[None],[PREFIX+'../blobs.lua'],[PREFIX+'blobs.lua'],[PREFIX+EXTRA['retry']+' --new'],[]):
        trial('bad init '+repr(x),lambda c:c['recipes']['retry']['implementations']['winws2'].update(init=x),'init retry')
    trial('missing CHECK selector',lambda c:c['selectors']['winws2'].pop('handshake'),'selector winws2 handshake')
    trial('no inbound',lambda c:c['selectors']['winws2']['handshake'].remove('--wf-tcp-in=443'),'handshake winws2')
    trial('no mapped selector',lambda c:c['selectors']['winws2'].pop('tls'),'selector winws2 tls')
    trial('voice crossover',lambda c:c['groups']['discord']['candidates'].append('quicZero'),'Discord UDP')
    reject('tampered bytes',lambda:validate(raw+b' '),'PIN mismatch')
    with tempfile.TemporaryDirectory() as tmp:
        reject('missing Lua',lambda:lua_file(Path(tmp),EXTRA['retry'],obj['lua_sha256']),'missing or linked')
def review_lua(raw,root,path,apply):
    # A review may change six Lua digests only. Never re-pin arbitrary JSON.
    require(hashlib.sha256(raw).hexdigest()==PIN,'old catalog PIN mismatch')
    c=json.loads(raw.decode('utf-8'),object_pairs_hook=unique)
    check(c)
    for name in BASE+list(EXTRA.values()):
        f=root/'lua'/name
        require(not f.parent.is_symlink() and f.is_file() and not f.is_symlink(),'linked or missing Lua')
        b=f.read_bytes()
        old=c['lua_sha256'][name]
        normal=b.replace(b'\r\n',b'\n')
        if old in {hashlib.sha256(x).hexdigest() for x in (normal,normal.replace(b'\n',b'\r\n'))}: continue
        new=hashlib.sha256(normal).hexdigest()
        print(name,old,'->',new)
        c['lua_sha256'][name]=new
    data=(json.dumps(c,ensure_ascii=False,indent=2)+'\n').encode('utf-8')
    pin=hashlib.sha256(data).hexdigest()
    print('Proposed PIN',pin)
    if apply is None:return
    require(apply==pin and pin!=PIN,'supply the reviewed new PIN')
    require(path.resolve()==(root/'shared/catalog.json').resolve(),'catalog path')
    py=Path(__file__).resolve()
    require(py==(root/'shared/validate_catalog.py').resolve(),'validator path')
    cs=root/'src/Winws2Adapter.cs'
    changes=[(path,data)]
    for f in (py,cs):
        content=f.read_bytes()
        require(content.count(PIN.encode())==1,'PIN occurrence '+str(f))
        changes.append((f,content.replace(PIN.encode(),pin.encode())))
    for f,new in changes:
        tmp=f.with_suffix(f.suffix+'.review')
        with tmp.open('xb') as stream:stream.write(new)
        tmp.replace(f)
    print('Review git diff and rerun --self-test. Rebuild the app.')
def main():

    parser=argparse.ArgumentParser()
    parser.add_argument('catalog',nargs='?',type=Path,default=Path(__file__).with_name('catalog.json'))
    parser.add_argument('--repo',type=Path)
    parser.add_argument('--mode',choices=CAPS,default='fast')
    parser.add_argument('--self-test',action='store_true')
    parser.add_argument('--review-lua',action='store_true')
    parser.add_argument('--accept-lua-pin')
    args=parser.parse_args()
    raw=args.catalog.read_bytes()
    root=args.repo or next((p for p in (Path.cwd(),args.catalog.resolve().parent,args.catalog.resolve().parent.parent) if (p/'lua').is_dir()),Path.cwd())
    if args.review_lua or args.accept_lua_pin:
        review_lua(raw,root,args.catalog,args.accept_lua_pin)
        return
    c=validate(raw,root)
    print('OK 1.1 SHA256',PIN,'Lua=6 mode='+args.mode)
    for group,g in c['groups'].items():
        print(group,len(g['candidates']))
        for eng in c['base']:
            rows=[k for k in g['candidates'] if c['recipes'][k]['risk']<=CAPS[args.mode] and c['recipes'][k]['implementations'][eng]['status']=='mapped']
            print(' ',eng,'static only:',*rows)
    if args.self_test: tests(c,raw)
    print('PASS. Runtime attestation, guards, exclusions and isolation still required.')
if __name__=='__main__':
    try: main()
    except (OSError,ValueError,TypeError,KeyError,AttributeError,IndexError,RuntimeError) as e:
        sys.exit('REJECT: '+str(e))
