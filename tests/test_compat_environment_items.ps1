#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [string]$Revision)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-pr10-env-' + [guid]::NewGuid().ToString('N'))
"output=$out"
$null = New-Item -ItemType Directory -Path $out
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Get-Source($name) {
    if (!$Revision) { return [IO.File]::ReadAllText((Join-Path $root "src/$name.cs")) }
    $lines = git -C $root show "${Revision}:src/$name.cs"
    if ($LASTEXITCODE) { throw "Missing product: $name at $Revision" }
    $lines -join "`n"
}
$envMembers = 'MsgEnvironmentState MsgEnvironmentAck EnvironmentPacketSize EnvironmentTrapRequest EnvironmentTrap EnvironmentFlipDirectionOffset EnvironmentAckApplied EnvironmentAckUnknown EnvironmentAckTerminal EnvironmentAckBusy BuildEnvironmentTrapRequestPacket ClientEnvironmentRequest pendingEnvironmentRequests RegisterEnvironmentRequest environmentRequestCounter EnvironmentRequestRetryInterval TickEnvironmentRequests ClassifyEnvironmentRequest EnvironmentRequestWait EnvironmentRequestResend EnvironmentRequestExpire EnvironmentRequestTotalTimeout environmentRequestRetries environmentRequestExpired environmentRequestAcks environmentRequestUnknown environmentAcksSent SendEnvironmentAck HandleEnvironmentAck'
$envMembers += ' resolvingEnvironmentTrap'
$floorMembers = 'ClientSpikedArmorCollisionPostfix ClientPinkGuonHitPostfix ClientGrappleImpactedRigidbodyPostfix ApplySpikedArmorIgniteTrapPrefix ApplyPinkGuonCharmTrapPrefix ApplyGrappleHitEnemyTrapPrefix ResolveSpikedArmorPrefab ResolvePinkGuonPrefab ResolveGrapplingHookPrefab cachedSpikedArmorPrefab cachedPinkGuonPrefab cachedGrapplingHookPrefab ResolveThrownGoopPickupId thrownGoopNameToPickupId thrownGoopPickupIds ResolveOrbitalTriggerExplosionItemId EnvironmentWirePickupId EnvironmentPickupPrefab SendCustomEnvironmentTrapRequest ClientWingsDoGoopPostfix ApplyWingsRollGoopTrapPrefix clientWingsGoopLastSentAt ClientDirectionalBarragePrefix ApplyDirectionalBarrageTrapPrefix TryTriggerClientKatanaChainExplosion ApplyKatanaChainExplosionTrapPrefix ApplyRelodestoneStartTrapPrefix ResolveRelodestonePrefab cachedRelodestonePrefab ApplyPlayerOrbitalExplosionTrapPrefix ClientAppliesGoopDoerPostfix FindGoopDoerInModule ResolveAppliesGoopDoerModifier ApplyAppliesGoopDoerTrapPrefix clientGoopDoerFloor clientGoopDoerSentEnemies clientBeamTransmogFloor clientBeamTransmogSentEnemies clientBeamTransmogItemId ClientBulletStatusBeamTickPrefix ClientBeamTransmogrifyPrefix ClientBeamTransmogScopeFinalizer ApplyClientBeamTransmogTrapPrefix ClientRelodestoneStopPrefix ApplyRelodestoneStopTrapPrefix hostRelodestoneTokens ApplyMonsterBallReleaseTrapPrefix'
function Get-Members($file, $names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-Source $file)).GetRoot()
    $members = ($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
    $wanted = $names -split ' '
    foreach ($m in $members) {
        if ($m.Identifier.ValueText -cin $wanted -or @($m.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cin $wanted -or $_.Identifier.ValueText -clike '*TrapAction' }).Count) { $m.ToString() }
    }
}
$parts = @(Get-Members EtgMultiplayerEnvironment $envMembers) + @(Get-Members EtgMultiplayerMasteryHiddenFloor $floorMembers)
$product = Join-Path $out Product.cs
[IO.File]::WriteAllText($product, "using System; using System.Collections.Generic; using System.Reflection; namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {`n" + ($parts -join "`n") + '}}')
$sources = foreach ($name in 'EtgMultiplayerCompatPickups','EtgMultiplayerCompatCatalogHello','EtgMultiplayerCompatWireMap','EtgMultiplayerProjectileWire','EtgMultiplayerMasteryHiddenFloorRules') {
    $path = Join-Path $out "$name.cs"; [IO.File]::WriteAllText($path,(Get-Source $name)); $path
}
$types = Join-Path $PSScriptRoot CompatConsumableTypes.cs
if (Test-Path -LiteralPath $types) { $sources += $types }
$exe = Join-Path $out EnvironmentItems.exe
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /optimize+ /nowarn:0649,0169,0414 "/out:$exe" @sources $product (Join-Path $PSScriptRoot CompatEnvironmentItemTests.cs)
if ($LASTEXITCODE) { throw 'Fixture did not compile. Not a behavioral result.' }
'compiled=OK'
& $exe; exit $LASTEXITCODE
