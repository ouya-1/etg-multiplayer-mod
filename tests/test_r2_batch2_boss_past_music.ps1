param()
$ErrorActionPreference = "Stop"

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

function Extract-Block([string]$relPath, [string]$pattern, [string]$label) {
    $text = Get-Content -LiteralPath (Resolve-EtgmSrc $repoRoot $relPath) -Raw -Encoding UTF8
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { throw "Failed to extract $label from $relPath" }
    return $m.Value
}

$tmpDir = Join-Path $env:TEMP ("etgm-batch2-tests-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
    $b07 = Extract-Block 'EtgMultiplayerReplicaDiscard.cs' '(?s)internal static bool ShouldExemptReplicaDiscard\(.*?\n        \}' 'ShouldExemptReplicaDiscard'
    $b08 = Extract-Block 'EtgMultiplayerPastSceneVisual.cs' '(?s)public const string SpriteFromTexturePrefix.*?\n        \}' 'ResolveMaterialTextureKey'
    $b09Enum = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal enum ParallelPunchoutMusicAction.*?\n        \}' 'ParallelPunchoutMusicAction'
    $b09Fn = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal static ParallelPunchoutMusicAction EvaluateParallelPunchoutMusicControl\(.*?\n        \}' 'EvaluateParallelPunchoutMusicControl'
    $b09 = $b09Enum + "`n" + $b09Fn
    $b10 = Extract-Block 'EtgMultiplayerPastScene.cs' '(?s)internal static Dictionary<string, List<string>> BuildBundlePrefabIndexFromNames\(.*?\n        \}' 'BuildBundlePrefabIndexFromNames'
    $b12 = Extract-Block 'EtgMultiplayerDragunIntroTransport.cs' '(?s)internal static bool ShouldAcceptDragunIntroForWorld\(.*?\n        \}' 'ShouldAcceptDragunIntroForWorld'

    $extractCs = Join-Path $tmpDir 'Batch2Extracted.cs'
    $extractCode = @"
using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class PastSceneCapture
    {
        $b08
    }

    public partial class EtgMultiplayerPlugin
    {
        $b07
        $b09
        $b10
        $b12
    }
}
"@
    [System.IO.File]::WriteAllText($extractCs, $extractCode, [System.Text.Encoding]::UTF8)

    $exePath = Join-Path $tmpDir "Batch2BossPastMusicTests.exe"
    $srcPath = Join-Path $PSScriptRoot "Batch2BossPastMusicTests.cs"
    & $csc /nologo /utf8output /langversion:5 /target:exe "/out:$exePath" $extractCs $srcPath
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to compile Batch2BossPastMusicTests.cs (exit $LASTEXITCODE)"
    }
    & $exePath
    if ($LASTEXITCODE -ne 0) {
        throw "Batch2BossPastMusicTests failed (exit $LASTEXITCODE)"
    }
}
finally {
    if (Test-Path $tmpDir) {
        Remove-Item -Recurse -Force $tmpDir -ErrorAction SilentlyContinue
    }
}
