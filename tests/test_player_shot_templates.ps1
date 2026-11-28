#requires -Version 7.0
param([string]$OutputDirectory, [string]$BaselineRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-shot-templates-' + [Guid]::NewGuid().ToString('N'))
}
if (-not $run.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $run)) { throw 'Output must be a fresh TEMP child.' }
$ancestor = Get-Item -LiteralPath (Split-Path -Parent $run)
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
$generated = Join-Path $run 'ProductSlices.cs'
$executable = Join-Path $run 'ShotTemplates.exe'
$scratch = @($generated, $executable)
$result = [ordered]@{ status='incomplete'; baseline=$BaselineRevision; compilerExit=$null; testExit=$null;
    nativeExecution=$false; boundary='Actual product resolver methods; game resources and Unity sprite lookup are fixtures.' }
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $requests = [ordered]@{
        'src/EtgMultiplayerPlayerShots.cs' = @('PlayerShotSprite', 'DescribeGunShot', 'PlayerShotFrameMatches',
            'ResolvePlayerShotPrefab', 'DescribePlayerShot')
        'src/EtgMultiplayerProjectiles.cs' = @('ProjectileMatches')
    }
    $newGunMap = -not $BaselineRevision -or (git -C $project show "${BaselineRevision}:src/EtgMultiplayerWeapons.cs" | Select-String -SimpleMatch 'private ushort ToWireGunId(' -Quiet)
    if ($newGunMap) { $requests['src/EtgMultiplayerWeapons.cs'] = @('ToWireGunId','FromWireGunId','ResolveWireGun') }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($relative in $requests.Keys) {
        $source = if ($BaselineRevision) {
            $text = git -C $project show "${BaselineRevision}:$relative"
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline.' }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project $relative)) }
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        foreach ($name in $requests[$relative]) {
            $nodes = @($syntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
            })
            if ($nodes.Count -ne 1) { throw "Expected one method $name" }
            $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
        if ($relative -eq 'src/EtgMultiplayerPlayerShots.cs') {
            foreach ($name in @('TryGunShotModule', 'GunShotProjectileAt')) {
                $nodes = @($syntax.DescendantNodes() | Where-Object {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                    $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
                })
                if ($nodes.Count -eq 1) { $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)) }
                elseif (-not $BaselineRevision -or $nodes.Count -gt 1) { throw "Expected one method $name" }
            }
        }
    }
    if ($BaselineRevision -and ($members -match 'PlayerShotSourceGun\(projectile\)')) {
        # PR06 briefly recorded the gun object rather than its ID. Use that revision's lookup and backing field.
        $text = git -C $project show "${BaselineRevision}:src/EtgMultiplayerCompatShadowGuns.cs"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read historical shot source.' }
        $nodes = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($text -join "`n")).GetRoot().DescendantNodes()
        foreach ($node in $nodes) {
            if ($node.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
                ($node.Identifier.ValueText -ceq 'PlayerShotSourceGun' -or
                 $node.Declaration.Variables.Identifier.ValueText -in 'secondaryShotSources', 'firedShotSources')) {
                $members.Add($node.ToString())
            }
        }
    }
    $wrapper = "using System; using System.Collections.Generic;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }"
    [IO.File]::WriteAllText($generated, $wrapper, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $catalog = if ($newGunMap) {
        '/define:WEAPON_WIRE'
        Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
        foreach ($name in 'EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatPickups.cs') {
            if ($BaselineRevision) {
                $text = git -C $project show "${BaselineRevision}:src/$name"
                if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $name" }
                $path = Join-Path $run $name
                $scratch += $path
                [IO.File]::WriteAllText($path, ($text -join "`n"))
                $path
            } else { Join-Path $project "src/$name" }
        }
    } else { @() }
    & $compiler /noconfig /nologo /utf8output /langversion:5 /r:System.dll /r:System.Core.dll "/out:$executable" @catalog $generated (Join-Path $PSScriptRoot 'PlayerShotTemplateTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Template fixture compile failed.' }
    $lines = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $run 'test.log') -Encoding utf8
    $lines | Write-Output
    if ($result.testExit -ne 0) { throw 'Template fixture failed.' }
    $result.status = 'passed'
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
    if ((Get-Acl -LiteralPath $run).Owner -cne $owner) { throw 'Output owner changed.' }
    $active = @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($active.Count) { throw 'Output has active consumers.' }
    foreach ($path in $scratch) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint -or (Get-Acl -LiteralPath $path).Owner -cne $owner) {
                throw 'Output ownership or reparse changed.'
            }
            Remove-Item -LiteralPath $path
        }
    }
    $result.cleanup = 'Generated source and executable removed; logs and result retained.'
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed') { exit 1 }
