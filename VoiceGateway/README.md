# WSL voice service and remote client access

The [desktop client](../README.md) reuses an existing service or runs `gateway.py desktop` with cached model weights. Use the scripts here for standalone operation or remote client setup.

WSL2 Ubuntu 24.04 needs FFmpeg and the existing Python environment at `~/projects/voice-server/.venv-qwen/bin/python`. FastAPI listens on `127.0.0.1:8765`. Reverse SSH forwards the matching loopback port on the remote client to WSL. Use this setup only on a trusted home network.

## Remote client setup

1. On the remote client, run the following commands. Enabling sshd starts it at boot. Restrict inbound SSH to the desktop with a firewall if needed. Record the LAN address and host key fingerprint. A DHCP reservation helps keep the address stable.

   ```sh
   sudo systemctl enable --now sshd
   systemctl --user enable --now voxtype
   ip -br -4 addr
   ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
   ```

2. Check the default Ubuntu distribution with `wsl -l -v`. The desktop uses the default distribution and its default user. Standalone scripts can override the distribution via DISTRO in all three .cmd files. Exit the desktop client and stop any old server or manual tunnel on port 8765 before setup.
3. Run **Setup.cmd** and enter `user@host` or `local` to disable tunneling. Verify the host fingerprint before logging in. Key-only servers require existing SSH access.
4. Setup creates a dedicated passphrase-free Ed25519 key under `~/.config/voice-gateway/` in WSL. It appends a restricted forwarding key to the remote client's `~/.ssh/authorized_keys`. Keep the private key local.
5. In Voxtype, set top-level `engine = "whisper"`. Under `[whisper]`, set `backend = "remote"` and `remote_endpoint = "http://127.0.0.1:8765"`. Selecting gguf bypasses remote inference.

## Standalone operation

Run **Start.cmd** and wait for ASR READY. Check Windows with `curl.exe http://localhost:8765/health`. Check the tunnel separately on the remote client with `curl -fsS http://127.0.0.1:8765/health`. Dictate with Voxtype, check the WSL log for POST 200, and verify the text with `wl-paste`.

SSH retries about 12 seconds after failure without reloading the model. Allow old connections to time out after network recovery. Use **Stop.cmd** or Ctrl+C to stop managed processes without shutting down WSL.

## Troubleshooting

- Gateway uses the installed server.py and optional warmup.wav. To select the vocabulary variant, run `echo server_vocab.py > ~/projects/voice-server/gateway-entry.txt` in WSL. Remove that selection file to restore the default. Keep personal terms in vocabulary.txt beside the installed vocabulary server, one per line.
- Run `.\Start.cmd` from PowerShell in this directory to see startup errors. Check port conflicts with `ss -ltnp | grep 8765` on the remote client. Verify any changed SSH fingerprint independently. Stop and rerun setup after an IP change.
- To revoke access, stop Gateway, identify the exact public key with the voice-gateway comment, and remove only that entry from authorized_keys. Remove the dedicated WSL key and configuration. If sshd was previously unused, disable it locally with `sudo systemctl disable --now sshd`.
