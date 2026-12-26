using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Dungeonator;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // A managed strike on a client never runs its own explosion: it is submitted to the host,
        // which is the only process allowed to change the world (and the only one whose answer
        // every peer's world is derived from).  The parameter name has to match the game's own
        // (currentTarget): Harmony injects by name, and a mismatch fails the whole patch - measured
        // as the client's blast running locally instead of being submitted.
        public static bool ActiveItemStrikePrefix(TargetedAttackPlayerItem __instance, Vector2 currentTarget)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileStrike)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileStrike, currentTarget);
            return false;
        }

        // Profile 2: the targeted family's goop circle (worldCenter, radius).  The radius is not sent;
        // the host reads it from its own copy of the item.
        public static bool ActiveItemGoopCirclePrefix(TargetedAttackPlayerItem __instance, Vector2 startPoint)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileGoopCircle)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileGoopCircle, startPoint);
            return false;
        }

        private static void ActiveAimArmPrefix(PlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null || plugin.LocalOwnerForActiveItem(__instance) != __0
                || !plugin.IsAnyManagedActiveItem(__instance)) return;
            PendingActiveUseBatch.armed[__instance] = PendingActiveUseBatch.Capture(__instance);
        }

        private static void ActiveAimCancelPrefix(PlayerItem __instance)
        {
            PendingActiveUseBatch.armed.Remove(__instance);
        }

        private static void ActiveAimChangedPostfix(PlayerItem __instance, bool __0)
        {
            if (!__0 && PendingActiveUseBatch.armed.Count != 0)
                PendingActiveUseBatch.armed.Remove(__instance);
        }

        // Native controller movement already respects maxDistance. Clamp the actual sprite centre
        // for mice as well, leaving the host's +1 unit tolerance for pose delivery latency only.
        private static void ActiveAimReticlePostfix(TargetedAttackPlayerItem __instance,
            PlayerController ___m_currentUser, tk2dBaseSprite ___m_extantReticleQuad)
        {
            if (___m_currentUser == null || ___m_extantReticleQuad == null
                || !PendingActiveUseBatch.armed.ContainsKey(__instance)) return;
            Vector2 delta = ___m_extantReticleQuad.WorldCenter - ___m_currentUser.CenterPosition;
            float distance = delta.magnitude;
            if (distance > __instance.maxDistance && distance > 0f)
                ___m_extantReticleQuad.transform.position += (Vector3)(delta * (__instance.maxDistance / distance - 1f));
        }

        // Preserve the native start for older receivers and carry the aim independently of movement.
        public static bool ActiveItemGoopLinePrefix(DirectionalAttackActiveItem __instance, Vector2 startPoint,
            Vector2 direction)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileGoopLine)) return true;
            byte flags, low;
            if (PendingActiveItemRequest.EncodeLineAim(direction, out flags, out low))
                plugin.SubmitActiveProfile(__instance, ActiveProfileGoopLine, startPoint, true, flags, low);
            return false;
        }

        // Profile 4: the radial control family (time stop / slow).  The reported point is the native
        // centre - the user's own position - so the host's selection needs nothing else from the wire.
        public static bool ActiveItemRadialControlPrefix(AffectEnemiesInRadiusItem __instance,
            PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileRadialControl)) return true;
            if (__instance.FlashScreen)
                Pixelator.Instance.FadeToColor(0.1f, Color.white, true, 0.1f);
            plugin.SubmitActiveProfile(__instance, ActiveProfileRadialControl, owner.CenterPosition,
                true, 0, 0, StartRadialOwnerClock);
            return false;
        }

        // Profile 5: the shield.  The report is additive - the owner keeps its native shield (its own
        // object, pose lock and local collision rule), and the host learns the window so its own
        // projectiles stop at that body instead of passing through a player the host has no collider for.
        public static void ActiveItemShieldPostfix(ActiveShieldItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || !__instance.IsCurrentlyActive
                || !plugin.IsManagedActiveProfile(__instance, ActiveProfileShield)) return;
            uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileShield, owner.CenterPosition, false);
            if (ordinal != 0) plugin.activeItemLocalShields[__instance] = ordinal;
        }

        // Reserve before PlayerItem.Use can spend a charge. Only this synchronous use may
        // take the host slot until its heal runs or the finalizer releases the reservation.
        private bool HostHealHasRoom(HealPlayerItem heal, Guid incarnation)
        {
            return activeEffectsState.activeItemUseOrdinal < uint.MaxValue && ActiveItemWireId(heal.PickupObjectId) >= 0
                && EnsureActiveItemAnswerRoom(incarnation, ActiveItemAnswerTable(0, incarnation));
        }

        // Profile 6: the owner heals natively, each other process applies the shared result once.
        public static bool ActiveItemHealPrefix(HealPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance.PickupObjectId == 412
                && user == GameManager.Instance.PrimaryPlayer)
            {
                if (plugin.IsClient) plugin.SubmitActiveProfile(__instance, ActiveProfileRevive, user.CenterPosition);
                else plugin.ExecuteCookieRevival(user.CenterPosition, 0);
                return false;
            }
            if (plugin != null && plugin.sessionStarted && plugin.hosting && !plugin.IsClient
                && user == GameManager.Instance.PrimaryPlayer
                && plugin.IsManagedActiveProfile(__instance, ActiveProfileHeal))
            {
                Guid incarnation = plugin.EnsureLocalIncarnation();
                if ((plugin.activeEffectsState.activeItemReservedHeal != null && !ReferenceEquals(plugin.activeEffectsState.activeItemReservedHeal, __instance))
                    || !plugin.HostHealHasRoom(__instance, incarnation)) return false;
                plugin.activeEffectsState.activeUseLedger.ReleaseHeal();
                plugin.AnswerActiveItemUse(0, incarnation, __instance.PickupObjectId,
                    plugin.activeEffectsState.activeUseLedger.NextOrdinal(), ActiveProfileHeal, 0, user.CenterPosition,
                    user.CenterPosition, ActiveItemResultExecuted, ActiveItemReasonNone);
            }
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner != null && owner == user && plugin.IsManagedActiveProfile(__instance, ActiveProfileHeal))
            {
                uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileHeal, owner.CenterPosition,
                    false);
                // This process's own body is healed by the native code that runs right after this
                // prefix, so the activation is already applied here - the host's answer must not heal
                // this body a second time.
                if (ordinal != 0) plugin.MarkActiveItemHealApplied(plugin.mySlot, ordinal);
            }
            return true;
        }

        // Profile 7: the escape/teleport press.  Unlike the additive profiles this one suppresses the
        // native call: the destination is drawn from this process's own Random state and applied to this
        // process's own world (including the escape's room reset), so a client that runs it decides for
        // the whole session.  The submission carries the item and the initiator's position; the host
        // picks the destination from its own dungeon state and answers with it, and only then does this
        // process move its own body there.
        public static bool ActiveItemEscapePrefix(TeleporterPrototypeItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileEscape)) return true;
            byte flags = 0;
            if (user.HasActiveBonusSynergy(CustomSynergyType.DOUBLE_TELEPORTERS)) flags |= TeleporterSynergy;
            if (user.IsInCombat) flags |= TeleporterInCombat;
            uint ordinal = plugin.SubmitActiveProfile(__instance, ActiveProfileEscape, owner.CenterPosition, true, flags);
            plugin.teleporterUses[ordinal] = new TeleporterUse { Item = __instance };
            AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", __instance.gameObject);
            return false;
        }

        // Profile 8: the spawn-object entity press.  Unlike the additive profiles this one suppresses
        // the native call: the item's own `DoEffect` creates the actor *and* sets that actor's owner
        // (`PortableTurretController.sourcePlayer = LastOwner`), so the process that runs it is the
        // process the entity belongs to.  A client that runs it therefore owns a real entity inside its
        // own world - and the client-side enemy freeze then disables it (measured: `PortableTurret`,
        // controller disabled, no authoritative counterpart anywhere).  The submission carries the item
        // and the initiator's position; the authority creates the entity from its own copy of the item's
        // own prefab fields at its own view of that body, and the entity then arrives at every peer
        // through the same actor replication every enemy uses.
        public static bool ActiveItemSummonPrefix(SpawnObjectPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileSummon)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileSummon, owner.CenterPosition);
            return false;
        }

        // Profile 11 (corpse blast).  *Replacing* on a client, like the escape and the summon: the
        // native body walks **this process's** registry and destroys what it finds there, so a client
        // that runs it eats only its own copies (measured: the corpse vanished on the initiator and
        // nowhere else, §11.73).  One rule of the item is still evaluated locally because it is a
        // local fact with a native consequence - "no corpse in the room means the item is not spent"
        // (the native body calls `ClearCooldowns()` in that case), so an empty room keeps the native
        // path and nothing is submitted.
        public static bool ActiveItemCorpseBlastPrefix(CorpseExplodeActiveItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileCorpseBlast)) return true;
            if (!plugin.AnyCorpseInUserRoom(user)) return true;
            // 原生的两个协同分支（`CorpseExplodeActiveItem.cs:62,71`）问的是 `user`——按道具的这个
            // 真实玩家。它的背包只有本进程有，所以判据在这里求值、结论随请求走（见
            // `ActiveItemRequestFlagsOffset`）。这是"发起者对自己背包的陈述"，与"我按下了这件道具"
            // 同一类信任；权威端仍然自己校验道具、房间与距离，玩法那一半也仍然只在权威端跑。
            byte flags = 0;
            try
            {
                if (user.HasActiveBonusSynergy(CustomSynergyType.CORPSE_EXPLOSHOOT))
                    flags |= CorpseBlastRequestShoot;
                if (user.HasActiveBonusSynergy(CustomSynergyType.CRISIS_ROCK))
                    flags |= CorpseBlastRequestShield;
            }
            catch (Exception error) { plugin.LogBoth("Corpse blast synergy check failed: " + error.Message); }
            if (flags != 0)
                plugin.LogBoth("Corpse blast synergies on the initiator: shoot="
                    + ((flags & CorpseBlastRequestShoot) != 0 ? 1 : 0) + " shield="
                    + ((flags & CorpseBlastRequestShield) != 0 ? 1 : 0));
            plugin.SubmitActiveProfile(__instance, ActiveProfileCorpseBlast, owner.CenterPosition, true, flags);
            AkSoundEngine.PostEvent("Play_OBJ_dead_again_01", __instance.gameObject);
            return false;
        }

        // Profile 9: the room-object press (the folding table item).  Replacing, like the escape and the
        // summon.  The report carries the item's own placement point - the point the native code itself
        // computes - so the authority can resolve the same cell from its own dungeon and its own view of
        // the initiator's body; the object is created there and enters the environment contract.
        public static bool ActiveItemRoomObjectPrefix(FoldingTableItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileRoomObject)) return true;
            plugin.SubmitActiveProfile(__instance, ActiveProfileRoomObject,
                plugin.RoomObjectPlacementPoint(owner));
            AkSoundEngine.PostEvent("Play_ITM_Folding_Table_Use_01", __instance.gameObject);
            return false;
        }

        // The item's own placement rule, evaluated on the process that owns the aim: the native code
        // uses `user.CenterPosition + (user.unadjustedAimPoint.XY() - user.CenterPosition).normalized`
        // and then asks that room for the nearest available cell.  Only the direction matters there (the
        // native code normalizes it), so this is the same point the native call would use, and the
        // authority re-derives the cell from it with its own room.
        private Vector2 RoomObjectPlacementPoint(PlayerController user)
        {
            Vector2 centre = user.CenterPosition;
            Vector2 direction = user.unadjustedAimPoint.XY() - centre;
            if (direction.sqrMagnitude < 0.0001f) return centre;
            return centre + direction.normalized;
        }

        // Profile 10: the escape rope.  Replacing on a client, like the teleporter: the item's own
        // `DoEffect` resolves the destination from this process's own floor and then resets the room it
        // leaves, so the process that runs it decides both for the session.  The submission carries the
        // item and the initiator's position; the authority resolves the destination with the item's own
        // rule against its own floor and answers with the room's own base position, and only then does
        // this process move its own body.
        public static bool ActiveItemEscapeRopePrefix(EscapeRopeItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController owner = plugin == null ? null : plugin.LocalOwnerForActiveItem(__instance);
            if (owner == null || owner != user) return true;
            if (!plugin.IsManagedActiveProfile(__instance, ActiveProfileEscapeRope)) return true;
            // A rider's press runs the item's own *cart* half first
            // (`currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)`).  That half stays a
            // local act here - the cart a rider sits in is occupied only in that rider's own world, so
            // this process is the only one that can run it.  It runs here, in the item's own order (a room
            // that completely prevents leaving returns before the cart half, exactly as the item's own
            // `DoEffect` does), and the escape half below stays the authority's business.
            //
            // D27（矿车契约，`src/EtgMultiplayerMineCart.cs`）：矿车本身**已经**有契约了 ——
            // 容量 4、驾驶者唯一（最早上车者）、host 持有 `cartKey -> 乘员表 + 驾驶位`、乘员由 mod 钉住。
            // 所以这次 `EvacuateSpecificPlayer` 不再是"mod 看不见的一次本地动作"：本进程本来就是这辆车的
            // 权威端（每端只有自己的本地玩家会上原生车），它的驾驶者层下一拍就会发现原生车没了，
            // 把"我下车了"上报给 host，由 host 把驾驶权顺延给车上最早的那一位。这里不需要额外做什么，
            // 只要**按原生顺序**把这半段跑完（玩家从原生 rider 槽里出得来），上面那条上报才有得可看。
            if (user.IsInMinecart || plugin.LocalCartKey() != 0)
            {
                RoomHandler riderRoom = user.CurrentRoom;
                if (riderRoom != null && riderRoom.CompletelyPreventLeaving) return true;
                MineCartController cart = user.currentMineCart;
                if (cart != null) cart.EvacuateSpecificPlayer(user, true);
                else if (plugin.LocalCartKey() != 0)
                {
                    plugin.SendOrApplyCartLeave(plugin.LocalCartKey(), null);
                    plugin.ReleaseLocalCartRole(user);
                }
            }
            plugin.SubmitActiveProfile(__instance, ActiveProfileEscapeRope, owner.CenterPosition);
            return false;
        }

        public static bool ActiveItemUsePrefix(PlayerItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (__instance == null || __0 == null) return true;
            if (!GameManager.HasInstance || GameManager.Instance == null || __0 != GameManager.Instance.PrimaryPlayer)
                return true;
            if (!plugin.IsClient)
            {
                HealPlayerItem heal = __instance as HealPlayerItem;
                if (!plugin.hosting || heal == null || heal.PickupObjectId == 412
                    || !plugin.IsManagedActiveProfile(heal, ActiveProfileHeal)) return true;
                if (heal.IsCurrentlyActive || heal.IsOnCooldown || !heal.CanBeUsed(__0)) return true;
                if (plugin.activeEffectsState.activeItemReservedHeal != null
                    || !plugin.HostHealHasRoom(heal, plugin.EnsureLocalIncarnation())) return false;
                plugin.activeEffectsState.activeUseLedger.ReserveHeal(heal);
                return true;
            }
            // Do not let a later charge on the same instance race a pending snapshot.
            foreach (PendingActiveItemRequest request in plugin.activeEffectsState.activeItemPending)
                if (request.useBatch != null && ReferenceEquals(request.useBatch.itemRef, __instance)
                    && (request.profile == PendingActiveItemRequest.RoomTarget
                        || request.profile == ActiveProfileStrike || request.profile == ActiveProfileGoopCircle
                        || request.profile == ActiveProfileGoopLine || request.profile == ActiveProfileRadialControl))
                    return false;
            bool confirming = __instance.IsCurrentlyActive && PendingActiveUseBatch.armed.ContainsKey(__instance);
            if (!confirming && (__instance.IsCurrentlyActive || __instance.IsOnCooldown || !__instance.CanBeUsed(__0)))
                return true;
            if (!plugin.IsAnyManagedActiveItem(__instance)) return true;
            if (plugin.clientGameplayReadiness == ClientGameplayReadiness.Ready
                && plugin.activeEffectsState.activeItemUseOrdinal < uint.MaxValue)
                return true;
            float now = Time.unscaledTime;
            if (now >= plugin.activeEffectsState.activeItemBlockedLogAt)
            {
                plugin.activeEffectsState.activeItemBlockedLogAt = now + 1f;
                plugin.LogBoth("ACTIVE-BLOCK-NOT-READY readiness=" + plugin.clientGameplayReadiness
                    + " mask=" + (int)plugin.clientReadinessBlockMask
                    + " item=" + __instance.PickupObjectId
                    + " ordinal=" + plugin.activeEffectsState.activeItemUseOrdinal);
            }
            return false;
        }

        public static void ActiveItemUsePostfix(PlayerItem __instance, bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PendingActiveUseBatch batch = plugin.activeEffectsState.activeItemUseInFlightBatch;
            if (batch != null && ReferenceEquals(batch.itemRef, __instance))
            {
                batch.destroyedByThisUse = __result;
                plugin.activeEffectsState.activeUseLedger.EndBatch();
            }
        }

        public static Exception ActiveItemUseFinalizer(PlayerItem __instance, Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && ReferenceEquals(plugin.activeEffectsState.activeItemReservedHeal, __instance))
                plugin.activeEffectsState.activeUseLedger.ReleaseHeal();
            if (plugin != null && plugin.activeEffectsState.activeItemUseInFlightBatch != null
                && ReferenceEquals(plugin.activeEffectsState.activeItemUseInFlightBatch.itemRef, __instance))
            {
                plugin.activeEffectsState.activeUseLedger.EndBatch();
            }
            return __exception;
        }

        private void RollbackRejectedActiveItem(PendingActiveUseBatch batch)
        {
            if (batch == null) return;
            PlayerController local = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            if (local == null || local.activeItems == null) return;
            if (batch.itemRef != null && local.activeItems.Contains(batch.itemRef))
            {
                batch.itemRef.numberOfUses = batch.preUses;
                batch.itemRef.CurrentRoomCooldown = batch.preRoomCooldown;
                batch.itemRef.CurrentTimeCooldown = batch.preTimeCooldown;
                batch.itemRef.CurrentDamageCooldown = batch.preDamageCooldown;
                return;
            }
            if (!batch.destroyedByThisUse) return;
            if (local.activeItems.Count >= local.maxActiveItemsHeld) return;
            PlayerItem prefab = PickupObjectDatabase.GetById(batch.itemId) as PlayerItem;
            if (prefab == null || prefab.gameObject == null) return;
            Vector3 spawnPos = local.gameObject != null && local.gameObject.transform != null
                ? local.gameObject.transform.position : Vector3.zero;
            GameObject cloneGo = UnityEngine.Object.Instantiate(prefab.gameObject, spawnPos, Quaternion.identity);
            if (cloneGo == null) return;
            PlayerItem clone = cloneGo.GetComponent<PlayerItem>();
            if (clone == null)
            {
                UnityEngine.Object.Destroy(cloneGo);
                return;
            }
            clone.numberOfUses = batch.preUses > 0 ? batch.preUses : 1;
            clone.CurrentRoomCooldown = batch.preRoomCooldown;
            clone.CurrentTimeCooldown = batch.preTimeCooldown;
            clone.CurrentDamageCooldown = batch.preDamageCooldown;
            local.GetEquippedWith(clone, false);
            if (!local.activeItems.Contains(clone))
            {
                UnityEngine.Object.Destroy(cloneGo);
            }
        }
    }
}
