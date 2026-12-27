#requires -Version 7.0
param([ValidateSet(1)][int]$MaxParallel = 1)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
$ui = Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
$rulesCode = Get-Content -Raw -LiteralPath (Join-Path $ui 'EtgMultiplayerMinimapCoopRules.cs')

$harness = @'
using System;
namespace EtgMultiplayer
{
    public static class MinimapTeammateTeleportRuleTests
    {
        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception("ASSERT FAILED: " + msg);
        }

        public static void Run()
        {
            // 1. Hover radius scaling & floor
            Assert(Math.Abs(MinimapCoopRules.ResolveTeammateHoverRadius(0f) - 0.75f) < 0.0001f, "zero extent uses min radius");
            Assert(Math.Abs(MinimapCoopRules.ResolveTeammateHoverRadius(-2f) - 0.75f) < 0.0001f, "negative extent uses min radius");
            Assert(Math.Abs(MinimapCoopRules.ResolveTeammateHoverRadius(float.NaN) - 0.75f) < 0.0001f, "NaN extent uses min radius");
            Assert(Math.Abs(MinimapCoopRules.ResolveTeammateHoverRadius(0.5f) - 0.75f) < 0.0001f, "small sprite clamps to min radius");
            Assert(Math.Abs(MinimapCoopRules.ResolveTeammateHoverRadius(1.0f) - 1.15f) < 0.0001f, "large sprite scales by 1.15");

            // 2. Local initiation gates
            Assert(MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, false, false, true, false, true, false),
                "healthy out-of-combat player in normal room can initiate");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                false, false, false, false, false, false, false, false, true, false, true, false),
                "no session blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, true, false, false, false, false, false, true, false, true, false),
                "foyer blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, true, false, false, true, false, true, false),
                "downed local player blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, true, false, true, false, true, false),
                "local combat blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, false, true, true, false, true, false),
                "minecart blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, false, false, true, true, true, false),
                "CompletelyPreventLeaving blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, false, false, true, false, false, false),
                "CanTeleportFromRoom=false blocks");
            Assert(!MinimapCoopRules.CanLocalPlayerInitiateTeammateTeleport(
                true, false, false, false, false, false, false, false, true, false, true, true),
                "local cart active blocks");

            // 3. Target teammate eligibility gates
            Assert(MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, true, false, true, true, false, true),
                "living same-floor teammate in open room is valid");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                0, 0, true, true, false, true, true, false, true),
                "cannot target self slot");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, false, true, false, true, true, false, true),
                "different floor blocks");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, false, false, true, true, false, true),
                "hidden marker blocks");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, true, true, true, true, false, true),
                "downed teammate blocks by default policy");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, true, false, true, false, false, true),
                "sealed or combat target room blocks by default policy");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, true, false, true, true, true, true),
                "PreventMinimapUpdates target room blocks");
            Assert(!MinimapCoopRules.CanTargetTeammateForMinimapTeleport(
                1, 0, true, true, false, true, true, false, false),
                "target room CanTeleportFromRoom=false blocks");

            // 4. Closest candidate & deterministic tie-break
            Assert(MinimapCoopRules.IsBetterTeammateHoverCandidate(-1, float.MaxValue, 2, 0.25f, 0.5625f),
                "first candidate inside radius wins");
            Assert(!MinimapCoopRules.IsBetterTeammateHoverCandidate(-1, float.MaxValue, 2, 0.80f, 0.5625f),
                "candidate outside radius rejected");
            Assert(MinimapCoopRules.IsBetterTeammateHoverCandidate(2, 0.25f, 1, 0.25f, 0.5625f),
                "exact tie prefers lower slot");
            Assert(!MinimapCoopRules.IsBetterTeammateHoverCandidate(1, 0.25f, 2, 0.25f, 0.5625f),
                "exact tie rejects higher slot");
            Assert(MinimapCoopRules.IsBetterTeammateHoverCandidate(1, 0.25f, 3, 0.10f, 0.5625f),
                "strictly closer candidate wins regardless of slot");
        }
    }
}
'@

Add-Type -TypeDefinition ($harness + "`n" + $rulesCode) -CompilerOptions '/langversion:5'
[EtgMultiplayer.MinimapTeammateTeleportRuleTests]::Run()
Write-Output 'PASS minimap teammate teleport rules: radius, local gates, target gates, and candidate selection'
