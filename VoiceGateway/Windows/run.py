"""Run one native Windows speech worker without a console window."""
import ctypes
import os
import sys
import threading
from ctypes import wintypes
from pathlib import Path

HERE = Path(__file__).resolve().parent
MUTEX_NAME = r"Local\PersonalAIRuntime.SpeechBackend.SingleInstance"
STOP_EVENT_NAME = r"Local\PersonalAIRuntime.SpeechBackend.Stop"
kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
kernel32.CreateMutexW.argtypes = [wintypes.LPVOID, wintypes.BOOL, wintypes.LPCWSTR]
kernel32.CreateMutexW.restype = wintypes.HANDLE
kernel32.CreateEventW.argtypes = [wintypes.LPVOID, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR]
kernel32.CreateEventW.restype = wintypes.HANDLE
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.WaitForSingleObject.restype = wintypes.DWORD
kernel32.ReleaseMutex.argtypes = [wintypes.HANDLE]
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]

mutex = kernel32.CreateMutexW(None, True, MUTEX_NAME)
if not mutex:
    raise ctypes.WinError(ctypes.get_last_error())
if ctypes.get_last_error() == 183:  # ERROR_ALREADY_EXISTS
    kernel32.CloseHandle(mutex)
    sys.exit(0)

try:
    runtime = Path(os.environ.get("VOICE_RUNTIME", HERE))
    with (runtime / "server.log").open("w", encoding="utf-8", buffering=1) as log:
        sys.stdout = log
        sys.stderr = log
        import uvicorn

        sys.path.insert(0, str(HERE))
        os.environ["HF_HUB_OFFLINE"] = "1"
        host = "0.0.0.0" if os.environ.get("VOICE_LAN") == "1" else "127.0.0.1"
        server = uvicorn.Server(uvicorn.Config(
            "server:app", host=host, port=8765, workers=1,
            proxy_headers=False, access_log=False))
        stop_event = kernel32.CreateEventW(None, False, False, STOP_EVENT_NAME)
        if not stop_event:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            def wait_for_stop():
                if kernel32.WaitForSingleObject(stop_event, 0xFFFFFFFF) == 0:
                    server.should_exit = True

            threading.Thread(target=wait_for_stop, daemon=True).start()
            server.run()
        finally:
            kernel32.CloseHandle(stop_event)
finally:
    kernel32.ReleaseMutex(mutex)
    kernel32.CloseHandle(mutex)
