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
            public readonly List<SavedGunEntry> guns = new List<SavedGunEntry>();
            public readonly List<int> passiveIds = new List<int>();
            public readonly List<int> activeIds = new List<int>();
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

        private readonly List<SequentialPastEntry> hostSequentialPastQueue = new List<SequentialPastEntry>();
        private SequentialPastPhase sequentialPastPhase = SequentialPastPhase.Idle;
        private bool hasLastAdvancedSequentialPast;
        private uint lastAdvancedEpoch;
        private int lastAdvancedSourceFloor = -1;
        private int hostSequentialPastTransitionToken;
        private Coroutine hostSequentialPastCoroutine;
        private float seqPastDupBlockedLogAt;
        private PreArkLoadoutSnapshot preArkLoadoutSnapshot;
        private bool preArkLoadoutClearedByPriorPast;
        private static int cachedPastBulletPickupId = -1;
        private readonly SeqPastSuppressionScope seqPastSuppression = new SeqPastSuppressionScope();
        private SeqPastOverlayPhase seqPastOverlayPhase = SeqPastOverlayPhase.Hidden;
        private float seqPastOverlayElapsed;
        private float seqPastFadeOutElapsed;
        private float seqPastWatchdogTimer;
        private float seqPastTransitionDuration = 2.4f;
        private int seqPastTransitionNextSlot = -1;
        private int seqPastTransitionRemaining;
        private PlayableCharacters seqPastTransitionNextChar = PlayableCharacters.Pilot;
        private string seqPastTransitionNextName = "";
        private string seqPastTransitionNextScene = "";
        private bool seqPastInputLocked;
        private int seqPastLockedSourceFloor = -1;
        private PlayerController seqPastLockedPlayer;
        private bool hasClientSeqActiveEpoch;
        private uint clientSeqActiveEpoch;
        private int clientSeqActiveTransitionId;
        private int clientSeqExpectedTargetFloor;
        private int clientSeqSourceFloor = -1;
        private bool hasClientSeqLastCompletedEpoch;
        private uint clientSeqLastCompletedEpoch;
        private int clientSeqLastCompletedTransitionId;
        private Texture seqPastCachedPortrait;
        private Color seqPastCachedSlotColor = Color.white;
        private string seqPastCachedBadgeText = "?";
        private string seqPastCachedTitleText = "";
        private string seqPastCachedSubtitleText = "";
        private string seqPastCachedQueueNoteText = "";

        internal bool IsSequentialPastTransitionLocked()
        {
            return sequentialPastPhase == SequentialPastPhase.TransitionOverlay
                || sequentialPastPhase == SequentialPastPhase.LoadingTarget;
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
                for (int i = 0; i < player.activeItems.Count; i++)
                    if (player.activeItems[i] != null) snap.activeIds.Add(player.activeItems[i].PickupObjectId);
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
            preArkLoadoutClearedByPriorPast = false;
            LogBoth("SEQUENTIAL-PAST: captured pre-Ark loadout snapshot guns=" + snap.guns.Count
                + " passives=" + snap.passiveIds.Count + " actives=" + snap.activeIds.Count
                + " keys=" + snap.keys + " shells=" + snap.currency);
        }

        private void RestorePreArkLoadoutSnapshot(PlayerController player)
        {
            if (player == null || preArkLoadoutSnapshot == null || !preArkLoadoutClearedByPriorPast) return;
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
                for (int i = 0; i < snap.activeIds.Count; i++)
                {
                    int id = snap.activeIds[i];
                    if (player.HasPickupID(id)) continue;
                    PickupObject prefab = PickupObjectDatabase.GetById(id);
                    if (prefab != null) LootEngine.GivePrefabToPlayer(prefab.gameObject, player);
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
                preArkLoadoutClearedByPriorPast = false;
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
            for (int i = 0; i < hostSequentialPastQueue.Count; i++)
                if (IsSequentialPastEntryEligible(hostSequentialPastQueue[i])) return true;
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
            return hostSequentialPastQueue.Count > 0 && hostSequentialPastQueue[0].isCoopPast;
        }

        private void PrepareSequentialPastQueueOnArk()
        {
            if (IsClient || !hosting) return;
            CapturePreArkLoadoutSnapshot();
            hostSequentialPastQueue.Clear();
            sequentialPastPhase = SequentialPastPhase.Idle;
            hasLastAdvancedSequentialPast = false;
            lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            List<SequentialPastEntry> holders = BuildPastBulletHoldersSnapshot();
            for (int i = 0; i < holders.Count; i++) hostSequentialPastQueue.Add(holders[i]);
            if (hostSequentialPastQueue.Count > 0)
            {
                string summary = "";
                for (int i = 0; i < hostSequentialPastQueue.Count; i++)
                {
                    SequentialPastEntry e = hostSequentialPastQueue[i];
                    if (i > 0) summary += ", ";
                    summary += "s" + e.slot + ":" + e.character + "->" + e.scene;
                }
                LogBoth("SEQUENTIAL-PAST: queued " + hostSequentialPastQueue.Count + " holder(s): " + summary);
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
                if (hostSequentialPastQueue.Count > 0)
                {
                    LogBoth("SEQUENTIAL-PAST: party entered normal Bullet Hell; clearing sequential past queue.");
                    hostSequentialPastQueue.Clear();
                }
                return;
            }
            if (hostSequentialPastQueue.Count == 0) return;
            for (int i = 0; i < hostSequentialPastQueue.Count; i++)
            {
                SequentialPastEntry e = hostSequentialPastQueue[i];
                if (string.Equals(e.scene, custom, StringComparison.Ordinal)
                    && e.isGunslingerPast == GameManager.IsGunslingerPast)
                {
                    hostSequentialPastQueue.RemoveAt(i);
                    LogBoth("SEQUENTIAL-PAST: started s" + e.slot + " (" + e.scene + "), remaining=" + hostSequentialPastQueue.Count);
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
            if (hostSequentialPastQueue.Count == 0) return false;
            if (hasLastAdvancedSequentialPast && lastAdvancedEpoch == sessionEpoch && lastAdvancedSourceFloor == hostFloorCounter)
            {
                float now = Time.unscaledTime;
                if (now >= seqPastDupBlockedLogAt)
                {
                    seqPastDupBlockedLogAt = now + 1f;
                    LogBoth("SEQ-PAST-DUP-BLOCKED: epoch=" + sessionEpoch + " floor=" + hostFloorCounter);
                }
                return true;
            }
            while (hostSequentialPastQueue.Count > 0)
            {
                SequentialPastEntry next = hostSequentialPastQueue[0];
                hostSequentialPastQueue.RemoveAt(0);
                if (!IsSequentialPastEntryEligible(next))
                {
                    LogBoth("SEQUENTIAL-PAST: skipping ineligible queued past s"
                        + (next != null ? next.slot.ToString() : "?")
                        + " (" + (next != null ? next.scene : "null") + "), remaining=" + hostSequentialPastQueue.Count);
                    continue;
                }
                hasLastAdvancedSequentialPast = true;
                lastAdvancedEpoch = sessionEpoch;
                lastAdvancedSourceFloor = hostFloorCounter;
                sequentialPastPhase = SequentialPastPhase.TransitionOverlay;
                hostSequentialPastTransitionToken++;
                int token = hostSequentialPastTransitionToken;
                LogBoth("SEQUENTIAL-PAST: deferring final victory to run next holder s" + next.slot
                    + " (" + next.character + " -> " + next.scene + "), remaining=" + hostSequentialPastQueue.Count);
                if (hostSequentialPastCoroutine != null)
                {
                    StopCoroutine(hostSequentialPastCoroutine);
                    hostSequentialPastCoroutine = null;
                }
                hostSequentialPastCoroutine = StartCoroutine(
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
            if (bossMusicPlaying)
            {
                bossMusicPlaying = false;
                bossMusicTrack = "";
                bossMusicVictoryEnding = true;
                bossMusicStops++;
                bossMusicNextSendAt = 0f;
            }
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
                clientEndingReplayAborted = false;
                if (transitionId == 0 || transitionId == clientSeqActiveTransitionId)
                {
                    if (transitionId != 0)
                    {
                        hasClientSeqLastCompletedEpoch = true;
                        clientSeqLastCompletedEpoch = sessionEpoch;
                        clientSeqLastCompletedTransitionId = transitionId;
                    }
                    seqPastSuppression.Restore();
                    ResetPixelatorForSequentialPastExit(true, true);
                    BeginFadeOutSequentialPastTransitionOverlay(true);
                }
                return;
            }

            if (transitionId != 0)
            {
                if (hasClientSeqActiveEpoch && clientSeqActiveEpoch == sessionEpoch
                    && clientSeqActiveTransitionId == transitionId
                    && seqPastOverlayPhase == SeqPastOverlayPhase.Opaque)
                {
                    return;
                }
                if (hasClientSeqLastCompletedEpoch && clientSeqLastCompletedEpoch == sessionEpoch
                    && clientSeqLastCompletedTransitionId == transitionId)
                {
                    return;
                }
            }
            else if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque && hasClientSeqActiveEpoch
                && clientSeqActiveEpoch == sessionEpoch)
            {
                int sameSlot = Mathf.RoundToInt(frame.Values[0]);
                if (sameSlot == seqPastTransitionNextSlot
                    && string.Equals(frame.Source ?? "", seqPastTransitionNextScene, StringComparison.Ordinal))
                    return;
            }

            hasClientSeqActiveEpoch = true;
            clientSeqActiveEpoch = sessionEpoch;
            clientSeqActiveTransitionId = transitionId;
            clientSeqExpectedTargetFloor = expectedTargetFloor;
            clientSeqSourceFloor = myFloor;

            if (convictEndingReplay != null)
            {
                ClearConvictReplays();
                clientEndingReplayAborted = true;
            }
            if (guideEndingReplay != null)
            {
                ClearGuideReplays();
                clientEndingReplayAborted = true;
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
            seqPastSuppression.Acquire();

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
            return clientSeqSourceFloor >= 0 && pktFloor == clientSeqSourceFloor;
        }

        private void ShowSequentialPastTransitionOverlay(int nextSlot, PlayableCharacters nextChar,
            string nextName, string nextScene, int remaining, float duration, int sourceFloor)
        {
            seqPastOverlayPhase = SeqPastOverlayPhase.Opaque;
            seqPastOverlayElapsed = 0f;
            seqPastFadeOutElapsed = 0f;
            seqPastWatchdogTimer = 0f;
            seqPastTransitionDuration = duration;
            seqPastTransitionNextSlot = nextSlot;
            seqPastTransitionNextChar = nextChar;
            seqPastTransitionNextName = nextName ?? "";
            seqPastTransitionNextScene = nextScene ?? "";
            seqPastTransitionRemaining = remaining;

            seqPastCachedSlotColor = nextSlot >= 0 ? SlotColor(nextSlot) : (Color)UiTheme.Brass;
            seqPastCachedBadgeText = nextSlot >= 0 ? "P" + (nextSlot + 1) : "?";
            seqPastCachedPortrait = null;
            if (IsVanillaKnownCharacter(nextChar))
            {
                Texture tex;
                if (WikiSettlementPortraits.TryGet((byte)nextChar, out tex) && tex != null)
                    seqPastCachedPortrait = tex;
            }
            seqPastCachedTitleText = !string.IsNullOrEmpty(seqPastTransitionNextName)
                ? seqPastTransitionNextName
                : (IsVanillaKnownCharacter(nextChar) ? ShortNameOf((byte)nextChar) : seqPastCachedBadgeText);
            seqPastCachedSubtitleText = MenuText("Entering: ", "即将进入：") + seqPastTransitionNextScene;
            seqPastCachedQueueNoteText = remaining > 0
                ? MenuText(remaining + " other teammate Past(s) queued after this",
                    "之后还有 " + remaining + " 位队友的过去")
                : MenuText("Final Past in queue", "队列中的最后一位过去");

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            seqPastLockedSourceFloor = sourceFloor;
            if (gm != null && gm.PrimaryPlayer != null)
            {
                if (seqPastLockedPlayer != null && seqPastLockedPlayer != gm.PrimaryPlayer)
                    seqPastLockedPlayer.ClearInputOverride("seq_past_transition");
                gm.PrimaryPlayer.SetInputOverride("seq_past_transition");
                seqPastLockedPlayer = gm.PrimaryPlayer;
                seqPastInputLocked = true;
            }
        }

        private void ReleaseSequentialPastInputLockOnly()
        {
            if (!seqPastInputLocked) return;
            seqPastInputLocked = false;
            if (seqPastLockedPlayer != null)
            {
                seqPastLockedPlayer.ClearInputOverride("seq_past_transition");
                seqPastLockedPlayer = null;
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null)
                gm.PrimaryPlayer.ClearInputOverride("seq_past_transition");
        }

        private void BeginFadeOutSequentialPastTransitionOverlay(bool releaseInputNow)
        {
            if (releaseInputNow) ReleaseSequentialPastInputLockOnly();
            if (!IsClient) hostSeqTransitionPackets = null;
            if (IsClient && clientSeqActiveTransitionId != 0)
            {
                hasClientSeqLastCompletedEpoch = true;
                clientSeqLastCompletedEpoch = sessionEpoch;
                clientSeqLastCompletedTransitionId = clientSeqActiveTransitionId;
            }
            seqPastSuppression.ReleaseWithoutRestore();
            ResetPixelatorForSequentialPastExit(true, true);
            if (seqPastOverlayPhase == SeqPastOverlayPhase.Opaque)
            {
                seqPastOverlayPhase = SeqPastOverlayPhase.FadingOut;
                seqPastFadeOutElapsed = 0f;
            }
        }

        private void ClearSequentialPastTransitionOverlay(bool releaseInputNow = true)
        {
            seqPastOverlayPhase = SeqPastOverlayPhase.Hidden;
            seqPastOverlayElapsed = 0f;
            seqPastFadeOutElapsed = 0f;
            seqPastWatchdogTimer = 0f;
            seqPastTransitionNextSlot = -1;
            seqPastTransitionRemaining = 0;
            seqPastTransitionNextName = "";
            seqPastTransitionNextScene = "";
            seqPastCachedPortrait = null;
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
                seqPastFadeOutElapsed += dt;
                if (seqPastFadeOutElapsed >= SeqPastFadeOutDuration)
                    ClearSequentialPastTransitionOverlay(false);
                return;
            }

            seqPastOverlayElapsed += dt;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            bool isLoading = gm != null && gm.IsLoadingLevel;
            if (!isLoading) seqPastWatchdogTimer += dt;
            else seqPastWatchdogTimer += dt * (SeqPastWatchdogNormalTimeout / SeqPastWatchdogLoadingTimeout);

            if (seqPastWatchdogTimer >= SeqPastWatchdogNormalTimeout)
            {
                bool allowReleaseInput = !sessionStarted || settlementPending || settlementFinalized
                    || (currentFloorDescriptor != null && currentFloorDescriptor.generation != seqPastLockedSourceFloor);
                LogBoth("SEQ-PAST-WATCHDOG: overlay timeout elapsed=" + seqPastOverlayElapsed.ToString("F1")
                    + "s loading=" + (isLoading ? 1 : 0) + " releaseInput=" + (allowReleaseInput ? 1 : 0));
                ResetPixelatorForSequentialPastExit(true, true);
                if (!IsClient && sequentialPastPhase != SequentialPastPhase.ActivePast && !hostFloorLoading)
                    sequentialPastPhase = SequentialPastPhase.Idle;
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
                seqPastSuppression.Acquire();

                const float duration = 2.4f;
                int expectedTargetFloor = hostFloorCounter + 1;
                hostSeqTransitionToken = token;
                ShowSequentialPastTransitionOverlay(next.slot, next.character, next.displayName, next.scene,
                    hostSequentialPastQueue.Count, duration, startFloor);

                PublishSequentialPastTransition(new PastSceneWire.Frame
                {
                    Kind = PastSceneWire.SequentialTransition,
                    Id = 20,
                    Visible = true,
                    SortingLayer = expectedTargetFloor,
                    SortingOrder = token,
                    Source = next.scene ?? "",
                    Text = next.displayName ?? "",
                    Values = new float[] { (float)next.slot, (float)next.character, (float)hostSequentialPastQueue.Count, duration }
                });

                float waitElapsed = 0f;
                while (waitElapsed < 1.9f && sessionStarted && !IsClient && hostSequentialPastTransitionToken == token)
                {
                    waitElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.25f);
                    yield return null;
                }

                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || !sessionStarted || IsClient || hostSequentialPastTransitionToken != token)
                    yield break;

                if (!IsSequentialPastEntryEligible(next))
                {
                    LogBoth("SEQUENTIAL-PAST: queued past s" + next.slot + " (" + next.scene
                        + ") became ineligible during transition; advancing or falling back to victory.");
                    ResetPixelatorForSequentialPastExit(true, true);
                    seqPastSuppression.Restore();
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

                sequentialPastPhase = SequentialPastPhase.LoadingTarget;
                ClearPastScene();
                ClearBossDeathView();
                ClearCoopPastDuel();
                victorySettlementRequested = false;
                settlementPending = false;
                settlementFinalized = false;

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
                pendingArkReset = next.isGunslingerPast ? (byte)2 : (byte)1;
                if (gm.PrimaryPlayer != null)
                {
                    ResetArkPlayer(gm.PrimaryPlayer, pendingArkReset);
                    if (seqPastInputLocked)
                    {
                        gm.PrimaryPlayer.SetInputOverride("seq_past_transition");
                        seqPastLockedPlayer = gm.PrimaryPlayer;
                    }
                }
                gm.LoadCustomLevel(next.scene);
                loadedNextLevel = true;
            }
            finally
            {
                if (hostSequentialPastTransitionToken == token)
                    hostSequentialPastCoroutine = null;
                if (!loadedNextLevel && hostSequentialPastTransitionToken == token)
                {
                    ResetPixelatorForSequentialPastExit(true, true);
                    hostSeqTransitionPackets = null;
                    sequentialPastPhase = SequentialPastPhase.Idle;
                    hasLastAdvancedSequentialPast = false;
                    lastAdvancedSourceFloor = -1;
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
                ? 1f - Mathf.Clamp01(seqPastFadeOutElapsed / SeqPastFadeOutDuration)
                : 1f;
            if (overlayAlpha <= 0f) return;
            float cardAlpha = seqPastOverlayPhase == SeqPastOverlayPhase.FadingOut
                ? overlayAlpha
                : Mathf.Clamp01(seqPastOverlayElapsed / SeqPastCardFadeInDuration);
            float t = seqPastOverlayElapsed / Mathf.Max(0.5f, seqPastTransitionDuration);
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

            Color slotCol = UiTheme.WithAlpha(seqPastCachedSlotColor, seqPastCachedSlotColor.a * cardAlpha);
            UiTheme.Fill(new Rect(card.x + 6f * s, card.y + 6f * s, card.width - 12f * s, 4f * s), slotCol);

            UiTheme.ShadowedLabel(
                new Rect(card.x + 28f * s, card.y + 24f * s, card.width - 56f * s, 38f * s),
                MenuText("PAST KILLED  ·  NEXT TEAMMATE", "过去已改写  ·  前往下一位队友的过去"),
                Mathf.Max(12, Mathf.RoundToInt(24f * s)), UiTheme.BrassBright, TextAnchor.MiddleCenter, true, s, cardAlpha);

            Rect portraitFrame = new Rect(card.x + 42f * s, card.y + 92f * s, 128f * s, 128f * s);
            UiTheme.Fill(portraitFrame, UiTheme.WithAlpha(UiTheme.Backdrop, cardAlpha));
            UiTheme.Frame(portraitFrame, slotCol, Mathf.Max(2f, Mathf.Round(2f * s)));
            if (seqPastCachedPortrait != null)
            {
                GUI.color = new Color(1f, 1f, 1f, cardAlpha);
                GUI.DrawTextureWithTexCoords(
                    new Rect(portraitFrame.x + 4f * s, portraitFrame.y + 4f * s, 120f * s, 120f * s),
                    seqPastCachedPortrait, new Rect(0f, 0f, 1f, 1f), true);
                GUI.color = before;
            }
            else
            {
                UiTheme.Label(portraitFrame, seqPastCachedBadgeText,
                    Mathf.Max(14, Mathf.RoundToInt(32f * s)), UiTheme.WithAlpha(UiTheme.Ink, cardAlpha), TextAnchor.MiddleCenter, true);
            }

            if (seqPastTransitionNextSlot >= 0)
            {
                UiTheme.Chip(new Rect(card.x + 194f * s, card.y + 98f * s, 46f * s, 24f * s),
                    seqPastCachedBadgeText,
                    Mathf.Max(10, Mathf.RoundToInt(14f * s)), slotCol, UiTheme.WithAlpha(UiTheme.Backdrop, cardAlpha));
            }
            UiTheme.Label(new Rect(card.x + 252f * s, card.y + 92f * s, card.width - 280f * s, 36f * s),
                seqPastCachedTitleText, Mathf.Max(12, Mathf.RoundToInt(26f * s)), UiTheme.WithAlpha(UiTheme.Ink, cardAlpha), TextAnchor.MiddleLeft, true);

            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 142f * s, card.width - 224f * s, 28f * s),
                seqPastCachedQueueNoteText, Mathf.Max(10, Mathf.RoundToInt(16f * s)), UiTheme.WithAlpha(UiTheme.Muted, cardAlpha), TextAnchor.MiddleLeft, false);

            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 178f * s, card.width - 224f * s, 24f * s),
                seqPastCachedSubtitleText,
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
            if (hostSequentialPastCoroutine != null)
            {
                StopCoroutine(hostSequentialPastCoroutine);
                hostSequentialPastCoroutine = null;
            }
            bool wasTransitioning = IsSequentialPastTransitionLocked();
            int token = hostSequentialPastTransitionToken;
            hostSequentialPastQueue.Clear();
            sequentialPastPhase = SequentialPastPhase.Idle;
            hasLastAdvancedSequentialPast = false;
            lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            seqPastSuppression.Restore();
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
            if (hostSequentialPastCoroutine != null)
            {
                StopCoroutine(hostSequentialPastCoroutine);
                hostSequentialPastCoroutine = null;
            }
            hostSequentialPastQueue.Clear();
            sequentialPastPhase = SequentialPastPhase.Idle;
            hasLastAdvancedSequentialPast = false;
            lastAdvancedSourceFloor = -1;
            hostSeqTransitionPackets = null;
            hasClientSeqActiveEpoch = false;
            clientSeqActiveEpoch = 0u;
            clientSeqActiveTransitionId = 0;
            clientSeqExpectedTargetFloor = 0;
            clientSeqSourceFloor = -1;
            hasClientSeqLastCompletedEpoch = false;
            clientSeqLastCompletedEpoch = 0u;
            clientSeqLastCompletedTransitionId = 0;
            seqPastSuppression.ReleaseWithoutRestore();
            ResetPixelatorForSequentialPastExit(true, false);
            ClearSequentialPastTransitionOverlay(true);
            if (!preservePastFlags)
            {
                preArkLoadoutSnapshot = null;
                preArkLoadoutClearedByPriorPast = false;
                cachedParadoxInfiniteStarterGunId = -1;
            }
        }
    }
}
