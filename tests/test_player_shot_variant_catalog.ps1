#requires -Version 7.0
param([string]$OutputDirectory, [string]$BaselineRevision = '4af56f5e',
    [ValidateSet('Historical', 'OwnerlessShooter')][string]$BaselineProfile = 'Historical')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-shot-variant-catalog-' + [Guid]::NewGuid().ToString('N'))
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
    issue = 1015; status = 'incomplete'; baseline = $BaselineRevision; baselineProfile = $BaselineProfile; nativeExecution = $false; runs = @()
    boundary = 'Actual player/enemy/Beholster capture, registration, both resolvers, resource keys/cache insertion and hits, mesh capture/resolution, model selection and casing selector. Unity/resource database, reflection/lifecycle hooks, physics sampling, transport/birth groups, boss admission and coroutine scheduling are fixtures. No native execution or pixel acceptance.'
}
function Read-Source([string]$Relative, [string]$Revision) {
    if (-not $Revision) { return [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $text = git -C $project show "${Revision}:$Relative"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $Relative" }
    return $text -join "`n"
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $requests = [ordered]@{
        'src/EtgMultiplayerPlayerShots.cs' = @('PlayerShotSprite', 'DescribeGunShot', 'PlayerShotFrameMatches',
            'ResolvePlayerShotPrefab', 'DescribePlayerShot', 'TryGunShotModule', 'GunShotProjectileAt',
            'PlayerShotModelModuleCharged', 'SpawnRemoteFireCasing', 'PlayerShotRecordSize')
        'src/EtgMultiplayerProjectiles.cs' = @('ProjectileMatches', 'ResolveProjectilePrefab', 'CaptureEnemyProjectile',
            'TryFindEnemyActor', 'RegisterHostProjectile', 'ResourceGuidFor', 'ResolveResourceKey', 'RememberBulletTemplate',
            'ReferencedResourceKeys', 'EnemyBulletTemplateCapacity', 'OwnerResourceIndexCapacity')
        'src/EtgMultiplayerBeholsterProjectiles.cs' = @('BeholsterProjectileSource', 'beholsterProjectileSources',
            'BeholsterOverrideProjectileKind', 'beholsterProjectileCaptureLogs', 'AttachBeholsterProjectileSource',
            'CaptureBeholsterProjectile', 'NoteBeholsterProjectileCapture', 'BeholsterProjectileTentacles', 'ResolveBeholsterProjectilePrefab')
        'src/EtgMultiplayerPlayerMeshes.cs' = @('CaptureLocalPlayerMesh', 'ResolvePlayerMeshSprite',
            'ReadQuadPattern', 'ValidQuadPattern', 'MaxPlayerMeshVertices')
        'src/EtgMultiplayerMod.cs' = @('PluginVersion')
        'src/EtgMultiplayerProtocol.cs' = @('Revision', 'CompatibilityRevision')
    }
    $controls = @('candidate')
    if ($BaselineRevision) { $controls += 'baseline' }
    $ownerlessControl = $BaselineProfile -eq 'OwnerlessShooter'
    foreach ($control in $controls) {
        $revision = if ($control -eq 'baseline') { $BaselineRevision } else { '' }
        $members = [Collections.Generic.List[string]]::new()
        $protocol = [Collections.Generic.List[string]]::new()
        $meshText = Read-Source 'src/EtgMultiplayerPlayerMeshes.cs' $revision
        $requests['src/EtgMultiplayerPlayerMeshes.cs'] = @('CaptureLocalPlayerMesh', 'ResolvePlayerMeshSprite',
            'ReadQuadPattern', 'ValidQuadPattern', 'MaxPlayerMeshVertices')
        if ($meshText.Contains('playerMeshIndices')) { $requests['src/EtgMultiplayerPlayerMeshes.cs'] += 'playerMeshIndices' }
        $mapped = $meshText.Contains('ResolveLocalBeamGunId')
        if ($mapped) {
            $requests['src/EtgMultiplayerPlayerMeshes.cs'] += 'ResolveLocalBeamGunId'
            $requests['src/EtgMultiplayerWeapons.cs'] = @('NoRemoteGun','ToWireGunId','FromWireGunId','ResolveWireGun')
        } else { $requests.Remove('src/EtgMultiplayerWeapons.cs') }
        foreach ($relative in $requests.Keys) {
            $source = Read-Source $relative $revision
            $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
            $className = if ($relative -eq 'src/EtgMultiplayerProtocol.cs') { 'WireProtocol' } else { 'EtgMultiplayerPlugin' }
            foreach ($name in $requests[$relative]) {
                $nodes = @($syntax.DescendantNodes() | Where-Object {
                    if ($_.Parent.Identifier.ValueText -cne $className) { return $false }
                    if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                        return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                    }
                    return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
                })
                if ($control -eq 'baseline' -and $nodes.Count -eq 0 -and $name -in @('TryGunShotModule', 'GunShotProjectileAt')) { continue }
                if ($nodes.Count -ne 1) { throw "Expected one member $relative / $name" }
                $text = $source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
                if ($className -eq 'WireProtocol') { $protocol.Add($text) } else { $members.Add($text) }
            }
        }
        $slice = Join-Path $run "$control-Slices.cs"
        $executable = Join-Path $run "$control-ShotVariants.exe"
        $generated.Add($slice)
        $generated.Add($executable)
        [IO.File]::WriteAllText($slice,
            "using System; using System.Collections; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($members -join "`n") + "`n} public static class WireProtocol {`n" + ($protocol -join "`n") + "`n} }",
            [Text.UTF8Encoding]::new($false))
        $sources = @($slice, (Join-Path $PSScriptRoot 'PlayerShotVariantCatalogTests.cs'))
        if ($mapped) {
            $sources += (Join-Path $PSScriptRoot 'MeshStockCatalogBoundary.cs'), (Join-Path $project 'src/EtgMultiplayerCompatBeamRelay.cs')
        }
        foreach ($name in @('EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerProjectileTemplateKey.cs',
            'EtgMultiplayerProjectileTemplateCache.cs')) {
            $path = Join-Path $run "$control-$name"
            $generated.Add($path)
            [IO.File]::WriteAllText($path, (Read-Source "src/$name" $revision), [Text.UTF8Encoding]::new($false))
            $sources += $path
        }
        $entry = [ordered]@{ control = $control; compilerExit = $null; testExit = $null; checks = 0; failures = @() }
        $result.runs += $entry
        $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
        $compilerArguments = @('/noconfig', '/nologo', '/utf8output', '/langversion:5',
            '/r:System.dll', '/r:System.Core.dll', "/out:$executable")
        if ($control -eq 'candidate' -or $ownerlessControl) { $compilerArguments += '/define:LINK_MESH_1131' }
        if ($mapped) { $compilerArguments += '/define:MAPPED_GUNS' }
        $compilerArguments += $sources
        & $compiler @compilerArguments 2>&1 |
            Set-Content -LiteralPath (Join-Path $run "$control-compile.log") -Encoding utf8
        $entry.compilerExit = $LASTEXITCODE
        if ($entry.compilerExit -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $lines = @(& $executable 2>&1)
        $entry.testExit = $LASTEXITCODE
        $lines | Set-Content -LiteralPath (Join-Path $run "$control-test.log") -Encoding utf8
        $lines | Write-Output
        $summary = @($lines | Where-Object { $_ -match '^SHOT-VARIANT-CATALOG checks=\d+ failures=\d+$' })
        if ($summary.Count -ne 1) { throw "$control fixture did not finish." }
        $null = $summary[0] -match 'checks=(\d+) failures=(\d+)'
        $entry.checks = [int]$Matches[1]
        $entry.failures = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
        if ($control -eq 'candidate') {
            if ($entry.testExit -ne 0 -or $entry.failures.Count -ne 0) { throw 'Candidate fixture failed.' }
        } else {
            $requiredFailures = @('enemy-ownerless-shooter-bank-capture', 'enemy-ownerless-shooter-gun-capture')
            if (-not $ownerlessControl) {
                $requiredFailures += @('395-swapped-canonical-template', '395-trail-capture-and-resolve',
                    '464-beam-mesh-0', '464-beam-mesh-1', '184-final-source-gun', '184-native-casing-selection',
                    '91-final-projectile-appended', '6-source-before-alias-0',
                    'enemy-swap-registration', 'beholster-swap-registration',
                    'enemy-charge-registration', 'beholster-charge-registration',
                    'enemy-swap-30-to-79-cache', 'beholster-charge-77-to-30-cache')
            } elseif ($entry.failures.Count -ne $requiredFailures.Count) {
                throw 'Current baseline did not report exactly the ownerless shooter failures.'
            }
            if ($entry.testExit -ne 1) { throw 'Baseline did not report behavioral failure.' }
            foreach ($required in $requiredFailures) {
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
    $active = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($active.Count) { throw 'Output has active consumers.' }
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -cne $runOwner) { throw 'Generated output owner or location changed.' }
        Remove-Item -LiteralPath $path
    }
    $result.cleanup = 'Generated slices and executables removed; compile/test logs and result retained.'
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed-offline') { exit 1 }
exit 0
