import unittest
from unittest.mock import Mock, patch

from fastapi.testclient import TestClient

import cleanup
import server


class CleanupTest(unittest.TestCase):
    def test_hesitation_and_stutters(self):
        phrase = "\u628a\uff0c\u5443\uff0c\u5168\u5168\u90e8\u5f04\u5f04\u5f04\u597d"
        self.assertEqual(cleanup.remove_stutters(phrase), "\u628a\uff0c\u5168\u90e8\u5f04\u597d")
        action = "\u542f\u52a8\u7684\u65f6\u5019"
        restart = "\u7b2c\u4e00\u6b21" + action
        self.assertEqual(cleanup.remove_stutters(action + "\uff0c" + restart), restart)
        for text in ("\u55ef", "\u201c\u5443\u201d", "\u597d\u597d\u597d", "ID 0012"):
            self.assertEqual(cleanup.remove_stutters(text), text)

    def test_rejected_rewrite_keeps_safe_cleanup(self):
        editor = cleanup.Editor()
        editor.process = Mock()
        editor.process.poll.return_value = None
        result = {"choices": [{"message": {"content": "ID 12"}, "finish_reason": "stop"}]}
        with patch.object(editor, "request", return_value=result):
            self.assertEqual(editor.edit("\u55ef\uff0cID 0012", "clean"), "ID 0012")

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

    def test_explicit_variant_and_longer_identity_alias(self):
        short = "\u62c9\u9a6c"
        name = short + "\u5c14"
        terms = {short: "llama.cpp", name: name, "l" + short: "llama.cpp"}
        self.assertEqual(cleanup.normalize("l" + short, terms), "llama.cpp")
        self.assertEqual(cleanup.normalize(name, terms), name)
        self.assertEqual(cleanup.normalize("xl" + short, terms), "xl" + short)

    def test_reject_changes(self):
        for source, output in [
            ("ID 0012", "ID 12"), ("Use C++", "Use C"), ("v1.23", "v12.3"),
            ("\u4e0d\u9700\u8981", "\u9700\u8981"), ("yes", ""),
        ]:
            self.assertFalse(cleanup.valid(source, output))

    def test_context_only_selects_an_existing_candidate(self):
        editor = cleanup.Editor()
        def answer(text):
            return {"choices": [{"message": {"content": text}, "finish_reason": "stop"}]}
        with patch.object(editor, "request", side_effect=[answer("SAME"), answer("DIFFERENT"), answer("Invented")]) as ask:
            self.assertEqual(editor.resolve("Tableless", "Earlier Typeless", {}), "Typeless")
            self.assertEqual(editor.resolve("Tableless", "Earlier Typeless", {}), "Tableless")
            self.assertEqual(editor.resolve("Tableless", "Earlier Typeless", {}), "Tableless")
            self.assertEqual(editor.resolve("Code 0012", "Code 1254", {}), "Code 0012")
            self.assertEqual(editor.resolve("Tableless", "", {}), "Tableless")
            self.assertEqual(ask.call_count, 3)

    def test_history_stays_out_of_rewrite(self):
        editor = cleanup.Editor()
        editor.process = Mock()
        editor.process.poll.return_value = None
        results = [{"choices": [{"message": {"content": text}, "finish_reason": "stop"}]}
                   for text in ("SAME", "Typeless")]
        with patch.object(cleanup, "TERMS") as terms, \
             patch.object(editor, "request", side_effect=results) as ask:
            terms.exists.return_value = False
            self.assertEqual(editor.edit("Tableless", "clean", "Private topic: Typeless"), "Typeless")
            self.assertNotIn("Private topic", str(ask.call_args))

    def test_context_is_per_request(self):
        server.app.state.model = object()
        client = TestClient(server.app)
        with patch.object(server, "decode", return_value=[1]), patch.object(server, "transcribe", return_value="abc"), \
             patch.object(server.editor, "edit", return_value="abc") as edit:
            for context in ("Prior speech", "", "x" * 603):
                r = client.post("/inference", files={"file": ("test.wav", b"wav")},
                                data={"mode": "clean", "context": context})
                if len(context) > 602:
                    self.assertEqual(r.status_code, 422)
                else:
                    edit.assert_called_with("abc", "clean", context)
                    self.assertNotIn("context", r.json())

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
