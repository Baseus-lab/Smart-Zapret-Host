"""AutoTune owns no service or firewall rules. A worker sends strings to Tk."""
import json, os, queue, re, socket, tempfile, threading, time, tkinter as tk
from tkinter.scrolledtext import ScrolledText
import core, tune

def history(lines=None, mode=''):
    path=core.config_path().with_name('diagnostics.json')
    try:
        items=json.loads(path.read_text(encoding='utf8'))
        if not isinstance(items,list): items=[]
        items=[x for x in items if isinstance(x,dict) and all(isinstance(x.get(k),str) for k in ('title','summary','log','mode'))]
    except (ValueError,OSError):
        items=[]
    if lines is None: return items
    previous=next((x['summary'] for x in items if x['mode']==mode),'нет данных')
    summary=next((s.split(' · доступен')[0] for s in reversed(lines) if s.startswith('Рекомендация')), 'нет подтверждения')
    title=time.strftime('%d.%m.%Y %H:%M')+' · '+mode
    comparison='Было → Стало · '+previous+' → '+summary
    items.insert(0,dict(title=title,mode=mode,summary=summary,log='\n'.join(lines+[comparison])))
    path.parent.mkdir(mode=0o700,parents=True,exist_ok=True)
    with tempfile.NamedTemporaryFile('w',dir=path.parent,encoding='utf8',delete=False) as f:
        json.dump(items[:20],f,ensure_ascii=False)
    try: os.replace(f.name,path)
    finally:
        if os.path.exists(f.name): os.unlink(f.name)
    return comparison

def show(panel):
    if getattr(panel,'tune_win',None) and panel.tune_win.winfo_exists():
        panel.tune_win.lift()
        return
    w=panel.tune_win=tk.Toplevel(panel.root)
    bg,card,raised,accent=panel.colors()
    w.title('Smart Zapret 3.1.0 · AutoTune V2')
    w.configure(bg=bg)
    mode=tk.StringVar(w,value='fast')
    q=queue.SimpleQueue()
    rx,tx=socket.socketpair()
    for sock in (rx,tx):sock.setblocking(False)
    stop=panel.tune_stop=threading.Event()
    head=tk.Label(w,text='AutoTune V2   /   Проверка → Профили → Итог',bg=bg,fg=accent,font=('Sans',14,'bold'))
    head.pack(anchor='w',padx=16,pady=10)
    tk.Label(w,text='HTTPS расходует трафик. Служба не меняется. Видео, чаты, голос и игры не проверяются.',bg=bg,fg='#edf3ff').pack(anchor='w',padx=16)
    bar=tk.Frame(w,bg=bg)
    bar.pack(fill='x',padx=14,pady=10)
    tk.OptionMenu(bar,mode,*tune.MODES).pack(side='left')
    strip=tk.Frame(w,bg=bg)
    strip.pack(fill='x',padx=14)
    marks=[]
    for n in tune.MARKS:
        mark=tk.Label(strip,text=str(n)+' КиБ',fg='white',bg=raised,pady=5)
        mark.pack(side='left',fill='x',expand=True,padx=2)
        marks.append(mark)
    families=tk.Label(w,text='IPv4 —     IPv6 —',bg=bg,fg=accent)
    families.pack(anchor='w',padx=16,pady=5)
    log=ScrolledText(w,bg=card,fg='#edf3ff',width=86,height=20,wrap='word',state='disabled')
    log.pack(fill='both',expand=True,padx=15,pady=8)
    state={}
    def write(line,reset=False):
        log.configure(state='normal')
        if reset: log.delete('1.0','end')
        log.insert('end',line+'\n')
        log.see('end')
        log.configure(state='disabled')
    def send(line):
        q.put(line)
        try:tx.send(b'x')
        except OSError:pass
    def start(run):
        if panel.busy or getattr(panel,'tune_busy',False):
            write('Дождитесь окончания операции панели.')
            return
        panel.tune_busy=True
        m=mode.get()
        state.clear()
        state.update(mode=m,run=run,lines=[],ip={})
        write('',True)
        display('▶ Подготовка')
        stop.clear()
        for b in buttons:b.configure(state='disabled')
        def worker():
            try:
                if run:tune.serve(stop,send)
                else:tune.tune(m,stop,send)
            except Exception as e:send('Ошибка · '+str(e))
            finally:send(None)
        threading.Thread(target=worker).start()
    def recall():
        items=history()
        write('\n\n'.join(x['title']+'\n'+x['log'] for x in items) or 'История пуста',True)
        log.see('1.0')
    buttons=[tk.Button(bar,text=text,command=action,bg=raised,fg='white') for text,action in (
        ('Подобрать',lambda:start(False)),('Запустить SOCKS5',lambda:start(True)),('История',recall))]
    for b in buttons:b.pack(side='left',padx=4)
    tk.Button(bar,text='Стоп',command=stop.set).pack(side='right')
    def display(line):
        if line.startswith('▶'):
            state['ip'].clear()
            head.configure(text='AutoTune V2   /   Проверка   →   '+line[2:]+'   →   Итог')
        match=re.search(r'(\S+) IPv([46]) · (.*?) · \d+ мс',line)
        if match:
            name,k,result=match.groups()
            state['ip'][k]=name+' '+result.split()[0]
        families.configure(text='      '.join('IPv'+k+' · '+state['ip'].get(k,'—') for k in '46'))
        data=re.search(r' Б ([\d/–]+)',line)
        if data or line.startswith('▶'):
            values=data.group(1).split('/') if data else []
            for i,mark in enumerate(marks):
                stall=i in (2,3) and 'STALL_16_20_KIB' in line
                hit=i<len(values) and values[i]!='–'
                mark.configure(bg='#ffc478' if stall else accent if hit else raised,fg=bg if hit or stall else 'white')
    def drain(*_):
        rx.recv(65536)
        while not q.empty():
            line=q.get()
            if line is None:
                panel.tune_busy=False
                head.configure(text='AutoTune V2   /   Итог · '+state['mode'])
                if not state['run']:
                    try: write(history(state['lines'],state['mode']))
                    except OSError: write('Не удалось сохранить историю')
                if getattr(w,'closing',False):
                    w.destroy()
                    return
                for b in buttons:b.configure(state='normal')
            else:
                state['lines'].append(line)
                display(line)
                write(line)
    def close():
        stop.set()
        if getattr(panel,'tune_busy',False):
            w.closing=True
            w.title('Остановка AutoTune V2…')
        else:w.destroy()
    def release(event):
        if event.widget is w:
            stop.set()
            w.tk.deletefilehandler(rx)
            rx.close()
            tx.close()
    w.protocol('WM_DELETE_WINDOW',close)
    w.bind('<Destroy>',release,add='+')
    w.tk.createfilehandler(rx,tk.READABLE,drain)
