using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool MuzzleFourCapturesThenScene()
        {
            MuzzleRig rig = MatterAntimatterRig(1.5f);
            rig.sender.reloadScenePendingGun = rig.held;
            rig.sender.reloadScenePendingBits = 3;
            for (int capture = 0; capture < 4; capture++) rig.Shoot();
            rig.Deliver();
            uint address = 274u | (1u << 16);
            byte firstFlags = rig.packet[WeaponPhaseOffset + 3];
            bool fireSample = rig.sender.gunVfxCaptured == 4 && rig.Count("live") == 4
                && firstFlags == (FlagFireCaptured | FlagFinalPool | FlagCriticalPool | FlagShotCountMask)
                && FireCount(firstFlags) == 4 && rig.Address == address
                && rig.receiver.currentPeer.remoteMuzzleOverrideAddress == address
                && rig.sender.gunVfxEvents.Count == 0 && rig.Count("override") == 4
                && rig.sender.reloadScenePendingBits == 3
                && object.ReferenceEquals(rig.sender.reloadScenePendingGun, rig.held)
                && rig.receiver.sceneSpawns == 0 && rig.receiver.sceneDigs == 0;
            rig.Draw(); rig.Draw();
            fireSample = fireSample && rig.Count("override") == 4
                && rig.receiver.sceneSpawns == 0 && rig.receiver.sceneDigs == 0;

            rig.Deliver();
            byte sceneFlags = rig.packet[WeaponPhaseOffset + 3];
            bool sceneSample = rig.packet[WeaponPhaseOffset] == PhaseIdle
                && sceneFlags == FlagShotCountMask && FireCount(sceneFlags) == 0
                && rig.Address == 0u && rig.sender.gunVfxOverrideAddress == 0u
                && rig.receiver.currentPeer.remoteMuzzleOverrideAddress == 0u
                && rig.sender.reloadScenePendingBits == 0 && rig.sender.reloadScenePendingGun == null
                && rig.receiver.sceneSpawns == 1 && rig.receiver.sceneDigs == 1;
            rig.Draw(); rig.Draw();
            return fireSample && sceneSample && rig.receiver.sceneSpawns == 1
                && rig.receiver.sceneDigs == 1 && rig.Count("override") == 4;
        }

        private static bool MuzzleReleaseArbitration(bool releaseFirst)
        {
            MuzzleRig rig = MatterAntimatterRig(1.5f);
            if (releaseFirst) rig.sender.QueueGunVfxEvent(rig.held, GunVfxLifeOrbRelease);
            rig.Shoot();
            if (!releaseFirst) rig.sender.QueueGunVfxEvent(rig.held, GunVfxLifeOrbRelease);

            rig.Write(PhaseIdle);
            byte firstFlags = rig.packet[WeaponPhaseOffset + 3];
            bool fireSample = rig.Count("live") == 1
                && firstFlags == (FlagFireCaptured | FlagFinalPool | FlagCriticalPool)
                && FireCount(firstFlags) == 1 && rig.Address == (274u | (1u << 16))
                && rig.sender.gunVfxEvents.Count == 1
                && rig.sender.gunVfxEvents.Peek().kind == GunVfxLifeOrbRelease
                && object.ReferenceEquals(rig.sender.gunVfxEvents.Peek().gun, rig.held);

            rig.Write(PhaseIdle);
            byte releaseFlags = rig.packet[WeaponPhaseOffset + 3];
            return fireSample && rig.packet[WeaponPhaseOffset] == PhaseIdle
                && releaseFlags == FlagLifeOrbRelease && FireCount(releaseFlags) == 0
                && rig.Address == 0u && rig.sender.gunVfxOverrideAddress == 0u
                && rig.sender.gunVfxEvents.Count == 0;
        }

        public static int RunChargeMuzzleArbitration()
        {
            Harmony harmony = new Harmony("etgm.fixture.charge-muzzle-arbitration");
            try
            {
                new EtgMultiplayerPlugin().InstallMuzzleFixture(harmony);
                MuzzleCase("muzzle-arbitration-four-captures-then-scene", MuzzleFourCapturesThenScene);
                MuzzleCase("muzzle-arbitration-release-before-override", delegate { return MuzzleReleaseArbitration(true); });
                MuzzleCase("muzzle-arbitration-release-after-override", delegate { return MuzzleReleaseArbitration(false); });
            }
            finally { Instance = null; GameManager.Instance = null; }
            Console.WriteLine("CHARGE-MUZZLE-ARBITRATION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class ChargeMuzzleArbitrationTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunChargeMuzzleArbitration(); }
}
