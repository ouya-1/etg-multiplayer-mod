#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct TEMP child.'
}
$null = New-Item -ItemType Directory -Path $Out
$generated = [Collections.Generic.List[string]]::new()
$exitCode = 1
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $weaponsText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWeapons.cs'))
    $shotsText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerShots.cs'))
    $weaponsRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($weaponsText).GetRoot()
    $shotsRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shotsText).GetRoot()
    $weaponsMembers = @($weaponsRoot.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $shotsMembers = @($shotsRoot.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })

    $memberNames = @(
        'NoRemoteGun','WeaponDescriptorKindGun','PhaseIdle','PhaseThrowPrep',
        'RemoteWeaponDescriptor','RemoteGunVisual','RemoteSecondarySample','GunVisualResource',
        'remoteGunVisuals','remoteSecondaryGunVisuals','remoteSecondarySamples',
        'remoteSecondaryVisualsCreated','remoteSecondaryVisualsDisposed','remoteSecondaryRetired',
        'remoteSecondaryAwaitingDescriptor','remoteSecondarySpriteUpdates','remoteSecondarySpriteFallbacks',
        'remoteSecondaryCollectionMismatches','descriptorDrawnFromHash','descriptorLastRefusal',
        'MirrorGun','BrakeAngle180',
        'UpdateRemoteSecondaryGunVisual','CreateRemoteSecondaryGunVisual','ApplyRemoteSecondaryGunSprite',
        'DisposeRemoteSecondaryGunVisual',
        'remoteReloadLastOp','remoteReloadPeer','RemoteReloadLogLimit','RemoteReloadLogSeconds',
        'remoteReloadLogs','remoteReloadLogAt','remoteReloadShells','RemoteReloadLog',
        'RemoteReloadRoutineCurrent','StartRemoteReloadCasings','RemoteReloadCasingRoutine',
        'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','FlagEmptyReload','FlagShotCountMask',
        'GunVfxEventsPerSample','GunVfxLeaseCapacity','GunVisualCacheCapacity',
        'gunVfxSpawned','gunVfxFinalSpawned','gunVfxCriticalSpawned','gunVfxReloadSpawned',
        'gunVfxEmptySpawned','gunVfxRetired','gunVfxDropped','gunVfxOverCap',
        'remoteGunVfxReplay','remoteGunVfxRetire',
        'RemoteGunVfxLease','GunVfxSpawnScope','gunVfxSpawnScope','remoteGunVfxLeases','remoteGunVfxOwners',
        'CaptureGunVfxSpawned','GunVfxPoolHasPrefab','GunVfxPoolUsable',
        'ReplayRemoteGunVfx','ReplayRemoteHandGunVfx','ReplayRemoteSecondaryGunVfx',
        'ReplayRemoteGunFire','ReplayRemoteGunReload',
        'GunTemplateFor','RemoteGunVfxMuzzleAnchor','RemoteGunVfxReloadAnchor',
        'RemoteGunVfxLeaseFor','RetireRemoteGunVfx','RetireGunVfxLease','DespawnGunVfx'
    )
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $memberNames) {
        $nodes = @($weaponsMembers | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0) { throw "Missing EtgMultiplayerWeapons member: $name" }
        foreach ($node in $nodes) {
            if ($seen.Add($node.Span.Start)) {
                $pieces.Add($weaponsText.Substring($node.Span.Start, $node.Span.Length))
            }
        }
    }
    $fpsNodes = @($shotsMembers | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RemoteGunClipFps'
    })
    if ($fpsNodes.Count -ne 1) { throw 'Expected one RemoteGunClipFps.' }
    $pieces.Add($shotsText.Substring($fpsNodes[0].Span.Start, $fpsNodes[0].Span.Length))
    $pieces.Add('} }')

    $productPath = Join-Path $Out 'Product.cs'
    $fixturePath = Join-Path $Out 'SecondaryGunVfxTests.cs'
    $exePath = Join-Path $Out 'SecondaryGunVfxTests.exe'
    $generated.Add($productPath); $generated.Add($fixturePath); $generated.Add($exePath)
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SecondaryGunVfxTests.cs') -Destination $fixturePath

    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $csc = Join-Path $framework 'csc.exe'
    $compileOut = & $csc /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /optimize- `
        /main:SecondaryGunVfxEntry "/out:$exePath" `
        "/reference:$(Join-Path $framework 'System.dll')" `
        "/reference:$(Join-Path $framework 'System.Core.dll')" `
        $productPath $fixturePath 2>&1
    $compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compileOut)
    if ($compileExit -ne 0) {
        $compileOut | Write-Host
        throw "Compilation failed (exit=$compileExit)."
    }
    $runOut = & $exePath 2>&1
    $runExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $Out 'run.log'), [string[]]$runOut)
    $runOut | Write-Host
    if ($runExit -ne 0) { throw "SecondaryGunVfxTests failed (exit=$runExit)." }
    $exitCode = 0
} finally {
    foreach ($p in $generated) {
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
    }
}
exit $exitCode
