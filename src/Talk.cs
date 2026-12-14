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
            internal bool Listening, Busy, Audio, HandsFree;
            internal string Status, SharedTitle;
            internal bool IgnoreLateAnswer;
            internal int Change;
            public void Dispose()
            {
                Pending = null;
                Session.Cancel();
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
                var image = Option(d, "Bei jeder Frage das ausgewählte Fensterbild mitsenden");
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

        async void StartTalk(bool audio, bool hands, bool share)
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
            t.Input = new Transcriber(
                words => { if (talk == t && t.Listening) Receive(t, words); },
                failure => { if (talk == t) { Stop(false); Message(failure); } },
                () => { if (talk == t && t.Listening && !t.Busy) Message("Ich höre zu …"); });
            try
            {
                await t.Input.StartAsync();
                if (talk != t) return;
                t.Listening = true;
                result.Text = "Ich höre zu. Stell mir eine Frage oder sag mir, was ich am PC machen soll.";
                t.Status = "Hört zu";
                Message("Gespräch aktiv. Erkannte Sätze gehen an Codex. Strg + Alt + F9 beendet das Gespräch.");
                Sync();
            }
            catch (Exception ex) { if (talk == t) { Stop(false); Message(ex.Message); } }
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
            use.Enabled = available;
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
            if (t.Busy || executing) return;
            if (t.Pending != null)
            {
                if (SpeechPlan.Yes(words))
                {
                    if (t.Pending.VoiceAllowed) Confirm(t);
                    else Message("Diese Aktion bitte am Bildschirm prüfen und mit „Jetzt ausführen“ bestätigen.");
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
            Turn(t, words);
        }

        async Task Speak(Talk t, string phrase)
        {
            if (talk != t || t.Input == null || (!t.Audio && t.Pending == null)) return;
            var token = t.Session.Token;
            t.Status = t.Audio ? "Spricht" : "Prüft Freigabe";
            Sync();
            try
            {
                await t.Input.MuteAsync(true);
                token.ThrowIfCancellationRequested();
                if (t.Audio)
                {
                    await Speaker.SpeakAsync(phrase, token);
                    await Task.Delay(350, token);
                }
                await t.Input.MuteAsync(false);
            }
            catch (Exception ex)
            {
                if (talk == t)
                {
                    Stop(false);
                    Message("Gespräch angehalten. " + ex.Message);
                }
            }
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

        async void Turn(Talk t, string words)
        {
            var token = t.Session.Token;
            t.Busy = true;
            t.Status = "Denkt nach";
            query.Text = words;
            var selected = target;
            var available = streaming && frame != null && SpeechPlan.Suitable(selected);
            var size = available ? frame.Original : Size.Empty;
            bool share = available && attach.Checked;
            var originalTitle = available ? SpeechPlan.TitleOf(selected) : "";
            int revision = t.Change;
            result.Text = share ? "Codex verarbeitet deinen Satz und ein Fensterbild …" : "Codex verarbeitet deinen Satz …";
            Message(share ? "Ein Einzelbild wird mit dieser Frage übermittelt." : "Nur das Transkript und der Gesprächskontext werden übermittelt.");
            Sync();
            try
            {
                if (attach.Checked && !share) throw new InvalidOperationException("Das Fenster ist nicht für die Bildfreigabe verfügbar.");
                if (share)
                {
                    await Fresh(selected, token);
                    if (!attach.Checked || originalTitle != t.SharedTitle || originalTitle != SpeechPlan.TitleOf(selected) ||
                        t.Change != revision || !SpeechPlan.Suitable(selected))
                        throw new InvalidOperationException("Fensterinhalt gewechselt. Bitte das Bild neu freigeben.");
                }
                using (var snapshot = share ? (Bitmap)frame.Image.Clone() : null)
                {
                    Reply reply = await t.Chat.AskAsync(words, snapshot, size, token);
                    if (talk != t || selected != target || stopped) return;
                    string spoken = reply.Answer;
                    result.Text = reply.Answer;
                    if (reply.Script != null || reply.App != null)
                    {
                        if (reply.Script != null && (revision != t.Change || originalTitle != SpeechPlan.TitleOf(selected) || frame == null || frame.Original != size))
                            throw new InvalidOperationException("Das Fenster hat sich verändert. Bitte wiederhole deine Bitte.");
                        Target destination = reply.App == null ? selected : reply.App.StartsWith("fenster ", StringComparison.Ordinal)
                            ? SpeechPlan.Find(reply.App.Substring(8), Target.List(DemoHandle)) : null;
                        var plan = new SpeechPlan(reply, destination, size, snapshot, t.HandsFree);
                        t.Pending = plan;
                        script.Text = reply.Script ?? plan.Summary;
                        var first = reply.Script != null ? Step.Parse(reply.Script, size)[0] : null;
                        if (first != null && first.Name == "klick")
                        {
                            preview.Pin = Frame.Map(first.Position.Value, size, frame.Image.Size);
                            preview.Invalidate();
                        }
                        spoken = plan.VoiceAllowed ? "Soll ich " + plan.Summary + "?" :
                            "Bitte prüfe die Aktion in SkyBridge. Bestätige sie dort, wenn alles passt.";
                        result.AppendText("\r\n" + spoken);
                    }
                    else if (spoken.Length > Speaker.MaxLength)
                        spoken = "Die Antwort ist länger. Du kannst sie im Fenster nachlesen.";
                    await Speak(t, spoken);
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
                if (talk == t) { CancelProposal(t); result.Text = ex.Message; Message("Keine Aktion ausgeführt."); }
            }
            finally { FinishTurn(t); }
        }

        void FinishTurn(Talk t)
        {
            if (talk != t) return;
            t.Busy = false;
            t.Status = t.Pending == null ? "Hört zu" : "Wartet auf Freigabe";
            Message(t.Pending == null ? "Ich höre zu. Strg + Alt + F9 beendet das Gespräch." :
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

        async void Confirm(Talk t)
        {
            if (t != talk || t.Busy || t.Pending == null || !hotkeys || stopped || executing || ending) return;
            var plan = t.Pending;
            t.Pending = null;
            t.Busy = true;
            t.Status = "Führt aus";
            executing = true;
            Sync();
            var token = t.Session.Token;
            try
            {
                if (plan.Patch != null) await Fresh(plan.Target, token);
                token.ThrowIfCancellationRequested();
                plan.Validate(target, frame, Now);
                if (plan.Reply.App != null) await OpenByVoice(plan, token);
                else await new Controller(target, plan.Size, token).Run(plan.Reply.Script);
                if (talk != t) return;
                t.Chat.Note("Bestätigte Eingaben an das Fenster übergeben. Auswirkung nicht verifiziert.");
                result.Text = plan.Reply.App == null ? "Eingabe ausgeführt." : "Ziel ausgewählt. Die Bildfreigabe ist aus.";
                await Speak(t, result.Text);
            }
            catch (Exception ex)
            {
                if (talk == t)
                {
                    Stop(false);
                    result.Text = "Aktion angehalten. " + ex.Message;
                    Message(result.Text);
                }
            }
            finally
            {
                executing = false;
                if (talk == t) { CancelProposal(t); FinishTurn(t); }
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
            if (key == "editor") return name == "notepad";
            if (key == "rechner") return name == "calculatorapp" || name == "calc" ||
                (name == "applicationframehost" && (target.Name == "Rechner" || target.Name == "Calculator"));
            return key == "explorer" && name == "explorer";
        }

        void AdoptTarget(Target next)
        {
            var t = talk;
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
