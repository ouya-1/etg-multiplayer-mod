param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [ValidateSet('all','native','roundtrip','solo','opened','carry','deferred','animation','major','malformed','shifted','envelope','coop','coordinates')][string]$Case = 'all',
    [ValidateSet('none','all','no-record','envelope40','carry-lost','birth-wait-lost','major-gate-lost','major-hp-gate-lost','instance-lookup-lost','origin-lost','coop-lock-lost')][string]$Mutation = 'none'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 without profile required.' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$gameRoot = (Resolve-Path -LiteralPath $GameDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\','/')
$output = Join-Path $tempRoot ('etgm-boss-reward-chest-run-' + [guid]::NewGuid().ToString('N'))
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $output
if (Test-Path -LiteralPath $output) { throw 'Fresh output required.' }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Parse-Class([string]$Text, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Class not unique: $Name" }
    return $nodes[0]
}
function Members([string]$Text, [string[]]$Names, [string]$ClassName = 'EtgMultiplayerPlugin') {
    $type = Parse-Class $Text $ClassName
    foreach ($name in $Names) {
        $nodes = @($type.Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "Member not unique: $ClassName.$name" }
        $nodes[0].ToString()
    }
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation anchor not unique: $Before" }
    return $Text.Replace($Before, $After)
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    if (!$scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
}
$report = [ordered]@{
    status='NOT_RUN'; sourceDirectory=$sourceRoot; sourceHead=(& git -C $sourceRoot rev-parse HEAD)
    testDirectory=$PSScriptRoot; outputDirectory=$output; case=$Case; mutation=$Mutation; runs=@(); cleanup='NOT_RUN'
    nativeUnity=$false; window='NOT_USED'
    boundaries=@(
        'Unmodified selected product methods: boss capture/transpiler, environment build/publish/handle/drain, shrine result restore, carry publish/find/retire, chest open and major replay.'
        'IsCompletePacket executes its actual initial header guard and complete MsgEnvironmentState switch section; unrelated opcode sections are omitted.'
        'TickEnvironment executes its actual environmentStates repeat foreach only. Scene readiness, transport delivery, object lookup and unrelated services are fixture boundaries.'
        'Three native Chest.Spawn overload bodies and HandleCoopChestTransform are extracted unchanged; real game DLL IL verifies both boss reward call signatures. Real Harmony patches execute on a modeled reward caller and modeled Chest.Initialize.'
        'Unity clone, spawn coroutine, room registration, initialization randomness, animation completion and damage effects are explicit models. Delayed completion tests ordering, not native frames, timings or pixels.'
        'Flag matrix is synthetic initialization input, not a claim that every combination occurs naturally. Fractional XYZ exercises Record/codec directly; native Boss wrappers use integer XY and zero Z.'
        'No game process, Unity, Steam, network transport, save, installation, deployment, SHA or WINDOW evidence.'
    )
}
$failure = $null
Write-Output "BOSS_REWARD_CHEST_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($dependency in @('0Harmony.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll','Mono.Cecil.dll','HarmonyXInterop.dll')) {
        $path = Join-Path $output $dependency; $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $gameRoot "BepInEx/core/$dependency") -Destination $path
    }
    foreach ($file in @('BossRewardChestFixture.cs','BossRewardChestTests.cs')) {
        Write-Scratch $file ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $file)))
    }
    $texts = @{}
    foreach ($name in @('BossRewardChest','Environment','ShrineChestResults','ShrineRules','ChestCarrySource','ChestRevival','EnvironmentColumns','Identity','Protocol','Mod','WorldLoot','TruthChest')) {
        $texts[$name] = [IO.File]::ReadAllText((Join-Path $sourceRoot "EtgMultiplayer$name.cs"))
    }
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine;'
    $environmentNames = @(
        'MsgEnvironmentState','EnvironmentPacketSize','EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentTableSpawn',
        'EnvironmentChest','EnvironmentTrap','EnvironmentAlive','EnvironmentBroken','EnvironmentSpawned','EnvironmentOpened','EnvironmentDamaged',
        'EnvironmentTriggered','EnvironmentFlipDirectionOffset','EnvironmentColumn','EnvironmentColumnCracked','environmentColumnRegressions',
        'EnvironmentState','environmentStates','pendingEnvironmentStates','EnvironmentIndexCapacity','EnvironmentSourceState',
        'EnvironmentReplaysPerFrame','environmentReplaysThisFrame','environmentReplaysDeferred','pendingEnvironmentReplays',
        'pendingEnvironmentReplayAt','pendingEnvironmentReplayEpoch','pendingEnvironmentReplayFloor','pendingEnvironmentReplayDeferredAt',
        'environmentReplaysStale','EnvironmentReplayRetrySeconds','environmentReplaysPendingMax','pendingEnvironmentReplayAttempts',
        'pendingEnvironmentReplayFirstAt','EnvironmentReplayMaxAttempts','EnvironmentTerminalReplayRetrySeconds','EnvironmentReplayAttemptWindowSeconds',
        'environmentReplaysGaveUp','environmentReplaysGiveUpLogged','EnvironmentReplayGiveUpLogCap',
        'FrozenEnvironmentId','environmentFrozenIdByInstance','environmentFrozenIdHits','EnvironmentId','FrozenEnvironmentIdOf','ComputeEnvironmentId',
        'FreezeEnvironmentId','EnvironmentFrozenIdCapacity','environmentFrozenIdOverflows',
        'BuildEnvironmentStatePacket','PublishEnvironmentState','HandleEnvironmentState','TryReplayEnvironmentState','TryReplayChestOpen',
        'ChestOpenPostfix','TryReplayMajorHitPoints','EnvironmentReplayAllowed','ClientRecoveryEnvironmentHeld','DeferEnvironmentReplay',
        'EnvironmentReplayEpisodeExhausted','EnvironmentReplayEpisodeClear','ClearPendingEnvironmentReplay','DrainEnvironmentReplays'
    )
    $shared = @(Members $texts.Environment $environmentNames)
    $shared += Members $texts.ShrineChestResults @('initializingShrineChest','ShrineChestMimicField','ShrineChestMimicIdle',
        'ShrineChestPrefab','SpawnShrineChestResult','ApplyShrineChestInitialization','ShrineChestInitializeTranspiler')
    $shared += Members $texts.ChestCarrySource @('EnvironmentChestCarried','IsChestCarrySourceTerminal','FindChestCarrySource',
        'RetireChestCarrySource','PublishChestCarrySource','TryReplayChestCarrySource')
    $shared += Members $texts.EnvironmentColumns @('IsColumnTerminalStatus')
    $shared += Members $texts.Identity @('ProtocolRevision')
    $shared += Members $texts.Mod @('Magic','MaxPeers')
    $shared += Members $texts.WorldLoot @('BossRewardPrefix')
    $shared += Members $texts.TruthChest @('EnvironmentTruthChestUnsealed')
    $shared += Members $texts.ChestRevival @('NativeChestTransform','CoopChestTransform','coopChestTransforms','ChangeCoopChest','RunCoopChestTransform')
    $wire = Members $texts.Protocol @('Revision') 'WireProtocol'
    $resultType = (Parse-Class $texts.ShrineRules 'ShrineChestResult').ToString()
    $environmentType = Parse-Class $texts.Environment 'EtgMultiplayerPlugin'
    $tick = @($environmentType.Members | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'TickEnvironment' })
    $repeat = @($tick[0].Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Expression.ToString() -ceq 'environmentStates.Values'
    })
    if ($repeat.Count -ne 1) { throw 'Repeat foreach not unique.' }
    $shared += "private void FixtureRepeatEnvironmentStates() { $($repeat[0].ToString()) }"
    $modType = Parse-Class $texts.Mod 'EtgMultiplayerPlugin'
    $envelope = @($modType.Members | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'IsCompletePacket' })
    $section = @($envelope[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and $_.Labels.ToString().Trim() -ceq 'case MsgEnvironmentState:'
    })
    if ($section.Count -ne 1) { throw 'Environment envelope section not unique.' }
    $shared += "private static bool IsCompletePacket(byte[] data) { $($envelope[0].Body.Statements[0].ToString()) switch(data[4]) { $($section[0].ToString()) default: throw new NotSupportedException(); } }"
    $product = "$imports namespace EtgMultiplayer { $resultType public static class WireProtocol { $wire } public partial class EtgMultiplayerPlugin { $($shared -join "`n") } }"
    $nativeChest = Parse-Class ([IO.File]::ReadAllText((Join-Path $nativeRoot 'Chest.cs'))) 'Chest'
    $spawns = @($nativeChest.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Spawn' })
    if ($spawns.Count -ne 3) { throw 'Native Chest.Spawn overloads changed.' }
    $nativeTransform = @($nativeChest.Members | Where-Object { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq 'HandleCoopChestTransform' })
    if ($nativeTransform.Count -ne 1) { throw 'Native coop transform not unique.' }
    $nativeEnums = @($nativeChest.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -cin @('GeneralChestType','SpecialChestIdentifier') })
    if ($nativeEnums.Count -ne 2) { throw 'Native chest enums missing.' }
    Write-Scratch 'NativeSelected.cs' "$imports public partial class Chest { $(($spawns | ForEach-Object { $_.ToString() }) -join "`n") $($nativeTransform[0].ToString()) $(($nativeEnums | ForEach-Object { $_.ToString() }) -join "`n") }"
    $variants = @('none')
    $mutations = @('no-record','envelope40','carry-lost','birth-wait-lost','major-gate-lost','major-hp-gate-lost','instance-lookup-lost','origin-lost','coop-lock-lost')
    if ($Mutation -eq 'all') { $variants += $mutations } elseif ($Mutation -ne 'none') { $variants += $Mutation }
    foreach ($variant in $variants) {
        $changedBoss = $texts.BossRewardChest; $changedProduct = $product; $selected = $Case; $expected = ''
        switch ($variant) {
            'no-record' {
                $changedBoss = Replace-Once $changedBoss 'if (!sessionStarted || IsClient || chest == null) return;' 'return;'
                $selected = 'roundtrip'; $expected = 'host-birth-published'
            }
            'envelope40' {
                $changedProduct = Replace-Once $changedProduct 'data.Length == BossRewardChestPacketSize' 'data.Length == 40'
                $selected = 'envelope'; $expected = 'envelope-admits-birth'
            }
            'carry-lost' {
                $changedProduct = Replace-Once $changedProduct 'bossRewardChest = state == null ? null : state.bossRewardChest,' 'bossRewardChest = null,'
                $selected = 'carry'; $expected = 'real-carry-publish-retains-birth'
            }
            'birth-wait-lost' {
                $changedBoss = Replace-Once $changedBoss 'if (chest.TemporarilyUnopenable) return false;' ''
                $selected = 'animation'; $expected = 'animation-pending-open-waits-single-instance'
            }
            'major-gate-lost' {
                $changedProduct = Replace-Once $changedProduct 'if (BossRewardChestSpawning(chest)) return false;' ''
                $selected = 'major'; $expected = 'major-during-animation-waits'
            }
            'major-hp-gate-lost' {
                $changedProduct = Replace-Once $changedProduct 'if (BossRewardChestSpawning(major.GetComponent<Chest>())) return false;' ''
                $selected = 'major'; $expected = 'major-hp-during-animation-waits'
            }
            'instance-lookup-lost' {
                $changedProduct = Replace-Once $changedProduct 'return state.bossRewardChestInstance;' 'return null;'
                $selected = 'shifted'; $expected = 'shifted-instance-source-lookup'
            }
            'origin-lost' {
                $changedBoss = Replace-Once $changedBoss 'RewardManager rewards = GameManager.Instance.RewardManager;' 'position = chest.transform.position; RewardManager rewards = GameManager.Instance.RewardManager;'
                $selected = 'shifted'; $expected = 'shifted-preserves-spawn-origin'
            }
            'coop-lock-lost' {
                $changedBoss = Replace-Once $changedBoss 'coop ? (bool)AccessTools.Field(typeof(Chest), "m_cachedLockedState").GetValue(chest) : chest.IsLocked' 'chest.IsLocked'
                $selected = 'coop'; $expected = 'coop-birth-retains-original-lock'
            }
        }
        Write-Scratch 'BossProduct.cs' $changedBoss
        Write-Scratch 'SelectedProduct.cs' $changedProduct
        $exe = Join-Path $output "$variant.exe"; $scratch.Add($exe)
        $arguments = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5','/optimize-',
            '/r:System.dll','/r:System.Core.dll',('/r:"{0}"' -f (Join-Path $output '0Harmony.dll')),
            ('/r:"{0}"' -f (Join-Path $output 'Mono.Cecil.dll')),('/out:"{0}"' -f $exe)) +
            @('BossProduct.cs','SelectedProduct.cs','NativeSelected.cs','BossRewardChestFixture.cs','BossRewardChestTests.cs' | ForEach-Object { '"{0}"' -f (Join-Path $output $_) })
        $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $output "$variant-compile.log") -RedirectStandardError (Join-Path $output "$variant-compile.err.log")
        $processes.Add($compile); $compile.WaitForExit()
        $compileLog = [IO.File]::ReadAllText((Join-Path $output "$variant-compile.log"))
        $run = [ordered]@{ variant=$variant; case=$selected; compileExit=$compile.ExitCode; testExit=$null; status='COMPILE_FAILED'; expectedFailure=$expected }
        $report.runs += ,$run
        if ($compile.ExitCode -ne 0) { Write-Output $compileLog; throw "Compile failed: $variant" }
        $assemblyPath = Join-Path $gameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'
        $test = Start-Process -FilePath $exe -ArgumentList @($selected,('"{0}"' -f $assemblyPath)) -WorkingDirectory $output -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $output "$variant-run.log") -RedirectStandardError (Join-Path $output "$variant-run.err.log")
        $processes.Add($test); $test.WaitForExit(); $run.testExit = $test.ExitCode
        $log = [IO.File]::ReadAllText((Join-Path $output "$variant-run.log")); Write-Output $log
        $summary = [regex]::Match($log, '(?m)^BOSS-REWARD-CHEST cases=(\d+) checks=(\d+) failures=(\d+) errors=(\d+)\r?$')
        if (!$summary.Success) { throw "Missing summary: $variant" }
        $run.cases = [int]$summary.Groups[1].Value; $run.checks = [int]$summary.Groups[2].Value
        $run.failures = [int]$summary.Groups[3].Value; $run.errors = [int]$summary.Groups[4].Value
        $run.status = if ($run.errors -ne 0 -or $run.cases -eq 0) { 'ERROR' }
            elseif ($variant -eq 'none') { if ($test.ExitCode -eq 0 -and $run.failures -eq 0) { 'PASS' } else { 'FAIL' } }
            elseif ($report.runs[0].status -eq 'PASS' -and $test.ExitCode -eq 1 -and $log -match "(?m)^FAIL [^\r\n]*: $expected\r?$") { 'NEGATIVE_CONTROL_DETECTED' }
            else { 'NEGATIVE_CONTROL_INVALID' }
        if ($variant -eq 'none' -and $run.status -ne 'PASS') { break }
    }
    $report.status = if (@($report.runs | Where-Object { $_.status -notin @('PASS','NEGATIVE_CONTROL_DETECTED') }).Count) { 'FAIL' } else { 'PASS' }
} catch { $failure = $_; $report.status = 'ERROR'; $report.runnerError = $_.Exception.Message }
finally {
    try {
        foreach ($process in $processes) { if (!$process.HasExited) { throw 'Owned process still running.' } }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'Output has live consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Scratch outside owned output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch ownership/type changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED'; $report.cleanupError = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "BOSS_REWARD_CHEST_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
