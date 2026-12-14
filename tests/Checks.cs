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
        internal async Task CheckSphere(bool microphone)
        {
            using (var button = new FloatingButton(this, false))
            {
                button.Show();
                await Task.Delay(480);
                Checks.Verify(!Visible && button.Visible && !button.ShowInTaskbar && button.TopMost &&
                    button.FormBorderStyle == FormBorderStyle.None && button.Controls.Count == 0 &&
                    button.HonorsNoActivation && button.Painted >= 3, "one animated layered button without dashboard");
                Checks.Verify(hotkeys && talk == null && voice == null && button.State == MicState.Idle, "idle has no microphone");
                var ball = new Sphere(128);
                ball.Render(0, MicState.Idle, 0, false, false);
                var pixels = (int[])ball.Pixels.Clone();
                ball.Render(.4, MicState.Idle, 0, false, false);
                Checks.Verify(ball.Pixels[0] == 0 && (uint)ball.Pixels[64*128+64] >> 24 == 255 &&
                    !pixels.SequenceEqual(ball.Pixels), "animated surface with transparent surround");
                ball.Render(.4, MicState.Listening, 0, false, false);
                pixels = (int[])ball.Pixels.Clone();
                ball.Render(.4, MicState.Listening, .9, false, false);
                Checks.Verify(!pixels.SequenceEqual(ball.Pixels), "voice amplitude changes sphere");
                Checks.Verify(FloatingButton.Clamp(new Point(120, -500), new Size(100, 100),
                    new Rectangle(-1920, -50, 1920, 1000)) == new Point(-100, -50), "position stays on display");
                for (int i = 0; i < 2; i++)
                {
                    FillMenu(button.ContextMenuStrip);
                    Checks.Verify(button.ContextMenuStrip.Items.Count > 3, "right-click options rebuild");
                }
                button.ContextMenuStrip.Show(button, new Point(0, 0));
                await Task.Delay(150);
                Checks.Verify(button.ContextMenuStrip.Visible, "context menu opens on the sphere");
                button.ContextMenuStrip.Close();
                await CheckInteraction(button);
                ShowControls();
                await Task.Delay(120);
                Checks.Verify(Visible && hotkeys, "optional dashboard uses existing hotkeys");
                Close();
                await Task.Delay(150);
                Checks.Verify(!Visible && !IsDisposed && button.Visible, "closing optional view leaves only the sphere");
                if (microphone)
                {
                    Checks.Verify(!receiveLiveSpeech, "live speech cannot leave the test");
                    button.InvokeButton(IntPtr.Zero);
                    Checks.Verify(talk != null && !Visible && button.State == MicState.Starting, "one click starts without dialog");
                    button.InvokeButton(IntPtr.Zero);
                    Checks.Verify(talk == null && button.State == MicState.Idle, "stop while loading");
                    await Task.Delay(200);
                    EnsurePractice();
                    practice.Activate();
                    // Position the button over our own test surface, away from shell notifications.
                    button.Location = practice.PointToScreen(new Point(310, 140));
                    await Task.Delay(250);
                    await ExerciseButton(button, true);
                    Checks.Verify(target != null && target.Handle == practice.Handle && Native.GetForegroundWindow() == practice.Handle,
                        "button preserves foreground and binds only the active app");
                    for (int i = 0; i < 620 && talk != null && !talk.Listening; ++i) await Task.Delay(100);
                    Checks.Verify(talk != null && talk.Listening && !attach.Checked && !Visible && button.State == MicState.Listening,
                        "real click starts listening without sharing images");

                    SwitchMode();
                    await Task.Delay(180);
                    Checks.Verify(talk != null && talk.Typed && talk.Input == null && editor != null && editor.Visible,
                        "switching from voice closes microphone immediately");
                    SwitchMode();
                    for (int i = 0; i < 620 && talk != null && !talk.Listening; ++i) await Task.Delay(100);
                    Checks.Verify(talk != null && talk.Listening && !talk.Typed && editor == null && talk.Input != null,
                        "switching back restores voice without opening dashboard");
                    button.AccessibilityObject.DoDefaultAction();
                    await Task.Delay(160);
                    Checks.Verify(talk == null && !streaming && button.State == MicState.Idle, "accessible button stops and closes microphone");
                }
                DispatchTestHotkey(52);
                Checks.Verify(stopped && button.State == MicState.Locked, "hotkey latches with hidden dashboard");
                button.InvokeButton(IntPtr.Zero);
                Checks.Verify(!stopped && talk == null && button.State == MicState.Idle, "unlock does not start listening");
                button.Close();
            }
        }

        async Task CheckInteraction(FloatingButton button)
        {
            Checks.Verify(Guide.SelfTest().Length > 0, "marker geometry, alpha and label validation");
            TypeInstead(IntPtr.Zero);
            await Task.Delay(100);
            Checks.Verify(editor != null && editor.Visible && !Visible && talk != null && talk.Typed &&
                talk.Input == null && !attach.Checked, "typed conversation opens with no microphone");
            CloseEditor();
            var t = talk;
            var token = t.Begin();
            Receive(t, "Nein, das war anders. Jetzt bitte langsamer.");
            Checks.Verify(token.IsCancellationRequested && t.Queued != null && t.Queued.Contains("langsamer") &&
                talk == t, "spoken correction interrupts a turn, keeps session, queues replacement");
            t.Queued = null;
            FinishTurn(t);
            TrackEscape(true, 4500);
            TrackEscape(true, 4520);
            TrackEscape(false, 4560);
            Checks.Verify(talk == t, "held Escape does not count twice");
            TrackEscape(true, 4900);
            Checks.Verify(talk == null && !stopped && button.State == MicState.Idle, "double Escape stops without latching");
            EnsurePractice();
            practice.Activate();
            await Task.Delay(160);
            var active = Target.List(DemoHandle).Single(v => v.Handle == DemoHandle);
            var size = active.Bounds().Size;
            overlay = Guide.Present(active, size, new Rectangle(30, 146, 200, 46), "Hier klicken", 1500);
            await Task.Delay(120);
            Checks.Verify(overlay.OnScreen && Native.GetForegroundWindow() == active.Handle &&
                Native.GetAncestor(Native.WindowFromPoint(practice.PointToScreen(new Point(42, 155))), 2) == active.Handle,
                "guide leaves input and focus with the application");
            Checks.Verify(LocalGuidance("Entferne bitte die Markierung") && overlay == null, "remove a guide by voice locally");
            overlay = Guide.Present(active, size, new Rectangle(80, 155, 1, 1), "Hinweis", 550, "hell");
            await Task.Delay(820);
            Checks.Verify(overlay.IsDisposed, "guide disappears automatically");
            overlay = Guide.Present(active, size, new Rectangle(80, 155, 1, 1), "Hinweis", 5000, "dunkel");
            practice.Text += " …";
            await Task.Delay(210);
            Checks.Verify(overlay.IsDisposed, "guide closes on title change");
            TypeInstead(active.Handle);
            await Task.Delay(170);
            Checks.Verify(talk != null && talk.Typed && target != null && target.Handle == active.Handle, "text mode binds selected window");
            await Fresh(target, talk.Session.Token);
            attach.Checked = true;
            FillMenu(button.ContextMenuStrip);
            var unshare = button.ContextMenuStrip.Items.OfType<ToolStripMenuItem>().Single(x => x.Text.StartsWith("Fensterbild"));
            practice.Text += " 2";
            await Fresh(target, talk.Session.Token);
            unshare.PerformClick();
            Checks.Verify(!attach.Checked, "outdated menu cannot re-enable image upload after title change");
            Stop(false);
            Checks.Verify(editor == null && !streaming && talk == null && overlay == null, "stop closes all temporary UI");
        }

        static async Task ExerciseButton(FloatingButton button, bool dragFirst)
        {
            var initial = button.Location;
            var center = new Point(button.Left + button.Width / 2, button.Top + button.Height / 2);
            Cursor.Position = center;
            await Task.Delay(100);
            if (dragFirst)
            {
                Point next = new Point(center.X - 28, center.Y - 16);
                ButtonInput(button, 2);
                await Task.Delay(60);
                Cursor.Position = next;
                await Task.Delay(130);
                ButtonInput(button, 4);
                await Task.Delay(160);
                Checks.Verify(button.Location != initial && button.State == MicState.Idle, "drag moves without activation");
            }
            ButtonInput(button, 2);
            await Task.Delay(60);
            ButtonInput(button, 4);
            await Task.Delay(100);
        }

        static void ButtonInput(FloatingButton button, uint flags)
        {
            if (flags == 2 && Native.WindowFromPoint(Cursor.Position) != button.Handle)
                throw new InvalidOperationException(button.Bounds.Contains(Cursor.Position)
                    ? "Sphere is obscured; aborting click test." : "Pointer taken over; aborting click test.");
            if (Native.SendInput(1, new[] { new Native.Input { MouseFlags = flags } }, 40) != 1)
                throw new InvalidOperationException("Test input failed.");
        }

        internal async Task CheckDashboard(string[] args)
        {
            Show();
            Activate();
            await Task.Delay(150);
            Checks.Verify(hotkeys && !armed && !streaming && voice == null, "safe start and both global hotkeys registered");
            OpenPractice();
            for (int i = 0; i < 50 && frame == null; i++) await Task.Delay(70);
            Checks.Verify(frame != null && !armed && target.Handle == practice.Handle, "practice auto-selection");
            if (args.Contains("--conversation") && args.Contains("--online"))
                await CheckConversation();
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

        async Task CheckConversation()
        {
            // Use only generated test audio. Never send live microphone content during tests.
            string request = await Checks.Dictate("Schreib bitte Hallo Sommer in das aktive Textfeld.");
            Checks.Verify(SpeechPlan.Normal(request).Contains("hallo sommer"), "Whisper transcribed natural German request");
            var t = new Talk { Listening = true, HandsFree = true, Audio = true, Status = "Test" };
            talk = t;
            practice.ActiveControl = practice.Field;
            practice.Activate();
            await Task.Delay(150);
            Receive(t, request);
            for (int i = 0; i < 1000 && t.Busy; ++i) await Task.Delay(100);
            Checks.Verify(!t.Busy && t.Pending != null && t.Pending.Reply.Script != null &&
                t.Pending.Reply.Script.StartsWith("text ", StringComparison.Ordinal) &&
                SpeechPlan.Normal(t.Pending.Reply.Script).Contains("hallo sommer"), "free speech to Codex action proposal");
            Checks.Verify(!armed && practice.Field.Text == "" && t.Pending.VoiceAllowed, "no input before confirmation");
            string approval = await Checks.Dictate("Ja, mach das bitte.");
            Checks.Verify(SpeechPlan.Yes(approval), "natural spoken confirmation recognized");
            Receive(t, approval);
            for (int i = 0; i < 100 && t.Busy; ++i) await Task.Delay(50);
            Checks.Verify(SpeechPlan.Normal(practice.Field.Text).Contains("hallo sommer") && t.Pending == null && !armed,
                "confirmed voice action reached practice window exactly once");

            var safe = new Reply { Answer = "Übung", Script = "text Zweiter Test" };
            t.Pending = new SpeechPlan(safe, target, frame.Original, null, true) { Deadline = Now + 30000 };
            string before = practice.Field.Text;
            Receive(t, "Nein, lieber nicht.");
            for (int i = 0; i < 1000 && t.Busy; ++i) await Task.Delay(100);
            Checks.Verify(t.Pending == null && practice.Field.Text == before, "spoken refusal does not execute");
            t.Pending = new SpeechPlan(new Reply { App = "uebung", Answer = "Übungsraum" }, null, Size.Empty, null, true)
                { Deadline = Now + 30000 };
            attach.Checked = true;
            Receive(t, "Ja, bitte.");
            for (int i = 0; i < 80 && (t.Busy || frame == null); i++) await Task.Delay(60);
            Checks.Verify(talk == t && target.Handle == practice.Handle && !attach.Checked &&
                frame != null && t.Pending == null && !executing, "confirmed window selection resets image sharing");

            t.Pending = new SpeechPlan(safe, target, frame.Original, null, true) { Deadline = Now + 30000 };
            t.Audio = false;
            Receive(t, "Ja, bitte.");
            Checks.Verify(!t.Busy && !t.Pending.VoiceAllowed && practice.Field.Text == before,
                "silent proposal cannot receive ambient approval");
            t.Audio = true;
            CancelProposal(t);
            var click = new Reply { Answer = "Klick", Script = "klick 90 170" };
            t.Pending = new SpeechPlan(click, target, frame.Original, frame.Image, true) { Deadline = Now + 30000 };
            overlay = Guide.Present(target, frame.Original, new Rectangle(90, 170, 1, 1), "Klick");
            int start = practice.Clicks;
            Receive(t, "Ja bitte.");
            for (int i = 0; i < 100 && t.Busy; ++i) await Task.Delay(50);
            Checks.Verify(talk == t && practice.Clicks == start + 1, "fresh frame checked before confirmed click");
            t.Goal = "Öffne den Übungsraum und schreibe dann Blau in das aktive Textfeld.";
            t.Stages = 1;
            t.Pending = new SpeechPlan(new Reply { App = "uebung", Answer = "Üben", Continue = true },
                null, Size.Empty, null, true) { Deadline = Now + 30000 };
            Confirm(t);
            for (int i = 0; i < 1050 && t.Busy; ++i) await Task.Delay(100);
            Checks.Verify(talk == t && t.Stages == 2 && !attach.Checked && !executing && t.Pending != null &&
                t.Pending.Reply.Script != null && t.Pending.Reply.Script.ToLowerInvariant().Contains("blau") &&
                practice.Field.Text == before, "multi-step goal continues after app switch and waits for next confirmation");
            CancelProposal(t);
            practice.Activate();
            await Task.Delay(150);
            t.Chat.Clear();
            int originalClicks = practice.Clicks;
            Receive(t, "Markiere mir bitte mit einem Rahmen die Schaltfläche für Klicks in diesem Fenster. Bitte nichts anklicken.");
            for (int i = 0; i < 1050 && t.Busy; ++i) await Task.Delay(100);
            Checks.Verify(talk == t && !attach.Checked && !t.OneFrame && t.Pending != null && t.Pending.Reply.RequestImage &&
                t.Pending.VoiceAllowed && practice.Clicks == originalClicks, "natural visual question requests one image with no prior upload");
            Receive(t, "Ja, bitte.");
            for (int i = 0; i < 1050 && t.Busy; ++i) await Task.Delay(100);
            Checks.Verify(talk == t && overlay != null && overlay.OnScreen && !t.OneFrame && !attach.Checked &&
                practice.Clicks == originalClicks && t.Pending == null, "one image approval returns a non-clicking marker and expires");
            ClearMarker();
            var expired = new SpeechPlan(safe, target, frame.Original, null, true) { Deadline = Now - 10 };
            bool refused = false;
            try { expired.Validate(target, frame, Now); } catch (InvalidOperationException) { refused = true; }
            Checks.Verify(refused, "expired verbal consent cannot run");
            t.Pending = new SpeechPlan(safe, target, frame.Original, null, true) { Deadline = Now + 30000 };
            string previousName = practice.Text;
            practice.Text += " - Changed";
            await Fresh(target, t.Session.Token);
            Checks.Verify(t.Pending == null && script.Text == "", "title change invalidates pending action");
            practice.Text = previousName;
            t.Pending = new SpeechPlan(safe, target, frame.Original, null, true) { Deadline = Now + 30000 };
            Receive(t, "Stopp!");
            Checks.Verify(stopped && talk == null && !armed && !executing, "spoken stop ends conversation and invalidates action");
            Panic();
            OpenPractice();
            for (int i = 0; i < 50 && frame == null; i++) await Task.Delay(70);
            practice.Field.Clear();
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
            if (args.Length == 1 && args[0] == "--speak-worker") { Speaker.Worker(); return 0; }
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

        static Allowance Sample(int used, long end)
        {
            string example = "{\"rateLimits\":{\"primary\":{\"usedPercent\":" + used +
                ",\"windowDurationMins\":10080,\"resetsAt\":" + end + "}}}";
            return new Allowance(new System.Web.Script.Serialization.JavaScriptSerializer()
                .Deserialize<System.Collections.Generic.Dictionary<string, object>>(example));
        }

        static void TestPolicy()
        {
            var state = new Dashboard.LimitState();
            var half = Sample(50, 90000);
            state.Update(half);
            Verify(state.Waiting && !state.Accept(Sample(50, 90000)) && state.Accept(half), "quota requires review at 50 percent");
            state.Update(Sample(74, 90000));
            Verify(!state.Waiting && state.Current.PrimaryMinutes == 10080, "same quota window stays acknowledged");
            state.Update(Sample(51, 190000));
            Verify(state.Waiting, "new quota window requires fresh approval");
            state.Update(Sample(100, 190000));
            Verify(state.Current.Reached && !state.Accept(state.Current), "credits never requested after exhaustion");
            var size = new Size(200, 200);
            const string begin = "{\"answer\":\"Hier\",\"app\":\"\",\"weiter\":false,\"steps\":[\"";
            const string end = "\"]}";
            string marker = begin + "zeige 20 60 100 30 Testfeld" + end;
            var hint = Conversation.Decode(marker, size, size);
            Verify(hint.Mark == new Rectangle(20, 60, 100, 30) && hint.Script == null && !hint.Continue,
                "a valid annotation cannot be an action");
            Verify(Conversation.Decode(marker, Size.Empty, size).Mark.IsEmpty, "no annotation without shared image");
            foreach (string bad in new[] { "zeige 0 0 2147483647 20 X", "zeige 0 0 0 1 X", "zeige 160 5 41 2 X",
                "zeige 1 1 1 1 X\",\"klick 2 2", "doppelklick 10 5\",\"text more" })
            {
                var reply = Conversation.Decode(begin + bad + end, size, size);
                Verify(reply.Mark.IsEmpty && reply.Script == null && reply.App == null, "unsafe combined or oversized action rejected");
            }
        }

        static async Task Run(Practice form, string[] args)
        {
            TestPolicy();
            if (args.Contains("--sphere"))
            {
                using (var app = new Dashboard(false)) await app.CheckSphere(args.Contains("--microphone"));
                if (args.Contains("--sphere-only")) return;
            }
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
                    var guidance = await new Conversation().AskAsync(
                        "Markiere die Schaltfläche mit dem Klickzähler mit einem Rahmen und kurzem Hinweis. Bitte nicht klicken.",
                        first.Image, size, CancellationToken.None);
                    Verify(guidance.Script == null && guidance.App == null && !guidance.Mark.IsEmpty &&
                        Guide.MapArea(first.Image.Size, guidance.Mark, size).IntersectsWith(form.Counter.Bounds),
                        "Codex points to the correct control in a real window without clicking");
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
                await TestInput(form, target, size, signature, clock, args);
            }
            await TestSpeech(args);
        }

        static async Task TestInput(Practice form, Target target, Size size, int signature, Stopwatch clock, string[] args)
        {
            var controller = new Controller(target, size, CancellationToken.None);
            await controller.Run("klick 90 170\nklick 85 105\ntext Brücke 42\ntaste Links\ntaste Rechts");
            Verify(form.Clicks == 1 && form.Field.Text == "Brücke 42" && form.Field.SelectionStart == 9, "real click + Unicode + arrow keys");
            using (var next = await Task.Run(() => Frame.Capture(target)))
                Verify(next.Signature != signature, "live change detected");
            var drag = Conversation.Decode("{\"answer\":\"Ziehen\",\"app\":\"\",\"steps\":[\"ziehen 252 175 430 175\"]}", size, size);
            using (var snap = Frame.Capture(target))
            {
                var checkedDrag = new SpeechPlan(drag, target, size, snap.Image, true);
                Verify(!checkedDrag.VoiceAllowed && checkedDrag.Patch != null && checkedDrag.DestinationPatch != null,
                    "both drag points bound to review, cannot approve by voice");
            }
            await new Controller(target, size, CancellationToken.None, ActionSpeed.Fast).Run(drag.Script);
            Verify(Cursor.Position == form.PointToScreen(new Point(430, 175)) && Native.GetAsyncKeyState(1) >= 0,
                "drag in practice window releases at destination");
            using (var release = new CancellationTokenSource())
            {
                var task = new Controller(target, size, release.Token, ActionSpeed.Deliberate).Run("ziehen 430 175 260 175");
                for (int i = 0; i < 100 && !task.IsCompleted && Native.GetAsyncKeyState(1) >= 0; i++) await Task.Delay(10);
                bool down = Native.GetAsyncKeyState(1) < 0;
                release.Cancel();
                try { await task; } catch (OperationCanceledException) { }
                await Task.Delay(60);
                Verify(down && Native.GetAsyncKeyState(1) >= 0, "drag interruption releases held button");
            }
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
            using (var app = new Dashboard()) await app.CheckDashboard(args);
        }

        internal static async Task<string> Dictate(string phrase)
        {
            var audio = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SkyBridge-synthetic-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                using (var synth = new System.Speech.Synthesis.SpeechSynthesizer())
                {
                    synth.SelectVoice(synth.GetInstalledVoices().First(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "de").VoiceInfo.Name);
                    synth.SetOutputToWaveFile(audio, new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                        System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                    synth.Speak(phrase);
                    synth.SetOutputToNull();
                }
                var answer = new TaskCompletionSource<string>();
                using (var input = new Transcriber(t => answer.TrySetResult(t), s => answer.TrySetException(new Exception(s)), delegate { }))
                {
                    await input.StartAsync(audio);
                    if (await Task.WhenAny(answer.Task, Task.Delay(12000)) != answer.Task)
                        throw new Exception("No synthetic speech recognized");
                    var transcript = await answer.Task;
                    Console.WriteLine("Synthetic transcript: " + transcript);
                    return transcript;
                }
            }
            finally { if (System.IO.File.Exists(audio)) System.IO.File.Delete(audio); }
        }

        static async Task TestSpeech(string[] args)
        {
            if (!args.Contains("--skip-voice")) Console.WriteLine("PASS  " + await Task.Run(() => Voice.SelfTest()));
            if (!args.Contains("--skip-voice")) Console.WriteLine("PASS  " + await Task.Run(() => Speaker.SelfTest()));
            if (args.Contains("--conversation"))
            {
                Verify(SpeechPlan.Yes("Ja, mach das bitte!") && !SpeechPlan.Yes("Ja, aber nicht jetzt."), "bounded confirmations");
                Verify(SpeechPlan.No("Nein, lieber nicht!") && !SpeechPlan.Yes("Das war nicht richtig."), "spoken veto");
                var invalid = Conversation.Decode("{\"answer\":\"Test\",\"app\":\"\",\"steps\":[\"text ok\",\"taste Enter\"]}", Size.Empty, new Size(200, 200));
                Verify(invalid.Script == null && invalid.App == null, "reject whole unsafe action");
                Verify(!SpeechPlan.Suitable(new Target { Monitor = "Test" }), "screen sharing disabled in voice mode for monitors");
                if (args.Contains("--no-input"))
                    Verify(SpeechPlan.Normal(await Dictate("Kannst du mir erklären, warum der Himmel blau ist?")).Contains("himmel"), "free German speech");
                if (args.Contains("--microphone"))
                {
                    using (var mic = new Transcriber(delegate { }, delegate { }, delegate { }))
                    {
                        await mic.StartAsync();
                        using (var worker = Process.GetProcessById(mic.ProcessId))
                        {
                            await mic.BeginPlaybackAsync("Ein kurzer Test der deutschen Sprachausgabe.");
                            await mic.MuteAsync(false);
                            await mic.BeginPlaybackAsync("Test", true);
                            await mic.MuteAsync(false);
                            Verify(!worker.HasExited, "local speaker and headset monitoring start and resume");
                            await mic.MuteAsync(true);
                            await mic.MuteAsync(false);
                            await mic.MuteAsync(true);
                            Verify(!worker.HasExited, "Whisper microphone pause and resume");
                            mic.Dispose();
                            Verify(worker.WaitForExit(3000), "Whisper process terminated");
                        }
                    }
                }
            }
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
