#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$leaf = 'EtgMultiplayerMapTeleportRequest.cs'
$found = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src') | Where-Object Name -eq $leaf)
if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
$source = $found[0].FullName
$cases = @'
namespace EtgMultiplayer
{
    public static class MapTeleportRequestTests
    {
        private static int checks;

        private static void Check(bool condition, string scenario)
        {
            if (!condition) throw new System.Exception(scenario);
            checks++;
        }

        private static void Verdicts()
        {
            var request = new MapTeleportRequest();
            request.Begin(7);
            uint old = request.Id;
            request.Begin(7);
            uint txn = request.Id;
            request.RecordSend(0f);

            Check(request.ClassifyVerdict(old, true, false, true) == MapTeleportRequest.Verdict.Stale, "superseded grant");
            Check(request.ClassifyVerdict(old, true, false, false) == MapTeleportRequest.Verdict.Stale, "superseded rejection");
            Check(request.ClassifyVerdict(txn, false, false, true) == MapTeleportRequest.Verdict.Stale, "grant without target");
            Check(request.ClassifyVerdict(txn, false, false, false) == MapTeleportRequest.Verdict.Stale, "rejection without target");
            Check(request.ClassifyVerdict(txn, true, false, false) == MapTeleportRequest.Verdict.Reject, "matching rejection");
            Check(request.ClassifyVerdict(txn, true, false, true) == MapTeleportRequest.Verdict.Grant, "matching grant");
            Check(request.ClassifyVerdict(txn, true, true, true) == MapTeleportRequest.Verdict.Stale, "duplicate grant during arrival");
            Check(request.ClassifyVerdict(txn, true, true, false) == MapTeleportRequest.Verdict.Stale, "ignore rejection during arrival");
            Check(request.Id == txn && request.Attempts == 1 && request.Evaluate(7, .5f, false) == MapTeleportRequest.Step.Retry,
                "classification leaves the transaction and retry budget alone");

            // The receiver advances the deadline and clears a timeout before classifying the verdict.
            for (int retry = 1; retry <= 5; retry++) request.RecordSend(retry * .5f);
            Check(request.Evaluate(7, 3f, false) == MapTeleportRequest.Step.Timeout, "timeout at the sixth deadline");
            request.Clear();
            Check(request.ClassifyVerdict(txn, false, false, true) == MapTeleportRequest.Verdict.Stale, "same-frame grant after timeout");
            Check(request.ClassifyVerdict(txn, false, false, false) == MapTeleportRequest.Verdict.Stale, "late rejection after timeout");
        }

        public static int Run()
        {
            checks = 0;
            var request = new MapTeleportRequest();
            request.Begin(7);
            uint first = request.Id;
            Check(first != 0 && request.Attempts == 0, "new request");
            for (int attempt = 1; attempt <= 6; attempt++)
            {
                float now = attempt * .75f;
                request.RecordSend(now);
                Check(request.Evaluate(7, now + .499f, false) == MapTeleportRequest.Step.Wait, "full send interval");
                Check(request.Evaluate(7, now + .5f, false) == (attempt == 6 ? MapTeleportRequest.Step.Timeout
                    : MapTeleportRequest.Step.Retry), "deadline " + attempt);
            }
            Check(request.Evaluate(7, 6f, true) == MapTeleportRequest.Step.Wait, "grant retires retry clock");
            Check(request.Evaluate(8, 6f, true) == MapTeleportRequest.Step.Cancel, "floor invalidates grant");
            Check(request.Evaluate(8, 6f, false) == MapTeleportRequest.Step.Cancel, "floor precedes timeout");
            request.Begin(8);
            uint replacement = request.Id;
            Check(replacement != first && request.Attempts == 0, "replacement gets fresh budget");
            request.RecordSend(7f);
            Check(request.Evaluate(8, 7.5f, false) == MapTeleportRequest.Step.Retry, "replacement retries");
            request.Clear();
            Check(request.Id == 0 && request.Evaluate(8, 10f, false) == MapTeleportRequest.Step.Wait, "idle after clear");
            request.Begin(8);
            Check(request.Id != replacement && request.Id != first, "clear does not recycle live ids");
            Verdicts();
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source) + "`n" + $cases) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.MapTeleportRequestTests]::Run()
Write-Output "PASS MapTeleportRequest: $count checks (C# 5, without Unity or plugin)"
