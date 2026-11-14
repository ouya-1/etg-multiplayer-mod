#requires -Version 7.0
param([string]$OutputDirectory, [string]$BaselineRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-catalog-flow-' + [Guid]::NewGuid().ToString('N'))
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
$generated = [Collections.Generic.List[string]]::new()
$result = [ordered]@{status='incomplete';baseline=$BaselineRevision;compilerExit=$null;testExit=$null;
    nativeExecution=$false;cases=0;failures=0;
    boundary='Actual catalog, enemy definition/request/terminal and template resolution methods; native game objects, resource database, work budget and transport are fixtures.'}
function Read-Source([string]$Relative) {
    if (-not $BaselineRevision) { return [IO.File]::ReadAllText((Join-Path $project $Relative)) }
    $text = git -C $project show "${BaselineRevision}:$Relative"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $Relative" }
    return $text -join "`n"
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $requests = [ordered]@{
        'src/EtgMultiplayerWorld.cs' = @('BuildEnemyDefinition', 'HandleEnemyRequest', 'HandleEnemyTerminalDefinition',
            'CatalogIdFor', 'AddCatalogGuid', 'PublishDescriptorCatalog', 'ServiceCatalogBroadcast', 'BuildCatalogChunk',
            'HandleTemplateCatalogRequest', 'HandleTemplateCatalogChunk', 'RequestTemplateCatalog', 'TickCatalogRequests',
            'ClearCatalogSendCursors', 'CatalogAssembly', 'catalogAssembly', 'descriptorCatalog',
            'descriptorCatalogFingerprint', 'catalogRequestTimer', 'catalogSendCursor', 'catalogSendDeferred',
            'catalogBroadcastPending', 'catalogBroadcastCursor', 'catalogBroadcastChunks', 'catalogBroadcastDeferred',
            'catalogStreamsCompleted', 'catalogRequestsSent', 'catalogChunksSent', 'catalogRequestReason')
        'src/EtgMultiplayerProjectiles.cs' = @('ResolveEnemyTemplate')
    }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($relative in $requests.Keys) {
        $source = Read-Source $relative
        $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
        foreach ($name in $requests[$relative]) {
            $nodes = @($syntax.DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
                }
                return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
            })
            if ($nodes.Count -ne 1) { throw "Expected one member $relative / $name" }
            $members.Add($source.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
        }
    }
    $slicePath = Join-Path $run 'CatalogSlices.cs'
    $generated.Add($slicePath)
    [IO.File]::WriteAllText($slicePath,
        "using System; using System.Collections.Generic; using System.Text; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
    $sources = @($slicePath, (Join-Path $PSScriptRoot 'ProjectileCatalogFlowTests.cs'))
    foreach ($name in @('EtgMultiplayerProjectileDescriptor.cs', 'EtgMultiplayerProjectileDescriptorWire.cs')) {
        $path = Join-Path $run $name
        $generated.Add($path)
        [IO.File]::WriteAllText($path, (Read-Source "src/$name"), [Text.UTF8Encoding]::new($false))
        $sources += $path
    }
    $executable = Join-Path $run 'CatalogFlow.exe'
    $generated.Add($executable)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $compiler /noconfig /nologo /utf8output /langversion:5 /r:System.dll /r:System.Core.dll "/out:$executable" @sources 2>&1 |
        Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Catalog fixture compile failed.' }
    $lines = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $run 'test.log') -Encoding utf8
    $lines | Write-Output
    $summary = @($lines | Where-Object { $_ -match '^PROJECTILE-CATALOG cases=\d+ failures=\d+$' })
    if ($summary.Count -ne 1) { throw 'Catalog fixture did not finish.' }
    $null = $summary[0] -match 'cases=(\d+) failures=(\d+)'
    $result.cases = [int]$Matches[1]
    $result.failures = [int]$Matches[2]
    if ($result.testExit -ne 0) { throw 'Catalog fixture failed.' }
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
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path
        if ($item.DirectoryName -ine $run -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -cne $owner) { throw 'Generated output owner or location changed.' }
        Remove-Item -LiteralPath $path
    }
    $result.cleanup = 'Generated source/executable removed; logs and result retained.'
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
}
if ($result.status -ne 'passed') { exit 1 }
