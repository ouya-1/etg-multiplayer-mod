param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$OutputDirectory
)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke pwsh -NoProfile.' }
$sourceRoot=(Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled=(Resolve-Path -LiteralPath $DecompiledRoot).Path
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output=if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-service-identity-'+[guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-service-identity-',[StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_EXCLUSIVE_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($cursor=[IO.Path]::GetFullPath($Path); $cursor; $cursor=[IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "REPARSE_PATH: $cursor" }
    }
}
Assert-NoReparse $output
$scratch=Join-Path $output 'scratch'
$processes=[Collections.Generic.List[Diagnostics.Process]]::new()
$sourceText=@{}
$members=[ordered]@{
    'EtgMultiplayerNpcTradeAdmission.cs'=@('private Guid NpcServiceIdentity(','private Component ResolveNpcService(')
    'EtgMultiplayerNpcTradeNetwork.cs'=@('private bool NpcRemoteInReach(','private bool ValidateNpcReservationNative(','private static float NpcServiceDistance(')
    'EtgMultiplayerIdentity.cs'=@('internal static Guid DeriveGuid(')
}
$report=[ordered]@{
    status='NOT_RUN';sourceDirectory=$sourceRoot;decompiledRoot=$decompiled;outputDirectory=$output
    compileExit=$null;testExit=$null;runnerExit=1;compilerErrors=$null;compilerWarnings=$null;checks=$null;failures=$null;errors=$null
    cases=@();sourceMembers=$members;childProcesses=[Collections.Generic.List[object]]::new();cleanup='NOT_RUN';error=$null
    nativeUnityExecution=$false;sharedProtocolExecuted=$false;fixtureGeometry=$true;fixtureEquipmentCodec=$true
    semanticReferences=@((Join-Path $sourceRoot 'EtgMultiplayerVitals.cs'),(Join-Path $decompiled 'GameActor.cs'),(Join-Path $decompiled 'PlayerController.cs'))
    boundaries=@('Actual service identity, service lookup, reservation, distance and DeriveGuid methods execute.'
        'Unity geometry, player state and equipment codec are fixtures. Semantic reference files are read-only references, not compiled native methods.')
}
function Member([string]$Name,[string]$Signature) {
    $text=$sourceText[$Name]
    $start=$text.IndexOf($Signature,[StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($Signature,$start+1,[StringComparison]::Ordinal) -ge 0) { throw "MEMBER_NOT_UNIQUE: $Name $Signature" }
    $brace=$text.IndexOf('{',$start);$depth=1
    for ($finish=$brace+1; $finish -lt $text.Length -and $depth -gt 0; $finish++) {
        if ($text[$finish] -eq '{') { $depth++ }; if ($text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "UNBALANCED_MEMBER: $Name $Signature" }
    return '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'+$text.Substring($start,$finish-$start)
}
function Invoke-Child([string]$Executable,[string[]]$Arguments,[string]$Name) {
    $launch=@{FilePath=$Executable;WorkingDirectory=$scratch;WindowStyle='Hidden';PassThru=$true
        RedirectStandardOutput=(Join-Path $output "$Name.log");RedirectStandardError=(Join-Path $output "$Name.err.log")}
    if ($Arguments.Count) { $launch.ArgumentList=$Arguments }
    $process=Start-Process @launch
    $processes.Add($process)
    $exited=$process.WaitForExit(60000)
    if (-not $exited) { $process.Kill();$process.WaitForExit() }
    $report.childProcesses.Add([pscustomobject]@{name=$Name;pid=$process.Id;exitCode=$process.ExitCode;exited=$process.HasExited;timeout=-not $exited})
    if (-not $exited) { throw "CHILD_TIMEOUT: $Name" }
    return $process.ExitCode
}
Write-Output "NPC_TRANSACTION_IDENTITY_OUTPUT=$output"
$null=New-Item -ItemType Directory -Path $output
$owner=(Get-Acl -LiteralPath $output).Owner
try {
    $null=New-Item -ItemType Directory -Path $scratch
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "COMPILER_MISSING: $compiler" }
    foreach ($path in $report.semanticReferences) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "SEMANTIC_REFERENCE_MISSING: $path" }
    }
    foreach ($name in $members.Keys) { $sourceText[$name]=[IO.File]::ReadAllText((Join-Path $sourceRoot $name)) }
    $adapter='using System;using System.Text;using System.Globalization;using UnityEngine;using Dungeonator;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {'
    foreach ($name in $members.Keys) { foreach ($signature in $members[$name]) { $adapter+=Member $name $signature } }
    $adapter+='}}'
    $adapterPath=Join-Path $scratch 'production-members.cs'
    [IO.File]::WriteAllText($adapterPath,$adapter,[Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $sourceRoot 'NpcTradeLedger.cs') -Destination $scratch
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NpcTransactionServiceIdentityTests.cs') -Destination $scratch
    $exe=Join-Path $scratch 'identity.exe'
    $arguments=@('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize+',
        '/r:System.dll','/r:System.Core.dll',('/out:"{0}"' -f $exe),('"{0}"' -f $adapterPath),
        ('"{0}"' -f (Join-Path $scratch 'NpcTradeLedger.cs')),('"{0}"' -f (Join-Path $scratch 'NpcTransactionServiceIdentityTests.cs')))
    $report.compileExit=Invoke-Child $compiler $arguments 'compile'
    $compileLog=[IO.File]::ReadAllText((Join-Path $output 'compile.log'))+[IO.File]::ReadAllText((Join-Path $output 'compile.err.log'))
    $report.compilerErrors=[regex]::Matches($compileLog,'error CS\d+:').Count
    $report.compilerWarnings=[regex]::Matches($compileLog,'warning CS\d+:').Count
    if ($report.compileExit -ne 0) { throw 'FIXTURE_COMPILE_FAILED (not behavioral red)' }
    $report.testExit=Invoke-Child $exe @() 'run'
    $log=[IO.File]::ReadAllText((Join-Path $output 'run.log'))
    $errorLog=[IO.File]::ReadAllText((Join-Path $output 'run.err.log'))
    $summary=[regex]::Match($log,'(?m)^NPC_TRANSACTION_IDENTITY checks=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false fixtureGeometry=true\r?$')
    if (-not $summary.Success) { throw 'SUMMARY_MISSING' }
    $report.checks=[int]$summary.Groups[1].Value;$report.failures=[int]$summary.Groups[2].Value;$report.errors=[int]$summary.Groups[3].Value
    $report.cases=@([regex]::Matches(($log+"`n"+$errorLog),'(?m)^(PASS|FAIL|ERROR) case=([^ ]+) checks=(\d+)') | ForEach-Object {
        [pscustomobject]@{name=$_.Groups[2].Value;status=$_.Groups[1].Value;checks=[int]$_.Groups[3].Value}
    })
    if ($report.errors -ne 0 -or $report.testExit -notin @(0,1) -or
        (($report.testExit -eq 0) -ne ($report.failures -eq 0)) -or $report.cases.Count -ne 5) { throw 'FIXTURE_ERROR' }
    $report.status=if ($report.testExit -eq 0 -and $report.checks -gt 0) { 'PASS' } else { 'FAIL' }
} catch {
    $report.status='ERROR';$report.error=$_.Exception.Message
    Write-Output "NPC_TRANSACTION_IDENTITY_ERROR=$($report.error)"
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot -or
            [IO.Path]::GetFullPath($scratch) -ine (Join-Path $output 'scratch')) { throw 'CLEANUP_OUTSIDE_OUTPUT' }
        Assert-NoReparse $scratch
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $consumers=@(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        if (Test-Path -LiteralPath $scratch) {
            foreach ($item in @((Get-Item -LiteralPath $scratch)) + @(Get-ChildItem -LiteralPath $scratch -Recurse -Force)) {
                Assert-NoReparse $item.FullName
                if (-not $item.FullName.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
                if ((Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
            Remove-Item -LiteralPath $scratch -Recurse -Force
        }
        $report.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup='BLOCKED';$report.cleanupError=$_.Exception.Message }
    $report.runnerExit=if ($report.status -eq 'PASS' -and $report.cleanup -eq 'SCRATCH_REMOVED_LOGS_RETAINED') { 0 } else { 1 }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TRANSACTION_IDENTITY_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup) exit=$($report.runnerExit)"
}
exit $report.runnerExit
