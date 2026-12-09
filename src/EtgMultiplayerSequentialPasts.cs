using System;
using System.Collections;
using System.Collections.Generic;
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

        private readonly List<SequentialPastEntry> hostSequentialPastQueue = new List<SequentialPastEntry>();
        private bool hostSequentialPastTransitioning;
        private PreArkLoadoutSnapshot preArkLoadoutSnapshot;
        private bool preArkLoadoutClearedByPriorPast;
        private static int cachedPastBulletPickupId = -1;
        private bool seqPastTransitionVisible;
        private float seqPastTransitionStartAt;
        private float seqPastTransitionDuration = 2.4f;
        private int seqPastTransitionNextSlot = -1;
        private int seqPastTransitionRemaining;
        private PlayableCharacters seqPastTransitionNextChar = PlayableCharacters.Pilot;
        private string seqPastTransitionNextName = "";
        private string seqPastTransitionNextScene = "";
        private bool seqPastInputLocked;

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
                    player.carriedConsumables.KeyBullets = snap.keys;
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

        internal bool HasQueuedSequentialPast()
        {
            return hostSequentialPastQueue.Count > 0;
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
            hostSequentialPastTransitioning = false;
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
            if (IsClient || !hosting || hostSequentialPastTransitioning || string.IsNullOrEmpty(custom)) return;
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
            if (IsClient || !hosting || hostSequentialPastTransitioning || hostSequentialPastQueue.Count == 0)
                return false;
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
                hostSequentialPastTransitioning = true;
                LogBoth("SEQUENTIAL-PAST: deferring final victory to run next holder s" + next.slot
                    + " (" + next.character + " -> " + next.scene + "), remaining=" + hostSequentialPastQueue.Count);
                StartCoroutine(AdvanceToNextQueuedPastCR(next));
                return true;
            }
            return false;
        }

        partial void OnSequentialPastCreditsIntercept(ref bool intercepted, ref IEnumerator waitRoutine)
        {
            if (IsClient || !hosting || hostSequentialPastTransitioning || hostSequentialPastQueue.Count == 0)
                return;
            bool inEndTimes = pastSceneArk != null
                || (GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES);
            if (inEndTimes) return;
            if (bossMusicPlaying)
            {
                bossMusicPlaying = false;
                bossMusicTrack = "";
                bossMusicVictoryEnding = true;
                bossMusicStops++;
                bossMusicNextSendAt = 0f;
            }
            if (!TryAdvanceToNextQueuedPast()) return;
            intercepted = true;
            waitRoutine = WaitSequentialPastTransitionCR();
        }

        private IEnumerator WaitSequentialPastTransitionCR()
        {
            while (sessionStarted && !IsClient && hostSequentialPastTransitioning)
                yield return null;
        }

        partial void OnClientSequentialPastTransitionFrame(PastSceneWire.Frame frame)
        {
            ApplyClientSequentialPastTransition(frame);
        }

        private void ApplyClientSequentialPastTransition(PastSceneWire.Frame frame)
        {
            if (frame == null || !IsClient) return;
            if (!frame.Visible || frame.Values == null || frame.Values.Length < 4)
            {
                ClearSequentialPastTransitionOverlay();
                return;
            }
            if (convictEndingReplay != null)
            {
                convictEndingReplay = null;
                clientEndingReplayAborted = true;
            }
            if (guideEndingReplay != null)
            {
                guideEndingReplay = null;
                clientEndingReplayAborted = true;
            }
            ClearPastScene();
            ClearBossDeathView();
            ClearCoopPastDuel();
            TimeTubeCreditsController.IsTimeTubing = false;
            if (Pixelator.HasInstance && Pixelator.Instance != null)
            {
                Pixelator.Instance.ClearFreezeFrame();
                Pixelator.Instance.DoFinalNonFadedLayer = false;
            }
            int nextSlot = Mathf.RoundToInt(frame.Values[0]);
            PlayableCharacters nextChar = (PlayableCharacters)Mathf.RoundToInt(frame.Values[1]);
            int remaining = Mathf.Max(0, Mathf.RoundToInt(frame.Values[2]));
            float duration = Mathf.Clamp(frame.Values[3], 1.2f, 5f);
            ShowSequentialPastTransitionOverlay(nextSlot, nextChar, frame.Text ?? "", frame.Source ?? "", remaining, duration);
        }

        private void ShowSequentialPastTransitionOverlay(int nextSlot, PlayableCharacters nextChar,
            string nextName, string nextScene, int remaining, float duration)
        {
            seqPastTransitionVisible = true;
            seqPastTransitionStartAt = Time.unscaledTime;
            seqPastTransitionDuration = duration;
            seqPastTransitionNextSlot = nextSlot;
            seqPastTransitionNextChar = nextChar;
            seqPastTransitionNextName = nextName ?? "";
            seqPastTransitionNextScene = nextScene ?? "";
            seqPastTransitionRemaining = remaining;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null && !seqPastInputLocked)
            {
                gm.PrimaryPlayer.SetInputOverride("seq_past_transition");
                seqPastInputLocked = true;
            }
        }

        private void ClearSequentialPastTransitionOverlay()
        {
            seqPastTransitionVisible = false;
            seqPastTransitionNextSlot = -1;
            seqPastTransitionRemaining = 0;
            seqPastTransitionNextName = "";
            seqPastTransitionNextScene = "";
            if (seqPastInputLocked)
            {
                seqPastInputLocked = false;
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.PrimaryPlayer != null)
                    gm.PrimaryPlayer.ClearInputOverride("seq_past_transition");
            }
        }

        private IEnumerator AdvanceToNextQueuedPastCR(SequentialPastEntry next)
        {
            bool retryNextOrSettle = false;
            try
            {
                TimeTubeCreditsController.IsTimeTubing = false;
                Shader.SetGlobalFloat("_Tubiness", 0f);
                if (Pixelator.HasInstance && Pixelator.Instance != null)
                {
                    Pixelator.Instance.ClearFreezeFrame();
                    Pixelator.Instance.AdditionalCoreStackRenderPass = null;
                    Pixelator.Instance.DoFinalNonFadedLayer = false;
                }
                const float duration = 2.4f;
                ShowSequentialPastTransitionOverlay(next.slot, next.character, next.displayName, next.scene,
                    hostSequentialPastQueue.Count, duration);
                PublishPastScene(new PastSceneWire.Frame
                {
                    Kind = PastSceneWire.SequentialTransition,
                    Id = 20,
                    Visible = true,
                    Source = next.scene ?? "",
                    Text = next.displayName ?? "",
                    Values = new[] { (float)next.slot, (float)next.character, (float)hostSequentialPastQueue.Count, duration }
                }, true);

                float endWait = Time.unscaledTime + 2.0f;
                while (Time.unscaledTime < endWait && sessionStarted && !IsClient)
                    yield return null;

                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || !sessionStarted || IsClient) yield break;
                if (!IsSequentialPastEntryEligible(next))
                {
                    LogBoth("SEQUENTIAL-PAST: queued past s" + next.slot + " (" + next.scene
                        + ") became ineligible during transition; advancing or falling back to victory.");
                    ClearSequentialPastTransitionOverlay();
                    if (sessionStarted && !IsClient && hosting)
                        PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.SequentialTransition, Id = 20, Visible = false }, true);
                    retryNextOrSettle = true;
                    yield break;
                }
                ClearPastScene();
                ClearBossDeathView();
                ClearCoopPastDuel();
                victorySettlementRequested = false;
                settlementPending = false;
                settlementFinalized = false;
                if (GameUIRoot.HasInstance) GameUIRoot.Instance.ToggleUICamera(true);
                GameManager.IsCoopPast = next.isCoopPast;
                GameManager.IsGunslingerPast = next.isGunslingerPast;
                pendingArkReset = next.isGunslingerPast ? (byte)2 : (byte)1;
                if (gm.PrimaryPlayer != null) ResetArkPlayer(gm.PrimaryPlayer, pendingArkReset);
                gm.LoadCustomLevel(next.scene);
            }
            finally
            {
                hostSequentialPastTransitioning = false;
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

        private void DrawSequentialPastTransition()
        {
            if (!seqPastTransitionVisible || settlementVisible) return;
            float elapsed = Mathf.Max(0f, Time.unscaledTime - seqPastTransitionStartAt);
            if (elapsed > seqPastTransitionDuration + 15f)
            {
                ClearSequentialPastTransitionOverlay();
                return;
            }
            float alpha = Mathf.Clamp01(elapsed / 0.25f);
            float progress = Mathf.Clamp01(elapsed / Mathf.Max(0.5f, seqPastTransitionDuration));
            float s = PanelLayoutScale(new Vector2(Screen.width, Screen.height));
            Vector2 o = new Vector2((Screen.width - 1280f * s) / 2f, (Screen.height - 720f * s) / 2f);
            Color before = GUI.color;

            UiTheme.Fill(new Rect(0f, 0f, Screen.width, Screen.height), UiTheme.WithAlpha(UiTheme.Backdrop, 0.94f * alpha));
            float line = Mathf.Max(1f, Mathf.Round(2f * s));
            UiTheme.Fill(new Rect(0f, o.y + 132f * s, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f * alpha));
            UiTheme.Fill(new Rect(0f, o.y + 588f * s, Screen.width, line), UiTheme.WithAlpha(UiTheme.Brass, 0.55f * alpha));

            Rect card = new Rect(o.x + 290f * s, o.y + 188f * s, 700f * s, 344f * s);
            UiTheme.Panel(card, UiTheme.SurfaceRaised, UiTheme.Brass, s);

            Color slotCol = seqPastTransitionNextSlot >= 0 ? SlotColor(seqPastTransitionNextSlot) : (Color)UiTheme.Brass;
            UiTheme.Fill(new Rect(card.x + 6f * s, card.y + 6f * s, card.width - 12f * s, 4f * s), slotCol);

            UiTheme.ShadowedLabel(
                new Rect(card.x + 28f * s, card.y + 24f * s, card.width - 56f * s, 38f * s),
                MenuText("PAST KILLED  ·  NEXT TEAMMATE", "过去已改写  ·  前往下一位队友的过去"),
                Mathf.Max(12, Mathf.RoundToInt(24f * s)), UiTheme.BrassBright, TextAnchor.MiddleCenter, true, s);

            Rect portraitFrame = new Rect(card.x + 42f * s, card.y + 92f * s, 128f * s, 128f * s);
            UiTheme.Fill(portraitFrame, UiTheme.Backdrop);
            UiTheme.Frame(portraitFrame, slotCol, Mathf.Max(2f, Mathf.Round(2f * s)));
            Texture portraitTex;
            if (WikiSettlementPortraits.TryGet((byte)seqPastTransitionNextChar, out portraitTex) && portraitTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.DrawTextureWithTexCoords(
                    new Rect(portraitFrame.x + 4f * s, portraitFrame.y + 4f * s, 120f * s, 120f * s),
                    portraitTex, new Rect(0f, 0f, 1f, 1f), true);
                GUI.color = before;
            }
            else
            {
                UiTheme.Label(portraitFrame,
                    seqPastTransitionNextSlot >= 0 ? "P" + (seqPastTransitionNextSlot + 1) : "?",
                    Mathf.Max(14, Mathf.RoundToInt(32f * s)), UiTheme.Ink, TextAnchor.MiddleCenter, true);
            }

            if (seqPastTransitionNextSlot >= 0)
            {
                UiTheme.Chip(new Rect(card.x + 194f * s, card.y + 98f * s, 46f * s, 24f * s),
                    "P" + (seqPastTransitionNextSlot + 1),
                    Mathf.Max(10, Mathf.RoundToInt(14f * s)), slotCol, UiTheme.Backdrop);
            }
            string charTitle = !string.IsNullOrEmpty(seqPastTransitionNextName)
                ? seqPastTransitionNextName : ShortNameOf((byte)seqPastTransitionNextChar);
            UiTheme.Label(new Rect(card.x + 252f * s, card.y + 92f * s, card.width - 280f * s, 36f * s),
                charTitle, Mathf.Max(12, Mathf.RoundToInt(26f * s)), UiTheme.Ink, TextAnchor.MiddleLeft, true);

            string queueNote = seqPastTransitionRemaining > 0
                ? MenuText(seqPastTransitionRemaining + " other teammate Past(s) queued after this",
                    "之后还有 " + seqPastTransitionRemaining + " 位队友的过去")
                : MenuText("Final Past in queue", "队列中的最后一位过去");
            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 142f * s, card.width - 224f * s, 28f * s),
                queueNote, Mathf.Max(10, Mathf.RoundToInt(16f * s)), UiTheme.Muted, TextAnchor.MiddleLeft, false);

            UiTheme.Label(new Rect(card.x + 194f * s, card.y + 178f * s, card.width - 224f * s, 24f * s),
                MenuText("Entering: ", "即将进入：") + seqPastTransitionNextScene,
                Mathf.Max(10, Mathf.RoundToInt(14f * s)), UiTheme.Faint, TextAnchor.MiddleLeft, false);

            Rect barBg = new Rect(card.x + 42f * s, card.y + 264f * s, card.width - 84f * s, 14f * s);
            UiTheme.Fill(barBg, UiTheme.Backdrop);
            UiTheme.Frame(barBg, UiTheme.Border, Mathf.Max(1f, Mathf.Round(s)));
            UiTheme.Fill(new Rect(barBg.x + 2f * s, barBg.y + 2f * s,
                Mathf.Max(0f, (barBg.width - 4f * s) * progress), barBg.height - 4f * s), UiTheme.Brass);

            UiTheme.Label(new Rect(card.x + 42f * s, card.y + 290f * s, card.width - 84f * s, 24f * s),
                MenuText("Loading next Past...", "正在切换至下一段过去..."),
                Mathf.Max(10, Mathf.RoundToInt(14f * s)), UiTheme.Muted, TextAnchor.MiddleCenter, false);

            GUI.color = before;
        }

        private void ResetSequentialPastQueue()
        {
            hostSequentialPastQueue.Clear();
            hostSequentialPastTransitioning = false;
            ClearSequentialPastTransitionOverlay();
            preArkLoadoutSnapshot = null;
            preArkLoadoutClearedByPriorPast = false;
            cachedParadoxInfiniteStarterGunId = -1;
        }
    }
}
