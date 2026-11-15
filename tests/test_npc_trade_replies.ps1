param(
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'C# 5 compiler is required.' }
$revision = ''
if ($SourceRevision) {
    $revision = & git -C $project rev-parse --verify ($SourceRevision + '^{commit}')
    if ($LASTEXITCODE -ne 0) { throw "Unknown source revision: $SourceRevision" }
    $revision = [string]$revision
}

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            $item = Get-Item -LiteralPath $cursor -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse path: $cursor" }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Source-Text([string]$RelativePath) {
    if (-not $revision) { return Get-Content -LiteralPath (Join-Path $project $RelativePath) -Raw }
    $text = & git -C $project show ('{0}:{1}' -f $revision, $RelativePath)
    if ($LASTEXITCODE -ne 0) { throw "Missing source in revision: $RelativePath" }
    return $text -join "`n"
}
function Source-Member([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Source member must be unique: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($finish = $brace + 1; $finish -lt $Text.Length -and $depth -gt 0; $finish++) {
        if ($Text[$finish] -eq '{') { $depth++ }
        if ($Text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced source member: $Signature" }
    return $Text.Substring($start, $finish - $start)
}

$outputBase = [IO.Path]::GetFullPath($env:TEMP)
Assert-NoReparse $outputBase
$output = Join-Path $outputBase ('npc-trade-replies-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$scratch = Join-Path $output 'scratch'
$null = New-Item -ItemType Directory -Path $scratch
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$result = [ordered]@{
    issue = 1003
    sourceRevision = $(if ($revision) { $revision } else { 'working-tree' })
    sourceDirectory = $project
    status = 'NOT_RUN'
    compileExit = $null
    testExit = $null
    cleanup = 'NOT_RUN'
    outputDirectory = $output
    nativeUnity = $false
    realTransport = $false
    boundaries = @(
        'Actual HandleNpcTradeReply, SameNpcRequestPayments, MergeNpcTradeLocalEvidence, SetNpcTradeAdmission and CancelNpcTradeAction execute.'
        'Actual NpcTradeLedger and NpcTradeWire sources execute, including existing identity and successor refusal and fragment reassembly.'
        'Actual PersistLocalNpcTrades, CaptureLocalNpcTrades and PersistClientRecovery execute. The existing final write elision is retained.'
        'CaptureClientJournal and EncodeClientJournal are counted fixtures, not native inventory/contribution capture or the complete recovery codec.'
        'WriteRecoveryFile is a private-file fixture with injected IOException; it does not exercise production file framing or atomic replacement.'
        'Unity objects, readiness and participant lookup are fixtures. No Steam transport, native debit, gameplay or installed recovery data is used.'
        'SourceRevision selects real product sources; the same current test fixture runs before and after. Baseline failure is not inverted to success.'
    )
}
Write-Output ("NPC_TRADE_REPLIES_OUTPUT={0} source={1}" -f $output, $result.sourceRevision)
$failure = $null
try {
    $sources = @{}
    foreach ($name in @('NpcTradeLedger.cs', 'NpcTradeWire.cs', 'EtgMultiplayerNpcTradeNetwork.cs',
        'EtgMultiplayerNpcTradeStorage.cs', 'EtgMultiplayerNpcTradeAdmission.cs', 'EtgMultiplayerReconnect.cs')) {
        $sources[$name] = Source-Text ('src/' + $name)
    }
    foreach ($name in @('NpcTradeLedger.cs', 'NpcTradeWire.cs')) {
        Set-Content -LiteralPath (Join-Path $scratch $name) -Value $sources[$name] -Encoding utf8NoBOM
    }
    $members = [ordered]@{
        'EtgMultiplayerNpcTradeNetwork.cs' = @('private static bool SameNpcRequestPayments(', 'private void HandleNpcTradeReply(')
        'EtgMultiplayerNpcTradeStorage.cs' = @(
            'private Guid NpcAuthorityBranch(', 'private bool NpcTradeStorageReady(', 'private void AssertNpcTradeInventoryCapture(',
            'private byte[] CaptureLocalNpcTrades(', 'private static void MergeNpcTradeLocalEvidence(', 'private bool PersistLocalNpcTrades('
        )
        'EtgMultiplayerNpcTradeAdmission.cs' = @(
            'private sealed class NpcTradeAction', 'private void SetNpcTradeAdmission(', 'private void CancelNpcTradeAction('
        )
        'EtgMultiplayerReconnect.cs' = @('private bool PersistClientRecovery(')
    }
    $adapter = [Text.StringBuilder]::new()
    $null = $adapter.AppendLine('using System;using System.Collections.Generic;using System.IO;using UnityEngine;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {')
    $storage = $sources['EtgMultiplayerNpcTradeStorage.cs']
    $start = $storage.IndexOf('private List<NpcTrade> npcTrades', [StringComparison]::Ordinal)
    $end = $storage.IndexOf('private static void ValidateNpcTradeEquipment(', [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { throw 'Storage fields not found.' }
    $null = $adapter.AppendLine($storage.Substring($start, $end - $start))
    foreach ($name in $members.Keys) {
        foreach ($signature in $members[$name]) {
            $null = $adapter.AppendLine((Source-Member $sources[$name] $signature))
        }
    }
    $null = $adapter.AppendLine('}}')
    $result.sourceMembers = $members
    $adapterPath = Join-Path $scratch 'ProductionMethods.cs'
    Set-Content -LiteralPath $adapterPath -Value $adapter.ToString() -Encoding utf8NoBOM
    $fixturePath = Join-Path $scratch 'NpcTradeReplyTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcTradeReplyTests.cs') -Destination $fixturePath
    $executable = Join-Path $scratch 'NpcTradeReplyTests.exe'
    $compileArguments = @('/nologo', '/langversion:5', '/target:exe', '/optimize+', ('/out:"{0}"' -f $executable),
        ('"{0}"' -f (Join-Path $scratch 'NpcTradeLedger.cs')),
        ('"{0}"' -f (Join-Path $scratch 'NpcTradeWire.cs')),
        ('"{0}"' -f $adapterPath), ('"{0}"' -f $fixturePath))
    $compile = Start-Process -FilePath $compiler -ArgumentList $compileArguments -WorkingDirectory $scratch -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $result.status = 'COMPILE_FAILED'
        throw "NPC reply fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -ArgumentList ('"{0}"' -f (Join-Path $scratch 'fixtures')) `
        -WorkingDirectory $scratch -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $result.testExit = $test.ExitCode
    $result.status = if ($test.ExitCode -eq 0) { 'PASSED' } else { 'FAILED' }
    Get-Content -LiteralPath (Join-Path $output 'run.log')
} catch {
    $failure = $_
    if ($result.status -eq 'NOT_RUN') { $result.status = 'ERROR' }
    $result.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still running: $($process.Id)" }
        }
        $resolvedScratch = [IO.Path]::GetFullPath($scratch)
        $resolvedOutput = [IO.Path]::GetFullPath($output)
        $outputInsideTemp = $resolvedOutput.StartsWith(
            $outputBase.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar,
            [StringComparison]::OrdinalIgnoreCase)
        $scratchInsideOutput = $resolvedScratch.StartsWith(
            $resolvedOutput + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
        if (-not $outputInsideTemp -or -not $scratchInsideOutput) {
            throw "Cleanup target is outside this run: $resolvedScratch"
        }
        Assert-NoReparse $resolvedScratch
        foreach ($item in Get-ChildItem -LiteralPath $resolvedScratch -Recurse -Force) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse descendant: $($item.FullName)" }
        }
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output ("NPC_TRADE_REPLIES_RESULT={0} status={1} cleanup={2}" -f (Join-Path $output 'result.json'), $result.status, $result.cleanup)
}
if ($null -ne $failure) { throw $failure }
if ($result.testExit -ne 0) { exit 1 }
