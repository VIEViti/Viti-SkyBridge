using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

namespace SkyBridge
{
    // One local, offline recognizer per explicitly started conversation.
    // The Windows venv launcher spawns the actual interpreter inside the same job.
    internal sealed class Transcriber : IDisposable
    {
        internal static readonly string Python = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"VitiSkyBridge\speech\venv\Scripts\python.exe");
        internal static readonly string Script = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"speech\transcribe.py");
        readonly Action<string> text;
        readonly Action<string> error;
        readonly Action speech;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly TaskCompletionSource<bool> ready = Signal();
        TaskCompletionSource<bool> pause, resume, playback;
        SafeFileHandle job;
        Process process;
        volatile bool disposed;
        bool muted;
        bool interruptible;
        internal int ProcessId { get { return process.Id; } }
        public event Action<double> Level;
        public event Action SpeechStart;
        public event Action BargeIn;

        public Transcriber(Action<string> text, Action<string> error, Action speech)
        {
            this.text = text;
            this.error = error;
            this.speech = speech;
        }

        static TaskCompletionSource<bool> Signal()
        {
            return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public async Task StartAsync(string testWave = null)
        {
            if (disposed || process != null) throw new InvalidOperationException("Spracherkennung bereits gestartet.");
            if (!File.Exists(Python) || !File.Exists(Script))
                throw new InvalidOperationException("Lokales Sprachmodell fehlt. Bitte die Sprachinstallation ausführen.");
            string args = "-I -u \"" + Script + "\"";
            if (testWave != null) args += " --pipe-test \"" + Path.GetFullPath(testWave) + "\"";
            var start = new ProcessStartInfo(Python, args) {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(Script)
            };
            start.EnvironmentVariables["HF_HUB_OFFLINE"] = "1";
            start.EnvironmentVariables["HF_HUB_DISABLE_TELEMETRY"] = "1";
            job = ChildJob.Create(2);
            process = new Process { StartInfo = start };
            ChildJob.Start(job, process);
            // Do not retain runtime diagnostics or audio in log files.
            process.ErrorDataReceived += delegate { };
            process.BeginErrorReadLine();
            Listen(process.StandardOutput, testWave != null);
            if (await Task.WhenAny(ready.Task, Task.Delay(60000)) != ready.Task)
                throw new TimeoutException("Lokale Spracherkennung antwortet nicht.");
            await ready.Task;
        }

        // All transitions and input delivery are serialized on the WinForms context.
        async void Listen(StreamReader reader, bool test)
        {
            string failure = "Lokale Spracherkennung beendet. Bitte das Standardmikrofon prüfen.";
            try
            {
                string line;
                while (!disposed && (line = await reader.ReadLineAsync()) != null)
                {
                    if (disposed) return;
                    if (line.Length > 12000) break;
                    var item = json.Deserialize<Dictionary<string, object>>(line);
                    object value;
                    string kind = item.TryGetValue("type", out value) ? value as string : null;
                    string content = item.TryGetValue("text", out value) ? value as string : null;
                    if (kind == "ready") ready.TrySetResult(true);
                    else if (kind == "paused" && pause != null) pause.TrySetResult(true);
                    else if (kind == "resumed" && resume != null) resume.TrySetResult(true);
                    else if (kind == "watching" && playback != null && !playback.Task.IsCompleted)
                    {
                        interruptible = true;
                        playback.TrySetResult(true);
                    }
                    else if (kind == "error") { failure = content ?? failure; break; }
                    else if (muted && interruptible && kind == "barge")
                    {
                        interruptible = false;
                        var interrupt = BargeIn;
                        if (interrupt != null) interrupt();
                    }
                    else if (!muted && kind == "speech")
                    {
                        var start = SpeechStart;
                        if (start != null) start();
                        if (!disposed && !muted) speech();
                    }
                    else if (!muted && kind == "level" && item.TryGetValue("value", out value) &&
                        (value is decimal || value is double || value is int))
                    {
                        double amplitude = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
                        var handler = Level;
                        if (handler != null && amplitude >= 0 && amplitude <= 1) handler(amplitude);
                    }
                    else if (!muted && kind == "text" && !String.IsNullOrWhiteSpace(content) && content.Length <= 2000)
                        text(content.Trim());
                }
            }
            catch (Exception ex) { failure = "Spracherkennung unterbrochen. " + ex.Message; }
            if (!disposed && !ready.TrySetException(new InvalidOperationException(failure)) && !test) error(failure);
        }

        public async Task MuteAsync(bool mute)
        {
            if (disposed) throw new OperationCanceledException();
            muted = true;
            interruptible = false;
            var ack = Signal();
            if (mute) pause = ack; else resume = ack;
            await CommandAsync(mute ? "pause" : "resume", ack);
            muted = mute;
        }

        // While speaking, only a one-shot interruption signal can reach the UI.
        // Overlapping microphone audio can never be reused as dictation or consent.
        public async Task BeginPlaybackAsync(string phrase, bool headset = false)
        {
            if (disposed) throw new OperationCanceledException();
            muted = true;
            interruptible = false;
            string command = "headset";
            if (!headset)
            {
                var render = Task.Run(() => Reference(phrase));
                if (await Task.WhenAny(render, Task.Delay(1800)) != render || (command = await render) == null)
                {
                    // Fail closed on systems without a usable local synthesis reference.
                    await MuteAsync(true);
                    return;
                }
            }
            if (disposed) throw new OperationCanceledException();
            playback = Signal();
            await CommandAsync(command, playback);
        }

        // Mirror the local Windows voice into memory only. The anonymous pipe carries
        // synthesized PCM towards the recognizer, never microphone PCM in reverse.
        static string Reference(string phrase)
        {
            if (String.IsNullOrWhiteSpace(phrase) || phrase.Length > 600) return null;
            try
            {
                using (var buffer = new MemoryStream())
                using (var synth = new SpeechSynthesizer())
                {
                    string name = null;
                    foreach (var voice in synth.GetInstalledVoices())
                    {
                        if (!voice.Enabled || voice.VoiceInfo.Culture.TwoLetterISOLanguageName != "de") continue;
                        name = voice.VoiceInfo.Name;
                        if (voice.VoiceInfo.Culture.Name == "de-DE") break;
                    }
                    if (name == null) return null;
                    synth.SelectVoice(name);
                    synth.SetOutputToAudioStream(buffer, new SpeechAudioFormatInfo(16000,
                        AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                    synth.Speak(new Prompt(phrase, SynthesisTextFormat.Text));
                    synth.SetOutputToNull();
                    if (buffer.Length < 960 || buffer.Length > 2400000) return null;
                    return "speaker " + Convert.ToBase64String(Encoding.UTF8.GetBytes(phrase)) + " " +
                        Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
                }
            }
            catch (Exception) { return null; }
        }

        async Task CommandAsync(string command, TaskCompletionSource<bool> ack)
        {
            await process.StandardInput.WriteLineAsync(command);
            await process.StandardInput.FlushAsync();
            if (await Task.WhenAny(ack.Task, Task.Delay(2500)) != ack.Task)
                throw new TimeoutException("Die Mikrofonpause konnte nicht bestätigt werden.");
            await ack.Task;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ready.TrySetCanceled();
            if (pause != null) pause.TrySetCanceled();
            if (resume != null) resume.TrySetCanceled();
            if (playback != null) playback.TrySetCanceled();
            if (job != null) job.Dispose();
            if (process != null) process.Dispose();
        }
    }
}
