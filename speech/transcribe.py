"""Local German dictation. Output contains text, status and a scalar level, never audio."""

import base64
import json
import math
import os
import queue
import re
import sys
import threading
import time
import wave
from collections import deque
from pathlib import Path

os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
os.environ["OPENBLAS_NUM_THREADS"] = "1"
os.environ["OMP_NUM_THREADS"] = "1"
os.environ["TOKENIZERS_PARALLELISM"] = "false"

RATE = 16000
FRAMES = 480  # 30 ms of mono PCM16
BLOCK = FRAMES * 2
SILENCE = bytes(BLOCK)
WRITE_LOCK = threading.Lock()


def emit(kind, text=None):
    entry = {"type": kind}
    if kind == "level":
        entry["value"] = text
    elif text is not None:
        entry["text"] = text
    with WRITE_LOCK:
        print(json.dumps(entry, ensure_ascii=False), flush=True)


class Turns:
    """Keep 300 ms of pre-roll and allow natural pauses within a sentence."""

    def __init__(self, level=None):
        import webrtcvad

        self.level = level
        self.next_level = 0.0
        self.nonzero = False
        self.detector = webrtcvad.Vad(2)
        self.recent = deque(maxlen=10)
        self.voiced = deque(maxlen=5)
        self.audio = []
        self.quiet = 0

    def meter(self, pcm=None):
        # Meter only speech, on the consumer thread. Throttle in wall time so
        # an audio backlog after decoding cannot flood the Windows UI.
        if self.level is None or (pcm is None and not self.nonzero):
            return
        now = time.monotonic()
        if now < self.next_level:
            return
        value = 0.0
        if pcm is not None:
            import numpy as np

            samples = np.frombuffer(pcm, dtype="<i2").astype(np.float32)
            rms = math.sqrt(float(samples @ samples) / FRAMES)
            # Compress the range between quiet speech and close-mic peaks.
            value = round(min(1.0, math.sqrt(max(0.0, rms - 60.0) / 5400.0)), 3)
        if value or self.nonzero:
            self.level(value)
            self.nonzero = value > 0
            self.next_level = now + 0.085

    def feed(self, pcm, onset):
        speech = self.detector.is_speech(pcm, RATE)
        if not self.audio:
            self.recent.append(pcm)
            self.voiced.append(speech)
            if sum(self.voiced) >= 3:
                self.audio = list(self.recent)
                self.recent.clear()
                self.voiced.clear()
                onset()
            self.meter(pcm if self.audio and speech else None)
            return None

        self.meter(pcm if speech else None)
        self.audio.append(pcm)
        self.quiet = 0 if speech else self.quiet + 1
        if self.quiet < 24 and len(self.audio) < 910:
            return None
        # Keep a little trailing silence. Bound the total audio held in memory.
        end = len(self.audio) - max(0, self.quiet - 6)
        result = b"".join(self.audio[:end])
        self.audio.clear()
        self.quiet = 0
        return result


def load_model():
    from faster_whisper import WhisperModel

    directory = Path(os.environ["LOCALAPPDATA"]) / "VitiSkyBridge" / "speech" / "small"
    for filename in ("config.json", "model.bin", "tokenizer.json", "vocabulary.txt"):
        if not (directory / filename).is_file():
            raise FileNotFoundError(filename)
    return WhisperModel(
        str(directory), device="cpu", compute_type="int8",
        cpu_threads=min(8, max(2, (os.cpu_count() or 4) // 2)),
        num_workers=1, local_files_only=True,
    )


def recognize(model, pcm, interrupt=False):
    import numpy as np

    audio = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768
    if not len(audio) or np.max(np.abs(audio)) < 0.003:
        return ""
    segments, _ = model.transcribe(
        audio, language="de", task="transcribe", beam_size=1 if interrupt else 3,
        temperature=0.0, condition_on_previous_text=False, without_timestamps=True,
        vad_filter=False, max_new_tokens=24 if interrupt else 280,
    )
    text = " ".join(
        s.text.strip() for s in segments
        if s.avg_logprob > -1.0 and s.no_speech_prob < 0.75 and s.compression_ratio < 2.4
    )
    return " ".join(text.split())


def normalized(words):
    return " ".join(re.findall(r"[a-zäöü]+", words.casefold().replace("stopp", "stop")))


def interruption(words, reference):
    """A playback probe may cancel speech, never consent or submit an instruction."""
    candidate = normalized(words)
    if not re.fullmatch(
        r"(?:hey |bitte |nein )?(?:stop|halt|abbrechen|abbruch|pause|genug|hör auf|"
        r"warte(?: kurz| mal)?|moment(?: mal)?|einen moment|einen augenblick|"
        r"lass mich (?:reden|ausreden)|sei (?:leise|still)|brich ab)(?: bitte)?",
        candidate,
    ):
        return False
    keyword = re.sub(r"^(?:hey|bitte|nein) ", "", candidate).removesuffix(" bitte")
    return keyword not in normalized(reference)


class Playback:
    """Monitor one response. A headset permits onset alone. Speakers require
    a local stop phrase after first rejecting correlated playback frames.
    No PCM or candidate words leave this class.
    """

    def __init__(self, phrase="", reference=None):
        import numpy as np
        import webrtcvad

        self.phrase = phrase
        self.reference = None if reference is None else np.frombuffer(reference, dtype="<i2").astype(np.float32)
        self.detector = webrtcvad.Vad(2)
        self.position = 0
        self.aligned = False
        self.gain = 0.0
        self.path = None
        self.echo = False
        self.voiced = deque(maxlen=7)
        self.before = deque(maxlen=10)
        self.audio = []
        self.quiet = 0
        self.triggered = False

    def residual(self, frame):
        import numpy as np

        # Estimate device delay by normalized cross-correlation with the exact
        # synthesized voice. Track only a narrow neighborhood once aligned.
        center = self.position
        self.position += FRAMES
        self.echo = False
        if self.reference is None or float(frame @ frame) < FRAMES * 80 ** 2:
            return frame
        radius = 240 if self.aligned else RATE
        start = max(0, center - radius)
        source = self.reference[start:center + radius + FRAMES]
        if len(source) < FRAMES:
            return frame
        dots = np.correlate(source, frame, mode="valid")
        energy = np.empty(len(source) + 1, dtype=np.float64)
        energy[0] = 0
        np.cumsum(source * source, dtype=np.float64, out=energy[1:])
        power = energy[FRAMES:] - energy[:-FRAMES]
        score = (dots * dots) / (np.maximum(power, FRAMES * 25 ** 2) * float(frame @ frame))
        lag = int(np.argmax(score))
        if score[lag] < 0.30:
            if self.aligned and center + FRAMES <= len(self.reference):
                return frame - self.prediction(center)
            return frame
        self.position = start + lag + FRAMES
        gain = float(dots[lag] / power[lag])
        if not self.aligned or score[lag] > 0.80:
            self.gain = gain
        self.aligned = True
        self.echo = score[lag] >= 0.91
        # Estimate a short acoustic path once from a clean, loud echo. Keep
        # that estimate fixed while a second voice overlaps the loudspeaker.
        index = start + lag
        if self.path is None and index >= 128 and score[lag] > 0.95 and power[lag] > FRAMES * 1200 ** 2:
            windows = np.lib.stride_tricks.sliding_window_view(
                self.reference[index - 128:index + FRAMES], 129).copy()
            gram = windows.T @ windows
            gram.flat[::gram.shape[0] + 1] += float(power[lag]) * 0.01
            self.path = np.linalg.solve(gram, windows.T @ frame)[::-1]
        if self.path is not None:
            predicted = self.prediction(index)
            if float(predicted @ predicted) <= 2 * float(frame @ frame):
                return frame - predicted
        return frame - source[lag:lag + FRAMES] * gain

    def prediction(self, index):
        import numpy as np

        if self.path is not None and index >= 128:
            return np.convolve(self.reference[index - 128:index + FRAMES], self.path, mode="valid")
        return self.reference[index:index + FRAMES] * self.gain

    def feed(self, pcm, model):
        import numpy as np

        if self.triggered:
            return False
        samples = self.residual(np.frombuffer(pcm, dtype="<i2").astype(np.float32))
        clean = samples.clip(-32768, 32767).astype("<i2").tobytes()
        active = self.detector.is_speech(clean, RATE) and not self.echo and float(samples @ samples) > FRAMES * 120 ** 2
        self.voiced.append(active)
        if self.reference is None:
            self.triggered = sum(self.voiced) >= 5
            return self.triggered
        if not self.audio:
            self.before.append(clean)
            if sum(self.voiced) >= 3:
                self.audio = list(self.before)
                self.before.clear()
            return False
        self.audio.append(clean)
        self.quiet = 0 if active else self.quiet + 1
        if self.quiet < 9 and len(self.audio) < 70:
            return False
        candidate = recognize(model, b"".join(self.audio), interrupt=True)
        self.audio.clear()
        self.voiced.clear()
        self.quiet = 0
        self.triggered = interruption(candidate, self.phrase)
        return self.triggered


class Gate:
    """Invalidate queued and in-flight turns before acknowledging a pause."""

    def __init__(self):
        self.lock = threading.Lock()
        self.closed = threading.Event()
        self.epoch = 0
        self.enabled = True
        self.frames = queue.Queue(maxsize=70)
        self.allow_after = 0.0
        self.playback = None
        self.need_quiet = False

    def reset(self):
        self.epoch += 1
        while True:
            try:
                self.frames.get_nowait()
            except queue.Empty:
                return

    def control(self, command):
        watcher = None
        if command == b"headset":
            watcher = Playback()
        elif command.startswith(b"speaker "):
            _, phrase, pcm = command.split(b" ", 2)
            watcher = Playback(base64.b64decode(phrase, validate=True).decode("utf-8"),
                               base64.b64decode(pcm, validate=True))
        elif command not in (b"pause", b"resume"):
            return
        with self.lock:
            self.reset()
            self.playback = watcher
            self.enabled = command != b"pause"
            if watcher is not None:
                self.need_quiet = True
                self.allow_after = 0.0
                emit("watching")
                return
            # Drop the output-device tail even on high-latency Windows audio paths.
            self.allow_after = time.monotonic() + 0.25
            emit("resumed" if self.enabled else "paused")

    def read_commands(self):
        try:
            pending = bytearray()
            while chunk := os.read(sys.stdin.fileno(), 65536):
                pending.extend(chunk)
                if len(pending) > 3300000:
                    return
                while (end := pending.find(b"\n")) != -1:
                    self.control(bytes(pending[:end]).strip())
                    del pending[:end + 1]
        except (OSError, ValueError):
            pass
        finally:
            with self.lock:
                self.enabled = False
                self.reset()
                self.closed.set()

    def capture(self, samples, count, timing, flags):
        if not self.lock.acquire(blocking=False):
            return
        try:
            if not self.enabled or time.monotonic() < self.allow_after:
                return
            if count != FRAMES or flags.input_overflow or self.frames.full():
                self.reset()
                return
            self.frames.put_nowait((self.epoch, bytes(samples)))
        finally:
            self.lock.release()

    def notify(self, epoch, kind, text=None):
        with self.lock:
            if not self.enabled or epoch != self.epoch:
                return
            if self.playback is not None:
                if kind == "barge":
                    emit("barge")
                return
            if not self.need_quiet and kind != "barge":
                emit(kind, text)


def listen(model):
    import sounddevice as sd

    gate = Gate()
    current = -1
    turns = None
    quiet = 0
    with sd.RawInputStream(
        channels=1, dtype="int16", samplerate=RATE, blocksize=FRAMES,
        callback=gate.capture,
    ) as stream:
        emit("ready")
        threading.Thread(target=gate.read_commands, daemon=True).start()
        while not gate.closed.is_set():
            if current != gate.epoch:
                turns = None
            try:
                epoch, pcm = gate.frames.get(timeout=0.10)
            except queue.Empty:
                if not stream.active:
                    raise RuntimeError("Audio stream stopped")
                continue
            if epoch != gate.epoch:
                continue
            watcher = gate.playback
            if watcher is not None:
                if watcher.feed(pcm, model):
                    gate.notify(epoch, "barge")
                continue
            if turns is None or current != epoch:
                turns = Turns(lambda value: gate.notify(epoch, "level", value))
                current = epoch
                quiet = 0
            if gate.need_quiet:
                # Require a fresh speech boundary after the playback tail. An
                # overlapping utterance must never become a delayed "yes".
                quiet = 0 if turns.detector.is_speech(pcm, RATE) else quiet + 1
                if quiet >= 6:
                    with gate.lock:
                        if gate.epoch == epoch:
                            gate.need_quiet = False
                continue
            audio = turns.feed(pcm, lambda: gate.notify(epoch, "speech"))
            if audio is not None and epoch == gate.epoch:
                text = recognize(model, audio)
                del audio
                turns.meter()
                if text:
                    gate.notify(epoch, "text", text)
                else:
                    gate.notify(epoch, "silence")


def pipe_test(model, filename):
    """Run a bounded synthetic PCM test input through the real VAD and decoder."""
    with wave.open(filename, "rb") as source:
        if (source.getframerate(), source.getnchannels(), source.getsampwidth()) != (RATE, 1, 2):
            raise ValueError("Expected 16 kHz mono PCM16")
        if source.getnframes() > RATE * 30:
            raise ValueError("Test input too long")
        data = source.readframes(source.getnframes())
    turns = Turns(lambda value: emit("level", value))
    emit("ready")
    count = 0
    data = SILENCE * 10 + data + SILENCE * 36
    for pos in range(0, len(data) - BLOCK + 1, BLOCK):
        pcm = turns.feed(data[pos:pos + BLOCK], lambda: emit("speech"))
        if pcm:
            text = recognize(model, pcm)
            turns.meter()
            if text:
                emit("text", text)
                count += 1
    if count == 0:
        raise ValueError("No speech detected")


def main():
    sys.stdout.reconfigure(encoding="utf-8", errors="strict", newline="\n")
    try:
        model = load_model()
        if sys.argv[1:] == ["--self-test"]:
            turns = Turns()
            for _ in range(60):
                if turns.feed(SILENCE, lambda: None) is not None or turns.audio:
                    raise RuntimeError("Silence misclassified")
            emit("ready")
        elif len(sys.argv) == 3 and sys.argv[1] == "--pipe-test":
            pipe_test(model, sys.argv[2])
        elif len(sys.argv) == 1:
            listen(model)
        else:
            raise ValueError("Unsupported option")
    except (ImportError, FileNotFoundError):
        emit("error", "Lokales Sprachmodell fehlt. Bitte die Sprachinstallation prüfen.")
        return 2
    except Exception as exc:
        # Never log microphone contents, local paths or host details.
        emit("error", "Spracherkennung nicht verfügbar. Mikrofon oder Sprachmodell prüfen. "
             + type(exc).__name__)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
