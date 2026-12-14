using System;
using System.Collections.Generic;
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
        sealed class Talk : IDisposable
        {
            internal readonly Conversation Chat = new Conversation();
            internal readonly CancellationTokenSource Session = new CancellationTokenSource();
            internal Transcriber Input;
            internal SpeechPlan Pending;
            internal bool Listening, Busy, Audio, HandsFree, Typed, OneFrame;
            internal string Queued, Goal = "", Completed = "";
            internal int Stages;
            internal CancellationTokenSource Action;
            internal CancellationToken Begin()
            {
                Busy = true;
                Action = CancellationTokenSource.CreateLinkedTokenSource(Session.Token);
                return Action.Token;
            }
            internal string Status, SharedTitle;
            internal bool IgnoreLateAnswer;
            internal int Change;
            public void Dispose()
            {
                Pending = null;
                Session.Cancel();
                if (Action != null) { Action.Dispose(); Action = null; }
                if (Input != null) Input.Dispose();
                Chat.Clear();
                Session.Dispose();
            }
        }

        Talk talk;
        bool changingTarget;

        void VoiceMenu()
        {
            if (voice != null) { Stop(false); return; }
            if (talk != null) { Stop(false); return; }
            if (stopped || executing || asking || !hotkeys) return;
            armed = false;
            attach.Checked = false;
            Sync();
            using (var d = new Form())
            {
                d.Text = "Viti SkyBridge  /  Gespräch";
                d.Font = Font;
                d.BackColor = Ink;
                d.ForeColor = Color.White;
                d.FormBorderStyle = FormBorderStyle.FixedDialog;
                d.StartPosition = FormStartPosition.CenterParent;
                d.MaximizeBox = d.MinimizeBox = false;
                d.ClientSize = new Size(U(546), U(408));
                LabelOn(d, "Sprich einfach mit mir", 17, true, Mint).SetBounds(U(24), U(12), U(495), U(46));
                var detail = LabelOn(d, "Das Mikrofon bleibt bis zum Beenden aktiv. Whisper erkennt Sprache lokal. Nach Sprechpausen gehen erkannte Sätze und der kurze Gesprächsverlauf an Codex über dein ChatGPT-Konto. Auch andere Stimmen können erkannt werden.", 10, false, Color.White);
                detail.SetBounds(U(24), U(61), U(490), U(94));
                var audio = Option(d, "Antworten mit der deutschen Windows-Stimme vorlesen");
                audio.SetBounds(U(24), U(162), U(498), U(29));
                audio.Checked = true;
                var hands = Option(d, "Einfache Aktionen auch per Sprache bestätigen");
                hands.SetBounds(U(24), U(195), U(498), U(29));
                hands.Checked = true;
                var image = Option(d, "Pro Schritt das ausgewählte Fensterbild mitsenden");
                image.SetBounds(U(24), U(228), U(498), U(29));
                image.Enabled = frame != null && target != null && target.Monitor == null && SpeechPlan.Suitable(target);
                LabelOn(d, "Erst nach deiner Bestätigung wird eine Aktion ausgeführt. Strg + Alt + F9 beendet das Gespräch jederzeit.", 9.5f, false, Muted)
                    .SetBounds(U(24), U(266), U(494), U(60));
                var old = ButtonOn(d, "Lokale Kurzbefehle", () => d.DialogResult = DialogResult.Retry);
                old.SetBounds(U(24), U(344), U(179), U(40));
                var start = ButtonOn(d, "Gespräch starten", () => d.DialogResult = DialogResult.OK, Mint);
                start.SetBounds(U(308), U(344), U(210), U(40));
                var answer = d.ShowDialog(this);
                if (stopped || ending) return;
                if (answer == DialogResult.Retry) { ToggleMic(); return; }
                if (answer == DialogResult.OK) StartTalk(audio.Checked, hands.Checked, image.Checked);
            }
        }

        void StartTalk(bool audio, bool hands, bool share)
        {
            if (talk != null || stopped || ending || !hotkeys || voice != null || executing || asking) return;
            var t = new Talk { Audio = audio, HandsFree = hands, Status = "Startet …" };
            talk = t;
            armed = false;
            proposed = null;
            script.Clear();
            query.Clear();
            result.Text = "Ich starte die lokale Spracherkennung. Du kannst gleich ganz normal sprechen.";
            attach.Checked = share && frame != null && SpeechPlan.Suitable(target);
            Message("Whisper lädt das deutsche Sprachmodell und öffnet das Standardmikrofon …");
            Sync();
            StartInput(t);
        }

        async void StartInput(Talk t)
        {
            t.Listening = false;
            t.Typed = false;
            t.Status = "Startet …";
            var input = new Transcriber(
                words => { if (receiveLiveSpeech && talk == t && t.Listening && !t.Typed) Receive(t, words); },
                failure => { if (talk == t && !t.Typed) { Stop(false); Message(failure); NoticeIfCompact(failure); } },
                () => { if (talk == t && t.Listening && !t.Busy) Message("Ich höre zu …"); });
            t.Input = input;
            input.Level += value => { if (talk == t && floating != null) floating.Level(value); };
            input.SpeechStart += delegate {
                if (receiveLiveSpeech && talk == t && t.Busy && !t.Typed && t.Status != "Spricht") Interrupt(t);
            };
            input.BargeIn += delegate {
                if (receiveLiveSpeech && talk == t && t.Busy && !t.Typed) Interrupt(t);
            };
            Sync();
            try
            {
                if (!await StartLimits(t) || talk != t || t.Input != input) return;
                await input.StartAsync();
                if (talk != t || t.Input != input) return;
                t.Listening = true;
                result.Text = "Ich höre zu. Stell mir eine Frage oder sag mir, was ich am PC machen soll.";
                t.Status = "Hört zu";
                Message("Gespräch aktiv. Erkannte Sätze gehen an Codex. Strg + Alt + F9 beendet das Gespräch.");
                Sync();
            }
            catch (Exception ex) { if (talk == t && t.Input == input) { Stop(false); Message(ex.Message); NoticeIfCompact(ex.Message); } }
        }

        void SyncTalk()
        {
            mic.Text = voice == null ? "Gespräch" : "Mikrofon an";
            mic.BackColor = voice == null ? Mint : Field;
            mic.ForeColor = voice == null ? Ink : Mint;
            mic.Enabled = !stopped && !executing && !asking && hotkeys;
            attach.Text = "Dieses Bild mitsenden";
            advisorTitle.Text = "02    GPT VIA CODEX";
            actionsTitle.Text = "03    FENSTER STEUERN";
            help.Text = "Ein Klick ins Livebild trägt die Position ein.";
            use.Text = "Vorschlag übernehmen";
            query.ReadOnly = script.ReadOnly = false;
            guide.Enabled = voice == null && !stopped && !asking && !executing;
            if (talk == null) return;
            var t = talk;
            var pending = t.Pending != null;
            bool available = t.Listening && !t.Busy && !executing;
            mic.Enabled = true;
            mic.Text = "Beenden";
            mic.BackColor = Coral;
            mic.ForeColor = Ink;
            mode.Text = "●  " + (t.Status ?? "Gespräch");
            mode.ForeColor = pending ? Color.Gold : Mint;
            advisorTitle.Text = "02    GESPRÄCH  /  CODEX";
            actionsTitle.Text = "03    AKTION PRÜFEN";
            help.Text = pending ? (t.Pending.VoiceAllowed ? "Mündlich bestätigen oder unten klicken." : "Bitte den Vorschlag am Bildschirm prüfen.") :
                "Jede Aktion braucht deine Bestätigung.";
            ask.Text = pending ? "Verwerfen" : "Senden";
            ask.Enabled = available;
            use.Text = pending ? "Jetzt ausführen" : (t.Audio ? "Vorlesen ausschalten" : "Vorlesen einschalten");
            use.Enabled = available && (!t.Typed || pending);
            query.ReadOnly = !available;
            script.ReadOnly = true;
            targets.Enabled = refresh.Enabled = demo.Enabled = available && !pending;
            live.Enabled = read.Enabled = available && !pending && target != null;
            guide.Enabled = arm.Enabled = run.Enabled = false;
            attach.Text = attach.Checked ? "Bildfreigabe aktiv" : "Fenster teilen";
            attach.Enabled = available && !pending && frame != null && SpeechPlan.Suitable(target);
            preview.Cursor = Cursors.Default;
        }

        void CancelProposal(Talk t)
        {
            if (t.Pending != null)
            {
                ClearMarker();
                t.IgnoreLateAnswer = true;
                t.Chat.Note("Voriger Vorschlag verworfen. Nichts ausgeführt.");
            }
            t.Pending = null;
            script.Clear();
            preview.Pin = null;
            preview.Invalidate();
        }

        void Receive(Talk t, string words)
        {
            if (talk != t || stopped || ending || !t.Listening || String.IsNullOrWhiteSpace(words)) return;
            if (SpeechPlan.StopRequest(words))
            {
                Stop(SpeechPlan.Normal(words).StartsWith("not") || SpeechPlan.Normal(words).StartsWith("stop"));
                return;
            }
            if (t.Busy || executing)
            {
                Interrupt(t);
                if (!SpeechPlan.Yes(words) && !SpeechPlan.No(words)) t.Queued = words;
                return;
            }
            if (LocalGuidance(words)) { Sync(); return; }
            if (t.Pending != null)
            {
                if (SpeechPlan.Yes(words))
                {
                    if (t.Pending.VoiceAllowed && !t.Typed && t.Audio &&
                        (t.Pending.Patch == null || (overlay != null && overlay.OnScreen)) &&
                        (t.Pending.Reply.App != null || Native.GetForegroundWindow() == t.Pending.Target.Handle))
                        Confirm(t, true);
                    else
                    {
                        t.Pending.VoiceAllowed = false;
                        Message("Diese Aktion bitte am Bildschirm prüfen und mit „Jetzt ausführen“ bestätigen.");
                        NoticeIfCompact("Bitte per Rechtsklick die Aktion prüfen.");
                        Sync();
                    }
                    return;
                }
                CancelProposal(t);
                if (SpeechPlan.No(words)) { result.Text = "Verworfen. Ich höre zu."; t.Status = "Hört zu"; Sync(); return; }
            }
            if (t.IgnoreLateAnswer && (SpeechPlan.Yes(words) || SpeechPlan.No(words)))
            {
                result.Text = "Gerade steht keine Aktion zur Bestätigung an.";
                Sync();
                return;
            }
            t.IgnoreLateAnswer = false;
            t.Goal = words;
            t.Stages = 0;
            t.Completed = "";
            Turn(t, words);
        }

        void Interrupt(Talk t)
        {
            if (talk != t || ending) return;
            if (t.Action != null) t.Action.Cancel();
            ClearMarker();
            CancelProposal(t);
            t.IgnoreLateAnswer = true;
            t.Queued = null;
            t.Goal = t.Completed = "";
            t.Chat.Note("Unterbrochen. Keine weiteren Schritte ohne neue Anweisung. Bereits übermittelte Eingaben sind möglich.");
            result.Text = "Angehalten. Du kannst direkt weitersprechen oder tippen.";
            if (!t.Busy) FinishTurn(t);
            else { t.Status = "Hält an"; Sync(); }
        }

        async Task Speak(Talk t, string phrase, CancellationToken token)
        {
            if (talk != t || t.Input == null || (!t.Audio && t.Pending == null)) return;
            var input = t.Input;
            t.Status = t.Audio ? "Spricht" : "Prüft Freigabe";
            Sync();
            Exception failure = null;
            try
            {
                if (t.Audio) await input.BeginPlaybackAsync(phrase, headset);
                else await input.MuteAsync(true);
                token.ThrowIfCancellationRequested();
                if (t.Audio)
                    await Speaker.SpeakAsync(phrase, token);
            }
            catch (Exception ex) { failure = ex; }
            if (talk == t && input == t.Input)
            {
                if (t.Audio) await Task.Delay(320, t.Session.Token);
                if (talk == t && input == t.Input)
                {
                    try { await input.MuteAsync(false); }
                    catch (Exception ex)
                    {
                        if (talk == t && input == t.Input) { Stop(false); NoticeIfCompact(ex.Message); }
                    }
                }
            }
            if (failure != null) throw failure;
        }

        async Task Fresh(Target selected, CancellationToken token)
        {
            long until = Now + 3000;
            while (capturing && Now < until) await Task.Delay(25, token);
            token.ThrowIfCancellationRequested();
            if (capturing || target != selected || !streaming) throw new InvalidOperationException("Vorschau nicht verfügbar.");
            var old = frame;
            CaptureNext();
            while (old == frame && Now < until) await Task.Delay(25, token);
            token.ThrowIfCancellationRequested();
            if (old == frame || frame == null || target != selected)
                throw new InvalidOperationException("Kein aktuelles Bild verfügbar.");
        }

        async void Turn(Talk t, string words, SpeechPlan oneFrame = null)
        {
            var token = t.Begin();
            ++t.Stages;
            t.Status = "Denkt nach";
            query.Text = words;
            var selected = target;
            var available = streaming && frame != null && SpeechPlan.Suitable(selected);
            var size = available ? frame.Original : Size.Empty;
            t.OneFrame = oneFrame != null;
            bool share = available && (attach.Checked || t.OneFrame);
            var originalTitle = available ? SpeechPlan.TitleOf(selected) : "";
            int revision = t.Change;
            result.Text = share ? "Codex verarbeitet deinen Satz und ein Fensterbild …" : "Codex verarbeitet deinen Satz …";
            Message(share ? "Ein Einzelbild wird mit dieser Frage übermittelt." : "Nur das Transkript und der Gesprächskontext werden übermittelt.");
            Sync();
            try
            {
                if (!await CanAsk(token)) return;
                token.ThrowIfCancellationRequested();
                if (oneFrame != null && (!share || oneFrame.Target != selected || oneFrame.Title != originalTitle))
                    throw new InvalidOperationException("Bildanfrage abgelaufen.");
                if (attach.Checked && !share) throw new InvalidOperationException("Das Fenster ist nicht für die Bildfreigabe verfügbar.");
                if (share)
                {
                    await Fresh(selected, token);
                    if (oneFrame != null)
                    {
                        oneFrame.Validate(selected, frame, Now);
                        if (oneFrame.VoiceAllowed && Native.GetForegroundWindow() != selected.Handle)
                            throw new InvalidOperationException("Das Fenster ist nicht mehr im Vordergrund.");
                    }
                    if ((oneFrame == null && (!attach.Checked || originalTitle != t.SharedTitle)) || originalTitle != SpeechPlan.TitleOf(selected) ||
                        t.Change != revision || !SpeechPlan.Suitable(selected))
                        throw new InvalidOperationException("Fensterinhalt gewechselt. Bitte das Bild neu freigeben.");
                }
                using (var snapshot = share ? (Bitmap)frame.Image.Clone() : null)
                {
                    Reply reply = await t.Chat.AskAsync(words, snapshot, size, token, preferences, t.Completed);
                    token.ThrowIfCancellationRequested();
                    if (talk != t || selected != target || stopped) return;
                    string spoken = reply.Answer;
                    result.Text = reply.Answer;
                    if (share && (revision != t.Change || originalTitle != SpeechPlan.TitleOf(selected) ||
                        frame == null || frame.Original != size || (!attach.Checked && oneFrame == null)))
                        throw new InvalidOperationException("Freigabe oder Fenster geändert. Bitte nochmals fragen.");
                    if (reply.ClearMark || reply.Theme != null) ClearMarker();
                    if (reply.Theme != null) theme = reply.Theme;
                    if (!reply.Mark.IsEmpty)
                    {
                        if (!share) throw new InvalidOperationException("Bild nicht freigegeben.");
                        ClearMarker();
                        if (editor != null && Native.GetForegroundWindow() == editor.Handle)
                        {
                            CloseEditor();
                            Native.SetForegroundWindow(selected.Handle);
                        }
                        overlay = Guide.Present(selected, snapshot.Size, reply.Mark, reply.Caption, 14000, theme);
                    }
                    if (reply.Script != null || reply.App != null || reply.RequestImage)
                    {
                        if ((reply.Script != null || reply.RequestImage) && (revision != t.Change || originalTitle != SpeechPlan.TitleOf(selected) || frame == null || frame.Original != size))
                            throw new InvalidOperationException("Das Fenster hat sich verändert. Bitte wiederhole deine Bitte.");
                        Target destination = reply.App == null ? selected : reply.App.StartsWith("fenster ", StringComparison.Ordinal)
                            ? SpeechPlan.Find(reply.App.Substring(8), Target.List(DemoHandle)) : null;
                        ClearMarker();
                        var plan = new SpeechPlan(reply, destination, size, snapshot, t.HandsFree && t.Audio && !t.Typed);
                        if (reply.RequestImage && (t.Stages >= 5 || t.Goal.Length == 0))
                            throw new InvalidOperationException("Bitte die Frage erneut stellen.");
                        if (reply.RequestImage && Native.GetForegroundWindow() != destination.Handle) plan.VoiceAllowed = false;
                        t.Pending = plan;
                        script.Text = reply.Script ?? plan.Summary;
                        var first = reply.Script != null ? Step.Parse(reply.Script, size)[0] : null;
                        if (first != null && plan.Patch != null)
                        {
                            Point pin = Frame.Map(first.Position.Value, size, frame.Image.Size);
                            preview.Pin = pin;
                            if (first.Destination.HasValue) preview.End = Frame.Map(first.Destination.Value, size, frame.Image.Size);
                            preview.Invalidate();
                            if (Native.GetForegroundWindow() == selected.Handle)
                                overlay = Guide.Present(selected, frame.Image.Size, new Rectangle(pin, new Size(1, 1)),
                                    "Vorschlag · noch nicht ausgeführt", 30000, theme);
                            else plan.VoiceAllowed = false;
                        }
                        spoken = plan.VoiceAllowed ? "Soll ich " + plan.Summary + "?" :
                            "Öffne mit Rechtsklick auf die Kugel die Prüfung und bestätige nur, wenn alles passt.";
                        result.AppendText("\r\n" + spoken);
                    }
                    else if (spoken.Length > Speaker.MaxLength)
                        spoken = "Die Antwort ist länger. Du kannst sie im Fenster nachlesen.";
                    await Speak(t, spoken, token);
                    token.ThrowIfCancellationRequested();
                    if (talk == t && t.Pending != null)
                    {
                        var pending = t.Pending;
                        pending.Deadline = Now + 45000;
                        Expire(t, pending);
                    }
                }
            }
            catch (Exception ex)
            {
                if (talk == t && !token.IsCancellationRequested) { CancelProposal(t); result.Text = ex.Message; Message("Keine Aktion ausgeführt."); NoticeIfCompact(ex.Message); }
            }
            finally { FinishTurn(t); }
        }

        void FinishTurn(Talk t)
        {
            if (talk != t) return;
            if (t.Action != null) { t.Action.Dispose(); t.Action = null; }
            t.Busy = false;
            t.OneFrame = false;
            t.Status = t.Pending == null ? (t.Typed ? "Text · Mikrofon aus" : "Hört zu") : "Wartet auf Freigabe";
            if (t.Queued != null)
            {
                string next = t.Queued;
                t.Queued = null;
                Receive(t, next);
                return;
            }
            if (t.Pending != null && (!t.Audio || !t.Pending.VoiceAllowed) && editor == null)
                NoticeIfCompact("Aktion prüfen · Rechtsklick auf den Knopf");
            else if (!t.Audio && editor == null && (overlay == null || overlay.IsDisposed)) NoticeIfCompact("Antwort bereit · Rechtsklick für die erweiterte Ansicht");
            Message(t.Pending == null ? (t.Typed ? "Mikrofon aus. Strg + Alt + F9 beendet das Gespräch." : "Ich höre zu. Strg + Alt + F9 beendet das Gespräch.") :
                "Bitte die Aktion innerhalb von 45 Sekunden bestätigen oder verwerfen.");
            Sync();
        }

        async void Expire(Talk t, SpeechPlan p)
        {
            try { await Task.Delay(45050, t.Session.Token); }
            catch (OperationCanceledException) { return; }
            if (talk == t && t.Pending == p)
            {
                CancelProposal(t);
                result.Text = "Die Freigabe ist abgelaufen. Ich habe nichts ausgeführt.";
                FinishTurn(t);
            }
        }

        async void Confirm(Talk t, bool spoken = false)
        {
            if (t != talk || t.Busy || t.Pending == null || !hotkeys || stopped || executing || ending) return;
            var plan = t.Pending;
            t.Pending = null;
            ClearMarker();
            var token = t.Begin();
            bool follow = false;
            t.Status = "Führt aus";
            executing = true;
            Sync();
            try
            {
                if (plan.Patch != null) await Fresh(plan.Target, token);
                token.ThrowIfCancellationRequested();
                plan.Validate(target, frame, Now);
                if (spoken && plan.Reply.App == null && Native.GetForegroundWindow() != target.Handle)
                    throw new InvalidOperationException("Vordergrundfenster gewechselt.");
                if (plan.Reply.RequestImage)
                {
                    if (t.Goal.Length == 0 || t.Stages >= 5) throw new InvalidOperationException("Bildanfrage abgelaufen.");
                    plan.VoiceAllowed = spoken;
                    follow = true;
                    return;
                }
                if (plan.Reply.App != null) await OpenByVoice(plan, token);
                else await new Controller(target, plan.Size, token, speed).Run(plan.Reply.Script);
                token.ThrowIfCancellationRequested();
                if (talk != t) return;
                t.Chat.Note("Bestätigte Eingaben an das Fenster übergeben. Auswirkung nicht verifiziert.");
                result.Text = plan.Reply.App == null ? "Eingabe ausgeführt." : "Ziel ausgewählt. Die Bildfreigabe ist aus.";
                if (plan.Reply.Continue && t.Stages < 5 && t.Goal.Length > 0 && target != null)
                {
                    await Task.Delay(220, token);
                    await Fresh(target, token);
                    if (Native.GetForegroundWindow() != target.Handle || !SpeechPlan.Suitable(target))
                        throw new InvalidOperationException("Zielfenster nicht aktiv.");
                    if (plan.Reply.App == null && (SpeechPlan.TitleOf(target) != plan.Title ||
                        frame.Original != plan.Size || (plan.Patch != null && !attach.Checked)))
                        throw new InvalidOperationException("Fenster geändert. Bitte erneut prüfen.");
                    t.Completed = plan.Reply.App ?? plan.Reply.Script;
                    follow = true;
                }
                else await Speak(t, result.Text, token);
            }
            catch (Exception ex)
            {
                if (talk == t && !token.IsCancellationRequested)
                {
                    Stop(false);
                    result.Text = "Aktion angehalten. " + ex.Message;
                    Message(result.Text);
                }
            }
            finally
            {
                executing = false;
                if (talk == t)
                {
                    CancelProposal(t);
                    if (follow && !token.IsCancellationRequested && t.Queued == null)
                    {
                        t.Action.Dispose();
                        t.Action = null;
                        Turn(t, t.Goal, plan.Reply.RequestImage ? plan : null);
                    }
                    else FinishTurn(t);
                }
                else Sync();
            }
        }

        IntPtr DemoHandle { get { return practice == null || practice.IsDisposed ? IntPtr.Zero : practice.Handle; } }

        async Task OpenByVoice(SpeechPlan plan, CancellationToken token)
        {
            string key = plan.Reply.App;
            Target next = plan.Target;
            if (key == "uebung")
            {
                EnsurePractice();
                next = Target.List(DemoHandle).Single(t => t.Handle == DemoHandle);
            }
            else if (next == null)
            {
                var old = new HashSet<IntPtr>(Target.List(DemoHandle).Select(t => t.Handle));
                string path = SpeechPlan.LaunchPath(key);
                using (var started = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })) { }
                for (int i = 0; i < 32 && next == null; i++)
                {
                    await Task.Delay(150, token);
                    token.ThrowIfCancellationRequested();
                    var windows = Target.List(DemoHandle).Where(t => t.Monitor == null && !old.Contains(t.Handle) && Matches(t, key)).ToList();
                    if (windows.Count == 1) next = windows[0];
                }
                if (next == null) throw new InvalidOperationException("App gestartet, aber kein eindeutiges neues Fenster gefunden. Bitte manuell auswählen.");
            }
            token.ThrowIfCancellationRequested();
            next.Bounds();
            var fresh = Target.List(DemoHandle);
            int index = fresh.FindIndex(t => t.Handle == next.Handle && t.Pid == next.Pid && SpeechPlan.Suitable(t));
            if (index < 0) throw new InvalidOperationException("Fenster nicht verfügbar.");
            refreshing = true;
            try
            {
                targets.Items.Clear();
                targets.Items.Add("Fenster oder Anzeige auswählen …");
                foreach (var item in fresh) targets.Items.Add(item);
                targets.SelectedIndex = index + 1;
            }
            finally { refreshing = false; }
            AdoptTarget(fresh[index]);
            Native.SetForegroundWindow(target.Handle);
        }

        static bool Matches(Target target, string key)
        {
            string name = SpeechPlan.NameOf(target);
            if (key == "paint") return name == "mspaint";
            if (key == "editor") return name == "notepad";
            if (key == "rechner") return name == "calculatorapp" || name == "calc" ||
                (name == "applicationframehost" && (target.Name == "Rechner" || target.Name == "Calculator"));
            return key == "explorer" && name == "explorer";
        }

        void AdoptTarget(Target next)
        {
            var t = talk;
            ClearMarker();
            changingTarget = true;
            try
            {
                ++t.Change;
                t.Chat.Clear();
                CancelProposal(t);
                attach.Checked = false;
                auto.Checked = false;
                ocr.Clear();
                preview.Image = null;
                if (frame != null) { frame.Dispose(); frame = null; }
                timer.Stop();
                streaming = false;
                target = next;
                query.Clear();
                result.Text = "Fenster gewechselt. Ich höre zu. Die Bildfreigabe ist aus.";
                if (next != null) ToggleLive();
                Sync();
            }
            finally { changingTarget = false; }
        }
    }
}
