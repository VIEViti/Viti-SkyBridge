using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        TaskCompletionSource<bool> pause, resume;
        SafeFileHandle job;
        Process process;
        volatile bool disposed;
        bool muted;
        internal int ProcessId { get { return process.Id; } }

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
                    else if (kind == "error") { failure = content ?? failure; break; }
                    else if (!muted && kind == "speech") speech();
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
            var ack = Signal();
            if (mute) pause = ack; else resume = ack;
            await process.StandardInput.WriteLineAsync(mute ? "pause" : "resume");
            await process.StandardInput.FlushAsync();
            if (await Task.WhenAny(ack.Task, Task.Delay(2500)) != ack.Task)
                throw new TimeoutException("Die Mikrofonpause konnte nicht bestätigt werden.");
            await ack.Task;
            muted = mute;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ready.TrySetCanceled();
            if (pause != null) pause.TrySetCanceled();
            if (resume != null) resume.TrySetCanceled();
            if (job != null) job.Dispose();
            if (process != null) process.Dispose();
        }
    }
}
