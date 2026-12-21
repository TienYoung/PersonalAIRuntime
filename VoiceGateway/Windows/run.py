"""Run one native Windows speech worker without a console window."""
import os
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent

with (HERE / "server.log").open("w", encoding="utf-8", buffering=1) as log:
    sys.stdout = log
    sys.stderr = log
    import uvicorn

    sys.path.insert(0, str(HERE.parent / "WSL"))
    os.environ["HF_HUB_OFFLINE"] = "1"
    uvicorn.run("server:app", host="0.0.0.0", port=8765, workers=1,
                proxy_headers=False, access_log=False)
