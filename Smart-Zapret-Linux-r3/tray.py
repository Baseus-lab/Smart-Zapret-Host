"""Native system tray in a separate process, with no privileged operations."""
import sys
import os

def main():
    try:
        from PyQt5.QtWidgets import QApplication,QMenu,QSystemTrayIcon
        from PyQt5.QtGui import QIcon,QPixmap,QPainter,QColor,QFont
        from PyQt5.QtCore import QTimer
    except ImportError:
        return 2
    app=QApplication([])
    app.setQuitOnLastWindowClosed(False)
    tray=QSystemTrayIcon()
    menu=QMenu()
    status=menu.addAction('Smart Zapret')
    status.setEnabled(False)
    def send(key):
        print(key,flush=True)
    def item(label,key):
        action=menu.addAction(label)
        action.triggered.connect(lambda checked=False: send(key))
        return action
    item('Открыть панель','show')
    menu.addSeparator()
    start=item('Запустить','start')
    stop=item('Остановить','stop')
    restart=item('Перезапустить','restart')
    menu.addSeparator()
    item('Выйти из панели','quit')
    tray.setContextMenu(menu)
    tray.activated.connect(lambda why: send('show') if why==QSystemTrayIcon.Trigger else None)
    ready=None
    last=None
    os.set_blocking(0,False)
    def tick():
        nonlocal ready,last
        try:
            data=os.read(0,4096)
            if not data:
                app.quit()
                return
            state=data[-1:]
        except BlockingIOError:
            state=last or b'?'
        if state!=last:
            last=state
            title={b'A':'Работает',b'I':'Остановлена',b'F':'Ошибка службы',b'B':'Подождите…'}.get(state,'Недоступна')
            status.setText('Smart Zapret · '+title)
            tray.setToolTip(status.text())
            start.setEnabled(state in (b'I',b'F'))
            stop.setEnabled(state==b'A')
            restart.setEnabled(state==b'A')
            pix=QPixmap(64,64)
            pix.fill(QColor('transparent'))
            painter=QPainter(pix)
            painter.setRenderHint(QPainter.Antialiasing)
            painter.setPen(QColor('#182537'))
            painter.setBrush(QColor({b'A':'#69e7b9',b'F':'#ff9191'}.get(state,'#a4bcde')))
            painter.drawEllipse(1,1,62,62)
            painter.setFont(QFont('Sans',30,QFont.Bold))
            painter.drawText(pix.rect(),132,'S')
            painter.end()
            tray.setIcon(QIcon(pix))
        available=tray.isSystemTrayAvailable()
        if available!=ready:
            ready=available
            tray.setVisible(ready)
            send('ready' if ready else 'lost')
    timer=QTimer()
    timer.timeout.connect(tick)
    timer.start(500)
    tick()
    return app.exec_()

if __name__=='__main__':
    sys.exit(main())
