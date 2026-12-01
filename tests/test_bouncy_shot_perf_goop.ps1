param([string]$RoslynDirectory = '')

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "C# 5 compiler not found: $compiler" }
if (-not $RoslynDirectory) { $RoslynDirectory = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0' }
Add-Type -Path (Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $RoslynDirectory 'Microsoft.CodeAnalysis.CSharp.dll')

$vfxPath = Join-Path $project 'src\EtgMultiplayerCompatProjectileImpactVfx.cs'
$vfxText = [IO.File]::ReadAllText($vfxPath)
$vfxRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($vfxText).GetRoot()
$limiterNode = @($vfxRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CompatProjectileImpactVfxBurstLimiter'
})
if ($limiterNode.Count -ne 1) { throw 'Expected single CompatProjectileImpactVfxBurstLimiter class' }
$limiterSource = "using System;`nnamespace EtgMultiplayer {`n" + $vfxText.Substring($limiterNode[0].Span.Start, $limiterNode[0].Span.Length) + "`n}`n"

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-bpg-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir -Force
$limiterCs = Join-Path $tempDir 'BurstLimiterExtracted.cs'
$exe = Join-Path $tempDir 'BouncyShotPerfGoopRegressionTests.exe'
try {
    [IO.File]::WriteAllText($limiterCs, $limiterSource, [Text.UTF8Encoding]::new($false))
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /warn:0 "/out:$exe" `
        (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
        (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
        (Join-Path $project 'src\EtgMultiplayerGoopWire.cs') `
        $limiterCs `
        (Join-Path $PSScriptRoot 'BouncyShotPerfGoopRegressionTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: exit=$LASTEXITCODE" }
    & $exe $project
    if ($LASTEXITCODE -ne 0) { throw "BouncyShotPerfGoopRegressionTests failed: exit=$LASTEXITCODE" }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
