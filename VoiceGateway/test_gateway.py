"""Run under WSL with python3 -B -m unittest test_gateway."""
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
import gateway as g


class GatewayTest(unittest.TestCase):
    def test_desktop_owns_one_server(self):
        for lan, host in ((False, '127.0.0.1'), (True, '0.0.0.0')):
            with self.subTest(lan=lan), tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp)
                for file in ('server.py', 'python', 'warmup.wav'):
                    (root / file).touch()
                if lan:
                    (root / 'lan').touch()
                with (patch.multiple(g, ROOT=root, PYTHON=root/'python', STATE=root),
                      patch.object(g, 'ready', return_value=True),
                      patch.object(g.signal, 'signal'),
                      patch.object(g.socket, 'socket'),
                      patch.object(g.time, 'sleep'),
                      patch.object(g.select, 'select', side_effect=[([], [], []), ([0], [], [])]),
                      patch.object(g.subprocess, 'Popen') as spawn):
                    server = spawn.return_value
                    server.poll.return_value = None
                    g.main('desktop')
                    spawn.assert_called_once()
                    cmd = spawn.call_args.args[0]
                    self.assertIn('server:app', cmd)
                    self.assertEqual(cmd[cmd.index('--host') + 1], host)
                    self.assertEqual(spawn.call_args.kwargs['env']['VOICE_WARMUP'], str(root/'warmup.wav'))
                    server.terminate.assert_called_once()
                    server.wait.assert_called_once()

    def test_truncated_health(self):
        with patch.object(g, 'build_opener', side_effect=g.HTTPException()):
            self.assertFalse(g.ready())
