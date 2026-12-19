param(
    [switch]$Mutations, [switch]$InMemory, [switch]$Evidence,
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
if ($InMemory -and ($Evidence -or $Mutations)) { throw 'InMemory cannot be combined with Evidence or Mutations' }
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
    if ($current -and $header -match '(FollowCoinWirePose|ApplyLiveCoinBaseline|BuildCoinBaseline)') { continue }
    if ($current -and $header -in 'private sealed class WorldCoin','private sealed class CoinFlight') { $header = $header.Replace('private sealed','internal sealed') }
    $pieces.Add((Get-Block $body $header))
}
foreach ($marker in @('CoinWirePoseDeadZone =', 'CoinWirePoseDeadZoneSq =', 'CoinBaselineCoinSize =',
        'CoinBaselineTerminalSize =', 'CoinPhaseGrounded =', 'CoinPhaseCollected =', 'MsgCoinBaseline =',
        'private readonly Dictionary<uint, WorldCoin> worldCoins', 'private readonly IncomeLedger incomeLedger',
        'private readonly CoinTerminalLedger coinTerminals')) {
    if (!$current -or !$marker.StartsWith('private readonly')) { $pieces.Add((Get-Line $body $marker)) }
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
if ($current) {
    function Owner([string]$leaf,[string]$name) {
        $raw=[IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $project src) $leaf))
        $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw).GetRoot()
        $owners=@($root.Members.Members | Where-Object {$_.Identifier.ValueText -ceq $name})
        if($root.ContainsDiagnostics -or $owners.Count -ne 1) {throw "Missing or ambiguous $leaf owner $name"}
        $owners[0]
    }
    function ExactMember($type,[string]$name) {
        $hits=@($type.Members | Where-Object {$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name})
        if($hits.Count -ne 1){throw "Missing or ambiguous $($type.Identifier.ValueText).$name"}
        $hits[0]
    }
    function EmitMembers($type,[string[]]$names) {
        foreach($name in $names){$pieces.Add((ExactMember $type $name).ToString())}
    }
    $plugin='EtgMultiplayerPlugin'
    $currency=Owner EtgMultiplayerCurrency.cs $plugin
    $shop=Owner EtgMultiplayerShopStealable.cs $plugin
    $view=Owner EtgMultiplayerPickupState.cs $plugin
    $port=ExactMember $shop CurrencyBaselinePort
    $flow=Owner EtgMultiplayerCurrencyBaseline.cs CurrencyBaselineFlow
    $portMembers=@('Floor','Namespace','Progress','Ledger','Frontier','CoinSize','TerminalSize','Request','Now','Grounded',
      'MagicValue','BaselineTag','Version','CommitSequence','TotalCommitted','Branch','Coins','SuppressMeta','DestroyReplica',
      'Follow','CreateReplica','WirePose','CountLiveCoin','CountLiveInstall','WriteU16','WriteU32','WriteU64','WriteSingle')
    EmitMembers $currency @('currencyState')
    EmitMembers (Owner EtgMultiplayerPersonalLootDedup.cs $plugin) @('coinNamespaceInstall')
    EmitMembers (Owner EtgMultiplayerCombat.cs $plugin) @('StatsBytes')
    EmitMembers $shop @('BuildCoinBaseline','ApplyLiveCoinBaseline')
    EmitMembers $view @('FollowCoinWirePose')
    $pieces.Add('private bool ApplyLiveCoinBaseline(byte[] row, int at, int count) { return ApplyLiveCoinBaseline(row, at, count, new[] { new CurrencyPickup() }); }')
    $pieces.Add('private Dictionary<uint,WorldCoin> worldCoins { get { return currencyState.worldCoins; } } private List<CoinFlight> coinFlights { get { return currencyState.coinFlights; } } private IncomeLedger incomeLedger { get { return currencyState.incomeLedger; } } private CoinTerminalLedger coinTerminals { get { return currencyState.coinTerminals; } } private long liveBaselineInstalls { get { return currencyState.liveBaselineInstalls; } }')
    $pieces.Add('private struct CurrencyBaselinePort : CurrencyBaselineFlow.IPort {')
    EmitMembers $port (@('p','CurrencyBaselinePort')+$portMembers)
    $pieces.Add('} internal struct WorldCoinViewPort {')
    EmitMembers (ExactMember $view WorldCoinViewPort) @('Finite','CoinPhaseGrounded','CoinWirePoseDeadZoneSq','MoveRestingReplica')
    $pieces.Add('}')
    $pieces.Add((& (Join-Path $PSScriptRoot '../../contracts/test_coin_packet_alloc.ps1') -ProjectMethods @('SelectPose')))
    $pieces.Add('} internal static class CurrencyBaselineFlow { internal interface IPort {')
    EmitMembers (ExactMember $flow IPort) $portMembers
    $pieces.Add('}')
    EmitMembers $flow @('BuildCoinBaseline','ApplyLiveCoinBaseline')
    $pieces.Add('} internal static class WorldCoinPresentation {')
    EmitMembers (Owner EtgMultiplayerCurrencyWorldView.cs WorldCoinPresentation) @('FollowCoinWirePose')
    $pieces.Add('} internal sealed class EtgMultiplayerCurrencyState {')
    EmitMembers (Owner EtgMultiplayerCurrencyState.cs EtgMultiplayerCurrencyState) @('worldCoins','coinFlights','incomeLedger','coinTerminals','localCollectedMetaCoins','coinIncomeProgress','liveBaselineCoins','liveBaselineInstalls')
    $pieces.Add('} internal sealed class CoinIncomeProgressCore {')
    EmitMembers (Owner EtgMultiplayerCoinIncomeProgressCore.cs CoinIncomeProgressCore) @('coinTerminalCapacityHolds','RecordCapacityHold')
    $pieces.Add('} internal sealed class CoinNamespaceInstallCore {')
    EmitMembers (Owner EtgMultiplayerCoinNamespace.cs CoinNamespaceInstallCore) @('coinNamespace','replacingCoinNamespace','Active','IsReplacing')
    $pieces.Add('}')
    $pieces[0]='namespace EtgMultiplayer { using WorldCoin=EtgMultiplayerPlugin.WorldCoin; using Port=EtgMultiplayerPlugin.WorldCoinViewPort; public partial class EtgMultiplayerPlugin {'
    $pieces.Add('}')
} else { $pieces.Add('} }') }
$text = $pieces -join [Environment]::NewLine
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../offline/World/CoinBaselinePoseTests.cs'))
if ($current) {
    # This fixture predates the projected state and reads it through the real
    # state's adapter properties above. Keep both execution modes on one source.
    foreach ($legacy in @('private readonly List<CoinFlight> coinFlights = new List<CoinFlight>();',
                          'private long coinTerminalCapacityHolds, liveBaselineInstalls, liveBaselineCoins;')) {
        if ([regex]::Matches($fixture, [regex]::Escape($legacy)).Count -ne 1) {
            throw "Expected one legacy fixture field declaration: $legacy"
        }
        $fixture = $fixture.Replace($legacy, '')
    }
}
$units = @($text,[IO.File]::ReadAllText($income),[IO.File]::ReadAllText($metaRules),$fixture)
$source = 'using System; using System.Collections.Generic;' + [Environment]::NewLine + (($units | ForEach-Object {
    $_.Substring($_.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}) -join [Environment]::NewLine)
if (!$Evidence -and !$Mutations) {
    Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    exit [EtgMultiplayer.CoinBaselinePoseProgram]::Main()
}

# Explicit evidence and mutant executables are managed offline fixtures and
# exist only in this run's new TEMP directory; the evidence is emitted to stdout.
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
if ([Uri]::new($temp).IsUnc) { throw 'Coin baseline evidence requires a local TEMP' }
for ($parent = $temp; $parent; $parent = Split-Path -Parent $parent) {
    $item = Get-Item -LiteralPath $parent -Force
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Coin baseline evidence requires a plain TEMP ancestor: $parent"
    }
}
$run = Join-Path $temp ('coin-baseline-pose-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
$files = [Collections.Generic.List[string]]::new()
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
function Invoke-PoseCase([string]$name, [string]$code) {
    $cs = Join-Path $run ($name + '.cs')
    $exe = Join-Path $run ($name + '.exe')
    $files.Add($cs)
    $files.Add($exe)
    $stream = [IO.File]::Open($cs, [IO.FileMode]::CreateNew)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($code)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
    $compilerArgs = @('/nologo','/noconfig','/codepage:65001','/langversion:5','/nowarn:0649,0169,0414,0162,0642',
        "/r:$fw/System.dll","/r:$fw/System.Core.dll","/out:$exe",$cs)
    $compilation = @(& (Join-Path $fw 'csc.exe') @compilerArgs 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "$name failed to compile: $($compilation -join [Environment]::NewLine)" }
    $output = @(& $exe 2>&1)
    [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
}

try {
    $env:TEMP=$env:TMP=$run
    $baseline = Invoke-PoseCase 'baseline' $source
    $baseline.Output
    if ($baseline.ExitCode -ne 0) { exit $baseline.ExitCode }
    if ($baseline.Output -cnotcontains 'COIN-BASELINE-POSE PASS checks=19 failures=0') { throw 'Baseline did not finish all 19 checks' }
    $rejected = [Collections.Generic.List[string]]::new()
    if ($Mutations) {
        $wirePose = if ($current) {'port.WirePose(coin)'} else {'CoinWirePose(coin)'}
        $follow = if ($current) {'port.Follow(existing, '} else {'FollowCoinWirePose(existing, '}
        $flights = if ($current) {'currencyState.coinFlights'} else {'coinFlights'}
        $deadZone = if ($current) {'Port.CoinWirePoseDeadZoneSq'} else {'CoinWirePoseDeadZoneSq'}
        $mutants = @(
            @('builder-entry-pose', "Vector2 pose = $wirePose;", 'Vector2 pose = coin.position;', 'builder-baseline-carries-current-landing'),
            @('apply-skips-existing-copy', $follow, "if (false) $follow", 'apply-existing-landed-replica-follows-baseline-pose'),
            @('no-deadzone', 'if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;', '', 'apply-dead-zone-jitter-does-not-move'),
            @('moves-bouncing-copy', 'if (debris != null && !debris.Static) return;', '', 'apply-still-bouncing-local-copy-is-left-alone'),
            @('drags-collect-flight', "if (${flights}[i] != null && ${flights}[i].coin == coin) return;", ';', 'apply-coin-in-collect-flight-is-not-dragged'),
            @('no-reinit', 'if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();', '', 'apply-collider-reinitialized-after-move'),
            # Pre-#382 wrongly returned on the recorded pose even after the replica landed.
            @('deadzone-on-recorded-pose', "if ((coin.position - pose).sqrMagnitude > $deadZone) coin.position = pose;",
                "if ((coin.position - pose).sqrMagnitude <= $deadZone) return; coin.position = pose;", 'apply-copy-that-landed-later-follows-the-same-pose')
        )
        foreach ($m in $mutants) {
            $count = [regex]::Matches($source, [regex]::Escape($m[1])).Count
            if ($count -ne 1) { throw "Mutation anchor $($m[0]) matched $count times" }
            $case = Invoke-PoseCase $m[0] ($source.Replace($m[1], $m[2]))
            if ($case.ExitCode -ne 1 -or $case.Output -cnotcontains "FAIL $($m[3])" -or
                !(($case.Output -cmatch '^COIN-BASELINE-POSE FAIL checks=19 failures=[1-9][0-9]*$').Count)) {
                throw "Mutation $($m[0]) did not complete and fail its expected check (exit $($case.ExitCode)): $($case.Output -join ', ')"
            }
            "MUTATION-REJECTED $($m[0]) exit=$($case.ExitCode) by $($m[3])"
            $rejected.Add($m[0])
        }
    }
    [ordered]@{
        passed=$true; currencySource=$CurrencySource; checks=19; mutationsRejected=$rejected
        nativeUnityExecution=$false
    } | ConvertTo-Json -Depth 4 -Compress
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    $dir = Get-Item -LiteralPath $run -Force
    if (!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unsafe evidence directory: $run" }
    foreach ($file in $files) {
        $item = Get-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        if (!$item) { continue }
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected evidence file: $file" }
        [IO.File]::Delete($file)
    }
    [IO.Directory]::Delete($run,$false)
}
