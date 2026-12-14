using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SkyBridge
{
    // Proposals are bound to one window and one review. Dictation never goes
    // directly to the keyboard, command interpreter or Process.Start.
    internal sealed class SpeechPlan
    {
        internal readonly Reply Reply;
        internal readonly Target Target;
        internal readonly Size Size;
        internal readonly string Summary;
        internal readonly string Title;
        internal readonly string ProcessName;
        internal readonly int[] Patch, DestinationPatch;
        internal bool VoiceAllowed;
        internal long Deadline;

        static readonly Regex Blocked = new Regex(
            @"password|passwort|passkey|keepass|bitwarden|1password|lastpass|authenticator|login|anmeld(en|ung)|sign[ -]?in|banking|checkout|zahlung|payment|kauf abschließen|orderbuch|trading|tradeview|[\\/]cmd\.exe|powershell|terminal|eingabeaufforderung|windows-sicherheit|windows security|administrator:",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly string[] NoInput = {
            "cmd", "conhost", "pwsh", "windowsterminal", "wt", "wsl", "bash", "mintty", "putty",
            "credentialuibroker", "logonui", "consent", "regedit", "taskmgr", "sechealthui", "code", "devenv",
            "codex", "chatgpt", "mmc", "msiexec", "rundll32", "mstsc", "anydesk", "teamviewer"
        };

        internal static string Normal(string text)
        {
            return Regex.Replace((text ?? "").ToLowerInvariant(), @"[^\p{L}\d]+", " ").Trim();
        }

        internal static bool StopRequest(string words)
        {
            return Regex.IsMatch(Normal(words), @"^(?:bitte )?(?:stopp?|not ?aus|sofort stoppen|halt|abbrechen|brich ab|hör auf|hör auf zuzuhören|beende das gespräch|gespräch beenden|mikrofon aus|ich übernehme)(?: bitte| jetzt| sofort)?$");
        }

        internal static bool Yes(string words)
        {
            return Regex.IsMatch(Normal(words), @"^(?:ja(?: bitte| genau| mach das(?: bitte)?| mach mal| gerne?| passt| das passt| führ das aus| das kannst du machen)?|mach das(?: bitte)?|mach mal|genau so|passt so|in ordnung|okay mach das|ok mach das|einverstanden|ja bitte mach das so|ja tu das|ja kannst du machen|ja passt so|ja sicher|ja klar|ja genau so|okay bitte|bitte ausführen|führ das aus|kannst du machen|ja bitte mach das)$");
        }

        internal static bool No(string words)
        {
            return Regex.IsMatch(Normal(words), @"^(?:nein|ne|nee|lieber nicht|nein lieber nicht|doch nicht|lass es|lass das|vergiss es|nicht machen|verwerfen|nein danke)(?: bitte| danke)?$");
        }

        internal static string NameOf(Target t)
        {
            if (t == null || t.Monitor != null) return "";
            try
            {
                using (var p = Process.GetProcessById((int)t.Pid))
                    return p.ProcessName.ToLowerInvariant();
            }
            catch { return ""; }
        }

        internal static string TitleOf(Target t)
        {
            var title = new StringBuilder(240);
            return t != null && Native.GetWindowText(t.Handle, title, title.Capacity) != 0 ? title.ToString().Trim() : "";
        }

        internal static bool Suitable(Target t)
        {
            var name = NameOf(t);
            var title = TitleOf(t);
            return name.Length > 0 && title.Length > 0 && !NoInput.Contains(name) &&
                !Blocked.IsMatch(name) && !Blocked.IsMatch(title);
        }

        internal static string AppName(string key)
        {
            switch (key)
            {
                case "paint": return "Paint";
                case "editor": return "Editor";
                case "rechner": return "Taschenrechner";
                case "explorer": return "Datei-Explorer";
                case "uebung": return "Übungsraum";
                default: return null;
            }
        }

        internal static string LaunchPath(string key)
        {
            switch (key)
            {
                case "paint": return Path.Combine(Environment.SystemDirectory, "mspaint.exe");
                case "editor": return Path.Combine(Environment.SystemDirectory, "notepad.exe");
                case "rechner": return Path.Combine(Environment.SystemDirectory, "calc.exe");
                case "explorer": return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                default: throw new InvalidOperationException("Diese App kann ich nicht starten.");
            }
        }

        internal static Target Find(string key, IEnumerable<Target> windows)
        {
            string word = Normal(key);
            var possible = windows.Where(t => t.Monitor == null && Suitable(t)).ToList();
            var matches = possible.Where(t => Normal(NameOf(t)) == word).ToList();
            if (matches.Count == 0) matches = possible.Where(t => (" " + Normal(t.Name) + " ").Contains(" " + word + " ")).ToList();
            if (matches.Count != 1)
                throw new InvalidOperationException("Ich finde kein eindeutiges Fenster. Bitte wähle es in der Fensterliste aus.");
            return matches[0];
        }

        internal SpeechPlan(Reply reply, Target target, Size size, Bitmap shared, bool allowSpoken)
        {
            Reply = reply;
            Target = target;
            Size = size;
            Title = TitleOf(target);
            ProcessName = NameOf(target);
            VoiceAllowed = allowSpoken;
            if (reply.App != null)
            {
                if (reply.Script != null) throw new InvalidOperationException("Unklarer Auftrag.");
                string name = AppName(reply.App);
                if (name != null) Summary = name + " öffnen";
                else if (reply.App.StartsWith("fenster ", StringComparison.Ordinal) && Suitable(target))
                    Summary = "Zu " + ProcessName + " wechseln";
                else throw new InvalidOperationException("Dieses Fenster kann ich nicht auswählen.");
                return;
            }
            if (!Suitable(target) || target.Bounds().Size != size)
                throw new InvalidOperationException("Für dieses Ziel sind Spracheingaben gesperrt.");
            if (reply.RequestImage)
            {
                if (shared != null || reply.Script != null)
                    throw new InvalidOperationException("Ungültige Bildanfrage.");
                Summary = "für diese Frage ein einzelnes Bild des aktuellen Fensters von " + ProcessName + " an Codex senden";
                return;
            }
            var descriptions = new List<string>();
            foreach (var step in Step.Parse(reply.Script, size))
            {
                switch (step.Name)
                {
                    case "ziehen":
                        if (shared == null || !step.Position.HasValue || !step.Destination.HasValue ||
                            Step.Parse(reply.Script, size).Count != 1)
                            throw new InvalidOperationException("Bitte zuerst das aktuelle Fensterbild freigeben.");
                        Patch = Sample(shared, size, step.Position.Value);
                        DestinationPatch = Sample(shared, size, step.Destination.Value);
                        descriptions.Add("die markierte Stelle zum Ziel ziehen");
                        VoiceAllowed = false;
                        break;
                    case "maus": case "rechtsklick": case "doppelklick": case "klick":
                        if (shared == null || !step.Position.HasValue || descriptions.Count != 0)
                            throw new InvalidOperationException("Bitte zuerst das aktuelle Fensterbild freigeben.");
                        Patch = Sample(shared, size, step.Position.Value);
                        descriptions.Add(step.Name == "maus" ? "den Zeiger an die markierte Stelle bewegen" :
                            step.Name == "rechtsklick" ? "mit rechts auf die Markierung klicken" :
                            step.Name == "doppelklick" ? "die markierte Stelle doppelt anklicken" : "die markierte Stelle anklicken");
                        if (step.Name != "klick" && step.Name != "maus") VoiceAllowed = false;
                        break;
                    case "text":
                        descriptions.Add("„" + step.Value + "“ schreiben");
                        break;
                    case "taste": descriptions.Add(step.Value + " drücken"); break;
                    case "hoch": descriptions.Add("nach oben scrollen"); break;
                    case "runter": descriptions.Add("nach unten scrollen"); break;
                    default: throw new InvalidOperationException("Aktion nicht zulässig.");
                }
            }
            bool practice;
            using (var thisProcess = Process.GetCurrentProcess()) practice = target.Pid == thisProcess.Id;
            var friendly = practice ? "Übungsraum" : ProcessName;
            Summary = "In " + friendly + " " + String.Join(", dann ", descriptions);
            bool simple = practice || ProcessName == "notepad" || ProcessName == "calculatorapp" || ProcessName == "calc";
            if (Summary.Length > 230 || (!simple && (Patch != null || Step.Parse(reply.Script, size).Any(s => s.Name == "text"))))
                VoiceAllowed = false;
        }

        // Compare a small area around each proposed click against the reviewed
        // frame. Never send the replacement frame to the model automatically.
        static int[] Sample(Bitmap img, Size size, Point original)
        {
            Point p = Frame.Map(original, size, img.Size);
            var patch = new List<int>();
            for (int y = -20; y <= 20; y += 2)
                for (int x = -44; x <= 44; x += 2)
                    if (p.X + x >= 0 && p.X + x < img.Width && p.Y + y >= 0 && p.Y + y < img.Height)
                        patch.Add(img.GetPixel(p.X + x, p.Y + y).ToArgb());
            return patch.ToArray();
        }

        internal void Validate(Target current, Frame latest, long now)
        {
            if (Deadline == 0 || now > Deadline) throw new InvalidOperationException("Die Freigabe ist abgelaufen.");
            if (Target == null && AppName(Reply.App) != null) return;
            if (!Suitable(Target) || TitleOf(Target) != Title || NameOf(Target) != ProcessName)
                throw new InvalidOperationException("Das Ziel hat sich geändert. Bitte versuch es erneut.");
            if (Reply.App != null) return;
            if (current != Target || latest == null || latest.Original != Size || Target.Bounds().Size != Size ||
                (Stopwatch.GetTimestamp() - latest.Time) / (double)Stopwatch.Frequency > 2.5)
                throw new InvalidOperationException("Das Fenster hat sich geändert oder die Vorschau ist veraltet.");
            if (Patch != null && !Patch.SequenceEqual(Sample(latest.Image, Size, Step.Parse(Reply.Script, Size)[0].Position.Value)))
                throw new InvalidOperationException("Das Klickziel hat sich geändert. Bitte neu anfragen.");
            if (DestinationPatch != null && !DestinationPatch.SequenceEqual(
                Sample(latest.Image, Size, Step.Parse(Reply.Script, Size)[0].Destination.Value)))
                throw new InvalidOperationException("Das Ziel wurde verändert. Bitte neu anfragen.");
        }
    }
}
