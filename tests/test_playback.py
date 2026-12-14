"""Offline tests for local playback interruption. No audio devices or network."""

import base64
import contextlib
import io
import json
import runpy
import unittest
from pathlib import Path
from unittest.mock import Mock, patch

import numpy as np

worker = runpy.run_path(str(Path(__file__).resolve().parents[1] / "speech" / "transcribe.py"))
Gate, Playback, Turns = (worker[key] for key in ("Gate", "Playback", "Turns"))
block = worker["BLOCK"]
silent = worker["SILENCE"]


def frames(signal):
    data = np.asarray(signal, dtype="<i2").tobytes()
    return [data[i:i + block] for i in range(0, len(data) - block + 1, block)]


class PlaybackTests(unittest.TestCase):
    def setUp(self):
        rng = np.random.default_rng(42)
        self.source = rng.integers(-9000, 9000, 24000, dtype=np.int16)
        self.other = frames(rng.integers(-3000, 3000, 23040, dtype=np.int16))

    def test_onset_arrives_before_decoding(self):
        turns = Turns()
        turns.detector = Mock(is_speech=lambda *_: True)
        onset = Mock()
        for frame in self.other[:3]:
            self.assertIsNone(turns.feed(frame, onset))
        onset.assert_called_once()

    def test_headset_requires_sustained_voice_and_fires_once(self):
        watcher = Playback()
        watcher.detector = Mock(is_speech=lambda *_: True)
        for frame in [silent] * 10 + self.other[:4]:
            self.assertFalse(watcher.feed(frame, None))
        self.assertTrue(watcher.feed(self.other[4], None))
        self.assertFalse(watcher.feed(self.other[5], None))

    def test_room_echo_does_not_invoke_decoder(self):
        watcher = Playback("Bitte warte kurz", self.source.tobytes())
        room = self.source * 0.3 + np.roll(self.source, 113) * 0.04
        watcher.detector = Mock(is_speech=lambda *_: True)
        with patch.dict(watcher.feed.__globals__, recognize=Mock(side_effect=AssertionError)):
            for frame in [silent] * 8 + frames(room) + [silent] * 12:
                self.assertFalse(watcher.feed(frame, None))
        self.assertTrue(watcher.aligned)

    def test_speakers_require_explicit_interruption_not_an_echo(self):
        for phrase, heard, expected in (
            ("Hier ist der Text.", "Stopp!", True),
            ("Hier ist der Text.", "Warte kurz.", True),
            ("Sag bitte Stopp.", "Stop!", False),
            ("Hier ist der Text.", "Ja, bitte.", False),
            ("Hier ist der Text.", "Öffne den Editor.", False),
        ):
            watcher = Playback(phrase, self.source.tobytes())
            watcher.detector = Mock(is_speech=lambda *_: True)
            decoder = Mock(return_value=heard)
            with self.subTest(heard=heard), patch.dict(watcher.feed.__globals__, recognize=decoder):
                hits = sum(watcher.feed(frame, None) for frame in self.other + [silent] * 15)
                self.assertEqual(hits, int(expected))
                decoder.assert_called_once()

    def test_only_cancellation_can_leave_playback_mode(self):
        gate = Gate()
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            gate.control(b"speaker " + base64.b64encode(b"Antwort") + b" " +
                         base64.b64encode(self.source.tobytes()))
            old = gate.epoch
            gate.notify(old, "text", "Ja")
            gate.notify(old, "speech")
            gate.notify(old, "barge")
            gate.control(b"resume")
            gate.notify(old, "text", "Ja")
            gate.notify(old, "barge")
            gate.notify(gate.epoch, "barge")
            gate.control(b"pause")
            gate.notify(gate.epoch, "text", "Ja")
        self.assertTrue(gate.need_quiet)
        self.assertEqual([json.loads(line)["type"] for line in out.getvalue().splitlines()],
                         ["watching", "barge", "resumed", "paused"])


if __name__ == "__main__":
    unittest.main()
