using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SequentialPastEntry
        {
            public int slot;
            public PlayableCharacters character;
            public string scene;
            public bool isCoopPast;
            public bool isGunslingerPast;
            public string displayName;
        }

        private sealed class SavedGunEntry
        {
            public int pickupId;
            public int ammo;
        }

        private sealed class PreArkLoadoutSnapshot
        {
            public struct ActiveEntry
            {
                public PickupState state;
                public int chargeCapacity;
            }

            public readonly List<SavedGunEntry> guns = new List<SavedGunEntry>();
            public readonly List<int> passiveIds = new List<int>();
            public readonly List<ActiveEntry> actives = new List<ActiveEntry>();
            public int currentGunPickupId = -1;
            public int keys;
            public int currency;
            public int blanks;
            public float armor;
            public float maxHealth;
            public float currentHealth;
        }

        private enum SequentialPastPhase
        {
            Idle = 0,
            ActivePast = 1,
            TransitionOverlay = 2,
            LoadingTarget = 3
        }

        private sealed class SequentialPastTransitionStateCore
        {
            private SequentialPastPhase sequentialPastPhase = SequentialPastPhase.Idle;
            private bool preArkLoadoutClearedByPriorPast;

            public bool TransitionLocked
            {
                get { return sequentialPastPhase == SequentialPastPhase.TransitionOverlay
                    || sequentialPastPhase == SequentialPastPhase.LoadingTarget; }
            }

            public bool NeedsLoadoutRestore { get { return preArkLoadoutClearedByPriorPast; } }

            public void BeginOverlay() { sequentialPastPhase = SequentialPastPhase.TransitionOverlay; }
            public void BeginTargetLoad() { sequentialPastPhase = SequentialPastPhase.LoadingTarget; }
            public void ResetTransition() { sequentialPastPhase = SequentialPastPhase.Idle; }

            public void OnHostFloorReady()
            {
                if (sequentialPastPhase == SequentialPastPhase.LoadingTarget)
                    sequentialPastPhase = SequentialPastPhase.ActivePast;
            }

            public void OnHostOverlayTimeout(bool floorLoading)
            {
                if (sequentialPastPhase != SequentialPastPhase.ActivePast && !floorLoading)
                    ResetTransition();
            }

            public void RecordClearedLoadout() { preArkLoadoutClearedByPriorPast = true; }
            public void ForgetClearedLoadout() { preArkLoadoutClearedByPriorPast = false; }
        }

        private enum SeqPastOverlayPhase
        {
            Hidden = 0,
            Opaque = 1,
            FadingOut = 2
        }

        private const float SeqPastCardFadeInDuration = 0.20f;
        private const float SeqPastFadeOutDuration = 0.18f;
        private const float SeqPastWatchdogNormalTimeout = 18f;
        private const float SeqPastWatchdogLoadingTimeout = 45f;

        private sealed class SeqPastSuppressionScope
        {
            private readonly List<Renderer> suppressedRenderers = new List<Renderer>();
            private readonly List<Behaviour> suppressedBehaviours = new List<Behaviour>();
            private bool active;

            public void Acquire()
            {
                if (active) return;
                active = true;
                suppressedRenderers.Clear();
                suppressedBehaviours.Clear();

                SuppressComponentRenderers(UnityEngine.Object.FindObjectsOfType<Kvant.Tunnel>());
                SuppressComponentRenderers(UnityEngine.Object.FindObjectsOfType<ArkController>());
                SuppressComponentRenderers(UnityEngine.Object.FindObjectsOfType<EndTimesNebulaController>());
                SuppressGameObjectRenderers(TimeTubeCreditsController.PreAcquiredTunnelInstance);
                SuppressGameObjectRenderers(TimeTubeCreditsController.PreAcquiredPastDiorama);

                Renderer[] allRenderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    Renderer r = allRenderers[i];
                    if (r == null || !r.enabled) continue;
                    Material m = r.sharedMaterial;
                    if (m != null && m.shader != null && m.shader.name == "Brave/Internal/WorldDecay")
                    {
                        r.enabled = false;
                        suppressedRenderers.Add(r);
                    }
                }
            }

            private void SuppressGameObjectRenderers(GameObject go)
            {
                if (go == null) return;
                Renderer[] rs = go.GetComponentsInChildren<Renderer>(false);
                for (int j = 0; j < rs.Length; j++)
                {
                    if (rs[j] != null && rs[j].enabled)
                    {
                        rs[j].enabled = false;
                        suppressedRenderers.Add(rs[j]);
                    }
                }
            }

            private void SuppressComponentRenderers<T>(T[] components) where T : Component
            {
                if (components == null) return;
                for (int i = 0; i < components.Length; i++)
                {
                    T c = components[i];
                    if (c == null) continue;
                    Behaviour b = c as Behaviour;
                    if (b != null && b.enabled && !(c is ArkController))
                    {
                        b.enabled = false;
                        suppressedBehaviours.Add(b);
                    }
                    Renderer[] rs = c.GetComponentsInChildren<Renderer>(false);
                    for (int j = 0; j < rs.Length; j++)
                    {
                        if (rs[j] != null && rs[j].enabled)
                        {
                            rs[j].enabled = false;
                            suppressedRenderers.Add(rs[j]);
                        }
                    }
                }
            }

            public void Restore()
            {
                if (!active) return;
                active = false;
                for (int i = 0; i < suppressedRenderers.Count; i++)
                    if (suppressedRenderers[i] != null) suppressedRenderers[i].enabled = true;
                for (int i = 0; i < suppressedBehaviours.Count; i++)
                    if (suppressedBehaviours[i] != null) suppressedBehaviours[i].enabled = true;
                suppressedRenderers.Clear();
                suppressedBehaviours.Clear();
            }

            public void ReleaseWithoutRestore()
            {
                active = false;
                suppressedRenderers.Clear();
                suppressedBehaviours.Clear();
            }
        }

        private static readonly FieldInfo PixelatorFadeLockedField =
            typeof(Pixelator).GetField("m_fadeLocked", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void ResetPixelatorForSequentialPastExit(bool clearKillAllFades, bool ensureUnfaded)
        {
            if (!Pixelator.HasInstance || Pixelator.Instance == null) return;
            Pixelator pix = Pixelator.Instance;
            if (clearKillAllFades) pix.KillAllFades = false;
            if (ensureUnfaded)
            {
                if (PixelatorFadeLockedField != null)
                    PixelatorFadeLockedField.SetValue(pix, false);
                pix.fade = 1f;
                pix.DoFinalNonFadedLayer = false;
            }
        }

        private static IEnumerator EmptySequentialPastEnumerator()
        {
            yield break;
        }

        private void InstallSequentialPastHooks(Harmony harmony)
        {
            MethodInfo cleanupLich = AccessTools.Method(typeof(TimeTubeCreditsController), "CleanupLich");
            if (cleanupLich != null)
                harmony.Patch(cleanupLich, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SequentialPastCleanupLichPrefix"));
            MethodInfo lichShot = AccessTools.Method(typeof(LichDeathController), "HandlePastBeingShot");
            if (lichShot != null)
                harmony.Patch(lichShot, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SequentialPastHandlePastBeingShotPrefix"));
            MethodInfo infiniShot = AccessTools.Method(typeof(InfinilichDeathController), "HandlePastBeingShot");
            if (infiniShot != null)
                harmony.Patch(infiniShot, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SequentialPastHandlePastBeingShotPrefix"));
        }

        public static bool SequentialPastCleanupLichPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted) return true;
            if (plugin.IsSequentialPastTransitionLocked() || plugin.HasEligibleQueuedSequentialPast())
                return false;
            return true;
        }

        public static bool SequentialPastHandlePastBeingShotPrefix(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted) return true;
            if (plugin.IsSequentialPastTransitionLocked() || plugin.HasEligibleQueuedSequentialPast())
            {
                __result = EmptySequentialPastEnumerator();
                return false;
            }
            return true;
        }

        private sealed class SequentialPastsState
        {
            public readonly List<SequentialPastEntry> hostSequentialPastQueue = new List<SequentialPastEntry>();
            public bool hasLastAdvancedSequentialPast;
            public uint lastAdvancedEpoch;
            public int lastAdvancedSourceFloor = -1;
            public int hostSequentialPastTransitionToken;
            public Coroutine hostSequentialPastCoroutine;
            public float seqPastDupBlockedLogAt;
            public readonly SeqPastSuppressionScope seqPastSuppression = new SeqPastSuppressionScope();
            public float seqPastOverlayElapsed;
            public float seqPastFadeOutElapsed;
            public float seqPastWatchdogTimer;
            public float seqPastTransitionDuration = 2.4f;
            public int seqPastTransitionNextSlot = -1;
            public int seqPastTransitionRemaining;
            public PlayableCharacters seqPastTransitionNextChar = PlayableCharacters.Pilot;
            public string seqPastTransitionNextName = "";
            public string seqPastTransitionNextScene = "";
            public PlayerController seqPastLockedPlayer;
            public bool hasClientSeqActiveEpoch;
            public uint clientSeqActiveEpoch;
            public int clientSeqActiveTransitionId;
            public int clientSeqExpectedTargetFloor;
            public int clientSeqSourceFloor = -1;
            public bool hasClientSeqLastCompletedEpoch;
            public uint clientSeqLastCompletedEpoch;
            public int clientSeqLastCompletedTransitionId;
            public Texture seqPastCachedPortrait;
            public Color seqPastCachedSlotColor = Color.white;
            public string seqPastCachedBadgeText = "?";
            public string seqPastCachedTitleText = "";
            public string seqPastCachedSubtitleText = "";
            public string seqPastCachedQueueNoteText = "";
        }

        private readonly SequentialPastsState seqPastState = new SequentialPastsState();
        private readonly SequentialPastTransitionStateCore pastTransition = new SequentialPastTransitionStateCore();
        private PreArkLoadoutSnapshot preArkLoadoutSnapshot;
        private static int cachedPastBulletPickupId = -1;
        private SeqPastOverlayPhase seqPastOverlayPhase = SeqPastOverlayPhase.Hidden;
        private bool seqPastInputLocked;
        private int seqPastLockedSourceFloor = -1;

        internal bool IsSequentialPastTransitionLocked()
        {
            return pastTransition.TransitionLocked;
        }

        private void CapturePreArkLoadoutSnapshot()
        {
            if (preArkLoadoutSnapshot != null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.inventory == null) return;
            PreArkLoadoutSnapshot snap = new PreArkLoadoutSnapshot();
            if (player.inventory.AllGuns != null)
            {
                for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                {
                    Gun g = player.inventory.AllGuns[i];
                    if (g == null) continue;
                    snap.guns.Add(new SavedGunEntry { pickupId = g.PickupObjectId, ammo = g.ammo });
                }
            }
            if (player.CurrentGun != null) snap.currentGunPickupId = player.CurrentGun.PickupObjectId;
            if (player.passiveItems != null)
            {
                for (int i = 0; i < player.passiveItems.Count; i++)
                    if (player.passiveItems[i] != null) snap.passiveIds.Add(player.passiveItems[i].PickupObjectId);
            }
            if (player.activeItems != null)
            {
                foreach (PlayerItem active in player.activeItems)
                {
                    if (active == null) continue;
                    snap.actives.Add(new PreArkLoadoutSnapshot.ActiveEntry {
                        state = CapturePickupStateCore(active), chargeCapacity = active.m_cachedNumberOfUses });
                }
            }
            if (player.carriedConsumables != null)
            {
                snap.keys = player.carriedConsumables.KeyBullets;
                snap.currency = player.carriedConsumables.Currency;
            }
            snap.blanks = player.Blanks;
            if (player.healthHaver != null)
            {
                snap.armor = player.healthHaver.Armor;
                snap.maxHealth = player.healthHaver.GetMaxHealth();
                snap.currentHealth = player.healthHaver.GetCurrentHealth();
            }
            preArkLoadoutSnapshot = snap;
            pastTransition.ForgetClearedLoadout();
            LogBoth("SEQUENTIAL-PAST: captured pre-Ark loadout snapshot guns=" + snap.guns.Count
                + " passives=" + snap.passiveIds.Count + " actives=" + snap.actives.Count
                + " keys=" + snap.keys + " shells=" + snap.currency);
        }

        private static IEnumerator RestorePastChargeCapacity(PlayerItem active, int capacity)
        {
            yield return null;
            active.m_cachedNumberOfUses = capacity;
        }

        private void RestorePreArkLoadoutSnapshot(PlayerController player)
        {
            if (player == null || preArkLoadoutSnapshot == null || !pastTransition.NeedsLoadoutRestore) return;
            PreArkLoadoutSnapshot snap = preArkLoadoutSnapshot;
            bool prevReset = ArkController.IsResettingPlayers;
            ArkController.IsResettingPlayers = true;
            try
            {
                if (player.passiveItems != null)
                {
                    for (int i = player.passiveItems.Count - 1; i >= 0; i--)
                    {
                        PassiveItem existing = player.passiveItems[i];
                        if (existing == null || existing.PersistsOnDeath) continue;
                        DebrisObject dropped = player.DropPassiveItem(existing);
                        if (dropped != null) UnityEngine.Object.Destroy(dropped.gameObject);
                    }
                }
                if (player.activeItems != null)
                {
                    for (int i = player.activeItems.Count - 1; i >= 0; i--)
                    {
                        PlayerItem existing = player.activeItems[i];
                        if (existing == null || existing.PersistsOnDeath) continue;
                        DebrisObject dropped = player.DropActiveItem(existing, 4f, true);
                        if (dropped != null) UnityEngine.Object.Destroy(dropped.gameObject);
                    }
                }
                Dictionary<int, int> preservedPassives = new Dictionary<int, int>();
                if (player.passiveItems != null)
                {
                    for (int i = 0; i < player.passiveItems.Count; i++)
                    {
                        PassiveItem kept = player.passiveItems[i];
                        if (kept == null) continue;
                        int count;
                        preservedPassives.TryGetValue(kept.PickupObjectId, out count);
                        preservedPassives[kept.PickupObjectId] = count + 1;
                    }
                }
                for (int i = 0; i < snap.passiveIds.Count; i++)
                {
                    int id = snap.passiveIds[i];
                    int skipCount;
                    if (preservedPassives.TryGetValue(id, out skipCount) && skipCount > 0)
                    {
                        preservedPassives[id] = skipCount - 1;
                        continue;
                    }
                    PickupObject prefab = PickupObjectDatabase.GetById(id);
                    if (prefab != null) LootEngine.GivePrefabToPlayer(prefab.gameObject, player);
                }
                foreach (PreArkLoadoutSnapshot.ActiveEntry entry in snap.actives)
                {
                    PickupState state = entry.state;
                    if (player.HasActiveItem(state.pickupId)) continue;
                    PlayerItem prefab = PickupObjectDatabase.GetById(state.pickupId) as PlayerItem;
                    if (prefab == null) continue;
                    PlayerItem active = UnityEngine.Object.Instantiate(prefab);
                    active.ForceAsExtant = true;
                    ApplyPickupState(active, state, false);
                    active.Pickup(player);
                    if (active.UsesNumberOfUsesBeforeCooldown && entry.chargeCapacity > state.uses)
                        active.StartCoroutine(RestorePastChargeCapacity(active, entry.chargeCapacity));
                }
                if (player.stats != null)
                    player.stats.RecalculateStats(player, true, false);
                if (player.inventory != null)
                {
                    List<Gun> validPrefabs = new List<Gun>();
                    List<SavedGunEntry> validEntries = new List<SavedGunEntry>();
                    for (int i = 0; i < snap.guns.Count; i++)
                    {
                        SavedGunEntry entry = snap.guns[i];
                        PickupObject prefab = PickupObjectDatabase.GetById(entry.pickupId);
                        Gun gunPrefab = prefab as Gun;
                        if (gunPrefab == null) continue;
                        validPrefabs.Add(gunPrefab);
                        validEntries.Add(entry);
                    }
                    if (validPrefabs.Count > 0)
                    {
                        player.inventory.DestroyAllGuns();
                        List<Gun> addedGuns = new List<Gun>();
                        List<SavedGunEntry> addedEntries = new List<SavedGunEntry>();
                        int activeIndex = -1;
                        for (int i = 0; i < validPrefabs.Count; i++)
                        {
                            SavedGunEntry entry = validEntries[i];
                            bool isCurrent = entry.pickupId == snap.currentGunPickupId;
                            Gun added = player.inventory.AddGunToInventory(validPrefabs[i], makeActive: isCurrent);
                            if (added != null)
                            {
                                if (isCurrent && activeIndex < 0) activeIndex = addedGuns.Count;
                                addedGuns.Add(added);
                                addedEntries.Add(entry);
                            }
                        }
                        if (player.stats != null)
                            player.stats.RecalculateStats(player, true, false);
                        for (int i = 0; i < addedGuns.Count; i++)
                        {
                            Gun added = addedGuns[i];
                            SavedGunEntry entry = addedEntries[i];
                            if (!added.InfiniteAmmo && entry.ammo >= 0)
                                added.ammo = Mathf.Min(entry.ammo, added.AdjustedMaxAmmo);
                        }
                        if (activeIndex >= 0 && player.inventory.AllGuns != null)
                        {
                            int targetIdx = player.inventory.AllGuns.IndexOf(addedGuns[activeIndex]);
                            int curIdx = player.inventory.CurrentGun != null
                                ? player.inventory.AllGuns.IndexOf(player.inventory.CurrentGun) : -1;
                            if (targetIdx >= 0 && curIdx >= 0 && targetIdx != curIdx)
                                player.inventory.ChangeGun(targetIdx - curIdx, false, true);
                        }
                    }
                }
                if (player.carriedConsumables != null)
                {
                    if (Instance == null || !Instance.sessionStarted) player.carriedConsumables.KeyBullets = snap.keys;
                    player.carriedConsumables.Currency = snap.currency;
                }
                player.Blanks = snap.blanks;
                if (player.healthHaver != null)
                {
                    if (!player.ForceZeroHealthState && snap.maxHealth > 0f)
                    {
                        if (player.healthHaver.GetMaxHealth() < snap.maxHealth)
                            player.healthHaver.SetHealthMaximum(snap.maxHealth);
                        if (snap.currentHealth > 0f)
                            player.healthHaver.ForceSetCurrentHealth(Mathf.Min(snap.currentHealth, player.healthHaver.GetMaxHealth()));
                    }
                    player.healthHaver.Armor = Mathf.Max(player.healthHaver.Armor, snap.armor);
                }
                pastTransition.ForgetClearedLoadout();
                LogBoth("SEQUENTIAL-PAST: restored pre-Ark loadout snapshot for non-clearing Past.");
            }
            catch (Exception ex)
            {
                LogBoth("SEQUENTIAL-PAST: restore pre-Ark loadout error: " + ex.Message);
            }
            finally
            {
                ArkController.IsResettingPlayers = prevReset;
            }
        }

        private static int GetPastBulletPickupId()
        {
            if (cachedPastBulletPickupId > 0) return cachedPastBulletPickupId;
            try
            {
                if (PickupObjectDatabase.Instance != null && PickupObjectDatabase.Instance.Objects != null)
                {
                    List<PickupObject> objs = PickupObjectDatabase.Instance.Objects;
                    for (int i = 0; i < objs.Count; i++)
                    {
                        if (objs[i] is BulletThatCanKillThePast)
                        {
                            cachedPastBulletPickupId = objs[i].PickupObjectId;
                            return cachedPastBulletPickupId;
                        }
                    }
                }
            }
            catch { }
            return 303;
        }

        private bool SlotHoldsPastBullet(int slot)
        {
            int bulletId = GetPastBulletPickupId();
            if (slot == 0)
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                PlayerController primary = gm != null ? gm.PrimaryPlayer : null;
                if (primary != null && (primary.PastAccessible || primary.HasPickupID(bulletId)))
                    return true;
            }
            PlayerVitals vitals;
            if (playerVitals.TryGetValue(slot, out vitals) && vitals != null
                && !string.IsNullOrEmpty(vitals.equipText)
                && MasteryHiddenFloorRules.EquipTextContainsPickupId(vitals.equipText, bulletId))
                return true;
            return false;
        }

        private static bool TryMapCharacterToPastScene(PlayableCharacters character, out string scene,
            out bool isCoopPast, out bool isGunslingerPast, out string displayName)
        {
            isCoopPast = false;
            isGunslingerPast = false;
            switch (character)
            {
                case PlayableCharacters.Convict:
                    scene = "fs_convict"; displayName = MenuText("The Convict", "罪犯"); return true;
                case PlayableCharacters.Pilot:
                    scene = "fs_pilot"; displayName = MenuText("The Pilot", "飞行员"); return true;
                case PlayableCharacters.Guide:
                    scene = "fs_guide"; displayName = MenuText("The Hunter", "猎人"); return true;
                case PlayableCharacters.Soldier:
                    scene = "fs_soldier"; displayName = MenuText("The Marine", "陆战队员"); return true;
                case PlayableCharacters.Robot:
                    scene = "fs_robot"; displayName = MenuText("The Robot", "机器人"); return true;
                case PlayableCharacters.Bullet:
                    scene = "fs_bullet"; displayName = MenuText("The Bullet", "子弹人"); return true;
                case PlayableCharacters.CoopCultist:
                    scene = "fs_coop"; isCoopPast = true; displayName = MenuText("The Cultist", "邪教徒"); return true;
                case PlayableCharacters.Gunslinger:
                    scene = "tt_bullethell"; isGunslingerPast = true; displayName = MenuText("The Gunslinger", "枪手"); return true;
                default:
                    scene = ""; displayName = ""; return false;
            }
        }

        private List<SequentialPastEntry> BuildPastBulletHoldersSnapshot()
        {
            List<SequentialPastEntry> entries = new List<SequentialPastEntry>();
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return entries;
            int connectedCount = 0;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (CoopSlotConnected(slot)) connectedCount++;
            SequentialPastEntry coopTail = null;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!CoopSlotConnected(slot)) continue;
                PlayableCharacters character;
                if (slot == 0)
                {
                    if (gm.PrimaryPlayer == null) continue;
                    character = gm.PrimaryPlayer.characterIdentity;
                }
                else
                {
                    Peer peer;
                    if (!remotePlayers.TryGetValue(slot, out peer) || peer == null || peer.charIdentity == byte.MaxValue)
                        continue;
                    character = (PlayableCharacters)peer.charIdentity;
                }
                bool isCultist = character == PlayableCharacters.CoopCultist;
                // Spec §7.1: Cultist is exempt from Past Bullet, requires >=2 connected players,
                // and fs_coop appears at most once at the tail of the queue.
                if (isCultist)
                {
                    if (connectedCount < 2 || coopTail != null) continue;
                }
                else if (!SlotHoldsPastBullet(slot))
                {
                    continue;
                }
                string scene, displayName;
                bool isCoop, isGunslinger;
                if (!TryMapCharacterToPastScene(character, out scene, out isCoop, out isGunslinger, out displayName))
                    continue;
                SequentialPastEntry entry = new SequentialPastEntry
                {
                    slot = slot,
                    character = character,
                    scene = scene,
                    isCoopPast = isCoop,
                    isGunslingerPast = isGunslinger,
                    displayName = displayName
                };
                if (isCoop) coopTail = entry;
                else entries.Add(entry);
            }
            if (coopTail != null) entries.Add(coopTail);
            return entries;
        }

        internal bool HasEligibleQueuedSequentialPast()
        {
            for (int i = 0; i < seqPastState.hostSequentialPastQueue.Count; i++)
                if (IsSequentialPastEntryEligible(seqPastState.hostSequentialPastQueue[i])) return true;
            return false;
        }

        internal bool HasQueuedSequentialPast()
        {
            return HasEligibleQueuedSequentialPast();
        }

        private static bool IsVanillaKnownCharacter(PlayableCharacters ch)
        {
            return ch == PlayableCharacters.Pilot
                || ch == PlayableCharacters.Convict
                || ch == PlayableCharacters.Robot
                || ch == PlayableCharacters.Ninja
                || ch == PlayableCharacters.Cosmonaut
                || ch == PlayableCharacters.Soldier
                || ch == PlayableCharacters.Guide
                || ch == PlayableCharacters.CoopCultist
                || ch == PlayableCharacters.Bullet
                || ch == PlayableCharacters.Eevee
                || ch == PlayableCharacters.Gunslinger;
        }

        internal bool FirstQueuedPastIsCoopPast()
        {
            return seqPastState.hostSequentialPastQueue.Count > 0 && seqPastState.hostSequentialPastQueue[0].isCoopPast;
        }

        private void PrepareSequentialPastQueueOnArk()
        {
            if (IsClient || !hosting) return;
            CapturePreArkLoadoutSnapshot();
            seqPastState.hostSequentialPastQueue.Clear();
            pastTransition.ResetTransition();
            seqPastState.hasLastAdvancedSequentialPast = false;
            seqPastState.lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            List<SequentialPastEntry> holders = BuildPastBulletHoldersSnapshot();
            for (int i = 0; i < holders.Count; i++) seqPastState.hostSequentialPastQueue.Add(holders[i]);
            if (seqPastState.hostSequentialPastQueue.Count > 0)
            {
                string summary = "";
                for (int i = 0; i < seqPastState.hostSequentialPastQueue.Count; i++)
                {
                    SequentialPastEntry e = seqPastState.hostSequentialPastQueue[i];
                    if (i > 0) summary += ", ";
                    summary += "s" + e.slot + ":" + e.character + "->" + e.scene;
                }
                LogBoth("SEQUENTIAL-PAST: queued " + seqPastState.hostSequentialPastQueue.Count + " holder(s): " + summary);
            }
        }

        private void NotifyHostCustomLevelLoadedForSequentialPast(string custom)
        {
            // Stress-test fix (#25): When AdvanceToNextQueuedPastCR already dequeued the
            // next entry and invoked LoadCustomLevel(next.scene), do not dequeue a second
            // same-character teammate from the remaining queue.
            if (IsClient || !hosting || IsSequentialPastTransitionLocked() || string.IsNullOrEmpty(custom)) return;
            if (custom == "tt_bullethell" && !GameManager.IsGunslingerPast)
            {
                if (seqPastState.hostSequentialPastQueue.Count > 0)
                {
                    LogBoth("SEQUENTIAL-PAST: party entered normal Bullet Hell; clearing sequential past queue.");
                    seqPastState.hostSequentialPastQueue.Clear();
                }
                return;
            }
            if (seqPastState.hostSequentialPastQueue.Count == 0) return;
            for (int i = 0; i < seqPastState.hostSequentialPastQueue.Count; i++)
            {
                SequentialPastEntry e = seqPastState.hostSequentialPastQueue[i];
                if (string.Equals(e.scene, custom, StringComparison.Ordinal)
                    && e.isGunslingerPast == GameManager.IsGunslingerPast)
                {
                    seqPastState.hostSequentialPastQueue.RemoveAt(i);
                    LogBoth("SEQUENTIAL-PAST: started s" + e.slot + " (" + e.scene + "), remaining=" + seqPastState.hostSequentialPastQueue.Count);
                    break;
                }
            }
        }

        private bool IsSequentialPastEntryEligible(SequentialPastEntry entry)
        {
            if (entry == null || !CoopSlotConnected(entry.slot)) return false;
            if (entry.isCoopPast)
            {
                int connectedCount = 0;
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (CoopSlotConnected(slot)) connectedCount++;
                }
                if (connectedCount < 2) return false;
            }
            return true;
        }

        private bool TryAdvanceToNextQueuedPast()
        {
            if (IsClient || !hosting) return false;
            if (IsSequentialPastTransitionLocked()) return true;
            if (seqPastState.hostSequentialPastQueue.Count == 0) return false;
            if (seqPastState.hasLastAdvancedSequentialPast && seqPastState.lastAdvancedEpoch == sessionEpoch && seqPastState.lastAdvancedSourceFloor == hostFloorCounter)
            {
                float now = Time.unscaledTime;
                if (now >= seqPastState.seqPastDupBlockedLogAt)
                {
                    seqPastState.seqPastDupBlockedLogAt = now + 1f;
                    LogBoth("SEQ-PAST-DUP-BLOCKED: epoch=" + sessionEpoch + " floor=" + hostFloorCounter);
                }
                return true;
            }
            while (seqPastState.hostSequentialPastQueue.Count > 0)
            {
                SequentialPastEntry next = seqPastState.hostSequentialPastQueue[0];
                seqPastState.hostSequentialPastQueue.RemoveAt(0);
                if (!IsSequentialPastEntryEligible(next))
                {
                    LogBoth("SEQUENTIAL-PAST: skipping ineligible queued past s"
                        + (next != null ? next.slot.ToString() : "?")
                        + " (" + (next != null ? next.scene : "null") + "), remaining=" + seqPastState.hostSequentialPastQueue.Count);
                    continue;
                }
                seqPastState.hasLastAdvancedSequentialPast = true;
                seqPastState.lastAdvancedEpoch = sessionEpoch;
                seqPastState.lastAdvancedSourceFloor = hostFloorCounter;
                pastTransition.BeginOverlay();
                seqPastState.hostSequentialPastTransitionToken++;
                int token = seqPastState.hostSequentialPastTransitionToken;
                LogBoth("SEQUENTIAL-PAST: deferring final victory to run next holder s" + next.slot
                    + " (" + next.character + " -> " + next.scene + "), remaining=" + seqPastState.hostSequentialPastQueue.Count);
                if (seqPastState.hostSequentialPastCoroutine != null)
                {
                    StopCoroutine(seqPastState.hostSequentialPastCoroutine);
                    seqPastState.hostSequentialPastCoroutine = null;
                }
                seqPastState.hostSequentialPastCoroutine = StartCoroutine(
                    AdvanceToNextQueuedPastCR(next, token, sessionEpoch, hostFloorCounter));
                return true;
            }
            return false;
        }

        partial void OnSequentialPastCreditsIntercept(ref bool intercepted, ref IEnumerator waitRoutine)
        {
            if (IsClient || !hosting) return;
            bool inEndTimes = pastSceneArk != null
                || (GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES);
            if (inEndTimes) return;
            if (!IsSequentialPastTransitionLocked() && !HasEligibleQueuedSequentialPast()) return;
            bossMusicPlayback.StopHostForCredits();
            uint startEpoch = sessionEpoch;
            int startFloor = hostFloorCounter;
            if (!TryAdvanceToNextQueuedPast()) return;
            intercepted = true;
            waitRoutine = WaitSequentialPastTransitionCR(startEpoch, startFloor);
        }

        private IEnumerator WaitSequentialPastTransitionCR(uint startEpoch, int startFloor)
        {
            float elapsed = 0f;
            while (sessionStarted && !IsClient && IsSequentialPastTransitionLocked()
                && sessionEpoch == startEpoch && hostFloorCounter == startFloor)
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                if (elapsed >= 15f)
                {
                    LogBoth("SEQ-PAST-WAIT-WATCHDOG: WaitSequentialPastTransitionCR exceeded 15s on floor=" + startFloor);
                    yield break;
                }
                yield return null;
            }
        }

        partial void OnClientSequentialPastTransitionFrame(PastSceneWire.Frame frame)
        {
            ApplyClientSequentialPastTransition(frame);
        }

        private void ApplyClientSequentialPastTransition(PastSceneWire.Frame frame)
        {
            if (frame == null || !IsClient) return;
            int transitionId = frame.SortingOrder;
            int expectedTargetFloor = frame.SortingLayer;

            if (!frame.Visible || frame.Values == null || frame.Values.Length < 4)
            {
                terminalReplaySettlement.ClearReplayAbort();
                if (transitionId == 0 || transitionId == seqPastState.clientSeqActiveTransitionId)
                {
                    if (transitionId != 0)
                    {
                        seqPastState.hasClientSeqLastCompletedEpoch = true;
                        seqPastState.clientSeqLastCompletedEpoch = sessionEpoch;
                        seqPastState.clientSeqLastCompletedTransitionId = transitionId;
                    }
                    seqPastState.seqPastSuppression.Restore();
                    ResetPixelatorForSequentialPastExit(true, true);
                    BeginFadeOutSequentialPastTransitionOverlay(true);
                }
                return;
            }

            if (transitionId != 0)
            {
                if (seqPastState.hasClientSeqActiveEpoch && seqPastState.clientSeqActiveEpoch == sessionEpoch
                    && seqPastState.clientSeqActiveTransitionId == transitionId
                    && seqPastOverlayPhase == SeqPastOverlayPhase.Opaque)
                {
                    return;
                }
                if (seqPastState.hasClientSeqLastCompletedEpoch && seqPastState.clientSeqLastCompletedEpoch == sessionEpoch
                    && seqPastState.clientSeqLastCompletedTransitionId == transitionId)
                {
                    return;
                }
            }
            else if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque && seqPastState.hasClientSeqActiveEpoch
                && seqPastState.clientSeqActiveEpoch == sessionEpoch)
            {
                int sameSlot = Mathf.RoundToInt(frame.Values[0]);
                if (sameSlot == seqPastState.seqPastTransitionNextSlot
                    && string.Equals(frame.Source ?? "", seqPastState.seqPastTransitionNextScene, StringComparison.Ordinal))
                    return;
            }

            seqPastState.hasClientSeqActiveEpoch = true;
            seqPastState.clientSeqActiveEpoch = sessionEpoch;
            seqPastState.clientSeqActiveTransitionId = transitionId;
            seqPastState.clientSeqExpectedTargetFloor = expectedTargetFloor;
            seqPastState.clientSeqSourceFloor = myFloor;

            if (convictEndingReplay != null)
            {
                ClearConvictReplays();
                terminalReplaySettlement.AbortReplay();
            }
            if (guideEndingReplay != null)
            {
                ClearGuideReplays();
                terminalReplaySettlement.AbortReplay();
            }

            int nextSlot = Mathf.RoundToInt(frame.Values[0]);
            PlayableCharacters nextChar = (PlayableCharacters)Mathf.RoundToInt(frame.Values[1]);
            int remaining = Mathf.Max(0, Mathf.RoundToInt(frame.Values[2]));
            float duration = Mathf.Clamp(frame.Values[3], 1.2f, 5f);

            ShowSequentialPastTransitionOverlay(nextSlot, nextChar, frame.Text ?? "", frame.Source ?? "", remaining, duration, myFloor);
            ClearPastScene();
            ClearBossDeathView();
            ClearCoopPastDuel();
            AkSoundEngine.PostEvent("Stop_MUS_All", gameObject);
            seqPastState.seqPastSuppression.Acquire();

            TimeTubeCreditsController.IsTimeTubing = false;
            if (Pixelator.HasInstance && Pixelator.Instance != null)
            {
                Pixelator.Instance.ClearFreezeFrame();
                Pixelator.Instance.DoFinalNonFadedLayer = false;
            }
        }

        private bool IsClientSeqPastOverlayBlockingSceneFrames(ushort pktFloor)
        {
            if (seqPastOverlayPhase != SeqPastOverlayPhase.Opaque) return false;
            return seqPastState.clientSeqSourceFloor >= 0 && pktFloor == seqPastState.clientSeqSourceFloor;
        }

        private void ShowSequentialPastTransitionOverlay(int nextSlot, PlayableCharacters nextChar,
            string nextName, string nextScene, int remaining, float duration, int sourceFloor)
        {
            seqPastOverlayPhase = SeqPastOverlayPhase.Opaque;
            seqPastState.seqPastOverlayElapsed = 0f;
            seqPastState.seqPastFadeOutElapsed = 0f;
            seqPastState.seqPastWatchdogTimer = 0f;
            seqPastState.seqPastTransitionDuration = duration;
            seqPastState.seqPastTransitionNextSlot = nextSlot;
            seqPastState.seqPastTransitionNextChar = nextChar;
            seqPastState.seqPastTransitionNextName = nextName ?? "";
            seqPastState.seqPastTransitionNextScene = nextScene ?? "";
            seqPastState.seqPastTransitionRemaining = remaining;

            seqPastState.seqPastCachedSlotColor = nextSlot >= 0 ? SlotColor(nextSlot) : (Color)UiTheme.Brass;
            seqPastState.seqPastCachedBadgeText = nextSlot >= 0 ? "P" + (nextSlot + 1) : "?";
            seqPastState.seqPastCachedPortrait = null;
            if (IsVanillaKnownCharacter(nextChar))
            {
                Texture tex;
                if (WikiSettlementPortraits.TryGet((byte)nextChar, out tex) && tex != null)
                    seqPastState.seqPastCachedPortrait = tex;
            }
            seqPastState.seqPastCachedTitleText = !string.IsNullOrEmpty(seqPastState.seqPastTransitionNextName)
                ? seqPastState.seqPastTransitionNextName
                : (IsVanillaKnownCharacter(nextChar) ? ShortNameOf((byte)nextChar) : seqPastState.seqPastCachedBadgeText);
            seqPastState.seqPastCachedSubtitleText = MenuText("Entering: ", "即将进入：") + seqPastState.seqPastTransitionNextScene;
            seqPastState.seqPastCachedQueueNoteText = remaining > 0
                ? MenuText(remaining + " other teammate Past(s) queued after this",
                    "之后还有 " + remaining + " 位队友的过去")
                : MenuText("Final Past in queue", "队列中的最后一位过去");

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            seqPastLockedSourceFloor = sourceFloor;
            if (gm != null && gm.PrimaryPlayer != null)
            {
                if (seqPastState.seqPastLockedPlayer != null && seqPastState.seqPastLockedPlayer != gm.PrimaryPlayer)
                    seqPastState.seqPastLockedPlayer.ClearInputOverride("seq_past_transition");
                gm.PrimaryPlayer.SetInputOverride("seq_past_transition");
                seqPastState.seqPastLockedPlayer = gm.PrimaryPlayer;
                seqPastInputLocked = true;
            }
        }

        private void ReleaseSequentialPastInputLockOnly()
        {
            if (!seqPastInputLocked) return;
            seqPastInputLocked = false;
            if (seqPastState.seqPastLockedPlayer != null)
            {
                seqPastState.seqPastLockedPlayer.ClearInputOverride("seq_past_transition");
                seqPastState.seqPastLockedPlayer = null;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null)
                gm.PrimaryPlayer.ClearInputOverride("seq_past_transition");
        }

        private void BeginFadeOutSequentialPastTransitionOverlay(bool releaseInputNow)
        {
            if (releaseInputNow) ReleaseSequentialPastInputLockOnly();
            if (!IsClient) hostSeqTransitionPackets = null;
            if (IsClient && seqPastState.clientSeqActiveTransitionId != 0)
            {
                seqPastState.hasClientSeqLastCompletedEpoch = true;
                seqPastState.clientSeqLastCompletedEpoch = sessionEpoch;
                seqPastState.clientSeqLastCompletedTransitionId = seqPastState.clientSeqActiveTransitionId;
            }
            seqPastState.seqPastSuppression.ReleaseWithoutRestore();
            ResetPixelatorForSequentialPastExit(true, true);
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque)
            {
                seqPastOverlayPhase = SeqPastOverlayPhase.FadingOut;
                seqPastState.seqPastFadeOutElapsed = 0f;
            }
        }

        private void ClearSequentialPastTransitionOverlay(bool releaseInputNow = true)
        {
            seqPastOverlayPhase = SeqPastOverlayPhase.Hidden;
            seqPastState.seqPastOverlayElapsed = 0f;
            seqPastState.seqPastFadeOutElapsed = 0f;
            seqPastState.seqPastWatchdogTimer = 0f;
            seqPastState.seqPastTransitionNextSlot = -1;
            seqPastState.seqPastTransitionRemaining = 0;
            seqPastState.seqPastTransitionNextName = "";
            seqPastState.seqPastTransitionNextScene = "";
            seqPastState.seqPastCachedPortrait = null;
            if (!IsClient) hostSeqTransitionPackets = null;
            if (releaseInputNow) ReleaseSequentialPastInputLockOnly();
        }

        partial void OnClientSeqPastOverlayFilter(byte kind, ushort pktFloor, ref bool block)
        {
            if (IsClientSeqPastOverlayBlockingSceneFrames(pktFloor)) block = true;
        }

        private void PublishSequentialPastTransition(PastSceneWire.Frame frame)
        {
            byte[][] packets = PublishPastScene(frame, false);
            if (frame != null && frame.Visible)
            {
                hostSeqTransitionPackets = packets;
                hostSeqTransitionResendAt = Time.unscaledTime + 0.2f;
            }
            else
            {
                hostSeqTransitionPackets = null;
            }
        }

        private void TickSequentialPastTransition()
        {
            if (!IsClient && hosting && hostSeqTransitionPackets != null && Time.unscaledTime >= hostSeqTransitionResendAt)
            {
                hostSeqTransitionResendAt = Time.unscaledTime + 0.2f;
                for (int i = 0; i < hostSeqTransitionPackets.Length; i++)
                    BroadcastWorldPacket(hostSeqTransitionPackets[i]);
            }
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Hidden) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.25f);
            if (seqPastOverlayPhase == SeqPastOverlayPhase.FadingOut)
            {
                seqPastState.seqPastFadeOutElapsed += dt;
                if (seqPastState.seqPastFadeOutElapsed >= SeqPastFadeOutDuration)
                    ClearSequentialPastTransitionOverlay(false);
                return;
            }

            seqPastState.seqPastOverlayElapsed += dt;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool isLoading = gm != null && gm.IsLoadingLevel;
            if (!isLoading) seqPastState.seqPastWatchdogTimer += dt;
            else seqPastState.seqPastWatchdogTimer += dt * (SeqPastWatchdogNormalTimeout / SeqPastWatchdogLoadingTimeout);

            if (seqPastState.seqPastWatchdogTimer >= SeqPastWatchdogNormalTimeout)
            {
                bool allowReleaseInput = !sessionStarted || settlementPending || settlementFinalized
                    || (currentFloorDescriptor != null && currentFloorDescriptor.generation != seqPastLockedSourceFloor);
                LogBoth("SEQ-PAST-WATCHDOG: overlay timeout elapsed=" + seqPastState.seqPastOverlayElapsed.ToString("F1")
                    + "s loading=" + (isLoading ? 1 : 0) + " releaseInput=" + (allowReleaseInput ? 1 : 0));
                ResetPixelatorForSequentialPastExit(true, true);
                if (!IsClient) pastTransition.OnHostOverlayTimeout(hostFloorLoading);
                BeginFadeOutSequentialPastTransitionOverlay(allowReleaseInput);
            }
        }

        private IEnumerator AdvanceToNextQueuedPastCR(SequentialPastEntry next, int token, uint startEpoch, int startFloor)
        {
            bool retryNextOrSettle = false;
            bool loadedNextLevel = false;
            try
            {
                TimeTubeCreditsController.IsTimeTubing = false;
                Shader.SetGlobalFloat("_Tubiness", 0f);
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.KillAllFades = true;
                    Pixelator.Instance.ClearFreezeFrame();
                    Pixelator.Instance.AdditionalCoreStackRenderPass = null;
                    Pixelator.Instance.DoFinalNonFadedLayer = false;
                }
                AkSoundEngine.PostEvent("Stop_MUS_All", gameObject);
                seqPastState.seqPastSuppression.Acquire();

                const float duration = 2.4f;
                int expectedTargetFloor = hostFloorCounter + 1;
                hostSeqTransitionToken = token;
                ShowSequentialPastTransitionOverlay(next.slot, next.character, next.displayName, next.scene,
                    seqPastState.hostSequentialPastQueue.Count, duration, startFloor);

                PublishSequentialPastTransition(new PastSceneWire.Frame
                {
                    Kind = PastSceneWire.SequentialTransition,
                    Id = 20,
                    Visible = true,
                    SortingLayer = expectedTargetFloor,
                    SortingOrder = token,
                    Source = next.scene ?? "",
                    Text = next.displayName ?? "",
                    Values = new float[] { (float)next.slot, (float)next.character, (float)seqPastState.hostSequentialPastQueue.Count, duration }
                });

                float waitElapsed = 0f;
                while (waitElapsed < 1.9f && sessionStarted && !IsClient && seqPastState.hostSequentialPastTransitionToken == token)
                {
                    waitElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                    yield return null;
                }

                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || !sessionStarted || IsClient || seqPastState.hostSequentialPastTransitionToken != token)
                    yield break;

                if (!IsSequentialPastEntryEligible(next))
                {
                    LogBoth("SEQUENTIAL-PAST: queued past s" + next.slot + " (" + next.scene
                        + ") became ineligible during transition; advancing or falling back to victory.");
                    ResetPixelatorForSequentialPastExit(true, true);
                    seqPastState.seqPastSuppression.Restore();
                    ClearSequentialPastTransitionOverlay(true);
                    if (sessionStarted && !IsClient && hosting)
                    {
                        PublishSequentialPastTransition(new PastSceneWire.Frame
                        {
                            Kind = PastSceneWire.SequentialTransition,
                            Id = 20,
                            Visible = false,
                            SortingLayer = expectedTargetFloor,
                            SortingOrder = token,
                            Values = new float[4]
                        });
                    }
                    retryNextOrSettle = true;
                    yield break;
                }

                pastTransition.BeginTargetLoad();
                ClearPastScene();
                ClearBossDeathView();
                ClearCoopPastDuel();
                victorySettlementGate.ResetForNextSettlement();
                settlementDisplay.BeginNextPast();

                BraveCameraUtility.OverrideAspect = null;
                if (Minimap.HasInstance && Minimap.Instance != null) Minimap.Instance.TemporarilyPreventMinimap = false;
                SuperReaperController.PreventShooting = false;
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.DoMinimap = true;
                    Pixelator.Instance.LerpToLetterbox(1f, 0f);
                    Pixelator.Instance.KillAllFades = false;
                }
                if (GameUIRoot.HasInstance) GameUIRoot.Instance.ToggleUICamera(true);
                GameManager.IsCoopPast = next.isCoopPast;
                GameManager.IsGunslingerPast = next.isGunslingerPast;
                floorArrival.QueueArkReset(next.isGunslingerPast);
                if (gm.PrimaryPlayer != null)
                {
                    ResetArkPlayer(gm.PrimaryPlayer, floorArrival.ArkReset);
                    if (seqPastInputLocked)
                    {
                        gm.PrimaryPlayer.SetInputOverride("seq_past_transition");
                        seqPastState.seqPastLockedPlayer = gm.PrimaryPlayer;
                    }
                }
                gm.LoadCustomLevel(next.scene);
                loadedNextLevel = true;
            }
            finally
            {
                if (seqPastState.hostSequentialPastTransitionToken == token)
                    seqPastState.hostSequentialPastCoroutine = null;
                if (!loadedNextLevel && seqPastState.hostSequentialPastTransitionToken == token)
                {
                    ResetPixelatorForSequentialPastExit(true, true);
                    hostSeqTransitionPackets = null;
                    pastTransition.ResetTransition();
                    seqPastState.hasLastAdvancedSequentialPast = false;
                    seqPastState.lastAdvancedSourceFloor = -1;
                    if (retryNextOrSettle && sessionStarted && !IsClient && hosting)
                    {
                        if (!TryAdvanceToNextQueuedPast())
                        {
                            PublishHostVictoryOutcome();
                            RequestVictorySettlement(2, false);
                        }
                    }
                }
            }
        }

        private void DrawSequentialPastTransition()
        {
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Hidden || settlementVisible) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            float overlayAlpha = seqPastOverlayPhase == SeqPastOverlayPhase.FadingOut
                ? 1f - Mathf.Clamp01(seqPastState.seqPastFadeOutElapsed / SeqPastFadeOutDuration)
                : 1f;
            if (overlayAlpha <= 0f) return;
            float cardAlpha = seqPastOverlayPhase == SeqPastOverlayPhase.FadingOut
                ? overlayAlpha
                : Mathf.Clamp01(seqPastState.seqPastOverlayElapsed / SeqPastCardFadeInDuration);
            float t = seqPastState.seqPastOverlayElapsed / Mathf.Max(0.5f, seqPastState.seqPastTransitionDuration);
            float progress = 1f - Mathf.Exp(-1.6f * t);

            float s = PanelLayoutScale(new Vector2(Screen.width, Screen.height));
            Vector2 o = new Vector2((Screen.width - 1280f * s) / 2f, (Screen.height - 720f * s) / 2f);
            Color before = GUI.color;

            UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), UiTheme.WithAlpha(UiTheme.Backdrop, overlayAlpha));
            float line = Mathf.Max(1f, Mathf.Round(2f * s));
            UiTheme.Fill(new Rect(0f, o.y + 132f * s, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f * cardAlpha));
            UiTheme.Fill(new Rect(0f, o.y + 588f * s, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f * cardAlpha));

            Rect card = new Rect(o.x + 290f * s, o.y + 188f * s, 700f * s, 344f * s);
            UiTheme.Panel(card, UiTheme.SurfaceRaised, UiTheme.Brass, s, cardAlpha);

            Color slotCol = UiTheme.WithAlpha(seqPastState.seqPastCachedSlotColor, seqPastState.seqPastCachedSlotColor.a * cardAlpha);
            UiTheme.Fill(new Rect(card.x + 6f * s, card.y + 6f * s, card.width - 12f * s, 4f * s), slotCol);

            UiTheme.ShadowedLabel(
                new Rect(card.x + 28f * s, card.y + 24f * s, card.width - 56f * s, 38f * s),
                MenuText("PAST KILLED  ·  NEXT TEAMMATE", "过去已改写  ·  前往下一位队友的过去"),
                Mathf.Max(12, Mathf.RoundToInt(24f * s)), UiTheme.BrassBright, TextAnchor.MiddleCenter, true, s, cardAlpha);

            Rect portraitFrame = new Rect(card.x + 42f * s, card.y + 92f * s, 128f * s, 128f * s);
            UiTheme.Fill(portraitFrame, UiTheme.WithAlpha(UiTheme.Backdrop, cardAlpha));
            UiTheme.Frame(portraitFrame, slotCol, Mathf.Max(2f, Mathf.Round(2f * s)));
            if (seqPastState.seqPastCachedPortrait != null)
            {
                GUI.color = new Color(1f, 1f, 1f, cardAlpha);
                GUI.DrawTextureWithTexCoords(
                    new Rect(portraitFrame.x + 4f * s, portraitFrame.y + 4f * s, 120f * s, 120f * s),
                    seqPastState.seqPastCachedPortrait, new Rect(0f, 0f, 1f, 1f), true);
                GUI.color = before;
            }
            else
            {
                UiTheme.Label(portraitFrame, seqPastState.seqPastCachedBadgeText,
                    Mathf.Max(14, Mathf.RoundToInt(32f * s)), UiTheme.WithAlpha(UiTheme.Ink, cardAlpha), TextAnchor.MiddleCenter, true);
            }

            if (seqPastState.seqPastTransitionNextSlot >= 0)
            {
                UiTheme.Chip(new Rect(card.x + 194f * s, card.y + 98f * s, 46f * s, 24f * s),
                    seqPastState.seqPastCachedBadgeText,
                    Mathf.Max(10, Mathf.RoundToInt(14f * s)), slotCol, UiTheme.WithAlpha(UiTheme.Backdrop, cardAlpha));
            }
            UiTheme.Label(new Rect(card.x + 252f * s, card.y + 92f * s, card.width - 280f * s, 36f * s),
                seqPastState.seqPastCachedTitleText, Mathf.Max(12, Mathf.RoundToInt(26f * s)), UiTheme.WithAlpha(UiTheme.Ink, cardAlpha), TextAnchor.MiddleLeft, true);

            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 142f * s, card.width - 224f * s, 28f * s),
                seqPastState.seqPastCachedQueueNoteText, Mathf.Max(10, Mathf.RoundToInt(16f * s)), UiTheme.WithAlpha(UiTheme.Muted, cardAlpha), TextAnchor.MiddleLeft, false);

            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 178f * s, card.width - 224f * s, 24f * s),
                seqPastState.seqPastCachedSubtitleText,
                Mathf.Max(10, Mathf.RoundToInt(14f * s)), UiTheme.WithAlpha(UiTheme.Faint, cardAlpha), TextAnchor.MiddleLeft, false);

            Rect barBg = new Rect(card.x + 42f * s, card.y + 264f * s, card.width - 84f * s, 14f * s);
            UiTheme.Fill(barBg, UiTheme.WithAlpha(UiTheme.Backdrop, cardAlpha));
            UiTheme.Frame(barBg, UiTheme.WithAlpha(UiTheme.Border, cardAlpha), Mathf.Max(1f, Mathf.Round(s)));
            UiTheme.Fill(new Rect(barBg.x + 2f * s, barBg.y + 2f * s,
                Mathf.Max(0f, (barBg.width - 4f * s) * progress), barBg.height - 4f * s),
                UiTheme.WithAlpha(UiTheme.Brass, cardAlpha));

            UiTheme.Label(new Rect(card.x + 42f * s, card.y + 290f * s, card.width - 84f * s, 24f * s),
                MenuText("Loading next Past...", "正在切换至下一段过去..."),
                Mathf.Max(10, Mathf.RoundToInt(14f * s)), UiTheme.WithAlpha(UiTheme.Muted, cardAlpha), TextAnchor.MiddleCenter, false);

            GUI.color = before;
        }

        private void AbortSequentialPastQueue(string reason)
        {
            if (seqPastState.hostSequentialPastCoroutine != null)
            {
                StopCoroutine(seqPastState.hostSequentialPastCoroutine);
                seqPastState.hostSequentialPastCoroutine = null;
            }
            bool wasTransitioning = IsSequentialPastTransitionLocked();
            int token = seqPastState.hostSequentialPastTransitionToken;
            seqPastState.hostSequentialPastQueue.Clear();
            pastTransition.ResetTransition();
            seqPastState.hasLastAdvancedSequentialPast = false;
            seqPastState.lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            seqPastState.seqPastSuppression.Restore();
            ResetPixelatorForSequentialPastExit(true, true);
            ClearSequentialPastTransitionOverlay(true);
            if (wasTransitioning && sessionStarted && !IsClient && hosting)
            {
                PublishSequentialPastTransition(new PastSceneWire.Frame
                {
                    Kind = PastSceneWire.SequentialTransition,
                    Id = 20,
                    Visible = false,
                    SortingLayer = hostFloorCounter + 1,
                    SortingOrder = token,
                    Values = new float[4]
                });
            }
            LogBoth("SEQUENTIAL-PAST: aborted queue reason=" + (reason ?? "-"));
        }

        private void ResetSequentialPastQueue(bool preservePastFlags = false)
        {
            if (seqPastState.hostSequentialPastCoroutine != null)
            {
                StopCoroutine(seqPastState.hostSequentialPastCoroutine);
                seqPastState.hostSequentialPastCoroutine = null;
            }
            seqPastState.hostSequentialPastQueue.Clear();
            pastTransition.ResetTransition();
            seqPastState.hasLastAdvancedSequentialPast = false;
            seqPastState.lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            seqPastState.hasClientSeqActiveEpoch = false;
            seqPastState.clientSeqActiveEpoch = 0u;
            seqPastState.clientSeqActiveTransitionId = 0;
            seqPastState.clientSeqExpectedTargetFloor = 0;
            seqPastState.clientSeqSourceFloor = -1;
            seqPastState.hasClientSeqLastCompletedEpoch = false;
            seqPastState.clientSeqLastCompletedEpoch = 0u;
            seqPastState.clientSeqLastCompletedTransitionId = 0;
            seqPastState.seqPastSuppression.ReleaseWithoutRestore();
            ResetPixelatorForSequentialPastExit(true, false);
            ClearSequentialPastTransitionOverlay(true);
            if (!preservePastFlags)
            {
                preArkLoadoutSnapshot = null;
                pastTransition.ForgetClearedLoadout();
                floorArrival.ForgetPastStarterGun();
            }
        }
    }
}
