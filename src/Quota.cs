using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SkyBridge
{
    internal sealed partial class Dashboard
    {
        // Approval applies only to windows already at 50% in the reviewed snapshot.
        // Another threshold crossing, a reset or an app restart requires a new decision.
        internal sealed class LimitState
        {
            internal Allowance Current { get; private set; }
            bool primary, secondary;

            internal void Update(Allowance next)
            {
                var old = Current;
                primary = primary && old != null && next != null && !next.Reached &&
                    next.PrimaryUsed >= 50 && old.PrimaryMinutes == next.PrimaryMinutes && old.PrimaryReset == next.PrimaryReset;
                secondary = secondary && old != null && next != null && !next.Reached &&
                    next.SecondaryUsed >= 50 && old.SecondaryMinutes == next.SecondaryMinutes && old.SecondaryReset == next.SecondaryReset;
                Current = next;
            }

            internal bool Waiting
            {
                get
                {
                    return Current != null && !Current.Reached &&
                        ((!primary && Current.PrimaryUsed >= 50) || (!secondary && Current.SecondaryUsed >= 50));
                }
            }

            internal bool Accept(Allowance reviewed)
            {
                if (!Waiting || Current != reviewed) return false;
                primary = Current.PrimaryUsed >= 50;
                secondary = Current.SecondaryUsed >= 50;
                return true;
            }
        }

        readonly LimitState quota = new LimitState();
        Task<Allowance> readingLimits;
        System.Windows.Forms.Timer quotaTimer;
        long checkedAt;
        int limitGeneration;
        bool limitError;

        async Task<bool> StartLimits(Talk owner)
        {
            if (owner != talk || ending || stopped) return false;
            if (!receiveLiveSpeech || floating == null) return true;
            var token = owner.Session.Token;
            if (!await CanAsk(token) || owner != talk || token.IsCancellationRequested) return false;
            if (quotaTimer != null) return true;
            quotaTimer = new System.Windows.Forms.Timer { Interval = 60000 };
            quotaTimer.Tick += async delegate {
                if (owner == talk && !token.IsCancellationRequested) await CanAsk(token);
            };
            quotaTimer.Start();
            return true;
        }

        void StopLimits()
        {
            ++limitGeneration;
            readingLimits = null;
            if (quotaTimer != null)
            {
                quotaTimer.Stop();
                quotaTimer.Dispose();
                quotaTimer = null;
            }
            // Keep the last reading and review decision in memory across microphone stops.
        }

        Task<bool> CanAsk(CancellationToken token)
        {
            return CheckLimits(token, false);
        }

        async Task<bool> CheckLimits(CancellationToken token, bool refresh)
        {
            if (token.IsCancellationRequested || ending || stopped) return false;
            int generation = limitGeneration;
            var previous = quota.Current;
            if (refresh || readingLimits != null || previous == null || Now - checkedAt >= 59000 ||
                previous.PrimaryReset <= DateTimeOffset.UtcNow || previous.SecondaryReset <= DateTimeOffset.UtcNow)
            {
                // Timer, menu and send button share a single pending request on the UI thread.
                if (readingLimits == null) readingLimits = Allowance.ReadAsync(talk == null ? session.Token : talk.Session.Token);
                var pending = readingLimits;
                Allowance answer = null;
                try { answer = await pending; }
                catch (OperationCanceledException) { }
                catch (InvalidOperationException) { }
                finally { if (pending == readingLimits) readingLimits = null; }
                if (generation != limitGeneration || token.IsCancellationRequested || ending || stopped) return false;
                quota.Update(answer);
                checkedAt = Now;
                limitError = answer == null;
            }

            var current = quota.Current;
            if (current != null && !current.Reached && !quota.Waiting) return true;
            string reason = current == null ? "Codex pausiert. Kontingent nicht verfügbar. ChatGPT-Anmeldung und Verbindung prüfen." :
                current.Reached ? "Codex-Limit erreicht. Nach dem Zurücksetzen erneut prüfen." :
                "Codex pausiert · " + current.Summary + " genutzt. Rechtsklick auf die Kugel → Weiter.";
            if (talk != null) Stop(false);
            if (asking) result.Text = reason;
            Message(reason);
            NoticeIfCompact(reason);
            return false;
        }

        void LimitOptions(ContextMenuStrip menu)
        {
            var current = quota.Current;
            string summary = readingLimits != null ? "Wird geprüft …" :
                current == null ? (limitError ? "Nicht verfügbar" : "Noch nicht geprüft") :
                current.Summary + " genutzt" + (current.Reached ? " · Limit erreicht" : quota.Waiting ? " · Pause" : "");
            menu.Items.Add("Codex  ·  " + summary).Enabled = false;
            if (quota.Waiting)
            {
                menu.Items.Add("Weiter", null, delegate {
                    if (ending || stopped || readingLimits != null || !quota.Accept(current)) return;
                    const string note = "Freigabe erteilt. Gespräch oder Anfrage bitte selbst neu starten.";
                    Message(note);
                    NoticeIfCompact(note);
                }).Enabled = !stopped && readingLimits == null;
            }
            menu.Items.Add("Kontingent aktualisieren", null, async delegate {
                if (ending || stopped || readingLimits != null) return;
                var token = talk == null ? session.Token : talk.Session.Token;
                if (!await CheckLimits(token, true)) return;
                string note = "Codex · " + quota.Current.Summary + " genutzt.";
                Message(note);
                NoticeIfCompact(note);
            }).Enabled = !stopped && readingLimits == null && !executing;
            menu.Items.Add(new ToolStripSeparator());
        }
    }
}
