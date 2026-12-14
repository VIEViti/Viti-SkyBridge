using System;
using System.Collections.Generic;
using System.IO;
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
        private volatile SpeechRecognitionEngine active;
        private bool disposed;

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

        public void Start()
        {
            if (disposed) throw new ObjectDisposedException("Voice");
            if (active != null) throw new InvalidOperationException("Sprache ist bereits aktiv.");
            var engine = CreateEngine();
            try
            {
                engine.SetInputToDefaultAudioDevice();
                engine.SpeechRecognized += Recognized;
                engine.RecognizeCompleted += Completed;
                active = engine;
                engine.RecognizeAsync(RecognizeMode.Multiple);
            }
            catch
            {
                active = null;
                engine.Dispose();
                throw;
            }
        }

        private void Recognized(object sender, SpeechRecognizedEventArgs args)
        {
            string value = Decode(args.Result);
            if (value != null && active == sender) command(value);
        }

        private void Completed(object sender, RecognizeCompletedEventArgs args)
        {
            if (active != sender) return;
            command("stopp");
            status(args.Error == null ? "Spracherkennung beendet." :
                "Spracherkennung beendet. " + args.Error.Message);
        }

        public void Dispose()
        {
            disposed = true;
            var engine = active;
            active = null;
            if (engine == null) return;
            engine.SpeechRecognized -= Recognized;
            engine.RecognizeCompleted -= Completed;
            try { engine.RecognizeAsyncCancel(); }
            catch (InvalidOperationException) { } // Already stopped
            finally { engine.Dispose(); }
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
