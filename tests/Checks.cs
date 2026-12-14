using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed partial class Dashboard
    {
        internal async Task CheckDashboard()
        {
            Show();
            Activate();
            await Task.Delay(150);
            Checks.Verify(hotkeys && !armed && !streaming && voice == null, "safe start and both global hotkeys registered");
            OpenPractice();
            for (int i = 0; i < 50 && frame == null; i++) await Task.Delay(70);
            Checks.Verify(frame != null && !armed && target.Handle == practice.Handle, "practice auto-selection");
            Arm();
            attach.Checked = true;
            var frozen = frame;
            await Task.Delay(1200);
            Checks.Verify(ReferenceEquals(frozen, frame) && !armed && !arm.Enabled, "attachment freezes exact preview and blocks input");
            attach.Checked = false;
            for (int i = 0; i < 30 && frozen == frame; i++) await Task.Delay(70);
            Checks.Verify(frozen != frame && arm.Enabled, "live preview resumes without consent to send");
            Arm();
            Execute("warte 2000\ntext forbidden", false);
            await Task.Delay(260);
            Checks.Verify(executing, "dashboard action in progress");
            DispatchTestHotkey(51);
            await Task.Delay(200);
            Checks.Verify(!executing && !armed && !streaming && !stopped && practice.Field.Text == "", "takeover stops live action");
            DispatchTestHotkey(52);
            Checks.Verify(stopped && !run.Enabled && !targets.Enabled && !live.Enabled && !mic.Enabled, "emergency stop latches");
            Panic();
            Checks.Verify(!stopped && !armed && !streaming && voice == null && !run.Enabled, "reset does not resume control");
            Close();
        }

        // Exercise the same WM_HOTKEY dispatch without sending shortcuts to the desktop.
        void DispatchTestHotkey(int id)
        {
            var msg = System.Windows.Forms.Message.Create(Handle, 0x0312, new IntPtr(id), IntPtr.Zero);
            WndProc(ref msg);
        }
    }

    internal static class Checks
    {
        internal static void Verify(bool pass, string name)
        {
            if (!pass) throw new Exception("FAILED: " + name);
            Console.WriteLine("PASS  " + name);
        }

        [STAThread] static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--speech-worker") { Voice.Worker(); return 0; }
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            int exit = 1;
            using (var form = new Practice())
            {
                form.Shown += async delegate {
                    try
                    {
                        form.Activate();
                        await Task.Delay(350);
                        await Run(form, args);
                        exit = 0;
                    }
                    catch (Exception ex) { Console.Error.WriteLine(ex); }
                    finally { form.Close(); }
                };
                Application.Run(form);
            }
            return exit;
        }

        static async Task Run(Practice form, string[] args)
        {
            var target = Target.List(form.Handle).Single(t => t.Handle == form.Handle);
            var size = target.Bounds().Size;
            Verify(form.ClientSize == size && target.Pid == Process.GetCurrentProcess().Id, "window enumeration + bounds");
            Verify(Frame.Map(new Point(34, 21), new Size(200, 100), new Size(400, 200)) == new Point(69, 43), "preview scaling");
            foreach (string bad in new [] { "klick -2 1", "klick 550 10", "warte 15000", "taste F4", "text xyz\nshell", "text a\tb" })
            {
                bool blocked = false;
                try { Step.Parse(bad, size); } catch (ArgumentException) { blocked = true; }
                Verify(blocked, "invalid action blocked");
            }
            Verify(Dashboard.Proposal("AKTION: klick 34 21", new Size(200, 100), new Size(400, 200)) == "klick 69 43", "GPT coordinate conversion");
            foreach (string bad in new [] { "AKTION: taste Enter", "AKTION: warte 100", "AKTION: klick 1 1", "AKTION: text a\nklick 3 3", "AKTION: text a\tb" })
                Verify(Dashboard.Proposal(bad, Size.Empty, size) == null, "unsafe or imageless proposal rejected");
            Verify(Dashboard.Proposal("Vorschlag\nAKTION: taste Tab", Size.Empty, size) == "taste Tab", "Tab proposal accepted");
            bool blockedScreen = false;
            try { new Controller(new Target { Monitor = "Test" }, size, CancellationToken.None); }
            catch (ArgumentException) { blockedScreen = true; }
            Verify(blockedScreen, "monitor is read-only");
            int signature;
            using (var first = await Task.Run(() => Frame.Capture(target)))
            {
                signature = first.Signature;
                string result = await Reader.ReadAsync(first.Image, CancellationToken.None);
                Verify(result.Contains("482"), "local OCR from live window");
                if (args.Contains("--online"))
                {
                    string answer = await Advisor.AskAsync("Welche Zahl steht in der Überschrift? Antworte nur mit Ziffern.", first.Image, CancellationToken.None);
                    Verify(answer.Contains("482"), "ChatGPT / Codex image response");
                    using (var stop = new CancellationTokenSource(600))
                    {
                        bool canceled = false;
                        try { await Advisor.AskAsync("Antworte kurz.", null, stop.Token); }
                        catch (OperationCanceledException) { canceled = true; }
                        Verify(canceled, "Codex cancellation");
                    }
                }
            }

            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) using (var frame = await Task.Run(() => Frame.Capture(target))) { }
            Console.WriteLine("Mean capture {0:F2} ms", clock.Elapsed.TotalMilliseconds / 20);
            if (!args.Contains("--no-input"))
            {
                if (Native.GetForegroundWindow() != form.Handle)
                {
                    form.Text = "SkyBridge · Für den Eingabetest bitte ins Übungsfenster klicken";
                    form.Activate();
                    for (int i = 0; i < 80 && Native.GetForegroundWindow() != form.Handle; ++i) await Task.Delay(100);
                    await Task.Delay(300);
                }
                Verify(Native.GetForegroundWindow() == form.Handle, "practice is foreground for input tests");
                await TestInput(form, target, size, signature, clock);
            }
            await TestSpeech(args);
        }

        static async Task TestInput(Practice form, Target target, Size size, int signature, Stopwatch clock)
        {
            var controller = new Controller(target, size, CancellationToken.None);
            await controller.Run("klick 90 170\nklick 85 105\ntext Brücke 42\ntaste Links\ntaste Rechts");
            Verify(form.Clicks == 1 && form.Field.Text == "Brücke 42" && form.Field.SelectionStart == 9, "real click + Unicode + arrow keys");
            using (var next = await Task.Run(() => Frame.Capture(target)))
                Verify(next.Signature != signature, "live change detected");
            using (var stop = new CancellationTokenSource(285))
            {
                bool canceled = false;
                clock.Restart();
                try { await new Controller(target, size, stop.Token).Run("warte 2000\ntext forbidden"); }
                catch (OperationCanceledException) { canceled = true; }
                Verify(canceled && form.Field.Text == "Brücke 42" && clock.ElapsedMilliseconds < 1000, "running action interrupted");
            }
            using (var stop = new CancellationTokenSource())
            {
                string mixed = "abcd\U0001F44D" + String.Concat(Enumerable.Repeat("abc\U0001F44D", 198));
                form.Field.Clear();
                var typing = new Controller(target, size, stop.Token).Run("text " + mixed);
                await Task.Delay(250);
                stop.Cancel();
                bool canceled = false;
                try { await typing; } catch (OperationCanceledException) { canceled = true; }
                // Windows may still deliver the final batch already sent before cancellation.
                await Task.Delay(120);
                Verify(canceled && form.Field.Text.Length > 0 && form.Field.Text.Length < mixed.Length, "UI cancellation during Unicode burst");
                form.Field.Text = "Brücke 42";
            }
            using (var second = new Form())
            {
                bool blocked = false;
                var pending = controller.Run("warte 500\ntext forbidden");
                await Task.Delay(210);
                second.Show();
                second.Activate();
                try { await pending; } catch (InvalidOperationException) { blocked = true; }
                Verify(blocked && form.Field.Text == "Brücke 42", "takeover on focus loss");
            }
            using (var app = new Dashboard()) await app.CheckDashboard();
        }

        static async Task TestSpeech(string[] args)
        {
            if (!args.Contains("--skip-voice")) Console.WriteLine("PASS  " + await Task.Run(() => Voice.SelfTest()));
            if (args.Contains("--microphone"))
            {
                int ended = 0;
                using (var voice = new Voice(delegate { }, delegate { Interlocked.Exchange(ref ended, 1); }))
                {
                    await voice.StartAsync();
                    using (var worker = Process.GetProcessById(voice.ProcessId))
                    {
                        await Task.Delay(1000);
                        Verify(!worker.HasExited && Interlocked.CompareExchange(ref ended, 0, 0) == 0, "default microphone initialized for one second");
                        var timer = Stopwatch.StartNew();
                        voice.Dispose();
                        Verify(worker.WaitForExit(2000), "microphone process stopped");
                        Console.WriteLine("Audio process stopped in {0} ms", timer.ElapsedMilliseconds);
                    }
                }
            }
        }
    }
}
