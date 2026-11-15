param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile is required.' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = Join-Path $tempRoot ('etgm-npc-beetle-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $output 'scratch'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
function Assert-NoReparse([string]$Path) {
    for ($cursor = [IO.Path]::GetFullPath($Path); $cursor; $cursor = [IO.Path]::GetDirectoryName($cursor)) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse path: $cursor"
        }
    }
}
function Read-Product([string]$Path) {
    if ($SourceRevision) {
        $lines = & git -C $source show ($SourceRevision + ':' + $Path)
        if ($LASTEXITCODE -ne 0) { throw "Source unavailable: $Path" }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $source $Path))
}
function Invoke-Owned([string]$Name, [string]$Executable, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($Executable)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WorkingDirectory = $scratch
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    $null = $process.Start()
    $processes.Add($process)
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    $waits = 0
    while (-not $process.WaitForExit(1000)) {
        if (++$waits % 15 -eq 0) { Write-Host "NPC_BEETLE_WAIT stage=$Name seconds=$waits pid=$($process.Id)" }
    }
    [IO.File]::WriteAllText((Join-Path $output ($Name + '.log')), $stdout.GetAwaiter().GetResult())
    [IO.File]::WriteAllText((Join-Path $output ($Name + '.err.log')), $stderr.GetAwaiter().GetResult())
    return $process.ExitCode
}
Assert-NoReparse $output
$null = New-Item -ItemType Directory -Path $scratch
$owner = (Get-Acl -LiteralPath $output).Owner
$report = [ordered]@{
    status = 'NOT_RUN'; sourceDirectory = $source
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { (& git -C $source rev-parse HEAD) })
    worktreeInput = -not [bool]$SourceRevision; outputDirectory = $output
    compileExit = $null; testExit = $null; checks = 0; failures = 0; errors = $null
    compilerErrors = 0; compilerWarnings = 0; cleanup = 'NOT_RUN'
    boundary = 'Complete actual EnemyKillProgress receiver/ACK/dedup and shared production protocol/policy compile with existing controlled stat/peer/transport fixtures. Only the new Beetle main runs, not the old enemy progress suite. Native Dungeon.FloorCleared mapping is read statically, not executed; no Unity, persistence, Steam or host generation acceptance.'
    nativeUnity = $false; window = 'NOT_USED'
}
$failure = $null
Write-Output "NPC_BEETLE_OUTPUT=$output"
try {
    $productFiles = @('EtgMultiplayerEnemyKillProgress.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs')
    foreach ($name in $productFiles) {
        [IO.File]::WriteAllText((Join-Path $scratch $name), (Read-Product ('src/' + $name)))
    }
    foreach ($name in @('EnemyKillProgressTests.cs', 'NpcBeetleProgressTests.cs')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $scratch
    }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'HarmonyXInterop.dll')) {
        Copy-Item -LiteralPath (Join-Path $game ('BepInEx/core/' + $name)) -Destination $scratch
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $name)
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product 'src/EtgMultiplayerPickups.cs'))
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'CountMasteryTokenPickup'
    })
    if ($methods.Count -ne 1) { throw 'Expected actual mastery method for existing fixture dependency.' }
    [IO.File]::WriteAllText((Join-Path $scratch 'MasterPickupProduct.cs'),
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        'private sealed class PickupState { public int pickupId; public byte kind; }' + $methods[0].ToFullString() + '}}')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $scratch 'NpcBeetleProgressTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:NpcBeetleProgressTests', ('/out:' + $executable),
        ('/reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.dll')),
        ('/reference:' + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')),
        ('/reference:' + (Join-Path $scratch '0Harmony.dll')))
    $arguments += @(Get-ChildItem -LiteralPath $scratch -Filter '*.cs' | ForEach-Object FullName)
    $report.compileExit = Invoke-Owned 'compile' $compiler $arguments
    $compilerLog = [IO.File]::ReadAllText((Join-Path $output 'compile.log'))
    $report.compilerErrors = [regex]::Matches($compilerLog, 'error CS\d+:').Count
    $report.compilerWarnings = [regex]::Matches($compilerLog, 'warning CS\d+:').Count
    if ($report.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $report.testExit = Invoke-Owned 'run' $executable @()
    $runLog = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    $summary = [regex]::Match($runLog, 'NPC-BEETLE checks=(\d+) failures=(\d+)')
    if (-not $summary.Success) { throw 'Missing behavior summary; inspect run logs.' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.errors = 0
    $report.status = if ($report.testExit -eq 0 -and $report.failures -eq 0) { 'PASS_SCOPED' } else { 'FAIL_BEHAVIOR' }
    Write-Output $summary.Value
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'Owned child is still active.' } }
        if ([IO.Path]::GetDirectoryName($scratch) -ne $output -or
            [IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Cleanup outside owned output.' }
        Assert-NoReparse $scratch
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output ownership changed.' }
        foreach ($entry in Get-ChildItem -LiteralPath $scratch -Recurse -Force) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse descendant in scratch.' }
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'Output has a live consumer.' }
        Remove-Item -LiteralPath $scratch -Recurse -Force
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    foreach ($process in $processes) { $process.Dispose() }
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS_SCOPED') { exit 1 }
