param(
    [string]$SourceRoot = '',
    [Parameter(Mandatory)][string]$NativeRoot,
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Out,
    [switch]$IncludeMutations,
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 with -NoProfile required.' }
if (-not $SourceRoot) { $SourceRoot = Split-Path -Parent $PSScriptRoot }
$SourceRoot = (Resolve-Path -LiteralPath $SourceRoot).Path
$NativeRoot = (Resolve-Path -LiteralPath $NativeRoot).Path
$Game = (Resolve-Path -LiteralPath $Game).Path
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not $Out.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be an exclusive new directory under TEMP.'
}
for ($ancestor = Get-Item -LiteralPath (Split-Path -Parent $Out); $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
}
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status = 'NOT_RUN'; sourceRoot = $SourceRoot; nativeRoot = $NativeRoot; output = $Out
    nativeUnity = $false; compileOnly = [bool]$CompileOnly; cleanup = 'NOT_RUN'
    boundary = 'Complete Stats/StatsWire/EnemyProjectileSpeed product files; actual native getter, Turbo update, projectile multiplier, passive modifier loop and final stat formula; real Harmony. Recalculation omits unrelated native side effects. Transport and other lifecycle dependencies modeled. Mod installation and compatibility bump require integration review.'
    cases = [Collections.Generic.List[object]]::new()
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Source([string]$Root, [string]$Relative) {
    return [IO.File]::ReadAllText((Join-Path $Root $Relative))
}
function Parse-Source([string]$Text) {
    return [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
}
function Method-Source([string]$Text, [string]$Name, [switch]$NoInline) {
    $nodes = @((Parse-Source $Text).DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Method not unique: $Name" }
    $prefix = if ($NoInline) { '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + "`n" } else { '' }
    return $prefix + $nodes[0].ToString()
}
function Field-Source([string]$Text, [string]$Name) {
    $nodes = @((Parse-Source $Text).DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'FieldDeclarationSyntax' -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -eq 1
    })
    if ($nodes.Count -ne 1) { throw "Field not unique: $Name" }
    return $nodes[0].ToString()
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
}
function Run-Child([string]$Program, [string[]]$Arguments, [string]$Log) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Program
    $info.WorkingDirectory = $Out
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(30000)) { $process.Kill(); $process.WaitForExit(); throw "Timed out: $Log" }
        $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
        [IO.File]::WriteAllText((Join-Path $Out $Log), $text, [Text.UTF8Encoding]::new($false))
        return $process.ExitCode
    } finally { $process.Dispose() }
}
$exitCode = 1
try {
    $nativeStats = Read-Source $NativeRoot 'PlayerStats.cs'
    $nativePlayer = Read-Source $NativeRoot 'PlayerController.cs'
    $statsRoot = Parse-Source $nativeStats
    $statType = @($statsRoot.DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'EnumDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'StatType'
    })
    if ($statType.Count -ne 1) { throw 'Native StatType not unique.' }
    $recalc = @($statsRoot.DescendantNodes() | Where-Object {
        $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'RecalculateStatsInternal'
    })
    $loops = @($recalc[0].Body.Statements | Where-Object { $_.GetType().Name -eq 'ForStatementSyntax' })
    $ownerLoop = @($loops | Where-Object { $_.Condition.ToString() -eq 'n < owner.ownerlessStatModifiers.Count' })
    $passiveLoop = @($loops | Where-Object { $_.Condition.ToString() -eq 'num2 < owner.passiveItems.Count' })
    $finalLoop = @($loops | Where-Object { $_.Condition.ToString() -eq 'num13 < StatValues.Count' })
    if ($ownerLoop.Count -ne 1 -or $passiveLoop.Count -ne 1 -or $finalLoop.Count -ne 1) { throw 'Native modifier loops changed.' }
    $recalcProjection = 'public void RecalculateStatsInternal(PlayerController owner) { Recalculations++;' +
        'StatValues = new List<float>(BaseStatValues); float[] array = new float[StatValues.Count];' +
        'float[] array2 = new float[StatValues.Count]; float num = 0f;' +
        'for (int position = 0; position < array2.Length; position++) array2[position] = 1f;' +
        $ownerLoop[0].ToString() + $passiveLoop[0].ToString() + $finalLoop[0].ToString() + '}'
    $nativeMethods = @('GetStatValue', 'GetTotalEnemyProjectileSpeedMultiplier', 'RecalculateStats', 'ApplyStatModifier') |
        ForEach-Object { Method-Source $nativeStats $_ -NoInline }
    $native = "using System; using System.Collections.Generic; public partial class PlayerStats {`n" +
        $statType[0].ToString() + "`n" + ($nativeMethods -join "`n") + "`n" + $recalcProjection + "`n}`n" +
        'public partial class PlayerController {' + (Method-Source $nativePlayer 'UpdateTurboModeStats' -NoInline) + "`n}`n" +
        'public partial class Projectile {' + (Method-Source (Read-Source $NativeRoot 'Projectile.cs') 'UpdateEnemyBulletSpeedMultiplier' -NoInline) + "`n}`n" +
        'public partial class StatModifier {' + (Method-Source (Read-Source $NativeRoot 'StatModifier.cs') 'Create') + "`n}"
    Write-Scratch 'Native.cs' $native
    $vitals = Read-Source $SourceRoot 'src/EtgMultiplayerVitals.cs'
    $session = Read-Source $SourceRoot 'src/EtgMultiplayerSession.cs'
    $protocol = Read-Source $SourceRoot 'src/EtgMultiplayerProtocol.cs'
    $boundary = @(
        (Field-Source (Read-Source $SourceRoot 'src/EtgMultiplayerMod.cs') 'Magic'),
        (Field-Source (Read-Source $SourceRoot 'src/EtgMultiplayerMod.cs') 'MaxPeers'),
        (Field-Source (Read-Source $SourceRoot 'src/EtgMultiplayerIdentity.cs') 'ProtocolRevision'),
        (Field-Source $session 'PeerTimeout'),
        (Method-Source $vitals 'StatRecalcPostfix'),
        (Method-Source $vitals 'NoteLocalStatRecalculation'),
        (Method-Source $vitals 'ResetVitalsSession'),
        (Method-Source $session 'ReleaseDepartedSeat'),
        (Method-Source (Read-Source $SourceRoot 'src/EtgMultiplayerLifecycle.cs') 'CoopSlotConnected'),
        (Method-Source (Read-Source $SourceRoot 'src/EtgMultiplayerBlanks.cs') 'FindPeerBySlot')
    ) -join "`n"
    Write-Scratch 'Boundary.cs' ('using System; using UnityEngine; namespace EtgMultiplayer { public static class WireProtocol { ' +
        (Field-Source $protocol 'Revision') + '} public partial class EtgMultiplayerPlugin { ' + $boundary + ' } }')
    $stats = Read-Source $SourceRoot 'src/EtgMultiplayerStats.cs'
    $wire = Read-Source $SourceRoot 'src/EtgMultiplayerStatsWire.cs'
    $speed = Read-Source $SourceRoot 'src/EtgMultiplayerEnemyProjectileSpeed.cs'
    $variants = [Collections.Generic.List[object]]::new()
    $variants.Add(@{ name = 'positive'; stats = $stats; speed = $speed; wire = $wire; negative = $false })
    if ($IncludeMutations) {
        $mutations = @(
            @('missing-collection', 'stats', 'float value = stats.GetStatValue((PlayerStats.StatType)index);', 'float value = index == 23 ? 1f : stats.GetStatValue((PlayerStats.StatType)index);'),
            @('repeat-turbo', 'stats', 'if (turboModifier != null) value /= turboModifier.amount;', ''),
            @('mode-flag-turbo', 'stats', 'if (turboModifier != null) value /= turboModifier.amount;', 'if (GameManager.IsTurboMode) value /= TurboModeController.sEnemyBulletSpeedMultiplier;'),
            @('missing-wire', 'wire', 'Array.Copy(BitConverter.GetBytes(value), 0, packet, off + 1, 4);', 'Array.Copy(BitConverter.GetBytes(i == EnemyProjectileSpeedPosition ? 1f : value), 0, packet, off + 1, 4);'),
            @('missing-consumer', 'speed', '__result *= plugin.statsTable.ValueFor(slot, PlayerStatsWire.EnemyProjectileSpeedPosition, 1f);', '__result *= 1f;'),
            @('missing-install', 'speed', 'harmony.Patch(AccessTools.Method(typeof(PlayerStats), "GetTotalEnemyProjectileSpeedMultiplier"),', 'if (false) harmony.Patch(AccessTools.Method(typeof(PlayerStats), "GetTotalEnemyProjectileSpeedMultiplier"),'),
            @('missing-connection', 'speed', 'if (!plugin.CoopSlotConnected(slot)) continue;', ''),
            @('stale-owner', 'speed', 'if (!plugin.statsReportOwners.TryGetValue(slot, out owner) || owner != plugin.FindPeerBySlot(slot)) continue;', ''),
            @('no-floor-reset', 'stats', 'if (statsFloor != (IsClient ? myFloor : hostFloorCounter)) ResetPlayerStatsSession();', ''),
            @('getter-stale-floor', 'speed', 'plugin.RefreshPlayerStatsFloor();', ''),
            @('no-session-clear', 'stats', 'statsTable.Clear();', ''),
            @('drop-not-dirty', 'stats', 'statsDirty = true;', 'statsDirty = false;')
        )
        foreach ($mutation in $mutations) {
            $variant = @{ name = $mutation[0]; stats = $stats; speed = $speed; wire = $wire; negative = $true }
            if (-not $variant[$mutation[1]].Contains($mutation[2])) { throw "Mutation seam missing: $($mutation[0])" }
            $variant[$mutation[1]] = $variant[$mutation[1]].Replace($mutation[2], $mutation[3])
            $variants.Add($variant)
        }
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $dependencyRoot = Join-Path $Game 'BepInEx/core'
    foreach ($variant in $variants) {
        Write-Scratch 'Stats.cs' $variant.stats
        Write-Scratch 'Wire.cs' $variant.wire
        Write-Scratch 'Speed.cs' $variant.speed
        $executable = Join-Path $Out ($variant.name + '.exe')
        $scratch.Add($executable)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/r:System.dll', '/r:System.Core.dll', ('/r:' + (Join-Path $dependencyRoot '0Harmony.dll')), ('/out:' + $executable))
        foreach ($name in @('Native.cs', 'Boundary.cs', 'Stats.cs', 'Wire.cs', 'Speed.cs')) { $arguments += Join-Path $Out $name }
        $arguments += Join-Path $PSScriptRoot 'EnemyProjectileSpeedFixture.cs'
        $arguments += Join-Path $PSScriptRoot 'EnemyProjectileSpeedTests.cs'
        $entry = [ordered]@{ name = $variant.name; negative = $variant.negative; compileExit = $null; testExit = $null }
        $result.cases.Add($entry)
        $entry.compileExit = Run-Child $compiler $arguments ($variant.name + '-compile.log')
        if ($entry.compileExit -ne 0) { throw "Compilation failed: $($variant.name)" }
        if ($CompileOnly) { continue }
        $entry.testExit = Run-Child $executable @($dependencyRoot) ($variant.name + '-test.log')
        $output = Read-Source $Out ($variant.name + '-test.log')
        if ($output -notmatch 'ENEMY_PROJECTILE_SPEED checks=\d+ failures=(\d+) nativeUnity=false realHarmony=true') {
            throw "Completed behavior summary missing: $($variant.name)"
        }
        $failures = [int]$Matches[1]
        if (($variant.negative -and ($entry.testExit -eq 0 -or $failures -eq 0)) -or
            (-not $variant.negative -and ($entry.testExit -ne 0 -or $failures -ne 0))) {
            throw "Unexpected behavioral result: $($variant.name)"
        }
    }
    $result.status = if ($CompileOnly) { 'COMPILED_NOT_RUN' } else { 'PASS' }
    $exitCode = 0
} catch {
    $result.status = 'FAIL'
    $result.error = $_.ToString()
} finally {
    try {
        $directory = Get-Item -LiteralPath $Out
        for ($ancestor = $directory; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        }
        if ($directory.FullName -ne $Out -or (Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output ownership changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $running = $_
            ($running.ExecutablePath -and $running.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($running.CommandLine -and @($scratch | Where-Object { $running.CommandLine.Contains($_, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0)
        })
        if ($consumers.Count) { throw 'Active consumer of generated files.' }
        foreach ($path in $scratch) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $file = Get-Item -LiteralPath $path
            if ($file.DirectoryName -ne $Out -or (Get-Acl -LiteralPath $path).Owner -ne $owner -or
                ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unowned generated file: $path" }
            Remove-Item -LiteralPath $path -Force
        }
        $result.cleanup = 'Generated projections and executables removed; compile/test logs and result retained. Game dependencies referenced in place.'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.ToString(); $exitCode = 1 }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
Write-Output "ENEMY_SPEED_EVIDENCE $Out status=$($result.status)"
if ($result.error) { Write-Output $result.error }
exit $exitCode
