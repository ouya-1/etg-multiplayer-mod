param([string]$SourceDirectory = '', [string]$Label = 'candidate')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$run = Join-Path $project ('local\weapon-presentation-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $run) { throw 'Evidence exists' }
$inputs = New-Item -ItemType Directory -Path (Join-Path $run 'inputs')
foreach ($name in @('EtgMultiplayerWeapons.cs','EtgMultiplayerPlayerShots.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerGunPresentation.cs','EtgMultiplayerStats.cs','EtgMultiplayerStatsWire.cs','EtgMultiplayerProjectileWire.cs')) {
    Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
}
foreach ($name in @('EtgMultiplayerPlayerPresentation.cs','EtgMultiplayerMod.cs','EtgMultiplayerPastSceneWire.cs','EtgMultiplayerShadowPlayer.cs')) {
    $path = Join-Path $SourceDirectory $name
    if (!(Test-Path -LiteralPath $path)) { $path = Join-Path $project "src/$name" }
    Copy-Item -LiteralPath $path -Destination $inputs.FullName
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WeaponPresentationTests.cs') -Destination $inputs.FullName
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WeaponDescriptorTests.cs') -Destination $inputs.FullName
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WeaponPresentationTickTests.cs') -Destination $inputs.FullName
Copy-Item -LiteralPath $PSCommandPath -Destination $inputs.FullName
$members = @{
    'EtgMultiplayerWeapons.cs' = @('SpawnRemoteReloadClip','remoteReloadPeer','remoteReloadLastOp','StartRemoteReloadCasings','remoteReloadCancelSkips','RemoteReloadLog','RemoteReloadCasingRoutine','remoteReloadLogs','RemoteReloadLogLimit','remoteReloadLogAt','RemoteReloadLogSeconds','RemoteReloadRoutineCurrent',
        'NoRemoteGun','WeaponFooterSize','WeaponFooterOffset','WeaponPhaseOffset','?WeaponMuzzleOverrideOffset',
        'OverrideColorOffset','FlatColorOffset','PhaseIdle','PhaseThrowPrep',
        'WeaponDescriptorSize','WeaponDescriptorKindGun','RemoteWeaponDescriptor','RemoteGunVisual',
        'GunVisualResource','remoteGunVisuals','gunVisualResources','HandOffsetScale',
        'remoteGunVisualsCreated','remoteGunOutOfHandFrames','remoteGunSpriteUpdates',
        'descriptorLastRefusal','descriptorAccepted','descriptorCollectionUnresolved',
        'gunVisualResourcesByHash','collectionIndex','collectionIndexReady','remoteGunDescriptors',
        'scratchGunSlots','localEquipmentRevision','lifeOrbStateBits',
        'IngestWeaponFooter','WeaponFooterValid','WriteQuantised','ReadQuantised',
        # sisyphus 裁定（2026-10-20，#215 窄修基线红）：extractor 成员表自基线起缺这四项引用；
        # WeaponOwnerForSlot/LogRemoteGun(+它引用的节流常量)/remoteGunLogAt 从产品 span 提取，
        # LocalOriginBinding 定义在 EtgMultiplayerIdentity.cs，由夹具里的最小 stand-in 提供。
        'WeaponOwnerForSlot','LogRemoteGun','remoteGunLogAt','RemoteGunLogSeconds',
        'IngestWeaponDescriptor','DescriptorFor','RequestWeaponDescriptor','CollectionHash',
        'AcceptWeaponDescriptorPacket','HandleClientWeaponDescriptor','PeerForSlot',
        '?remoteWeaponDescriptorHeads','?WeaponDescriptorOriginCurrent','?SameWeaponIdentity','?SameWeaponSample',
        'BuildWeaponDescriptor','SendWeaponDescriptor','DescriptorResendSeconds','descriptorResendAt',
        '?LogWeaponFailure','?weaponFailureLogAt',
        'WriteWeaponFooter','LocalFlatColor','GunContentHash','GunPhase','GunInHand','GunStateFlags','UpdateOperation',
        'lastLocalGunId','lastLocalGunCollection','localGunSwitches','localOperationId','?localSecondaryOperationId','lastLocalPhase',
        '?ShadowShotBit','?ShadowShotPulse','?primaryShot','gunSwitchedThisSample','localPhaseStartedAt','?lastBuiltWeaponDescriptor',
        'ResolveGunVisual','ResolveGunVisualByHash','MirrorGun','BrakeAngle180',
        'UpdateRemoteGunVisual','ApplyRemoteGunSprite','CreateRemoteGunVisual',
        'DisposeRemoteGunVisual','DisposeAllRemoteGunVisuals','?ClearLocalGunVfxQueues','PruneRemoteGunVisuals',
        '?GunSpriteDrawable','?GunVisualCacheCapacity','?GunAtlasRetrySeconds','?gunAtlasRetryAt','?InvalidateGunVisualResources',
        # 2026-10-27（长局卡顿）：ResolveGunVisualByHash 正向命中不再每秒全量重扫，新增复核节拍常量与有效性判定。
        '?GunAtlasPositiveRecheckSeconds','?GunHashResourceUsable',
        'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagShotCountMask',
        'GunVfxFireNormal','GunVfxFireFinal','GunVfxFireCritical','GunVfxReloadNormal','GunVfxReloadEmpty',
        '?GunVfxLifeOrbRelease','?FlagLifeOrbRelease','?GunVfxFireOverride','?gunVfxOverrideAddress',
        'GunVfxEventsPerSample','GunVfxEvent','gunVfxEvents','?secondaryGunVfxEvents','DrainGunVfxEvents','?DrainSecondaryGunVfxEvents',
        'reloadScenePendingGun','reloadScenePendingBits','reloadSceneDeferred',
        'remoteGunVfxReplay','remoteGunVfxRetire',
        'gunVfxCaptured','gunVfxSpawned','gunVfxFinalSpawned','gunVfxCriticalSpawned',
        'gunVfxReloadSpawned','gunVfxEmptySpawned','gunVfxRetired','gunVfxDropped','gunVfxOverCap',
        'WeaponSecondaryBlockSize','WeaponSecondaryOffset','RemoteSecondarySample','remoteSecondaryGunVisuals','remoteSecondarySamples','scratchSecondaryGunSlots','lastLocalSecondaryGunId','lastLocalSecondaryBaseSprite','lastLocalSecondaryCollectionHash','lastLocalSecondaryContentHash','lastLocalSecondaryClipCount','lastLocalSecondaryPresent','localSecondarySwitches','secondaryPresenceSamples','secondaryFooterMisses','remoteSecondarySamplesReceived','remoteSecondaryRetired','remoteSecondarySpriteFallbacks','remoteSecondaryCollectionMismatches','lastSecondaryPhase','UpdateRemotePrimaryGunVisual','UpdateRemoteSecondaryGunVisual','CreateRemoteSecondaryGunVisual','ApplyRemoteSecondaryGunSprite','DisposeRemoteSecondaryGunVisual','SetRemoteGunVisualsVisible','SetRemoteGunRendererVisible','SlashPhase','localSwordAnimWasPlaying','localSlashUnobservableLogged','localSlashLatchUntil','SlashLatchSeconds',
        '?localSwordGun',
        # sisyphus 裁定（2026-10-21，#221 窄修）：白名单补本票 charge 消费者成员（仅本票，最小增补）。
        'ChargePoolKey','RemoteChargeLevel','RemoteChargeState','remoteChargeStates','remoteChargePools',
        'scratchChargeSlots','ChargeCloneCapacity','remoteChargeLastAnchorOffset','remoteChargeLastRetire',
        'remoteChargeStarts','remoteChargeLevelChanges','remoteChargeSpawns','remoteChargeRetires',
        'remoteChargeUnresolved','remoteChargeErrors','remoteChargeLastFlags',
        'UpdateRemoteChargeVisual','RetireRemoteCharge','RetireAllRemoteCharges','DestroyRemoteChargeLevel',
        'SpawnRemoteChargeLevel','EnsureRemoteChargeAnchor','FlipRemoteChargeAnchor','GetRemoteChargeClone',
        'CloneChargePool','ResolveChargedModule','LevelIndexOf',
        'ResolveProvenFormGunVisual','provenFormGunVisuals'
    )
    'EtgMultiplayerPlayerShots.cs' = @('RemoteCasingWorldPosition','SpawnRemoteShellCasing','RemoteGunClipFps','remoteCasingMountFallbacks','remoteCasingsSpawned')
    'EtgMultiplayerGunPresentation.cs' = @('RetireRemoteGunPresentation','RetireAllRemoteGunPresentations','TickRemoteGunPresentation','CreateRemoteMuzzlePool','LogRemoteGunPresentation','?UpdateRemoteGunPresentationAnchor','StartRemoteGunPresentation','RemoteGunPresentation','remoteGunPresentations','RemoteGunMuzzlePosition','remoteGunPresentationLogAt','RemoteGunPresentationRecord','RemoteGunPresentationLimit','RemoteGunPresentationLogSeconds')
    'EtgMultiplayerPlayerPresentation.cs' = @(
        'PresLink','PresBodyResource','PresShooterHidden','PresDowned','PresStealth','PresReady',
        'PresReasonCount','PresHiddenMask','RemotePresentation','remotePresentations',
        'hideSince','hideSinceAt','HideGraceSeconds','presentationStaleIgnored',
        'presentationDownedGreyFrames','presentationHiddenByReason','outlineCreatedThisFrame',
        'presentationAllocDeltaBytes','flashSeconds','PresentationFor','SetPresentationReason',
        'ReasonIndex','TickPresentation','lastFlashDamage','ApplyPresentation',
        'GhostBody','ghostBodies','GhostBodyFor','FindBodyAnimator','FindBodySprite','BodySpriteFor',
        'SetRemoteGunVisible','ReleasePresentation'
    )
    'EtgMultiplayerStats.cs' = @('statsTable')
    'EtgMultiplayerMod.cs' = @('PeerFloorMismatchSeconds','peerFloorMismatchSince','GhostFloorMismatchGraceSeconds',
        # #366: TickPresentation's freshness goes through RemotePoseFresh; the fixture supplies IsClient/PeerTimeout.
        'RemotePoseFresh','ReplicaHeldByOutage','EnemyOutageHoldSlack','EnemyOutageRecoveryGrace',
        'sinceLastRx','lastDownlinkGap','lastDownlinkGapEndedAt')
}
$members['EtgMultiplayerWeapons.cs'] += @('?FromWireGunId','?ToWireGunId','?ShipAimAngleField')
$members['EtgMultiplayerMod.cs'] += '?Instance'
$members['EtgMultiplayerShadowPlayer.cs'] = @('?EffectiveGunPickupId','?transformedGunTargetIds','?IsLocalTrickGunAlternate','?localTrickGunAlternate')
& (Join-Path $project 'tools\extract_product_members.ps1') -Source $inputs.FullName `
    -Out (Join-Path $inputs.FullName 'Product.cs') -Members $members -Usings @('System.Diagnostics','System.Collections','HarmonyLib')
$protocol = Get-Content -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerProtocol.cs') -Raw
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
if (!$revision) { throw 'Protocol revision not found' }
$fixture = Get-Content -LiteralPath (Join-Path $inputs.FullName 'WeaponPresentationTests.cs') -Raw
$pastScene = [IO.File]::ReadAllText((Join-Path $inputs.FullName 'EtgMultiplayerPastSceneWire.cs'))
$viewFlags = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pastScene).GetRoot().DescendantNodes() |
    Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'ViewFlags' -and $_.Parent.Identifier.ValueText -ceq 'PastSceneWire' })
if ($viewFlags.Count -ne 1) { throw 'Expected one PastSceneWire.ViewFlags product declaration' }
$fixture = $fixture.Replace('/* REVISION */121', $revision) + "`nnamespace EtgMultiplayer { public static class PastSceneWire {`n" +
    $viewFlags[0].ToFullString() + "`n} }`n"
[IO.File]::WriteAllText((Join-Path $inputs.FullName 'Fixture.cs'), $fixture)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'WeaponPresentationTests.exe'
$framework = Split-Path -Parent $compiler
$compileArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$exe",
    "-r:$framework\System.dll","-r:$framework\System.Core.dll",
    (Join-Path $inputs.FullName 'Product.cs'), (Join-Path $inputs.FullName 'Fixture.cs'),
    (Join-Path $inputs.FullName 'EtgMultiplayerStatsWire.cs'), (Join-Path $inputs.FullName 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $inputs.FullName 'WeaponDescriptorTests.cs'), (Join-Path $inputs.FullName 'WeaponPresentationTickTests.cs'))
$output = @(& $compiler @compileArgs 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $run 'compile.log'), [string[]]$output)
$testExit = $null
if ($compileExit -eq 0) {
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $run 'run.log'), [string[]]$output)
}
$hashes = @(Get-ChildItem -LiteralPath $run -File -Recurse | ForEach-Object {
    @{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
})
@{compileExit=$compileExit;testExit=$testExit;source=$SourceDirectory;protocol=[int]$revision;
    command=@($compiler)+$compileArgs; runCommand=$exe; hashes=$hashes; nativeUnityExecution=$false;
    boundaries='Native object/material storage, SetSprite/UpdateZDepth, deferred destruction, same-ID pickup catalogue and packet sends are stand-ins. Actual footer, descriptor, resource lookup, draw, release, logging gate, TickPresentation/ApplyPresentation, body cache and floor mismatch timer execute. Remapped catalogues, outline effects, active pose admission and full recovery barrier are outside this fixture.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$output | Write-Output
Write-Output "WEAPON_OUTPUT $run"
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Weapon presentation regression failed; evidence retained' }

# ---- lane #234-a1: Mimic Gun offline mapping contract (appended after the primary gate) ----
# Shared file discipline: pure EOF append; lines 1-113 and the $members table are untouched.
# The block runs only for -Label mimic-234, so a block appended by another lane for another label
# cannot fight over the same run directory. The primary fixture above must have passed first.
$mimicLabel = 'mimic-234'
if ($Label -ne $mimicLabel) {
    Write-Output ('MIMIC_SKIPPED label=' + $Label + ' (lane #234 block requires -Label ' + $mimicLabel + ')')
}
else {
    $mimicSource = Join-Path $PSScriptRoot 'MimicGunPresentationTests.cs'
    $localRoot = [IO.Path]::GetFullPath((Join-Path $project 'local'))
    $runFull = [IO.Path]::GetFullPath($run)
    if (!(Test-Path -LiteralPath $runFull -PathType Container)) {
        throw ('MIMIC_OUTPUT_ROOT: run directory missing: ' + $runFull)
    }
    if (![string]::Equals((Split-Path -Parent $runFull), $localRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw ('MIMIC_OUTPUT_ROOT: run directory is not a direct child of ' + $localRoot + ': ' + $runFull)
    }
    $mimicLeaf = Split-Path -Leaf $runFull
    if ($mimicLeaf -notmatch ('^weapon-presentation-' + $mimicLabel + '-[0-9]{8}-[0-9]{6}-[0-9]{3}$')) {
        throw ('MIMIC_OUTPUT_ROOT: expected local/weapon-presentation-' + $mimicLabel + '-<stamp>, got ' + $mimicLeaf)
    }
    if (!(Test-Path -LiteralPath $mimicSource -PathType Leaf)) {
        throw ('MIMIC_SOURCE_MISSING: ' + $mimicSource)
    }
    Copy-Item -LiteralPath $mimicSource -Destination $inputs.FullName -Force
    $mimicSourceSha = (Get-FileHash -LiteralPath $mimicSource -Algorithm SHA256).Hash
    $mimicExe = Join-Path $runFull 'MimicGunPresentationTests.exe'
    $mimicCompileArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$mimicExe",
        "-r:$framework\System.dll","-r:$framework\System.Core.dll",
        '-main:EtgMultiplayer.MimicGunPresentationEntry',
        (Join-Path $inputs.FullName 'Product.cs'), (Join-Path $inputs.FullName 'Fixture.cs'),
        (Join-Path $inputs.FullName 'EtgMultiplayerStatsWire.cs'), (Join-Path $inputs.FullName 'EtgMultiplayerProjectileWire.cs'),
        (Join-Path $inputs.FullName 'WeaponDescriptorTests.cs'), (Join-Path $inputs.FullName 'WeaponPresentationTickTests.cs'),
        (Join-Path $inputs.FullName 'MimicGunPresentationTests.cs'))
    $mimicCompileOutput = @(& $compiler @mimicCompileArgs 2>&1 | ForEach-Object { "$_" })
    $mimicCompileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $runFull 'mimic-compile.log'), [string[]]$mimicCompileOutput)
    $mimicExit = $null
    $mimicRunOutput = @()
    if ($mimicCompileExit -eq 0) {
        $mimicRunOutput = @(& $mimicExe 2>&1 | ForEach-Object { "$_" })
        $mimicExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $runFull 'mimic-run.log'), [string[]]$mimicRunOutput)
    }
    $mimicCases = @()
    foreach ($line in $mimicRunOutput) {
        $match = [regex]::Match([string]$line, '^(PASS|FAIL) (mimic-C[0-9]+ .*)$')
        if ($match.Success) {
            $mimicCases += [ordered]@{ id = ([regex]::Match($match.Groups[2].Value, '^(mimic-C[0-9]+)').Groups[1].Value);
                name = $match.Groups[2].Value; pass = ($match.Groups[1].Value -eq 'PASS') }
        }
    }
    $mimicSummary = @($mimicRunOutput | Where-Object { [string]$_ -match '^MIMIC_SUMMARY ' } | Select-Object -Last 1)
    $mimicResultPath = Join-Path $runFull 'result.json'
    if (!(Test-Path -LiteralPath $mimicResultPath -PathType Leaf)) {
        throw ('MIMIC_PRIMARY_RESULT_MISSING: ' + $mimicResultPath)
    }
    $mimicReceipt = [ordered]@{
        schema = 1
        lane = '234-a1'
        ticket = 234
        label = $Label
        utc = (Get-Date).ToUniversalTime().ToString('o')
        command = @($compiler) + $mimicCompileArgs
        runCommand = $mimicExe
        primary = [ordered]@{ compileExit = $compileExit; testExit = $testExit
            resultJson = $mimicResultPath
            resultJsonSha256 = (Get-FileHash -LiteralPath $mimicResultPath -Algorithm SHA256).Hash }
        mimic = [ordered]@{ source = 'tests/MimicGunPresentationTests.cs'; sourceSha256 = $mimicSourceSha
            compileExit = $mimicCompileExit; testExit = $mimicExit; summary = $mimicSummary }
        cases = $mimicCases
        nativeUnityExecution = $false
        boundaries = 'Offline csc fixture over extracted product members; Unity object/material storage, SetSprite, deferred destruction, database/catalog and packet sends are stand-ins. Native animation/VFX/Wwise/reconnect remain UNCOVERED by this receipt.'
    }
    [IO.File]::WriteAllText((Join-Path $runFull 'mimic-result.json'),
        ($mimicReceipt | ConvertTo-Json -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ('MIMIC_RECEIPT ' + (Join-Path $runFull 'mimic-result.json'))
    if ($mimicCompileExit -ne 0 -or $mimicExit -ne 0) {
        throw 'MimicGunPresentationTests failed; evidence retained'
    }
}
