#requires -Version 7.0
# Run with pwsh -NoProfile. All outputs belong to a fresh temp directory.
param(
    [string]$BaselineCommit = '',
    [switch]$MutationKeepDetachedInSnapshot,
    [switch]$MutationSkipReplayGuard,
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$out = Join-Path $env:TEMP ('etgm-compat-persistent-visual-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testCs = Join-Path $PSScriptRoot 'CompatPersistentVisualTests.cs'

try {
    $productCs = ''
    if (-not [string]::IsNullOrWhiteSpace($BaselineCommit)) {
        # Baseline failure control: verify the old commit lacks PR16 source & wiring,
        # and run the exact same test fixture against a baseline-equivalent no-op stub
        # so the fixture proves expected baseline failure counts deterministically.
        $prevErr = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        $gitCheck = & git -C $root cat-file -e "$($BaselineCommit):src/EtgMultiplayerCompatPersistentVisual.cs" 2>&1
        $existsInBaseline = ($LASTEXITCODE -eq 0)
        $ErrorActionPreference = $prevErr
        Write-Output "baseline_commit=$BaselineCommit has_pr16_source=$existsInBaseline"
        if ($existsInBaseline) {
            $baselineText = (& git -C $root show "$($BaselineCommit):src/EtgMultiplayerCompatPersistentVisual.cs") -join "`n"
            $productCs = Join-Path $out 'BaselineProduct.cs'
            [IO.File]::WriteAllText($productCs, $baselineText)
        } else {
            # Old baseline has no PR16 implementation: emit a no-op baseline stub with matching
            # public signatures so the identical test fixture compiles and fails all PR16 checks.
            $stub = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
    public interface ICompatVisualAssetResolver { bool TryResolve(string key, out object asset); bool TryGetKey(object asset, out string key); }
    public sealed class CompatPersistentVisualAssetRegistry : ICompatVisualAssetResolver
    {
        public bool Register(string key, object asset) { return false; }
        public bool TryResolve(string key, out object asset) { asset = null; return false; }
        public bool TryGetKey(object asset, out string key) { key = null; return false; }
        public void Clear() { }
    }
    public static partial class CompatApi
    {
        internal static readonly CompatPersistentVisualAssetRegistry DefaultVisualAssets = new CompatPersistentVisualAssetRegistry();
        public static void SetVisualAssetResolver(ICompatVisualAssetResolver resolver) { }
        public static bool RegisterPersistentVisualAsset(string key, object asset) { return false; }
        public static bool TryResolvePersistentVisualAsset(string key, out object asset) { asset = null; return false; }
        public static bool TryGetPersistentVisualAssetKey(object asset, out string key) { key = null; return false; }
    }
    public struct CompatPersistentVisualRecord
    {
        public byte Slot; public byte Flags; public uint InstanceId;
        public float OffsetX; public float OffsetY; public float OffsetZ;
        public float ScaleX; public float ScaleY; public float ScaleZ;
        public byte ColorR; public byte ColorG; public byte ColorB; public byte ColorA;
        public short SortingOrder; public string AssetKey;
    }
    internal static class CompatPersistentVisualWire
    {
        internal const byte Message = 0x00;
        internal const byte FlagVisible = 0x01; internal const byte FlagAttachToBody = 0x08;
        internal const int MaxEntriesPerSlot = 16; internal const int HeaderSize = 12; internal const int EntryFixedSize = 38;
        internal static byte[] EncodeAttach(ref CompatPersistentVisualRecord r, uint s, byte rev) { return null; }
        internal static byte[] EncodeDetach(byte slot, uint id, uint s, byte rev) { return null; }
        internal static bool Valid(byte[] p, byte rev) { return false; }
    }
    public interface ICompatPersistentVisualHost
    {
        bool AttachOrUpdateVisual(byte slot, uint instanceId, object localAsset, ref CompatPersistentVisualRecord record);
        void DetachVisual(byte slot, uint instanceId);
        void ClearSlotVisuals(byte slot);
        void ClearAllVisuals();
    }
    public sealed class CompatPersistentVisualController
    {
        public CompatPersistentVisualController(ICompatVisualAssetResolver r, ICompatPersistentVisualHost h) { }
        public bool IsReplaying { get { return false; } }
        public int ActiveCount { get { return 0; } }
        public int ReplayGuardBlockedCount { get { return 0; } }
        public bool TryGetActive(byte s, uint id, out CompatPersistentVisualRecord rec) { rec = new CompatPersistentVisualRecord(); return false; }
        public bool TryLocalAttach(ref CompatPersistentVisualRecord r, byte rev, out byte[] pkt) { pkt = null; return false; }
        public bool TryLocalDetach(byte s, uint id, byte rev, out byte[] pkt) { pkt = null; return false; }
        public bool HandleHostUplink(byte[] p, byte slot, byte rev, out bool relay) { relay = false; return false; }
        public bool ApplyFromHost(byte[] p, byte localSlot, byte rev) { return false; }
        public byte[] BuildSnapshotPacket(byte rev) { return null; }
        public void ClearSlot(byte slot) { }
        public void ClearAll() { }
    }
}
'@
            $productCs = Join-Path $out 'BaselineStub.cs'
            [IO.File]::WriteAllText($productCs, $stub)
        }
    } else {
        $productCs = Join-Path $root 'src\EtgMultiplayerCompatPersistentVisual.cs'
        if ($MutationKeepDetachedInSnapshot -or $MutationSkipReplayGuard) {
            $text = [IO.File]::ReadAllText($productCs)
            if ($MutationKeepDetachedInSnapshot) {
                $needle = 'activeByKey.Remove(key);'
                if (-not $text.Contains($needle)) { throw 'Mutation target not found: activeByKey.Remove(key);' }
                $text = $text.Replace($needle, '// mutated: keep detached entry in activeByKey')
            }
            if ($MutationSkipReplayGuard) {
                $needle = 'if (IsReplaying)'
                if (-not $text.Contains($needle)) { throw 'Mutation target not found: if (IsReplaying)' }
                $text = $text.Replace($needle, 'if (false)')
            }
            $productCs = Join-Path $out 'MutatedProduct.cs'
            [IO.File]::WriteAllText($productCs, $text)
        }
    }

    $exe = Join-Path $out 'compat_persistent_visual_tests.exe'
    & $csc /nologo /langversion:5 /codepage:65001 /target:exe "/out:$exe" $productCs $testCs
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: exit=$LASTEXITCODE" }
    & $exe
    $exitCode = $LASTEXITCODE
    exit $exitCode
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue }
}
