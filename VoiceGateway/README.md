# Legacy WSL speech service

For the active native backend, see [Native Windows speech backend](Windows/README.md).

The legacy launcher runs gateway.py in the default WSL distribution. It starts one Uvicorn process using the installed FastAPI app, waits for model warmup, and stops its child when the launcher exits. The current desktop app does not use this launcher. It does not change WSL networking or firewall settings.

## Local installation

Use the default WSL user. The launcher expects FFmpeg, a CUDA-capable environment at `~/projects/voice-server/.venv-qwen/bin/python`, cached Qwen3-ASR-1.7B weights and an installed `~/projects/voice-server/server.py`. An optional warmup.wav in that directory replaces the silent warmup. Desktop startup uses the local model cache.

To use the vocabulary variant, install server_vocab.py alongside server.py and put `server_vocab.py` in gateway-entry.txt in the same directory. Remove the selection file to revert.

For diagnostics, run Start.cmd with the desktop app closed. Wait for ASR READY and check `curl.exe http://127.0.0.1:8765/health`. Use Ctrl+C or Stop.cmd to stop the standalone service.

## Optional direct LAN access

The default listener is loopback only. Direct access requires a LAN-reachable WSL network, such as [WSL mirrored networking](https://learn.microsoft.com/windows/wsl/networking), and firewall rules limited to TCP 8765 on the trusted home subnet. Default WSL NAT does not provide this route. The app does not proxy traffic.

Only after configuring network access and firewall restrictions, run `mkdir -p ~/.config/voice-gateway && touch ~/.config/voice-gateway/lan` in WSL and restart the speech service. This enables HTTP on all WSL IPv4 interfaces without authentication or encryption. Remove the lan file and restart to return to loopback.

Check `curl http://<desktop-ip>:8765/health` from the laptop, then merge these settings into the existing Voxtype configuration and restart Voxtype.

```toml
engine = "whisper"

[whisper]
backend = "remote"
remote_endpoint = "http://<desktop-ip>:8765"
```

The laptop needs only Voxtype for this connection. Remote mode depends on the desktop service. Keeping a local model configured does not guarantee automatic failover. Clipboard fallback handles text output after transcription.
