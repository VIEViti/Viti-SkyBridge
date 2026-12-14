using System;
using System.Diagnostics;
using System.IO;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyBridge
{
    internal static class Speaker
    {
        internal const int MaxLength = 600;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        public static Task SpeakAsync(string text, CancellationToken token)
        {
            return Task.Run(() => Run(text, false, token), token);
        }

        public static string SelfTest()
        {
            Run("Guten Tag! Schön, dass du da bist. Grüße aus dem Übungsraum.", true, CancellationToken.None);
            return "Deutsche Sprachausgabe im Arbeitsspeicher";
        }

        // Text only crosses the anonymous pipe. Nothing is written to a file
        // or exposed in the command line, including during cancellation.
        static void Run(string text, bool test, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (String.IsNullOrWhiteSpace(text)) return;
            if (text.Length > MaxLength) throw new ArgumentException("Antwort zu lang für die Sprachausgabe.");
            byte[] data = Utf8.GetBytes((test ? "T" : "P") + text);
            var info = new ProcessStartInfo(Application.ExecutablePath, "--speak-worker") {
                CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var job = ChildJob.Create())
            using (var process = new Process { StartInfo = info })
            {
                limit.CancelAfter(TimeSpan.FromSeconds(test ? 15 : 65));
                ChildJob.Start(job, process);
                using (limit.Token.Register(() => ChildJob.TerminateJobObject(job, 1)))
                {
                    var error = process.StandardError.ReadToEndAsync();
                    try
                    {
                        process.StandardInput.BaseStream.Write(data, 0, data.Length);
                        process.StandardInput.Close();
                    }
                    catch (IOException) { if (!limit.IsCancellationRequested) throw; }
                    string status = process.StandardOutput.ReadToEnd().Trim();
                    process.WaitForExit();
                    error.GetAwaiter().GetResult();
                    token.ThrowIfCancellationRequested();
                    if (limit.IsCancellationRequested) throw new TimeoutException("Die Sprachausgabe reagiert nicht.");
                    if (status == "language") throw new InvalidOperationException("Deutsche Windows-Desktop-Stimme fehlt.");
                    if (process.ExitCode != 0 || status != "ok")
                        throw new InvalidOperationException("Sprachausgabe fehlgeschlagen. Windows-Audiogerät prüfen.");
                }
            }
        }

        public static void Worker()
        {
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return;
            try
            {
                string text;
                bool test;
                using (var reader = new StreamReader(Console.OpenStandardInput(), Utf8, false))
                {
                    int mode = reader.Read();
                    if (mode != 'T' && mode != 'P') return;
                    test = mode == 'T';
                    var buffer = new char[MaxLength + 1];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length == 0 || length > MaxLength) return;
                    text = new string(buffer, 0, length);
                }

                using (var audio = test ? new MemoryStream() : null)
                using (var synth = new SpeechSynthesizer())
                {
                    string german = null;
                    foreach (var voice in synth.GetInstalledVoices())
                    {
                        if (!voice.Enabled || voice.VoiceInfo.Culture.TwoLetterISOLanguageName != "de") continue;
                        german = voice.VoiceInfo.Name;
                        if (voice.VoiceInfo.Culture.Name == "de-DE") break;
                    }
                    if (german == null) { Console.WriteLine("language"); return; }
                    synth.SelectVoice(german);
                    if (test) synth.SetOutputToWaveStream(audio);
                    else synth.SetOutputToDefaultAudioDevice();

                    // Never treat model text as SSML. Speak returns after playback.
                    synth.Speak(new Prompt(text, SynthesisTextFormat.Text));
                    if (test)
                    {
                        synth.SetOutputToNull();
                        if (audio.Length < 4096 || Encoding.ASCII.GetString(audio.GetBuffer(), 0, 4) != "RIFF") return;
                    }
                }
                Console.WriteLine("ok");
            }
            catch (Exception) { Console.WriteLine("error"); }
        }
    }
}
