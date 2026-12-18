param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Join-Path $PSScriptRoot '../../../..')
$main = $project
$tracked = @(git -C $main status --porcelain --untracked-files=no).Count
$etg = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
$compilers = @(Get-Process -Name csc -ErrorAction SilentlyContinue).Count
if ($tracked -ne 0 -or $etg -ne 0 -or $compilers -ne 0) { throw 'Read-only busy boundary.' }
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $Out
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
$core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($native)
$result = [ordered]@{ status = 'INCOMPLETE'; nativeExecution = $false; checks = 1;
    boundary = 'One new read-only control-flow observation. The prior 28-check IL run remains failed and is not rerun; no original game code or writer is executed.' }
try {
    $manager = $assembly.MainModule.GetType('GameStatsManager')
    $method = @($manager.Methods | Where-Object { $_.Name -eq 'RegisterStatChange' })[0]
    $instructions = @($method.Body.Instructions)
    $sessionRead = @($instructions | Where-Object {
        $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ldfld -and $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'm_sessionStats'
    })[0]
    $noSessionLog = @($instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.FullName -eq 'UnityEngine.Debug' -and $_.Operand.Name -eq 'LogError'
    })[0]
    $increment = @($instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.FullName -eq 'GameStats' -and $_.Operand.Name -eq 'IncrementStat'
    })[0]
    $result.sessionRead = $sessionRead.ToString()
    $result.branch = $sessionRead.Next.ToString()
    $result.noSessionLog = $noSessionLog.ToString()
    $result.noSessionReturn = $noSessionLog.Next.ToString()
    $result.activeTarget = $noSessionLog.Next.Next.ToString()
    $result.increment = $increment.ToString()
    $pass = $sessionRead.Next.OpCode.Code -in @([Mono.Cecil.Cil.Code]::Brtrue, [Mono.Cecil.Cil.Code]::Brtrue_S) -and
        $sessionRead.Next.Next.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ldstr -and
        [object]::ReferenceEquals($sessionRead.Next.Next.Next, $noSessionLog) -and
        $noSessionLog.Next.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ret -and $noSessionLog.Next.Offset -lt $increment.Offset -and
        [object]::ReferenceEquals($sessionRead.Next.Operand, $noSessionLog.Next.Next)
    $result.failures = $(if ($pass) { 0 } else { 1 })
    $result.status = $(if ($pass) { 'PASS_READ_ONLY_NOT_NATIVE' } else { 'FAIL' })
    Write-Output ((@('FAIL', 'PASS')[[int]$pass]) + ' native-session-null-falls-through-log-and-ret-nonnull-branches-past-ret')
    Write-Output ('SUPER_RUSH_META_SESSION_RETURN checks=1 failures=' + $result.failures)
}
finally {
    $assembly.Dispose()
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
if ($result.status -ne 'PASS_READ_ONLY_NOT_NATIVE') { exit 1 }
exit 0
