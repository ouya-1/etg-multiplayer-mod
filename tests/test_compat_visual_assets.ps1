#requires -Version 7.0
# Offline CLR test suite for PR12 external visual asset registry + EnemyTransmogrify consumer.
# Supports -SourceRevision <rev> (e.g. f74ec9da) for behavioral baseline failure comparison.
param([string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'

$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $env:TEMP ('etgm-compat-visual-assets-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"output=$out source=$(if ($SourceRevision) { $SourceRevision } else { 'working-tree' })"

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Read-RepoFile([string]$relPath) {
    if ($SourceRevision) {
        $lines = & git -C $project show "${SourceRevision}:$relPath" 2>$null
        if ($LASTEXITCODE -ne 0) { return $null }
        return ($lines -join "`n")
    }
    $full = Join-Path $project $relPath
    if (-not (Test-Path -LiteralPath $full)) { return $null }
    return [IO.File]::ReadAllText($full)
}

$visualAssetsSource = Read-RepoFile 'src/EtgMultiplayerCompatVisualAssets.cs'
$transmogrifySource = Read-RepoFile 'src/EtgMultiplayerEnemyTransmogrify.cs'
$wireSource = Read-RepoFile 'src/EtgMultiplayerEnemyTransmogrifyWire.cs'
$protocolSource = Read-RepoFile 'src/EtgMultiplayerProtocol.cs'
$reliableStreamSource = Read-RepoFile 'src/EtgMultiplayerReliableStream.cs'
if (-not $transmogrifySource -or -not $wireSource -or -not $protocolSource -or -not $reliableStreamSource) {
    throw "Required product source missing for revision '$SourceRevision'"
}

$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($transmogrifySource)
$plugin = $tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
}
$methods = @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })

$extracted = New-Object System.Collections.Generic.List[string]
foreach ($name in @('ResolveTransmogrifyVfxPrefab', 'ResolveTransmogrifyVfxWireToken', 'IsSafeVanillaTransmogrifyVfxName')) {
    $matched = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($matched.Count -gt 1) { throw "Expected at most one method named $name" }
    if ($matched.Count -eq 1) { [void]$extracted.Add($matched[0].ToFullString()) }
}
if (-not ($methods.Identifier.ValueText -ccontains 'ResolveTransmogrifyVfxPrefab')) {
    throw 'Missing ResolveTransmogrifyVfxPrefab in EtgMultiplayerEnemyTransmogrify.cs'
}

# Extract the real host VFX token expression from EnemyTransmogrifyPrefix.
$prefix = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'EnemyTransmogrifyPrefix' })
if ($prefix.Count -ne 1) { throw 'Missing EnemyTransmogrifyPrefix' }
$vfxAssign = @($prefix[0].DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $_.Left.ToString() -ceq '__state.vfxName'
})
if ($vfxAssign.Count -ne 1) { throw 'Missing __state.vfxName assignment in EnemyTransmogrifyPrefix' }
$hostTokenExpr = $vfxAssign[0].Right.ToString()
[void]$extracted.Add("internal static string TestTransmogrifyWireToken(GameObject EffectVFX) { return " + $hostTokenExpr + "; }")

$consumerFile = Join-Path $out 'ConsumerProjection.cs'
[IO.File]::WriteAllText($consumerFile,
    "using System;`nusing UnityEngine;`nnamespace EtgMultiplayer {`n    public partial class EtgMultiplayerPlugin {`n" +
    ($extracted -join "`n") + "`n    }`n}")

$visualFile = Join-Path $out 'VisualAssets.cs'
if ($null -ne $visualAssetsSource) {
    [IO.File]::WriteAllText($visualFile, $visualAssetsSource)
} else {
    # Baseline has no EtgMultiplayerCompatVisualAssets.cs: provide a no-op shim so the exact same
    # test fixture compiles and fails behaviorally rather than failing at compile time.
    [IO.File]::WriteAllText($visualFile, @"
using System;
using UnityEngine;
namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatVisualAssetRegistry VisualAssets = new CompatVisualAssetRegistry();
        public static bool RegisterVisualAsset(string key, UnityEngine.Object asset) { return false; }
        public static bool TryResolveVisualAsset(string key, out UnityEngine.Object asset) { asset = null; return false; }
        public static bool TryResolveVisualAsset<T>(string key, out T asset) where T : UnityEngine.Object { asset = null; return false; }
        public static bool TryGetVisualAssetKey(UnityEngine.Object asset, out string key) { key = null; return false; }
        public static bool TryGetVisualAssetDigest(string key, out ulong digest) { digest = 0UL; return false; }
        public static bool TryResolveVisualAssetDigest(ulong digest, out UnityEngine.Object asset) { asset = null; return false; }
        public static bool TryResolveVisualAssetDigest<T>(ulong digest, out T asset) where T : UnityEngine.Object { asset = null; return false; }
        public static bool TryNormalizeVisualAssetKey(string key, out string normalized) { normalized = null; return false; }
    }
    internal sealed class CompatVisualAssetRegistry
    {
        internal const int MaxKeyBytes = 128;
        internal bool TryResolveField(byte[] data, int offset, int length, out UnityEngine.Object asset) { asset = null; return false; }
    }
}
"@)
}

$wireFile = Join-Path $out 'EnemyTransmogrifyWire.cs'
$protocolFile = Join-Path $out 'Protocol.cs'
$reliableFile = Join-Path $out 'ReliableStream.cs'
[IO.File]::WriteAllText($wireFile, $wireSource)
[IO.File]::WriteAllText($protocolFile, $protocolSource)
[IO.File]::WriteAllText($reliableFile, $reliableStreamSource)

$exe = Join-Path $out 'CompatVisualAssetsTests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
try {
    $compileOut = & $csc /nologo /langversion:5 /codepage:65001 /optimize+ /target:exe "/out:$exe" `
        $protocolFile $reliableFile $wireFile $visualFile $consumerFile (Join-Path $PSScriptRoot 'CompatVisualAssetsTests.cs') 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "Compile failed (exit=$LASTEXITCODE): $($compileOut -join "`n")"
    }
    & $exe
    $exitCode = $LASTEXITCODE
} finally {
    foreach ($f in @($exe, $consumerFile, $visualFile, $wireFile, $protocolFile, $reliableFile)) {
        if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
    }
    if (Test-Path -LiteralPath $out) { [IO.Directory]::Delete($out) }
}
exit $exitCode
