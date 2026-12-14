"""Local German dictation worker. Only transcribed text and lifecycle events leave this process."""

import json
import os
import queue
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
    if text is not None:
        entry["text"] = text
    with WRITE_LOCK:
        print(json.dumps(entry, ensure_ascii=False), flush=True)


class Turns:
    """Keep 300 ms of pre-roll and allow natural pauses within a sentence."""

    def __init__(self):
        import webrtcvad

        self.detector = webrtcvad.Vad(2)
        self.recent = deque(maxlen=10)
        self.voiced = deque(maxlen=5)
        self.audio = []
        self.quiet = 0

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
            return None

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


def recognize(model, pcm):
    import numpy as np

    audio = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768
    if not len(audio) or np.max(np.abs(audio)) < 0.003:
        return ""
    segments, _ = model.transcribe(
        audio, language="de", task="transcribe", beam_size=3,
        temperature=0.0, condition_on_previous_text=False, without_timestamps=True,
        vad_filter=False, max_new_tokens=280,
    )
    text = " ".join(
        s.text.strip() for s in segments
        if s.avg_logprob > -1.0 and s.no_speech_prob < 0.75 and s.compression_ratio < 2.4
    )
    return " ".join(text.split())


class Gate:
    """Invalidate queued and in-flight turns before acknowledging a pause."""

    def __init__(self):
        self.lock = threading.Lock()
        self.closed = threading.Event()
        self.epoch = 0
        self.enabled = True
        self.frames = queue.Queue(maxsize=70)
        self.allow_after = 0.0

    def reset(self):
        self.epoch += 1
        while True:
            try:
                self.frames.get_nowait()
            except queue.Empty:
                return

    def control(self, command):
        if command not in (b"pause", b"resume"):
            return
        with self.lock:
            self.reset()
            self.enabled = command == b"resume"
            # Drop the output-device tail even on high-latency Windows audio paths.
            self.allow_after = time.monotonic() + 0.25
            emit("resumed" if self.enabled else "paused")

    def read_commands(self):
        try:
            pending = b""
            while chunk := os.read(sys.stdin.fileno(), 512):
                lines = (pending + chunk).split(b"\n")
                pending = lines.pop()[-32:]
                for line in lines:
                    self.control(line.strip())
        except OSError:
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
            if self.enabled and epoch == self.epoch:
                emit(kind, text)


def listen(model):
    import sounddevice as sd

    gate = Gate()
    current = -1
    turns = None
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
            if turns is None or current != epoch:
                turns = Turns()
                current = epoch
            audio = turns.feed(pcm, lambda: gate.notify(epoch, "speech"))
            if audio is not None and epoch == gate.epoch:
                text = recognize(model, audio)
                del audio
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
    turns = Turns()
    emit("ready")
    count = 0
    data = SILENCE * 10 + data + SILENCE * 36
    for pos in range(0, len(data) - BLOCK + 1, BLOCK):
        pcm = turns.feed(data[pos:pos + BLOCK], lambda: emit("speech"))
        if pcm:
            text = recognize(model, pcm)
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
