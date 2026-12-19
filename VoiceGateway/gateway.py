"""Voice Gateway v0.1. Run with WSL's system Python, as the server owner."""
import fcntl, json, os, re, signal, socket, subprocess, sys, time
import select
from http.client import HTTPException
from pathlib import Path
from urllib.request import build_opener, ProxyHandler

HOME = Path.home()
ROOT = HOME/'projects/voice-server'
STATE = HOME/'.config/voice-gateway'
KEY = STATE/'id_ed25519'
TARGET = STATE/'target'
STOP = STATE/'stop'
LOCK = STATE/'lock'
PYTHON = ROOT/'.venv-qwen/bin/python'
URL = 'http://127.0.0.1:8765/health'
FORWARD = '127.0.0.1:8765:127.0.0.1:8765'
reap = []
done = False

def log(*s):
    print(time.strftime('%H:%M:%S'), *s, flush=True)

def setup():
    target = input('SSH target (user@host, or local for no tunnel): ').strip()
    if target != 'local':
        if not re.fullmatch(r'[a-zA-Z0-9_][a-zA-Z0-9_.-]*@[a-zA-Z0-9][a-zA-Z0-9.-]*', target):
            sys.exit('Expected user@hostname or user@IPv4')
        if not KEY.exists():
            subprocess.run(['ssh-keygen','-q','-t','ed25519','-N','','-C','voice-gateway','-f',str(KEY)],check=True)
        pub = subprocess.check_output(['ssh-keygen','-y','-f',str(KEY)],text=True).strip()
        line = ('restrict,port-forwarding,permitlisten="127.0.0.1:8765",'
                'permitopen="127.0.0.1:8765",command="/bin/false" '+pub+' voice-gateway\n')
        log('Verify the remote host fingerprint before signing in.')
        remote = """set -eu
umask 077
mkdir -p "$HOME/.ssh"
cd "$HOME/.ssh"
touch authorized_keys
IFS= read -r line
grep -qxF -- "$line" authorized_keys || printf '\\n%s\\n' "$line" >> authorized_keys"""
        subprocess.run(['ssh','-T','-o','ConnectTimeout=8',target,remote],input=line,text=True,check=True)
    TARGET.write_text(target+'\n')
    log('Saved gateway configuration')

def ssh_cmd(target):
    return ['ssh','-NT','-i',str(KEY),'-o','IdentitiesOnly=yes','-o','BatchMode=yes',
            '-o','StrictHostKeyChecking=yes','-o','ConnectTimeout=6',
            '-o','ServerAliveInterval=8','-o','ServerAliveCountMax=2',
            '-o','ExitOnForwardFailure=yes','-R',FORWARD,target]

def ready():
    try:
        with build_opener(ProxyHandler({})).open(URL,timeout=1) as reply:
            data = json.load(reply)
            return data.get('ready') is True and data.get('model')=='Qwen/Qwen3-ASR-1.7B'
    except (OSError,ValueError,AttributeError,HTTPException):
        return False

def stop_signal(*_):
    global done
    done=True

def launch(cmd, **kw):
    p=subprocess.Popen(cmd,stdin=subprocess.DEVNULL,**kw)
    reap.append(p)
    return p

def serve(desktop=False):
    for sig in (signal.SIGINT,signal.SIGTERM,signal.SIGHUP):
        signal.signal(sig, stop_signal)
    if not TARGET.exists() and not desktop: setup()
    target=TARGET.read_text().strip() if TARGET.exists() else 'local'
    script=ROOT/(ROOT/'gateway-entry.txt').read_text().strip() if (ROOT/'gateway-entry.txt').exists() else ROOT/'server.py'
    if script not in (ROOT/'server.py',ROOT/'server_vocab.py') or not script.is_file() or not PYTHON.exists():
        sys.exit('Check '+str(script)+' and '+str(PYTHON))
    with socket.socket() as sock:
        sock.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1)
        try: sock.bind(('127.0.0.1',8765))
        except OSError: sys.exit('Port 8765 is busy. Stop the old server first. No process was killed.')
    env=os.environ.copy()
    if desktop:
        env['HF_HUB_OFFLINE']='1'
    env['PATH']=str(PYTHON.parent)+':'+env['PATH']
    if (ROOT/'warmup.wav').is_file(): env['VOICE_WARMUP']=str(ROOT/'warmup.wav')
    else: log('warmup.wav missing. Using built-in silence for warmup.')
    log('Starting and warming up',script)
    ai=launch([str(PYTHON),'-u',str(script)],cwd=ROOT,env=env)
    tunnel=None
    online=False
    next_try=0
    deadline=time.monotonic()+180
    while not done and not STOP.exists():
        # The desktop owns this pipe. Closing it also handles a client crash.
        if desktop and select.select([sys.stdin],[],[],0)[0]:
            break
        if ai.poll() is not None: sys.exit('Server exited. Check the messages above.')
        if not online:
            if not ready():
                if time.monotonic() >= deadline:
                    sys.exit('ASR warmup timed out after 180 seconds.')
                time.sleep(1)
                continue
            online=True
            log('ASR READY',URL,'- Ctrl+C to stop')
        if target!='local':
            if tunnel is not None and tunnel.poll() is not None:
                reap.remove(tunnel)
                tunnel=None
                next_try=time.monotonic()+12
                log('SSH disconnected or unavailable. Retrying in 12s. Local ASR stays up.')
            if tunnel is None and time.monotonic()>=next_try:
                log('Connecting to SSH host - verify /health on the remote client')
                tunnel=launch(ssh_cmd(target))
        time.sleep(0.5)

def main(action):
    STATE.mkdir(parents=True,exist_ok=True,mode=0o700)
    STATE.chmod(0o700)
    with LOCK.open('a') as lock:
        try: fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        except BlockingIOError:
            if action=='stop':
                STOP.touch()
                log('Stop requested')
                return
            sys.exit('Already running. Stop first.')
        if action=='stop':
            log('Already stopped')
            return
        STOP.unlink(missing_ok=True)
        if action=='setup': return setup()
        try: serve(action=='desktop')
        finally:
            for p in reversed(reap):
                if p.poll() is None:
                    p.terminate()
                    try: p.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        p.kill()
                        p.wait()
            STOP.unlink(missing_ok=True)
            log('Gateway stopped')

if __name__=='__main__':
    os.umask(0o077)
    main(sys.argv[1] if len(sys.argv)>1 else 'start')
