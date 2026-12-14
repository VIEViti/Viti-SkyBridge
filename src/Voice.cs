using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace SkyBridge
{
    // Closed local grammar. No dictation, shell commands, network or audio files.
    internal sealed class Voice : IDisposable
    {
        private static readonly Dictionary<string, string> Commands =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Stopp", "stopp" },
                { "Notaus", "stopp" },
                { "Brücke Stopp", "stopp" },
                { "Brücke Pause", "pause" },
                { "Brücke Live", "live" },
                { "Brücke Lesen", "lesen" },
                { "Brücke Klick", "klick" },
                { "Brücke Doppelklick", "doppelklick" },
                { "Brücke Rechtsklick", "rechtsklick" },
                { "Brücke Hoch", "hoch" },
                { "Brücke Runter", "runter" },
                { "Brücke Tabulator", "taste Tab" },
                { "Brücke Eingabe", "taste Enter" },
                { "Brücke Escape", "taste Escape" },
                { "Brücke Links", "taste Links" },
                { "Brücke Rechts", "taste Rechts" }
            };

        private readonly Action<string> command;
        private readonly Action<string> status;
        private Process active;
        private SafeFileHandle job;
        private volatile bool disposed;
        internal int ProcessId { get { return active.Id; } }

        public Voice(Action<string> command, Action<string> status)
        {
            if (command == null) throw new ArgumentNullException("command");
            if (status == null) throw new ArgumentNullException("status");
            this.command = command;
            this.status = status;
        }

        private static SpeechRecognitionEngine CreateEngine()
        {
            RecognizerInfo german = null;
            foreach (var info in SpeechRecognitionEngine.InstalledRecognizers())
            {
                if (info.Culture.TwoLetterISOLanguageName != "de") continue;
                german = info;
                if (info.Culture.Name == "de-DE") break;
            }
            if (german == null)
                throw new InvalidOperationException("Deutsche Windows-Desktop-Spracherkennung fehlt.");

            var engine = new SpeechRecognitionEngine(german);
            try
            {
                var choices = new Choices();
                foreach (var pair in Commands)
                {
                    choices.Add(pair.Key);
                    if (pair.Value == "stopp") continue;
                    // Give similar utterances a non-action match instead of forcing
                    // phrases such as "Bitte Klick" into the nearest valid command.
                    string word = pair.Key.Substring("Brücke ".Length);
                    foreach (string prefix in new[] { "", "Bitte ", "Klicke ", "Zurück nach ", "Prüfe " })
                        choices.Add(prefix + word);
                }
                var grammar = new GrammarBuilder { Culture = german.Culture };
                grammar.Append(choices);
                engine.LoadGrammar(new Grammar(grammar));
                return engine;
            }
            catch
            {
                engine.Dispose();
                throw;
            }
        }

        private static string Decode(RecognitionResult result)
        {
            string value;
            if (result == null || !Commands.TryGetValue(result.Text, out value)) return null;
            if (value == "stopp" || value == "pause") return value;
            // German desktop recognizers can assign a low score to the wake word.
            // Require both a phrase match and a confident final command word.
            if (result.Words.Count < 2 || result.Confidence < 0.32f ||
                result.Words[result.Words.Count - 1].Confidence < 0.50f) return null;
            return value;
        }

        // Keep the audio device in a separate process. Some Windows drivers can
        // block indefinitely during SAPI cancellation. Closing the job does not
        // wait on SAPI or depend on the recognizer's event loop.
        public async Task StartAsync()
        {
            if (disposed || active != null) throw new InvalidOperationException("Sprache ist bereits aktiv.");
            job = ChildJob.Create();
            var start = new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, "--speech-worker") {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            active = new Process { StartInfo = start };
            ChildJob.Start(job, active);
            var reader = active.StandardOutput;
            active.StandardInput.WriteLine("start");
            active.StandardInput.Flush();
            var first = reader.ReadLineAsync();
            if (await Task.WhenAny(first, Task.Delay(8000)) != first)
                throw new TimeoutException("Das Audiogerät antwortet nicht.");
            var hello = await first;
            if (hello == "language") throw new InvalidOperationException("Deutsche Windows-Desktop-Spracherkennung fehlt.");
            if (hello != "ready" || disposed)
                throw new InvalidOperationException("Standardmikrofon und Windows-Spracherkennung prüfen.");
            Listen(reader);
        }

        private async void Listen(StreamReader reader)
        {
            try
            {
                string value;
                while (!disposed && (value = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                    if (!disposed && Commands.ContainsValue(value)) command(value);
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                if (!disposed)
                {
                    status("Spracherkennung beendet.");
                    command("stopp");
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (job != null) job.Dispose();
            if (active != null) active.Dispose();
        }

        internal static void Worker()
        {
            // No audio or recognized free text crosses this pipe. The parent
            // sends the handshake only after assignment to the kill-on-close job.
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected || Console.ReadLine() != "start") return;
            Task.Run(delegate {
                SpeechRecognitionEngine engine;
                try { engine = CreateEngine(); }
                catch { Console.WriteLine("language"); return; }
                try
                {
                    engine.SetInputToDefaultAudioDevice();
                    engine.SpeechRecognized += delegate(object sender, SpeechRecognizedEventArgs e) {
                        var value = Decode(e.Result);
                        if (value != null) Console.WriteLine(value);
                    };
                    engine.RecognizeCompleted += delegate { Console.WriteLine("stopp"); };
                    engine.RecognizeAsync(RecognizeMode.Multiple);
                    Console.WriteLine("ready");
                    Console.ReadLine();
                    GC.KeepAlive(engine);
                }
                catch { Console.WriteLine("failed"); }
            }).GetAwaiter().GetResult();
        }

        // Runs the same grammar and decoder without opening a microphone or speaker.
        public static string SelfTest()
        {
            using (var engine = CreateEngine())
            using (var synth = new SpeechSynthesizer())
            {
                try { engine.UpdateRecognizerSetting("AdaptationOn", 0); }
                catch (KeyNotFoundException) { } // Optional engine setting
                foreach (var v in synth.GetInstalledVoices())
                {
                    if (!v.Enabled || v.VoiceInfo.Culture.TwoLetterISOLanguageName != "de") continue;
                    synth.SelectVoice(v.VoiceInfo.Name);
                    break;
                }
                if (synth.Voice.Culture.TwoLetterISOLanguageName != "de")
                    throw new InvalidOperationException("Deutsche Desktop-Teststimme fehlt.");
                foreach (var pair in Commands)
                    CheckPhrase(engine, synth, pair.Key, pair.Value);
                foreach (var phrase in new[] { "Klick", "Bitte Klick", "Doppelklick", "Eingabe" })
                    CheckPhrase(engine, synth, phrase, null);
                return Commands.Count + " Sprachbefehle und 4 Gegenproben mit " + synth.Voice.Name;
            }
        }

        private static void CheckPhrase(SpeechRecognitionEngine engine, SpeechSynthesizer synth,
                                        string phrase, string expected)
        {
            using (var wave = new MemoryStream())
            {
                var prompt = new PromptBuilder(synth.Voice.Culture);
                prompt.AppendBreak(TimeSpan.FromMilliseconds(400));
                prompt.AppendText(phrase);
                prompt.AppendBreak(TimeSpan.FromMilliseconds(400));
                synth.SetOutputToWaveStream(wave);
                synth.Speak(prompt);
                synth.SetOutputToNull();
                wave.Position = 0;
                engine.SetInputToWaveStream(wave);
                string actual = Decode(engine.Recognize(TimeSpan.FromSeconds(4)));
                engine.SetInputToNull();
                if (actual != expected)
                    throw new InvalidOperationException("Sprachtest fehlgeschlagen bei „" + phrase + "“.");
            }
        }
    }
}
