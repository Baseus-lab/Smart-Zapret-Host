"""Short-lived systemd access. Never capture credentials or modify polkit rules."""
import os
import select
import subprocess
import time

# The privileged interpreter runs isolated, with no imports from the writable
# application directory. One byte selects a predefined operation. EOF locks.
WORKER = """# Smart Zapret Host
import os, select, subprocess, sys, time
unit = sys.argv[1]
if unit not in ('zapret2.service', 'zapret.service') or os.geteuid() != 0:
    sys.exit(1)
actions = {b'1': 'start', b'2': 'stop', b'3': 'restart'}
clock = lambda: time.clock_gettime(time.CLOCK_BOOTTIME)
until = clock() + 900
os.write(1, b'R')
while clock() < until:
    if not select.select([0], [], [], max(0, min(5, until-clock())))[0]:
        continue
    key = os.read(0, 1)
    if key not in actions or clock() >= until:
        break
    try:
        rc = subprocess.run(['/usr/bin/systemctl', '--no-ask-password', actions[key], unit],
            stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            timeout=75, env={'PATH':'/usr/sbin:/usr/bin:/sbin:/bin'}).returncode
    except (OSError, subprocess.TimeoutExpired):
        rc = 1
    os.write(1, b'F' if rc else b'S')
# Smart Zapret Host
"""

KEYS = {"start": b"1", "stop": b"2", "restart": b"3"}


def available():
    return hasattr(time, "CLOCK_BOOTTIME") and all(
        os.access(p, os.X_OK) for p in ("/usr/bin/pkexec", "/usr/bin/python3", "/usr/bin/systemctl"))


def clock():
    return time.clock_gettime(time.CLOCK_BOOTTIME)


def read_byte(process, timeout):
    if select.select([process.stdout], [], [], timeout)[0]:
        return os.read(process.stdout.fileno(), 1)
    return b""


class Session:
    def __init__(self):
        self.process = None
        self.name = None
        self.until = 0

    def close(self):
        process, self.process = self.process, None
        self.name, self.until = None, 0
        if process:
            process.stdin.close()
            process.stdout.close()
            try:
                process.wait(timeout=.1)
            except subprocess.TimeoutExpired:
                # The worker exits on EOF, including when a systemd job is finishing.
                pass

    def remaining(self, name):
        if self.process is None or self.process.poll() is not None or self.name != name:
            return 0
        return max(0, int(self.until - clock()))

    def unlock(self, name):
        self.close()
        if name not in ("zapret", "zapret2"):
            raise ValueError("Неизвестная служба")
        if not available():
            return False, "Для временного доступа нужны pkexec, системный Python и systemd."
        try:
            self.process = subprocess.Popen(
                ["/usr/bin/pkexec", "--disable-internal-agent", "/usr/bin/python3",
                 "-I", "-S", "-B", "-c", WORKER, name + ".service"],
                stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                bufsize=0, cwd="/", close_fds=True)
            if read_byte(self.process, 120) == b"R":
                self.name = name
                self.until = clock() + 900
                return True, "Открыт доступ к " + name + ".service"
        except OSError:
            pass
        self.close()
        return False, "Доступ не получен. Проверьте системный запрос polkit."

    def command(self, name, action):
        if action not in KEYS or name not in ("zapret", "zapret2"):
            raise ValueError("Неизвестное действие или служба")
        if self.remaining(name):
            try:
                self.process.stdin.write(KEYS[action])
                result = read_byte(self.process, 80)
                if result == b"S":
                    return 0, "", ""
                if result == b"F":
                    return 1, "", "Ошибка systemd. Проверьте журнал службы."
            except OSError:
                pass
        self.close()
        return 1, "", "Сеанс завершён. Проверьте состояние службы и откройте доступ снова."
