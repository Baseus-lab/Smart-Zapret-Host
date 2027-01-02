import queue, threading, tkinter as tk
from tkinter.scrolledtext import ScrolledText
import tune

def show(panel):
    if getattr(panel,'tune_win',None) and panel.tune_win.winfo_exists():
        panel.tune_win.lift()
        return
    w=panel.tune_win=tk.Toplevel(panel.root)
    w.title('Smart Zapret · AutoTune V2')
    w.configure(bg='#141824')
    mode=tk.StringVar(w,value='fast')
    q=queue.Queue()
    stop=panel.tune_stop=threading.Event()
    tk.Label(w,text='AutoTune V2    /    Linux r5',bg='#141824',fg='white',font=('Sans',16,'bold')).pack(anchor='w',padx=16,pady=12)
    tk.Label(w,text='Проверки HTTPS расходуют трафик. Служба zapret не меняется.\nРезультат не подтверждает видео и голосовую связь.',justify='left',bg='#141824',fg='#bfccdd').pack(anchor='w',padx=16)
    bar=tk.Frame(w,bg='#141824')
    bar.pack(fill='x',padx=14,pady=10)
    log=ScrolledText(w,bg='#0c101a',fg='#c6e8ed',width=80,height=21,wrap='word')
    log.pack(fill='both',expand=True,padx=15,pady=10)
    opts=tk.OptionMenu(bar,mode,*tune.MODES)
    opts.pack(side='left')
    def start(run):
        if panel.busy or getattr(panel, 'tune_busy', False):
            log.insert('end', 'Дождитесь окончания операции панели.\n')
            return
        panel.tune_busy=True
        m=mode.get()
        stop.clear()
        for b in buttons:b.configure(state='disabled')
        def worker():
            try:
                if run:tune.serve(stop,q.put)
                else:tune.tune(m,stop,q.put)
            except Exception as e:q.put('Ошибка · '+str(e))
            finally:q.put(None)
        threading.Thread(target=worker).start()
    buttons=[tk.Button(bar,text='Подобрать',command=lambda:start(False)),tk.Button(bar,text='Запустить SOCKS5',command=lambda:start(True))]
    for b in buttons:b.pack(side='left',padx=4)
    tk.Button(bar,text='Стоп',command=stop.set).pack(side='right')
    def poll():
        while not q.empty():
            line=q.get()
            if line is None:
                panel.tune_busy=False
                if getattr(w, 'closing', False):
                    w.destroy()
                    return
                for b in buttons:b.configure(state='normal')
            else:
                log.insert('end',line+'\n')
                log.see('end')
        w.after(120,poll)
    def close():
        stop.set()
        if getattr(panel, 'tune_busy', False):
            w.closing=True
            w.title('Остановка AutoTune V2…')
        else:
            w.destroy()
    w.protocol('WM_DELETE_WINDOW',close)
    poll()
