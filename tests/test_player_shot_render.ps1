#requires -Version 7.0
param([switch]$BaselineOnly, [string]$Out)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $project ('build/player-shot-render-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (-not $run.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh build child.' }
$ancestor = Get-Item -LiteralPath (Split-Path $run -Parent)
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$sourcePath = Join-Path $project 'src/EtgMultiplayerPlayerShots.cs'
$fullSources = @('src/EtgMultiplayerPlayerShotLease.cs', 'src/EtgMultiplayerProjectileMotion.cs',
    'src/EtgMultiplayerProjectileWire.cs', 'src/EtgMultiplayerAllocA1Pilot.cs',
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs',
    'tests/PlayerShotLegacyLeaseFixture.cs', 'tests/PlayerShotRenderTests.cs') |
    ForEach-Object { Join-Path $project $_ }
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $project "tools/sync_audit/bin/Debug/net8.0/$_" }
$inputs = @(@($sourcePath, $PSCommandPath, $csc) + $fullSources + $parsers | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8NoBOM
$generated = [Collections.Generic.List[string]]::new()
$cases = [Collections.Generic.List[object]]::new()
$result = [ordered]@{status='INCOMPLETE';passed=$false;nativeUnityExecution=$false
    powerShell=$PSVersionTable.PSVersion.ToString();cases=$cases;mutations=0;wiringChecks=0}

function Invoke-Case([string]$Name, [string]$Text, [string]$Expected='') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    $generated.Add($cs)
    $generated.Add($exe)
    [IO.File]::WriteAllText($cs, $Text, [Text.UTF8Encoding]::new($false))
    $row = [ordered]@{name=$Name;compilerExit=$null;testExit=$null;checks=0;failures=@()
        expectedFailure=$Expected;sourceSha256=(Get-FileHash -LiteralPath $cs).Hash}
    $cases.Add($row)
    & $csc /nologo /utf8output /warn:0 /langversion:5 "/out:$exe" $cs @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name.compile.log") -Encoding utf8NoBOM
    $row.compilerExit = $LASTEXITCODE
    if ($row.compilerExit -ne 0) { throw "Compilation failed $Name" }
    $row.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    $log = @(& $exe 2>&1)
    $row.testExit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8NoBOM
    $row.checks = @($log | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $row.failures = @($log | Where-Object { $_ -match '^FAIL ' })
    $row.summary = @($log | Where-Object { $_ -match '^PLAYER-SHOT-RENDER checks=' })
    if ($row.summary.Count -ne 1 -or $row.checks -eq 0) { throw "Incomplete test $Name" }
    if ($Expected) {
        if ($row.testExit -ne 1 -or $row.failures -notcontains "FAIL $Expected") { throw "Mutation not caught $Name" }
        $result.mutations++
        Write-Host "MUTATION REJECTED $Name"
    } else {
        Write-Host ($log -join "`n")
        if ($row.testExit -ne 0 -or $row.failures.Count -ne 0) { throw 'Render baseline failed' }
    }
}

try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $source = [IO.File]::ReadAllText($sourcePath)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $members = @{}
    $spans = [Collections.Generic.List[object]]::new()
    $names = @('TickTeammateShots', 'TickTeammateShot', 'DestroyTeammateShot',
        'scratchTeammateShotSnapshot', 'scratchTeammateShotColliders', 'teammateShotScratchInUse',
        'TickPlayerShots', 'ClearPlayerShotState')
    foreach ($name in $names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -contains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $name" }
        $node = $nodes[0]
        $members[$name] = $source.Substring($node.Span.Start, $node.Span.Length)
        $spans.Add([ordered]@{member=$name;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'spans.json') -Encoding utf8NoBOM
    $baseline = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        (($names[0..5] | ForEach-Object { $members[$_] }) -join "`n") + "`n} }"
    Invoke-Case baseline $baseline
    if (-not $BaselineOnly) {
        $mutations = @(
            @('always-allocate','bool ownsScratch = !teammateShotScratchInUse;','bool ownsScratch = false;','warmed rendering has no managed container allocations'),
            @('nested-shares','bool ownsScratch = !teammateShotScratchInUse;','bool ownsScratch = true;','nested render retains outer snapshot'),
            @('retain-snapshot','snapshot.Clear();','','colliders disabled and scratch released'),
            @('retain-colliders','colliders.Clear();','','colliders disabled and scratch released'),
            @('retain-lease','if (ownsScratch) teammateShotScratchInUse = false;','','colliders disabled and scratch released'),
            @('nested-releases-lease','if (ownsScratch) teammateShotScratchInUse = false;','teammateShotScratchInUse = false;','nested exception cannot release outer scratch lease'),
            @('skip-colliders','sprite.GetComponents<Collider>(colliders);','','new SetSprite collider disabled in same pass'),
            @('ttl-shortened','> 0.75f','>= 0.75f','ttl boundary remains inclusive'),
            @('history-undelayed','shot.clock.Advance(Time.unscaledTime - ProjectileMotionHistory.Delay, BraveTime.DeltaTime)','shot.clock.Advance(Time.unscaledTime, BraveTime.DeltaTime)','render uses delayed authoritative position history'),
            @('missing-repeated','if (!shot.countedMissing)','if (true)','missing prefab logged once without retained references')
        )
        foreach ($m in $mutations) {
            if (-not $baseline.Contains($m[1]) -or $m[1] -ceq $m[2]) { throw "Mutation target missing $($m[0])" }
            Invoke-Case $m[0] $baseline.Replace($m[1], $m[2]) $m[3]
        }
    }
    $tick = $members['TickPlayerShots']
    if (-not $tick.Contains('TickTeammateShots(dt);') -or
        -not $tick.Contains('if (gameOverRequested || settlementFinalized) return;') -or
        -not $tick.Contains('if (!sessionStarted || !CanCreateEnemyDummies()) return;')) { throw 'Render gating changed' }
    if ($members['ClearPlayerShotState'] -match 'scratchTeammateShot|teammateShotScratchInUse') {
        throw 'Session cleanup must not invalidate an active render lease'
    }
    $result.wiringChecks = 1
    $result.passed = $true
    $result.status = 'PASS_OFFLINE'
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
}
finally {
    $result.inputChanges = @($inputs | Where-Object {
        -not (Test-Path -LiteralPath $_.path) -or (Get-FileHash -LiteralPath $_.path).Hash -cne $_.sha256
    })
    if ($result.inputChanges.Count) { $result.passed=$false; $result.status='INPUT_CHANGED' }
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
    $before = [long]((Get-ChildItem -LiteralPath $run -File | Measure-Object Length -Sum).Sum)
    $removed = [Collections.Generic.List[object]]::new()
    $cleanupError = $null
    try {
        $ancestor = Get-Item -LiteralPath $run
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        $live = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
        if ($live.Count) { throw 'Generated test process is still active.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                $file.DirectoryName -ine $run) { throw 'Generated cleanup target changed.' }
            $row = [ordered]@{path=$path;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
            Remove-Item -LiteralPath $path -Force -ErrorAction Stop
            $removed.Add($row)
        }
    } catch { $cleanupError=$_.Exception.Message }
    $after = [long]((Get-ChildItem -LiteralPath $run -File | Measure-Object Length -Sum).Sum)
    [ordered]@{status=$(if ($cleanupError) {'BLOCKED'} else {'CLEANED'});beforeBytes=$before;afterBytes=$after
        deletedBytes=$before-$after;deletedFiles=$removed.Count;removed=$removed;error=$cleanupError
        purpose='Only this invocation generated extracted source/executables; retain input identities, spans, results and bounded logs.'
        localTouched=$false} | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $run 'cleanup-result.json') -Encoding utf8NoBOM
}
Write-Host "PLAYER-SHOT-RENDER $run (offline; no Unity FPS/network/GC-stall evidence)"
if (-not $result.passed -or $cleanupError) { exit 1 }
