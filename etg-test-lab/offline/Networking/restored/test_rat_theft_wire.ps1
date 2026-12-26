Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$wireFile = Resolve-EtgmSrc $root 'EtgMultiplayerRatTheftWire.cs'
$rulesFile = Resolve-EtgmSrc $root 'EtgMultiplayerMasteryHiddenFloorRules.cs'

$testCode = @'
using System;
using System.Text;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 255;
    }
}

public static class RatTheftWireSelfTest
{
    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
    }

    public static void Run()
    {
        // 1. TrackPickup host allowance rules
        Require(RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, false, false),
            "Host public drop should be stealable");
        Require(RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, true, true, false, false),
            "Host player-dropped owned item should be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, true, false, false, false),
            "Host hidden personal non-dropped loot must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            false, true, 0, false, false, false, false, true, false, false),
            "Client must NEVER allow local rat theft on tracked pickups");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 1, false, false, false, false, false, false, false),
            "Pedestal pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, true, false, false, true, false, false),
            "Selling pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, true, false, false, false, false),
            "Rainbow chest pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, true, false),
            "Native IgnoredByRat item must remain ignored");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, false, true),
            "Rat ring replacement must remain ignored by rat");

        // 2. Rat ring floor charge ledger rules
        Require(!RatTheftRules.HasUnusedRatRingCharge(0, 0), "0 rings -> no charge");
        Require(RatTheftRules.HasUnusedRatRingCharge(1, 0), "1 ring, 0 used -> has charge");
        Require(!RatTheftRules.HasUnusedRatRingCharge(1, 1), "1 ring, 1 used -> exhausted");
        Require(RatTheftRules.HasUnusedRatRingCharge(2, 1), "2 rings, 1 used -> 1 remaining");
        Require(!RatTheftRules.HasUnusedRatRingCharge(2, 2), "2 rings, 2 used -> exhausted");

        // 3. Wire round-trip: Start, Cancel, Complete (including UTF-8 Chinese name + FlagUsedRing)
        byte rev = WireProtocol.Revision;
        byte[] startPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 42, 12.5f, -3.25f, "AK-47");
        Require(startPkt != null, "Start packet written");
        RatTheftVisualWire.Frame frame;
        Require(RatTheftVisualWire.TryRead(startPkt, rev, out frame), "Start packet parsed");
        Require(frame.Kind == RatTheftVisualWire.KindStart && frame.Flags == 0 && frame.NetId == 42
            && frame.X == 12.5f && frame.Y == -3.25f && frame.TargetItemName == "AK-47", "Start fields match");

        byte[] cancelPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindCancel, 0, 42, 12.5f, -3.25f, "");
        Require(cancelPkt != null && cancelPkt.Length == RatTheftVisualWire.HeaderSize, "Cancel packet minimal size");
        Require(RatTheftVisualWire.TryRead(cancelPkt, rev, out frame) && frame.Kind == RatTheftVisualWire.KindCancel
            && frame.TargetItemName == "", "Cancel fields match");

        byte[] completePkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete,
            RatTheftVisualWire.FlagUsedRing, 99, 100.0f, 55.5f, "机智的老鼠戒指");
        Require(completePkt != null && RatTheftVisualWire.TryRead(completePkt, rev, out frame), "Complete UTF-8 parsed");
        Require(frame.Kind == RatTheftVisualWire.KindComplete && frame.Flags == RatTheftVisualWire.FlagUsedRing
            && frame.NetId == 99 && frame.TargetItemName == "机智的老鼠戒指", "Complete UTF-8 fields match");

        // Long UTF-8 name truncation on safe boundary
        string longCn = new string('鼠', 60); // 180 UTF-8 bytes > 128
        byte[] truncPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete, 0, 7, 1f, 2f, longCn);
        Require(truncPkt != null && truncPkt.Length <= RatTheftVisualWire.HeaderSize + RatTheftVisualWire.MaxNameBytes,
            "Truncated packet within max size");
        Require(RatTheftVisualWire.TryRead(truncPkt, rev, out frame) && frame.TargetItemName.Length == 42,
            "Truncated UTF-8 preserves valid Chinese characters (42*3=126 <= 128)");
        Require(!frame.TargetItemName.Contains("�"), "Truncated UTF-8 contains no replacement character");

        string boundaryName = new string('A', 127) + "鼠";
        byte[] boundaryPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete, 0, 8, 1f, 2f, boundaryName);
        Require(boundaryPkt != null && RatTheftVisualWire.TryRead(boundaryPkt, rev, out frame)
            && frame.TargetItemName == new string('A', 127),
            "Truncation drops the incomplete multibyte character at the 128-byte boundary");

        // Malformed packets rejected
        Require(RatTheftVisualWire.Write(rev, 0, 0, 1, 0f, 0f, "") == null, "Kind 0 rejected");
        Require(RatTheftVisualWire.Write(rev, 4, 0, 1, 0f, 0f, "") == null, "Kind 4 rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 2, 1, 0f, 0f, "") == null, "Bad flags rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 0, 0f, 0f, "") == null, "NetId 0 rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 1, float.NaN, 0f, "") == null, "NaN rejected");
        byte[] badRev = (byte[])startPkt.Clone();
        badRev[7] = (byte)(rev - 1);
        Require(!RatTheftVisualWire.IsCompletePacket(badRev, rev), "Wrong revision rejected");
        byte[] badLen = new byte[startPkt.Length - 1];
        Array.Copy(startPkt, badLen, badLen.Length);
        Require(!RatTheftVisualWire.IsCompletePacket(badLen, rev), "Truncated wire packet rejected");
        byte[] badUtf8 = (byte[])startPkt.Clone();
        badUtf8[20] = 1;
        badUtf8[21] = 0;
        badUtf8[22] = 0x80;
        Require(!RatTheftVisualWire.IsCompletePacket(badUtf8, rev), "Invalid UTF-8 payload rejected");

        // 4. Remote peer rat-block rule
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 50f, false, false, 0, false),
            "Remote peer within 10 tiles blocks rat");
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, true, false, 0, false),
            "Remote peer in same room blocks rat");
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, false),
            "Remote peer in connected room blocks on retry");
        Require(!MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, true),
            "TV in connected room does not block on retry (matches vanilla)");
    }
}
'@

$tmpDir = Join-Path $env:TEMP ("etgm-rat-theft-test-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null
try {
    $testFile = Join-Path $tmpDir 'RatTheftWireSelfTest.cs'
    Set-Content -Path $testFile -Value $testCode -Encoding UTF8
    Add-Type -Path @($wireFile, $rulesFile, $testFile)
    [RatTheftWireSelfTest]::Run()
    Write-Host "RAT_THEFT_WIRE_TESTS_PASSED"
} finally {
    Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
}
