"""Run with uv run --project VoiceGateway/Windows python -m unittest discover VoiceGateway/Windows."""
import sys
import threading
import unittest
from pathlib import Path
from unittest.mock import patch

from fastapi import HTTPException
from fastapi.testclient import TestClient

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "WSL"))
import server


class ActivityTest(unittest.TestCase):
    def setUp(self):
        server.app.state.model = object()
        with server.ACTIVITY_LOCK:
            server.ACTIVE = 0
            server.REMOTE_ACTIVE = 0
            server.LAST_REMOTE = 0.0

    def test_remote_request_is_visible_without_exposing_text(self):
        started = threading.Event()
        release = threading.Event()
        responses = []

        def transcribe(*_):
            started.set()
            if not release.wait(5):
                raise TimeoutError("Test request was not released")
            return "sample transcript"

        # TestClient without a context manager does not run the GPU lifespan.
        with patch.object(server, "decode", return_value=None), patch.object(server, "transcribe", side_effect=transcribe):
            worker = threading.Thread(target=lambda: responses.append(
                TestClient(server.app).post("/v1/audio/transcriptions",
                                            files={"file": ("speech.wav", b"audio")})))
            worker.start()
            try:
                self.assertTrue(started.wait(5))
                status = TestClient(server.app).get("/activity").json()
                self.assertEqual(status, {"active": True, "remote_active": True, "remote_recent": True})
                self.assertNotIn("text", status)
            finally:
                release.set()
                worker.join(5)
        self.assertEqual(responses[0].json(), {"text": "sample transcript"})
        self.assertEqual(TestClient(server.app).get("/activity").json(),
                         {"active": False, "remote_active": False, "remote_recent": True})

    def test_failed_request_clears_active_state(self):
        with patch.object(server, "decode", side_effect=HTTPException(400, "Invalid audio")):
            response = TestClient(server.app).post("/inference", files={"file": ("bad.wav", b"bad")})
        self.assertEqual(response.status_code, 400)
        self.assertFalse(TestClient(server.app).get("/activity").json()["active"])


if __name__ == "__main__":
    unittest.main()
