using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- observation ----

        // Every non-meta CurrencyPickup the native spawners create, from any
        // supported source (death rewards via HandleLootPinata, LootEngine
        // SpawnCurrency, SpawnCurrencyManual, boss coins), funnels through the
        // SpawnDebris postfix into here.  Meta currency (Hegemony credits) never
        // enters the team ledger.
        private void ObserveWorldCoin(CurrencyPickup coin)
        {
            // 进入即记一行（守卫之前）：判定"没被调用"还是"被守卫挡回"。写文件、不打日志。
            if (coin != null && !string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
            {
                GameManager gm0 = GameManager.Instance;
                SweepTrace(string.Format(
                    "observe id={0} session={1} client={2} spawning={3} loading={4} gm={5}",
                    coin.PickupObjectId, sessionStarted ? 1 : 0, IsClient ? 1 : 0,
                    spawningSharedPickup ? 1 : 0, IsLoadingLevelForCoins() ? 1 : 0,
                    gm0 == null ? "null" : (gm0.IsFoyer ? "foyer" : (gm0.IsLoadingLevel ? "loading" : "in-game"))));
            }
            // 安全诊断（只在会话开始后打日志：关卡生成期不能碰 LogBoth/ProfileLog，见
            // `CurrencyDebrisPostfix` 的注释）。用来区分"没被调用"与"被 GameManager 守卫静默挡回"。
            if (sessionStarted && coin != null && !coin.IsMetaCurrency && coinObserveEntryLog < 3)
            {
                coinObserveEntryLog++;
                LogBoth("ObserveWorldCoin entered: id=" + coin.PickupObjectId
                    + " client=" + IsClient + " spawning=" + spawningSharedPickup
                    + " gm=" + (GameManager.Instance == null ? "null"
                        : (GameManager.Instance.IsFoyer ? "foyer"
                            : (GameManager.Instance.IsLoadingLevel ? "loading" : "in-game"))));
            }
            if (!sessionStarted || spawningSharedPickup || coin == null) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return;
            if (coinIdByObject.ContainsKey(coin.GetInstanceID())
                || pendingLocalDrops.ContainsKey(coin.GetInstanceID())
                || netPickupsByObject.ContainsKey(coin.GetInstanceID())
                || ContainsAnnouncedCoin(coin.GetInstanceID())) return;
            coinSpawnsObserved++;
            int coinInstId = coin.GetInstanceID();
            bool isPersonal = (personalWalletCoinDepth > 0 || personalSpawnedCoinIds.Contains(coinInstId)) && !coin.IsMetaCurrency;
            if (isPersonal)
            {
                if (personalSpawnedCoinIds.Count >= 1024) personalSpawnedCoinIds.Clear();
                personalSpawnedCoinIds.Add(coinInstId);
            }
            if (IsClient)
            {
                // A coin minted by this client's local replay belongs to the
                // host's world ledger: announce it, hold native pickup until the
                // host answers, and never let the local value become the
                // authoritative amount (plan 6.4 rule 6).
                int wireId = CoinWirePickupId(coin);
                if (wireId < 0) return;
                uint token = nextCoinAnnounceToken++;
                if (nextCoinAnnounceToken == 0u || nextCoinAnnounceToken >= PersonalCoinRules.SequenceMask)
                    nextCoinAnnounceToken = 1u;
                AnnouncedCoin announced = new AnnouncedCoin();
                announced.pickup = coin;
                announced.token = token;
                announced.sourceEventId = localCoinSourceEventId++;
                if (localCoinSourceEventId == 0UL) localCoinSourceEventId = 1UL;
                announced.personalOwnerSlot = isPersonal ? mySlot : -1;
                announced.ordinal = isPersonal ? PersonalCoinRules.EncodePersonalOrdinal(mySlot, token) : 0u;
                announced.pickupObjectId = (ushort)wireId;
                announced.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
                announced.nextAttemptAt = Time.unscaledTime + CoinAnnounceRetrySeconds;
                announced.initialSendPending = true;
                announcedCoins[token] = announced;
                if (minUnadoptedCoinToken == 0u || CoinAnnounceRingRules.IsCoinTokenBefore(token, minUnadoptedCoinToken))
                    minUnadoptedCoinToken = token;
                pendingAnnounceSendQueue.Enqueue(token);
                coin.PreventPickup = true;
                return;
            }
            RegisterHostWorldCoin(coin, (Vector2)coin.transform.position, isPersonal ? 0 : -1);
        }

        private int CoinWirePickupId(CurrencyPickup coin)
        {
            int id = coin.PickupObjectId;
            return pickupWireMap != null && PickupObjectDatabase.GetById(id) is CurrencyPickup
                ? pickupWireMap.ToWirePickupId(id) : -1;
        }

        private CurrencyPickup CoinPickupFromWire(ushort wireId)
        {
            int local = pickupWireMap == null ? -1 : pickupWireMap.FromWirePickupId(wireId);
            return local < 0 ? null : PickupObjectDatabase.GetById(local) as CurrencyPickup;
        }

        private bool ContainsAnnouncedCoin(int instanceId)
        {
            if (rejectedCoinObjects.Contains(instanceId)) return true;
            foreach (AnnouncedCoin announced in announcedCoins.Values)
                if (announced.pickup != null && announced.pickup.GetInstanceID() == instanceId) return true;
            return false;
        }

        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 position, int personalOwnerSlot = -1)
        {
            if (worldCoins.Count >= 4096 || nextCoinId == 0u)
            {
                // Keep the native entity for a later admission attempt; the
                // pickup prefix must not turn refusal into local-only income.
                coinSourceMisses++;
                return;
            }
            int wireId = CoinWirePickupId(coin);
            if (wireId < 0) return;
            TryAdvanceHostCoinCut();
            WorldCoin world = new WorldCoin();
            world.coinId = nextCoinId;
            world.pickupObjectId = (ushort)wireId;
            world.amount = Mathf.Clamp(coin.currencyValue, 0, 10000);
            world.position = position;
            world.floor = hostFloorCounter;
            world.phase = CoinPhaseGrounded;
            world.pickup = coin;
            world.isMeta = coin.IsMetaCurrency;
            world.personalOwnerSlot = personalOwnerSlot;
            if (world.isMeta) metaCoinsRegistered++;
            // 归因：主机原生登记的每一枚（诊断只写文件，热路径不打日志）。
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("host-register coin=" + world.coinId + " pick=" + world.pickupObjectId
                    + " inst=" + coin.GetInstanceID() + " pos=" + position
                    + " meta=" + (world.isMeta ? 1 : 0));
            // The host observed this coin natively: its origin is a host event,
            // so the value and the identity are both authoritative.
            world.spawnedAt = Time.unscaledTime;
            world.instanceId = coin.GetInstanceID();
            world.cachedMover = coin.GetComponent<PickupMover>();
            world.cachedDebris = coin.debris;
            world.cachedRenderer = coin.renderer;
            world.cachedSprite = coin.sprite;
            if (personalOwnerSlot >= 0)
            {
                uint seq = ++nextPersonalCoinSeq;
                if (seq == 0u || seq >= PersonalCoinRules.SequenceMask) { seq = 1u; nextPersonalCoinSeq = 1u; }
                world.ordinal = PersonalCoinRules.EncodePersonalOrdinal(personalOwnerSlot, seq);
                world.personalLocalNative = true;
                world.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                world.personalElapsed = 0f;
                world.personalExpiresAt = world.spawnedAt + world.personalLifespan;
                if (world.cachedMover != null) world.cachedMover.enabled = false;
                world.personalMoverDisabled = true;
                personalCoinsRegistered++;
            }
            else
            {
                world.ordinal = 0u;
            }
            if (!coinTerminals.MarkGrounded(world.coinId, 0u))
            {
                // Without a terminal record, a late datagram could revive the
                // coin. Keep its native entity uncredited and retry on touch.
                coinTerminalCapacityHolds++;
                coinSourceMisses++;
                return;
            }
            nextCoinId++;
            world.sourceEventId = incomeLedger.NextSourceEvent();
            world.revision = coinTerminals.RevisionOf(world.coinId);
            world.phase = CoinPhaseGrounded;
            worldCoins[world.coinId] = world;
            coinIdByObject[world.instanceId] = world.coinId;
            if (!world.isMeta && personalOwnerSlot < 0)
            {
                RecordHostRecentTeamMint(world);
            }
            BroadcastWorldPacket(BuildCoinSpawn(world));
        }

        // ---- client replicas, announcements, adopt (plan 6.4/6.5) ----

        private void HandleCoinSpawn(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinSpawnPacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            ushort pickupObjectId = BitConverter.ToUInt16(packet, 10);
            int amount = BitConverter.ToUInt16(packet, 12);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 14), BitConverter.ToSingle(packet, 18));
            uint revision = BitConverter.ToUInt32(packet, 22);
            ulong sourceEventId = BitConverter.ToUInt64(packet, 26);
            uint ordinal = BitConverter.ToUInt32(packet, 34);
            // Explicit baseline survivors can predate the cut; incremental
            // spawns cannot recreate coins whose terminal records were compacted.
            if (coinId == 0u || revision == 0u || revision <= coinTerminals.CutRevision
                || !IsFinite(position.x) || !IsFinite(position.y))
            {
                coinTerminalStaleRejects++;
                return;
            }
            if (coinTerminals.IsTerminal(coinId))
            {
                // A late spawn for a coin whose terminal state is already known
                // must not create a replica (plan 6.5: first terminal wins).
                coinTerminalStaleRejects++;
                return;
            }
            if (MetaCoinRules.ShouldSuppressClientMetaReplica(localCollectedMetaCoins.Contains(coinId)))
                return;
            WorldCoin known;
            if (worldCoins.TryGetValue(coinId, out known))
            {
                // 未拾取期间主机会重播 spawn。首次那包带的是入世位姿，之后每 0.6s 的
                // 重播带的是主机币弹开后的当前落点（`CoinWirePose`）。这里跟随最新位姿，
                // 否则客机永远停在入世点：实测 3 枚在主机散开 1.5-3.1 单位、客机三枚重叠，
                // 而 claim 用主机真实位置校验（半径 4），偏差再大就"看得见却捡不到"。
                if (known.phase != CoinPhaseGrounded || known.floor != myFloor
                    || known.pickupObjectId != pickupObjectId || known.amount != amount
                    || known.sourceEventId != sourceEventId || known.ordinal != ordinal
                    || revision <= known.revision || known.revision != coinTerminals.RevisionOf(coinId)
                    || !coinTerminals.InstallGroundedPose(coinId, revision))
                {
                    coinTerminalStaleRejects++;
                    return;
                }
                known.revision = revision;
                FollowCoinWirePose(known, position);
                return;
            }
            CurrencyPickup template = CoinPickupFromWire(pickupObjectId);
            if (template == null) return;
            WorldCoin coin = new WorldCoin();
            coin.coinId = coinId;
            coin.pickupObjectId = pickupObjectId;
            coin.amount = amount;
            coin.position = position;
            coin.floor = IsClient ? myFloor : hostFloorCounter;
            coin.phase = CoinPhaseGrounded;
            coin.revision = revision;
            coin.sourceEventId = sourceEventId;
            coin.ordinal = ordinal;
            coin.personalOwnerSlot = (ordinal & 0x80000000u) != 0u ? (int)((ordinal >> 24) & 0x0Fu) : -1;
            if (coin.personalOwnerSlot >= 0)
            {
                coin.spawnedAt = Time.unscaledTime;
                coin.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                coin.personalElapsed = 0f;
                coin.personalExpiresAt = coin.spawnedAt + coin.personalLifespan;
            }
            if (!coinTerminals.InstallGroundedPose(coinId, revision))
            {
                // Capacity: the terminal memory refuses the record, so this
                // replica must not exist either - the client asks for a baseline
                // instead (plan 6.5: capacity -> baseline, never random eviction).
                coinTerminalCapacityHolds++;
                RequestIncomeBaseline("terminal-capacity");
                return;
            }
            coin.revision = coinTerminals.RevisionOf(coinId);
            coin.phase = CoinPhaseGrounded;
            worldCoins[coinId] = coin;
            CreateCoinReplica(coin, template);
            TryCompleteAdoptedCoinsForId(coinId);
        }

        // 只移动"还没被拾取、也不在飞向收集者的动画里"的显示副本；币的权威状态、金额与
        // 终态完全不受影响，这里只修落点这项表现与可达性。
        private void FollowCoinWirePose(WorldCoin coin, Vector2 pose)
        {
            if (coin == null || coin.phase != CoinPhaseGrounded) return;
            if (!IsFinite(pose.x) || !IsFinite(pose.y)) return;
            // 记录的位姿始终跟最新权威位姿（死区内不改，避免抖动）。
            if ((coin.position - pose).sqrMagnitude > CoinWirePoseDeadZoneSq) coin.position = pose;
            if (ReferenceEquals(coin.pickup, null) || coin.pickup == null) return;
            for (int i = 0; i < coinFlights.Count; i++)
                if (coinFlights[i] != null && coinFlights[i].coin == coin) return;
            DebrisObject debris = coin.pickup.gameObject.GetComponent<DebrisObject>();
            if (debris != null && !debris.Static) return;   // 本地还在弹跳，等它落定再说
            // #382：死区按「副本现在显示在哪」判断，而不是按记录位姿。否则本地还在弹跳时到来的那一包
            // 已把记录位姿改成目标，落地后同一位姿的重播/基线会被死区挡掉，副本永远停在本地落点。
            Vector2 shown = coin.pickup.transform.position;
            if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;
            coin.pickup.transform.position = new Vector3(coin.position.x, coin.position.y, coin.pickup.transform.position.z);
            if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();
        }

        private void HandleCoinRemove(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinRemovePacketSize) return;
            uint coinId = BitConverter.ToUInt32(packet, 6);
            uint revision = BitConverter.ToUInt32(packet, 11);
            byte terminalState = packet[10];
            if (terminalState != CoinTerminalState.Collected && terminalState != CoinTerminalState.Expired) return;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("remove-received coin=" + coinId + " terminal="
                    + (coinTerminals.IsTerminal(coinId) ? 1 : 0));
            if (coinId == 0u || revision == 0u || revision <= coinTerminals.CutRevision)
            {
                coinTerminalStaleRejects++;
                return;
            }
            byte state;
            uint groundedRevision;
            if (coinTerminals.TryGet(coinId, out state, out groundedRevision)
                && state == CoinTerminalState.Grounded && revision <= groundedRevision)
            {
                coinTerminalStaleRejects++;
                return;
            }
            // Removal is not complete until its authoritative tombstone is
            // retained. Otherwise a late spawn could recreate the removed copy.
            if (!coinTerminals.InstallTerminal(coinId, terminalState, revision))
            {
                coinTerminalCapacityHolds++;
                incomeBaselineInstalled = false;
                liveCoinsInstalled = false;
                if (recoveryReadiness.GameplayAllowed)
                    recoveryReadiness.CancelInstall("coin-remove-incomplete");
                RequestIncomeBaseline("coin-remove-ledger");
                return;
            }
            DestroyCoinReplica(coinId);
        }

        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup template)
        {
            // 创建期重入护栏：`SpawnDebris` 内部会触发 `DebrisObject.Trigger`（观察钩子就在那里），
            // 而这时副本还没登记，会被当成一枚新的原生币再登记一次。整段创建期间压住观察入口。
            bool previousSpawning = spawningSharedPickup;
            GameObject go;
            spawningSharedPickup = true;
            try
            {
                go = SpawnManager.SpawnDebris(template.gameObject,
                    new Vector3(coin.position.x, coin.position.y, 0f), Quaternion.identity);
            }
            finally { spawningSharedPickup = previousSpawning; }
            CurrencyPickup replica = go != null ? go.GetComponent<CurrencyPickup>() : null;
            if (replica == null)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                coinSourceMisses++;
                return;
            }
            replica.currencyValue = coin.amount;
            coin.isMeta = replica.IsMetaCurrency;
            if (coin.isMeta) metaReplicasMade++;
            // 登记先于触发：`Trigger` 会走到 `DebrisTriggerPostfix` → `ObserveWorldCoin`，而那里的
            // 去重就是查 `coinIdByObject`。登记晚一步，这枚副本会被当成一枚新的原生币再登记一次
            // （实测：宣告采纳的币被提交两次、钱包 +2，多出来的 origin 就是那次原生登记）。
            coin.pickup = replica;
            coin.instanceId = replica.GetInstanceID();
            rejectedCoinObjects.Remove(coin.instanceId);
            coin.cachedMover = replica.GetComponent<PickupMover>();
            coin.cachedRenderer = replica.renderer;
            coin.cachedSprite = replica.sprite;
            replica.PreventPickup = false;
            if (coin.cachedRenderer != null) coin.cachedRenderer.enabled = true;
            if (coin.cachedSprite != null) coin.cachedSprite.color = Color.white;
            if (coin.personalOwnerSlot >= 0)
            {
                if (coin.cachedMover != null) coin.cachedMover.enabled = false;
                coin.personalMoverDisabled = true;
                if (coin.personalLifespan <= 0f)
                    coin.personalLifespan = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
            }
            coinIdByObject[coin.instanceId] = coin.coinId;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("replica coin=" + coin.coinId + " pick=" + coin.pickupObjectId
                    + " inst=" + coin.instanceId + " pos=" + coin.position
                    + " announced=" + (coin.announced ? 1 : 0));
            DebrisObject debris = go.GetOrAddComponent<DebrisObject>();
            coin.cachedDebris = debris;
            debris.shouldUseSRBMotion = true;
            debris.angularVelocity = 0f;
            debris.Priority = EphemeralObject.EphemeralPriority.Critical;
            debris.canRotate = false;
            // 位置由权威端的生成位姿给定，所以不掷速度：原地落下，落点就是权威位置。
            debris.Trigger(Vector3.zero, 0.05f);
        }

        private void DestroyCoinReplica(uint coinId)
        {
            WorldCoin coin;
            if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                SweepTrace("destroy-replica coin=" + coinId + " known="
                    + (worldCoins.ContainsKey(coinId) ? 1 : 0));
            if (!worldCoins.TryGetValue(coinId, out coin)) return;
            worldCoins.Remove(coinId);
            if (!ReferenceEquals(coin.pickup, null))
                coinIdByObject.Remove(coin.pickup.GetInstanceID());
            if (coin.pickup != null)
            {
                UnityEngine.Object.Destroy(coin.pickup.gameObject);
            }
        }

        private static string CoinPickupEventName(int pickupId)
        {
            // The replica carries a stock pickup id even if its sprite is renamed or unavailable.
            if (pickupId == 74) return "Play_OBJ_coin_large_01";
            return pickupId == 70 ? "Play_OBJ_coin_medium_01" : "Play_OBJ_coin_small_01";
        }

        private string PersonalCoinPickupEventName(uint coinId, uint revision, byte ownerSlot, int amount)
        {
            WorldCoin coin;
            if (worldCoins.TryGetValue(coinId, out coin) && coin.floor == myFloor && !coin.isMeta
                && coin.personalOwnerSlot == ownerSlot && coin.amount == amount && coin.revision < revision)
            {
                CurrencyPickup pickup = coin.pickup != null ? coin.pickup : CoinPickupFromWire(coin.pickupObjectId);
                if (pickup != null) return CoinPickupEventName(pickup.PickupObjectId);
            }

            // Remove may arrive first. A native wallet spill uses the stock denominations;
            // use the credit amount only when it identifies one unambiguous stock prefab.
            if (!PickupObjectDatabase.HasInstance) return null;
            CurrencyPickup gold = PickupObjectDatabase.GetById(74) as CurrencyPickup;
            CurrencyPickup silver = PickupObjectDatabase.GetById(70) as CurrencyPickup;
            CurrencyPickup bronze = PickupObjectDatabase.GetById(68) as CurrencyPickup;
            if (gold == null || silver == null || bronze == null || gold.IsMetaCurrency || silver.IsMetaCurrency
                || bronze.IsMetaCurrency || gold.PickupObjectId != 74 || silver.PickupObjectId != 70 || bronze.PickupObjectId != 68
                || bronze.currencyValue <= 0 || bronze.currencyValue >= silver.currencyValue
                || silver.currencyValue >= gold.currencyValue) return null;
            if (amount == gold.currencyValue) return CoinPickupEventName(74);
            if (amount == silver.currencyValue) return CoinPickupEventName(70);
            return amount == bronze.currencyValue ? CoinPickupEventName(68) : null;
        }

        private void TryPlayCoinAudio(string eventName, GameObject target)
        {
            if (eventName == null || target == null) return;
            float now = Time.unscaledTime;
            if (now - lastCoinSoundAt < CoinAudioThrottleSeconds) return;
            lastCoinSoundAt = now;
            try { AkSoundEngine.PostEvent(eventName, target); }
            catch (Exception) { }
        }

        private void StartCoinFlight(uint coinId, byte collectorSlot)
        {
            WorldCoin coin;
            if (!worldCoins.TryGetValue(coinId, out coin)) return;
            if (coin.pickup == null) return;
            byte targetSlot = collectorSlot;
            if (coin.personalOwnerSlot >= 0 && coin.personalOwnerSlot <= 255
                && coin.personalOwnerSlot != collectorSlot)
            {
                Vector2 coinPos = coin.pickup.transform.position;
                Vector2 ownerPos = CoinCollectorPosition((byte)coin.personalOwnerSlot, coinPos);
                if ((ownerPos - coinPos).sqrMagnitude < 144f)
                {
                    Dungeonator.RoomHandler coinRoom = CoinAttractRoomAt(coinPos);
                    Dungeonator.RoomHandler ownerRoom = CoinAttractRoomAt(ownerPos);
                    if (coinRoom == null || ownerRoom == null || ReferenceEquals(coinRoom, ownerRoom))
                        targetSlot = (byte)coin.personalOwnerSlot;
                }
            }
            CoinFlight flight = new CoinFlight();
            flight.coin = coin;
            flight.from = coin.pickup.transform.position;
            flight.start = Time.unscaledTime;
            flight.collectorSlot = targetSlot;
            coinFlights.Add(flight);
        }

        private Vector2 CoinCollectorPosition(byte collectorSlot, Vector2 fallback)
        {
            int slot = IsClient ? mySlot : 0;
            if (collectorSlot == slot)
            {
                PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (player != null) return player.transform.position;
                return fallback;
            }
            Peer ghost;
            if (remotePlayers.TryGetValue(collectorSlot, out ghost) && ghost.hasPos) return ghost.netPos;
            return fallback;
        }

        // ---- lifecycle ----

        private void RetireCoinView(WorldCoin coin)
        {
            if (coin == null) return;
            int instId = coin.instanceId;
            if (instId == 0 && !ReferenceEquals(coin.pickup, null))
                instId = coin.pickup.GetInstanceID();
            uint owner;
            if (instId != 0)
            {
                personalSpawnedCoinIds.Remove(instId);
                rejectedCoinObjects.Remove(instId);
                if (coinIdByObject.TryGetValue(instId, out owner) && owner == coin.coinId)
                {
                    coinIdByObject.Remove(instId);
                    if (coin.pickup != null)
                        UnityEngine.Object.Destroy(coin.pickup.gameObject);
                }
            }
            coin.pickup = null;
            coin.cachedMover = null;
            coin.cachedDebris = null;
            coin.cachedRenderer = null;
            coin.cachedSprite = null;
            coin.instanceId = 0;
        }

        private bool TryExpireWorldCoin(WorldCoin coin, bool announce)
        {
            bool complete = coinTerminals.MarkTerminal(coin.coinId, CoinTerminalState.Expired, 0UL)
                || coinTerminals.IsTerminal(coin.coinId);
            coin.phase = CoinPhaseExpired;
            RetireCoinView(coin);
            if (!complete)
            {
                // Keep bounded metadata in worldCoins until authority can resolve it.
                // A missing native object is not permission to reuse its spawn revision.
                if (pendingCoinExpirations.Add(coin.coinId))
                    LogBoth("World coin " + coin.coinId + " expiration pending terminal admission; baseline held.");
                coinBaselineDeliveries.Clear();
                return false;
            }
            pendingCoinExpirations.Remove(coin.coinId);
            worldCoins.Remove(coin.coinId);
            byte state;
            uint revision;
            if (announce && coin.floor == hostFloorCounter
                && coinTerminals.TryGet(coin.coinId, out state, out revision) && state == CoinTerminalState.Expired)
                HostAnnounceCoinRemoval(coin.coinId);
            return true;
        }

        private void ResendGroundedCoinSpawns(float now)
        {
            if (!hosting || now - coinSpawnResendAt <= CoinSpawnResendSeconds) return;
            coinSpawnResendAt = now;
            coinSpawnResendIds.Clear();
            foreach (WorldCoin coin in worldCoins.Values)
            {
                if (coin.phase != CoinPhaseGrounded || coinTerminals.IsTerminal(coin.coinId)) continue;
                if (now - coin.spawnedAt > CoinSpawnResendWindowSeconds && now >= coin.poseRepairUntil) continue;
                if (!MetaCoinRules.ShouldAllowHostSpawnResend(
                    coin.isMeta, !ReferenceEquals(coin.pickup, null) && coin.pickup != null)) continue;
                coinSpawnResendIds.Add(coin.coinId);
            }
            int count = coinSpawnResendIds.Count;
            if (count == 0) return;
            coinSpawnResendIds.Sort();
            int cursor = coinSpawnResendIds.BinarySearch(coinSpawnResendAfter);
            cursor = cursor >= 0 ? cursor + 1 : ~cursor;
            int budget = Math.Min(count, CoinSpawnResendBudget);
            for (int index = 0; index < budget; index++)
            {
                uint id = coinSpawnResendIds[(cursor + index) % count];
                coinSpawnResendAfter = id;
                WorldCoin coin = worldCoins[id];
                if (!coinTerminals.IssueGroundedPose(id, ref coin.revision)) continue;
                BroadcastWorldPacket(BuildCoinSpawn(coin));
                coinSpawnResends++;
            }
        }
    }
}
