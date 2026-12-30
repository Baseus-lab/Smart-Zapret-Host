"""Integration test only for the temporary systemd fixture in linux.yml."""
from pathlib import Path
import sys
import time

sys.path.insert(0, sys.argv[1])
import core
import session

unit = Path("/run/systemd/system/zapret2.service")
assert unit.read_text() == "[Service]\nExecStart=/usr/bin/sleep 120\n"
assert session.available()
access = session.Session()
try:
    ok, info = access.unlock("zapret2")
    assert ok, info
    worker = access.process
    print("Started pkexec helper", worker.pid)
    for operation in ("start", "restart", "stop"):
        ok, info = core.change("zapret2", operation, gui=True, session=access)
        print(operation, info)
        assert ok, info
        assert worker is access.process and worker.poll() is None
    assert access.remaining("zapret") == 0
    assert 0 < access.remaining("zapret2") <= 900
    access.close()
    assert worker.wait(timeout=5) == 0
    assert not access.remaining("zapret2")
    print("One helper for all three commands, clean shutdown on EOF")
finally:
    access.close()
