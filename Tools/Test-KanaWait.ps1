$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Assets/AIManager.cs') -Raw
$start = $source.IndexOf('        float waitDeadline = Time.realtimeSinceStartup + 5f;')
$end = $source.IndexOf('        if (kanaSpeechCache.TryGetValue(source, out string cached))', $start)
if ($start -lt 0 -or $end -lt 0) { throw 'Kana wait implementation not found' }
$waitCode = $source.Substring($start, $end - $start)
# Execute the production wait loop, without Unity or any paid API requests.
$harness = @'
using System;
using System.Collections;
using System.Collections.Generic;
public class KanaWaitRegression {
    static class Time { public static float realtimeSinceStartup; }
    class KanaRequestLease { public float expiresAt; }
    readonly Dictionary<string, KanaRequestLease> kanaRequestsInFlight = new Dictionary<string, KanaRequestLease>();
    readonly Dictionary<string, string> kanaSpeechCache = new Dictionary<string, string>();
    IEnumerator Wait(string source, Action<string> callback) {
__WAIT__
        callback("acquired");
    }
    public static string Run() {
        var h = new KanaWaitRegression();
        string result = null;
        Time.realtimeSinceStartup = 0;
        h.kanaRequestsInFlight["line"] = new KanaRequestLease { expiresAt = 5 };
        var pending = h.Wait("line", s => result = s);
        if (!pending.MoveNext()) throw new Exception("Active owner was not awaited");
        Time.realtimeSinceStartup = 6;
        if (pending.MoveNext() || result != "acquired" || h.kanaRequestsInFlight.ContainsKey("line"))
            throw new Exception("Cancelled owner did not expire");
        h.kanaRequestsInFlight["line"] = new KanaRequestLease { expiresAt = 99 };
        h.kanaSpeechCache["line"] = "cached";
        if (h.Wait("line", s => result = s).MoveNext() || result != "cached")
            throw new Exception("Cache was blocked");
        h.kanaSpeechCache.Clear();
        pending = h.Wait("line", s => result = s);
        pending.MoveNext();
        Time.realtimeSinceStartup = 12;
        if (pending.MoveNext() || result != "line") throw new Exception("Wait was not bounded");
        return "PASS: cancelled owner expiry, cache bypass, bounded fallback";
    }
}
'@
Add-Type -TypeDefinition ($harness.Replace('__WAIT__', $waitCode))
[KanaWaitRegression]::Run()
