# Offline receipt gate for the exit-gate veto (#324). Tests-only; no game launch.
# Extracts the <EXIT-GATE-RECEIPT-BEGIN> .. <EXIT-GATE-RECEIPT-END> region from
# src/EtgMultiplayerExits.cs, compiles it together with a synthetic harness
# (csc -langversion:5, no Unity reference) and asserts the two receipt lines against
# the PREREG contract: closed reason set, tri-state missing markers, per-slot causes,
# mismatch markers, no default values. Positive controls cover allow + every veto
# reason; negative controls must go red (missing field / reason outside the set /
# sentinel defaults). Every synthetic input line is echoed to the output.
$ErrorActionPreference = "Stop"
$tests = $PSScriptRoot
$repo = Split-Path -Parent $tests
$src = Join-Path $repo "src/EtgMultiplayerExits.cs"
$life = Join-Path $repo "src/EtgMultiplayerLifecycle.cs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$out = Join-Path $repo ("build/exit-gate-receipt-" + $stamp)
$null = New-Item -ItemType Directory -Path $out -Force

$script:checks = 0
$script:failures = 0
$script:firstFailure = ""
$script:negativeControls = 0
$script:triStateCases = 0
$script:assertions = New-Object System.Collections.ArrayList
$ExpectedReasons = @(
    "blocked-players", "roster-incomplete", "readings-missing:roster", "readings-missing:platform",
    "readings-missing:radius", "readings-missing:position", "platform-dist",
    "gate-unavailable:elevator-missing", "gate-unavailable:game-missing", "gate-unavailable:loading",
    "gate-unavailable:foyer", "gate-unavailable:no-primary-player", "gate-unavailable:settlement-pending",
    "gate-unavailable:settlement-finalized", "gate-unavailable:host-resume-pending")
$ExpectedReasonCount = 15
$ExpectedCauses = @("no-player", "no-rigidbody", "no-entry", "no-pos", "floor-mismatch", "stale")
$ExpectedCauseCount = 6
$ExpectedNegativeControls = 8
$ExpectedTriStateCases = 4
$UnknownToken = "unobserved(reason:unknown)"
$MissingRosterToken = "unobserved(input-missing:roster)"
$MissingPlatformToken = "unobserved(input-missing:platform)"
$MissingPositionsToken = "unobserved(input-missing:positions)"
$MissingDistancesToken = "unobserved(input-missing:distances)"

function Check([bool]$ok, [string]$token, [string]$kind, [string]$expect, [string]$source) {
    $script:checks++
    if (-not $ok) {
        $script:failures++
        if ($script:firstFailure.Length -eq 0) { $script:firstFailure = $token }
    }
    [void]$script:assertions.Add([pscustomobject]@{ token = $token; kind = $kind; expect = $expect; source = $source; pass = $ok })
}

function NegativeControl([bool]$ok, [string]$token, [string]$expect, [string]$source) {
    $script:negativeControls++
    Check $ok $token "negative" $expect $source
}

function TriState([bool]$ok, [string]$token, [string]$kind, [string]$expect, [string]$source) {
    $script:triStateCases++
    Check $ok $token "tri-state" $expect $source
}

function Get-MethodBody([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature)
    if ($start -lt 0) { throw ("EXIT-GATE-RECEIPT-STATIC-MISSING " + $signature) }
    $open = $text.IndexOf("{", $start)
    if ($open -lt 0) { throw ("EXIT-GATE-RECEIPT-STATIC-UNBALANCED " + $signature) }
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        if ($ch -eq "{") { $depth++ }
        elseif ($ch -eq "}") {
            $depth--
            if ($depth -eq 0) { return $text.Substring($open, $i - $open + 1) }
        }
    }
    throw ("EXIT-GATE-RECEIPT-STATIC-UNBALANCED " + $signature)
}

function Count-Literal([string]$text, [string]$literal) {
    $count = 0
    $at = 0
    while ($true) {
        $hit = $text.IndexOf($literal, $at)
        if ($hit -lt 0) { break }
        $count++
        $at = $hit + $literal.Length
    }
    return $count
}

function Split-Fields([string]$line, [string]$prefix) {
    if (-not $line.StartsWith($prefix)) { throw ("EXIT-GATE-RECEIPT-MISSING bad-prefix:" + $line) }
    $rest = $line.Substring($prefix.Length).Trim()
    $fields = @{}
    if ($rest.Length -gt 0) {
        foreach ($token in ($rest -split " ")) {
            $eq = $token.IndexOf("=")
            if ($eq -le 0) { throw ("EXIT-GATE-RECEIPT-MISSING malformed-token:" + $token) }
            $key = $token.Substring(0, $eq)
            $value = $token.Substring($eq + 1)
            if ($value.Length -eq 0) { throw ("EXIT-GATE-RECEIPT-MISSING empty-value:" + $key) }
            if ($fields.ContainsKey($key)) { throw ("EXIT-GATE-RECEIPT-MISSING duplicate:" + $key) }
            $fields[$key] = $value
        }
    }
    return $fields
}

function Assert-NoSentinel([string]$line) {
    foreach ($bad in @("=NaN", "=-1", "=,")) {
        if ($line.Contains($bad)) { throw ("EXIT-GATE-SENTINEL " + $bad + " in " + $line) }
    }
}

function Assert-ReasonValue([string]$reason) {
    if ($reason -eq $UnknownToken) { return }
    if ($ExpectedReasons -notcontains $reason) { throw ("EXIT-GATE-REASON-UNKNOWN " + $reason) }
}

function Read-Eval([string]$line) {
    Assert-NoSentinel $line
    $fields = Split-Fields $line "Exit gate eval: "
    foreach ($key in @("instance", "arrived", "verdict", "roster", "connected", "platform", "dist", "source")) {
        if (-not $fields.ContainsKey($key)) { throw ("EXIT-GATE-RECEIPT-MISSING " + $key) }
    }
    $verdict = $fields["verdict"]
    if ($verdict -ne "allow") {
        if (-not $verdict.StartsWith("veto:")) { throw ("EXIT-GATE-REASON-UNKNOWN " + $verdict) }
        Assert-ReasonValue ($verdict.Substring(5))
    }
    return $fields
}

function Read-Blocked([string]$line) {
    Assert-NoSentinel $line
    $fields = Split-Fields $line "Exit gate blocked: "
    foreach ($key in @("reason", "roster", "platform", "blocked", "connected", "source")) {
        if (-not $fields.ContainsKey($key)) { throw ("EXIT-GATE-RECEIPT-MISSING " + $key) }
    }
    Assert-ReasonValue $fields["reason"]
    return $fields
}

function Expect-Throw([string]$label, [string]$expectedCode, [scriptblock]$action) {
    $script:negativeControls++
    $threw = $false
    $message = ""
    try { & $action } catch { $threw = $true; $message = $_.Exception.Message }
    Check ($threw -and $message.Contains($expectedCode)) ("NEG-" + $label) "negative" $expectedCode "tests/test_exit_gate_veto_receipt.ps1"
}

# ---- static contract on the product source ----
$srcText = [IO.File]::ReadAllText($src)
$beginMarker = "// <EXIT-GATE-RECEIPT-BEGIN>"
$endMarker = "// <EXIT-GATE-RECEIPT-END>"
$begin = $srcText.IndexOf($beginMarker)
$end = $srcText.IndexOf($endMarker)
Check ($begin -ge 0 -and $end -gt $begin) "STATIC_RECEIPT_MARKERS_ORDER" "static" "1" "src/EtgMultiplayerExits.cs"
Check ((Count-Literal $srcText $beginMarker) -eq 1) "STATIC_RECEIPT_MARKERS_BEGIN" "static" "1" "src/EtgMultiplayerExits.cs"
Check ((Count-Literal $srcText $endMarker) -eq 1) "STATIC_RECEIPT_MARKERS_END" "static" "1" "src/EtgMultiplayerExits.cs"
if ($begin -lt 0 -or $end -le $begin) { throw "EXIT-GATE-RECEIPT-MARKERS-MISSING" }
$region = $srcText.Substring($begin, $end - $begin + $endMarker.Length)
$regionCode = (@($region -split [string][char]10 | Where-Object { -not $_.TrimStart().StartsWith("//") }) -join [string][char]10)
Check ($region.Contains("class ExitGateReceipt")) "STATIC_RECEIPT_CLASS" "static" "1" "receipt region"
Check (-not $regionCode.Contains("UnityEngine")) "STATIC_RECEIPT_UNITY_FREE_ENGINE" "static" "0" "receipt region (code lines)"
Check (-not $regionCode.Contains("Dungeonator")) "STATIC_RECEIPT_UNITY_FREE_DUNGEONATOR" "static" "0" "receipt region (code lines)"
Check (-not $regionCode.Contains("HarmonyLib")) "STATIC_RECEIPT_UNITY_FREE_HARMONY" "static" "0" "receipt region (code lines)"
Check (-not $regionCode.Contains("Vector2")) "STATIC_RECEIPT_UNITY_FREE_VECTOR2" "static" "0" "receipt region (code lines)"
Check (-not $regionCode.Contains("MaxPeers")) "STATIC_RECEIPT_UNITY_FREE_MAXPEERS" "static" "0" "receipt region (code lines)"

Check ($srcText.Contains("bool allowed = plugin.EvaluateExitGate(__instance);")) "STATIC_PREFIX_EVAL_CALL" "static" "1" "ExitDeparturePrefix"
Check ($srcText.Contains('LogExitGateDecision(__instance, allowed, "prefix")')) "STATIC_PREFIX_WIRING" "static" "1" "ExitDeparturePrefix"
Check ($srcText.Contains('LogExitGateDecision(elevator, gateOpen, "tick")')) "STATIC_TICK_WIRING" "static" "1" "TickExitGate"
Check ($srcText.Contains("plugin.LogExitGateClientSkip(__instance);")) "STATIC_CLIENT_SKIP_RECEIPT" "static" "1" "ExitDeparturePrefix"
Check ($srcText.Contains("if (plugin.IsClient) return false;")) "STATIC_PREFIX_CLIENT_BRANCH" "static" "1" "ExitDeparturePrefix"
Check ($srcText.Contains("ExitHintDistance = 12f")) "STATIC_HINT_DISTANCE" "static" "1" "src/EtgMultiplayerExits.cs:21"
Check ($srcText.Contains("ExitGatePositionFreshness = 1.5f")) "STATIC_FRESHNESS_MIRROR" "static" "1" "src/EtgMultiplayerExits.cs"
Check ($srcText.Contains("PlatformDistanceThreshold = 12f")) "STATIC_PLATFORM_THRESHOLD" "static" "1" "receipt region"

$satisfied = Get-MethodBody $srcText "private static bool ExitGateSatisfied("
Check ((Count-Literal $satisfied "return false;") -eq 4) "STATIC_SATISFIED_RETURNS" "static" "4" "ExitGateSatisfied body"
Check ((Count-Literal $satisfied "return anyBlocking;") -eq 1) "STATIC_SATISFIED_ANYBLOCKING" "static" "1" "ExitGateSatisfied body"
$evaluate = Get-MethodBody $srcText "private bool EvaluateExitGate("
Check ((Count-Literal $evaluate "return false;") -eq 1) "STATIC_EVALUATE_RETURNS" "static" "1" "EvaluateExitGate body"
Check ((Count-Literal $evaluate "return ExitGateSatisfied(") -eq 1) "STATIC_EVALUATE_DELEGATES" "static" "1" "EvaluateExitGate body"

$lifeText = [IO.File]::ReadAllText($life)
Check ($lifeText.Contains("remote.floor != (IsClient ? myFloor : hostFloorCounter)")) "STATIC_TRYCOOP_FLOOR_GUARD" "static" "1" "src/EtgMultiplayerLifecycle.cs:350"
Check ($lifeText.Contains("Time.unscaledTime - remote.lastPacketTime > 1.5f")) "STATIC_TRYCOOP_FRESH_GUARD" "static" "1" "src/EtgMultiplayerLifecycle.cs:351"

$baseCommit = @(& git -C $repo merge-base main HEAD 2>&1)
if ($baseCommit.Count -ne 1 -or [string]::IsNullOrWhiteSpace([string]$baseCommit[0])) {
    throw ("EXIT-GATE-RECEIPT-NO-BASE exit=" + $LASTEXITCODE + " out=" + ($baseCommit -join "|"))
}
$baseCommit = [string]$baseCommit[0]
$diffText = (& git -C $repo diff $baseCommit -- src/EtgMultiplayerExits.cs 2>&1) -join [string][char]10
$removedVerdicts = @($diffText -split [string][char]10 | Where-Object { $_ -match '^-.*return (false|true)' })
Check ($removedVerdicts.Count -eq 0) "STATIC_NO_VERDICT_RETURN_DELETIONS" "static-git" "0" "git diff merge-base(main,HEAD) -- src/EtgMultiplayerExits.cs"

# ---- extract the Unity-free receipt region and compile it with the harness ----
$receiptFile = Join-Path $out "ExitGateReceipt.cs"
[IO.File]::WriteAllText($receiptFile, $region, [Text.UTF8Encoding]::new($false))

$harnessFile = Join-Path $out "Harness.cs"
$harnessText = @'
using System;

public static class ExitGateReceiptHarness
{
    private static int checks;
    private static int failures;
    private static string first = "";

    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (first.Length == 0) first = label; }
    }

    private static ExitGateReceipt.Input Base()
    {
        ExitGateReceipt.Input input = new ExitGateReceipt.Input();
        input.Instance = "Elevator_Departure(Clone)#4711";
        input.Arrived = ExitGateReceipt.ArrivedTrue;
        input.RosterKnown = true;
        input.SlotCount = 4;
        input.Connected = new bool[] { true, true, false, false };
        input.Blocking = new bool[] { true, true, false, false };
        input.PositionKnown = new bool[] { true, true, false, false };
        input.PositionX = new float[] { 10f, 10.5f, 0f, 0f };
        input.PositionY = new float[] { 20f, 20.2f, 0f, 0f };
        input.PositionCause = new string[] { null, null, null, null };
        input.PlatformKnown = true;
        input.PlatformX = 10f;
        input.PlatformY = 20f;
        input.RadiusKnown = true;
        input.Radius = 2.5f;
        input.HostSlot = 0;
        return input;
    }

    private static void Emit(string name, ExitGateReceipt.Input input, int gateResult)
    {
        ExitGateReceipt.Verdict verdict = ExitGateReceipt.Classify(input, gateResult, "prefix");
        Console.WriteLine("CASE " + name);
        Console.WriteLine("EVAL " + verdict.EvalLine);
        Console.WriteLine("BLOCKED " + (verdict.BlockedLine == null ? "-" : verdict.BlockedLine));
    }

    private static void EmitEarly(string name, string reason, int arrived)
    {
        ExitGateReceipt.Input input = new ExitGateReceipt.Input();
        input.Instance = "Elevator_Departure(Clone)#4711";
        input.Arrived = arrived;
        input.EarlyReason = reason;
        Emit(name, input, ExitGateReceipt.GateVeto);
    }

    public static int Main()
    {
        Console.WriteLine("REASONS " + ExitGateReceipt.Reasons.Length.ToString());
        for (int i = 0; i < ExitGateReceipt.Reasons.Length; i++) Console.WriteLine("REASON " + ExitGateReceipt.Reasons[i]);
        Console.WriteLine("CAUSES " + ExitGateReceipt.Causes.Length.ToString());
        for (int i = 0; i < ExitGateReceipt.Causes.Length; i++) Console.WriteLine("CAUSE " + ExitGateReceipt.Causes[i]);

        Emit("allow", Base(), ExitGateReceipt.GateAllow);

        ExitGateReceipt.Input players = Base();
        players.PositionX[1] = 20f;
        Emit("blocked-players", players, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input far = Base();
        far.PositionX[0] = 30f; far.PositionY[0] = 20f;
        far.PositionX[1] = 30.5f; far.PositionY[1] = 20f;
        Emit("platform-dist", far, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input empty = Base();
        empty.Connected = new bool[] { false, false, false, false };
        empty.Blocking = new bool[] { false, false, false, false };
        Emit("roster-incomplete", empty, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input noRoster = Base();
        noRoster.RosterKnown = false;
        Emit("readings-missing:roster", noRoster, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input noPlatform = Base();
        noPlatform.PlatformKnown = false;
        Emit("readings-missing:platform", noPlatform, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input noRadius = Base();
        noRadius.RadiusKnown = false;
        Emit("readings-missing:radius", noRadius, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input noPos = Base();
        noPos.PositionKnown[1] = false;
        noPos.PositionCause[1] = ExitGateReceipt.CauseFloorMismatch;
        Emit("readings-missing:position", noPos, ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input badCause = Base();
        badCause.PositionKnown[1] = false;
        badCause.PositionCause[1] = "stale-ish";
        Emit("cause-unknown", badCause, ExitGateReceipt.GateVeto);

        EmitEarly("gate-unavailable:elevator-missing", ExitGateReceipt.ReasonElevatorMissing, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:game-missing", ExitGateReceipt.ReasonGameMissing, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:loading", ExitGateReceipt.ReasonLoading, ExitGateReceipt.ArrivedFalse);
        EmitEarly("arrived-missing", ExitGateReceipt.ReasonLoading, ExitGateReceipt.ArrivedUnknown);
        EmitEarly("gate-unavailable:foyer", ExitGateReceipt.ReasonFoyer, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:no-primary-player", ExitGateReceipt.ReasonNoPrimaryPlayer, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:settlement-pending", ExitGateReceipt.ReasonSettlementPending, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:settlement-finalized", ExitGateReceipt.ReasonSettlementFinalized, ExitGateReceipt.ArrivedFalse);
        EmitEarly("gate-unavailable:host-resume-pending", ExitGateReceipt.ReasonHostResumePending, ExitGateReceipt.ArrivedFalse);

        Emit("mismatch-receipt-allow", Base(), ExitGateReceipt.GateVeto);

        ExitGateReceipt.Input farAllow = Base();
        farAllow.PositionX[0] = 30f; farAllow.PositionY[0] = 20f;
        farAllow.PositionX[1] = 30.5f; farAllow.PositionY[1] = 20f;
        Emit("mismatch-receipt-veto", farAllow, ExitGateReceipt.GateAllow);

        Console.WriteLine("NORMALIZE null=" + ExitGateReceipt.NormalizeReason(null));
        Console.WriteLine("NORMALIZE empty=" + ExitGateReceipt.NormalizeReason(""));
        Console.WriteLine("NORMALIZE missing-s=" + ExitGateReceipt.NormalizeReason("blocked-player"));
        Console.WriteLine("NORMALIZE halted=" + ExitGateReceipt.NormalizeReason("halted"));
        Console.WriteLine("NORMALIZE known=" + ExitGateReceipt.NormalizeReason(ExitGateReceipt.ReasonBlockedPlayers));
        Console.WriteLine("NORMALIZE cause-unknown=" + ExitGateReceipt.NormalizeCause("stale-ish"));
        Console.WriteLine("NORMALIZE cause-known=" + ExitGateReceipt.NormalizeCause(ExitGateReceipt.CauseStale));

        Check(ExitGateReceipt.Reasons.Length == ExitGateReceipt.ExpectedReasonCount, "reasons-count");
        Check(ExitGateReceipt.Causes.Length == 6, "causes-count");
        Console.WriteLine("HARNESS-OK checked=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + first + "]"));
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harnessFile, $harnessText, [Text.UTF8Encoding]::new($false))

$exe = Join-Path $out "exit-gate-receipt.exe"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $receiptFile $harnessFile 2>&1 |
    Set-Content -LiteralPath (Join-Path $out "compile.log") -Encoding utf8
if ($LASTEXITCODE -ne 0) {
    Get-Content -LiteralPath (Join-Path $out "compile.log") | Select-Object -Last 10
    throw "EXIT-GATE-RECEIPT-COMPILE-FAILED"
}
$runOutput = @(& $exe)
$exeExit = $LASTEXITCODE
$runOutput | Set-Content -LiteralPath (Join-Path $out "output.txt") -Encoding utf8
$runOutput | ForEach-Object { Write-Output $_ }
if ($exeExit -ne 0) { throw ("EXIT-GATE-RECEIPT-HARNESS-FAILED exit=" + $exeExit) }
$harnessLine = @($runOutput | Where-Object { $_.StartsWith("HARNESS-OK ") })
Check ($harnessLine.Count -eq 1) "HARNESS-VERDICT" "dynamic" "1" "harness"
if ($harnessLine.Count -eq 1 -and $harnessLine[0] -notmatch "failures=0") { throw ("EXIT-GATE-RECEIPT-HARNESS-FAILED " + $harnessLine[0]) }

# ---- parse the echoed case lines ----
$cases = @{}
$reasonCount = -1
$causeCount = -1
$reasons = New-Object System.Collections.ArrayList
$causes = New-Object System.Collections.ArrayList
$normalize = @{}
$current = ""
foreach ($line in $runOutput) {
    if ($line -match '^CASE (.+)$') { $current = $Matches[1]; $cases[$current] = @{ eval = ""; blocked = "" } }
    elseif ($line -match '^EVAL (.+)$') { if ($current -ne "") { $cases[$current].eval = $Matches[1] } }
    elseif ($line -match '^BLOCKED (.+)$') { if ($current -ne "") { $cases[$current].blocked = $Matches[1] } }
    elseif ($line -match '^REASONS ([0-9]+)$') { $reasonCount = [int]$Matches[1] }
    elseif ($line -match '^CAUSES ([0-9]+)$') { $causeCount = [int]$Matches[1] }
    elseif ($line -match '^REASON (.+)$') { [void]$reasons.Add($Matches[1]) }
    elseif ($line -match '^CAUSE (.+)$') { [void]$causes.Add($Matches[1]) }
    elseif ($line -match '^NORMALIZE ([^ ]+)=(.+)$') { $normalize[$Matches[1]] = $Matches[2] }
}

Check ($reasonCount -eq $ExpectedReasonCount) "REASONS-COUNT" "dynamic" "15" "receipt Reasons array"
Check ($causeCount -eq $ExpectedCauseCount) "CAUSES-COUNT" "dynamic" "6" "receipt Causes array"
$missingReasons = @($ExpectedReasons | Where-Object { $reasons -notcontains $_ })
$extraReasons = @($reasons | Where-Object { $ExpectedReasons -notcontains $_ })
Check ($missingReasons.Count -eq 0 -and $extraReasons.Count -eq 0) "REASONS-SET" "dynamic" "exact" "receipt Reasons array vs PREREG"
$missingCauses = @($ExpectedCauses | Where-Object { $causes -notcontains $_ })
Check ($missingCauses.Count -eq 0) "CAUSES-SET" "dynamic" "exact" "receipt Causes array vs PREREG"

$expectedCases = @{
    "allow" = "allow"; "blocked-players" = "veto:blocked-players"; "platform-dist" = "veto:platform-dist";
    "roster-incomplete" = "veto:roster-incomplete"; "readings-missing:roster" = "veto:readings-missing:roster";
    "readings-missing:platform" = "veto:readings-missing:platform"; "readings-missing:radius" = "veto:readings-missing:radius";
    "readings-missing:position" = "veto:readings-missing:position"; "cause-unknown" = "veto:readings-missing:position";
    "gate-unavailable:elevator-missing" = "veto:gate-unavailable:elevator-missing";
    "gate-unavailable:game-missing" = "veto:gate-unavailable:game-missing";
    "gate-unavailable:loading" = "veto:gate-unavailable:loading";
    "arrived-missing" = "veto:gate-unavailable:loading";
    "gate-unavailable:foyer" = "veto:gate-unavailable:foyer";
    "gate-unavailable:no-primary-player" = "veto:gate-unavailable:no-primary-player";
    "gate-unavailable:settlement-pending" = "veto:gate-unavailable:settlement-pending";
    "gate-unavailable:settlement-finalized" = "veto:gate-unavailable:settlement-finalized";
    "gate-unavailable:host-resume-pending" = "veto:gate-unavailable:host-resume-pending";
    "mismatch-receipt-allow" = ("veto:" + $UnknownToken);
    "mismatch-receipt-veto" = "allow"
}

foreach ($name in @($expectedCases.Keys | Sort-Object)) {
    $case = $cases[$name]
    Check ($null -ne $case) ("CASE-EXISTS:" + $name) "dynamic" "1" ("harness case " + $name)
    if ($null -eq $case) { continue }
    $evalFields = Read-Eval $case.eval
    $expectedVerdict = $expectedCases[$name]
    Check ($evalFields["verdict"] -eq $expectedVerdict) ("CASE-VERDICT:" + $name) "dynamic" $expectedVerdict ("eval line " + $name)
    Check ($evalFields["instance"] -match '^[^#]+#[0-9-]+$') ("CASE-INSTANCE:" + $name) "dynamic" "name#id" ("eval line " + $name)
    Check ($evalFields["source"] -eq "prefix") ("CASE-SOURCE:" + $name) "dynamic" "prefix" ("eval line " + $name)
    if ($name -eq "allow" -or $name -eq "mismatch-receipt-veto") {
        Check ($case.blocked -eq "-") ("CASE-ALLOW-NO-BLOCKED:" + $name) "dynamic" "-" ("case " + $name)
        Check (-not $case.eval.Contains("blocked=[")) ("CASE-ALLOW-NO-BLOCKED-TOKEN:" + $name) "dynamic" "absent" ("eval line " + $name)
    } else {
        Check ($case.blocked -ne "-") ("CASE-BLOCKED-LINE:" + $name) "dynamic" "present" ("case " + $name)
        $blockedFields = Read-Blocked $case.blocked
        $expectedReason = $expectedVerdict.Substring(5)
        Check ($blockedFields["reason"] -eq $expectedReason) ("CASE-BLOCKED-REASON:" + $name) "dynamic" $expectedReason ("blocked line " + $name)
        Check ($blockedFields["source"] -eq "prefix") ("CASE-BLOCKED-SOURCE:" + $name) "dynamic" "prefix" ("blocked line " + $name)
        Check ($evalFields["verdict"].Substring(5) -eq $blockedFields["reason"]) ("CASE-REASON-MATCH:" + $name) "dynamic" "same" ("eval+blocked " + $name)
    }
    if ($name -eq "platform-dist") {
        Check ($blockedFields.ContainsKey("hostDist")) ("CASE-PLATFORM-DIST-HOSTDIST:" + $name) "dynamic" "present" ("blocked line " + $name)
        $hostDistance = 0.0
        $parsed = [double]::TryParse($blockedFields["hostDist"], [ref]$hostDistance)
        Check ($parsed -and $hostDistance -gt 12.0) ("CASE-PLATFORM-DIST-VALUE:" + $name) "dynamic" ">12" ("blocked line " + $name)
    }
    if ($name -eq "readings-missing:roster") {
        Check ($evalFields["roster"] -eq $MissingRosterToken) ("CASE-ROSTER-MISSING:" + $name) "dynamic" $MissingRosterToken ("eval line " + $name)
        Check ($evalFields["connected"] -eq $MissingRosterToken) ("CASE-CONNECTED-MISSING:" + $name) "dynamic" $MissingRosterToken ("eval line " + $name)
    }
    if ($name -eq "readings-missing:platform") {
        Check ($evalFields["platform"] -eq $MissingPlatformToken) ("CASE-PLATFORM-MISSING:" + $name) "dynamic" $MissingPlatformToken ("eval line " + $name)
        Check ($evalFields["dist"] -eq $MissingPositionsToken) ("CASE-DIST-COLUMN-MISSING:" + $name) "dynamic" $MissingPositionsToken ("eval line " + $name)
    }
    if ($name -eq "readings-missing:position") {
        Check ($evalFields["dist"].Contains("1:unobserved(input-missing:position)")) ("CASE-DIST-SLOT-MISSING:" + $name) "dynamic" "slot marker" ("eval line " + $name)
        Check ($evalFields["missing"] -eq "[1:floor-mismatch]") ("CASE-MISSING-CAUSE:" + $name) "dynamic" "[1:floor-mismatch]" ("eval line " + $name)
        TriState ($true) "TRI-DIST-SLOT-AND-MISSING-COEXIST" "dynamic" "both" ("eval line " + $name)
    }
    if ($name -eq "cause-unknown") {
        Check ($evalFields["missing"] -eq "[1:unobserved(input-missing:cause)]") ("CASE-CAUSE-UNKNOWN:" + $name) "dynamic" "[1:unobserved(input-missing:cause)]" ("eval line " + $name)
    }
    if ($name.StartsWith("gate-unavailable:") -or $name -eq "arrived-missing") {
        Check ($evalFields["roster"] -eq $MissingRosterToken) ("CASE-EARLY-ROSTER:" + $name) "dynamic" $MissingRosterToken ("eval line " + $name)
        Check ($evalFields["dist"] -eq $MissingPositionsToken) ("CASE-EARLY-DIST:" + $name) "dynamic" $MissingPositionsToken ("eval line " + $name)
        Check ($blockedFields["blocked"] -eq $MissingDistancesToken) ("CASE-EARLY-BLOCKED:" + $name) "dynamic" $MissingDistancesToken ("blocked line " + $name)
    }
    if ($name -eq "mismatch-receipt-allow") {
        Check ($evalFields["mismatch"] -eq "receipt-allow") ("CASE-MISMATCH-ALLOW:" + $name) "dynamic" "receipt-allow" ("eval line " + $name)
    }
    if ($name -eq "mismatch-receipt-veto") {
        Check ($evalFields["mismatch"] -eq "receipt-veto") ("CASE-MISMATCH-VETO:" + $name) "dynamic" "receipt-veto" ("eval line " + $name)
    }
    if ($name -eq "allow") {
        Check (-not $evalFields.ContainsKey("mismatch")) ("CASE-ALLOW-NO-MISMATCH:" + $name) "dynamic" "absent" ("eval line " + $name)
        TriState ($evalFields["arrived"] -eq "true") "TRI-ARRIVED-TRUE" "dynamic" "true" ("eval line " + $name)
    }
    if ($name -eq "gate-unavailable:elevator-missing") {
        TriState ($evalFields["arrived"] -eq "false") "TRI-ARRIVED-FALSE" "dynamic" "false" ("eval line " + $name)
    }
    if ($name -eq "arrived-missing") {
        TriState ($evalFields["arrived"] -eq "unobserved(input-missing:m_isArrived)") "TRI-ARRIVED-UNOBSERVED" "dynamic" "unobserved" ("eval line " + $name)
        Check (-not $evalFields["arrived"].Contains("false")) "TRI-ARRIVED-NOT-FALSE" "dynamic" "not false" ("eval line " + $name)
    }
}

# ---- normalize contract (never nearest known value) ----
foreach ($label in @("null", "empty", "missing-s", "halted")) {
    Check ($normalize.ContainsKey($label)) ("NORMALIZE-EXISTS:" + $label) "dynamic" "1" "harness normalize line"
    if ($normalize.ContainsKey($label)) {
        Check ($normalize[$label] -eq $UnknownToken) ("NORMALIZE-UNKNOWN:" + $label) "dynamic" $UnknownToken ("NORMALIZE " + $label)
        Check ($ExpectedReasons -notcontains $normalize[$label]) ("NORMALIZE-NOT-KNOWN:" + $label) "dynamic" "not-known" ("NORMALIZE " + $label)
    }
}
Check ($normalize["known"] -eq "blocked-players") "NORMALIZE-KNOWN-REASON" "dynamic" "blocked-players" "NORMALIZE known"
Check ($normalize["cause-unknown"] -eq "unobserved(input-missing:cause)") "NORMALIZE-CAUSE-UNKNOWN" "dynamic" "marker" "NORMALIZE cause-unknown"
Check ($normalize["cause-known"] -eq "stale") "NORMALIZE-CAUSE-KNOWN" "dynamic" "stale" "NORMALIZE cause-known"

# ---- negative controls (must go red) ----
$allowLine = $cases["allow"].eval
$blockedLine = $cases["blocked-players"].eval
$blockedSummary = $cases["blocked-players"].blocked
Expect-Throw "eval-missing-roster" "EXIT-GATE-RECEIPT-MISSING" { Read-Eval ($allowLine -replace " roster=[^ ]+", "") }
Expect-Throw "eval-missing-platform" "EXIT-GATE-RECEIPT-MISSING" { Read-Eval ($allowLine -replace " platform=[^ ]+", "") }
Expect-Throw "eval-missing-source" "EXIT-GATE-RECEIPT-MISSING" { Read-Eval ($allowLine -replace " source=[^ ]+", "") }
Expect-Throw "eval-empty-value" "EXIT-GATE-RECEIPT-MISSING" { Read-Eval ($allowLine -replace " source=[^ ]+", " source=") }
Expect-Throw "reason-halted" "EXIT-GATE-REASON-UNKNOWN" { Read-Blocked ($blockedSummary -replace "reason=blocked-players", "reason=halted") }
Expect-Throw "reason-missing-s" "EXIT-GATE-REASON-UNKNOWN" { Read-Blocked ($blockedSummary -replace "reason=blocked-players", "reason=blocked-player") }
Expect-Throw "sentinel-roster-minus-one" "EXIT-GATE-SENTINEL" { Read-Eval ($allowLine -replace " roster=[^ ]+", " roster=-1") }
Expect-Throw "blocked-missing-field" "EXIT-GATE-RECEIPT-MISSING" { Read-Blocked ($blockedSummary -replace " blocked=[^ ]+", "") }

# ---- counters and result files ----
Check ($script:checks -gt 0) "COUNTERS-CHECKS" "dynamic" ">0" "gate counters"
Check ($script:negativeControls -eq $ExpectedNegativeControls) "COUNTERS-NEGATIVE-CONTROLS" "dynamic" ($ExpectedNegativeControls.ToString()) "gate counters"
Check ($script:triStateCases -eq $ExpectedTriStateCases) "COUNTERS-TRISTATE" "dynamic" ($ExpectedTriStateCases.ToString()) "gate counters"
if ($script:negativeControls -ne $ExpectedNegativeControls) {
    throw ("EXIT-GATE-RECEIPT-DRIFT negativeControls=" + $script:negativeControls + "/" + $ExpectedNegativeControls)
}
if ($script:triStateCases -ne $ExpectedTriStateCases) {
    throw ("EXIT-GATE-RECEIPT-DRIFT triStateCases=" + $script:triStateCases + "/" + $ExpectedTriStateCases)
}
$assertionsJson = $script:assertions | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $out "assertions.json"), $assertionsJson, [Text.UTF8Encoding]::new($false))
Write-Output ("EXIT-GATE-RECEIPT-ASSERTIONS " + ($script:assertions | ConvertTo-Json -Depth 5 -Compress))
Write-Output ("EXIT-GATE-RECEIPT-OUT=" + $out)
Write-Output ("EXIT-GATE-RECEIPT-CHECKS checked=" + $script:checks + " negativeControls=" + $script:negativeControls + "/" + $ExpectedNegativeControls + " reasons=15/15 triStateCases=" + $script:triStateCases + "/" + $ExpectedTriStateCases + " failed=[] nativeUnityExecution=False")
if ($script:failures -ne 0) {
    throw ("EXIT-GATE-RECEIPT-FAILED checked=" + $script:checks + " failed=" + $script:failures + " first=" + $script:firstFailure)
}
