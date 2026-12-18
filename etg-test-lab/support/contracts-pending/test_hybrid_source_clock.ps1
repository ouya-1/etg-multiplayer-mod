#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$Recompute,
    [string]$From
)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}
function Resolve-EtgmRelative([string]$name) {
    $absolute = Resolve-EtgmSrc $project $name
    return [IO.Path]::GetRelativePath($project, $absolute).Replace('\', '/')
}

$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required." }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = (Join-Path $project "build")
if (-not $Out.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh build child: $Out"
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
if ($Recompute) {
    if (-not $From) { throw "-Recompute requires -From <prior run directory>" }
    $From = [IO.Path]::GetFullPath($From)
    if (-not (Test-Path -LiteralPath (Join-Path $From "result.json"))) { throw "No result.json under -From: $From" }
}
$null = New-Item -ItemType Directory -Path $Out

$sources = @(
    (Resolve-EtgmRelative "EtgMultiplayerPlayerShotLease.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerPlayerShots.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerPlayerShotProduction.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerProjectiles.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerProtocol.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerProjectileWire.cs"),
    (Resolve-EtgmRelative "EtgMultiplayerAllocA1Pilot.cs")
)
$fixtureName = "HybridSourceClockTests.cs"
$manifest = [Collections.Generic.List[object]]::new()
foreach ($relative in $sources + @("etg-test-lab/offline/Infrastructure/$fixtureName", "etg-test-lab/support/contracts-pending/test_hybrid_source_clock.ps1")) {
    $path = Join-Path $project $relative
    $manifest.Add([ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash })
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out "inputs.json") -Encoding utf8NoBOM

$result = [ordered]@{
    schema = 1; status = "INCOMPLETE"; offline = "FAIL"; checks = 0; failures = @();
    nativeUnityExecution = $false; harmonyExecution = $false;
    recompute = $null; cases = @(); uncovered = @();
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path };
    powerShell = $PSVersionTable.PSVersion.ToString()
}
try {
    $parserDir = Join-Path $project "tools/sync_audit/bin/Debug/net8.0"
    foreach ($name in @("Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp")) { Add-Type -Path (Join-Path $parserDir "$name.dll") }
    $roots = @{}
    foreach ($relative in $sources) {
        $text = [IO.File]::ReadAllText((Join-Path $project $relative))
        $roots[$relative] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    }
    function Append-Member([string]$file, [string]$name, [Text.StringBuilder]$generated) {
        $nodes = @($roots[$file].DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne "EtgMultiplayerPlugin") { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $file $name (found $($nodes.Count))" }
        $node = $nodes[0]
        $text = [IO.File]::ReadAllText((Join-Path $project $file))
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    $generated = [Text.StringBuilder]::new();
    # 夹具在 global namespace 提供 Vector2/Vector3/Time（抽取成员不依赖 Unity 程序集）。
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`n")
    $null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    foreach ($name in @("PlayerShotHeaderSize", "PlayerShotSourceOffset", "PlayerShotOwnerLease",
        "localPlayerShotOwner", "BuildPlayerShotHeader", "WritePlayerShotHeader", "IsCompletePlayerShotPacket")) {
        Append-Member (Resolve-EtgmRelative "EtgMultiplayerPlayerShotLease.cs") $name $generated
    }
    foreach ($name in @("PlayerShotRecordSize", "playerShotSequence")) {
        Append-Member (Resolve-EtgmRelative "EtgMultiplayerPlayerShots.cs") $name $generated
    }
    Append-Member (Resolve-EtgmRelative "EtgMultiplayerPlayerShotProduction.cs") "BuildPlayerShotProductionBatch" $generated
    foreach ($name in @("HandleProjectileSnapshot", "ProjectileHeaderSize", "ProjectileSourceOffset", "ProjectileRecordSize", "MaxProjectileSnapshotRecords",
        "birthGroupLedger", "preparedProjectiles", "HandleBirthGroupSeal", "birthGroupSealsReceived")) {
        Append-Member (Resolve-EtgmRelative "EtgMultiplayerProjectiles.cs") $name $generated
    }
    $null = $generated.Append("} }`n")
    [IO.File]::WriteAllText((Join-Path $Out "Product.cs"), $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $protocol = [IO.File]::ReadAllText((Resolve-EtgmSrc $project "EtgMultiplayerProtocol.cs"))
    $revision = [regex]::Match($protocol, "public const byte Revision = (\d+);").Groups[1].Value
    if (-not $revision) { throw "Protocol revision not found" }
    $fixtureText = [IO.File]::ReadAllText((Join-Path $project "etg-test-lab/offline/Infrastructure/$fixtureName"))
    [IO.File]::WriteAllText((Join-Path $Out "Fixture.cs"), $fixtureText.Replace("/* REVISION */135", $revision), [Text.UTF8Encoding]::new($false))
    $csc = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found" }
    $exe = Join-Path $Out "HybridSourceClockTests.exe"
    $framework = Join-Path $env:WINDIR "Microsoft.NET/Framework64/v4.0.30319"
    $compileArgs = @("-nologo", "-noconfig", "-utf8output", "-langversion:5", "-out:$exe",
        ("-r:" + (Join-Path $framework "System.dll")),
        ("-r:" + (Join-Path $framework "System.Core.dll")),
        (Join-Path $Out "Product.cs"), (Join-Path $Out "Fixture.cs"),
        (Resolve-EtgmSrc $project "EtgMultiplayerCompatShotShellWire.cs"),
        (Resolve-EtgmSrc $project "EtgMultiplayerProjectileWire.cs"),
        (Resolve-EtgmSrc $project "EtgMultiplayerAllocA1Pilot.cs"),
        (Resolve-EtgmSrc $project "EtgMultiplayerProjectileMotion.cs"),
        (Resolve-EtgmSrc $project "EtgMultiplayerBirthGroupPolicy.cs"))
    $compileLog = @(& $csc @compileArgs 2>&1 | ForEach-Object { "$_" })
    $compileLog | Set-Content -LiteralPath (Join-Path $Out "compile.log") -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
    $runLog = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $runLog | Set-Content -LiteralPath (Join-Path $Out "run.log") -Encoding utf8NoBOM
    $result.testExit = $testExit
    $result.checks = @($runLog | Where-Object { $_ -match "^(PASS|FAIL) " }).Count
    $result.failures = @($runLog | Where-Object { $_ -match "^FAIL " })
    # #246 round2 静态契约：产品 host 采样必须写入 sourceMillis；hybrid driver 必须带包级 source 与
    # teammate 的 PlayerShot.clock（不是 frame.clock）。这是测试规格，不是产品替代验证。
    $productText = [IO.File]::ReadAllText((Resolve-EtgmSrc $project "EtgMultiplayerProjectiles.cs"))
    $hybridText = [IO.File]::ReadAllText((Join-Path $project "etg-test-lab/offline/Gameplay/RealPlayProjectileMotionHybrid.cs"))
    $staticChecks = [Collections.Generic.List[string]]::new()
    $staticChecks.Add("product: RegisterHostProjectile stamps state.sourceMillis = captureMillis")
    if (-not $productText.Contains("state.sourceMillis = captureMillis;")) { $result.failures += "FAIL S1 product RegisterHostProjectile sourceMillis stamp missing" }
    $staticChecks.Add("product: BroadcastProjectileChunk stamps state.sourceMillis = sourceMillis")
    if (-not $productText.Contains("state.sourceMillis = sourceMillis;")) { $result.failures += "FAIL S2 product BroadcastProjectileChunk sourceMillis stamp missing" }
    $staticChecks.Add("driver: local player shot uses packet sourceMillis with observed=false")
    if (-not $hybridText.Contains("RecordHybridShot(HybridChannelLocal, shot, sourceMillis, false);")) { $result.failures += "FAIL S3 driver local sourceMillis plumbing missing" }
    $staticChecks.Add("driver: teammate observer reads PlayerShot.clock")
    if (-not $hybridText.Contains('object clock = observed ? HybridValue(shot, "clock") : null;')) { $result.failures += "FAIL S4 driver PlayerShot.clock plumbing missing" }
    $staticChecks.Add("driver: zero frame.sourceMillis falls back to packet sourceMillis")
    if (-not $hybridText.Contains("stateSourceMillis != 0u ? stateSourceMillis : sourceMillisOverride")) { $result.failures += "FAIL S5 driver sourceMillis fallback missing" }
    $result.checks += $staticChecks.Count
    $summary = @($runLog | Where-Object { $_ -match "^HYBRID-SOURCE-CLOCK checks=" })
    if ($summary.Count -ne 1) { throw "Test did not finish" }
    $result.summary = $summary[0]
    $statuses = @("F1", "F2", "F3", "F5", "F7", "B22", "B23", "B24", "B25");
    foreach ($id in $statuses) {
        $line = @($runLog | Where-Object { $_ -match ("^(PASS|FAIL) " + $id + "($| )") });
        $status = if ($line.Count -eq 1 -and $line[0].StartsWith("PASS")) { "PASS" } else { "FAIL" }
        $result.cases += [ordered]@{ id = $id; status = $status }
    }
    $result.uncovered = @("F4", "F6b", "F8", "F9", "F10", "F11", "F12", "F13", "F14", "F15", "F16", "F17", "B26", "B27") |
        ForEach-Object { [ordered]@{ id = $_; status = "UNCOVERED"; reason = "smoke window: needs full 0x30 handler/relay/clock fixture; not PASS evidence" } }
    $result.offline = if ($testExit -eq 0 -and $result.failures.Count -eq 0) { "PASS" } else { "FAIL" }
    $result.status = "COMPLETE"
    if ($Recompute) {
        $prior = Get-Content -LiteralPath (Join-Path $From "result.json") -Raw | ConvertFrom-Json
        $diffs = [Collections.Generic.List[string]]::new()
        if ($prior.offline -ne $result.offline) { $diffs.Add("offline") }
        foreach ($case in $result.cases) {
            $old = @($prior.cases | Where-Object { $_.id -eq $case.id });
            if ($old.Count -ne 1 -or $old[0].status -ne $case.status) { $diffs.Add("case:" + $case.id) }
        }
        foreach ($file in @("Product.cs", "Fixture.cs")) {
            $oldHash = (Get-FileHash -LiteralPath (Join-Path $From $file) -Algorithm SHA256).Hash
            $newHash = (Get-FileHash -LiteralPath (Join-Path $Out $file) -Algorithm SHA256).Hash
            if ($oldHash -ne $newHash) { $diffs.Add("bytes:" + $file) }
        }
        $result.recompute = [ordered]@{ from = $From; match = ($diffs.Count -eq 0); diffs = @($diffs) }
    }
} catch {
    $result.status = "ERROR"; $result.error = $_.Exception.Message; $result.offline = "FAIL"
    Write-Host ("HYBRID-SOURCE-CLOCK ERROR " + $_.Exception.Message)
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
Write-Host ("HYBRID-SOURCE-CLOCK " + $result.status + " offline=" + $result.offline + " checks=" + $result.checks + " out=" + $Out)
if ($result.status -ne "COMPLETE" -or $result.offline -ne "PASS") { exit 1 }
if ($Recompute -and -not $result.recompute.match) { exit 1 }
exit 0
