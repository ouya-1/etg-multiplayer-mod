#requires -Version 7.0
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Revision = '',
    [string]$SourceDirectory = '',
    [ValidateSet('', 'omit-send', 'omit-read', 'omit-live', 'omit-pending', 'omit-adopt')][string]$Mutation = '',
    [ValidateSet('Green', 'Red')][string]$Expect = 'Green'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($SourceDirectory -and $Revision) { throw 'Root wiring uses current source; do not combine it with a baseline revision.' }
if ($Mutation -and -not $SourceDirectory) { throw 'Root wiring mutation requires SourceDirectory.' }
$run = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) {
    throw 'Output must be a direct TEMP child.'
}
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$ancestor = Get-Item -LiteralPath ([IO.Path]::GetDirectoryName($run))
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = @()
$result = [ordered]@{ revision = $Revision; expected = $Expect; passed = $false;
    beamSourceDirectory = (Join-Path $project 'src'); rootSourceDirectory = $SourceDirectory; mutation = $Mutation;
    nativeUnityExecution = $false; scope = 'Extracted BeamHold methods and full gun wire; Unity/clock effects stubbed';
    cleanup = 'pending' }
$exitCode = 1
Write-Output "BEAM-AUTHORITY output=$run revision=$Revision expected=$Expect nativeUnityExecution=False"

function Read-Product([string]$path) {
    if (-not $Revision) { return Get-Content -LiteralPath (Join-Path $project $path) -Raw }
    $text = @(& git -C $project show "${Revision}:$path")
    if ($LASTEXITCODE -ne 0) { throw "Cannot read ${Revision}:$path" }
    return $text -join "`n"
}

function Block([string]$source, [string]$header) {
    $start = $source.IndexOf($header, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source method/type: $header" }
    $open = $source.IndexOf('{', $start)
    $depth = 0
    for ($index = $open; $index -lt $source.Length; $index++) {
        if ($source[$index] -eq '{') { $depth++ }
        elseif ($source[$index] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $index - $start + 1) }
        }
    }
    throw "Unbalanced source method/type: $header"
}

try {
    $beam = Read-Product 'src/EtgMultiplayerEnemyBeamHold.cs'
    $wire = Read-Product 'src/EtgMultiplayerEnemyGunPoseWire.cs'
    $parts = @([regex]::Matches($beam, '(?m)^        private const [^;]+;') | ForEach-Object { $_.Value })
    foreach ($header in @(
        'private sealed class EnemyBeamSlot', 'private sealed class EnemyBeamHold',
        'internal static float EnemyBeamHoldTailPadSeconds(',
        'internal static long EnemyBeamHoldWindowEndUtcTicks(',
        'internal static string EnemyBeamHoldTipSignature(',
        'private static MetalGearRatBeamsBehavior FindEnemyBeamHoldBehavior(AIActor actor)',
        'private static MetalGearRatBeamsBehavior FindEnemyBeamHoldBehavior(List<AttackBehaviorBase> behaviors)',
        'private void ArmEnemyBeamHold(', 'private void AdvanceEnemyBeamHold(',
        'private void NoteRemoteProjectile(', 'private void AssignEnemyBeamTip(',
        'private void EndEnemyBeamHold(', 'private void TickEnemyBeamHolds(',
        'private void ClearEnemyBeamHolds(', 'private static int CountEnemyBeamHoldLive(',
        'private static string FormatEnemyBeamHoldFloat('
    )) { $parts += Block $beam $header }
    $sampler = [regex]::Match($beam, 'private (?:static )?bool SampleEnemyBeamHoldActive\(')
    if ($sampler.Success) { $parts += Block $beam $sampler.Value }
    $template = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'EnemyBeamHoldAuthorityTests.cs') -Raw
    $slice = Join-Path $run 'Slice.cs'
    $wireCopy = Join-Path $run 'GunWire.cs'
    $executable = Join-Path $run 'Tests.exe'
    $generated = @($slice, $wireCopy, $executable)
    [IO.File]::WriteAllText($slice, $template.Replace('__PRODUCT__', ($parts -join "`n")))
    [IO.File]::WriteAllText($wireCopy, $wire)
    $compileSources = @($slice, $wireCopy)
    $compileOptions = @()
    $mutationFailure = ''
    if ($SourceDirectory) {
        $mod = Get-Content -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') -Raw
        $world = Get-Content -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerWorld.cs') -Raw
        $rootParts = @()
        foreach ($header in @('private sealed class EnemyState', 'private sealed class EnemySample',
            'private void BroadcastEnemySnapshotChunk(', 'private void HandleEnemySnap(',
            'private EnemySample GetEnemySample(', 'private static bool IsEnemySampleNewer(',
            'private float SampleArrivalTime(')) { $rootParts += Block $mod $header }
        $rootParts += Block $world 'private sealed class PendingEnemyPose'
        $rootParts += @([regex]::Matches($mod,
            '(?m)^        private const (?:byte EnemySnap(?:Flag\w+|DefinedFlags)|uint Magic|byte MsgEnemySnap|int EnemySnapshotRecordSize)\s*=[^;]+;') |
            ForEach-Object { $_.Value })
        $adopt = Block $mod 'if (pendingEnemyPoses.TryGetValue(id, out pose))'
        $rootTemplate = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'EnemyBeamHoldRootTests.cs') -Raw
        $rootSource = $rootTemplate.Replace('__ROOT_PRODUCT__', ($rootParts -join "`n")).Replace('__ROOT_ADOPT__', $adopt)
        $mutations = @{
            'omit-send' = @('pkt[off + 22] = SampleEnemyBeamHoldActive(state) ? (byte)1 : (byte)0;', '', 'root-sender-encodes-actual-active-bit')
            'omit-read' = @('s.beamHoldActive = (data[off + 22] & 1) != 0;', '', 'root-live-reads-and-applies-active-bit')
            'omit-live' = @('st.beamHoldActive = s.beamHoldActive;', '', 'root-live-reads-and-applies-active-bit')
            'omit-pending' = @('pose.beamHoldActive = s.beamHoldActive;', '', 'root-pending-stores-active-bit')
            'omit-adopt' = @('st.beamHoldActive = pose.beamHoldActive;', '', 'root-late-spawn-adopts-activity')
        }
        if ($Mutation) {
            $change = $mutations[$Mutation]
            if ([regex]::Matches($rootSource, [regex]::Escape($change[0])).Count -ne 1) { throw 'Mutation anchor mismatch.' }
            $rootSource = $rootSource.Replace($change[0], $change[1])
            $mutationFailure = 'FAIL ' + $change[2]
        }
        $rootSlice = Join-Path $run 'RootSlice.cs'
        $projectileWire = Join-Path $run 'ProjectileWire.cs'
        $generated += @($rootSlice, $projectileWire)
        [IO.File]::WriteAllText($rootSlice, $rootSource)
        [IO.File]::WriteAllText($projectileWire, (Get-Content -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') -Raw))
        $compileSources += @($rootSlice, $projectileWire)
        $compileOptions += '/define:ROOT_WIRING'
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = & $compiler -nologo -utf8output -codepage:65001 -langversion:5 @compileOptions "-out:$executable" @compileSources 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $run 'compile.log')
    if ($result.compileExit -ne 0) { throw "Compile failed: $compile" }
    $output = & $executable 2>&1 | Out-String
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run 'test.log')
    Write-Output $output
    if ($Mutation) {
        if ($result.testExit -ne 1 -or -not $output.Contains($mutationFailure)) { throw 'Expected wiring mutation failure was not reproduced.' }
    } elseif ($Expect -eq 'Red') {
        if ($result.testExit -ne 1 -or -not $output.Contains('FAIL fresh-authority-survives-UTC-hardcap') -or
            -not $output.Contains('FAIL beam-active-bit-coexists-with-gun-pose')) {
            throw 'Expected behavioral baseline failures were not reproduced.'
        }
    } elseif ($result.testExit -ne 0) { throw 'Behavioral assertions failed.' }
    $result.passed = $true
    $exitCode = 0
} catch {
    $result.error = $_.Exception.Message
    Write-Output "BEAM-AUTHORITY error: $($result.error)"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $run
        while ($ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor at cleanup.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $run).Owner -ne $owner) { throw 'Output owner changed.' }
        $prefix = $run + '\'
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count -gt 0) { throw 'Output has active consumers.' }
        foreach ($path in $generated) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $absolute = (Resolve-Path -LiteralPath $path).Path
            if ([IO.Path]::GetDirectoryName($absolute) -ne $run) { throw 'Generated file outside output.' }
            $item = Get-Item -LiteralPath $absolute
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Not a regular generated file.' }
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw 'Generated file owner changed.' }
            Remove-Item -LiteralPath $absolute -Confirm:$false
        }
        $result.cleanup = 'Removed generated source copies and executable; retained compile/test logs and result.json.'
    } catch {
        $result.cleanup = "blocked: $($_.Exception.Message)"
        $result.passed = $false
        $exitCode = 1
    }
    $result | ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $run 'result.json')
}
exit $exitCode
