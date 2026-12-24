import unittest
from unittest.mock import Mock, patch

from fastapi.testclient import TestClient

import cleanup
import server


class CleanupTest(unittest.TestCase):
    def test_digit_runs(self):
        for source, expected in [
            ("\u5e7a\u4e09\u516d", "136"),
            ("\u96f6\u96f6\u5e7a\u4e8c", "0012"),
            ("\u4e00\u4e2a", "\u4e00\u4e2a"),
            ("\u201c\u5e7a\u4e09\u516d\u201d", "\u201c\u5e7a\u4e09\u516d\u201d"),
        ]:
            self.assertEqual(cleanup.normalize(source, {}), expected)

    def test_terms(self):
        self.assertEqual(cleanup.normalize("Open Code, Open Codec", {"Open Code": "OpenCode"}),
                         "OpenCode, Open Codec")

    def test_reject_changes(self):
        for source, output in [
            ("ID 0012", "ID 12"), ("Use C++", "Use C"), ("v1.23", "v12.3"),
            ("\u4e0d\u9700\u8981", "\u9700\u8981"), ("yes", ""),
        ]:
            self.assertFalse(cleanup.valid(source, output))

    def test_timeout_and_truncation(self):
        editor = cleanup.Editor()
        editor.process = Mock()
        editor.process.poll.return_value = None
        with patch.object(editor, "request", side_effect=TimeoutError):
            self.assertIsNone(editor.edit("Hello", "clean"))
        partial = {"choices": [{"message": {"content": "Hello"}, "finish_reason": "length"}]}
        with patch.object(editor, "request", return_value=partial):
            self.assertIsNone(editor.edit("Hello", "clean"))

    def test_silence_skips_both_models(self):
        with patch.object(server, "decode", return_value=[0, 0]), \
             patch.object(server, "transcribe") as asr, patch.object(server.editor, "edit") as edit:
            result = TestClient(server.app).post("/inference", files={"file": ("test.wav", b"wav")},
                                                 data={"mode": "clean"})
            self.assertEqual(result.json()["text"], "")
            asr.assert_not_called()
            edit.assert_not_called()

    def test_modes(self):
        server.app.state.model = object()
        client = TestClient(server.app)
        def post(mode, fmt="json"):
            return client.post("/v1/audio/transcriptions", files={"file": ("test.wav", b"wav")},
                               data={"mode": mode, "response_format": fmt})
        with patch.object(server, "decode", return_value=[1]), patch.object(server, "transcribe", return_value="raw."), \
             patch.object(server.editor, "edit", return_value="edited.") as edit:
            self.assertEqual(post("raw").json(), {"text": "raw."})
            self.assertEqual(post("unknown").status_code, 422)
            edit.assert_not_called()
            self.assertEqual(post("clean").json(), {"text": "edited.", "raw_text": "raw.", "mode": "clean"})
            self.assertEqual(post("polish", "text").text, "edited.")
            edit.return_value = None
            self.assertEqual(post("polish").json(), {"text": "raw.", "raw_text": "raw.", "mode": "raw"})
