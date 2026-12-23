using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal enum CoopRevivalKind : byte
    {
        Ordinary,
        FriendshipCookie,
        HeroSacrifice,
        Chest,
        ChestImmediate,
        Boss
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo NativeHeroSacrifice = AccessTools.Method(typeof(PlayerController), "HandleDeath_CR");
        private static readonly MethodInfo NativeHeroPitRespawn = AccessTools.Method(typeof(PlayerController), "PitRespawn");
        private sealed class HeroSacrificeFlowCore
        {
            private PlayerController heroSacrificePlayer;
            private IEnumerator heroSacrificeRoutine;
            private int lastDownSlot = -1;
            private bool localHeroEligible;
            private bool localHeroFinished;

            internal PlayerController Player { get { return heroSacrificePlayer; } }
            internal IEnumerator Routine { get { return heroSacrificeRoutine; } }
            internal int LastDownSlot { get { return lastDownSlot; } }
            internal bool Eligible { get { return localHeroEligible; } }
            internal bool Finished { get { return localHeroFinished; } }

            internal void BeginEligibilityCheck()
            {
                localHeroEligible = false;
                localHeroFinished = false;
            }

            internal void QualifyCompanion() { localHeroEligible = true; }
            internal void RevokeEligibility() { localHeroEligible = false; }
            internal void RecordDown(int slot) { lastDownSlot = slot; }

            internal void BindAndCreateRoutine(EtgMultiplayerPlugin owner, PlayerController player)
            {
                heroSacrificePlayer = player;
                heroSacrificeRoutine = owner.RunHeroSacrifice(heroSacrificePlayer);
            }

            internal void MarkFinished() { localHeroFinished = true; }
            internal void DetachForRestore() { heroSacrificeRoutine = null; }
            internal void CompleteRestore() { localHeroFinished = false; }

            internal void ClearReferences()
            {
                heroSacrificePlayer = null;
                heroSacrificeRoutine = null;
            }

            internal void ResetAfterPause()
            {
                localHeroEligible = localHeroFinished = false;
                lastDownSlot = -1;
            }
        }

        private readonly HeroSacrificeFlowCore heroSacrificeFlow = new HeroSacrificeFlowCore();
        private PlayerController heroSacrificePlayer { get { return heroSacrificeFlow.Player; } }
        private IEnumerator heroSacrificeRoutine { get { return heroSacrificeFlow.Routine; } }
        private int lastDownSlot { get { return heroSacrificeFlow.LastDownSlot; } }
        private bool localHeroEligible { get { return heroSacrificeFlow.Eligible; } }
        private bool localHeroFinished { get { return heroSacrificeFlow.Finished; } }
        private int heroSacrificeSlot = -1;
        private bool heroSacrificePaused;
        private IEnumerator heroSacrificePitRoutine;

        private bool TryBeginHeroSacrifice()
        {
            if (IsClient) return heroSacrificeSlot >= 0;
            if (heroSacrificeSlot >= 0 && !CoopSlotConnected(heroSacrificeSlot))
            {
                ClearHeroSacrifice();
                BroadcastCoopLife();
                return false;
            }
            if (heroSacrificeSlot >= 0) return true;
            if (lastDownSlot < 0 || !CoopSlotConnected(lastDownSlot) || !CoopTeamWiped(-1)) return false;
            PlayerVitals vitals;
            bool eligible = lastDownSlot == 0 ? localHeroEligible
                : playerVitals.TryGetValue(lastDownSlot, out vitals) && (vitals.flags & 8) != 0;
            if (!eligible) return false;
            Vector2 position;
            if (!TryCoopPosition(lastDownSlot, out position)) return false;
            CoopLife life = GetCoopLife(lastDownSlot);
            life.anchor = position;
            life.revival = CoopRevivalKind.HeroSacrifice;
            life.reviveFloor = hostFloorCounter;
            SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
            ApplyHeroSacrificePause();
            if (lastDownSlot == 0) ApplyLocalCoopRevival();
            BroadcastCoopLife();
            return true;
        }

        private void ApplyHeroSacrificePause()
        {
            heroSacrificeSlot = -1;
            foreach (KeyValuePair<int, CoopLife> entry in coopLives)
                if (entry.Value.revival == CoopRevivalKind.HeroSacrifice && entry.Value.downed)
                {
                    heroSacrificeSlot = entry.Key;
                    break;
                }
            bool paused = heroSacrificeSlot >= 0;
            if (paused == heroSacrificePaused) return;
            heroSacrificePaused = paused;
            GameManager game = GameManager.HasInstance ? GameManager.Instance : null;
            if (game == null) return;
            if (paused) game.PauseRaw(true);
            else if (gunSoulReset == null && !settlementVisible && !settlementPending)
            {
                game.ForceUnpause();
                game.PreventPausing = false;
            }
        }

        public static IEnumerable<CodeInstruction> HeroSacrificeTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo unpause = AccessTools.Method(typeof(GameManager), "ForceUnpause");
            MethodInfo prevent = AccessTools.PropertySetter(typeof(GameManager), "PreventPausing");
            MethodInfo multiplier = AccessTools.Method(typeof(BraveTime), "ClearMultiplier");
            MethodInfo heal = AccessTools.Method(typeof(HealthHaver), "FullHeal");
            MethodInfo knockback = AccessTools.Method(typeof(Exploder), "DoRadialKnockback");
            MethodInfo pitRespawn = NativeHeroPitRespawn;
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                string replacement = null;
                if (instruction.Calls(unpause)) replacement = "HeroSacrificeUnpause";
                else if (instruction.Calls(prevent)) replacement = "HeroSacrificePreventPausing";
                else if (instruction.Calls(multiplier)) replacement = "HeroSacrificeClearMultiplier";
                else if (instruction.Calls(heal)) replacement = "HeroSacrificeFullHeal";
                else if (instruction.Calls(knockback)) replacement = "HeroSacrificeKnockback";
                else if (instruction.Calls(pitRespawn)) replacement = "HeroSacrificePitRespawn";
                if (replacement != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacement);
                }
                yield return instruction;
            }
        }

        public static void HeroSacrificeUnpause(GameManager game)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heroSacrificePlayer == null) game.ForceUnpause();
        }

        public static void HeroSacrificePreventPausing(GameManager game, bool prevent)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heroSacrificePlayer == null) game.PreventPausing = prevent;
        }

        public static void HeroSacrificeClearMultiplier(GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heroSacrificePlayer == null) BraveTime.ClearMultiplier(source);
        }

        public static void HeroSacrificeFullHeal(HealthHaver health)
        {
            health.FullHeal();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.heroSacrificePlayer != null)
            {
                health.PreventAllDamage = plugin.coopSavedPreventDamage
                    || plugin.recoveryProtectedPlayer == plugin.heroSacrificePlayer;
                plugin.heroSacrificePlayer.specRigidbody.CollideWithOthers = plugin.coopSavedCollisions;
                if (plugin.coopSavedCollisions) OnHeroSacrificePlayerRestored(plugin.heroSacrificePlayer.specRigidbody);
            }
        }

        public static void HeroSacrificeKnockback(Vector3 position, float force, float radius)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heroSacrificePlayer == null) Exploder.DoRadialKnockback(position, force, radius);
        }

        public static IEnumerator HeroSacrificePitRespawn(PlayerController player, Vector2 splashPoint)
        {
            IEnumerator native = (IEnumerator)NativeHeroPitRespawn.Invoke(player, new object[] { splashPoint });
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.heroSacrificePlayer != player) return native;
            plugin.heroSacrificePitRoutine = plugin.RunHeroSacrificePit(native);
            return plugin.heroSacrificePitRoutine;
        }

        private IEnumerator RunHeroSacrificePit(IEnumerator native)
        {
            try
            {
                while (native.MoveNext()) yield return native.Current;
            }
            finally
            {
                heroSacrificePitRoutine = null;
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private IEnumerator RunHeroSacrifice(PlayerController player)
        {
            IEnumerator native = (IEnumerator)NativeHeroSacrifice.Invoke(player, null);
            bool completed = false;
            try
            {
                heroSacrificeFlow.RevokeEligibility();
                player.sprite.color = coopSavedColor;
                BraveTime.RegisterTimeScaleMultiplier(0f, GameManager.Instance.gameObject);
                AkSoundEngine.PostEvent("Stop_SND_All", player.gameObject);
                bool pending = native.MoveNext();
                AkSoundEngine.PostEvent("Play_UI_gameover_start_01", player.gameObject);
                while (pending)
                {
                    yield return native.Current;
                    pending = native.MoveNext();
                }
                completed = true;
                heroSacrificeFlow.MarkFinished();
                localVitals.sequence++;
                localRecoveryVitals.RequestImmediateReport();
                if (!IsClient)
                {
                    Exploder.DoRadialKnockback(player.CenterPosition, 50f, 5f);
                    CommitCoopRevival(0, localVitals.deaths, -1, hostFloorCounter, CoopRevivalKind.HeroSacrifice);
                    ApplyHeroSacrificePause();
                    BroadcastCoopLife();
                }
                while (heroSacrificePaused) yield return null;
                while (heroSacrificePitRoutine != null) yield return null;
                heroSacrificeFlow.DetachForRestore();
                RestoreCoopPlayer(false);
                heroSacrificeFlow.CompleteRestore();
                BeginLocalRecovery();
                BeginRevivalTraversalTrace();
            }
            finally
            {
                if (heroSacrificePitRoutine != null)
                {
                    IEnumerator pit = heroSacrificePitRoutine;
                    if (player != null) player.StopCoroutine(pit);
                    ((IDisposable)pit).Dispose();
                }
                heroSacrificeFlow.ClearReferences();
                IDisposable disposable = native as IDisposable;
                if (disposable != null) disposable.Dispose();
                if (!completed)
                {
                    if (GameManager.HasInstance && GameManager.Instance != null
                        && !GameManager.Instance.IsPaused && !GameManager.Instance.IsLoadingLevel)
                        BraveTime.ClearMultiplier(GameManager.Instance.gameObject);
                    if (native != null)
                    {
                        foreach (FieldInfo field in native.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                            if (field.Name.IndexOf("spotlightSprite", StringComparison.Ordinal) >= 0
                                || field.Name.IndexOf("pigVFX", StringComparison.Ordinal) >= 0
                                || field.Name.IndexOf("clockhairTransform", StringComparison.Ordinal) >= 0)
                            {
                                Component component = field.GetValue(native) as Component;
                                if (component != null) UnityEngine.Object.Destroy(component.gameObject);
                            }
                    }
                    if (Pixelator.HasInstance && Pixelator.Instance != null)
                    {
                        Pixelator.Instance.DoFinalNonFadedLayer = false;
                        Pixelator.Instance.FadeToColor(0.25f, Pixelator.Instance.FadeColor, reverse: true);
                        Pixelator.Instance.LerpToLetterbox(1f, 0.25f);
                    }
                    BraveInput.AllowPausedRumble = false;
                    if (player != null)
                    {
                        player.ToggleGunRenderers(true, "death");
                        player.ToggleHandRenderers(true, "death");
                        AccessTools.Method(typeof(PlayerController), "ToggleAttachedRenderers").Invoke(player, new object[] { true });
                        player.gameObject.SetLayerRecursively(LayerMask.NameToLayer("FG_Reflection"));
                    }
                }
            }
        }

        private void ClearHeroSacrifice()
        {
            try
            {
                if (heroSacrificeRoutine != null)
                {
                    IEnumerator routine = heroSacrificeRoutine;
                    StopCoroutine(routine);
                    ((IDisposable)routine).Dispose();
                }
            }
            finally
            {
                heroSacrificeFlow.ClearReferences();
                foreach (CoopLife life in coopLives.Values)
                    if (life.revival == CoopRevivalKind.HeroSacrifice) life.revival = CoopRevivalKind.Ordinary;
                ApplyHeroSacrificePause();
                heroSacrificeFlow.ResetAfterPause();
            }
        }

        static partial void OnHeroSacrificePlayerRestored(object playerBody);
    }
}
