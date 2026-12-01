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

$exploderPath = Join-Path $project 'src\EtgMultiplayerCompatExploderVfx.cs'
$exploderText = [IO.File]::ReadAllText($exploderPath)
$exploderRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($exploderText).GetRoot()
$exploderNodes = @($exploderRoot.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatVfxEventOwner', 'CompatExploderSuppressReason')) -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @('CompatExploderVfxWire', 'CompatExploderVfxGate'))
})
if ($exploderNodes.Count -lt 4) { throw "Expected 4 CompatExploderVfx types, found $($exploderNodes.Count)" }
$extracted = "using System;`nusing System.Runtime.InteropServices;`nnamespace EtgMultiplayer {`n" +
    (($exploderNodes | ForEach-Object { $exploderText.Substring($_.Span.Start, $_.Span.Length) }) -join "`n") +
    "`n}`n"

$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-bh-vfx-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir -Force
$extractedCs = Join-Path $tempDir 'ExploderExtracted.cs'
$exe = Join-Path $tempDir 'BulletHellVfxAudioPoolTests.exe'
try {
    [IO.File]::WriteAllText($extractedCs, $extracted, [Text.UTF8Encoding]::new($false))
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /optimize+ /warn:0 "/out:$exe" `
        (Join-Path $project 'src\EtgMultiplayerProtocol.cs') `
        (Join-Path $project 'src\EtgMultiplayerReliableStream.cs') `
        (Join-Path $project 'src\EtgMultiplayerProjectileDestroyAudioWire.cs') `
        $extractedCs `
        (Join-Path $PSScriptRoot 'BulletHellVfxAudioPoolTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: exit=$LASTEXITCODE" }
    & $exe $project
    if ($LASTEXITCODE -ne 0) { throw "BulletHellVfxAudioPoolTests failed: exit=$LASTEXITCODE" }
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
