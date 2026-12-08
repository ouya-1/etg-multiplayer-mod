#requires -Version 7.0
param(
    [string]$OutputDirectory,
    [string]$BaselineRevision,
    [ValidateSet('Batch', 'ReloadSceneDedupe', 'ChargeMuzzle')][string]$Suite = 'Batch',
    [switch]$ArbitrationDelta,
    [string]$NativeSourceDirectory,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
if ($ArbitrationDelta) {
    if ($PSBoundParameters.ContainsKey('Suite') -and $Suite -ne 'ChargeMuzzle') {
        throw 'ArbitrationDelta uses the ChargeMuzzle extraction only.'
    }
    if ($BaselineRevision) { throw 'ArbitrationDelta runs only the current candidate.' }
    $Suite = 'ChargeMuzzle'
    $BaselineRevision = ''
} elseif (-not $PSBoundParameters.ContainsKey('BaselineRevision')) {
    $BaselineRevision = if ($Suite -eq 'ChargeMuzzle') { '3333de2a' } elseif ($Suite -eq 'ReloadSceneDedupe') { '9bcf6f20' } else { 'a1bf5cd9' }
}
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-gun-vfx-batch-' + [Guid]::NewGuid().ToString('N'))
}
if (-not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh TEMP child.' }
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $run)
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$runOwner = (Get-Acl -LiteralPath $run).Owner
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = $(if ($Suite -eq 'ChargeMuzzle') { 1078 } elseif ($Suite -eq 'ReloadSceneDedupe') { 1041 } else { 1029 })
    suite = $Suite; arbitrationDelta = [bool]$ArbitrationDelta
    status = 'incomplete'; baseline = $BaselineRevision; nativeExecution = $false; runs = @()
    boundary = 'Actual queue/drain, operation flags, exact placed-visual publication statements, replay dedup, pool/count selection, reload scene dispatch, Spawn/Dig entry methods and pose gate. Footer field transport, captured scene pending bits, Unity pools/resources/anchors, lease lookup, LifeOrb/child effects and scene coroutines are fixtures. Scene counters measure scheduling only. No game execution or pixel acceptance.'
}
$muzzleChecks = @('muzzle-pose-layout-91','muzzle-footprint-offset-74','muzzle-secondary-offset-56',
    'muzzle-native-override-wins-final-critical','muzzle-capture-override-flags','muzzle-footer-address-274',
    'muzzle-replay-db-override','muzzle-replay-held-anchor','muzzle-repeated-draw-once','muzzle-replay-scope-not-recaptured',
    'muzzle-hash-excludes-whole-footer','muzzle-hash-excludes-new-address','muzzle-address-only-same-seq-rejected',
    'muzzle-hash-still-includes-room','muzzle-footprint-exact-length','muzzle-unknown-address-drops',
    'muzzle-canonical-alternate-after-null','muzzle-canonical-final-after-duplicate','muzzle-charge-index-preserved',
    'muzzle-equivalent-first-match','muzzle-duct-tape-candidate','muzzle-current-before-merged',
    'muzzle-no-whole-database-search','muzzle-address-batches-stay-separate','muzzle-same-address-count-batch',
    'muzzle-new-seq-address-changes-fire-token','muzzle-normal-footer-clears-address',
    'muzzle-config-resource','muzzle-config-orphaned','muzzle-config-attached','muzzle-config-persists',
    'muzzle-config-uses-height','muzzle-config-height','muzzle-config-alignment','muzzle-config-destructible',
    'muzzle-config-type','muzzle-config-groups-null','muzzle-config-groups-empty','muzzle-config-effects-null',
    'muzzle-config-effects-empty','muzzle-config-group-order','muzzle-config-effect-order',
    'muzzle-274-used-properties48-not-charge-vfx','muzzle-274-end-below-threshold-no-event',
    'muzzle-274-end-second-module-effects-reachable','muzzle-274-end-canonical-274-1-0','muzzle-274-end-replays-override')
$muzzleFailures = @($muzzleChecks | Where-Object { $_ -notin @('muzzle-secondary-offset-56',
    'muzzle-native-override-wins-final-critical','muzzle-repeated-draw-once','muzzle-hash-excludes-whole-footer',
    'muzzle-hash-still-includes-room','muzzle-footprint-exact-length',
    'muzzle-274-used-properties48-not-charge-vfx','muzzle-274-end-below-threshold-no-event',
    'muzzle-274-end-second-module-effects-reachable') })
$muzzleExpectedChecks = if ($ArbitrationDelta) {
    @('muzzle-arbitration-four-captures-then-scene',
        'muzzle-arbitration-release-before-override', 'muzzle-arbitration-release-after-override')
} else { $muzzleChecks }
function Read-Source([string]$Relative, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $text = git -C $project show "${Revision}:$Relative"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $Relative" }
    return $text -join "`n"
}
function Read-Member([string]$Source, [string]$Class, [string]$Name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -cne $Class) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "Expected one $Class.$Name" }
    return $nodes[0]
}
function Read-Statement([object]$Method, [string]$Prefix, [switch]$Optional) {
    $nodes = @($Method.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.ToString().StartsWith($Prefix, [StringComparison]::Ordinal)
    })
    if ($Optional -and $nodes.Count -eq 0) { return '' }
    if ($nodes.Count -ne 1) { throw "Expected one statement $Prefix" }
    return $nodes[0].ToString()
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $names = @('RemoteGunVisual', 'RemoteGunVfxLease', 'GunVfxSpawnScope', 'gunVfxSpawnScope',
        'PhaseIdle', 'PhaseThrowPrep', 'localOperationId', 'FlagFireCaptured', 'FlagFinalPool', 'FlagCriticalPool',
        'FlagEmptyReload', 'FlagShotCountMask', 'GunVfxFireNormal', 'GunVfxFireFinal', 'GunVfxFireCritical',
        'GunVfxReloadNormal', 'GunVfxReloadEmpty', 'GunVfxReloadSceneSpawnOnReload', 'GunVfxReloadSceneShovelDig',
        'GunVfxLifeOrbRelease', 'FlagLifeOrbRelease', 'LifeOrbGunId', 'GunVfxFireOverride', 'gunVfxOverrideAddress',
        'GunVfxEventQueueCapacity', 'GunVfxEventsPerSample', 'GunVfxEvent', 'gunVfxEvents',
        'gunVfxCaptured', 'gunVfxDropped', 'gunVfxOverCap', 'gunVfxSpawned', 'gunVfxFinalSpawned',
        'gunVfxCriticalSpawned', 'gunVfxReloadSpawned', 'gunVfxEmptySpawned',
        'reloadScenePendingGun', 'reloadScenePendingBits', 'reloadSceneDeferred', 'reloadSceneDedup',
        'reloadSceneRecv', 'reloadSceneNoRef', 'reloadSceneHandoff', 'reloadSceneDropped', 'ReloadSceneSnapshot',
        'QueueGunVfxEvent', 'DrainGunVfxEvents', 'UpdateOperation', 'ReplayRemoteGunVfx', 'ReplayRemoteGunFire',
        'ReplayRemoteGunReload', 'GunVfxPoolUsable', 'ReplayRemoteReloadScene', 'ReloadSceneEventFresh',
        'ReplayRemoteReloadSceneSpawn', 'ReplayRemoteReloadSceneDig')
    if ($Suite -eq 'ChargeMuzzle') {
        $result.boundary = 'Actual native Gun.HandleEndGunShoot(volley), HandleSpecificEndGunShoot, HandleShootEffects and ProjectileModule.GetChargeProjectile/properties extracted unchanged only to TEMP, real Harmony pool postfix installed from the product installer statement, actual capture/classification/address mapping/queue/drain, exact primary footer event statements, RoomFootprintWire, pose hash/gate and replay consumer. Native input, runtime clock, DB/resources, transforms, pool spawn, lease lookup and end side effects are CLR models. No game execution, pixel acceptance, full footer body/descriptor/secondary behavior, random/sequential chosen-group equivalence or Planet residual claim.'
        if ($ArbitrationDelta) {
            $result.boundary = 'Delta only: four separate actual HandleShootEffects calls through the Harmony capture, then actual drain/footer fields/pose gate/replay and scene dispatch. Scene pending bits and LifeOrb release queue entries are synthetic inputs on the same held gun. Scene counters measure coroutine scheduling only. Release-before/after cases stop at actual drain/footer output; ReplayRemoteLifeOrb remains a no-op boundary and is not used as evidence. No claim of one native burst, real combined gun resources, release consumption or zero dig consumption; the existing LifeOrb suite covers its consumer. Original 47 checks and baseline are not executed.'
        }
        if (-not $NativeSourceDirectory) { throw 'ChargeMuzzle requires the external decompiled source directory.' }
        $names += @('WeaponFooterSize','WeaponFooterOffset','WeaponSecondaryBlockSize','WeaponSecondaryOffset',
            'WeaponMuzzleOverrideOffset','WeaponPhaseOffset','CaptureGunPoolCall','ClassifyGunVfxPool',
            'GunVfxChargeMuzzlePool','GunVfxChargeModulePool','TryGunVfxOverrideAddress','GunVfxPoolConfigurationEqual',
            'secondaryGunVfxEvents','QueueSecondaryGunVfxEvent')
        $nativePieces = [Collections.Generic.List[string]]::new()
        foreach ($entry in @(@('Gun','HandleShootEffects'), @('Gun','HandleSpecificEndGunShoot'), @('ProjectileModule','GetChargeProjectile'))) {
            $nativePath = Join-Path $NativeSourceDirectory ($entry[0] + '.cs')
            $nativeText = [IO.File]::ReadAllText($nativePath)
            $node = Read-Member $nativeText $entry[0] $entry[1]
            $nativePieces.Add('public partial class ' + $entry[0] + ' {' + $node.ToString() + '}')
        }
        $gunText = [IO.File]::ReadAllText((Join-Path $NativeSourceDirectory 'Gun.cs'))
        $gunTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($gunText).GetRoot()
        $endVolley = @($gunTree.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'HandleEndGunShoot' -and
            $_.ParameterList.Parameters[0].Type.ToString() -ceq 'ProjectileVolleyData'
        })
        if ($endVolley.Count -ne 1) { throw 'Expected actual End volley method.' }
        $nativePieces.Add('public partial class Gun {' + $endVolley[0].ToString() + '}')
        $moduleText = [IO.File]::ReadAllText((Join-Path $NativeSourceDirectory 'ProjectileModule.cs'))
        $nativePieces.Add('public partial class ProjectileModule {' +
            (Read-Member $moduleText 'ProjectileModule' 'ShootStyle').ToString() +
            (Read-Member $moduleText 'ProjectileModule' 'ChargeProjectileProperties').ToString() +
            'public partial class ChargeProjectile { public ChargeProjectileProperties UsedProperties;' +
            (Read-Member $moduleText 'ChargeProjectile' 'UsesOverrideMuzzleFlashVfxPool').ToString() +
            (Read-Member $moduleText 'ChargeProjectile' 'UsesVfx').ToString() +
            (Read-Member $moduleText 'ChargeProjectile' 'UsesAdditionalWwiseEvent').ToString() + '} }')
        $nativeSlice = Join-Path $run 'NativeMethods.cs'
        $generated.Add($nativeSlice)
        [IO.File]::WriteAllText($nativeSlice, "using System; using UnityEngine;`n" + ($nativePieces -join "`n"), [Text.UTF8Encoding]::new($false))
        $harmony = Join-Path $run '0Harmony.dll'
        foreach ($library in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
            $destination = Join-Path $run $library
            $generated.Add($destination)
            Copy-Item -LiteralPath (Join-Path $CoreDirectory $library) -Destination $destination
        }
    }
    $protocolNames = @('WireSessionKey', 'SourceTickCodec', 'RemotePoseGate', 'RemotePoseWatermark', 'PoseAcceptResult', 'PoseReject')
    $controls = @('candidate')
    if ($BaselineRevision) { $controls += 'baseline' }
    foreach ($control in $controls) {
        $revision = if ($control -eq 'baseline') { $BaselineRevision } else { '' }
        $source = Read-Source 'src/EtgMultiplayerWeapons.cs' $revision
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        $members = [Collections.Generic.List[string]]::new()
        foreach ($name in $names) {
            $nodes = @($syntax.DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -eq 0 -and $name -in @('GunVfxLifeOrbRelease', 'FlagLifeOrbRelease',
                'GunVfxFireOverride','gunVfxOverrideAddress','WeaponMuzzleOverrideOffset',
                'TryGunVfxOverrideAddress','GunVfxPoolConfigurationEqual')) { continue }
            if ($nodes.Count -ne 1) { throw "Expected one member $name" }
            $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        $members.Add((Read-Member $source 'EtgMultiplayerPlugin' 'NoRemoteGun').ToString())
        $shots = Read-Source 'src/EtgMultiplayerPlayerShots.cs' $revision
        $shotSyntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shots).GetRoot()
        $canonical = @($shotSyntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TryGunShotModule'
        })
        if ($canonical.Count -eq 1) { $members.Add($canonical[0].ToString()) }
        if ($Suite -eq 'ChargeMuzzle') {
            $installer = Read-Member $source 'EtgMultiplayerPlugin' 'InstallGunPresentationHooks'
            $poolHook = @($installer.Body.Statements | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] -and $_.ToString().Contains('"CaptureGunPoolCall"')
            })
            if ($poolHook.Count -ne 1) { throw 'Expected actual pool hook installation block.' }
            $members.Add('private void InstallMuzzleFixture(Harmony harmony) {' + $poolHook[0].ToString() + '}')
            $writer = Read-Member $source 'EtgMultiplayerPlugin' 'WriteWeaponFooter'
            $reader = Read-Member $source 'EtgMultiplayerPlugin' 'IngestWeaponFooter'
            $members.Add('private byte[] WriteMuzzleFooterFixture(Gun gunInHand, byte phase) { byte[] pkt = new byte[WeaponFooterOffset + WeaponFooterSize + RoomFootprintWire.Size]; byte phaseFlags = 0;')
            $members.Add((Read-Statement $writer 'phaseFlags |= DrainGunVfxEvents('))
            if ($writer.ToString().Contains('ProjectileWire.WriteUInt16(')) {
                $members.Add((Read-Statement $writer 'ProjectileWire.WriteUInt32(pkt, WeaponMuzzleOverrideOffset,'))
                $operationWrite = 'ProjectileWire.WriteUInt16(pkt, WeaponPhaseOffset + 1,'
            } else {
                $members.Add((Read-Statement $writer 'Array.Copy(BitConverter.GetBytes(gunVfxOverrideAddress),' -Optional))
                $operationWrite = 'Array.Copy(BitConverter.GetBytes(localOperationId), 0, pkt, WeaponPhaseOffset + 1,'
            }
            foreach ($prefix in @('pkt[WeaponPhaseOffset] =', $operationWrite, 'pkt[WeaponPhaseOffset + 3] =')) {
                $members.Add((Read-Statement $writer $prefix))
            }
            $members.Add('return pkt; } private void ReadMuzzleFooterFixture(Peer peer, byte[] data) {')
            foreach ($prefix in @('peer.remotePhase =', 'peer.remoteOperationId =', 'peer.remoteOperationFlags =')) {
                $members.Add((Read-Statement $reader $prefix))
            }
            $members.Add((Read-Statement $reader 'peer.remoteMuzzleOverrideAddress =' -Optional))
            $members.Add('}')
            $sessionSource = Read-Source 'src/EtgMultiplayerSession.cs' $revision
            foreach ($name in @('PayloadHash','PosePayloadHash')) {
                $members.Add((Read-Member $sessionSource 'EtgMultiplayerPlugin' $name).ToString())
            }
        }
        $publisher = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'UpdateRemotePrimaryGunVisual'
        })
        if ($publisher.Count -ne 1) { throw 'Expected one primary visual publisher.' }
        $statements = @($publisher[0].Body.Statements)
        $start = -1
        $end = -1
        for ($index = 0; $index -lt $statements.Count; $index++) {
            $statementText = $statements[$index].ToString()
            if ($statementText.StartsWith('visual.lastOperationId = peer.remoteOperationId;', [StringComparison]::Ordinal)) { $start = $index }
            if ($statementText.StartsWith('UpdateRemoteChargeVisual(', [StringComparison]::Ordinal)) { $end = $index - 1 }
        }
        if ($start -lt 0 -or $end -lt $start) { throw 'Cannot locate placed-visual publication slice.' }
        $publication = $source.Substring($statements[$start].Span.Start,
            $statements[$end].Span.End - $statements[$start].Span.Start)
        $members.Add("private void PublishPlacedGunForFixture(int slot, Peer peer, RemoteGunVisual visual) {`n" + $publication + "`n}")
        $protocolSource = Read-Source 'src/EtgMultiplayerProtocol.cs' $revision
        $protocolSyntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocolSource).GetRoot()
        $protocol = [Collections.Generic.List[string]]::new()
        foreach ($name in $protocolNames) {
            $nodes = @($protocolSyntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one protocol type $name" }
            $protocol.Add($protocolSource.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        $slice = Join-Path $run "$control-Slices.cs"
        $fixture = Join-Path $run "$control-Fixture.cs"
        $executable = Join-Path $run "$control-GunVfxBatch.exe"
        $generated.Add($slice)
        $generated.Add($fixture)
        $generated.Add($executable)
        $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GunVfxBatchTests.cs'))
        if ($Suite -eq 'ChargeMuzzle') {
            $field = Read-Member $fixtureText 'ChargeProjectile' 'UsesOverrideMuzzleFlashVfxPool'
            $fixtureText = $fixtureText.Remove($field.Span.Start, $field.Span.Length)
            $shootStyle = Read-Member $fixtureText 'ProjectileModule' 'ShootStyle'
            $fixtureText = $fixtureText.Remove($shootStyle.Span.Start, $shootStyle.Span.Length)
        }
        $operationMethod = @($syntax.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq 'UpdateOperation'
        })
        if ($operationMethod.Count -ne 1) { throw 'Expected one UpdateOperation method.' }
        if ($operationMethod[0].ParameterList.Parameters.Count -eq 4) {
            $fixtureText = $fixtureText.Replace('ref sender.localOperationId,', '')
        } elseif ($operationMethod[0].ParameterList.Parameters.Count -ne 5) {
            throw 'Unexpected UpdateOperation signature.'
        }
        [IO.File]::WriteAllText($fixture, $fixtureText, [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText($slice,
            "using System; using System.Collections.Generic; using UnityEngine;$(if ($Suite -eq 'ChargeMuzzle') { ' using HarmonyLib;' })`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($members -join "`n") + "`n}`n" + ($protocol -join "`n") + "`n}", [Text.UTF8Encoding]::new($false))
        $entry = [ordered]@{ control = $control; compilerExit = $null; testExit = $null; checks = 0; failures = @() }
        $result.runs += $entry
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $fixtureSources = @($fixture)
        $mainType = 'EtgMultiplayer.EtgMultiplayerPlugin'
        if ($Suite -eq 'ReloadSceneDedupe') {
            $fixtureSources += Join-Path $PSScriptRoot 'ReloadSceneDedupeTests.cs'
            $mainType = 'ReloadSceneDedupeTests'
        }
        $references = @('/r:System.dll', '/r:System.Core.dll')
        if ($Suite -eq 'ChargeMuzzle') {
            $footprint = Join-Path $run "$control-Footprint.cs"
            $generated.Add($footprint)
            [IO.File]::WriteAllText($footprint, (Read-Source 'src/EtgMultiplayerRoomFootprintWire.cs' $revision), [Text.UTF8Encoding]::new($false))
            $projectileWire = Join-Path $run "$control-ProjectileWire.cs"
            $generated.Add($projectileWire)
            [IO.File]::WriteAllText($projectileWire, (Read-Source 'src/EtgMultiplayerProjectileWire.cs' $revision), [Text.UTF8Encoding]::new($false))
            $fixtureSources += @((Join-Path $PSScriptRoot 'ChargeMuzzleOverrideTests.cs'), $nativeSlice, $footprint, $projectileWire)
            $references += "/r:$harmony"
            $mainType = 'ChargeMuzzleOverrideTests'
            if ($ArbitrationDelta) {
                $fixtureSources += Join-Path $PSScriptRoot 'ChargeMuzzleArbitrationTests.cs'
                $mainType = 'ChargeMuzzleArbitrationTests'
            }
        }
        if ($Suite -eq 'ChargeMuzzle') {
            $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
                [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
            $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
            foreach ($path in @($slice) + $fixtureSources) {
                $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
                    [IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
            }
            $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
            $metadata = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
            foreach ($path in (@('mscorlib.dll','System.dll','System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + @($harmony)) {
                $metadata.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
            }
            $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
                [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($mainType)
            $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
                "$control-charge-muzzle", $trees.ToArray(), $metadata.ToArray(), $compileOptions)
            $stream = [IO.File]::Create($executable)
            try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
            [IO.File]::WriteAllLines((Join-Path $run "$control-compile.log"),
                [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
            $entry.compilerExit = if ($emitted.Success) { 0 } else { 1 }
        } else {
            & $compiler /noconfig /nologo /utf8output /langversion:5 @references "/main:$mainType" "/out:$executable" $slice @fixtureSources 2>&1 |
                Set-Content -LiteralPath (Join-Path $run "$control-compile.log") -Encoding utf8
            $entry.compilerExit = $LASTEXITCODE
        }
        if ($entry.compilerExit -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $lines = @(& $executable 2>&1)
        $entry.testExit = $LASTEXITCODE
        $lines | Set-Content -LiteralPath (Join-Path $run "$control-test.log") -Encoding utf8
        $lines | Write-Output
        $summaryPrefix = if ($ArbitrationDelta) { 'CHARGE-MUZZLE-ARBITRATION' } elseif ($Suite -eq 'ChargeMuzzle') { 'CHARGE-MUZZLE' } elseif ($Suite -eq 'ReloadSceneDedupe') { 'RELOAD-SCENE-DEDUPE' } else { 'GUN-VFX-BATCH' }
        $summary = @($lines | Where-Object { $_ -match "^$summaryPrefix checks=\d+ failures=\d+$" })
        if ($summary.Count -ne 1) { throw "$control fixture did not finish." }
        $null = $summary[0] -match 'checks=(\d+) failures=(\d+)'
        $entry.checks = [int]$Matches[1]
        $reportedFailures = [int]$Matches[2]
        $entry.failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
        $expectedChecks = if ($Suite -eq 'ChargeMuzzle') { $muzzleExpectedChecks.Count } elseif ($Suite -eq 'ReloadSceneDedupe') { 28 } else { 73 }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL) ' })
        if ($entry.checks -ne $expectedChecks -or $outcomes.Count -ne $expectedChecks -or
            $entry.failures.Count -ne $reportedFailures) { throw "$control did not complete the expected checks." }
        if ($Suite -eq 'ChargeMuzzle') {
            $actualNames = @($outcomes | ForEach-Object { $_.Substring(5) })
            if (@(Compare-Object ($muzzleExpectedChecks | Sort-Object) ($actualNames | Sort-Object)).Count -ne 0 -or
                @($lines | Where-Object { $_ -match '^ERROR ' }).Count -ne 0) { throw 'Charge muzzle did not complete the exact check set.' }
        }
        if ($control -eq 'candidate') {
            if ($entry.testExit -ne 0 -or $entry.failures.Count -ne 0) { throw 'Candidate fixture failed.' }
        } elseif ($Suite -eq 'ChargeMuzzle') {
            if ($entry.testExit -ne 1 -or $entry.failures.Count -ne $muzzleFailures.Count -or
                @(Compare-Object ($muzzleFailures | Sort-Object) ($entry.failures | Sort-Object)).Count -ne 0) {
                throw 'Charge muzzle baseline did not fail at exactly the expected assertions.'
            }
        } elseif ($Suite -eq 'ReloadSceneDedupe') {
            $expectedFailures = @('scene-same-pose-half-second-once', 'scene-same-pose-two-seconds-once',
                'scene-next-sequence-both-kinds-rendered', 'scene-revision-kinds-stay-consumed',
                'scene-operation-revision-does-not-repeat-kinds')
            if ($entry.testExit -ne 1 -or $entry.failures.Count -ne $expectedFailures.Count -or
                @(Compare-Object ($expectedFailures | Sort-Object) ($entry.failures | Sort-Object)).Count -ne 0) {
                throw 'Reload scene baseline did not fail at exactly the expected assertions.'
            }
        } else {
            if ($entry.testExit -ne 1) { throw 'Baseline did not report behavioral failure.' }
            foreach ($required in @('mixed-pool-order-0', 'mixed-pool-order-1', 'mixed-pool-order-2',
                'reload-identical-batches-both-rendered', 'reload-mixed-pool-order')) {
                if ($entry.failures -cnotcontains $required) { throw "Baseline missed target failure: $required" }
            }
        }
    }
    $result.status = 'passed-offline'
} catch {
    $result.status = 'failed'
    $result.error = $_.Exception.Message
    Write-Output $result.error
} finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $run).Owner -cne $runOwner) { throw 'Output owner changed.' }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $consumer = $_
        if ($consumer.ProcessId -eq $PID) { return $false }
        if ($consumer.ExecutablePath -and $consumer.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)) { return $true }
        if ($consumer.CommandLine) {
            foreach ($path in $generated) {
                if ($consumer.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
            }
        }
        return $false
    })
    if ($active.Count) { throw 'Output has active consumers.' }
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -cne $runOwner) { throw 'Generated output owner or location changed.' }
        Remove-Item -LiteralPath $path
    }
    $result.cleanup = 'Generated slices, executables and copied runtime libraries removed; compile/test logs and result retained.'
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed-offline') { exit 1 }
