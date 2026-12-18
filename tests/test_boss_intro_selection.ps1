param([switch]$ExpectRegression,
    [ValidateSet('Initialization', 'Visibility')][string]$RegressionCase = 'Initialization')
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\boss-intro-selection-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$assemblySource = Resolve-EtgmSrc $project 'EtgMultiplayerBossAssembly.cs'
$bossSource = Resolve-EtgmSrc $project 'EtgMultiplayerBosses.cs'
$roomsSource = Resolve-EtgmSrc $project 'EtgMultiplayerRooms.cs'
$scopeSource = Resolve-EtgmSrc $project 'EtgMultiplayerRoomEntryScope.cs'
$npcSource = Resolve-EtgmSrc $project 'EtgMultiplayerNpcCoopFixes.cs'
$ledgerSource = Resolve-EtgmSrc $project 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs'
$fixtureSource = Join-Path $PSScriptRoot 'BossIntroSelectionTests.cs'
$inputDirectory = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputDirectory
$manifest = foreach ($path in @($assemblySource, $bossSource, $roomsSource, $scopeSource, $npcSource, $ledgerSource, $fixtureSource, $PSCommandPath)) {
    $snapshot = Join-Path $inputDirectory (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; public partial class EtgMultiplayerPlugin {')
# Drive the same depth transitions as the production room-entry wrapper. Keep the per-case
# setup separate from the checked-in input snapshot and the mutated selection methods.
$ledger = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs'))).GetRoot().Members.Members
$pieces.Add('private sealed class NetworkRoomApplyLedgerCore {')
foreach ($name in 'remoteRoomEntryDepth','EnterRemoteEntry','LeaveRemoteEntry','InRemoteEntry') {
    $node = @($ledger.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($node.Count -ne 1) { throw "Missing unique ledger member: $name" }
    $pieces.Add($node[0].ToString())
}
$pieces.Add('}')
$roomsText = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerRooms.cs'))
$ledgerOwner = [regex]::Matches($roomsText,'private readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore\(\);')
if ($ledgerOwner.Count -ne 1) { throw 'Missing unique room ledger owner' }
$pieces.Add($ledgerOwner[0].Value)
$npcText = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerNpcCoopFixes.cs'))
$scopeOwner = [regex]::Matches($npcText,'private readonly RemoteRoomEntryScopeCore remoteRoomEntryScope = new RemoteRoomEntryScopeCore\(\);')
if ($scopeOwner.Count -ne 1) { throw 'Missing unique room entry scope owner' }
$pieces.Add($scopeOwner[0].Value)
$scope = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerRoomEntryScope.cs'))).GetRoot().Members.Members |
    Where-Object { $_.Identifier.ValueText -ceq 'RemoteRoomEntryScopeCore' }
$predicate = @($scope.Members | Where-Object { $_.Identifier.ValueText -ceq 'IsSyntheticRemoteRoomEvent' })
if ($predicate.Count -ne 1) { throw 'Missing unique room entry scope predicate' }
$pieces.Add('private sealed partial class RemoteRoomEntryScopeCore {')
$pieces.Add($predicate[0].ToString())
$pieces.Add('}')
$groups = @(
    @{ File = 'EtgMultiplayerBossAssembly.cs'; Methods = @('BossIntroRoom', 'FindAssembledBossIntro',
        'BossAssemblyIntroPrefix', 'BossStateIntro', 'FindRoomBossPresentationIntro') },
    @{ File = 'EtgMultiplayerBosses.cs'; Methods = @('BossPortraitSettings', 'BossHealthBarName') },
    @{ File = 'EtgMultiplayerRooms.cs'; Methods = @('RemoteBossWalkInGuard') },
    @{ File = 'EtgMultiplayerNpcCoopFixes.cs'; Methods = @('IsSyntheticRemoteRoomEvent') }
)
foreach ($group in $groups) {
    $body = [IO.File]::ReadAllText((Join-Path $inputDirectory $group.File))
    foreach ($name in $group.Methods) {
        $matches = [regex]::Matches($body, '(?ms)^        (?:private|public) (?:static )?[^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
        if ($matches.Count -ne 1) { throw "Method extraction mismatch: $($group.File) $name" }
        $pieces.Add($matches[0].Value)
    }
}
$pieces.Add('}')
$extracted = Join-Path $run 'BossIntroMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $inputDirectory 'BossIntroSelectionTests.cs'
$exe = Join-Path $run 'BossIntroTests.exe'
@($manifest) + @([pscustomobject]@{ source = 'extracted product methods'; snapshot = $extracted;
    sha256 = (Get-FileHash -LiteralPath $extracted).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Boss intro compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($ExpectRegression) {
    $expectedFailure = if ($RegressionCase -eq 'Visibility') {
        'FAIL unready twins still prepare both native visibility dependencies'
    } else { 'FAIL twins cannot select sibling before native initialization' }
    if ($LASTEXITCODE -eq 0 -or
        -not ((Get-Content -LiteralPath (Join-Path $run 'result.log')) -contains
            $expectedFailure)) {
        throw "Expected native twin readiness counterexample missing: $run"
    }
    @{ expectedRegression = $true; expectedFailure = $expectedFailure; nativeUnityExecution = $false } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
    Write-Output "EXPECTED-REGRESSION $run"
    exit 0
}
if ($LASTEXITCODE -ne 0) { throw "Boss intro regression failed: $run" }
$mutations = @(
    @{
        Name = 'twins-ignore-native-initialization'
        Before = '!twins.m_initialized'
        After = 'false'
        Expected = 'FAIL twins cannot select sibling before native initialization'
    },
    @{
        Name = 'twins-disabled-accepted'
        Before = '!twins.enabled || '
        After = ''
        Expected = 'FAIL disabled twins cannot run specific intro updates'
    },
    @{
        Name = 'twins-inactive-accepted'
        Before = '!twins.gameObject.activeInHierarchy'
        After = 'false'
        Expected = 'FAIL inactive twins cannot run specific intro updates'
    },
    @{
        Name = 'twins-unready-fallthrough'
        Before = 'if (!twinsReady) return null;'
        After = 'if (!twinsReady) { }'
        Expected = 'FAIL twins cannot select sibling before native initialization'
    },
    @{
        Name = 'twins-readiness-blocks-visibility'
        Before = 'twinsReady = false;'
        After = 'return null;'
        Expected = 'FAIL unready twins still prepare both native visibility dependencies'
    },
    @{
        Name = 'bar-loses-native-override'
        Before = '!string.IsNullOrEmpty(health.overrideBossName)'
        After = 'false'
        Expected = 'FAIL native override wins over portrait title'
    },
    @{
        Name = 'bar-unlocalized-override'
        Before = 'StringTableManager.GetEnemiesString(health.overrideBossName)'
        After = 'health.overrideBossName'
        Expected = 'FAIL native override wins over portrait title'
    },
    @{
        Name = 'bar-all-actors-use-room-title'
        Before = 'actor.GetComponent<BossStatueController>() != null'
        After = 'true'
        Expected = 'FAIL ordinary actor cannot inherit room collective title'
    },
    @{
        Name = 'bar-statue-loses-collective-title'
        Before = 'actor.GetComponent<BossStatueController>() != null'
        After = 'false'
        Expected = 'FAIL statues retain native collective bar title'
    },
    @{
        Name = 'bar-title-depends-on-card'
        Before = 'intro != null && intro.portraitSlideSettings != null'
        After = 'intro != null && !intro.SkipBossCard && intro.portraitSlideSettings != null'
        Expected = 'FAIL statue collective title independent of skipped card'
    },
    @{
        Name = 'missing-room-intro'
        Before = 'return intro;' + "`r`n" + '        }'
        After = 'return null;' + "`r`n" + '        }'
        Expected = 'FAIL room-owned intro without AIActor selected'
    },
    @{
        Name = 'independent-intro-bypass'
        Before = 'return gate == null || (gate.phase == 2 && !gate.introPending);'
        After = 'return __instance.GetComponent<AIActor>() == null || gate == null || (gate.phase == 2 && !gate.introPending);'
        Expected = 'FAIL uncommitted independent intro blocked'
    },
    @{
        Name = 'missing-room-portrait'
        Before = 'generic = FindRoomBossPresentationIntro(room);'
        After = 'generic = null;'
        Expected = 'FAIL statue replica resolves committed room portrait'
    },
    @{
        Name = 'portrait-before-commit'
        Before = 'if (gate == null || gate.phase != 2) return null;'
        After = 'if (gate == null) return null;'
        Expected = 'FAIL uncommitted room cannot present card'
    },
    @{
        Name = 'disabled-metadata-rejected'
        Before = 'if (intro == null || intro.GetComponent<AIActor>() != null || BossIntroRoom(intro) != room) continue;'
        After = 'if (intro == null || !intro.enabled || intro.GetComponent<AIActor>() != null || BossIntroRoom(intro) != room) continue;'
        Expected = 'FAIL disabled native room intro still provides metadata'
    },
    @{
        Name = 'ambiguous-metadata-accepted'
        Before = 'if (selected != null) return null;'
        After = 'if (selected != null) continue;'
        Expected = 'FAIL ambiguous room portrait rejected'
    },
    @{
        Name = 'actor-metadata-accepted'
        Before = 'if (intro == null || intro.GetComponent<AIActor>() != null || BossIntroRoom(intro) != room) continue;'
        After = 'if (intro == null || BossIntroRoom(intro) != room) continue;'
        Expected = 'FAIL actor-owned portrait cannot make room metadata ambiguous'
    },
    @{
        Name = 'room-skip-card-ignored'
        Before = '&& !generic.SkipBossCard'
        After = ''
        Expected = 'FAIL room-owned SkipBossCard respected'
    },
    @{
        Name = 'client-native-intro-allowed'
        Before = 'if (plugin.IsClient) return false;'
        After = ''
        Expected = 'FAIL client cannot execute a committed room-owned intro'
    },
    @{
        Name = 'room-walk-in-bypass'
        Before = '!Instance.BossAssemblyOwnsArrival(BossIntroRoom(__instance))'
        After = 'true'
        Expected = 'FAIL room-owned boarding suppresses second native walk-in'
    },
    @{
        Name = 'remote-entry-walk-in-bypass'
        Before = '!Instance.IsSyntheticRemoteRoomEvent()'
        After = 'true'
        Expected = 'FAIL remote entry still suppresses native walk-in'
    },
    @{
        Name = 'nested-native-walk-in-blocked'
        Before = 'return activeNativeRoomEntry != null ? activeNativeRoomEntry.remote : networkRoomLedger.InRemoteEntry;'
        After = 'return networkRoomLedger.InRemoteEntry;'
        Expected = 'FAIL nested genuine native scope retains unowned walk-in'
    },
    @{
        Name = 'offline-walk-in-blocked'
        Before = 'Instance == null || !Instance.sessionStarted'
        After = 'Instance == null'
        Expected = 'FAIL offline walk-in ignores multiplayer arrival ownership'
    }
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($extracted).Replace("`r`n", "`n").Replace("`n", "`r`n")
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 |
        Tee-Object -FilePath (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $output = @(& $mutantExe)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or $output -notcontains $mutation.Expected -or
        -not ($output -match '^checks=\d+ failures=\d+$')) { throw "Mutation not detected or incomplete: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
$bossBody = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerBosses.cs'))
$barWiring = '(?m)^\s*string name = BossHealthBarName\(health, room\);\s*if \(ui != null\)\s*(?:\{\s*)?ui\.RegisterBossHealthHaver\(health, name\);'
if (-not [regex]::IsMatch($bossBody, $barWiring)) { throw 'Missing bar wiring: computed name is not passed to the guarded native registration.' }
@{ passed = $true; mutationCount = $mutations.Count; wiringChecks = 2; nativeUnityExecution = $false } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "BOSS-INTRO-EVIDENCE $run"
