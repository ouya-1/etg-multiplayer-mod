#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')).TrimEnd('\')
if (-not $Out.StartsWith($build + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
function Assert-NoReparse([string]$Path) {
    $item = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $item) {
        if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($item.FullName)"
        }
        $item = $item.Parent
    }
}
Assert-NoReparse $Out
$null = New-Item -ItemType Directory -Path $Out
$explosion = Join-Path $project 'src/EtgMultiplayerEnemyExplosionVisuals.cs'
$trail = Join-Path $project 'src/EtgMultiplayerStatueTrail.cs'
$world = Join-Path $project 'src/EtgMultiplayerWorld.cs'
$playback = Join-Path $project 'src/EtgMultiplayerAuthoredAudioPlayback.cs'
$identity = Join-Path $project 'src/EtgMultiplayerIdentity.cs'
$fixture = Join-Path $PSScriptRoot 'TelegraphIdleTests.cs'
$fullSources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerAuthoredAudioDelivery.cs', 'EtgMultiplayerEnemyExplosionWire.cs',
    'EtgMultiplayerStatueTrailWire.cs', 'EtgMultiplayerTombstoneLedger.cs') |
    ForEach-Object { Join-Path $project "src/$_" }
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll') |
    ForEach-Object { Join-Path $framework $_ }
$parserRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $parserRoot $_ }
$paths = @($explosion, $trail, $world, $playback, $identity, $fixture, $PSCommandPath, $csc) +
    $fullSources + $references + $parsers
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';issue=25;expectedFailure=[bool]$ExpectFailure
    checks=0;failures=@();compilerExit=$null;testExit=$null;performance=@();calibration=@()
    powerShell=$PSVersionTable.PSVersion.ToString()
    boundary='Roslyn-extracted product members TickEnemyExplosionVisuals, DestroyExplosionView, TickStatueTrailClient, StatueTrailAssembler, IsEnemyTombstoned, DrainAuthoredAudioPlaybackCleanup, AuthoredAudioPlaybackEmitter and ProtocolRevision, compiled with the real pure-managed protocol, reliable-stream, authored-audio-delivery, explosion/trail wire and tombstone-ledger sources. Unity, Dungeonator, Wwise, the StatueTrail draw/destroy sink and the session/permission gates are CLR doubles; no Unity rendering, audio playback, transport, gameplay or native frame-time acceptance.'
}
$generatedPath = Join-Path $Out 'TelegraphIdleMembers.cs'
$exe = Join-Path $Out 'telegraph-idle.exe'
$spans = [Collections.Generic.List[object]]::new()
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $texts = @{}
    $roots = @{}
    foreach ($path in @($explosion, $trail, $world, $playback, $identity)) {
        $texts[$path] = [IO.File]::ReadAllText($path)
        $roots[$path] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($texts[$path]).GetRoot()
    }
    function Get-Member([string]$Path, [string]$Name) {
        $nodes = @($roots[$Path].DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
            }
            return $_.Identifier.ValueText -ceq $Name
        })
        if ($nodes.Count -ne 1) { throw "Expected exactly one member: $Path $Name" }
        return $nodes[0]
    }
    function Get-Source([string]$Path, [string]$Name, [Microsoft.CodeAnalysis.SyntaxNode]$Node) {
        $spans.Add([ordered]@{path=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length
            line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
        return $texts[$Path].Substring($Node.Span.Start, $Node.Span.Length)
    }
    $generated = [Text.StringBuilder]::new("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nusing Dungeonator;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $seen = [Collections.Generic.HashSet[string]]::new()
    $groups = @(
        @{path=$explosion; names=@('ExplosionSend','ExplosionView','explosionSends','explosionViews','explosionPulseAt','explosionDiagAt','explosionReceived','explosionRendered','explosionExpired','explosionResourceMissing','explosionSendOverflow','TickEnemyExplosionVisuals','DestroyExplosionView')}
        @{path=$trail; names=@('StatueTrailAssembler','statueTrailPending','statueTrailReplay','TickStatueTrailClient')}
        @{path=$world; names=@('IsEnemyTombstoned')}
        @{path=$playback; names=@('AuthoredAudioPlaybackEmitter','authoredAudioPlaybackCleanup','authoredAudioPlaybackBusy','authoredAudioPlaybackCleaning','authoredAudioPlaybackFailures','DrainAuthoredAudioPlaybackCleanup')}
        @{path=$identity; names=@('ProtocolRevision')}
    )
    foreach ($group in $groups) {
        foreach ($name in $group.names) {
            $node = Get-Member $group.path $name
            if (-not $seen.Add("$($group.path)|$($node.Span.Start)")) { continue }
            $null = $generated.Append((Get-Source $group.path $name $node)).Append("`n")
        }
    }
    $null = $generated.Append("} }`n")
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $referenceArgs = @($references | ForEach-Object { "/r:$_" })
    & $csc /nologo /noconfig /nostdlib+ /utf8output /preferreduilang:en-US /warn:0 /langversion:5 /optimize+ "/out:$exe" `
        @referenceArgs $generatedPath $fixture @fullSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Telegraph idle fixture compilation failed.' }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.checks = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.performance = @($lines | Where-Object { $_ -match '^PERF ' })
    $result.calibration = @($lines | Where-Object { $_ -match '^CALIB ' })
    $result.summary = @($lines | Where-Object { $_ -match '^TELEGRAPH_IDLE ' })
    foreach ($input in $inputs) {
        if ((Get-Item -LiteralPath $input.path).Length -ne $input.bytes -or
            (Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    $allocationCases = @(
        'explosion-empty-client-tick-allocates-nothing',
        'explosion-empty-host-tick-allocates-nothing',
        'statue-trail-empty-pending-and-replay-allocates-nothing',
        'audio-cleanup-empty-drain-allocates-nothing',
        'inbox-empty-peek-null-and-allocates-nothing'
    )
    $unexpectedFailures = @($result.failures | Where-Object {
        $_ -notmatch '^FAIL ([^:]+): (?:Empty|Replay-only) .+ allocated [1-9][0-9]* bytes over 5000 calls\.$' -or
            $Matches[1] -cnotin $allocationCases
    })
    if ($result.checks -ne 17 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        (($result.failures.Count -gt 0) -ne [bool]$ExpectFailure) -or
        ($ExpectFailure -and $unexpectedFailures.Count)) { throw 'Unexpected telegraph idle fixture outcome.' }
    $result.status = if ($result.testExit -eq 0) { 'PASS_OFFLINE' } else { 'FAIL_PRODUCT_PATH' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $cleanup = [ordered]@{status='NOT_ATTEMPTED';beforeBytes=0L;afterBytes=0L;removed=@()}
    try {
        Assert-NoReparse $Out
        $cleanup.beforeBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'Telegraph idle output is still in use.' }
        foreach ($path in @($generatedPath, $exe)) {
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ine $Out -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Unsafe generated output.'
            }
            $row = [ordered]@{path=$path;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
            Remove-Item -LiteralPath $path -ErrorAction Stop
            if (Test-Path -LiteralPath $path) { throw 'Generated output still exists after deletion.' }
            $cleanup.removed += $row
        }
        $cleanup.status = 'CLEANED'
    }
    catch { $cleanup.status='BLOCKED'; $cleanup.error=$_.Exception.Message }
    $cleanup.afterBytes = [long]((Get-ChildItem -LiteralPath $Out -File | Measure-Object Length -Sum).Sum)
    $cleanup.retained = 'Input identities, extraction spans, bounded compile/test logs and the calibration lines; byte totals exclude this result receipt.'
    $result.cleanup = $cleanup
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 7
}
