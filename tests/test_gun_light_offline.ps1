#requires -Version 7.0
param(
    [ValidateSet('None', 'BaseIntensity', 'NoDepth', 'NoHeartbeat', 'ClearUnknownPresent')]
    [string]$Mutation = 'None',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$ResourceFile = '',
    [string]$AnchorSource = '',
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)

$ErrorActionPreference = 'Stop'
$productSource = (Resolve-Path -LiteralPath $SourceDirectory).Path
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r15-gun-light-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; sourceDirectory = $productSource; nativeExecution = $false; networkExecution = $false
    runs = $run.Runs; extracted = @(); cleanup = 'NOT_ATTEMPTED'; compileExit = $null; testExit = $null
    boundary = 'Extracted native charge/end, charge selection, and ObjectHeightController Start/Update execute with actual 15 prefab data. Actual product Sample/codec/Receive/visual, gun anchor helper and pickup map/ID conversion execute. Transforms, Light, Unity scheduling, peer transport, DescriptorFor inputs, and final visual objects are substitutes; the full weapon identity gates need separate static review. No game, Steam, Unity, Wwise, pixels, or real network timing executes. No WINDOW pairing.' }
$failure = $null
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assemblyName + '.dll'))
    }
    function Read-Method([string]$sourceText, [string]$className, [string]$methodName) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
        $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq $className -and $_.Identifier.ValueText -eq $methodName
        })
        if ($methods.Count -ne 1) { throw "Expected one actual method: $className.$methodName" }
        return $sourceText.Substring($methods[0].Span.Start, $methods[0].Span.Length)
    }
    $native = Join-Path $GameRoot 'multiplayer_mod/decompiled'
    $gunSource = [IO.File]::ReadAllText((Join-Path $native 'Gun.cs'))
    $gunMethods = @('HandleChargeIntensity', 'EndChargeIntensity') | ForEach-Object { Read-Method $gunSource 'Gun' $_ }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunNative.cs'),
        ("using UnityEngine; public partial class Gun {" + ($gunMethods -join "`n") + '}'))
    $result.extracted += 'Gun.HandleChargeIntensity/EndChargeIntensity'
    $moduleSource = [IO.File]::ReadAllText((Join-Path $native 'ProjectileModule.cs'))
    $moduleTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($moduleSource)
    $property = @($moduleTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'ChargeProjectile' -and $_.Identifier.ValueText -eq 'UsesLightIntensity'
    })
    if ($property.Count -ne 1) { throw 'Actual UsesLightIntensity property missing.' }
    $usesLight = 'public bool UsesLightIntensity { get { return ' + $property[0].ExpressionBody.Expression.ToString() + '; } }'
    $chargeEnum = @($moduleTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -eq 'ChargeProjectileProperties'
    })
    if ($chargeEnum.Count -ne 1) { throw 'Actual charge property enum missing.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ProjectileModuleNative.cs'),
        ('using System; public partial class ProjectileModule {' +
            (Read-Method $moduleSource 'ProjectileModule' 'GetChargeProjectile') +
            $chargeEnum[0].ToString() + 'public partial class ChargeProjectile {' + $usesLight + '}}'))
    $result.extracted += 'ProjectileModule.GetChargeProjectile/ChargeProjectile.UsesLightIntensity/ChargeProjectileProperties (property syntax lowered to C#5)'
    $heightSource = [IO.File]::ReadAllText((Join-Path $native 'ObjectHeightController.cs'))
    $heightTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($heightSource)
    $heightClass = @($heightTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'ObjectHeightController'
    })
    if ($heightClass.Count -ne 1) { throw 'Actual ObjectHeightController class missing.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ObjectHeightControllerNative.cs'),
        ('using UnityEngine; ' + $heightClass[0].ToString().Replace('public class ObjectHeightController', 'public partial class ObjectHeightController')))
    $result.extracted += 'ObjectHeightController: whole current native class'
    $weapons = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerWeapons.cs'))
    $gunIds = @('ToWireGunId', 'FromWireGunId') | ForEach-Object { Read-Method $weapons 'EtgMultiplayerPlugin' $_ }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunIds.cs'),
        ('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($gunIds -join "`n") + '}}'))
    $protocol = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerProtocol.cs'))
    $protocolTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocol)
    $magic = @($protocolTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'WireProtocol' -and $_.Declaration.Variables.Identifier.ValueText -contains 'Magic'
    })
    if ($magic.Count -ne 1) { throw 'Actual WireProtocol.Magic missing.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'WireMagic.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + $magic[0].ToString() + '}}'))
    if (!$AnchorSource) { $AnchorSource = Join-Path $productSource 'EtgMultiplayerGunEffectAnchor.cs' }
    $result.anchorSource = (Resolve-Path -LiteralPath $AnchorSource).Path
    $result.extracted += 'Actual EtgMultiplayerGunEffectAnchor.TryGetRemoteGunEffectAnchor against fixture descriptors/final visuals'
    if (!$ResourceFile) { throw 'ResourceFile must name the actual GunEffectResources JSON with lights.' }
    $result.resourceInput = [IO.Path]::GetFullPath($ResourceFile)
    $resources = ([IO.File]::ReadAllText($result.resourceInput) | ConvertFrom-Json).lights
    function Scalar($value) { return ([double]$value).ToString('R', [Globalization.CultureInfo]::InvariantCulture) + 'f' }
    function Vector($value) { return 'new Vector3(' + (Scalar $value.x) + ',' + (Scalar $value.y) + ',' + (Scalar $value.z) + ')' }
    $entries = foreach ($resource in $resources) {
        $light = $resource.light
        $tiers = foreach ($tier in $resource.singleModule.chargeProjectiles) {
            'new ProjectileModule.ChargeProjectile { ChargeTime=' + (Scalar $tier.ChargeTime) +
            ',LightIntensity=' + (Scalar $tier.LightIntensity) + ',UsedProperties=(ProjectileModule.ChargeProjectileProperties)' + $tier.UsedProperties + '}'
        }
        'new GunLightResource { Id=' + $resource.gunId + ',BaseIntensity=' + (Scalar $resource.baseIntensity) +
        ',Intensity=' + (Scalar $light.m_Intensity) + ',Range=' + (Scalar $light.m_Range) +
        ',Color=new Color(' + (Scalar $light.m_Color.r) + ',' + (Scalar $light.m_Color.g) + ',' + (Scalar $light.m_Color.b) + ',' + (Scalar $light.m_Color.a) + ')' +
        ',Position=' + (Vector $resource.localPosition) + ',Height=' + (Scalar $resource.heightController.heightOffGround) +
        ',Type=(LightType)' + $light.m_Type + ',Shadows=(LightShadows)' + $light.m_Shadows.m_Type +
        ',RenderMode=(LightRenderMode)' + $light.m_RenderMode + ',CullingMask=unchecked((int)' + $light.m_CullingMask.m_Bits + 'u)' +
        ',SpotAngle=' + (Scalar $light.m_SpotAngle) + ',Bounce=' + (Scalar $light.m_BounceIntensity) +
        ',Layer=0,Active=true' +
        ',Tiers=new List<ProjectileModule.ChargeProjectile> {' + ($tiers -join ',') + '}}'
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunLightResources.cs'),
        ('using UnityEngine; using System.Collections.Generic; internal static class GunLightResources { internal static GunLightResource[] All = {' + ($entries -join ',') + '};}'))
    $result.extracted += '15 actual Gun.light prefabs and singleModule charge tiers; not native execution'
    $runtimeText = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerGunLight.cs'))
    $visualText = [IO.File]::ReadAllText((Join-Path $productSource 'GunLightVisual.cs'))
    $original = $runtimeText + $visualText
    switch ($Mutation) {
        'ClearUnknownPresent' { $runtimeText = $runtimeText.Replace('if (frame.GunId == NoRemoteGun) return false;', 'if (frame.GunId == NoRemoteGun) frame.Flags &= unchecked((byte)~(GunLightWire.Present | GunLightWire.Visible));') }
        'BaseIntensity' { $runtimeText = $runtimeText.Replace('frame.Intensity = light.intensity;', 'frame.Intensity = gun.baseLightIntensity;') }
        'NoDepth' { $visualText = $visualText.Replace('position.z = position.y + frame.Depth;', 'position.z = transform.position.z;') }
        'NoHeartbeat' { $runtimeText = $runtimeText.Replace('present ? ProjectileSnapshotInterval : GameplayHeartbeatInterval', 'present ? ProjectileSnapshotInterval : float.PositiveInfinity') }
    }
    if ($Mutation -ne 'None' -and $original -eq ($runtimeText + $visualText)) { throw 'Negative control target missing.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerGunLight.cs'), $runtimeText)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunLightVisual.cs'), $visualText)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $exe = Join-Path $run.Scratch 'GunLightOffline.exe'
    $sources = @((Join-Path $PSScriptRoot 'GunLightFixture.cs'), (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'),
        (Join-Path $run.Scratch 'GunNative.cs'),
        (Join-Path $run.Scratch 'ProjectileModuleNative.cs'), (Join-Path $run.Scratch 'ObjectHeightControllerNative.cs'),
        (Join-Path $run.Scratch 'WireMagic.cs'), (Join-Path $run.Scratch 'GunLightResources.cs'),
        (Join-Path $productSource 'GunLightWire.cs'), (Join-Path $productSource 'EtgMultiplayerProjectileWire.cs'),
        (Join-Path $run.Scratch 'EtgMultiplayerGunLight.cs'), (Join-Path $run.Scratch 'GunLightVisual.cs'),
        (Join-Path $run.Scratch 'GunIds.cs'), (Join-Path $productSource 'EtgMultiplayerCompatPickups.cs'),
        (Join-Path $productSource 'EtgMultiplayerCompatWireMap.cs'), (Join-Path $productSource 'EtgMultiplayerCompatCatalogHello.cs'),
        $result.anchorSource)
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-nowarn:0649,0414,0169', "-out:$exe", ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { throw 'GunLight fixture compile failed.' }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    if ($test.Text -notmatch 'GUN_LIGHT checks=(\d+) failures=(\d+)') { throw 'GunLight behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'GunLight behavior fixture failed.' }
        $result.status = 'passed'
    } else {
        $target = switch ($Mutation) {
            'ClearUnknownPresent' { 'FAIL unknown Present is not relayed' }
            'BaseIntensity' { 'FAIL singleModule charge reaches receiver 8' }
            'NoDepth' { 'FAIL remote move restores final light depth' }
            'NoHeartbeat' { 'FAIL lost terminal repaired by absent heartbeat' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target) -or $test.Text.Contains('ERROR ')) {
            throw 'GunLight negative control missed its intended behavior.'
        }
        $result.status = 'negative-control-rejected'; $result.target = $target
    }
} catch {
    $failure = $_
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
        if (-not $failure) { $failure = $_; $result.status = 'blocked' }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
