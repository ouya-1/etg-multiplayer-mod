$ErrorActionPreference = 'Stop'
# #355：Meta 观察 DTO 的 JSON 往返检查。只切取纯 System/Collections/Text 区段离线编译，
# 不引用 Unity 或产品程序集，不启动游戏，不改源。
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/meta-coin-json-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$sourcePath = Join-Path $PSScriptRoot 'RealPlayPickupSweep.cs'
$source = [IO.File]::ReadAllText($sourcePath)
$begin = $source.IndexOf('[Serializable] public sealed class MetaSweepSprite')
$end = $source.IndexOf('private static bool MetaSweepBalance', $begin)
$writer = $source.IndexOf('// #355 evidence only: DTO JSON independent', $end)
if ($begin -lt 0 -or $end -lt $begin -or $writer -lt 0) { throw 'Meta DTO/writer region markers missing' }
$dtos = $source.Substring($begin, $end - $begin)
$json = $source.Substring($writer)
$harness = Join-Path $run 'MetaCoinJsonHarness.cs'
$slice = Join-Path $run 'MetaCoinJsonSlice.cs'
$dto = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

public sealed partial class RealPlayProbe
{
    private const int MetaSweepCount = 3;
$dtos
}
$json
"@
[IO.File]::WriteAllText($slice, $dto)
$routePlan = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayBossRoutePlan.cs'))
$tinyAt = $routePlan.IndexOf('internal static class TinyJson')
if ($tinyAt -lt 0) { throw 'TinyJson region missing' }
$tiny = $routePlan.Substring($tinyAt)
[IO.File]::AppendAllText($slice, "`n" + $tiny)

$check = @'
using System;
using System.Collections.Generic;
using System.Text;

public static class MetaCoinJsonHarness
{
    private static int checks, failures;
    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static RealPlayProbe.MetaSweepCoin Coin(uint id, float x, float y)
    {
        RealPlayProbe.MetaSweepCoin coin = new RealPlayProbe.MetaSweepCoin();
        coin.id = id; coin.pickupId = 297; coin.amount = 1; coin.amountObserved = true;
        coin.pickupObserved = true; coin.holoObserved = true; coin.automatic = true;
        coin.sharedX = x; coin.sharedY = y; coin.x = x; coin.y = y;
        coin.sprite = new RealPlayProbe.MetaSweepSprite(); coin.sprite.observed = true; coin.sprite.rendererEnabled = true;
        coin.sprite.shader = "quote\"slash\\tab\t";
        coin.target = new RealPlayProbe.MetaSweepSprite(); coin.target.observed = true;
        coin.target.shader = "Brave/Internal/HologramShader";
        return coin;
    }
    public static int Main()
    {
        string text = MetaSweepDtoJson.Write(Coin(1u, 174.5f, 20.125f));
        Check(text.Contains("\"sprite\":{"), "nested object emitted");
        Check(text.Contains("\"target\":{"), "nested holo target emitted");
        Check(text.Contains("\"pickupId\":297"), "integer field emitted");
        Check(text.Contains("\\\"") && text.Contains("\\\\"), "escapes preserved");
        RealPlayProbe.MetaSweepCoin parsed = (RealPlayProbe.MetaSweepCoin)RealPlayProbe.ReadValue(TinyJson.Parse(text), typeof(RealPlayProbe.MetaSweepCoin));
        Check(parsed.id == 1u && parsed.pickupId == 297 && parsed.amount == 1, "scalar round trip");
        Check(parsed.sprite != null && parsed.sprite.shader == "quote\"slash\\tab\t", "nested round trip");
        Check(parsed.target != null && parsed.target.shader == "Brave/Internal/HologramShader", "holo target round trip");
        Check(parsed.x == 174.5f && parsed.sharedY == 20.125f, "float round trip");

        RealPlayProbe.MetaSweepPlan plan = new RealPlayProbe.MetaSweepPlan();
        plan.dropX = 174.5f; plan.dropY = 20.125f; plan.parkX = 150f; plan.parkY = 30f;
        plan.room = "room"; plan.targets = new RealPlayProbe.MetaSweepCoin[] { Coin(1u, 1f, 2f), Coin(2u, 3f, 4f), Coin(3u, 5f, 6f) };
        string planText = MetaSweepDtoJson.Write(plan);
        Check(planText.Contains("\"targets\":[{"), "target array emitted");
        RealPlayProbe.MetaSweepPlan back = (RealPlayProbe.MetaSweepPlan)RealPlayProbe.ReadValue(TinyJson.Parse(planText), typeof(RealPlayProbe.MetaSweepPlan));
        Check(back.targets != null && back.targets.Length == 3, "three targets survive round trip");
        Check(back.targets[2].id == 3u && back.targets[1].y == 4f, "target order and values survive");
        Check(back.dropX == 174.5f && back.expected == 3 && back.caseId == "meta-coin-sweep-2p", "plan defaults survive");

        RealPlayProbe.MetaSweepFrame frame = new RealPlayProbe.MetaSweepFrame();
        frame.frame = 10; frame.players = new RealPlayProbe.MetaSweepPlayer[0]; frame.coins = new RealPlayProbe.MetaSweepCoin[0];
        string emptyText = MetaSweepDtoJson.Write(frame);
        Check(emptyText.Contains("\"players\":[]") && emptyText.Contains("\"coins\":[]"), "empty arrays emitted");
        RealPlayProbe.MetaSweepFrame emptyBack = (RealPlayProbe.MetaSweepFrame)RealPlayProbe.ReadValue(TinyJson.Parse(emptyText), typeof(RealPlayProbe.MetaSweepFrame));
        Check(emptyBack.players != null && emptyBack.players.Length == 0, "empty player array survives");
        Check(emptyBack.coins != null && emptyBack.coins.Length == 0, "empty coin array survives");
        Console.WriteLine("META-COIN-JSON " + (failures == 0 ? "PASS" : "FAIL") + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harness, $check)
# ReadValue/TinyJson 是私有成员：用 partial 外的内部桥接访问，不允许反射绕开可见性。
$bridge = @"
public sealed partial class RealPlayProbe
{
    public static object ReadValue(object node, System.Type type) { return MetaSweepReadValue(node, type); }
}
"@
[IO.File]::AppendAllText($slice, $bridge)
Get-ChildItem -LiteralPath $run -Filter '*.cs' | Get-FileHash | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /langversion:5 /utf8output "/out:$run\MetaCoinJson.exe" $slice $harness
if ($LASTEXITCODE) { throw 'Offline Meta JSON harness did not compile' }
$log = @(& "$run\MetaCoinJson.exe" 2>&1)
$exit = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $run 'harness.log') -Encoding utf8
$log
@{
    passed = ($exit -eq 0)
    nativeUnityExecution = $false
    experience = 'DTO JSON round trip only: proves the evidence channel can carry coins/holo targets/empty arrays; it is not native pickup or visibility acceptance.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host "META-COIN-JSON-EVIDENCE $run"
exit $exit
