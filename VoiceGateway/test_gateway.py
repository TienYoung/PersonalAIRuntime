"""Run under WSL with python3 -B -m unittest test_gateway."""
import tempfile
import unittest
from pathlib import Path
from unittest.mock import Mock, patch
import gateway as g


class GatewayTest(unittest.TestCase):
    def test_reconnect_without_model_restart(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            for file in ('server.py', 'python'):
                (root / file).touch()
            (root / 'target').write_text('user@client.example')
            ai, ssh, retry = Mock(), Mock(), Mock()
            ai.poll.return_value = retry.poll.return_value = None
            ssh.poll.return_value = 1
            clock = [0]
            def tick(seconds):
                clock[0] += seconds
                if clock[0] >= 13:
                    (root / 'stop').touch()

            with (patch.multiple(g, ROOT=root, PYTHON=root/'python', TARGET=root/'target',
                                 STOP=root/'stop', STATE=root, LOCK=root/'lock', reap=[], done=False),
                  patch.object(g, 'ready', return_value=True),
                  patch.object(g.signal, 'signal'),
                  patch.object(g.socket, 'socket'),
                  patch.object(g.time, 'sleep', tick),
                  patch.object(g.time, 'monotonic', lambda: clock[0]),
                  patch.object(g.subprocess, 'Popen', side_effect=[ai, ssh, retry]) as spawn):
                g.main('start')
                self.assertEqual(spawn.call_count, 3)
                for call in spawn.call_args_list[1:]:
                    self.assertEqual(call.args[0], g.ssh_cmd('user@client.example'))
                ai.terminate.assert_called_once()
                retry.terminate.assert_called_once()
                ssh.terminate.assert_not_called()

    def test_truncated_health(self):
        with patch.object(g, 'build_opener', side_effect=g.HTTPException()):
            self.assertFalse(g.ready())
