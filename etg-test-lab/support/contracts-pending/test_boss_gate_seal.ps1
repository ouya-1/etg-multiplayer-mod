param(
    [switch]$Mutations,
    # Product file to slice. Defaults to this checkout's src; a pre-fix copy is the fail-first control.
    [string]$BossSource = ''
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
# #305: boss-gate seal statement contract. Slices the product's BossAssembly class, sealed-state
# helper and the seal statement of TickBossAssemblies by brace/statement matching; no Unity start.
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $BossSource) { $BossSource = Resolve-EtgmSrc $project 'EtgMultiplayerBossAssembly.cs' }
$BossSource = [IO.Path]::GetFullPath($BossSource)
$run = Join-Path $project ('build/boss-gate-seal-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$body = [IO.File]::ReadAllText($BossSource)

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header)
    if ($at -lt 0) { return $null }
    if ($Text.IndexOf($Header, $at + 1) -ge 0) { throw ('Duplicate block header: ' + $Header) }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw ('Unbalanced block: ' + $Header)
}
function Get-Statement([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker)
    if ($at -lt 0) { throw ('Missing statement: ' + $Marker) }
    if ($Text.IndexOf($Marker, $at + 1) -ge 0) { throw ('Duplicate statement: ' + $Marker) }
    $end = $Text.IndexOf([char]59, $at)
    return $Text.Substring($at, $end - $at + 1)
}

$gateClass = Get-Block $body 'private sealed class BossAssembly'
if (-not $gateClass) { throw 'Missing block header: private sealed class BossAssembly' }
$helper = Get-Block $body 'private static bool BossGateDoorSealed(DungeonDoorController door)'
$statement = Get-Statement $body 'if (gate.phase < 2 && gate.door != null && gate.door.gameObject.activeInHierarchy'
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$pieces.Add($gateClass)
if ($helper) { $pieces.Add($helper) }
$pieces.Add('private void TickBossGateSeal(BossAssembly gate) { ' + $statement + ' }')
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'BossGateSealProduct.cs'
[IO.File]::WriteAllText($extracted, $text)
$fixture = Join-Path $PSScriptRoot '../../offline/World/BossGateSealTests.cs'
@($BossSource, $fixture, $extracted, $PSCommandPath) | ForEach-Object {
    $item = Get-Item -LiteralPath $_
    [ordered]@{ path = $item.FullName; size = $item.Length; sha256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'BossGateSealTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Boss gate seal test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$rejected = [Collections.Generic.List[string]]::new()
if ($Mutations) {
    $mutants = @(
        # The pre-#305 shape: only the main door's own flag decided whether to seal again.
        @('main-door-only', '&& !BossGateDoorSealed(gate.door)) gate.door.DoSeal(gate.room);',
            '&& !gate.door.IsSealed) gate.door.DoSeal(gate.room);'),
        @('ignores-subsidiary-door', '|| door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed', ''),
        @('ignores-subsidiary-blocker', '|| door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed', ''),
        @('never-seals', 'return door.IsSealed', 'return true || door.IsSealed'),
        @('seals-committed-gate', 'if (gate.phase < 2 && gate.door != null', 'if (gate.phase < 3 && gate.door != null')
    )
    foreach ($m in $mutants) {
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        if ($LASTEXITCODE -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
[ordered]@{
    passed = ($exit -eq 0)
    bossSource = $BossSource
    helperPresent = [bool]$helper
    summary = ($log | Where-Object { $_ -like 'BOSS-GATE-SEAL*' })
    failed = @($log | Where-Object { $_ -like 'FAIL *' })
    mutationsRejected = $rejected
    nativeUnityExecution = $false
    experience = 'Offline seal-statement contract only; the host long-session effect is verified natively.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host ('BOSS-GATE-SEAL-EVIDENCE ' + $run)
exit $exit
