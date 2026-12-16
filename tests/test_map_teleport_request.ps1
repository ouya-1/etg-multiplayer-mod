#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/EtgMultiplayerMapTeleportRequest.cs'
$cases = @'
namespace EtgMultiplayer
{
    public static class MapTeleportRequestTests
    {
        private static void Check(bool condition, string scenario)
        {
            if (!condition) throw new System.Exception(scenario);
        }

        public static void Run()
        {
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
        }
    }
}
'@
Add-Type -TypeDefinition ([IO.File]::ReadAllText($source) + "`n" + $cases) -CompilerOptions '/langversion:5'
[EtgMultiplayer.MapTeleportRequestTests]::Run()
Write-Output 'PASS MapTeleportRequest (C# 5, without Unity or plugin)'
