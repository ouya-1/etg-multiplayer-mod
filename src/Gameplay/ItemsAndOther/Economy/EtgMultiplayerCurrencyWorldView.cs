using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoinViewPort;
using AnnouncedCoin = EtgMultiplayer.EtgMultiplayerPlugin.AnnouncedCoin;
using CoinFlight = EtgMultiplayer.EtgMultiplayerPlugin.CoinFlight;
using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;

namespace EtgMultiplayer
{
    internal static class WorldCoinPresentation
    {
        internal static bool IsPersonalCoinExpired(WorldCoin coin)
        {
            return coin != null && coin.personalOwnerSlot >= 0 && coin.personalLifespan > 0f
                && coin.personalElapsed >= coin.personalLifespan;
        }

        // ---- observation ----

        // Every non-meta CurrencyPickup the native spawners create, from any
        // supported source (death rewards via HandleLootPinata, LootEngine
        // SpawnCurrency, SpawnCurrencyManual, boss coins), funnels through the
        // SpawnDebris postfix into here.  Meta currency (Hegemony credits) never
        // enters the team ledger.
        internal static void ObserveWorldCoin(Port port, CurrencyPickup coin)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            // 进入即记一行（守卫之前）：判定"没被调用"还是"被守卫挡回"。写文件、不打日志。
            if (coin != null && Port.Tracing)
            {
                GameManager gm0 = Port.Game;
                Port.Trace(string.Format(
                    "observe id={0} session={1} client={2} spawning={3} loading={4} gm={5}",
                    coin.PickupObjectId, port.Started ? 1 : 0, port.IsClient ? 1 : 0,
                    port.SpawningReplica ? 1 : 0, port.LoadingForCoins() ? 1 : 0,
                    gm0 == null ? "null" : (gm0.IsFoyer ? "foyer" : (gm0.IsLoadingLevel ? "loading" : "in-game"))));
            }
            // 安全诊断（只在会话开始后打日志：关卡生成期不能碰 LogBoth/ProfileLog，见
            // `CurrencyDebrisPostfix` 的注释）。用来区分"没被调用"与"被 GameManager 守卫静默挡回"。
            if (port.Started && coin != null && !coin.IsMetaCurrency && currencyState.coinObserveEntryLog < 3)
            {
                currencyState.coinObserveEntryLog++;
                port.Log("ObserveWorldCoin entered: id=" + coin.PickupObjectId
                    + " client=" + port.IsClient + " spawning=" + port.SpawningReplica
                    + " gm=" + (Port.Game == null ? "null"
                        : (Port.Game.IsFoyer ? "foyer"
                            : (Port.Game.IsLoadingLevel ? "loading" : "in-game"))));
            }
            if (!port.Started || port.SpawningReplica || coin == null) return;
            GameManager gm = Port.Game;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            if (port.IsClient && port.ClientFloorPending) return;
            int coinInstanceId = coin.GetInstanceID();
            if (PersonalCoinPitfallRespawnScope.IsRetiredInstance(coinInstanceId)) return;
            if (currencyState.coinIdByObject.ContainsKey(coinInstanceId)
                || port.IsPendingDrop(coinInstanceId)
                || port.IsNetworkPickup(coinInstanceId)
                || ContainsAnnouncedCoin(currencyState, coinInstanceId)) return;
            if (!port.IsClient && !coin.IsMetaCurrency && PersonalCoinPitfallRespawnScope.HasPending
                && TryRebindPersonalCoinOnRespawn(port, coin)) return;
            currencyState.coinSpawnsObserved++;
            int coinInstId = coin.GetInstanceID();
            bool isPersonal = (Port.PersonalSpill || currencyState.personalSpawnedCoinIds.Contains(coinInstId)) && !coin.IsMetaCurrency;
            if (isPersonal)
            {
                if (currencyState.personalSpawnedCoinIds.Count >= 1024) currencyState.personalSpawnedCoinIds.Clear();
                currencyState.personalSpawnedCoinIds.Add(coinInstId);
            }
            if (port.IsClient)
            {
                // A coin minted by this client's local replay belongs to the
                // host's world ledger: announce it, hold native pickup until the
                // host answers, and never let the local value become the
                // authoritative amount (plan 6.4 rule 6).
                int wireId = port.WireId(coin);
                if (wireId < 0) return;
                uint token = currencyState.coinIncomeProgress.TakeAnnounceToken();
                AnnouncedCoin announced = new AnnouncedCoin();
                announced.pickup = coin;
                announced.token = token;
                announced.sourceEventId = currencyState.localCoinSourceEventId++;
                if (currencyState.localCoinSourceEventId == 0UL) currencyState.localCoinSourceEventId = 1UL;
                announced.personalOwnerSlot = isPersonal ? port.LocalSlot : -1;
                announced.ordinal = isPersonal ? PersonalCoinRules.EncodePersonalOrdinal(port.LocalSlot, token) : 0u;
                announced.pickupObjectId = (ushort)wireId;
                announced.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
                announced.nextAttemptAt = Port.Now + Port.CoinAnnounceRetrySeconds;
                announced.initialSendPending = true;
                currencyState.announcedCoins[token] = announced;
                currencyState.coinIncomeProgress.TrackUnadopted(token);
                currencyState.pendingAnnounceSendQueue.Enqueue(token);
                coin.PreventPickup = true;
                return;
            }
            RegisterHostWorldCoin(port, coin, (Vector2)coin.transform.position, isPersonal ? 0 : -1);
        }

        internal static bool BeginHostCoinPitfallRespawn(
            Port port, CurrencyPickup coin, out PersonalCoinRespawnGuard guard)
        {
            guard = default(PersonalCoinRespawnGuard);
            EtgMultiplayerCurrencyState currencyState = port.State;
            if (!port.Started || port.IsClient || ReferenceEquals(coin, null))
                return true;
            int instId = coin.GetInstanceID();
            if (PersonalCoinPitfallRespawnScope.IsRetiredInstance(instId) || coin == null)
                return false;
            if (coin.IsMetaCurrency)
                return true;
            uint coinId;
            if (!currencyState.coinIdByObject.TryGetValue(instId, out coinId))
            {
                // An unadmitted personal-spill coin (e.g., held by capacity) must never
                // respawn as an unattributed team coin.
                if (currencyState.personalSpawnedCoinIds.Contains(instId))
                    return false;
                return true;
            }
            if (currencyState.coinTerminals.IsTerminal(coinId))
                return false;
            WorldCoin world;
            if (!currencyState.worldCoins.TryGetValue(coinId, out world))
                return false;
            if (world.personalOwnerSlot < 0)
                return true;
            if (world.phase != Port.CoinPhaseGrounded
                || IsPersonalCoinExpired(world))
            {
                TryExpireWorldCoin(port, world, true);
                return false;
            }
            guard = new PersonalCoinRespawnGuard
            {
                Entered = true,
                Previous = PersonalCoinPitfallRespawnScope.Enter(coinId, instId)
            };
            return true;
        }

        internal static bool TryRebindPersonalCoinOnRespawn(Port port, CurrencyPickup replacement)
        {
            uint coinId;
            int oldInstId;
            if (!PersonalCoinPitfallRespawnScope.TryTake(out coinId, out oldInstId))
                return false;
            EtgMultiplayerCurrencyState currencyState = port.State;
            WorldCoin world;
            if (currencyState.coinTerminals.IsTerminal(coinId)
                || !currencyState.worldCoins.TryGetValue(coinId, out world)
                || world.personalOwnerSlot < 0
                || world.phase != Port.CoinPhaseGrounded
                || IsPersonalCoinExpired(world))
            {
                if (replacement != null && replacement.gameObject != null)
                    Port.Destroy(replacement.gameObject);
                return true;
            }
            int newInstId = replacement.GetInstanceID();
            PersonalCoinPitfallRespawnScope.ClearRetiredInstance(newInstId);
            uint mappedId;
            if (oldInstId != 0)
            {
                PersonalCoinPitfallRespawnScope.NoteRetiredInstance(oldInstId);
                currencyState.personalSpawnedCoinIds.Remove(oldInstId);
                if (currencyState.coinIdByObject.TryGetValue(oldInstId, out mappedId) && mappedId == coinId)
                    currencyState.coinIdByObject.Remove(oldInstId);
            }
            replacement.currencyValue = world.amount;
            world.pickup = replacement;
            world.instanceId = newInstId;
            // Native HandleManualCoinSpawnLifespan only held the destroyed pre-pitfall instance.
            // Hand remaining flicker and expiration over to TickCurrency using preserved elapsed/lifespan.
            world.personalLocalNative = false;
            Vector2 respawnPos = (Vector2)replacement.transform.position;
            if (Port.Finite(respawnPos.x) && Port.Finite(respawnPos.y))
                world.position = respawnPos;
            world.poseRepairUntil = Port.Now + Port.CoinSpawnResendWindowSeconds;
            currencyState.coinIdByObject[newInstId] = coinId;
            if (currencyState.personalSpawnedCoinIds.Count >= 1024)
                currencyState.personalSpawnedCoinIds.Clear();
            currencyState.personalSpawnedCoinIds.Add(newInstId);
            Port.CacheNativeView(world, replacement);
            Port.DisablePersonalMover(world);
            if (currencyState.coinTerminals.IssueGroundedPose(coinId, ref world.revision))
                port.PublishSpawn(world);
            if (Port.Tracing)
                Port.Trace("host-personal-respawn-rebind coin=" + coinId
                    + " owner=slot" + world.personalOwnerSlot
                    + " oldInst=" + oldInstId + " newInst=" + newInstId
                    + " elapsed=" + world.personalElapsed + "/" + world.personalLifespan);
            return true;
        }

        internal static bool ContainsAnnouncedCoin(EtgMultiplayerCurrencyState currencyState, int instanceId)
        {
            if (currencyState.rejectedCoinObjects.Contains(instanceId)) return true;
            foreach (AnnouncedCoin announced in currencyState.announcedCoins.Values)
                if (announced.pickup != null && announced.pickup.GetInstanceID() == instanceId) return true;
            return false;
        }

        internal static void RegisterHostWorldCoin(Port port, CurrencyPickup coin, Vector2 position, int personalOwnerSlot)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            if (currencyState.worldCoins.Count >= 4096 || currencyState.nextCoinId == 0u)
            {
                // Keep the native entity for a later admission attempt; the
                // pickup prefix must not turn refusal into local-only income.
                currencyState.coinRegistration.RecordSourceMiss();
                return;
            }
            int wireId = port.WireId(coin);
            if (wireId < 0) return;
            port.AdvanceCut();
            WorldCoin world = new WorldCoin();
            world.coinId = currencyState.nextCoinId;
            world.pickupObjectId = (ushort)wireId;
            world.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
            world.position = position;
            world.floor = port.HostFloor;
            world.phase = Port.CoinPhaseGrounded;
            world.pickup = coin;
            world.isMeta = coin.IsMetaCurrency;
            world.personalOwnerSlot = personalOwnerSlot;
            if (world.isMeta) currencyState.coinRegistration.RecordMetaRegistration();
            // 归因：主机原生登记的每一枚（诊断只写文件，热路径不打日志）。
            if (Port.Tracing)
                Port.Trace("host-register coin=" + world.coinId + " pick=" + world.pickupObjectId
                    + " inst=" + coin.GetInstanceID() + " pos=" + position
                    + " meta=" + (world.isMeta ? 1 : 0));
            // The host observed this coin natively: its origin is a host event,
            // so the value and the identity are both authoritative.
            world.spawnedAt = Port.Now;
            world.instanceId = coin.GetInstanceID();
            PersonalCoinPitfallRespawnScope.ClearRetiredInstance(world.instanceId);
            Port.CacheNativeView(world, coin);
            if (personalOwnerSlot >= 0)
            {
                uint seq = ++currencyState.nextPersonalCoinSeq;
                if (seq == 0u || seq >= PersonalCoinRules.SequenceMask) { seq = 1u; currencyState.nextPersonalCoinSeq = 1u; }
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(personalOwnerSlot, seq);
                world.personalLocalNative = true;
                world.personalLifespan = Port.PersonalLifespan;
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                Port.DisablePersonalMover(world);
                currencyState.coinRegistration.RecordPersonalRegistration();
            }
            else
            {
                world.ordinal = 0u;
            }
            if (!currencyState.coinRegistration.TryRegisterGrounded(currencyState.coinTerminals, world.coinId))
            {
                // Without a terminal record, a late datagram could revive the
                // coin. Keep its native entity uncredited and retry on touch.
                currencyState.coinIncomeProgress.RecordCapacityHold();
                currencyState.coinRegistration.RecordSourceMiss();
                return;
            }
            world.sourceEventId = currencyState.incomeLedger.NextSourceEvent();
            world.revision = currencyState.coinTerminals.RevisionOf(world.coinId);
            world.phase = Port.CoinPhaseGrounded;
            currencyState.worldCoins[world.coinId] = world;
            currencyState.coinIdByObject[world.instanceId] = world.coinId;
            if (!world.isMeta && personalOwnerSlot < 0)
            {
                port.RecordTeamMint(world);
            }
            port.PublishSpawn(world);
        }

        // ---- client replicas, announcements, adopt (plan 6.4/6.5) ----

        internal static void HandleCoinSpawn(Port port, byte[] packet)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            if (!port.IsClient || !port.AcceptPacket(ref packet)) return;
            if (!port.IsClient || packet.Length != Port.CoinSpawnPacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            ushort pickupObjectId = BitConverter.ToUInt16(packet, 10);
            int amount = BitConverter.ToUInt16(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            uint revision = BitConverter.ToUInt32(packet, 22);
            ulong sourceEventId = BitConverter.ToUInt64(packet, 26);
            uint ordinal = BitConverter.ToUInt32(packet, 34);
            // Explicit baseline survivors can predate the cut; incremental
            // spawns cannot recreate coins whose terminal records were compacted.
            if (coinId == 0u || revision == 0u || revision <= currencyState.coinTerminals.CutRevision
                || !Port.Finite(position.x) || !Port.Finite(position.y))
            {
                currencyState.coinTerminalStaleRejects++;
                return;
            }
            if (currencyState.coinTerminals.IsTerminal(coinId))
            {
                // A late spawn for a coin whose terminal state is already known
                // must not create a replica (plan 6.5: first terminal wins).
                currencyState.coinTerminalStaleRejects++;
                return;
            }
            if (MetaCoinRules.ShouldSuppressClientMetaReplica(currencyState.localCollectedMetaCoins.Contains(coinId)))
                return;
            WorldCoin known;
            if (currencyState.worldCoins.TryGetValue(coinId, out known))
            {
                // 未拾取期间主机会重播 spawn。首次那包带的是入世位姿，之后每 0.6s 的
                // 重播带的是主机币弹开后的当前落点（`CoinWirePose`）。这里跟随最新位姿，
                // 否则客机永远停在入世点：实测 3 枚在主机散开 1.5-3.1 单位、客机三枚重叠，
                // 而 claim 用主机真实位置校验（半径 4），偏差再大就"看得见却捡不到"。
                if (known.phase != Port.CoinPhaseGrounded || known.floor != port.LocalFloor
                    || known.pickupObjectId != pickupObjectId || known.amount != amount
                    || known.sourceEventId != sourceEventId || known.ordinal != ordinal
                    || revision <= known.revision || known.revision != currencyState.coinTerminals.RevisionOf(coinId)
                    || !currencyState.coinTerminals.InstallGroundedPose(coinId, revision))
                {
                    currencyState.coinTerminalStaleRejects++;
                    return;
                }
                known.revision = revision;
                if (ReferenceEquals(known.pickup, null) || known.pickup == null)
                {
                    bool inFlight = false;
                    for (int i = 0; i < currencyState.coinFlights.Count; i++)
                        if (currencyState.coinFlights[i] != null && currencyState.coinFlights[i].coin == known)
                        {
                            inFlight = true;
                            break;
                        }
                    if (!inFlight)
                    {
                        CurrencyPickup respawnTemplate = port.PickupFromWire(pickupObjectId);
                        if (respawnTemplate != null)
                        {
                            known.position = position;
                            CreateCoinReplica(port, known, respawnTemplate);
                            return;
                        }
                    }
                }
                FollowCoinWirePose(currencyState, known, position);
                return;
            }
            CurrencyPickup template = port.PickupFromWire(pickupObjectId);
            if (template == null) return;
            WorldCoin coin = new WorldCoin();
            coin.coinId = coinId;
            coin.pickupObjectId = pickupObjectId;
            coin.amount = amount;
            coin.position = position;
            coin.floor = port.IsClient ? port.LocalFloor : port.HostFloor;
            coin.phase = Port.CoinPhaseGrounded;
            coin.revision = revision;
            coin.sourceEventId = sourceEventId;
            coin.ordinal = ordinal;
            coin.personalOwnerSlot = (ordinal & 0x80000000u) != 0u ? (int)((ordinal >> 24) & 0x0Fu) : -1;
            if (coin.personalOwnerSlot >= 0)
            {
                coin.spawnedAt = Port.Now;
                coin.personalLifespan = Port.PersonalLifespan;
                coin.personalElapsed = 0f;
                coin.personalExpiresAt = coin.spawnedAt + coin.personalLifespan;
            }
            if (!currencyState.coinTerminals.InstallGroundedPose(coinId, revision))
            {
                // Capacity: the terminal memory refuses the record, so this
                // replica must not exist either - the client asks for a baseline
                // instead (plan 6.5: capacity -> baseline, never random eviction).
                currencyState.coinIncomeProgress.RecordCapacityHold();
                port.RequestBaseline("terminal-capacity");
                return;
            }
            coin.revision = currencyState.coinTerminals.RevisionOf(coinId);
            coin.phase = Port.CoinPhaseGrounded;
            currencyState.worldCoins[coinId] = coin;
            CreateCoinReplica(port, coin, template);
            port.CompleteAdopted(coinId);
        }

        // 只移动"还没被拾取、也不在飞向收集者的动画里"的显示副本；币的权威状态、金额与
        // 终态完全不受影响，这里只修落点这项表现与可达性。
        internal static void FollowCoinWirePose(EtgMultiplayerCurrencyState currencyState, WorldCoin coin, Vector2 pose)
        {
            if (coin == null || coin.phase != Port.CoinPhaseGrounded) return;
            if (!Port.Finite(pose.x) || !Port.Finite(pose.y)) return;
            // 记录的位姿始终跟最新权威位姿（死区内不改，避免抖动）。
            if ((coin.position - pose).sqrMagnitude > Port.CoinWirePoseDeadZoneSq) coin.position = pose;
            if (ReferenceEquals(coin.pickup, null) || coin.pickup == null) return;
            for (int i = 0; i < currencyState.coinFlights.Count; i++)
                if (currencyState.coinFlights[i] != null && currencyState.coinFlights[i].coin == coin) return;
            Port.MoveRestingReplica(coin);
        }

        internal static void HandleCoinRemove(Port port, byte[] packet)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            if (!port.IsClient || !port.AcceptPacket(ref packet)) return;
            if (!port.IsClient || packet.Length != Port.CoinRemovePacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint revision = BitConverter.ToUInt32(packet, 11);
            byte terminalState = packet[10];
            if (terminalState != CoinTerminalState.Collected && terminalState != CoinTerminalState.Expired) return;
            if (Port.Tracing)
                Port.Trace("remove-received coin=" + coinId + " terminal="
                    + (currencyState.coinTerminals.IsTerminal(coinId) ? 1 : 0));
            if (coinId == 0u || revision == 0u || revision <= currencyState.coinTerminals.CutRevision)
            {
                currencyState.coinTerminalStaleRejects++;
                return;
            }
            byte state;
            uint groundedRevision;
            if (currencyState.coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && revision <= groundedRevision)
            {
                currencyState.coinTerminalStaleRejects++;
                return;
            }
            // Removal is not complete until its authoritative tombstone is
            // retained. Otherwise a late spawn could recreate the removed copy.
            if (!currencyState.coinTerminals.InstallTerminal(coinId, terminalState, revision))
            {
                currencyState.coinIncomeProgress.RecordCapacityHold();
                currencyState.InvalidatePair();
                port.CancelRemoveInstallIfAllowed();
                port.RequestBaseline("coin-remove-ledger");
                return;
            }
            DestroyCoinReplica(currencyState, coinId);
        }

        internal static void CreateCoinReplica(Port port, WorldCoin coin, CurrencyPickup template)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            // 创建期重入护栏：`SpawnDebris` 内部会触发 `DebrisObject.Trigger`（观察钩子就在那里），
            // 而这时副本还没登记，会被当成一枚新的原生币再登记一次。整段创建期间压住观察入口。
            GameObject go;
            CurrencyPickup replica = port.Spawn(template, coin.position, out go);
            if (replica == null)
            {
                if (go != null) Port.Destroy(go);
                currencyState.coinRegistration.RecordSourceMiss();
                return;
            }
            replica.currencyValue = coin.amount;
            coin.isMeta = replica.IsMetaCurrency;
            if (coin.isMeta) currencyState.metaReplicasMade++;
            // 登记先于触发：`Trigger` 会走到 `DebrisTriggerPostfix` → `ObserveWorldCoin`，而那里的
            // 去重就是查 `coinIdByObject`。登记晚一步，这枚副本会被当成一枚新的原生币再登记一次
            // （实测：宣告采纳的币被提交两次、钱包 +2，多出来的 origin 就是那次原生登记）。
            int previousInstanceId = coin.instanceId;
            coin.pickup = replica;
            coin.instanceId = replica.GetInstanceID();
            if (previousInstanceId != 0 && previousInstanceId != coin.instanceId)
            {
                uint previousCoinId;
                if (currencyState.coinIdByObject.TryGetValue(previousInstanceId, out previousCoinId)
                    && previousCoinId == coin.coinId)
                    currencyState.coinIdByObject.Remove(previousInstanceId);
            }
            currencyState.rejectedCoinObjects.Remove(coin.instanceId);
            Port.ShowReplica(coin, replica);
            if (coin.personalOwnerSlot >= 0)
            {
                Port.DisablePersonalMover(coin);
                if (coin.personalLifespan <= 0f)
                    coin.personalLifespan = Port.PersonalLifespan;
            }
            currencyState.coinIdByObject[coin.instanceId] = coin.coinId;
            if (Port.Tracing)
                Port.Trace("replica coin=" + coin.coinId + " pick=" + coin.pickupObjectId
                    + " inst=" + coin.instanceId + " pos=" + coin.position
                    + " announced=" + (coin.announced ? 1 : 0));
            Port.DropReplica(coin, go);
        }

        internal static void DestroyCoinReplica(EtgMultiplayerCurrencyState currencyState, uint coinId)
        {
            WorldCoin coin;
            if (Port.Tracing)
                Port.Trace("destroy-replica coin=" + coinId + " known="
                    + (currencyState.worldCoins.ContainsKey(coinId) ? 1 : 0));
            if (!currencyState.worldCoins.TryGetValue(coinId, out coin)) return;
            currencyState.worldCoins.Remove(coinId);
            if (!ReferenceEquals(coin.pickup, null))
                currencyState.coinIdByObject.Remove(coin.pickup.GetInstanceID());
            if (coin.pickup != null)
            {
                Port.Destroy(coin.pickup.gameObject);
            }
        }

        internal static string CoinPickupEventName(int pickupId)
        {
            // The replica carries a stock pickup id even if its sprite is renamed or unavailable.
            if (pickupId == 74) return "Play_OBJ_coin_large_01";
            return pickupId == 70 ? "Play_OBJ_coin_medium_01" : "Play_OBJ_coin_small_01";
        }

        internal static string PersonalCoinPickupEventName(Port port, uint coinId, uint revision, byte ownerSlot, int amount)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            WorldCoin coin;
            if (currencyState.worldCoins.TryGetValue(coinId, out coin) && coin.floor == port.LocalFloor && !coin.isMeta
                && coin.personalOwnerSlot == ownerSlot && coin.amount == amount && coin.revision < revision)
            {
                CurrencyPickup pickup = coin.pickup != null ? coin.pickup : port.PickupFromWire(coin.pickupObjectId);
                if (pickup != null) return CoinPickupEventName(pickup.PickupObjectId);
            }

            // Remove may arrive first. A native wallet spill uses the stock denominations;
            // use the credit amount only when it identifies one unambiguous stock prefab.
            if (!Port.HasPickupDatabase) return null;
            CurrencyPickup gold = Port.StockCoin(74);
            CurrencyPickup silver = Port.StockCoin(70);
            CurrencyPickup bronze = Port.StockCoin(68);
            if (gold == null || silver == null || bronze == null || gold.IsMetaCurrency || silver.IsMetaCurrency
                || bronze.IsMetaCurrency || gold.PickupObjectId != 74 || silver.PickupObjectId != 70 || bronze.PickupObjectId != 68
                || bronze.currencyValue <= 0 || bronze.currencyValue >= silver.currencyValue
                || silver.currencyValue >= gold.currencyValue) return null;
            if (amount == gold.currencyValue) return CoinPickupEventName(74);
            if (amount == silver.currencyValue) return CoinPickupEventName(70);
            return amount == bronze.currencyValue ? CoinPickupEventName(68) : null;
        }

        internal static void TryPlayCoinAudio(EtgMultiplayerCurrencyState currencyState, string eventName, GameObject target)
        {
            if (eventName == null || target == null) return;
            float now = Port.Now;
            if (now - currencyState.lastCoinSoundAt < Port.CoinAudioThrottleSeconds) return;
            currencyState.lastCoinSoundAt = now;
            Port.PlayAudio(eventName, target);
        }

        internal static void StartCoinFlight(Port port, uint coinId, byte collectorSlot)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            WorldCoin coin;
            if (!currencyState.worldCoins.TryGetValue(coinId, out coin)) return;
            if (coin.pickup == null) return;
            byte targetSlot = collectorSlot;
            if (coin.personalOwnerSlot >= 0 && coin.personalOwnerSlot <= 255
                && coin.personalOwnerSlot != collectorSlot)
            {
                Vector2 coinPos = coin.pickup.transform.position;
                Vector2 ownerPos = port.CollectorPosition((byte)coin.personalOwnerSlot, coinPos);
                if ((ownerPos - coinPos).sqrMagnitude < 144f)
                {
                    Dungeonator.RoomHandler coinRoom = Port.RoomAt(coinPos);
                    Dungeonator.RoomHandler ownerRoom = Port.RoomAt(ownerPos);
                    if (coinRoom == null || ownerRoom == null || ReferenceEquals(coinRoom, ownerRoom))
                        targetSlot = (byte)coin.personalOwnerSlot;
                }
            }
            CoinFlight flight = new CoinFlight();
            flight.coin = coin;
            flight.from = coin.pickup.transform.position;
            flight.start = Port.Now;
            flight.collectorSlot = targetSlot;
            currencyState.coinFlights.Add(flight);
        }

        // ---- lifecycle ----

        internal static void RetireCoinView(EtgMultiplayerCurrencyState currencyState, WorldCoin coin)
        {
            if (coin == null) return;
            int instId = coin.instanceId;
            if (instId == 0 && !ReferenceEquals(coin.pickup, null))
                instId = coin.pickup.GetInstanceID();
            uint owner;
            if (instId != 0)
            {
                currencyState.personalSpawnedCoinIds.Remove(instId);
                currencyState.rejectedCoinObjects.Remove(instId);
                if (currencyState.coinIdByObject.TryGetValue(instId, out owner) && owner == coin.coinId)
                {
                    currencyState.coinIdByObject.Remove(instId);
                    PersonalCoinPitfallRespawnScope.NoteRetiredInstance(instId);
                    if (coin.pickup != null)
                        Port.Destroy(coin.pickup.gameObject);
                }
            }
            coin.pickup = null;
            coin.cachedMover = null;
            coin.cachedDebris = null;
            coin.cachedRenderer = null;
            coin.cachedSprite = null;
            coin.instanceId = 0;
        }

        internal static bool TryExpireWorldCoin(Port port, WorldCoin coin, bool announce)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            bool complete = TryExpireWorldCoin(currencyState, coin);
            if (!complete)
            {
                if (currencyState.pendingCoinExpirations.Add(coin.coinId))
                    port.Log("World coin " + coin.coinId + " expiration pending terminal admission; baseline held.");
                port.ClearBaselineDeliveries();
                return false;
            }
            byte state;
            uint revision;
            if (announce && coin.floor == port.HostFloor
                && currencyState.coinTerminals.TryGet(coin.coinId, out state, out revision) && state == CoinTerminalState.Expired)
                port.AnnounceRemoval(coin.coinId);
            return true;
        }

        internal static bool TryExpireWorldCoin(EtgMultiplayerCurrencyState currencyState, WorldCoin coin)
        {
            bool complete = currencyState.coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL)
                || currencyState.coinTerminals.IsTerminal(coin.coinId);
            coin.phase = Port.CoinPhaseExpired;
            RetireCoinView(currencyState, coin);
            if (!complete)
                return false;
            currencyState.pendingCoinExpirations.Remove(coin.coinId);
            currencyState.worldCoins.Remove(coin.coinId);
            return true;
        }

        internal static void ResendGroundedCoinSpawns(Port port, float now)
        {
            EtgMultiplayerCurrencyState currencyState = port.State;
            if (!port.Hosting || now - currencyState.coinSpawnResendAt <= Port.CoinSpawnResendSeconds) return;
            currencyState.coinSpawnResendAt = now;
            currencyState.coinSpawnResendIds.Clear();
            foreach (WorldCoin coin in currencyState.worldCoins.Values)
            {
                if (coin.phase != Port.CoinPhaseGrounded || currencyState.coinTerminals.IsTerminal(coin.coinId)) continue;
                if (now - coin.spawnedAt > Port.CoinSpawnResendWindowSeconds && now >= coin.poseRepairUntil) continue;
                if (!MetaCoinRules.ShouldAllowHostSpawnResend(
                    coin.isMeta, !ReferenceEquals(coin.pickup, null) && coin.pickup != null)) continue;
                currencyState.coinSpawnResendIds.Add(coin.coinId);
            }
            int count = currencyState.coinSpawnResendIds.Count;
            if (count == 0) return;
            currencyState.coinSpawnResendIds.Sort();
            int cursor = currencyState.coinSpawnResendIds.BinarySearch(currencyState.coinIncomeProgress.CoinSpawnResendAfter);
            cursor = cursor >= 0 ? cursor + 1 : ~cursor;
            int budget = Math.Min(count, Port.CoinSpawnResendBudget);
            for (int index = 0; index < budget; index++)
            {
                uint id = currencyState.coinSpawnResendIds[(cursor + index) % count];
                currencyState.coinIncomeProgress.AdvanceSpawnResend(id);
                WorldCoin coin = currencyState.worldCoins[id];
                if (!currencyState.coinTerminals.IssueGroundedPose(id, ref coin.revision)) continue;
                port.PublishSpawn(coin);
                currencyState.coinSpawnResends++;
            }
        }
    }
}
