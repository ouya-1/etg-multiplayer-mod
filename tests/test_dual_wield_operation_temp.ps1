#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('DualWield', 'Presentation', 'ChargeStats', 'ContinuousMuzzle', 'MeleePhase')][string]$Suite = 'DualWield',
    [string]$NativeModuleSource,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$ParserDirectory = $PSHOME,
    [switch]$CandidateOnly,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath($SourceRoot)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = $(if ($Suite -eq 'ContinuousMuzzle') { 1113 } elseif ($Suite -eq 'ChargeStats') { 1060 } else { 1050 })
    suite = $Suite; status = 'INCOMPLETE'; sourceHead = $null
    baseline = $(if ($Suite -eq 'ContinuousMuzzle') { '8a3a41f7f6317a4f28bbbdddc7c48d9a1c3f27ce' } elseif ($Suite -eq 'ChargeStats') { 'b36e61bd' } else { 'cc9011c7' })
    sourceMode = 'CURRENT_WORKTREE_FILES'; nativeExecution = $false; window = 'NOT_USED'
    candidateOnly = $CandidateOnly.IsPresent
    boundary = 'DualWield extracts complete footer writer/reader, phase/operation, queue/drain/scene capture, operation ingest and reload casing scheduler/iterator. Unity state, database, coroutine clock, mounts and debris calls are models. Presentation reuses its existing member list and fixture assertions without invoking its historical runner; full PastSceneWire/Protocol/ReliableStream sources supply types, while Past view flags default to None and ghost material restore is an untested no-op boundary. Native input/cooldown, pose envelope, pixels, charged modules, Past behavior and full plugin build are not tested.'
    commands = @(); runs = @(); cleanup = 'NOT_ATTEMPTED'
}
$exitCode = 1
$expectedFailures = @(
    'twin-secondary-fire-keeps-primary-operation', 'twin-secondary-fire-no-second-schedule',
    'twin-secondary-fire-keeps-reload-window', 'twin-secondary-fire-no-second-six-shells',
    'fire-drain-keeps-secondary-operation', 'later-secondary-edge-keeps-primary-operation',
    'scene-capture-keeps-secondary-operation', 'primary-wrap-keeps-other-hand', 'secondary-wrap-keeps-other-hand'
)
$expectedChecks = @(
    'twin-footer-native-phases', 'twin-first-reload-schedules-once', 'twin-first-six-shells-before-next-click',
    'twin-secondary-fire-keeps-primary-operation', 'twin-secondary-edge-without-primary-edge',
    'twin-secondary-fire-no-second-schedule', 'twin-secondary-fire-keeps-reload-window',
    'twin-secondary-fire-no-second-six-shells', 'twin-stable-footer-does-not-reschedule', 'twin-idle-closes-reload',
    'twin-new-primary-reload-schedules-again', 'twin-new-primary-reload-emits-six',
    'fire-drain-advances-primary', 'fire-drain-keeps-secondary-operation',
    'later-secondary-edge-keeps-primary-operation', 'later-secondary-edge-advances-own-operation',
    'scene-capture-advances-primary', 'scene-capture-keeps-secondary-operation', 'scene-during-reload-keeps-both-operations',
    'primary-wrap-skips-zero', 'primary-wrap-keeps-other-hand', 'primary-stable-after-wrap',
    'secondary-wrap-skips-zero', 'secondary-wrap-keeps-other-hand', 'secondary-stable-after-wrap'
)
if ($Suite -eq 'ChargeStats') {
    $result.boundary = 'Actual stats collection, report build/accept, snapshot build/handle, table and complete primary charge consumer. External native ProjectileModule.GetChargeProjectile is extracted unchanged only into TEMP. Unity, GetStatValue, installed Turbo modifier/field lookup, resource data, VFX endpoints and connection-slot dispatch are modeled; transport is direct byte delivery. Candidate uses 21 stats; pre-491 baseline retains 20 stats and existing charge behavior. No enemy-speed Harmony getter, native Gun clock/input, real resource spawn, pixels, stat recalculation or GC/FPS claim.'
    $expectedChecks = @('charge-old-indices-preserved', 'charge-stat25-appended', 'charge-enemy-speed-appended',
        'charge-actual-collect-final-value', 'charge-collect-normalized-enemy-speed',
        'charge-uplink-113-count21', 'charge-host-uses-connection-slot', 'charge-snapshot-109-per-row',
        'charge-snapshot-mirrors-final-value', 'charge-rejects-old-uplink-shape', 'charge-rejects-old-snapshot-shape',
        'charge-rejects-20-stat-uplink', 'charge-rejects-20-stat-snapshot', 'charge-enemy-speed-does-not-change-clock',
        'charge-nonfinite-boundary-rejected', 'charge-transport-does-not-recalculate',
        'charge-training-before-threshold', 'charge-training-reaches-at-half-second',
        'charge-training-uses-resource-pool-clone', 'charge-stable-level-spawns-once', 'charge-no-table-default-one',
        'charge-zero-keeps-zero-clock', 'charge-other-slots-do-not-change-primary', 'charge-slot-two-uses-own-final-value',
        'charge-new-mirror-value-updates-live-clock', 'charge-phase-release-retires', 'charge-new-operation-starts-zero',
        'charge-stats-reset-restores-default')
    $expectedFailures = @('charge-enemy-speed-appended', 'charge-actual-collect-final-value',
        'charge-collect-normalized-enemy-speed', 'charge-uplink-113-count21', 'charge-snapshot-109-per-row',
        'charge-snapshot-mirrors-final-value', 'charge-rejects-20-stat-uplink', 'charge-rejects-20-stat-snapshot')
}
if ($Suite -eq 'ContinuousMuzzle') {
    $result.boundary = 'Actual footer writer/reader, descriptor build/ingest, primary visual, continuous Tick/Start/Retire, pool-wrapper construction, RemotePoseFresh and prune/dispose. Model inputs represent 595 two Beam modules, continuous=true and Single normal pool. Unity objects, native VFX spawning/animation, Wwise and packet transport are boundaries; no eight-frame loop or pixel claim. After actual freshness expires the harness removes the body and invokes actual prune, without pretending to execute TickGhosts. Captured flags enter as accepted footer bytes; capture hooks and replay ownership are covered elsewhere. Existing operation-bookkeeping, other presentation and coroutine stubs retain their declared boundaries.'
    $result.regression = '861a2ee49cac4828c5a94910261d41d8c7451be2'
    $expectedChecks = @(
        'continuous-595-two-beams-single-pool-edge', 'continuous-missed-first-edge-state-recovers',
        'continuous-late-descriptor-state-recovers', 'continuous-flags3-repeat-draw-keeps-current-fire',
        'continuous-stale-body-same-op-state-recovers', 'continuous-same-edge-body-rebuild-restores-only-vfx',
        'continuous-captured-late-latches-after-bit-clears', 'continuous-captured-without-edge-survives-body-rebuild',
        'continuous-captured-edge-survives-body-rebuild',
        'continuous-new-op-clears-captured-state', 'continuous-new-captured-op-retires-old-before-latch',
        'continuous-active-vfx-missing-pool-recovers', 'continuous-state-repeats-do-not-create-or-count',
        'continuous-late-edge-keeps-vfx-pool-silent', 'continuous-empty-edge-keeps-existing-pool-without-noeffect',
        'continuous-current-idle-retires-once', 'continuous-old-op-stop-cannot-retire-current',
        'continuous-origin-revocation-retires', 'continuous-operation-wrap-restores-state',
        'continuous-no-native-resource-state-silent', 'continuous-ordinary-state-silent',
        'continuous-noncontinuous-beam-state-silent', 'continuous-null-pool-state-silent',
        'continuous-none-pool-state-silent', 'continuous-null-groups-state-silent',
        'continuous-empty-groups-state-silent', 'continuous-empty-complexes-state-silent'
    )
    $expectedFailures = @(
        'continuous-missed-first-edge-state-recovers', 'continuous-late-descriptor-state-recovers',
        'continuous-flags3-repeat-draw-keeps-current-fire', 'continuous-stale-body-same-op-state-recovers',
        'continuous-same-edge-body-rebuild-restores-only-vfx', 'continuous-captured-late-latches-after-bit-clears',
        'continuous-captured-without-edge-survives-body-rebuild', 'continuous-new-op-clears-captured-state',
        'continuous-new-captured-op-retires-old-before-latch', 'continuous-active-audio-missing-pool-recovers',
        'continuous-state-repeats-do-not-create-or-count', 'continuous-late-edge-adds-audio-keeps-pool',
        'continuous-empty-edge-keeps-existing-pool-without-noeffect', 'continuous-operation-wrap-restores-state'
    )
    $regressionFailures = @(
        'continuous-empty-edge-keeps-existing-pool-without-noeffect', 'continuous-no-native-resource-state-silent',
        'continuous-audio-only-state-preserves-emitter-and-counts',
        'continuous-ordinary-state-silent', 'continuous-noncontinuous-beam-state-silent',
        'continuous-null-pool-state-silent', 'continuous-none-pool-state-silent',
        'continuous-null-groups-state-silent', 'continuous-empty-groups-state-silent',
        'continuous-empty-complexes-state-silent'
    )
}
if ($Suite -eq 'MeleePhase') {
    $result.issue = 1323
    $result.baseline = '1096cf83'
    $result.boundary = 'Actual complete footer writer/reader and SlashPhase/operation methods. Unity animator, equipment and clock are scalar models from the existing dual-wield fixture. No native input, resource, network or pixel execution.'
    $expectedChecks = @('melee-idle', 'melee-legal', 'melee-repeat-operation', 'melee-short-tail',
        'melee-expired', 'melee-same-id-other-gun', 'melee-nonsword-return', 'melee-empty-return',
        'melee-new-playing-gun-refresh', 'melee-reload', 'melee-throw-prep', 'melee-thrown',
        'melee-missing-animator-return', 'melee-missing-clip-return', 'melee-next-swing',
        'melee-native-reload-animation', 'melee-reload-end-clears-latch', 'melee-other-gun-clip-keeps-phase')
    $expectedFailures = @('melee-same-id-other-gun', 'melee-nonsword-return', 'melee-empty-return',
        'melee-new-playing-gun-refresh', 'melee-reload', 'melee-throw-prep', 'melee-thrown',
        'melee-missing-animator-return', 'melee-missing-clip-return',
        'melee-native-reload-animation', 'melee-reload-end-clears-latch')
}
function Read-Source([string]$File, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $project $File)) }
    $lines = & git -C $project show ($Revision + ':' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision/$File" }
    return $lines -join "`n"
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Extract-Product([hashtable]$Members, [string]$Control, [string]$Revision) {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.Globalization; using System.Text; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in ($Members.Keys | Sort-Object)) {
        $text = Read-Source ('src/' + $file) $Revision
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $available = @($root.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($requested in $Members[$file]) {
            $name = $requested.TrimStart('?')
            $nodes = @($available | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -eq 0 -and $requested.StartsWith('?')) { continue }
            if ($nodes.Count -eq 0) { throw "Missing product member: $Control/$file/$name" }
            foreach ($node in $nodes) {
                if (-not $seen.Add($node.Span.Start)) { continue }
                $pieces.Add($text.Substring($node.Span.Start, $node.Span.Length))
                $spans.Add([ordered]@{control=$Control;file=$file;member=$name;
                    line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
            }
        }
    }
    $pieces.Add('} }')
    return Write-Generated "$Control-product.cs" ($pieces -join "`n")
}
function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        $outputPath = Join-Path $Out "$Name.stdout.log"
        $errorPath = Join-Path $Out "$Name.stderr.log"
        [IO.File]::WriteAllText($outputPath, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorPath, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{name=$Name;program=$Program;arguments=$Arguments;exitCode=$commandExit;
        timedOut=$timedOut;stdout=$outputPath;stderr=$errorPath}
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not a behavioral negative control." }
    return $record
}
try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve HEAD.' }
    $result.baseline = & git -C $project rev-parse --verify ($result.baseline + '^{commit}')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve the selected baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $model = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WeaponPresentationTests.cs'))
    if ($Suite -eq 'ChargeStats') {
        if (-not $NativeModuleSource) { throw 'ChargeStats requires the external native ProjectileModule.cs path.' }
        $result.nativeModuleSource = (Resolve-Path -LiteralPath $NativeModuleSource).Path
        $nativeText = [IO.File]::ReadAllText($result.nativeModuleSource)
        $nativeRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeText).GetRoot()
        $nativeMethods = @($nativeRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'ProjectileModule' -and $_.Identifier.ValueText -ceq 'GetChargeProjectile'
        })
        $modelRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $stubMethods = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'ProjectileModule' -and $_.Identifier.ValueText -ceq 'GetChargeProjectile'
        })
        $players = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PlayerController'
        })
        $charges = @($modelRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'ProjectileModule' -and $_.Identifier.ValueText -ceq 'ChargeProjectile'
        })
        if ($nativeMethods.Count -ne 1 -or $stubMethods.Count -ne 1 -or $players.Count -ne 1 -or $charges.Count -ne 1) {
            throw 'Expected one native selector and its fixture boundaries.'
        }
        $nativeMethod = $nativeText.Substring($nativeMethods[0].Span.Start, $nativeMethods[0].Span.Length)
        $edits = @(
            @{start=$stubMethods[0].Span.Start;length=$stubMethods[0].Span.Length;text=$nativeMethod},
            @{start=$players[0].OpenBraceToken.Span.End;length=0;text="`n    public PlayerStats stats; public StatModifier m_turboEnemyBulletModifier;"},
            @{start=$charges[0].OpenBraceToken.Span.End;length=0;text="`n        public float ChargeTime;"}
        )
        foreach ($edit in ($edits | Sort-Object start -Descending)) {
            $model = $model.Remove($edit.start, $edit.length).Insert($edit.start, $edit.text)
        }
        $spans.Add([ordered]@{control='all';file=$result.nativeModuleSource;member='ProjectileModule.GetChargeProjectile';
            line=$nativeMethods[0].GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    }
    if ($Suite -in @('DualWield', 'MeleePhase')) {
        $members = @{
            'EtgMultiplayerWeapons.cs' = @(
                'NoRemoteGun','WeaponSecondaryBlockSize','WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryOffset','?WeaponMuzzleOverrideOffset',
                'WeaponPhaseOffset','OverrideColorOffset','FlatColorOffset','PhaseIdle','PhaseThrowPrep',
                'HandOffsetScale','WriteQuantised','ReadQuantised','RemoteSecondarySample','remoteSecondarySamples',
                'RemoteGunOperation','remoteGunOperations','GunVisualResource','RemoteGunFireSampleWindow',
                'remoteGunOperationSegments','remoteGunReloadWindows','remoteGunFooterMisses',
                'lastLocalGunId','lastLocalGunCollection','localGunSwitches','localEquipmentRevision','lifeOrbStateBits',
                'lastLocalSecondaryGunId','lastLocalSecondaryBaseSprite','lastLocalSecondaryCollectionHash',
                'lastLocalSecondaryContentHash','lastLocalSecondaryClipCount','lastLocalSecondaryPresent',
                'localSecondarySwitches','secondaryPresenceSamples','secondaryFooterMisses','remoteSecondarySamplesReceived',
                'descriptorResendAt','localOperationId','?localSecondaryOperationId','?ShadowShotBit','?ShadowShotPulse','?primaryShot','lastLocalPhase','lastSecondaryPhase',
                'lastBuiltWeaponDescriptor','WeaponDescriptorSize','WeaponDescriptorKindGun',
                'gunSwitchedThisSample','localPhaseStartedAt','UpdateOperation','WriteWeaponFooter','IngestWeaponFooter',
                '?LogWeaponFailure','?weaponFailureLogAt','?ShipAimAngleField',
                'WeaponFooterValid','GunPhase','GunStateFlags','GunInHand','SlashPhase','SlashLatchSeconds',
                'localSwordAnimWasPlaying','localSlashLatchUntil','localSlashUnobservableLogged','?localSwordGun',
                'LocalFlatColor','CollectionHash','GunContentHash','WeaponOwnerForSlot',
                'IngestRemoteGunOperation','BeginRemoteGunOperation','CloseRemoteGunReload','ResolveRemoteGunFire',
                'RemoteGunReloadDuration','StartRemoteReloadCasings','RemoteReloadCasingRoutine','RemoteReloadRoutineCurrent',
                'remoteReloadPeer','remoteReloadLastOp','RemoteReloadLog','RemoteReloadLogLimit','RemoteReloadLogSeconds',
                'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells',
                'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagShotCountMask',
                'GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical','GunVfxReloadNormal','GunVfxReloadEmpty',
                'GunVfxLifeOrbRelease','FlagLifeOrbRelease','?GunVfxFireOverride','?gunVfxOverrideAddress','GunVfxEventQueueCapacity','GunVfxEventsPerSample',
                'GunVfxEvent','gunVfxEvents','QueueGunVfxEvent','DrainGunVfxEvents','gunVfxCaptured','gunVfxDropped','gunVfxOverCap',
                'ReloadSceneSpawnPending','ReloadSceneDigPending','QueueReloadSceneEvent','ReloadSceneCaseFor','ReloadSceneLogLimit',
                'reloadScenePendingGun','reloadScenePendingBits','reloadSceneCaptured','reloadSceneDeferred',
                'reloadSceneCoalesced','reloadScenePendingDropped','reloadSceneDropped','reloadSceneLogs'
            )
            'EtgMultiplayerPlayerShots.cs' = @('RemoteGunClipFps')
        }
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model).GetRoot()
        $modelPieces = @($root.Usings | ForEach-Object { $_.ToString() })
        $modelPieces += @($root.Members | Where-Object {
            -not ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'EtgMultiplayer')
        } | ForEach-Object { $_.ToFullString() })
        $modelPath = Write-Generated 'NativeModels.cs' ($modelPieces -join "`n")
        $fixturePath = Write-Generated 'DualWieldOperationTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DualWieldOperationTests.cs')))
        $fixtures = @($modelPath, $fixturePath)
        $mainType = 'DualWieldOperationTests'
        $controls = @('candidate', 'baseline')
        if ($Suite -eq 'MeleePhase') {
            $fixtures += Write-Generated 'MeleePhaseTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MeleePhaseTests.cs')))
            $mainType = 'MeleePhaseTests'
        }
    } else {
        $tokens = $null
        $parseErrors = $null
        $runnerAst = [Management.Automation.Language.Parser]::ParseFile(
            (Join-Path $PSScriptRoot 'test_weapon_presentation.ps1'), [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count -ne 0) { throw 'Cannot parse the presentation member list.' }
        $assignment = @($runnerAst.FindAll({ param($node)
            $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -ceq '$members'
        }, $true))
        if ($assignment.Count -ne 1) { throw 'Expected one presentation member list.' }
        $tables = @($assignment[0].Right.FindAll({ param($node)
            $node -is [Management.Automation.Language.HashtableAst]
        }, $true))
        if ($tables.Count -ne 1) { throw 'Expected a literal presentation member table.' }
        $members = $tables[0].SafeGetValue()
        $members['EtgMultiplayerWeapons.cs'] += @('?ShipAimAngleField','?ToWireGunId','?FromWireGunId')
        $members['EtgMultiplayerMod.cs'] += '?Instance'
        $members['EtgMultiplayerShadowPlayer.cs'] = @('?EffectiveGunPickupId','?transformedGunTargetIds','?IsLocalTrickGunAlternate','?localTrickGunAlternate')
        $members['EtgMultiplayerGunPresentation.cs'] += '?remoteSuckTick'
        if ($Suite -eq 'ChargeStats') {
            $members['EtgMultiplayerStats.cs'] += @('CollectLocalStatValues','BuildPlayerStatsPacket','AcceptPlayerStats',
                'BuildPlayerStatsSnapshot','HandlePlayerStatsSnapshot','LocalStatsSlot','SameStatistics','ResetPlayerStatsSession',
                'PlayerStatsMaxRecordsPerPacket','statsSnapshotSlots','statsSnapshotValues','statsSnapshotTimer',
                'statsSendTimer','statsSnapshotRevision','statsSnapshotRows','statsMirrorScratch','hasStatsSnapshot',
                'statsBaselineSent','statsDirty','statsReportsSent','statsSlotMismatch','statsSelfDrift',
                '?statsReportOwners','?statsFloor','?statsDiagRepeatAt','?RefreshPlayerStatsFloor')
        }
        $protocol = Read-Source 'src/EtgMultiplayerProtocol.cs' ''
        $wire = [regex]::Match($protocol, 'public const byte Revision = (\d+);')
        if (-not $wire.Success) { throw 'Cannot read wire revision.' }
        $fixtures = @(Write-Generated 'WeaponPresentationTests.cs' ($model.Replace('/* REVISION */121', $wire.Groups[1].Value)))
        foreach ($name in @('WeaponDescriptorTests.cs', 'WeaponPresentationTickTests.cs')) {
            $fixtures += Write-Generated $name ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $name)))
        }
        foreach ($name in @('EtgMultiplayerPastSceneWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs')) {
            $fixtures += Write-Generated $name (Read-Source ('src/' + $name) '')
        }
        $mainType = 'EtgMultiplayer.EtgMultiplayerPlugin'
        $controls = @('candidate')
        if ($Suite -eq 'ChargeStats') {
            $fixtures += Write-Generated 'ChargeStatsTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ChargeStatsTests.cs')))
            $mainType = 'EtgMultiplayer.ChargeStatsEntry'
            $controls += 'baseline'
        } elseif ($Suite -eq 'ContinuousMuzzle') {
            $fixtures += Write-Generated 'ContinuousMuzzleTests.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ContinuousMuzzleTests.cs')))
            $mainType = 'EtgMultiplayer.ContinuousMuzzleEntry'
            $controls += @('baseline', 'regression')
        }
    }
    if ($CandidateOnly) { $controls = @('candidate') }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in $controls) {
        $revision = if ($control -eq 'baseline') { $result.baseline } elseif ($control -eq 'regression') { $result.regression } else { '' }
        $product = Extract-Product $members $control $revision
        $controlFixtures = @($fixtures) + (Write-Generated "$control-ProjectileWire.cs" (Read-Source 'src/EtgMultiplayerProjectileWire.cs' $revision))
        $controlChecks = $expectedChecks
        if ($Suite -eq 'ContinuousMuzzle' -and $control -ne 'candidate') {
            $controlFixtures = @($controlFixtures | Where-Object { [IO.Path]::GetFileName($_) -ne 'ContinuousMuzzleTests.cs' })
            $controlFixtures += Write-Generated "$control-ContinuousMuzzleTests.cs" (Read-Source 'tests/ContinuousMuzzleTests.cs' 'b245760cb5c4e2a48d1832547f32e4a3a26c0283')
            $controlChecks = @($expectedChecks | ForEach-Object {
                $_.Replace('continuous-active-vfx-missing-pool-recovers', 'continuous-active-audio-missing-pool-recovers').Replace('continuous-late-edge-keeps-vfx-pool-silent', 'continuous-late-edge-adds-audio-keeps-pool')
            }) + @('continuous-audio-only-state-preserves-emitter-and-counts')
        }
        if ($Suite -notin @('DualWield', 'MeleePhase')) {
            $controlFixtures += Write-Generated "$control-StatsWire.cs" (Read-Source 'src/EtgMultiplayerStatsWire.cs' $revision)
        }
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        $arguments = @('/nologo','/noconfig','/utf8output','/codepage:65001','/langversion:5',"/main:$mainType","/out:$exe",
            "/reference:$(Join-Path $framework 'System.dll')","/reference:$(Join-Path $framework 'System.Core.dll')",$product) + $controlFixtures
        if ($Suite -eq 'ContinuousMuzzle') { $arguments += '/define:CONTINUOUS_MUZZLE' }
        $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
        if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $run = Invoke-Recorded "$control-test" $exe @()
        $lines = @(Get-Content -LiteralPath $run.stdout)
        $lines | Write-Host
        $prefix = if ($Suite -eq 'MeleePhase') { 'MELEE_PHASE' } elseif ($Suite -eq 'DualWield') { 'DUAL_WIELD_OPERATION' } elseif ($Suite -eq 'ChargeStats') { 'CHARGE_STATS' } elseif ($Suite -eq 'ContinuousMuzzle') { 'CONTINUOUS_MUZZLE' } else { 'WEAPON' }
        $summary = @($lines | Where-Object { $_ -match "^$prefix " })
        if ($summary.Count -ne 1) { throw "$control did not finish." }
        $pattern = if ($Suite -eq 'DualWield') {
            '^DUAL_WIELD_OPERATION checks=(\d+) failures=(\d+) errors=(\d+) native=false$'
        } else { "^$prefix checks=(\d+) failures=(\d+) nativeUnityExecution=false$" }
        $match = [regex]::Match($summary[0], $pattern)
        if (-not $match.Success) { throw "$control invalid summary." }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' })
        $failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
        $errors = @($lines | Where-Object { $_ -match '^(ERROR|CASE_ERROR) ' })
        $result.runs += [ordered]@{control=$control;exitCode=$run.exitCode;checks=[int]$match.Groups[1].Value;failures=$failures;errors=$errors}
        if ($errors.Count -ne 0 -or $outcomes.Count -eq 0 -or
            [int]$match.Groups[1].Value -ne $outcomes.Count -or [int]$match.Groups[2].Value -ne $failures.Count) {
            throw "$control incomplete or erroneous execution."
        }
        if ($Suite -in @('DualWield', 'ChargeStats', 'ContinuousMuzzle', 'MeleePhase')) {
            $names = @($outcomes | ForEach-Object { $_.Substring(5) })
            if (($Suite -eq 'DualWield' -and [int]$match.Groups[3].Value -ne 0) -or $outcomes.Count -ne $controlChecks.Count -or
                @(Compare-Object ($controlChecks | Sort-Object) ($names | Sort-Object)).Count -ne 0) {
                throw "$control did not execute the exact check set."
            }
        } elseif ($Suite -eq 'Presentation' -and $outcomes.Count -ne 106) {
            throw 'Presentation did not execute all 106 checks.'
        }
        if ($control -in @('baseline', 'regression')) {
            $controlFailures = if ($control -eq 'regression') { $regressionFailures } else { $expectedFailures }
            if ($run.exitCode -ne 1 -or $failures.Count -ne $controlFailures.Count -or
                @(Compare-Object ($controlFailures | Sort-Object) ($failures | Sort-Object)).Count -ne 0) {
                throw "$control did not fail at exactly the target assertions."
            }
        } elseif ($run.exitCode -ne 0 -or $failures.Count -ne 0) { throw 'Candidate failed.' }
    }
    $result.status = 'PASS_OFFLINE'
    $exitCode = 0
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escapes TEMP child.' }
        Assert-PlainAncestors $Out
        $directory = Get-Item -LiteralPath $Out -Force
        if (-not $directory.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
            throw 'Output owner or type changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($path in $generated) {
                    if ($candidateProcess.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Generated outputs still have live consumers.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup path escapes output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) {
                throw 'Generated file owner or type changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_AND_EXECUTABLES; RETAINED_LOGS_SPANS_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    if ($canWriteResult) {
        foreach ($name in @('spans.json','result.json')) {
            if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw 'Evidence output unexpectedly exists.' }
        }
        $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 8
}
exit $exitCode
