using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #239 plan v5 §4 方案 A：两个进程用同一套"全局最近玩家"规则驱动金币的吸引目标。
    // 原生 PickupMover 只会追本进程的 PlayerController（decompiled/PickupMover.cs:89 →
    // decompiled/GameManager.cs:1110-1135 只遍历 AllPlayers），联机对端不在其中，于是主机那份币
    // 追主机玩家、客机副本追客机玩家，claim 的 4 单位判据（Currency.cs:93）必然拒真拾取。
    // 这里只在"最近的玩家是远端"时重定向原生本帧速度的方向（模长仍由原生加速度演进），
    // 因此房清门、落地门、claim 判据、账本、wire/Rev 全部不动。
    public partial class EtgMultiplayerPlugin
    {
        private const float CoinAttractSwitchMargin = 4f;
        private const float CoinAttractDwellSeconds = 0.45f;
        private const float CoinAttractHostLeaseSeconds = 2.5f;
        private const float CoinAttractCloseLockDistSq = 3.24f; // 1.8u^2
        private const float CoinAttractPoseFreshSeconds = 0.35f;
        private const int CoinAttractMaxCandidates = 3;
        private const int CoinAttractLogLimit = 64;
        private const int CoinAttractTickBudget = 64;
        private const int CoinAttractCacheLimit = 512;

        private struct CoinAttractCandidate
        {
            public int slot;
            public Vector2 position;
        }

        // 距离更近就换；完全平分时取低槽（两个进程看到同一组姿态时结果一致）。
        private static bool CoinAttractNearer(float distance, int slot, float bestDistance, int bestSlot)
        {
            if (bestSlot < 0) return true;
            if (distance < bestDistance - 0.0001f) return true;
            if (distance > bestDistance + 0.0001f) return false;
            return slot < bestSlot;
        }

        // 纯策略（只依赖 Vector2）：候选都是已经过滤好的远端位姿；本端玩家由参数给出。
        // 返回 -1 表示没有可用玩家；返回 localSlot 表示原生 magnet 的目标已经正确，postfix 不动。
        private static int PickCoinAttractSlot(Vector2 coinPos, int localSlot, bool hasLocalPlayer, Vector2 localPlayerPos, int currentSlot, CoinAttractCandidate[] candidates, int candidateCount, float switchMargin)
        {
            int bestSlot = -1;
            float bestDistance = float.MaxValue;
            if (hasLocalPlayer && localSlot >= 0)
            {
                float localDistance = (localPlayerPos - coinPos).magnitude;
                if (CoinAttractNearer(localDistance, localSlot, bestDistance, bestSlot))
                {
                    bestSlot = localSlot;
                    bestDistance = localDistance;
                }
            }
            for (int i = 0; i < candidateCount; i++)
            {
                CoinAttractCandidate candidate = candidates[i];
                if (candidate.slot < 0 || candidate.slot == localSlot) continue;
                if (float.IsNaN(candidate.position.x) || float.IsNaN(candidate.position.y)) continue;
                if (float.IsInfinity(candidate.position.x) || float.IsInfinity(candidate.position.y)) continue;
                float distance = (candidate.position - coinPos).magnitude;
                if (CoinAttractNearer(distance, candidate.slot, bestDistance, bestSlot))
                {
                    bestSlot = candidate.slot;
                    bestDistance = distance;
                }
            }
            if (bestSlot < 0) return -1;
            // 滞后：当前目标仍在 margin 内就保持，避免两端口径微小差异引起目标抖动。
            if (currentSlot >= 0 && currentSlot != bestSlot)
            {
                float currentDistance = float.MaxValue;
                if (hasLocalPlayer && currentSlot == localSlot) currentDistance = (localPlayerPos - coinPos).magnitude;
                for (int i = 0; i < candidateCount; i++)
                    if (candidates[i].slot == currentSlot) currentDistance = (candidates[i].position - coinPos).magnitude;
                if (currentDistance < float.MaxValue && bestDistance + switchMargin > currentDistance) return currentSlot;
            }
            return bestSlot;
        }

        // ---- 运行时侧（不进离线抽取）：缓存、重定向、归零、有界计数、目标清理 ----

        private static readonly CoinAttractCandidate[] coinAttractScratch = new CoinAttractCandidate[CoinAttractMaxCandidates];
        private sealed class CoinAttractSnapshotFrameCore
        {
            private int coinAttractSnapshotFrame = -1;

            public bool TryBeginSnapshot(int frame, bool floorChanged)
            {
                if (coinAttractSnapshotFrame == frame && !floorChanged) return false;
                coinAttractSnapshotFrame = frame;
                return true;
            }

            public void Invalidate()
            {
                coinAttractSnapshotFrame = -1;
            }
        }
        private readonly CoinAttractSnapshotFrameCore coinAttractSnapshot = new CoinAttractSnapshotFrameCore();
        private sealed class CoinAttractLocalState
        {
            public int coinAttractSnapshotFloor = -1;
            public int coinAttractSnapshotCount;
            public readonly Dictionary<int, int> coinAttractMoverCoin = new Dictionary<int, int>();
            public long coinAttractRedirects, coinAttractFreezes, coinAttractLocalKeeps, coinAttractSwitches;
            public long coinAttractRoomUnknown, coinAttractTargetClears, coinAttractCacheResets;
        }
        private readonly CoinAttractLocalState coinAttractLocalState = new CoinAttractLocalState();
        private long coinAttractErrors;

        private void InstallCoinAttractHook(Harmony harmony)
        {
            try
            {
                MethodInfo update = AccessTools.Method(typeof(PickupMover), "Update");
                if (update == null) { coinAttractErrors++; LogBoth("Coin attract hook missing PickupMover.Update"); return; }
                harmony.Patch(update, postfix: new HarmonyMethod(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoinAttractPostfix")));
            }
            catch (Exception e)
            {
                coinAttractErrors++;
                LogBoth("Coin attract hook failed: " + e.Message);
            }
        }

        // mover 与 CurrencyPickup 在同一个 GameObject 上（原生 LootEngine 就是这样取的），
        // 用 instanceId 缓存，postfix 每帧不做 GetComponent 之外的查找。
        private bool CoinAttractCoinFor(PickupMover mover, out uint coinId)
        {
            coinId = 0u;
            int key = mover.GetInstanceID();
            int cached;
            if (coinAttractLocalState.coinAttractMoverCoin.TryGetValue(key, out cached))
            {
                if (cached <= 0) return false;
                coinId = (uint)cached;
                return true;
            }
            WorldCoin known;
            if (coinAttractLocalState.coinAttractMoverCoin.Count > CoinAttractCacheLimit) { coinAttractLocalState.coinAttractMoverCoin.Clear(); coinAttractLocalState.coinAttractCacheResets++; }
            CurrencyPickup pickup = mover.GetComponent<CurrencyPickup>();
            if (pickup == null) { coinAttractLocalState.coinAttractMoverCoin[key] = 0; return false; }
            uint id;
            if (!currencyState.coinIdByObject.TryGetValue(pickup.GetInstanceID(), out id) || !currencyState.worldCoins.TryGetValue(id, out known))
            {
                // Do not negative-cache unregistered CurrencyPickups: they may be registered later.
                return false;
            }
            if (!PersonalCoinRules.ShouldAttractToRemote(known.isMeta, known.personalOwnerSlot))
            {
                coinAttractLocalState.coinAttractMoverCoin[key] = 0;
                return false;
            }
            coinAttractLocalState.coinAttractMoverCoin[key] = unchecked((int)id);
            coinId = id;
            return true;
        }

        private static RoomHandler CoinAttractRoomAt(Vector2 position)
        {
            try
            {
                if (!GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null) return null;
                return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor));
            }
            catch (Exception) { return null; }
        }

        // A remote avatar cannot itself trigger native collection on the host.
        // Once this coin times out or desyncs, let the native mover finish it.
        // Do not let the nearest-slot picker immediately reacquire the same target.
        private static void ReleaseHostCoinAttract(WorldCoin coin, float now)
        {
            coin.attractSlot = -1;
            coin.remoteAttractReleased = true;
            coin.poseRepairUntil = now + CoinSpawnResendWindowSeconds;
        }

        internal static void CoinAttractPostfix(PickupMover __instance)
        {
            EtgMultiplayerPlugin plugin = null;
            try
            {
                plugin = Instance;
                if (plugin == null || !plugin.sessionStarted) return;
                if (!plugin.hosting && !plugin.IsClient) return;
                if (plugin.remotePlayers.Count == 0) return;
                if (__instance == null || __instance.specRigidbody == null) return;
                uint coinId;
                if (!plugin.CoinAttractCoinFor(__instance, out coinId)) return;
                WorldCoin coin;
                if (!plugin.currencyState.worldCoins.TryGetValue(coinId, out coin)) return;
                if (!PersonalCoinRules.ShouldAttractToRemote(coin.isMeta, coin.personalOwnerSlot)) return;
                if (coin.phase != CoinPhaseGrounded || coin.pickup == null) return;
                float now = Time.unscaledTime;
                if (plugin.hosting)
                {
                    if (coin.remoteAttractReleased) return;
                    if (coin.remoteAttractUntil > 0f && now >= coin.remoteAttractUntil)
                    {
                        ReleaseHostCoinAttract(coin, now);
                        return;
                    }
                }
                else if (now < coin.poseRepairUntil)
                {
                    __instance.specRigidbody.Velocity = Vector2.zero;
                    return;
                }
                Vector2 nativeVelocity = __instance.specRigidbody.Velocity;
                // 原生本帧没在动（房未清/未落地/玩家不可用）⇒ 不新增任何战斗中行为。
                if (nativeVelocity.sqrMagnitude < 0.01f) return;
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PrimaryPlayer == null) return;
                Vector2 coinPos = coin.pickup.transform.position;
                int localSlot = plugin.IsClient ? plugin.mySlot : 0;
                PlayerController local = gm.PrimaryPlayer;
                bool hasLocal = !plugin.IsCoopDown(localSlot);
                Vector2 localPos = hasLocal ? local.CenterPosition : Vector2.zero;
                int frame = Time.frameCount;
                if (plugin.coinAttractSnapshot.TryBeginSnapshot(frame, plugin.coinAttractLocalState.coinAttractSnapshotFloor != coin.floor))
                {
                    plugin.coinAttractLocalState.coinAttractSnapshotFloor = coin.floor;
                    int count = 0;
                    foreach (KeyValuePair<int, Peer> pair in plugin.remotePlayers)
                    {
                        Peer peer = pair.Value;
                        if (peer == null || peer.assignedSlot < 0) continue;
                        if (!peer.hasPos || peer.floor != coin.floor) continue;
                        if (now - peer.poseUpdatedAt > CoinAttractPoseFreshSeconds) continue;
                        if (plugin.IsCoopDown(peer.assignedSlot)) continue;
                        if (count >= CoinAttractMaxCandidates) break;
                        coinAttractScratch[count].slot = peer.assignedSlot;
                        coinAttractScratch[count].position = peer.netPos;
                        count++;
                    }
                    plugin.coinAttractLocalState.coinAttractSnapshotCount = count;
                }
                int candidateCount = plugin.coinAttractLocalState.coinAttractSnapshotCount;
                int chosen;
                bool keepCurrent = false;
                if (coin.attractSlot >= 0)
                {
                    Vector2 curPos = Vector2.zero;
                    bool curValid = false;
                    if (coin.attractSlot == localSlot)
                    {
                        if (hasLocal) { curPos = localPos; curValid = true; }
                    }
                    else
                    {
                        for (int i = 0; i < candidateCount; i++)
                        {
                            if (coinAttractScratch[i].slot == coin.attractSlot)
                            {
                                curPos = coinAttractScratch[i].position;
                                curValid = true;
                                break;
                            }
                        }
                    }
                    if (curValid && ((curPos - coinPos).sqrMagnitude <= CoinAttractCloseLockDistSq
                        || (now - coin.attractSince) < CoinAttractDwellSeconds))
                    {
                        keepCurrent = true;
                    }
                }
                if (keepCurrent)
                    chosen = coin.attractSlot;
                else
                    chosen = PickCoinAttractSlot(coinPos, localSlot, hasLocal, localPos, coin.attractSlot,
                        coinAttractScratch, candidateCount, CoinAttractSwitchMargin);
                if (chosen < 0) { coin.attractSlot = -1; return; }
                if (chosen == localSlot)
                {
                    if (coin.attractSlot != localSlot)
                    {
                        coin.attractSlot = localSlot;
                        coin.attractSince = now;
                    }
                    plugin.coinAttractLocalState.coinAttractLocalKeeps++;
                    return;
                }
                Peer target;
                if (!plugin.remotePlayers.TryGetValue(chosen, out target) || target == null) { coin.attractSlot = -1; return; }
                // One deadline across target switches, close locks and cross-room freezes.
                if (plugin.hosting && coin.remoteAttractUntil == 0f)
                    coin.remoteAttractUntil = now + CoinAttractHostLeaseSeconds;
                RoomHandler coinRoom = CoinAttractRoomAt(coinPos);
                RoomHandler remoteRoom = target.remoteOccupiedRoom;
                if (remoteRoom == null) remoteRoom = CoinAttractRoomAt(target.netPos);
                if (coinRoom == null || remoteRoom == null) plugin.coinAttractLocalState.coinAttractRoomUnknown++;
                if (coinRoom != null && remoteRoom != null && !ReferenceEquals(coinRoom, remoteRoom))
                {
                    // 目标在别的房间：原地冻结，既不跨房漂移，也不让本端 magnet 把它偷吸走。
                    __instance.specRigidbody.Velocity = Vector2.zero;
                    if (coin.attractSlot != chosen)
                    {
                        coin.attractSlot = chosen;
                        coin.attractSince = now;
                        plugin.coinAttractLocalState.coinAttractSwitches++;
                    }
                    plugin.coinAttractLocalState.coinAttractFreezes++;
                    return;
                }
                Vector2 direction = (Vector2)target.netPos - coinPos;
                if (direction.sqrMagnitude < 0.0001f)
                {
                    __instance.specRigidbody.Velocity = Vector2.zero;
                    return;
                }
                if (coin.attractSlot != chosen)
                {
                    coin.attractSlot = chosen;
                    coin.attractSince = now;
                    plugin.coinAttractLocalState.coinAttractSwitches++;
                    if (plugin.coinAttractLocalState.coinAttractSwitches <= CoinAttractLogLimit)
                        plugin.LogBoth("COIN-ATTRACT coin=" + coin.coinId + " slot=" + chosen
                            + " mode=redirect dRemote=" + direction.magnitude.ToString("F1")
                            + " poseAge=" + (now - target.poseUpdatedAt).ToString("F2")
                            + " live=" + coinPos);
                }
                __instance.specRigidbody.Velocity = direction.normalized * nativeVelocity.magnitude;
                plugin.coinAttractLocalState.coinAttractRedirects++;
            }
            catch (Exception e)
            {
                if (plugin != null && plugin.coinAttractErrors < 4)
                {
                    plugin.coinAttractErrors++;
                    try { plugin.LogBoth("Coin attract postfix failed: " + e.Message); } catch (Exception) { }
                }
            }
        }

        // 有界维护（≤64 币/帧、零每帧分配）：远端消失/异层/姿势陈旧时清掉该币的吸引槽。
        // 由 TickCurrency 调用，保证 hotfix 不会因为远端目标失效而永远冻结一枚币。
        private void TickCoinAttract(float now)
        {
            if (currencyState.worldCoins.Count == 0) return;
            if (coinAttractLocalState.coinAttractMoverCoin.Count > CoinAttractCacheLimit)
            {
                coinAttractLocalState.coinAttractMoverCoin.Clear();
                coinAttractLocalState.coinAttractCacheResets++;
            }
            int localSlot = IsClient ? mySlot : 0;
            bool localAlive = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.PrimaryPlayer != null && !IsCoopDown(localSlot);
            int examined = 0;
            foreach (KeyValuePair<uint, WorldCoin> pair in currencyState.worldCoins)
            {
                if (++examined > CoinAttractTickBudget) break;
                WorldCoin coin = pair.Value;
                if (coin.attractSlot < 0) continue;
                if (coin.phase != CoinPhaseGrounded || coin.pickup == null) { coin.attractSlot = -1; continue; }
                if (coin.attractSlot == localSlot)
                {
                    if (!localAlive)
                    {
                        coin.attractSlot = -1;
                        coinAttractLocalState.coinAttractTargetClears++;
                    }
                    continue;
                }
                Peer peer;
                if (!remotePlayers.TryGetValue(coin.attractSlot, out peer) || peer == null || !peer.hasPos
                    || peer.floor != coin.floor
                    || now - peer.poseUpdatedAt > CoinAttractPoseFreshSeconds
                    || IsCoopDown(coin.attractSlot))
                {
                    coin.attractSlot = -1;
                    coinAttractLocalState.coinAttractTargetClears++;
                }
            }
        }
    }
}
