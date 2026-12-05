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
                if (player.inventory != null)
                {
                    player.inventory.DestroyAllGuns();
                    for (int i = 0; i < snap.guns.Count; i++)
                    {
                        SavedGunEntry entry = snap.guns[i];
                        PickupObject prefab = PickupObjectDatabase.GetById(entry.pickupId);
                        Gun gunPrefab = prefab as Gun;
                        if (gunPrefab == null) continue;
                        Gun added = player.inventory.AddGunToInventory(gunPrefab, makeActive: entry.pickupId == snap.currentGunPickupId);
                        if (added != null && !added.InfiniteAmmo && entry.ammo >= 0)
                            added.ammo = Mathf.Min(entry.ammo, added.AdjustedMaxAmmo);
                    }
                }
                for (int i = 0; i < snap.passiveIds.Count; i++)
                {
                    int id = snap.passiveIds[i];
                    if (player.HasPickupID(id)) continue;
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

        private bool TryAdvanceToNextQueuedPast()
        {
            if (IsClient || !hosting || hostSequentialPastTransitioning || hostSequentialPastQueue.Count == 0)
                return false;
            SequentialPastEntry next = hostSequentialPastQueue[0];
            hostSequentialPastQueue.RemoveAt(0);
            hostSequentialPastTransitioning = true;
            LogBoth("SEQUENTIAL-PAST: deferring final victory to run next holder s" + next.slot
                + " (" + next.character + " -> " + next.scene + "), remaining=" + hostSequentialPastQueue.Count);
            StartCoroutine(AdvanceToNextQueuedPastCR(next));
            return true;
        }

        private IEnumerator AdvanceToNextQueuedPastCR(SequentialPastEntry next)
        {
            try
            {
                TimeTubeCreditsController.IsTimeTubing = false;
                if (Pixelator.HasInstance)
                {
                    Pixelator.Instance.ClearFreezeFrame();
                    Pixelator.Instance.DoFinalNonFadedLayer = false;
                    Pixelator.Instance.LerpToLetterbox(1f, 0.25f);
                    Pixelator.Instance.FadeToBlack(0.75f);
                }
                if (GameUIRoot.HasInstance && GameUIRoot.Instance.notificationController != null)
                {
                    string msg = MenuText("Next teammate's Past: ", "下一位队友的过去：") + next.displayName
                        + (hostSequentialPastQueue.Count > 0
                            ? MenuText(" (" + hostSequentialPastQueue.Count + " remaining)", "（剩余 " + hostSequentialPastQueue.Count + " 位）")
                            : MenuText(" (final)", "（最后一位）"));
                    try { GameUIRoot.Instance.notificationController.DoCustomNotification(MenuText("Kill The Past", "抹杀过去"), msg, null, -1, UINotificationController.NotificationColor.GOLD); }
                    catch { }
                }
                yield return new WaitForSeconds(0.8f);
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm == null || !sessionStarted || IsClient) yield break;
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
            }
        }

        private void ResetSequentialPastQueue()
        {
            hostSequentialPastQueue.Clear();
            hostSequentialPastTransitioning = false;
            preArkLoadoutSnapshot = null;
            preArkLoadoutClearedByPriorPast = false;
            cachedParadoxInfiniteStarterGunId = -1;
        }
    }
}
