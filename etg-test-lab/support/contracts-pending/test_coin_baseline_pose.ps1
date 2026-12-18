param(
    [switch]$Mutations, [switch]$InMemory,
    # Product file to slice. Defaults to this checkout's src; a pre-fix copy is the fail-first control.
    [string]$CurrencySource = ''
)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
# #382: coin baseline pose contract. Slices the product's builder/installer by brace matching;
# the real income/terminal ledgers are compiled from src; no Unity start.
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$current = !$CurrencySource
if ($current) { $CurrencySource = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerCurrency.cs' }
$CurrencySource = [IO.Path]::GetFullPath($CurrencySource)
$income = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerIncome.cs'
$metaRules = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerMetaCoinRules.cs'
$run = Join-Path $project ('build/coin-baseline-pose-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (!$InMemory) { $null = New-Item -ItemType Directory -Path $run }
$body = if ($current) {
    & (Join-Path $PSScriptRoot '../../contracts/test_coin_packet_alloc.ps1') -CurrencyDomain
} else { [IO.File]::ReadAllText($CurrencySource) }

function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header)
    if ($at -lt 0) { throw ('Missing block header: ' + $Header) }
    if ($Text.IndexOf($Header, $at + 1) -ge 0) { throw ('Duplicate block header: ' + $Header) }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw ('Unbalanced block: ' + $Header)
}
function Get-Line([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker)
    if ($at -lt 0) { throw ('Missing declaration: ' + $Marker) }
    if ($Text.IndexOf($Marker, $at + 1) -ge 0) { throw ('Duplicate declaration: ' + $Marker) }
    $start = $Text.LastIndexOf([char]10, $at) + 1
    $end = $Text.IndexOf([char]10, $at)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start).Trim()
}

$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($header in @('private sealed class WorldCoin', 'private sealed class CoinFlight',
        'private Vector2 CoinWirePose(WorldCoin coin)', 'private void FollowCoinWirePose(WorldCoin coin, Vector2 pose)',
        'private bool ApplyLiveCoinBaseline(',
        'private byte[] BuildCoinBaseline(CoinTerminalLedger replacement = null, ulong generation = 0)')) {
    if ($current -and $header -in 'private sealed class WorldCoin','private sealed class CoinFlight') { $header = $header.Replace('private sealed','internal sealed') }
    $pieces.Add((Get-Block $body $header))
}
foreach ($marker in @('CoinWirePoseDeadZone =', 'CoinWirePoseDeadZoneSq =', 'CoinBaselineCoinSize =',
        'CoinBaselineTerminalSize =', 'CoinPhaseGrounded =', 'CoinPhaseCollected =', 'MsgCoinBaseline =',
        'private readonly Dictionary<uint, WorldCoin> worldCoins', 'private readonly IncomeLedger incomeLedger',
        'private readonly CoinTerminalLedger coinTerminals')) {
    if ($current -and $marker.StartsWith('private readonly')) {
        $state=[IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerCurrencyState.cs'))
        $field=$marker.Split(' ')[-1]
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($state)
        $hits=@($tree.GetRoot().Members.Members.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -ccontains $field})
        if($hits.Count -ne 1){throw "Missing or ambiguous state field: $field"}
        $pieces.Add($hits[0].ToString().Replace('EtgMultiplayerPlugin.',''))
    } else { $pieces.Add((Get-Line $body $marker)) }
}
# Pose cases each install one known stock asset; old sources resolve it inside their factory.
if ($body.Contains('int coinCount, CurrencyPickup[] templates)')) {
    $pieces.Add('private bool ApplyLiveCoinBaseline(byte[] row, int at, int count) { return ApplyLiveCoinBaseline(row, at, count, new[] { new CurrencyPickup() }); }')
}
if ($pieces -match 'new StatsBytes') {
    $combat = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerCombat.cs')
    $pieces.Add((Get-Block $combat '// Native byte order, like BitConverter'))
    $pieces.Add('private ulong coinNamespace = 1;')
}
if ($current) { $pieces.Add((& (Join-Path $PSScriptRoot '../../contracts/test_coin_packet_alloc.ps1') -ProjectMethods @('SelectPose'))) }
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
if($current) {
    # The unchanged historical fixture stores these same values on the plugin.
    $text=$text.Replace('currencyState.','').Replace('coinIncomeProgress.RecordCapacityHold();','coinTerminalCapacityHolds++;').Replace('coinNamespaceInstall.IsReplacing','replacingCoinNamespace').Replace('coinNamespaceInstall.Active','coinNamespace')
}
if($InMemory) {
    if($Mutations){throw 'Use evidence mode for the mutation sweep'}
    $f=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../offline/World/CoinBaselinePoseTests.cs'))
    $units=@($text,[IO.File]::ReadAllText($income),[IO.File]::ReadAllText($metaRules),$f)
    $source='using System; using System.Collections.Generic;' + [Environment]::NewLine + (($units | ForEach-Object {$_.Substring($_.IndexOf('namespace EtgMultiplayer'))}) -join [Environment]::NewLine)
    Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    exit [EtgMultiplayer.CoinBaselinePoseProgram]::Main()
}
$extracted = Join-Path $run 'CoinBaselinePoseProduct.cs'
[IO.File]::WriteAllText($extracted, $text)
$fixture = Join-Path $PSScriptRoot '../../offline/World/CoinBaselinePoseTests.cs'
@($CurrencySource, $income, $fixture, $extracted, $PSCommandPath) | ForEach-Object {
    $item = Get-Item -LiteralPath $_
    [ordered]@{ path = $item.FullName; size = $item.Length; sha256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'CoinBaselinePoseTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $income $metaRules $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Coin baseline pose test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$rejected = [Collections.Generic.List[string]]::new()
if ($Mutations) {
    $mutants = @(
        @('builder-entry-pose', 'Vector2 pose = CoinWirePose(coin);', 'Vector2 pose = coin.position;'),
        @('apply-skips-existing-copy', 'FollowCoinWirePose(existing, ', 'if (false) FollowCoinWirePose(existing, '),
        @('no-deadzone', 'if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;', ''),
        @('moves-bouncing-copy', 'if (debris != null && !debris.Static) return;', ''),
        @('drags-collect-flight', 'if (coinFlights[i] != null && coinFlights[i].coin == coin) return;', ';'),
        @('no-reinit', 'if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();', ''),
        # The pre-#382 shape: the dead zone was measured against the recorded pose and returned before anything else.
        @('deadzone-on-recorded-pose', 'if ((coin.position - pose).sqrMagnitude > CoinWirePoseDeadZoneSq) coin.position = pose;',
            'if ((coin.position - pose).sqrMagnitude <= CoinWirePoseDeadZoneSq) return; coin.position = pose;')
    )
    foreach ($m in $mutants) {
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $income $metaRules $fixture 2>&1 | Out-Null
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
    currencySource = $CurrencySource
    summary = ($log | Where-Object { $_ -like 'COIN-BASELINE-POSE*' })
    failed = @($log | Where-Object { $_ -like 'FAIL *' })
    mutationsRejected = $rejected
    nativeUnityExecution = $false
    experience = 'Offline baseline-pose contract only; native landing parity is verified separately.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Host ('COIN-BASELINE-POSE-EVIDENCE ' + $run)
exit $exit
