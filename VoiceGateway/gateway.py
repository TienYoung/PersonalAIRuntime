"""Start one WSL speech server and stop it with its desktop owner."""
import fcntl
import json
import os
import select
import signal
import socket
import subprocess
import sys
import time
from http.client import HTTPException
from pathlib import Path
from urllib.request import build_opener, ProxyHandler

ROOT = Path.home() / 'projects/voice-server'
STATE = Path.home() / '.config/voice-gateway'
PYTHON = ROOT / '.venv-qwen/bin/python'
URL = 'http://127.0.0.1:8765/health'


def ready():
    try:
        with build_opener(ProxyHandler({})).open(URL, timeout=1) as reply:
            data = json.load(reply)
            return data.get('ready') is True and data.get('model') == 'Qwen/Qwen3-ASR-1.7B'
    except (OSError, ValueError, AttributeError, HTTPException):
        return False


def serve(desktop, stop):
    entry = ROOT / 'gateway-entry.txt'
    script = entry.read_text().strip() if entry.exists() else 'server.py'
    if script not in ('server.py', 'server_vocab.py') or not (ROOT / script).is_file() or not PYTHON.exists():
        sys.exit(f'Check {ROOT / script} and {PYTHON}')
    host = '0.0.0.0' if (STATE / 'lan').is_file() else '127.0.0.1'
    env = os.environ.copy()
    env['PATH'] = str(PYTHON.parent) + ':' + env['PATH']
    if desktop:
        env['HF_HUB_OFFLINE'] = '1'
    if (ROOT / 'warmup.wav').is_file():
        env['VOICE_WARMUP'] = str(ROOT / 'warmup.wav')

    stopping = False

    def request_stop(*_):
        nonlocal stopping
        stopping = True

    for sig in (signal.SIGINT, signal.SIGTERM, signal.SIGHUP):
        signal.signal(sig, request_stop)

    # Catch port conflicts before allocating GPU memory.
    with socket.socket() as listener:
        listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        try:
            listener.bind((host, 8765))
            listener.listen()
        except OSError as error:
            sys.exit(f'Cannot listen on {host}:8765: {error}')
    server = subprocess.Popen(
        [str(PYTHON), '-u', '-m', 'uvicorn', Path(script).stem + ':app',
         '--host', host, '--port', '8765', '--no-proxy-headers'],
        cwd=ROOT, env=env, stdin=subprocess.DEVNULL)
    try:
        deadline = time.monotonic() + 180
        online = False
        while not stopping and not stop.exists():
            if desktop and select.select([sys.stdin], [], [], 0)[0]:
                break
            if server.poll() is not None:
                sys.exit('Speech server exited unexpectedly.')
            if not online:
                if ready():
                    online = True
                    print(f'ASR READY on {host}:8765', flush=True)
                elif time.monotonic() >= deadline:
                    sys.exit('ASR warmup timed out after 180 seconds.')
            time.sleep(0.5)
    finally:
        if server.poll() is None:
            server.terminate()
            try:
                server.wait(timeout=10)
            except subprocess.TimeoutExpired:
                server.kill()
                server.wait()


def main(action):
    if action not in ('start', 'desktop', 'stop'):
        sys.exit('Expected start, desktop or stop')
    STATE.mkdir(parents=True, exist_ok=True, mode=0o700)
    stop = STATE / 'stop'
    with (STATE / 'lock').open('a') as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            if action == 'stop':
                stop.touch()
                return
            sys.exit('Already running. Stop first.')
        stop.unlink(missing_ok=True)
        if action != 'stop':
            try:
                serve(action == 'desktop', stop)
            finally:
                stop.unlink(missing_ok=True)


if __name__ == '__main__':
    os.umask(0o077)
    main(sys.argv[1] if len(sys.argv) > 1 else 'start')
