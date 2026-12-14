using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SkyBridge
{
    // Codex subscription windows, not token counts, costs or a per-app estimate.
    internal sealed class Allowance
    {
        internal readonly int? PrimaryUsed, SecondaryUsed;
        internal readonly int? PrimaryMinutes, SecondaryMinutes;
        internal readonly DateTimeOffset? PrimaryReset, SecondaryReset;
        internal readonly bool Reached;
        internal int MaxUsed { get { return Math.Max(PrimaryUsed ?? 0, SecondaryUsed ?? 0); } }

        internal string Summary
        {
            get
            {
                var parts = new List<string>();
                if (PrimaryUsed.HasValue) parts.Add(Label(PrimaryMinutes, "Primär") + " " + PrimaryUsed + " %");
                if (SecondaryUsed.HasValue) parts.Add(Label(SecondaryMinutes, "Sekundär") + " " + SecondaryUsed + " %");
                return String.Join(" · ", parts);
            }
        }

        static string Label(int? mins, string fallback)
        {
            if (!mins.HasValue) return fallback;
            if (mins == 10080) return "Woche";
            if (mins % 1440 == 0) return (mins / 1440) + " d";
            if (mins % 60 == 0) return (mins / 60) + " h";
            return mins + " min";
        }

        const string Options = "--no-daemon app-server --stdio --disable apps --disable plugins" +
            " --disable hooks --disable computer_use --disable browser_use --disable shell_tool" +
            " --disable shell_snapshot --disable skill_mcp_dependency_install --disable remote_plugin" +
            " -c analytics.enabled=false -c model_provider=openai -c history.persistence=none";
        const string Hello = "{\"method\":\"initialize\",\"id\":1,\"params\":{\"clientInfo\":" +
            "{\"name\":\"viti_skybridge\",\"title\":\"Viti SkyBridge\",\"version\":\"1.0\"}}}";
        const string Query = "{\"method\":\"initialized\",\"params\":{}}\n" +
            "{\"method\":\"account/rateLimits/read\",\"id\":2}";

        internal static Task<Allowance> ReadAsync(CancellationToken token)
        {
            return Task.Run(() =>
            {
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    limit.CancelAfter(TimeSpan.FromSeconds(15));
                    try
                    {
                        var cli = Advisor.FindCli();
                        var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        Advisor.CheckLogin(cli, folder, limit.Token);
                        return Request(cli, folder, limit.Token);
                    }
                    catch (Exception)
                    {
                        token.ThrowIfCancellationRequested();
                        // Never expose CLI diagnostics, account details or a raw RPC response.
                        throw Unavailable();
                    }
                }
            }, token);
        }

        // Stdio only. No account login, model turn, thread, reset or credit operations.
        static Allowance Request(string cli, string folder, CancellationToken token)
        {
            var start = new ProcessStartInfo(cli, Options) {
                WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var env = start.EnvironmentVariables;
            foreach (var key in env.Keys.Cast<string>().ToArray())
                if (key.StartsWith("OPENAI_", StringComparison.OrdinalIgnoreCase) ||
                    (key.StartsWith("CODEX_", StringComparison.OrdinalIgnoreCase) &&
                     !key.Equals("CODEX_HOME", StringComparison.OrdinalIgnoreCase)))
                    env.Remove(key);
            token.ThrowIfCancellationRequested();
            using (var job = ChildJob.Create())
            using (var proc = new Process { StartInfo = start })
            {
                ChildJob.Start(job, proc);
                using (token.Register(() => ChildJob.TerminateJobObject(job, 1)))
                {
                    proc.ErrorDataReceived += delegate { };
                    proc.BeginErrorReadLine();
                    Exchange(proc, Hello, 1, token);
                    var result = Exchange(proc, Query, 2, token);
                    proc.StandardInput.Close();
                    token.ThrowIfCancellationRequested();
                    return new Allowance(result);
                }
            }
        }

        static Dictionary<string, object> Exchange(Process proc, string request, int id, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var data = Encoding.UTF8.GetBytes(request + "\n");
            proc.StandardInput.BaseStream.Write(data, 0, data.Length);
            proc.StandardInput.BaseStream.Flush();
            var json = new JavaScriptSerializer { MaxJsonLength = 256 * 1024, RecursionLimit = 24 };
            string line;
            while ((line = proc.StandardOutput.ReadLine()) != null)
            {
                token.ThrowIfCancellationRequested();
                var msg = json.Deserialize<Dictionary<string, object>>(line);
                if (msg == null || msg.ContainsKey("method") || !Object.Equals(Field(msg, "id"), id)) continue;
                var result = ObjectField(msg, "result");
                if (result == null || msg.ContainsKey("error")) throw Unavailable();
                return result;
            }
            throw Unavailable();
        }

        static object Field(Dictionary<string, object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key, out value) ? value : null;
        }

        static Dictionary<string, object> ObjectField(Dictionary<string, object> data, string key)
        {
            return Field(data, key) as Dictionary<string, object>;
        }

        static int? Window(Dictionary<string, object> data, string key, out int? minutes, out DateTimeOffset? reset)
        {
            minutes = null;
            reset = null;
            if (Field(data, key) == null) return null;
            var window = ObjectField(data, key);
            var used = Field(window, "usedPercent") as int?;
            if (!used.HasValue || used < 0 || used > 100) throw Unavailable();
            var duration = Field(window, "windowDurationMins") as int?;
            if (duration > 0) minutes = duration;
            object seconds = Field(window, "resetsAt");
            if (seconds is int || seconds is long) reset = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(seconds));
            return used;
        }

        internal Allowance(Dictionary<string, object> result)
        {
            var limits = ObjectField(ObjectField(result, "rateLimitsByLimitId"), "codex") ?? ObjectField(result, "rateLimits");
            var id = Field(limits, "limitId");
            if (id != null && !Object.Equals(id, "codex")) throw Unavailable();
            PrimaryUsed = Window(limits, "primary", out PrimaryMinutes, out PrimaryReset);
            SecondaryUsed = Window(limits, "secondary", out SecondaryMinutes, out SecondaryReset);
            if (!PrimaryUsed.HasValue && !SecondaryUsed.HasValue) throw Unavailable();
            Reached = MaxUsed >= 100 || Field(limits, "rateLimitReachedType") != null ||
                Object.Equals(Field(limits, "spendControlReached"), true);
        }

        static InvalidOperationException Unavailable()
        {
            return new InvalidOperationException("Codex-Kontingent nicht verfügbar. ChatGPT-Anmeldung und Verbindung prüfen.");
        }
    }
}
