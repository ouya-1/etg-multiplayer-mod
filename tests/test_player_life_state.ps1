#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$Out,
    [string]$Revision = '',
    [string]$ParserDirectory = $PSHOME,
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child.'
}
if ($ExpectRegression -and -not $Revision) { throw 'Expected regression requires an actual Git revision.' }
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$trees = @{}
$result = [ordered]@{
    issue = 1214; status = 'INCOMPLETE'; sourceRoot = $SourceRoot; revision = $Revision
    outputDirectory = $Out; sourceHead = $null; compileSuccess = $false; testExit = $null
    cases = 0; assertions = 0; failures = @(); errors = @(); native = $false; window = 'NOT_USED'
    boundary = 'Complete product methods extracted with Roslyn: explicit leave, timeout maintenance, connection/roster removal, slot reservation/identity, life phase and packet writer/receiver, rescue admission/cancellation/tick/commit. All source members come from the selected revision; no algorithm replacement. Unity time/positions, game object cleanup, lobby hooks, transport sink, stats storage, chest mode and local resurrection are fixture endpoints. No live transport, native revival, rendering or full plugin compilation.'
    commands = @()
}
$failed = $false
function SourceTree([string]$File) {
    if (-not $trees.ContainsKey($File)) {
        if ($Revision) {
            $lines = & git -C $SourceRoot show ($Revision + ':' + $File)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision/$File" }
            $text = $lines -join "`n"
        } else { $text = [IO.File]::ReadAllText((Join-Path $SourceRoot $File)) }
        $trees[$File] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    }
    return $trees[$File]
}
function Extract([string]$File, [string]$Class, [string]$Name) {
    $root = SourceTree $File
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($Class -and $_.Parent.Identifier.ValueText -cne $Class) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one $Class.$Name in $File" }
    $spans.Add([ordered]@{file=$File; member=$Name; line=$nodes[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $nodes[0].ToString()
}
try {
    $result.sourceHead = & git -C $SourceRoot rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source HEAD.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer {')
    $pieces.Add('internal static class EnvelopeCodec {' + (Extract 'src/EtgMultiplayerProtocol.cs' 'EnvelopeCodec' 'ReadGuid') + '}')
    $pieces.Add((Extract 'src/EtgMultiplayerHeroSacrifice.cs' '' 'CoopRevivalKind'))
    $pieces.Add('public partial class EtgMultiplayerPlugin {')
    $members = [ordered]@{
        'src/EtgMultiplayerSession.cs' = @('PeerTimeout', 'peerSeatsReleased', 'ReleaseDepartedSeat', 'RemoveRemotePlayer',
            'DropConnection', 'HandlePeerLeaveRequest', 'TickPeerMaintenance')
        'src/EtgMultiplayerLifecycle.cs' = @('MsgCoopLife', 'CoopLifeRecordSize', 'RescueDuration', 'RescueRadius', 'RescuePulseTimeout',
            'LifePhaseAlive', 'LifePhaseDowned', 'LifePhaseReviving', 'LifePhaseCancelled', 'LifePhaseReviveCommitted', 'LifePhaseRecovering',
            'LifeReasonNone', 'LifeReasonLethal', 'LifeReasonProgress', 'LifeReasonRescuerMoved', 'LifeReasonRescuerDamaged',
            'LifeReasonRescuerLost', 'LifeReasonCommitted', 'LifeReasonRecovered', 'LifeReasonFloorLoad',
            'LifeProfileNone', 'LifeProfileDowned', 'LifeProfileReviving', 'LifeProfileRecovering',
            'CoopLife', 'RescueChannel', 'coopLives', 'rescueChannels', 'rescueSequences', 'coopLifeRevision',
            'receivedCoopLifeRevision', 'hasCoopLifeRevision', 'localRescueTarget', 'coopLifeSendTimer', 'coopLifeStaleSlots',
            'GetCoopLife', 'SetLifePhase', 'LifeIsDown', 'CoopSlotConnected', 'TryCoopPosition', 'TryCoopAnchor', 'IsCoopDown',
            'RescueInRange', 'AcceptRescuePulse', 'CancelRescueChannel', 'TickHostRescues', 'CommitCoopRevival',
            'BuildCoopLifePacket', 'BroadcastCoopLife', 'HandleCoopLife')
        'src/EtgMultiplayerIdentity.cs' = @('ParticipantForSlot', 'ParticipantSlotReserved', 'ReadParticipantId')
        'src/EtgMultiplayerMod.cs' = @('NextFreeSlot', 'Magic', 'MaxPeers')
        'src/EtgMultiplayerCombat.cs' = @('IsFinite')
    }
    foreach ($file in $members.Keys) {
        foreach ($name in $members[$file]) { $pieces.Add((Extract $file 'EtgMultiplayerPlugin' $name)) }
    }
    $pieces.Add('} }')
    $generated = Join-Path $Out 'PlayerLifeProduct.cs'
    $owned.Add($generated)
    [IO.File]::WriteAllText($generated, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $sources = @($generated, (Join-Path $PSScriptRoot 'PlayerLifeStateTests.cs'))
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $syntaxTrees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) {
        $syntaxTrees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($path), $null, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PlayerLifeStateTests', $syntaxTrees.ToArray(), $references.ToArray(), $options)
    $exe = Join-Path $Out 'PlayerLifeStateTests.exe'
    $owned.Add($exe)
    $result.commands += [ordered]@{program='Roslyn.Emit'; sources=$sources; references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a product regression.' }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    $result.commands += [ordered]@{program=$exe; timeoutSeconds=30}
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    try {
        if (-not $process.WaitForExit(30000)) {
            $process.Kill($true)
            $process.WaitForExit(5000) | Out-Null
            throw 'Fixture timed out; not a product regression.'
        }
        $result.testExit = $process.ExitCode
    } finally {
        [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult())
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $lines | Write-Output
    $summary = @($lines | Where-Object { $_ -match '^PLAYER_LIFE ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^PLAYER_LIFE cases=(\d+) assertions=(\d+) failures=(\d+) errors=(\d+) native=false$') {
        throw 'Missing complete fixture summary.'
    }
    $result.cases = [int]$Matches[1]; $result.assertions = [int]$Matches[2]
    $failureCount = [int]$Matches[3]; $errorCount = [int]$Matches[4]
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($lines | Where-Object { $_ -match '^ERROR ' })
    if ($result.cases -ne 13 -or @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' }).Count -ne 13 -or
        $failureCount -ne $result.failures.Count -or $errorCount -ne $result.errors.Count -or $errorCount -ne 0) {
        throw 'Incomplete cases or fixture errors; not a product regression.'
    }
    if ($ExpectRegression) {
        $expected = @(
            'FAIL reuse-same-direct | reused slot must accept new life above old watermark',
            'FAIL reuse-other-direct | reused slot must accept new life above old watermark',
            'FAIL reuse-same-empty-snapshot | reused slot must accept new life above old watermark',
            'FAIL reuse-other-empty-snapshot | reused slot must accept new life above old watermark',
            'FAIL repeated-release | empty slot publishes cleared life with next revision',
            'FAIL switch-target | switch must publish cancelled old target'
        )
        if ($result.testExit -ne 1 -or @(Compare-Object $expected $result.failures).Count -ne 0) {
            throw 'Old revision did not produce the six expected behavioral failures.'
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $failureCount -ne 0) { throw 'Player life regression failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    }
} catch {
    $failed = $true
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $result.cleanup = 'NOT_ATTEMPTED'
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escapes TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
            throw 'Output ownership changed.'
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidate = $_
            $usesOutput = $candidate.ExecutablePath -and $candidate.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidate.CommandLine) {
                foreach ($path in $owned) {
                    if ($candidate.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $usesOutput = $true; break }
                }
            }
            $candidate.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Active consumer still references generated output.' }
        foreach ($path in $owned) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Cleanup escapes owned output.' }
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
                throw 'Generated file ownership/type changed.'
            }
        }
        foreach ($path in $owned) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path } }
        $result.cleanup = 'REMOVED_GENERATED_SOURCE_EXE; RETAINED_COMPILE_TEST_LOGS_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    Write-Output "Result: $Out\result.json; $($result.status); $($result.cleanup)"
}
if ($failed) { throw 'Player life run/cleanup incomplete; inspect result and retained logs.' }
