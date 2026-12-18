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
    internal sealed class ActiveItemWorldFlow
    {
        private ActiveItemWorldFlow() { }

        // The client-side decision every profile prefix shares: this must be a started session, a
        // client, and this process's own primary player using the item.  The host's own use is the
        // authority and is never intercepted.
        internal static PlayerController LocalOwnerForActiveItem(EtgMultiplayerPlugin host, PlayerItem item)
        {
            if (!host.AuthoritySessionStarted || item == null) return null;
            if (!host.AuthorityIsClient) return null;
            PlayerController owner = item.LastOwner;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (owner == null && gm != null) owner = gm.PrimaryPlayer;
            if (gm == null || owner == null || gm.PrimaryPlayer != owner) return null;
            return owner;
        }

        // The managed profile set of this slice, resolved from the live item itself (never a name).
        internal static bool IsManagedActiveProfile(PlayerItem item, byte profile)
        {
            if (profile == EtgMultiplayerPlugin.PendingActiveItemRequest.RoomTarget)
                return item != null && !item.consumable && (item is EmptyBottleItem || item is WandOfWonderItem);
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileRevive) return item is HealPlayerItem && item.PickupObjectId == 412;
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileDrill) return item is PaydayDrillItem;
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileStrike || profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileGoopCircle)
            {
                TargetedAttackPlayerItem targeted = item as TargetedAttackPlayerItem;
                if (targeted == null) return false;
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileStrike)
                    return targeted.strikeExplosionData != null && targeted.strikeExplosionData.damage > 0f;
                return targeted.doesGoop && targeted.goopDefinition != null && targeted.goopRadius > 0f;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileGoopLine)
            {
                DirectionalAttackActiveItem directional = item as DirectionalAttackActiveItem;
                return directional != null && directional.doesGoop && directional.goopDefinition != null
                    && directional.attackLength > 0f;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileRadialControl)
            {
                // Only the immediate form is managed: the native over-time variant applies its effect
                // from a coroutine over EffectTime (a different, still unsupported slice).
                RadialSlowItem slow = item as RadialSlowItem;
                return slow != null && slow.EffectRadius > 0f && slow.EffectTime <= 0f;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileShield)
            {
                ActiveShieldItem shield = item as ActiveShieldItem;
                return shield != null && shield.MaxShieldTime > 0f;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileEscape)
            {
                // The teleporter family: its destination set is the floor's rooms, which is exactly what
                // the authority can resolve on its own.  The floor-changing branches (next floor, secret
                // floor, the creepy eye room) are deliberately not managed - see the host side.
                return item is TeleporterPrototypeItem;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileHeal)
            {
                // Only the "every player" form is managed, and only the plain form of it: the amount has
                // to be a number every process can resolve from its own copy of the item (the synergy
                // variant's amount depends on the *initiator's* active synergies and would have to cross
                // the wire), and the revive and temporary-buff variants change state this profile does
                // not carry (revive is the R10 slice).  The "+1 maximum health" half some of them have
                // is carried: it is a field every process can read and the native rule is two lines.
                HealPlayerItem heal = item as HealPlayerItem;
                return heal != null && heal.HealsBothPlayers && heal.healingAmount > 0f
                    && !heal.HasHealingSynergy && !heal.DoesRevive && !heal.ProvidesTemporaryDamageBuff;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileSummon)
            {
                // The spawn-object family, and only its *entity* form: a prefab that is a real `AIActor`
                // (the portable turret), created at the user's own body and living on its own.  The
                // family's other forms are deliberately not managed here - cigarettes and the
                // kage-bunshin copies are their own effects, the radial-copy form is a different shape,
                // and the synergy-override form would need the *initiator's* active synergies, which the
                // host must not read from its own passive inventory (plan 12.4).
                SpawnObjectPlayerItem spawn = item as SpawnObjectPlayerItem;
                if (spawn == null) return false;
                if (spawn.IsCigarettes || spawn.IsKageBunshinItem || spawn.SpawnRadialCopies) return false;
                if (spawn.HasOverrideSynergyItem) return false;
                return SummonEntityPrefab(spawn) != null;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileRoomObject)
            {
                // The environment family's own item: the folding table.  Managed only when the item
                // really carries the object it creates - an item whose prefab is missing would have
                // nothing authoritative to create, and the plan's rule is that the existing
                // FoldingTable contract is what the created object has to join.
                FoldingTableItem folding = item as FoldingTableItem;
                return folding != null && folding.TableToSpawn != null;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCorpseBlast)
            {
                // 只有真的带着爆炸数据的这一件才算被管理：主机要拿它自己的那份数据去炸，
                // 数据缺失时应当让原生路径照旧（而不是接受一次什么都炸不掉的提交）。
                CorpseExplodeActiveItem blast = item as CorpseExplodeActiveItem;
                return blast != null && blast.CorpseExplosionData != null;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileEscapeRope)
            {
                // The family's own item, which is *not* a `TeleporterPrototypeItem` (measured: the
                // delivered profile-7 hook never saw a rope press).  Its destination set is the floor the
                // authority already owns, so it is managed as the plain escape it is; the item's own
                // refusals (a room that prevents leaving, the rat floor, a hellgeon boss room, and the
                // wild-west entrance, whose branch does not escape at all) are evaluated on the host
                // against that room and are refusals - never an accepted use that moves nobody.
                return item is EscapeRopeItem;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCheeseWheel)
            {
                return item is CheeseWheelItem;
            }
            return false;
        }

        // The item's own prefab field, resolved exactly the way the native `DoSpawn` resolves it (the
        // explicit enemy guid first, then the serialized object).  Managed only when the result is a
        // real actor: the profiles's subject is a world entity that lives on its own, not a projectile
        // or a piece of debris.
        internal static GameObject SummonEntityPrefab(SpawnObjectPlayerItem spawn)
        {
            if (spawn == null) return null;
            GameObject prefab = null;
            if (!string.IsNullOrEmpty(spawn.enemyGuidToSpawn))
            {
                try
                {
                    AIActor fromDatabase = EnemyDatabase.GetOrLoadByGuid(spawn.enemyGuidToSpawn);
                    if (fromDatabase != null) prefab = fromDatabase.gameObject;
                }
                catch (Exception) { prefab = null; }
            }
            if (prefab == null) prefab = spawn.objectToSpawn;
            if (prefab == null) return null;
            return prefab.GetComponent<AIActor>() != null ? prefab : null;
        }

        internal static uint SubmitActiveProfile(EtgMultiplayerPlugin host, PlayerItem item, byte profile, Vector2 point)
        {
            return SubmitActiveProfile(host, item, profile, point, true, 0);
        }

        internal static uint SubmitActiveProfile(EtgMultiplayerPlugin host, PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect)
        {
            return SubmitActiveProfile(host, item, profile, point, replacedLocalEffect, 0);
        }

        // 本地事实："这一端的世界里，用户所在房间还有没有可炸的尸体"。原生的 `DoEffect` 在没有尸体时
        // 走 `ClearCooldowns()`（道具不被消耗），客户端按同一条规则决定要不要提交这次使用。
        internal static bool AnyCorpseInUserRoom(PlayerController user)
        {
            if (user == null || user.CurrentRoom == null) return false;
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject corpse = corpses[i];
                    if (corpse == null) continue;
                    if (corpse.transform.position.GetAbsoluteRoom() != user.CurrentRoom) continue;
                    if (corpse.GetComponent<tk2dBaseSprite>() == null) continue;
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        internal static uint SubmitActiveProfile(EtgMultiplayerPlugin host, PlayerItem item, byte profile, Vector2 point, bool replacedLocalEffect,
            byte flags, byte lineAimLow = 0, Action<PlayerItem, byte> onExecuted = null)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (replacedLocalEffect) activeEffectsState.activeUseLedger.RecordSuppressedStrike();
            int itemId = item.PickupObjectId;
            if (!host.AuthorityIsFinite(point.x) || !host.AuthorityIsFinite(point.y))
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                host.AuthorityLogBoth("Active-item profile " + profile + " for " + itemId
                    + " had a non-finite point; not replicated");
                return 0;
            }
            if (activeEffectsState.activeItemUseOrdinal == uint.MaxValue) return 0u;
            activeEffectsState.activeUseLedger.NextOrdinal();
            EtgMultiplayerPlugin.PendingActiveItemRequest pending = new EtgMultiplayerPlugin.PendingActiveItemRequest();
            pending.itemId = itemId;
            pending.ordinal = activeEffectsState.activeItemUseOrdinal;
            pending.profile = profile;
            pending.point = point;
            pending.flags = flags;
            pending.lineAimLow = lineAimLow;
            pending.onExecuted = onExecuted;
            pending.replacedLocalEffect = replacedLocalEffect;
            if (replacedLocalEffect && item != null)
            {
                EtgMultiplayerPlugin.PendingActiveUseBatch batch = activeEffectsState.activeItemUseInFlightBatch;
                if (batch == null || !ReferenceEquals(batch.itemRef, item))
                {
                    batch = EtgMultiplayerPlugin.PendingActiveUseBatch.Begin(item);
                    activeEffectsState.activeUseLedger.BeginBatch(batch);
                }
                batch.remainingPending++;
                pending.useBatch = batch;
            }
            EtgMultiplayerPlugin.PendingActiveUseBatch.Supersede(activeEffectsState.activeItemPending, item, activeEffectsState.activeItemUseInFlightBatch);
            EtgMultiplayerPlugin.PendingActiveUseBatch.Supersede(activeEffectsState.activeItemLate, item, activeEffectsState.activeItemUseInFlightBatch);
            // A success awaiting a ready world or native movement may outlive both
            // lists. Keep its movement/receipt intact, not credit for a newer cooldown.
            if (item is TeleporterPrototypeItem)
                foreach (EtgMultiplayerPlugin.TeleporterUse use in host.ActiveWorldTeleporters.Values)
                    if (ReferenceEquals(use.Item, item)) use.Item = null;
            pending.nextAttemptAt = 0f;
            pending.deadline = Time.unscaledTime + EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemGiveUpSeconds;
            activeEffectsState.activeItemPending.Add(pending);
            host.ActiveWorldSendRequest(pending);
            activeEffectsState.activeUseLedger.RecordUse("profile=" + profile + " item=" + itemId + " ordinal=" + pending.ordinal
                + " point=" + point);
            host.AuthorityLogBoth("Active-item use " + (replacedLocalEffect ? "submitted (local effect replaced) " : "reported (owner keeps its native effect) ")
                + activeEffectsState.activeItemUseLast);
            return pending.ordinal;
        }

        internal static ulong ActiveItemHealKey(int slot, uint ordinal)
        {
            return ((ulong)(uint)slot << 32) | ordinal;
        }

        internal static void MarkActiveItemHealApplied(EtgMultiplayerActiveEffectsState activeEffectsState, int slot, uint ordinal)
        {
            ulong key = ActiveItemHealKey(slot, ordinal);
            if (activeEffectsState.activeItemHealAppliedKeys.Contains(key)) return;
            activeEffectsState.activeItemHealAppliedKeys.Add(key);
            if (activeEffectsState.activeItemHealAppliedKeys.Count > EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemHealKeyCapacity)
                activeEffectsState.activeItemHealAppliedKeys.RemoveAt(0);
        }

        // The item's own "every player" rule applied to *this* process's own body: the amount and the
        // set come from the item's own fields (resolved against this process's database), and the heal
        // itself is the game's own ApplyHealing, so the maximum-health clamp stays the game's.  Only the
        // user's own body is a local act; every other body is this same call on that body's own process.
        internal static bool ApplyHealOnThisProcess(EtgMultiplayerPlugin host, HealPlayerItem heal, int initiatorSlot, uint ordinal)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            // Dead and ghost bodies have a final outcome for this activation. A body or
            // health component that has not loaded yet is still retryable, not proof of death.
            if (activeEffectsState.activeItemHealAppliedKeys.Contains(key)) return true;
            if (heal == null) return false;
            float amount = heal.healingAmount;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            if (local == null) return false;
            if (local.IsGhost || (local.healthHaver != null && local.healthHaver.IsDead))
            {
                MarkActiveItemHealApplied(activeEffectsState, initiatorSlot, ordinal);
                return true;
            }
            if (local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            if (!(amount > 0f))
            {
                // Nothing to add is the item's own data saying "already whole": that is a completed
                // local outcome, not an unproven one.
                MarkActiveItemHealApplied(activeEffectsState, initiatorSlot, ordinal);
                return true;
            }
            if (heal.IsOrange && initiatorSlot == (host.AuthorityIsClient ? host.ActiveWorldLocalSlot : 0))
            {
                StatModifier orange = new StatModifier();
                orange.amount = 1f;
                orange.modifyType = StatModifier.ModifyMethod.ADDITIVE;
                orange.statToBoost = PlayerStats.StatType.Health;
                local.ownerlessStatModifiers.Add(orange);
                local.stats.RecalculateStats(local);
            }
            local.healthHaver.ApplyHealing(amount);
            MarkActiveItemHealApplied(activeEffectsState, initiatorSlot, ordinal);
            activeEffectsState.activeItemHealApplied++;
            activeEffectsState.activeItemHealAmountLast = amount;
            host.AuthorityLogBoth("Authoritative heal " + heal.PickupObjectId + " from slot " + initiatorSlot + " ordinal "
                + ordinal + " applied to this process's own body (+" + amount + ")");
            return true;
        }

        // Compact the registry before any effect callback can append new corpses. Survivors
        // and selected targets both retain their original order; the only trim is at the tail.
        internal static void CollectCorpseBlastTargets(EtgMultiplayerActiveEffectsState activeEffectsState, List<GameObject> corpses, RoomHandler room)
        {
            activeEffectsState.corpseBlastScratch.Clear();
            int keep = 0;
            for (int i = 0; i < corpses.Count; i++)
            {
                GameObject corpse = corpses[i];
                if (corpse != null && corpse.GetComponent<tk2dBaseSprite>() != null
                    && corpse.transform.position.GetAbsoluteRoom() == room)
                {
                    activeEffectsState.corpseBlastScratch.Add(corpse);
                    continue;
                }
                if (i != keep) corpses[keep] = corpse;
                keep++;
            }
            if (keep < corpses.Count) corpses.RemoveRange(keep, corpses.Count - keep);
        }

        // 主机侧：把原生 `DoEffect` 的循环照做到**自己那份**注册表上（房间由发起者的复制位置解析），
        // 并且比原生多一步——把尸体从 `AllCorpses` 里摘掉再销毁。原生只 `Destroy`，注册表里会
        // 留一个已销毁条目（§11.71 记过这是原生行为）；这里由我们控制这条路径，摘干净之后
        // "绑定的那一具没了"就立刻成为 §11.69 那套移除广播的依据。
        internal static int ExplodeCorpsesInRoom(EtgMultiplayerPlugin host, CorpseExplodeActiveItem blast, Vector2 origin, int slot,
            byte requestFlags)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            RoomHandler room = gm != null && gm.Dungeon != null && gm.Dungeon.data != null
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(origin.ToIntVector2()) : null;
            if (room == null || blast == null || blast.CorpseExplosionData == null) return 0;
            CollectCorpseBlastTargets(activeEffectsState, StaticReferenceManager.AllCorpses, room);
            int exploded = 0;
            Exception firstFailure = null;
            // 三个列表是**一份**逐点记录，必须一起清：只清位置而留下上一炸的 flags/direction，
            // 下一次发送就会按同一个下标读到**上一次**的协同标志（实测 `r1-20260918-005840-611`：
            // 第一次按键（无协同）留下 flags=0，第二次按键权威端 `bullets=1 shields=1`、
            // `fxSent` 也发了，客户端 `fxPlayed` 2→3 说明消息确实到了，但 `presentedBullets=
            // presentedShields=0`——收到的是上一次那份 0 标志）。
            activeEffectsState.corpseBlastPoints.Clear();
            activeEffectsState.corpseBlastFlags.Clear();
            activeEffectsState.corpseBlastDirections.Clear();
            for (int i = 0; i < activeEffectsState.corpseBlastScratch.Count; i++)
            {
                GameObject corpse = activeEffectsState.corpseBlastScratch[i];
                tk2dBaseSprite sprite = corpse.GetComponent<tk2dBaseSprite>();
                Vector2 center = sprite != null ? sprite.WorldCenter : (Vector2)corpse.transform.position;
                // R10（计划 13.5「交互尸体」的协同分支，§11.74 记过"仍不带"）：原生
                // `CorpseExplodeActiveItem.DoEffect` 在每一具尸体上还跑两个协同分支
                // （`decompiled/CorpseExplodeActiveItem.cs:62-74`）：
                //   * `CORPSE_EXPLOSHOOT`：朝**最近的一个敌人**补射一发（`FireBullet`，
                //     伤害归权威端）；
                //   * `CRISIS_ROCK`：在尸体位置放一个护盾物件（`ShieldForCrisisStoneSynergy`）。
                // 两个都是玩法，所以由**权威端**照原生跑；表现那一半由 `SendCorpseBlastFx`
                // 把"这一具补射了/放了护盾"连同方向送到各端。
                // 判据本身不是权威端能自己算的：原生问的是 `user.HasActiveBonusSynergy(...)`，而
                // `user` 的背包只在发起者自己的进程里（权威端这边 `item` 是数据库模板，
                // `LastOwner` 是空的——§11.84 实测），所以结论由发起端上报、权威端照它跑玩法。
                byte synergyFlags = 0;
                Vector2 bulletDirection = Vector2.zero;
                // 补射的发射者：原生 `FireBullet` 用 `LastOwner` 做 `SetOwnerSafe`（击杀归属）。权威端
                // 只在自己就是发起者时才有这个 PlayerController（`AllPlayers` 从不含联机玩家），
                // 远端补射没有可挂的原生玩家；尸体爆炸则由 HandleExplosion 的协程单独保留发起者。
                PlayerController shooter = slot == 0 ? GameManager.Instance.PrimaryPlayer : null;
                try
                {
                    if ((requestFlags & EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastRequestShoot) != 0)
                    {
                        float nearestDistance = -1f;
                        AIActor nearest = room.GetNearestEnemy(center, out nearestDistance);
                        if (nearest != null)
                        {
                            bulletDirection = nearest.CenterPosition - center;
                            FireCorpseSynergyBullet(activeEffectsState, blast, center, bulletDirection, shooter);
                            synergyFlags |= EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxFlagBullet;
                            activeEffectsState.corpseBlastSynergyBullets++;
                        }
                    }
                }
                catch (Exception error) { host.AuthorityLogBoth("Corpse blast shoot synergy failed: " + error.Message); }
                try
                {
                    if ((requestFlags & EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastRequestShield) != 0)
                    {
                        if (blast.ShieldForCrisisStoneSynergy == null)
                        {
                            activeEffectsState.corpseBlastSynergyShieldMissing++;
                        }
                        else
                        {
                            UnityEngine.Object.Instantiate(blast.ShieldForCrisisStoneSynergy,
                                (Vector3)center, Quaternion.identity);
                            synergyFlags |= EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxFlagShield;
                            activeEffectsState.corpseBlastSynergyShields++;
                        }
                    }
                }
                catch (Exception error) { host.AuthorityLogBoth("Corpse blast shield synergy failed: " + error.Message); }
                activeEffectsState.corpseBlastPoints.Add(center);
                activeEffectsState.corpseBlastFlags.Add(synergyFlags);
                activeEffectsState.corpseBlastDirections.Add(bulletDirection);
                try
                {
                    Exploder.Explode((Vector3)center, blast.CorpseExplosionData, Vector2.zero, null, true);
                    exploded++;
                }
                catch (Exception error)
                {
                    // All targets are already detached. Finish the batch before reporting Unknown.
                    if (firstFailure == null) firstFailure = error;
                }
                try { SpawnManager.Despawn(corpse); } catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
            int failed = activeEffectsState.corpseBlastScratch.Count - exploded;
            activeEffectsState.activeItemCorpseBlastExploded += exploded;
            activeEffectsState.corpseBlastScratch.Clear();
            if (firstFailure != null)
            {
                activeEffectsState.corpseBlastPoints.Clear();
                activeEffectsState.corpseBlastFlags.Clear();
                activeEffectsState.corpseBlastDirections.Clear();
                throw new InvalidOperationException("Corpse blast failed on " + failed + " target(s): "
                    + firstFailure.Message, firstFailure);
            }
            return exploded;
        }
        // 接收端：把补射那一发**当表现**造出来（同一串原生调用，然后把碰撞与伤害都关掉）。
        // 造的是同一发原生子弹，所以外观/速度/轨迹与权威端一致；不同的是它在这端不再改任何状态。
        internal static bool PresentCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 point,
            Vector2 direction)
        {
            try
            {
                AIBulletBank bank = blast.GetComponent<AIBulletBank>();
                if (bank == null) return false;
                GameObject bullet = bank.CreateProjectileFromBank((Vector3)point,
                    BraveMathCollege.Atan2Degrees(direction), "default");
                if (bullet == null) return false;
                Projectile projectile = bullet.GetComponent<Projectile>();
                if (projectile != null)
                {
                    // 纯表现：不打玩家、不打敌人、不撞地形——它只按同样的方向飞出去给这一端看。
                    projectile.collidesWithPlayer = false;
                    projectile.collidesWithEnemies = false;
                    if (projectile.specRigidbody != null)
                        projectile.specRigidbody.CollideWithTileMap = false;
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        // 权威端：照原生 `CorpseExplodeActiveItem.FireBullet` 的同一串调用补射一发
        // （`decompiled/CorpseExplodeActiveItem.cs:100-115`）：从尸体的 `AIBulletBank` 取弹、
        // 设成不打玩家只打敌人、并把发射者记成道具持有者。伤害因此只发生在权威端。
        internal static void FireCorpseSynergyBullet(EtgMultiplayerActiveEffectsState activeEffectsState, CorpseExplodeActiveItem blast, Vector2 shootPoint,
            Vector2 direction, PlayerController owner)
        {
            AIBulletBank bank = blast.GetComponent<AIBulletBank>();
            if (bank == null)
            {
                activeEffectsState.corpseBlastSynergyBankMissing++;
                return;
            }
            GameObject bullet = bank.CreateProjectileFromBank((Vector3)shootPoint,
                BraveMathCollege.Atan2Degrees(direction), "default");
            if (bullet == null) return;
            Projectile projectile = bullet.GetComponent<Projectile>();
            if (projectile == null) return;
            projectile.collidesWithPlayer = false;
            projectile.collidesWithEnemies = true;
            // 原生还做三件事，但它们都要一个 `PlayerController`：`SetOwnerSafe`、`SetNewShooter` 与
            // "忽略敌方子弹阻挡层"。权威端手上只有发起者 slot 是 0（自己）时才有这个对象，其余
            // 情况这三步挂不上去——补射照样飞、照样伤敌人，只是不记在谁的账上。这个差额单独计数。
            if (owner == null)
            {
                activeEffectsState.corpseBlastSynergyUnattributed++;
                return;
            }
            projectile.SetOwnerSafe(owner, owner.ActorName);
            projectile.SetNewShooter(owner.specRigidbody);
            projectile.specRigidbody.AddCollisionLayerIgnoreOverride(
                CollisionMask.LayerToMask(CollisionLayer.EnemyBulletBlocker));
        }

        // 主机：把这一炸的位置列表广播给所有端（表现用；接收端不重放伤害）。
        internal static void SendCorpseBlastFx(EtgMultiplayerPlugin host, int itemId)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (activeEffectsState.corpseBlastPoints.Count == 0) return;
            int wireId = host.ActiveWorldWireId(itemId);
            if (wireId < 0) return;
            int start = 0;
            while (start < activeEffectsState.corpseBlastPoints.Count)
            {
                int count = Math.Min(EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxMaxPoints, activeEffectsState.corpseBlastPoints.Count - start);
                byte[] packet = new byte[EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxHeader + count * EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxPointSize];
                EtgMultiplayerPlugin.ActiveWorldWrite32(packet, 0, WireProtocol.Magic);
                packet[4] = EtgMultiplayerPlugin.ActiveWorldValues.MsgCorpseBlastFx;
                packet[6] = (byte)count;
                packet[7] = EtgMultiplayerPlugin.AuthorityValues.ProtocolRevision;
                EtgMultiplayerPlugin.ActiveWorldWrite32(packet, 8, unchecked((uint)wireId));
                for (int i = 0; i < count; i++)
                {
                    Vector2 point = activeEffectsState.corpseBlastPoints[start + i];
                    int at = EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxHeader + i * EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxPointSize;
                    EtgMultiplayerPlugin.ActiveWorldWritePosition(packet, at, point.x);
                    EtgMultiplayerPlugin.ActiveWorldWritePosition(packet, at + 2, point.y);
                    Vector2 direction = start + i < activeEffectsState.corpseBlastDirections.Count
                        ? activeEffectsState.corpseBlastDirections[start + i] : Vector2.zero;
                    EtgMultiplayerPlugin.ActiveWorldWriteDirection(packet, at + 4, direction.x);
                    EtgMultiplayerPlugin.ActiveWorldWriteDirection(packet, at + 6, direction.y);
                    packet[at + 8] = start + i < activeEffectsState.corpseBlastFlags.Count
                        ? activeEffectsState.corpseBlastFlags[start + i] : (byte)0;
                    packet[at + 9] = 0;
                    packet[at + 10] = 0;
                    packet[at + 11] = 0;
                }
                host.ActiveWorldBroadcast(packet);
                activeEffectsState.corpseBlastFxSent += count;
                start += count;
            }
        }

        // 接收端：只重放表现。用的是那件道具自己的 `CorpseExplosionData.effect` 预制体
        // （原生 `Exploder` 生成的就是它，见 `decompiled/Exploder.cs:505`）与它自己的震屏设置，
        // **不跑 `Exploder`**，因此没有伤害、推力或破坏。
        internal static void HandleCorpseBlastFx(EtgMultiplayerPlugin host, byte[] data)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            int count = data[6];
            if (count <= 0 || data.Length < EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxHeader + count * EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxPointSize)
            {
                activeEffectsState.corpseBlastFxInvalid++;
                return;
            }
            CorpseExplodeActiveItem blast = host.AuthorityReadActiveItem(BitConverter.ToInt32(data, 8)) as CorpseExplodeActiveItem;
            ExplosionData fx = blast != null ? blast.CorpseExplosionData : null;
            if (fx == null) { activeEffectsState.corpseBlastFxInvalid++; return; }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            for (int i = 0; i < count; i++)
            {
                int off = EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxHeader + i * EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxPointSize;
                Vector2 point = new Vector2(BitConverter.ToInt16(data, off) / EtgMultiplayerPlugin.ActiveWorldValues.CorpsePositionScale,
                    BitConverter.ToInt16(data, off + 2) / EtgMultiplayerPlugin.ActiveWorldValues.CorpsePositionScale);
                if (!host.AuthorityIsFinite(point.x) || !host.AuthorityIsFinite(point.y)) { activeEffectsState.corpseBlastFxInvalid++; continue; }
                Vector2 direction = new Vector2(BitConverter.ToInt16(data, off + 4) / 100f,
                    BitConverter.ToInt16(data, off + 6) / 100f);
                byte flags = data[off + 8];
                try
                {
                    if (fx.effect != null)
                        SpawnManager.SpawnVFX(fx.effect, (Vector3)point, Quaternion.identity);
                    // #20261129-9: Remote teammate corpse-explosion replay should not shake other players' cameras.
                    // 协同分支的**表现**那一半（伤害与玩法已经在权威端发生）：
                    //   * 护盾：在本端放一份同样的物件（静态防御物，客户端不跑伤害结算）；
                    //   * 补射：在本端照同一串原生调用造一发，但**立刻改成纯表现**——不打玩家、
                    //     不打敌人、无伤害，只让它按同样的方向飞出去（各端看到的是同一道弹道）。
                    if ((flags & EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxFlagShield) != 0 && blast != null
                        && blast.ShieldForCrisisStoneSynergy != null)
                    {
                        UnityEngine.Object.Instantiate(blast.ShieldForCrisisStoneSynergy,
                            (Vector3)point, Quaternion.identity);
                        activeEffectsState.corpseBlastSynergyShieldsPresented++;
                    }
                    if ((flags & EtgMultiplayerPlugin.ActiveWorldValues.CorpseBlastFxFlagBullet) != 0 && blast != null
                        && host.AuthorityIsFinite(direction.x) && host.AuthorityIsFinite(direction.y)
                        && (direction.sqrMagnitude > 0.0001f))
                    {
                        if (PresentCorpseSynergyBullet(blast, point, direction))
                            activeEffectsState.corpseBlastSynergyBulletsPresented++;
                    }
                    activeEffectsState.corpseBlastFxPlayed++;
                }
                catch (Exception error)
                {
                    activeEffectsState.corpseBlastFxInvalid++;
                    host.AuthorityLogBoth("Corpse blast presentation failed: " + error.Message);
                }
            }
        }


        // The authoritative gameplay: the item's own data and the game's own call, on the host, once
        // per accepted use.  Returns the point the effect really used and reports through `applied`
        // whether any effect ran at all: a preflight that refuses (no destination room, no cell, no
        // prefab, no direction) has not applied anything, and neither has a family that threw.  The
        // caller must not announce an outcome for a profile that did not apply - a refusal is not an
        // "executed at the request point".
        internal static Vector2 ExecuteAuthoritativeActiveProfile(EtgMultiplayerPlugin host, int slot, int itemId, PlayerItem item, byte profile,
            Vector2 point, Vector2 origin, uint ordinal, byte requestFlags, Func<byte> roomEffect,
            ref byte detail, out bool applied)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            applied = true;
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileRevive)
            {
                applied = host.ActiveWorldRevive(origin, slot);
                return origin;
            }
            // R11（计划 14.1）：这一整段就是"权威端替 slot 跑了一次激活"。同步产生的原生伤害
            // （爆炸、打击、护盾/补射……）因此有**显式因果**：`BeforeEnemyDamage` 先看这里，
            // 再退回那条"最近 4 秒谁按过 Blank"的窗口启发式。try/finally 保证异常路径也复位，
            // 否则一次抛出的激活会把后面所有伤害都记到它头上。
            CombatHitScopeCore.EffectFrame previousEffect = host.ActiveWorldHitScope.CaptureEffect();
            host.ActiveWorldHitScope.BeginEffect(slot);
            host.ActiveWorldHitScope.DescribeEffect("profile=" + profile + " item=" + itemId + " ordinal=" + ordinal);
            try
            {
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileDrill)
                {
                    host.ActiveWorldStartDrill((PaydayDrillItem)item);
                    return point;
                }
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileStrike)
                {
                    TargetedAttackPlayerItem targeted = (TargetedAttackPlayerItem)item;
                    Exploder.Explode(point, targeted.strikeExplosionData, Vector2.zero);
                    activeEffectsState.activeItemStrikeAccepted++;
                    return point;
                }
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileGoopCircle)
                {
                    TargetedAttackPlayerItem targeted = (TargetedAttackPlayerItem)item;
                    DeadlyDeadlyGoopManager manager =
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(targeted.goopDefinition);
                    host.RunWithFriendlyGoopAuthor(delegate { manager.TimedAddGoopCircle(point, targeted.goopRadius, 1f); });
                    activeEffectsState.activeItemGoopCircleAccepted++;
                    return point;
                }
                // The validated input for profile 3 is a unit vector, not a position.
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileGoopLine)
                {
                    DirectionalAttackActiveItem directional = (DirectionalAttackActiveItem)item;
                    Vector2 direction = point;
                    Vector2 start = origin + direction * directional.startDistance;
                    Vector2 end = start + direction * directional.attackLength;
                    DeadlyDeadlyGoopManager lineManager =
                        DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(directional.goopDefinition);
                    host.RunWithFriendlyGoopAuthor(delegate { lineManager.TimedAddGoopLine(start, end, directional.barrageRadius, 1f); });
                    activeEffectsState.activeItemGoopLineAccepted++;
                    return start;
                }
                if (roomEffect != null)
                {
                    detail = roomEffect();
                    return point;
                }
            // Profile 5: the shield window.  The host does not run the owner's shield (that is the
            // owner's own native behaviour); what it needs is the window, so its own projectiles stop
            // at that body - measured on the previous candidate as a projectile that passed through the
            // shielded player and died on the floor instead.
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileShield)
            {
                ActiveShieldItem shield = (ActiveShieldItem)item;
                host.ActiveWorldShield(slot, ordinal, BraveTime.ScaledTimeSinceStartup + shield.MaxShieldTime);
                activeEffectsState.activeItemShieldAccepted++;
                host.AuthorityLogBoth("Authoritative shield window for " + itemId + " on slot " + slot + " until +"
                    + shield.MaxShieldTime + "s at " + origin);
                return point;
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCheeseWheel)
            {
                CheeseWheelItem cw = (CheeseWheelItem)item;
                float leaseSeconds = (cw.duration > 1f ? cw.duration : 1f) + EtgMultiplayerPlugin.ActiveWorldValues.CheeseWheelLeaseSlackSeconds;
                EtgMultiplayerPlugin.CheeseWheelLease lease;
                if (!activeEffectsState.cheeseWheelLeases.TryGetValue(slot, out lease) || lease.sessionEpoch != host.AuthoritySessionEpoch)
                {
                    lease = new EtgMultiplayerPlugin.CheeseWheelLease();
                    activeEffectsState.cheeseWheelLeases[slot] = lease;
                }
                lease.sessionEpoch = host.AuthoritySessionEpoch;
                lease.ordinal = ordinal;
                lease.expiresAt = Time.unscaledTime + leaseSeconds;
                FlushPendingCheeseEatsForSlot(host, slot, lease);
                return point;
            }
            // Profile 6: the heal's own "every player" rule, applied here to the host's own body (the
            // initiator is a client, so nothing has healed the host's player yet) and announced so that
            // every other process applies the same rule to its own body.  The amount is the item's own
            // field resolved in this process's database; the wire still carries no strength value.
            // Profile 7: the authority picked the destination in the preflight (this branch consumes
            // what it resolved), answers with the room's own base position and runs the item's world
            // half here - the escape's own room reset and the projectile clear are world effects, and a
            // client that runs them only changes its own world.
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileEscape)
            {
                RoomHandler from = activeEffectsState.pendingEscapeFrom;
                RoomHandler to = activeEffectsState.pendingEscapeTo;
                activeEffectsState.activeUseLedger.ClearEscape();
                byte destination = (byte)(host.AuthorityPendingTeleporterResult & EtgMultiplayerPlugin.AuthorityValues.TeleporterDestinationMask);
                if (destination == EtgMultiplayerPlugin.ActiveWorldValues.TeleporterEye)
                {
                    to = host.ActiveWorldCreateEye();
                }
                activeEffectsState.activeItemEscapeAccepted++;
                if (to == null) return origin;
                activeEffectsState.activeItemEscapeAuthorityRoom = new Vector2(to.area.basePosition.x, to.area.basePosition.y);
                activeEffectsState.activeItemEscapeDestination = "slot=" + slot + " from=" + from.area.basePosition
                    + " to=" + to.area.basePosition + " name=" + RoomName(to);
                host.AuthorityLogBoth("Authoritative escape for " + itemId + " on slot " + slot + ": "
                    + activeEffectsState.activeItemEscapeDestination);
                if (destination == EtgMultiplayerPlugin.AuthorityValues.TeleporterRoom)
                {
                    to.EnsureUpstreamLocksUnlocked();
                    if (to.IsSecretRoom && to.secretRoomManager != null && to.secretRoomManager.doorObjects.Count > 0)
                        to.secretRoomManager.doorObjects[0].BreakOpen();
                    host.StartCoroutine(HostEscapeWorldHalf(host, from, to, slot, ordinal, delegate {
                        host.StartCoroutine(host.ActiveWorldTelefrag((TeleporterPrototypeItem)item, to, slot, ordinal,
                            (requestFlags & EtgMultiplayerPlugin.ActiveWorldValues.TeleporterSynergy) != 0));
                    }));
                }
                return new Vector2(to.area.basePosition.x, to.area.basePosition.y);
            }
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileHeal)
            {
                HealPlayerItem heal = (HealPlayerItem)item;
                activeEffectsState.activeItemHealAccepted++;
                host.AuthorityLogBoth("Authoritative heal for " + itemId + " on slot " + slot + " +" + heal.healingAmount
                    + " (the item's own every-player rule)");
                ApplyHealOnThisProcess(host, heal, slot, ordinal);
                return point;
            }
            // Profile 8: the entity itself.  Created from the item's own prefab field at the authority's
            // own view of the initiator's body, with the game's own `Instantiate`, so the prefab's whole
            // native behaviour comes up on the authority: its controller runs, its AI engages, and its
            // own lifetime rules - the portable turret's timed undeploy and its room-clear hook - decide
            // when it ends.  Two substitutions are stated rather than faked: the item's toss (its
            // velocity comes from the owner's aim, which is not replicated) is replaced by placing the
            // entity at the body, and the entity's own `sourcePlayer` stays null for a remote owner
            // because the host has no PlayerController for a ghost - so the turret fights with its own
            // base numbers and no owner-only damage modifiers are invented from the host's own stats.
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileSummon)
            {
                SpawnObjectPlayerItem spawn = (SpawnObjectPlayerItem)item;
                GameObject prefab = activeEffectsState.pendingSummonPrefab;
                RoomHandler room = activeEffectsState.pendingSummonRoom;
                activeEffectsState.activeUseLedger.ClearSummon();
                if (prefab == null || room == null)
                {
                    host.AuthorityLogBoth("Authoritative summon for " + itemId + " on slot " + slot
                        + " has no prefab or room; not applied");
                    applied = false;
                    return origin;
                }
                Vector2 at = origin;
                GameObject entity = UnityEngine.Object.Instantiate(prefab, at, Quaternion.identity);
                AIActor actor = entity.GetComponent<AIActor>();
                if (actor == null) actor = entity.GetComponentInChildren<AIActor>(true);
                float lifetime = 0f;
                PortableTurretController turret = entity.GetComponentInChildren<PortableTurretController>(true);
                if (turret != null) lifetime = turret.maxDuration;
                EtgMultiplayerPlugin.SummonedEntity record = new EtgMultiplayerPlugin.SummonedEntity();
                record.entity = entity;
                record.slot = slot;
                record.itemId = itemId;
                record.ordinal = ordinal;
                record.guid = actor != null && !string.IsNullOrEmpty(actor.EnemyGuid) ? actor.EnemyGuid
                    : spawn.enemyGuidToSpawn;
                record.at = at;
                record.floor = host.ActiveWorldFloor;
                record.lifetime = lifetime;
                activeEffectsState.summonedEntities.Add(record);
                activeEffectsState.activeItemSummonAccepted++;
                activeEffectsState.activeItemSummonSlot = slot;
                activeEffectsState.activeItemSummonAt = at;
                activeEffectsState.activeItemSummonGuid = string.IsNullOrEmpty(record.guid) ? "none" : record.guid;
                activeEffectsState.activeItemSummonLifetime = lifetime;
                activeEffectsState.activeItemSummonFacts = "item=" + itemId + " name=" + spawn.name + " guid="
                    + activeEffectsState.activeItemSummonGuid + " prefab=" + prefab.name + " at=" + at + " room="
                    + RoomName(room) + " requireEnemies=" + spawn.RequireEnemiesInRoom + " toss="
                    + spawn.tossForce + " lifetime=" + lifetime;
                host.AuthorityLogBoth("Authoritative summon for " + itemId + " on slot " + slot + ": " + activeEffectsState.activeItemSummonFacts);
                return at;
            }
            // Profile 9: the room object itself, created on the authority at the cell the item's own
            // placement rule resolves there, and published through the environment contract that already
            // owns its flips and breaks.  No owner-only state is invented: the object is the item's own
            // prefab with the item's own setup calls, and everything that happens to it afterwards is
            // the existing contract's business.
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileRoomObject)
            {
                FoldingTableItem folding = (FoldingTableItem)item;
                Vector2? cell = activeEffectsState.pendingRoomObjectCell;
                activeEffectsState.activeUseLedger.ClearRoomObject();
                if (!cell.HasValue || folding.TableToSpawn == null)
                {
                    host.AuthorityLogBoth("Authoritative room object for " + itemId + " on slot " + slot
                        + " has no cell or prefab; not applied");
                    applied = false;
                    return origin;
                }
                FlippableCover cover = host.ActiveWorldSpawnTable(cell.Value, folding);
                if (cover == null)
                {
                    activeEffectsState.activeUseLedger.RecordRoomObjectRefusal();
                    host.AuthorityLogBoth("Authoritative room object for " + itemId + " on slot " + slot
                        + " could not be created at " + cell.Value);
                    applied = false;
                    return origin;
                }
                activeEffectsState.activeItemRoomObjectAccepted++;
                activeEffectsState.activeItemRoomObjectSlot = slot;
                activeEffectsState.activeItemRoomObjectAt = cover.transform.position;
                activeEffectsState.activeItemRoomObjectFacts = "item=" + itemId + " name=" + folding.name + " prefab="
                    + folding.TableToSpawn.name + " cell=" + cell.Value + " at=" + cover.transform.position
                    + " envId=" + EtgMultiplayerPlugin.ActiveWorldTableId(cover) + " kind=" + EtgMultiplayerPlugin.ActiveWorldValues.EnvironmentTableSpawn;
                host.AuthorityLogBoth("Authoritative room object for " + itemId + " on slot " + slot + ": "
                    + activeEffectsState.activeItemRoomObjectFacts);
                return cover.transform.position;
            }
            // Profile 10: the escape rope.  The destination and the rule that produced it come from the
            // preflight (the item's own shop walk, and the native fallback the item's own null target
            // would have reached); the world half - the reset of the room the escape leaves - runs here,
            // on the authority, and the answer carries the room's own base position for the initiator's
            // body, exactly as the teleport profile's answer does.
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileEscapeRope)
            {
                RoomHandler from = activeEffectsState.pendingRopeFrom;
                RoomHandler to = activeEffectsState.pendingRopeTo;
                activeEffectsState.activeUseLedger.ClearRopeRoute();
                if (from == null || to == null)
                {
                    host.AuthorityLogBoth("Authoritative escape rope for " + itemId + " on slot " + slot
                        + " has no destination room; not applied");
                    applied = false;
                    return origin;
                }
                activeEffectsState.activeItemRopeAccepted++;
                activeEffectsState.activeItemRopeAuthorityRoom = new Vector2(to.area.basePosition.x, to.area.basePosition.y);
                activeEffectsState.activeItemRopeDestination = "slot=" + slot + " from=" + from.area.basePosition
                    + " to=" + to.area.basePosition + " name=" + RoomName(to) + " rule=" + activeEffectsState.activeItemRopeRule;
                host.AuthorityLogBoth("Authoritative escape rope for " + itemId + " on slot " + slot + ": "
                    + activeEffectsState.activeItemRopeDestination);
                host.StartCoroutine(HostRopeWorldHalf(host, from, to, slot, ordinal));
                return activeEffectsState.activeItemRopeAuthorityRoom;
            }
            // Profile 11: the corpse blast.  The authority runs the item's own rule over **its own**
            // registry - every corpse of the initiator's room explodes with the item's own
            // `CorpseExplosionData` and is destroyed - so the world has one decision and one set of
            // corpses.  The clients' copies disappear through the existing removal broadcast
            // (MsgCorpseRemove, the tombstone resend of §11.69) instead of each client eating its own.
            // The item's own two synergy branches (`CorpseExplodeActiveItem.cs:62,71`) run here too,
            // but their predicate is a fact of the *initiator's* inventory and arrives as
            // `requestFlags` (see `ActiveItemRequestFlagsOffset`).
            if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCorpseBlast)
            {
                CorpseExplodeActiveItem blast = (CorpseExplodeActiveItem)item;
                int exploded = ExplodeCorpsesInRoom(host, blast, origin, slot, requestFlags);
                if (exploded == 0)
                {
                    applied = false;
                    return origin;
                }
                SendCorpseBlastFx(host, itemId);
                activeEffectsState.activeItemCorpseBlastAccepted++;
                host.AuthorityLogBoth("Authoritative corpse blast for " + itemId + " on slot " + slot + " at " + origin
                    + " exploded=" + exploded + " synergyFlags=" + requestFlags);
                return origin;
            }
            // Unreachable through the accept path (the profile is checked against the item's own
            // capabilities first), and deliberately not a silent fall-through: a profile with no
            // authoritative implementation must not accidentally do one of the implemented ones.
            activeEffectsState.activeUseLedger.RecordInvalidUse();
            host.AuthorityLogBoth("Authoritative active profile " + profile + " for " + itemId + " on slot " + slot
                + " has no implementation");
            applied = false;
            return origin;
            }
            catch (Exception error)
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                // An exception after removal or FX is not an empty registry.
                if (profile == EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCorpseBlast) throw;
                host.AuthorityLogBoth("Authoritative active profile " + profile + " for " + itemId + " on slot " + slot
                    + " failed: " + error.Message);
                applied = false;
                return point;
            }
            finally
            {
                host.ActiveWorldHitScope.RestoreEffect(previousEffect);
            }
        }

        internal static string RoomName(RoomHandler room)
        {
            if (room == null || room.area == null) return "none";
            return room.area.PrototypeRoomName != null ? room.area.PrototypeRoomName : "unnamed";
        }

        internal static IEnumerator HostEscapeWorldHalf(EtgMultiplayerPlugin host, RoomHandler from, RoomHandler to, int slot, uint ordinal,
            Action onArrived = null)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            EtgMultiplayerPlugin.Peer owner;
            if (!ActiveItemAuthorityFlow.TryPeerBySlot(host, slot, out owner)) yield break;
            Guid incarnation = owner.incarnationId;
            int generation = activeEffectsState.activeItemAnswerGeneration;
            // Admission created the table before starting the effect. Bind to that
            // exact ledger, not a future reuse of the same slot and ordinal.
            Dictionary<uint, EtgMultiplayerPlugin.ActiveItemAnswer> admitted;
            if (!activeEffectsState.activeItemAnswers.TryGetValue(incarnation, out admitted)) yield break;
            EtgMultiplayerPlugin.ActiveItemAnswer pending = null;
            // The answer is recorded just after the effect starts. Its pending bit pins it
            // until both independent proofs arrive, even during a pause or lost receipt.
            yield return null;
            bool arrived = false;
            while (true)
            {
                Dictionary<uint, EtgMultiplayerPlugin.ActiveItemAnswer> answers;
                EtgMultiplayerPlugin.ActiveItemAnswer answer;
                if (generation != activeEffectsState.activeItemAnswerGeneration
                    || !activeEffectsState.activeItemAnswers.TryGetValue(incarnation, out answers)
                    || !ReferenceEquals(answers, admitted)
                    || !answers.TryGetValue(ordinal, out answer) || !answer.escapeWorldPending
                    || (pending != null && !ReferenceEquals(answer, pending)))
                    yield break;
                pending = answer;
                if (ActiveItemAuthorityFlow.TryPeerBySlot(host, slot, out owner))
                {
                    if (owner.incarnationId != incarnation) yield break;
                    Vector2 at;
                    // A temporarily unavailable world is not cancellation. Keep
                    // the observed arrival even if the owner has since walked on.
                    var manager = GameManager.Instance;
                    if (manager == null || manager.Dungeon == null || manager.Dungeon.data == null)
                    {
                        yield return null;
                        continue;
                    }
                    if (!arrived && host.AuthorityTryCoopPosition(slot, out at) && at != Vector2.zero)
                        arrived = manager.Dungeon.data.GetAbsoluteRoomFromPosition(at.ToIntVector2()) == to;
                    if (arrived && answer.ownerAcked)
                    {
                        // Claim once before any callback can re-enter.
                        answer.escapeWorldPending = false;
                        break;
                    }
                }
                yield return null;
            }
            if (onArrived != null) onArrived();
            bool reset = from != null
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (reset)
            {
                try { EtgMultiplayerPlugin.EscapeWorldReset(from, PlayerController.EscapeSealedRoomStyle.TELEPORTER); }
                catch (Exception error)
                {
                    host.AuthorityLogBoth("Escape room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            int cleared = 0;
            ReadOnlyCollection<Projectile> live = EtgMultiplayerPlugin.EscapeWorldProjectiles(from,
                PlayerController.EscapeSealedRoomStyle.TELEPORTER);
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Projectile projectile = live[i];
                if (projectile == null) continue;
                try { projectile.DieInAir(); cleared++; }
                catch (Exception) { }
            }
            activeEffectsState.activeItemEscapeWorldHalves++;
            activeEffectsState.activeItemEscapeProjectilesCleared += cleared;
            host.AuthorityLogBoth("Authoritative escape world half for slot " + slot + " ordinal " + ordinal + ": cleared "
                + cleared + " projectile(s), eligible=" + reset + " left=" + RoomName(from)
                + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body an escape moves (the item's own rule), so the
        // receiving end resolves the authority's destination room in its own dungeon and uses the same
        // native teleport the item's own code uses.
        internal static bool ApplyEscapeOnThisProcess(EtgMultiplayerPlugin host, TeleporterPrototypeItem item, Vector2 destinationBase, int initiatorSlot,
            uint ordinal, byte result)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeEffectsState.activeItemEscapeAppliedKeys.Contains(key)) return true;
            if (!host.AuthorityIsClient || host.ActiveWorldLocalSlot != initiatorSlot) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            // Not-ready means exactly that: nothing was applied, so this call proves nothing and the
            // key stays absent - the authority's re-send tries again once the world exists.
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            byte destination = (byte)(result & EtgMultiplayerPlugin.AuthorityValues.TeleporterDestinationMask);
            EtgMultiplayerPlugin.TeleporterUse use;
            if (destination != EtgMultiplayerPlugin.AuthorityValues.TeleporterRoom && destination != EtgMultiplayerPlugin.ActiveWorldValues.TeleporterEye)
            {
                if (destination != EtgMultiplayerPlugin.ActiveWorldValues.TeleporterNone) host.ActiveWorldTeleporterEffect(item, local);
                if (host.ActiveWorldTeleporters.TryGetValue(ordinal, out use) && (result & EtgMultiplayerPlugin.ActiveWorldValues.TeleporterHalfCooldown) != 0 && use.Item != null)
                    use.Item.DidDamage(local, use.DamageCooldown * 0.5f);
                activeEffectsState.activeItemEscapeAppliedKeys.Add(key);
                if (activeEffectsState.activeItemEscapeAppliedKeys.Count > EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemHealKeyCapacity)
                    activeEffectsState.activeItemEscapeAppliedKeys.RemoveAt(0);
                host.ActiveWorldTeleporters.Remove(ordinal);
                return true;
            }
            IntVector2 wanted = new IntVector2(Mathf.RoundToInt(destinationBase.x),
                Mathf.RoundToInt(destinationBase.y));
            RoomHandler room = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i] == null || rooms[i].area == null) continue;
                if (rooms[i].area.basePosition.x == wanted.x && rooms[i].area.basePosition.y == wanted.y)
                {
                    room = rooms[i];
                    break;
                }
            }
            if (room == null)
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                host.AuthorityLogBoth("Escape destination " + wanted + " from the authority is not a room in this dungeon");
                return false;
            }
            if (destination == EtgMultiplayerPlugin.ActiveWorldValues.TeleporterEye)
            {
                host.ActiveWorldTeleporterEffect(item, local);
                AkSoundEngine.PostEvent("Play_OBJ_teleport_depart_01", local.gameObject);
                GameStatsManager.Instance.SetFlag(GungeonFlags.ITEMSPECIFIC_YELLOW_CHAMBER, true);
                host.StartCoroutine(host.ActiveWorldEnterEye(local, room));
            }
            else
            {
                if (!host.ActiveWorldTeleporters.TryGetValue(ordinal, out use))
                {
                    use = new EtgMultiplayerPlugin.TeleporterUse();
                    host.ActiveWorldTeleporters.Add(ordinal, use);
                }
                use.Player = local;
                host.ActiveWorldApplyingTeleporter = use;
                try { local.EscapeRoom(PlayerController.EscapeSealedRoomStyle.TELEPORTER, true, room); }
                finally { host.ActiveWorldApplyingTeleporter = null; }
                if (room.IsSecretRoom && room.secretRoomManager != null && room.secretRoomManager.doorObjects.Count > 0)
                    room.secretRoomManager.doorObjects[0].BreakOpen();
            }
            if (host.ActiveWorldTeleporters.TryGetValue(ordinal, out use))
            {
                if ((result & EtgMultiplayerPlugin.ActiveWorldValues.TeleporterHalfCooldown) != 0 && use.Item != null)
                    use.Item.DidDamage(local, use.DamageCooldown * 0.5f);
                if (destination != EtgMultiplayerPlugin.AuthorityValues.TeleporterRoom) host.ActiveWorldTeleporters.Remove(ordinal);
            }
            activeEffectsState.activeItemEscapeAppliedKeys.Add(key);
            if (activeEffectsState.activeItemEscapeAppliedKeys.Count > EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemHealKeyCapacity)
                activeEffectsState.activeItemEscapeAppliedKeys.RemoveAt(0);
            activeEffectsState.activeItemEscapeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeEffectsState.activeItemEscapeApplied++;
            host.AuthorityLogBoth("Authoritative escape applied to this process's own body: " + RoomName(room) + " at "
                + destinationBase);
            return true;
        }

        // The escape rope's own refusals, in the item's own order (`CanBeUsed` first, then `DoEffect`),
        // evaluated against the room the initiator's replicated body is in: a room that completely
        // prevents leaving, the rat floor, a hellgeon boss room, and the wild-west entrance - whose
        // branch the item's own `DoEffect` takes *without* escaping, so the profile refuses it rather
        // than teleporting a body the item's own rule never moved.  Null means the item's own rule
        // proceeds.
        internal static string RopeRefusalReason(RoomHandler from)
        {
            if (from == null) return null;
            if (from.CompletelyPreventLeaving) return "the room completely prevents leaving";
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon != null && dungeon.tileIndices != null)
            {
                if (dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.RATGEON)
                    return "the item's own rule refuses the rat floor";
                if (dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.HELLGEON
                    && from.area != null
                    && from.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
                    return "the item's own rule refuses a hellgeon boss room";
            }
            if (from.IsWildWestEntrance)
                return "the item's own rule does not escape from a wild-west entrance";
            return null;
        }

        // The item's own destination rule, resolved on the authority's floor: the first shop room under
        // the floor entrance's grandparent when the floor has one, and otherwise the fallback the native
        // code reaches with a null target - `PlayerController.GetPreviousRoom`, invoked here because it
        // is the game's own private method and the walk belongs to the game - with
        // `Dungeon.data.Entrance` as that method's own last resort.  Which rule answered is kept in
        // `activeItemRopeRule` for the record.
        internal static RoomHandler ResolveRopeDestination(EtgMultiplayerPlugin host, GameManager gm, RoomHandler from)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || from == null) return null;
            DungeonData data = gm.Dungeon.data;
            Transform root = data.Entrance != null && data.Entrance.hierarchyParent != null
                ? data.Entrance.hierarchyParent.parent : null;
            if (root != null)
            {
                BaseShopController[] shops = root.GetComponentsInChildren<BaseShopController>(true);
                if (shops != null && shops.Length > 0 && shops[0] != null)
                {
                    RoomHandler shop = data.GetAbsoluteRoomFromPosition(shops[0].transform.position.IntXY());
                    if (shop != null)
                    {
                        activeEffectsState.activeUseLedger.ChooseRopeRule("shop");
                        return shop;
                    }
                }
            }
            MethodInfo previous = AccessTools.Method(typeof(PlayerController), "GetPreviousRoom");
            PlayerController local = gm.PrimaryPlayer;
            if (previous != null && local != null)
            {
                try
                {
                    RoomHandler room = previous.Invoke(local, new object[] { from }) as RoomHandler;
                    if (room != null)
                    {
                        activeEffectsState.activeUseLedger.ChooseRopeRule("previous");
                        return room;
                    }
                }
                catch (Exception error)
                {
                    host.AuthorityLogBoth("Escape-rope previous-room resolution failed: " + error.Message);
                }
            }
            activeEffectsState.activeUseLedger.ChooseRopeRule("entrance");
            return data.Entrance;
        }

        internal static IEnumerator HostRopeWorldHalf(EtgMultiplayerPlugin host, RoomHandler from, RoomHandler to, int slot, uint ordinal)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            // Snapshot values now, before the first MoveNext. A connection can
            // be rebound in place, and remotePlayers owns a separate pose record.
            EtgMultiplayerPlugin.Peer owner;
            bool found = ActiveItemAuthorityFlow.TryPeerBySlot(host, slot, out owner);
            return AwaitRopeArrival(host, from, to, slot, ordinal, activeEffectsState.activeItemAnswerGeneration, host.AuthoritySessionEpoch,
                found ? owner.incarnationId : Guid.Empty, found ? owner.originBinding : 0u);
        }

        internal static bool RopeOwnerCurrent(EtgMultiplayerPlugin host, int slot, Guid incarnation, uint binding)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            EtgMultiplayerPlugin.Peer owner, pose;
            Guid admitted;
            return incarnation != Guid.Empty && binding != 0u
                && activeEffectsState.activeItemAnswerIncarnation.TryGetValue(slot, out admitted) && admitted == incarnation
                && ActiveItemAuthorityFlow.TryPeerBySlot(host, slot, out owner) && owner.incarnationId == incarnation
                && owner.originBinding == binding
                && host.ActiveWorldTryPose(slot, out pose) && pose != null && pose.originBinding == binding
                && host.ActiveWorldIdentityAdmitted(slot, binding, pose);
        }

        internal static IEnumerator AwaitRopeArrival(EtgMultiplayerPlugin host, RoomHandler from, RoomHandler to, int slot, uint ordinal,
            int generation, uint epoch, Guid incarnation, uint binding)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            float deadline = Time.unscaledTime + 6f;
            bool arrived = false;
            while (Time.unscaledTime < deadline)
            {
                GameManager manager = GameManager.Instance;
                if (!host.AuthoritySessionStarted || generation != activeEffectsState.activeItemAnswerGeneration || epoch != host.AuthoritySessionEpoch
                    || manager == null || manager.Dungeon == null || manager.Dungeon.data == null
                    || !RopeOwnerCurrent(host, slot, incarnation, binding)) yield break;
                Vector2 at;
                if (host.AuthorityTryCoopPosition(slot, out at) && at != Vector2.zero)
                {
                    RoomHandler now = GameManager.Instance.Dungeon.data
                        .GetAbsoluteRoomFromPosition(at.ToIntVector2());
                    if (now == to) { arrived = true; break; }
                }
                yield return null;
            }
            if (!arrived) yield break;
            GameManager landedManager = GameManager.Instance;
            arrived = host.AuthoritySessionStarted && generation == activeEffectsState.activeItemAnswerGeneration && epoch == host.AuthoritySessionEpoch
                && landedManager != null && landedManager.Dungeon != null && landedManager.Dungeon.data != null;
            if (!arrived || !RopeOwnerCurrent(host, slot, incarnation, binding)) yield break;
            bool eligible = from != null
                && from != GameManager.Instance.Dungeon.data.Entrance
                && (from.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) || !from.EverHadEnemies);
            if (eligible)
            {
                try { EtgMultiplayerPlugin.EscapeWorldReset(from, PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN); }
                catch (Exception error)
                {
                    host.AuthorityLogBoth("Escape-rope room reset for " + RoomName(from) + " failed: " + error.Message);
                }
            }
            // Reset may run game callbacks that retire the original seat.
            if (!RopeOwnerCurrent(host, slot, incarnation, binding)) yield break;
            ReadOnlyCollection<Projectile> live = EtgMultiplayerPlugin.EscapeWorldProjectiles(from,
                PlayerController.EscapeSealedRoomStyle.ESCAPE_SPIN);
            for (int index = live.Count - 1; index >= 0; index--)
                if (live[index] != null) live[index].DieInAir();
            activeEffectsState.activeItemRopeWorldHalves++;
            host.AuthorityLogBoth("Authoritative escape-rope world half for slot " + slot + " ordinal " + ordinal
                + ": eligible=" + eligible + " left=" + RoomName(from) + " arrived=" + RoomName(to));
        }

        // The initiator's own body is the only body this item moves (the item's own rule), so this
        // process resolves the authority's destination room in its own dungeon and places its own body
        // where the item's own code places it: the target room's centred visible clear spot
        // (`HandleResetAndRespawn_CR`'s own placement call).  The world half stays the authority's.
        internal static bool ApplyEscapeRopeOnThisProcess(EtgMultiplayerPlugin host, Vector2 destinationBase, int initiatorSlot, uint ordinal)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            ulong key = ActiveItemHealKey(initiatorSlot, ordinal);
            if (activeEffectsState.activeItemRopeAppliedKeys.Contains(key)) return true;
            if (!host.AuthorityIsClient || host.ActiveWorldLocalSlot != initiatorSlot) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 wanted = new IntVector2(Mathf.RoundToInt(destinationBase.x),
                Mathf.RoundToInt(destinationBase.y));
            RoomHandler room = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (rooms[i] == null || rooms[i].area == null) continue;
                if (rooms[i].area.basePosition.x == wanted.x && rooms[i].area.basePosition.y == wanted.y)
                {
                    room = rooms[i];
                    break;
                }
            }
            if (room == null)
            {
                activeEffectsState.activeUseLedger.RecordInvalidUse();
                host.AuthorityLogBoth("Escape-rope destination " + wanted + " from the authority is not a room in this"
                    + " dungeon");
                return false;
            }
            PlayerController local = gm.PrimaryPlayer;
            if (local == null || local.healthHaver == null || !local.healthHaver.IsAlive) return false;
            Vector2 target = room.GetCenteredVisibleClearSpot(3, 3).ToCenterVector2();
            local.TeleportToPoint(target, true);
            activeEffectsState.activeItemRopeAppliedKeys.Add(key);
            if (activeEffectsState.activeItemRopeAppliedKeys.Count > EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemHealKeyCapacity)
                activeEffectsState.activeItemRopeAppliedKeys.RemoveAt(0);
            activeEffectsState.activeItemRopeAppliedRoom = new Vector2(room.area.basePosition.x, room.area.basePosition.y);
            activeEffectsState.activeItemRopeApplied++;
            host.AuthorityLogBoth("Authoritative escape rope applied to this process's own body: " + RoomName(room)
                + " at " + target);
            return true;
        }

        // Profile 8's bookkeeping, recomputed every tick from the real ledger: an entity whose
        // GameObject is gone (its own controller destroyed it - the timed undeploy or the room-clear
        // hook) is dropped and counted, and an entity that belonged to a floor the session has left is
        // dropped separately, because those are different events.
        internal static void TickSummonedEntities(EtgMultiplayerPlugin host)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            activeEffectsState.activeUseLedger.BeginSummonCount();
            if (!host.AuthorityHosting || activeEffectsState.summonedEntities.Count == 0) return;
            for (int i = activeEffectsState.summonedEntities.Count - 1; i >= 0; i--)
            {
                EtgMultiplayerPlugin.SummonedEntity record = activeEffectsState.summonedEntities[i];
                if (record.entity != null && record.floor == host.ActiveWorldFloor)
                {
                    activeEffectsState.activeUseLedger.CountLiveSummon();
                    continue;
                }
                activeEffectsState.summonedEntities.RemoveAt(i);
                if (record.floor != host.ActiveWorldFloor)
                {
                    activeEffectsState.activeItemSummonFloorDrops++;
                    host.AuthorityLogBoth("Summoned entity " + record.guid + " (item " + record.itemId + " on slot "
                        + record.slot + ") dropped with floor " + record.floor);
                }
                else
                {
                    activeEffectsState.activeItemSummonGone++;
                    host.AuthorityLogBoth("Summoned entity " + record.guid + " (item " + record.itemId + " on slot "
                        + record.slot + ", ordinal " + record.ordinal + ") is gone after "
                        + record.lifetime + "s of its own lifetime at " + record.at);
                }
            }
        }

        // The authoritative half of profile 5: while a slot's shield window is open, the host's own
        // projectiles stop at that player's replicated body.  Without it the bullet passes through a
        // body the host has no collider for and dies on the floor behind it, which is what the previous
        // candidate measured.
        internal static void TickActiveItemShieldBlock(EtgMultiplayerPlugin host)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            float now = BraveTime.ScaledTimeSinceStartup;
            activeEffectsState.activeItemShieldRemainingForTest = 0f;
            if (!host.AuthorityHosting || activeEffectsState.activeItemShieldUntil.Count == 0) return;
            foreach (KeyValuePair<int, EtgMultiplayerPlugin.ActiveItemShieldWindow> pair in activeEffectsState.activeItemShieldUntil)
            {
                float remaining = pair.Value.until - now;
                if (remaining <= 0f) continue;
                if (remaining > activeEffectsState.activeItemShieldRemainingForTest) activeEffectsState.activeItemShieldRemainingForTest = remaining;
                Vector2 origin;
                if (!host.AuthorityTryCoopPosition(pair.Key, out origin)) continue;
                activeEffectsState.activeItemShieldRemovals.Clear();
                foreach (KeyValuePair<uint, EtgMultiplayerPlugin.NetworkProjectile> entry in host.ActiveWorldProjectiles)
                {
                    EtgMultiplayerPlugin.NetworkProjectile state = entry.Value;
                    if (state == null || state.projectile == null) continue;
                    // Match HandleProjectileContact: reflections now hit enemies, not players.
                    if (!state.projectile.collidesWithPlayer && state.projectile.collidesWithEnemies) continue;
                    Vector2 at = state.projectile.transform.position;
                    if (((at - origin).sqrMagnitude) > EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemShieldBlockRadius * EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemShieldBlockRadius)
                        continue;
                    activeEffectsState.activeItemShieldRemovals.Add(entry.Key);
                }
                for (int i = 0; i < activeEffectsState.activeItemShieldRemovals.Count; i++)
                {
                    uint id = activeEffectsState.activeItemShieldRemovals[i];
                    EtgMultiplayerPlugin.NetworkProjectile state;
                    if (!host.ActiveWorldProjectiles.TryGetValue(id, out state) || state == null || state.projectile == null) continue;
                    // Retiring a previous projectile can run native callbacks.
                    if (!state.projectile.collidesWithPlayer && state.projectile.collidesWithEnemies) continue;
                    host.ActiveWorldRetireProjectile(id);
                    activeEffectsState.activeItemShieldBlocked++;
                }
            }
        }

        internal static void ClearCheeseWheelLeaseState(EtgMultiplayerActiveEffectsState activeEffectsState)
        {
            activeEffectsState.cheeseWheelLeases.Clear();
            activeEffectsState.pendingCheeseEatsBySlot.Clear();
            activeEffectsState.cheeseConsumedEnemies.Clear();
            activeEffectsState.activeItemLocalCheeses.Clear();
            activeEffectsState.activeUseLedger.ResetCheeseAudio();
        }

        internal static void RetireCheeseWheelSlot(EtgMultiplayerActiveEffectsState activeEffectsState, int slot)
        {
            activeEffectsState.cheeseWheelLeases.Remove(slot);
            activeEffectsState.pendingCheeseEatsBySlot.Remove(slot);
        }

        internal static bool HandleActiveItemCheeseEndRequest(EtgMultiplayerPlugin host, int slot, PeerHandle source, PlayerItem item, uint ordinal,
            byte profile, byte flags, Vector2 point)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (profile != EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCheeseWheel || flags != EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemRequestFlagsCheeseEnded) return false;
            if (!IsManagedActiveProfile(item, profile)) { activeEffectsState.activeUseLedger.RecordInvalidUse(); return true; }
            EtgMultiplayerPlugin.CheeseWheelLease lease;
            if (!activeEffectsState.cheeseWheelLeases.TryGetValue(slot, out lease) || lease.sessionEpoch != host.AuthoritySessionEpoch)
            {
                lease = new EtgMultiplayerPlugin.CheeseWheelLease { sessionEpoch = host.AuthoritySessionEpoch };
                activeEffectsState.cheeseWheelLeases[slot] = lease;
            }
            lease.endedThrough = Math.Max(lease.endedThrough, ordinal);
            if (lease.ordinal <= lease.endedThrough) lease.expiresAt = 0f;
            byte[] answer = host.AuthorityBuildActiveItemUsedPacket(slot, item.PickupObjectId, ordinal, profile, point,
                EtgMultiplayerPlugin.AuthorityValues.ActiveItemResultExecuted, EtgMultiplayerPlugin.AuthorityValues.ActiveItemReasonNone);
            if (answer == null) return true;
            answer[EtgMultiplayerPlugin.AuthorityValues.ActiveItemRequestFlagsOffset] = EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemRequestFlagsCheeseEnded;
            host.ActiveWorldSend(answer, source);
            return true;
        }

        internal static bool HandleActiveItemCheeseEndResult(EtgMultiplayerPlugin host, byte[] packet, int itemId, uint ordinal, byte profile)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (profile != EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCheeseWheel
                || packet[EtgMultiplayerPlugin.AuthorityValues.ActiveItemRequestFlagsOffset] != EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemRequestFlagsCheeseEnded) return false;
            if (!host.AuthorityIsClient || packet[25] != host.ActiveWorldLocalSlot || packet[5] != EtgMultiplayerPlugin.AuthorityValues.ActiveItemResultExecuted) return true;
            for (int i = activeEffectsState.activeItemPending.Count - 1; i >= 0; i--)
            {
                EtgMultiplayerPlugin.PendingActiveItemRequest pending = activeEffectsState.activeItemPending[i];
                if (pending.itemId == itemId && pending.ordinal == ordinal && pending.profile == profile
                    && pending.flags == EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemRequestFlagsCheeseEnded)
                    activeEffectsState.activeItemPending.RemoveAt(i);
            }
            return true;
        }

        internal static void SendCheeseWheelLeaseEnd(EtgMultiplayerPlugin host, CheeseWheelItem item)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (item == null) return;
            uint ordinal;
            if (!activeEffectsState.activeItemLocalCheeses.TryGetValue(item, out ordinal)) return;
            activeEffectsState.activeItemLocalCheeses.Remove(item);
            if (!host.AuthorityIsClient || !host.AuthoritySessionStarted || ordinal <= activeEffectsState.activeItemRestoredOrdinal
                || ordinal > activeEffectsState.activeItemUseOrdinal) return;
            EtgMultiplayerPlugin.PendingActiveItemRequest pending = new EtgMultiplayerPlugin.PendingActiveItemRequest();
            pending.itemId = item.PickupObjectId;
            pending.ordinal = ordinal;
            pending.profile = EtgMultiplayerPlugin.AuthorityValues.ActiveProfileCheeseWheel;
            pending.flags = EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemRequestFlagsCheeseEnded;
            pending.deadline = Time.unscaledTime + EtgMultiplayerPlugin.ActiveWorldValues.ActiveItemGiveUpSeconds;
            activeEffectsState.activeItemPending.Add(pending);
            host.ActiveWorldSendRequest(pending);
        }

        internal static bool HasActiveHostCheeseLease(EtgMultiplayerPlugin host, int slot)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            EtgMultiplayerPlugin.CheeseWheelLease lease;
            return activeEffectsState.cheeseWheelLeases.TryGetValue(slot, out lease)
                && lease != null
                && lease.sessionEpoch == host.AuthoritySessionEpoch && lease.ordinal > lease.endedThrough
                && Time.unscaledTime <= lease.expiresAt;
        }

        internal static void UpdateHostEnvironmentLedger(EtgMultiplayerPlugin host, int slot, uint txn, byte status)
        {
            EtgMultiplayerPlugin.Peer peer;
            if (ActiveItemAuthorityFlow.TryPeerBySlot(host, slot, out peer) && peer != null && peer.environmentLedger != null)
            {
                peer.environmentLedger.Update(txn, status);
            }
        }

        internal static bool TryEnqueuePendingCheeseEat(EtgMultiplayerPlugin host, int slot, int enemyId, uint txn, PeerHandle source)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            List<EtgMultiplayerPlugin.PendingCheeseEatRequest> list;
            if (!activeEffectsState.pendingCheeseEatsBySlot.TryGetValue(slot, out list))
            {
                list = new List<EtgMultiplayerPlugin.PendingCheeseEatRequest>();
                activeEffectsState.pendingCheeseEatsBySlot[slot] = list;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].txn == txn || list[i].enemyId == enemyId)
                {
                    if (host.ActiveWorldResolvingTrap != null && host.ActiveWorldResolvingTrap.txn == txn)
                        host.ActiveWorldResolvingTrap.trapDeferredToExternalQueue = true;
                    return true;
                }
            }
            if (list.Count >= EtgMultiplayerPlugin.ActiveWorldValues.PendingCheeseEatSlotCapacity) return false;
            list.Add(new EtgMultiplayerPlugin.PendingCheeseEatRequest {
                enemyId = enemyId,
                txn = txn,
                source = source,
                expiresAt = Time.unscaledTime + EtgMultiplayerPlugin.ActiveWorldValues.PendingCheeseEatGraceSeconds,
                epoch = host.AuthoritySessionEpoch
            });
            if (host.ActiveWorldResolvingTrap != null && host.ActiveWorldResolvingTrap.txn == txn)
                host.ActiveWorldResolvingTrap.trapDeferredToExternalQueue = true;
            return true;
        }

        internal static void FlushPendingCheeseEatsForSlot(EtgMultiplayerPlugin host, int slot, EtgMultiplayerPlugin.CheeseWheelLease lease)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            List<EtgMultiplayerPlugin.PendingCheeseEatRequest> list;
            if (!activeEffectsState.pendingCheeseEatsBySlot.TryGetValue(slot, out list)) return;
            activeEffectsState.pendingCheeseEatsBySlot.Remove(slot);
            if (list == null || list.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < list.Count; i++)
            {
                EtgMultiplayerPlugin.PendingCheeseEatRequest req = list[i];
                if (req.epoch == host.AuthoritySessionEpoch && now <= req.expiresAt && lease != null && now <= lease.expiresAt)
                {
                    host.ActiveWorldEat(req.enemyId, slot, req.txn, req.source, false);
                }
                else
                {
                    host.ActiveWorldAck(req.source, EtgMultiplayerPlugin.ActiveWorldValues.EnvironmentAckUnknown, req.txn, req.enemyId, 0f);
                    UpdateHostEnvironmentLedger(host, slot, req.txn, EtgMultiplayerPlugin.ActiveWorldValues.EnvironmentAckUnknown);
                }
            }
        }

        internal static void TickPendingCheeseEats(EtgMultiplayerPlugin host)
        {
            EtgMultiplayerActiveEffectsState activeEffectsState = host.AuthorityState;
            if (!host.AuthorityHosting || activeEffectsState.pendingCheeseEatsBySlot.Count == 0) return;
            activeEffectsState.cheeseEatSlotScratch.Clear();
            foreach (int slot in activeEffectsState.pendingCheeseEatsBySlot.Keys) activeEffectsState.cheeseEatSlotScratch.Add(slot);
            float now = Time.unscaledTime;
            for (int s = 0; s < activeEffectsState.cheeseEatSlotScratch.Count; s++)
            {
                int slot = activeEffectsState.cheeseEatSlotScratch[s];
                List<EtgMultiplayerPlugin.PendingCheeseEatRequest> list;
                if (!activeEffectsState.pendingCheeseEatsBySlot.TryGetValue(slot, out list) || list == null) continue;
                bool hasLease = HasActiveHostCheeseLease(host, slot);
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    EtgMultiplayerPlugin.PendingCheeseEatRequest req = list[i];
                    if (req.epoch != host.AuthoritySessionEpoch || now > req.expiresAt)
                    {
                        list.RemoveAt(i);
                        host.ActiveWorldAck(req.source, EtgMultiplayerPlugin.ActiveWorldValues.EnvironmentAckUnknown, req.txn, req.enemyId, 0f);
                        UpdateHostEnvironmentLedger(host, slot, req.txn, EtgMultiplayerPlugin.ActiveWorldValues.EnvironmentAckUnknown);
                    }
                    else if (hasLease)
                    {
                        list.RemoveAt(i);
                        host.ActiveWorldEat(req.enemyId, slot, req.txn, req.source, false);
                    }
                }
                if (list.Count == 0) activeEffectsState.pendingCheeseEatsBySlot.Remove(slot);
            }
        }
    }
}
