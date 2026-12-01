#requires -Version 7.0
param([string]$RoslynDirectory = '')

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "C# 5 compiler not found: $compiler" }
if (-not $RoslynDirectory) { $RoslynDirectory = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0' }
Add-Type -Path (Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.CSharp.dll')

# Extract CompatExploderVfx types
$exploderPath = Join-Path $project 'src\EtgMultiplayerCompatExploderVfx.cs'
$exploderText = [IO.File]::ReadAllText($exploderPath)
$exploderRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($exploderText).GetRoot()
$exploderNodes = @($exploderRoot.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatVfxEventOwner', 'CompatExploderSuppressReason')) -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatExploderVfxWire', 'CompatExploderVfxGate'))
})
$extractedExploder = "using System;`nusing System.Runtime.InteropServices;`nnamespace EtgMultiplayer {`n" +
    (($exploderNodes | ForEach-Object { $exploderText.Substring($_.Span.Start, $_.Span.Length) }) -join "`n") +
    "`n}`n"

# Extract HostProjectileMinCorrectionInterval + constants from EtgMultiplayerProjectiles.cs
$projPath = Join-Path $project 'src\EtgMultiplayerProjectiles.cs'
$projText = [IO.File]::ReadAllText($projPath)
$projRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projText).GetRoot()
$constNodes = @($projRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables[0].Identifier.ValueText -in @(
        'HostProjectileDensityMidThreshold', 'HostProjectileDensityHighThreshold',
        'HostProjectileBaseMinInterval', 'HostProjectileMidDensityInterval', 'HostProjectileHighDensityInterval')
})
$methodNode = @($projRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'HostProjectileMinCorrectionInterval'
})
if ($constNodes.Count -ne 5 -or $methodNode.Count -ne 1) {
    throw "Expected 5 density constants and 1 HostProjectileMinCorrectionInterval method (got $($constNodes.Count) / $($methodNode.Count))"
}
$extractedThrottle = "using System;`nnamespace EtgMultiplayer { public static class EnemyThrottleProbe {`n" +
    (($constNodes | ForEach-Object { $projText.Substring($_.Span.Start, $_.Span.Length) }) -join "`n") + "`n" +
    $projText.Substring($methodNode[0].Span.Start, $methodNode[0].Span.Length) + "`n} }`n"

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-bh-stress-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir -Force
$exploderCs = Join-Path $tempDir 'ExploderExtracted.cs'
$throttleCs = Join-Path $tempDir 'ThrottleExtracted.cs'
$exe = Join-Path $tempDir 'BulletHellAuditStressTests.exe'
try {
    [IO.File]::WriteAllText($exploderCs, $extractedExploder, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($throttleCs, $extractedThrottle, [Text.UTF8Encoding]::new($false))
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /warn:0 "/out:$exe" `
        (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
        (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
        (Join-Path $project 'src\EtgMultiplayerProjectileDestroyAudioWire.cs') `
        $exploderCs `
        $throttleCs `
        (Join-Path $PSScriptRoot 'BulletHellAuditStressTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: exit=$LASTEXITCODE" }
    & $exe $project
    if ($LASTEXITCODE -ne 0) { throw "BulletHellAuditStressTests failed: exit=$LASTEXITCODE" }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
