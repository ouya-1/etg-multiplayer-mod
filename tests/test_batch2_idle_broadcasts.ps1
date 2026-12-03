#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$run = Join-Path $root ('build/batch2-idle-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run -Force
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'Batch2IdleBroadcastTests.cs'
$wire = @('Protocol','ReliableStream','ProjectileWire','ReinforcementVfxWire','ScarfMeshWire','PacketSlice') |
    ForEach-Object { Join-Path $root "src/EtgMultiplayer$_.cs" }

function Product([string]$Name, [bool]$Candidate) {
    $path = "src/EtgMultiplayer$Name.cs"
    if ($Candidate) { return [IO.File]::ReadAllText((Join-Path $root $path)) }
    $text = @(git -C $root show "1c40238f:$path") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $path" }
    return $text
}

function Methods([string]$Text, [string[]]$Names) {
    foreach ($name in $Names) {
        $method = [regex]::Match($Text, '(?ms)^        private (?:static )?\w+ ' + $name + '\([^{}]*?\)\s*\{.*?^        \}')
        if (-not $method.Success) { throw "Cannot project $name" }
        $method.Value
    }
}

function Fields([string]$Text, [string]$First, [string]$Next) {
    $start = $Text.IndexOf($First, [StringComparison]::Ordinal)
    $end = $Text.IndexOf($Next, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { throw "Cannot project fields: $First" }
    $Text.Substring($start, $end - $start)
}

function Run-Product([string]$Name, [bool]$Candidate) {
    $reinforcement = Product 'ReinforcementVfx' $Candidate
    $superhot = Product 'Superhot' $Candidate
    $scarf = Product 'ScarfMesh' $Candidate
    $lease = Product 'ProjectileReflectionLeaseDiscovery' $Candidate
    $members = @(
        Fields $reinforcement 'private sealed class ReinforcementVfxSource' 'private void InstallReinforcementVfx'
        Methods $reinforcement @('ReinforcementAudioName','RememberReinforcementAudio','TickReinforcementVfx')
        Fields $superhot 'private const byte MsgSuperhotReport' 'private void InstallSuperhotHooks'
        Methods $superhot @('TickSuperhot','HandleSuperhotReport','HandleSuperhotState','ApplySuperhotMultiplier','ClearSuperhotClock')
        Fields $scarf 'private uint scarfMeshNextSeq' 'private static readonly int[] scarfMeshTriangles'
        Methods $scarf @('TickScarfMesh')
        Fields $lease 'private const float ReflectionLeaseQueryInterval' $(if ($Candidate) { 'private bool WantsProjectileReflectionLease' } else { 'private bool ReflectionLeaseObjectCurrent' })
        Fields $lease 'private readonly List<uint> reflectionLeaseQueryScratchKeys' 'private void QueueProjectileReflectionLeaseQueries'
        Methods $lease @('ReflectionLeaseObjectCurrent','QueueProjectileReflectionLeaseQueries')
        if ($Candidate) { Methods $lease @('WantsProjectileReflectionLease','NoteProjectileReflectionLeaseDemand') }
    )
    $projected = Join-Path $run "$Name.cs"
    [IO.File]::WriteAllText($projected, ('using System; using System.Collections.Generic; using System.Reflection; ' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + "`n" + ($members -join "`n") + "`n} }"))
    $exe = Join-Path $run "$Name.exe"
    $options = if ($Candidate) { @('/define:CANDIDATE', (Join-Path $root 'src/EtgMultiplayerIdleBroadcastCadence.cs'),
        (Join-Path $root 'src/EtgMultiplayerProjectileReflectionCapability.cs')) } else { @() }
    & $compiler /nologo /warn:0 /langversion:5 /optimize+ "/out:$exe" $fixture $projected @wire @options | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $lines = @(& $exe)
    $lines | Set-Content -LiteralPath (Join-Path $run "$Name.txt") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "$Name failed: $lines" }
    $lines | Write-Host
    $result = @{}
    foreach ($line in $lines) {
        if ($line -match '^SEND (?<family>\w+) packets=(?<count>\d+)$') { $result[$Matches.family] = [int]$Matches.count }
    }
    return $result
}

$baseline = Run-Product 'baseline' $false
$candidate = Run-Product 'candidate' $true
$report = foreach ($family in @('ReinforcementVfx','Superhot','ScarfMesh','ProjectileReflectionLeaseDiscovery')) {
    if ($baseline[$family] -le 0 -or -not $candidate.ContainsKey($family)) { throw "Unmeasured family: $family" }
    $saved = 100.0 * ($baseline[$family] - $candidate[$family]) / $baseline[$family]
    [pscustomobject]@{family=$family; baseline=$baseline[$family]; candidate=$candidate[$family]; reductionPercent=$saved; pass=($saved -gt 95)}
}
$report | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'comparison.json') -Encoding utf8
$report | Format-Table -AutoSize
if (@($report | Where-Object { -not $_.pass }).Count) { throw 'IDLE PACKET REDUCTION MUST EXCEED 95% PER FAMILY' }
Write-Output "BATCH2 IDLE PASS $run"
