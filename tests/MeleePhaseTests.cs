using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int meleeChecks, meleeFailures;

        private static void CheckMelee(bool condition, string name)
        {
            meleeChecks++;
            if (!condition) meleeFailures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static DualRig MeleeRig()
        {
            DualRig rig = new DualRig();
            rig.primary.IsHeroSword = true;
            rig.primary.shootAnimation = "slash";
            return rig;
        }

        private static void StartMelee(DualRig rig)
        {
            rig.primary.spriteAnimator.PlayingClip = "slash";
            rig.Write();
            rig.primary.spriteAnimator.PlayingClip = null;
            Time.unscaledTime += 0.1f;
        }

        public static int RunMeleePhases()
        {
            try
            {
                DualRig rig = MeleeRig();
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-idle");
                rig.primary.spriteAnimator.PlayingClip = "slash";
                byte[] packet = rig.Write();
                ushort operation = BitConverter.ToUInt16(packet, WeaponPhaseOffset + 1);
                CheckMelee(packet[WeaponPhaseOffset] == PhaseSlash, "melee-legal");
                Time.unscaledTime += 0.05f;
                packet = rig.Write();
                CheckMelee(packet[WeaponPhaseOffset] == PhaseSlash
                    && BitConverter.ToUInt16(packet, WeaponPhaseOffset + 1) == operation, "melee-repeat-operation");
                rig.primary.spriteAnimator.PlayingClip = null;
                Time.unscaledTime += 0.05f;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseSlash, "melee-short-tail");
                Time.unscaledTime += 0.2f;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-expired");
                rig.primary.spriteAnimator.PlayingClip = "slash";
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseSlash, "melee-next-swing");

                rig = MeleeRig();
                StartMelee(rig);
                Gun replacement = new Gun { PickupObjectId = rig.primary.PickupObjectId,
                    IsHeroSword = true, shootAnimation = "slash", spriteAnimator = new tk2dSpriteAnimator() };
                CheckMelee(rig.sender.SlashPhase(PhaseIdle, replacement) == PhaseIdle, "melee-same-id-other-gun");

                rig = MeleeRig();
                StartMelee(rig);
                rig.sender.SlashPhase(PhaseIdle, new Gun());
                CheckMelee(rig.sender.SlashPhase(PhaseIdle, rig.primary) == PhaseIdle, "melee-nonsword-return");

                rig = MeleeRig();
                StartMelee(rig);
                GameManager.Instance.PrimaryPlayer.CurrentGun = null;
                rig.Write();
                GameManager.Instance.PrimaryPlayer.CurrentGun = rig.primary;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-empty-return");

                rig = MeleeRig();
                rig.primary.spriteAnimator.PlayingClip = "slash";
                rig.Write();
                Time.unscaledTime += 0.2f;
                replacement.spriteAnimator.PlayingClip = "slash";
                rig.sender.SlashPhase(PhaseIdle, replacement);
                replacement.spriteAnimator.PlayingClip = null;
                Time.unscaledTime += 0.1f;
                CheckMelee(rig.sender.SlashPhase(PhaseIdle, replacement) == PhaseSlash, "melee-new-playing-gun-refresh");

                rig = MeleeRig();
                StartMelee(rig);
                rig.primary.IsReloading = true;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseReload, "melee-reload");

                rig = MeleeRig();
                StartMelee(rig);
                rig.primary.spriteAnimator.PlayingClip = rig.primary.reloadAnimation;
                CheckMelee(!rig.primary.IsReloading && rig.Write()[WeaponPhaseOffset] == PhaseReload,
                    "melee-native-reload-animation");
                rig.primary.spriteAnimator.PlayingClip = null;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-reload-end-clears-latch");

                rig = MeleeRig();
                rig.primary.IsHeroSword = false;
                rig.primary.spriteAnimator.PlayingClip = rig.primary.reloadAnimation;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-other-gun-clip-keeps-phase");

                rig = MeleeRig();
                StartMelee(rig);
                rig.primary.IsPreppedForThrow = true;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseThrowPrep, "melee-throw-prep");

                rig = MeleeRig();
                StartMelee(rig);
                rig.primary.transform.parent = null;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseThrownOut, "melee-thrown");

                rig = MeleeRig();
                StartMelee(rig);
                tk2dSpriteAnimator animator = rig.primary.spriteAnimator;
                rig.primary.spriteAnimator = null;
                rig.Write();
                rig.primary.spriteAnimator = animator;
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-missing-animator-return");

                rig = MeleeRig();
                StartMelee(rig);
                rig.primary.shootAnimation = null;
                rig.Write();
                rig.primary.shootAnimation = "slash";
                CheckMelee(rig.Write()[WeaponPhaseOffset] == PhaseIdle, "melee-missing-clip-return");
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR " + error);
                return 2;
            }
            Console.WriteLine("MELEE_PHASE checks=" + meleeChecks + " failures=" + meleeFailures
                + " nativeUnityExecution=false");
            return meleeFailures == 0 ? 0 : 1;
        }
    }
}

public static class MeleePhaseTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunMeleePhases(); }
}
