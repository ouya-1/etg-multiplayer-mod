using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IBeholsterProjectilePort
    {
        // Beholster projectile adapter. NetworkProjectile and EnemyState stay private here.
        private readonly BeholsterProjectileSources beholsterProjectileSources = new BeholsterProjectileSources();
        private const byte BeholsterOverrideProjectileKind = 3;

        ushort IBeholsterProjectilePort.WireGun(int localId) { return ToWireGunId(localId); }
        ushort IBeholsterProjectilePort.LocalGun(ushort wireId) { return FromWireGunId(wireId); }

        private Projectile ResolveBeholsterProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state == null || state.kind != BeholsterOverrideProjectileKind || state.module != 0) return null;
            AIActor source = owner != null && owner.actor != null ? owner.actor : ResolveEnemyTemplate(state.owner);
            if (!IsBeholsterChildActor(source)) return null;
            return beholsterProjectileSources.ResolveOverride(source, state.template, state.variant,
                BeholsterChildTentacles, NoRemoteGun, this);
        }

        private void AttachBeholsterProjectileSources(AIActor actor)
        {
            if (!sessionStarted || !hosting || IsClient) return;
            int owner;
            if (!TryFindEnemyActor(actor, out owner)) return;
            if (!IsBeholsterChildActor(actor)) return;
            beholsterProjectileSources.Attach(actor, owner, BeholsterChildTentacles, NoRemoteGun, this);
        }

        void IBeholsterProjectilePort.Capture(BeholsterTentacleController tentacle, byte index, Projectile shot)
        {
            if (!sessionStarted || !hosting || IsClient || shot == null) return;
            if (shot.GetComponent<BeamController>() != null || localPlayerShots.ContainsKey(shot)
                || projectilesState.hostProjectileIds.ContainsKey(shot) || projectilesState.remoteProjectileIds.ContainsKey(shot)) return;
            Gun gun = tentacle != null ? tentacle.Gun : null;
            int owner;
            if (!beholsterProjectileSources.TryGetOwner(gun, out owner)) return;
            if (tentacle.OverrideProjectile != null && ProjectileMatches(tentacle.OverrideProjectile, shot, false))
            {
                ushort wireId = ToWireGunId(gun.PickupObjectId);
                if (wireId == NoRemoteGun) return;
                RegisterHostProjectile(shot, owner, BeholsterOverrideProjectileKind, wireId, 0, index);
                NoteBeholsterProjectileCapture(gun, shot);
                return;
            }
            for (int matchMode = 0; matchMode < 2; matchMode++)
            {
                NetworkProjectile description = DescribeGunShot(gun, shot, matchMode, false);
                if (description == null) continue;
                RegisterHostProjectile(shot, owner, description.kind, description.template,
                    description.module, description.variant);
                NoteBeholsterProjectileCapture(gun, shot);
                return;
            }
        }

        private void NoteBeholsterProjectileCapture(Gun gun, Projectile shot)
        {
            int number;
            if (!beholsterProjectileSources.TryCountCapture(out number)) return;
            uint id;
            projectilesState.hostProjectileIds.TryGetValue(shot, out id);
            LogBoth("BEHOLSTER-PROJECTILE captured id=" + id + " gun=" + gun.PickupObjectId
                + " name=" + shot.name + " logs=" + number);
        }

        private void ReleaseBeholsterProjectileSources(int actorInstanceId)
        {
            beholsterProjectileSources.Release(actorInstanceId);
        }

        private void ClearBeholsterProjectileSources()
        {
            beholsterProjectileSources.Clear();
        }
        // End Beholster projectile adapter.

        private NetworkProjectile RentClientNetworkProjectile()
        {
            return projectilesState.clientProjectileStatePool.Count > 0 ? projectilesState.clientProjectileStatePool.Pop() : new NetworkProjectile();
        }

        private void ReturnClientNetworkProjectile(NetworkProjectile state)
        {
            if (state == null || !IsClient) return;
            uint id = state.id;
            if (projectilesState.remoteProjectiles.ContainsKey(id) || projectilesState.pendingProjectiles.ContainsKey(id)
                || projectilesState.preparedProjectiles.ContainsKey(id) || projectilesState.hostProjectiles.ContainsKey(id))
                return;
            state.ResetForPool();
            if (projectilesState.clientProjectileStatePool.Count < MaxPooledNetworkProjectiles)
                projectilesState.clientProjectileStatePool.Push(state);
        }

        private void AdvanceReplicaPresentationClock()
        {
            if (legacyReplicaClock)
            {
                if (!projectilesState.replicaClockLogged) { projectilesState.replicaClockLogged = true; LogBoth("REPLICA-CLOCK legacy=1"); }
                projectilesState.replicaPresentationTime = Time.unscaledTime - ProjectileMotionHistory.Delay;
                return;
            }
            float real = Time.unscaledTime;
            if (!IsFinite(real)) return;
            float goal = real - ProjectileMotionHistory.Delay;
            if (projectilesState.replicaPresentationTime < 0f || projectilesState.replicaPresentationTime > goal + 1f)
            {
                projectilesState.replicaPresentationTime = goal;
                return;
            }
            if (!(BraveTime.DeltaTime > 0f)) return;
            if (Math.Abs(projectilesState.replicaPresentationTime - goal) > 1f)
            {
                projectilesState.replicaPresentationTime = goal;
                return;
            }
            float gap = goal - projectilesState.replicaPresentationTime;
            if (gap <= 0f) { projectilesState.replicaPresentationTime = goal; return; }
            float delta = BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f;
            if (!IsFinite(delta) || delta < 0f) delta = 0f;
            if (delta > gap) delta = gap;
            float rate = gap > 0.25f ? 2f : 1.15f;
            float step = delta * rate;
            projectilesState.replicaPresentationTime += step > gap ? gap : step;
        }

        private void ReplicaStarveObserve(int starved, float maxAge)
        {
            float now = Time.unscaledTime;
            if (starved > 0)
            {
                projectilesState.replicaStarveFrames++;
                if (maxAge > projectilesState.replicaStarveMaxAge) projectilesState.replicaStarveMaxAge = maxAge;
                if (projectilesState.replicaStarveActive) return;
                projectilesState.replicaStarveActive = true; projectilesState.replicaStarveSince = now; projectilesState.replicaStarveEvents++;
                if (projectilesState.replicaStarveLogs < 300)
                {
                    projectilesState.replicaStarveLogs++;
                    LogBoth("REPLICA-STARVE begin t=" + now + " starved=" + starved
                        + " ageMs=" + Mathf.RoundToInt(maxAge * 1000f)
                        + " scale=" + Time.timeScale);
                }
                return;
            }
            if (!projectilesState.replicaStarveActive) return;
            projectilesState.replicaStarveActive = false;
            if (projectilesState.replicaStarveLogs < 300)
            {
                projectilesState.replicaStarveLogs++;
                LogBoth("REPLICA-STARVE end t=" + now
                    + " durMs=" + Mathf.RoundToInt((now - projectilesState.replicaStarveSince) * 1000f)
                    + " maxAgeMs=" + Mathf.RoundToInt(projectilesState.replicaStarveMaxAge * 1000f)
                    + " coalesced=" + projectilesState.replicaStarveCoalesced
                    + " events=" + projectilesState.replicaStarveEvents + " frames=" + projectilesState.replicaStarveFrames);
            }
            projectilesState.replicaStarveMaxAge = 0f; projectilesState.replicaStarveCoalesced = 0;
        }

        private int ComparePendingProjectiles(uint left, uint right)
        {
            NetworkProjectile a, b;
            bool hasA = projectilesState.pendingProjectiles.TryGetValue(left, out a);
            bool hasB = projectilesState.pendingProjectiles.TryGetValue(right, out b);
            if (!hasA || !hasB) return hasA ? -1 : hasB ? 1 : left.CompareTo(right);
            int order = a.receivedAt.CompareTo(b.receivedAt);
            return order != 0 ? order : left.CompareTo(right);
        }

        private void TickRemoteProjectiles()
        {
            TickMeduziProjectileVisuals();
            if (!CanCreateEnemyDummies() || projectilesState.remoteProjectileTickActive) return;
            projectilesState.remoteProjectileTickActive = true;
            try
            {
                // #248：先处理组账本（prepare/commit/释放），再走普通 pending。
                TickBirthGroups();
                List<uint> queued = projectilesState.scratchPendingProjectileIds;
                foreach (uint id in projectilesState.pendingProjectiles.Keys) queued.Add(id);
                if (queued.Count > 1)
                {
                    if (projectilesState.pendingProjectileOrder == null) projectilesState.pendingProjectileOrder = ComparePendingProjectiles;
                    queued.Sort(projectilesState.pendingProjectileOrder);
                }
                // P1 pin：容量/TTL/主循环一律按"非组 pending 数"计；held 成员由组账本处理。
                int nonGroupPending = projectilesState.pendingProjectiles.Count - projectilesState.birthGroupLedger.HeldInPendingCount;
                if (nonGroupPending < 0) nonGroupPending = 0;
                int ordinaryProcessed = 0;
                for (int i = 0; i < queued.Count && ordinaryProcessed < PendingProjectilePolicy.PendingCapacity; i++)
                {
                    NetworkProjectile state;
                    if (!projectilesState.pendingProjectiles.TryGetValue(queued[i], out state)) continue;
                    if (state.birthGroupKey != 0u || projectilesState.preparedProjectiles.ContainsKey(state.id)) continue;
                    ordinaryProcessed++;
                    if (state.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > PendingProjectileExpirySeconds) { projectilesState.pendingProjectiles.Remove(state.id); ReturnClientNetworkProjectile(state); continue; }
                    // R5 (plan 8.2.3/8.2.6): a snapshot refresh must not extend
                    // the life of a spawn whose template never arrived.  The
                    // window is measured from the first sighting and ends with
                    // an explicit record, so no invisible dangerous bullet can
                    // stay pending forever.
                    EnemyState owner;
                    enemyStates.TryGetValue(state.owner, out owner);
                    bool templateResolved = ResolveProjectilePrefab(state, owner) != null;
                    if (!templateResolved && owner != null && owner.actor != null)
                        templateResolved = ResolveProjectilePrefab(state, null) != null;
                    // The prefab alone cannot spawn a corpse. Keep missing frames on
                    // the same first-sighting deadline and capacity as missing prefabs.
                    if (templateResolved && state.kind == CorpseProjectileKind)
                        templateResolved = ResolveCorpseCollection(state, owner) != null;
                    PendingProjectilePolicy.Decision decision = PendingProjectilePolicy.Decide(templateResolved,
                        Time.unscaledTime - state.receivedAt, nonGroupPending);
                    if (decision == PendingProjectilePolicy.Decision.DropTemplateMissing)
                    {
                        projectilesState.pendingProjectiles.Remove(state.id);
                        projectilesState.pendingProjectileTemplateDrops++;
                        // 陷阱家族的 owner 不是敌人 id：它没有"实体 guid 描述符"可要，
                        // 别把它塞进 `missingEnemyIds` 让权威端去查一个不存在的敌人。
                        if (!IsTrapOwner(state.owner)) missingEnemyIds.Add(state.owner);
                        else projectilesState.trapBulletIndexMisses++;
                        ReturnClientNetworkProjectile(state);
                        continue;
                    }
                    if (decision == PendingProjectilePolicy.Decision.DropOverflow)
                    {
                        projectilesState.pendingProjectiles.Remove(state.id);
                        projectilesState.pendingProjectileOverflowDrops++;
                        ReturnClientNetworkProjectile(state);
                        continue;
                    }
                    if (!templateResolved) { projectilesState.pendingProjectileTemplateRetries++; continue; }
                    // Unresolved templates spend no native creation slot. Refusal
                    // preserves the original arrival time and the latest sample.
                    if (CreateRemoteProjectile(state))
                    {
                        projectilesState.pendingProjectiles.Remove(state.id);
                        // #70 momus-70b: count the recovery HERE, after the create really materialized,
                        // not at snapshot decode time.
                        if (projectilesState.lateCreateProjectileIds.Remove(state.id)) projectilesState.RecordLateCreateRecovery();
                    }
                }
                List<uint> expired = projectilesState.scratchExpiredProjectileIds;
                foreach (NetworkProjectile state in projectilesState.remoteProjectiles.Values) projectilesState.scratchRemoteProjectileStates.Add(state);
                float nativeDelta = BraveTime.DeltaTime;
                int starvedNow = 0;
                float starvedMaxAge = 0f;
                foreach (NetworkProjectile state in projectilesState.scratchRemoteProjectileStates)
                {
                    NetworkProjectile current;
                    if (!projectilesState.remoteProjectiles.TryGetValue(state.id, out current) || !ReferenceEquals(current, state)) continue;
                    float silence = state.AdvanceSilence(nativeDelta, Time.frameCount);
                    if (state.projectile == null || (state.motion.Count < 1 && silence > PendingProjectileExpirySeconds)
                        || silence > RemoteProjectileExpirySeconds)
                    { expired.Add(state.id); continue; }
                    ApplyProjectileVisual(state, nativeDelta);
                    Projectile projectile = state.projectile;
                    TickRemoteProjectilePresentation(projectile, nativeDelta);
                    if (projectile == null || !projectilesState.remoteProjectiles.TryGetValue(state.id, out current)
                        || !ReferenceEquals(current, state)) continue;
                    if (state.committedFrame == Time.frameCount) continue;
                    // #13: Client optimistic reflection prediction (Hitstop / Flying / timeout rollback).
                    if (state.reflectionPrediction.Active
                        && TickClientReflectionPrediction(state, projectile, Time.unscaledTime, nativeDelta))
                        continue;
                    if (replicaStarveDiag)
                    {
                        float newest = state.motion.NewestTime;
                        float age = newest < 0f ? 0f : projectilesState.replicaPresentationTime - newest;
                        if (age > 0.002f)
                        {
                            starvedNow++;
                            if (age > starvedMaxAge) starvedMaxAge = age;
                        }
                        if (state.motion.coalescedArrivals != 0)
                        {
                            projectilesState.replicaStarveCoalesced += state.motion.coalescedArrivals;
                            state.motion.coalescedArrivals = 0;
                        }
                    }
                    float x, y, z;
                    Vector2 target;
                    byte sampleMode = SourceSampleClock.ModeHold;
                    if (!SourceClock.Legacy && state.motion.Count > 0)
                    {
                        // #246 共享取样合同（两通道一致）：表现钟按 BraveTime.DeltaTime 推进（本地 hit-stop
                        // 停钟）；历史覆盖内插值，超过最新样本有界外推，超限 HOLD 不再前进。
                        // 二次对照（ETGM_REPLICA_LEGACY_CLOCK=1）：查询用墙钟；默认按游戏时间推进。
                        float sampleDelay = ProjectileMotionHistory.Delay;
                        if ((state.flags & 0x40) != 0
                            || (state.reflectionLeaseNativeSource.HasValue && state.reflectionLeaseNativeSource.Value))
                            sampleDelay = Tier0ReflectionPresentationDelay();
                        if (legacyReplicaClock) state.clock.Align(Time.unscaledTime - sampleDelay);
                        else state.clock.Advance(Time.unscaledTime - sampleDelay,
                            nativeDelta > 0f ? Time.unscaledDeltaTime : 0f, Time.frameCount);
                        sampleMode = state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                            state.velocity.x, state.velocity.y, out x, out y, out z);
                        SourceClockCountMode(sampleMode);
                        SourceClockTraceRecord(0, state.owner, state.id, state.sourceMillis, state.lastPacket,
                            state.clock.DisplayTime, sampleMode, state.flags);
                        target = new Vector2(x, y);
                    }
                    else
                    {
                        target = state.motion.TrySample(projectilesState.replicaPresentationTime, out x, out y, out z)
                            ? new Vector2(x, y) : (Vector2)state.position;
                    }
                    if (state.reflectionPrediction.Phase == ClientReflectionPredictionPhase.Converging)
                    {
                        target += state.reflectionPrediction.VisualOffset;
                    }
                    if (visualOnlyReplicas)
                    {
                        // Visual-only: the same sampled target, written straight into the
                        // transform. No physics step, no swept collision, no native movement.
                        Vector3 placed = projectile.transform.position;
                        placed.x = target.x;
                        placed.y = target.y;
                        projectile.transform.position = placed;
                        state.clientSnapped = false;
                        state.clientHasPendingSample = false;
                        continue;
                    }
                    // #23：单帧修正限速。冻结/断包恢复时，目标可能一次领先好几个帧；原来直接
                    // 用「(target - pos) / dt」会把它写成一次瞬移。这里把单帧位移限制在
                    // 「历史平均速度 × dt × 2」以内，余量在随后几帧里按同样上限追上，
                    // 正常运动（误差 < 一半）完全不受影响。
                    if (!SourceClock.Legacy)
                    {
                        // #246：回正同样有界——单帧位移 ≤ max(recentSpeed×dt×2, 0.02px)，余量后续帧追，
                        // 不一次补完；SOURCE_RELOCATED 帧豁免一次。
                        if (state.relocateFrame) state.relocateFrame = false;
                        else if (replicaJumpCap)
                        {
                            float tx = target.x, ty = target.y;
                            // #279：#246 回正限速改为表现钟实例内的 distance-ring 长帧拆分预算。
                            state.clock.ClampCorrection(ref tx, ref ty,
                                projectile.transform.position.x, projectile.transform.position.y,
                                state.motion.RecentSpeed(), nativeDelta > 0f ? Time.unscaledDeltaTime : 0f, state.velocity.magnitude);
                            target = new Vector2(tx, ty);
                        }
                    }
                    else if (replicaJumpCap && state.motion.Count >= 3)
                    {
                        Vector2 here = projectile.transform.position;
                        float recent = state.motion.RecentSpeed();
                        float limit = recent * nativeDelta * 2f;
                        if (!(limit > 0.02f)) limit = 0.02f;
                        Vector2 delta = target - here;
                        float distance = delta.magnitude;
                        if (distance > limit) target = here + delta * (limit / distance);
                    }
                    Vector2 hereNow = projectile.transform.position;
                    if (IsFinite(nativeDelta) && nativeDelta > 0.0001f)
                    {
                        float queryTime = !SourceClock.Legacy ? state.clock.DisplayTime : projectilesState.replicaPresentationTime;
                        Vector2 expected = hereNow + state.clientSmoothVel * nativeDelta;
                        float corrSq = (expected - target).sqrMagnitude;
                        bool sampleReached = state.clientHasPendingSample && queryTime >= state.clientPendingSampleTime;
                        if (corrSq > 0.0016f && corrSq < 2.25f)
                        {
                            DrawSmoothing.Corrected(projectile, expected, target);
                            if (sampleReached)
                            {
                                state.clientHasPendingSample = false;
                                state.clientSnapped = false;
                            }
                        }
                        else if (sampleReached)
                        {
                            state.clientHasPendingSample = false;
                            state.clientSnapped = false;
                        }
                    }
                    // Use the native step for swept collision, including slow motion
                    // and pause. Do not teleport/reinitialize to repair prediction drift.
                    if (IsFinite(nativeDelta) && nativeDelta > 0f)
                    {
                        Vector2 vel = (target - hereNow) / nativeDelta;
                        projectile.specRigidbody.Velocity = vel;
                        state.clientSmoothVel = Vector2.Lerp(state.clientSmoothVel, vel, 0.5f);
                    }
                    else
                    {
                        projectile.specRigidbody.Velocity = Vector2.zero;
                    }
                }
                if (replicaStarveDiag) ReplicaStarveObserve(starvedNow, starvedMaxAge);
                foreach (uint id in expired) DestroyRemoteProjectile(id, false);
            }
            finally
            {
                projectilesState.scratchPendingProjectileIds.Clear();
                projectilesState.scratchExpiredProjectileIds.Clear();
                projectilesState.scratchRemoteProjectileStates.Clear();
                projectilesState.remoteProjectileTickActive = false;
            }
        }

        // A shared actor collapses multiple IDs into one index entry. On count mismatch
        // or an invalid hit, preserve first-match order and Unity null equality.
        private bool ScanProjectileOwner(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (entry.Value.actor == actor && (!sessionStarted || entry.Value.floor == hostFloorCounter))
                { id = entry.Key; return true; }
            id = -1;
            return false;
        }

        // Bank and Beholster override templates are named by the live or terminal enemy GUID.
        private string ResourceGuidFor(int ownerId)
        {
            EnemyState state;
            if (enemyStates.TryGetValue(ownerId, out state) && !string.IsNullOrEmpty(state.guid)) return state.guid;
            string terminal = DeadEnemyGuid(ownerId);
            if (!string.IsNullOrEmpty(terminal)) return terminal;
            return null;
        }

        private bool ResolveResourceKey(NetworkProjectile state, out ProjectileResourceKey key)
        {
            if (state.kind == CorpseProjectileKind
                || (IsTrapOwner(state.owner) && (state.kind == RoomChallengeProjectileKind || state.kind == ForgeHammerProjectileKind)))
            { key = default(ProjectileResourceKey); return false; }
            bool needsGuid = state.kind == 0 || state.kind == BeholsterOverrideProjectileKind;
            string guid = needsGuid ? ResourceGuidFor(state.owner) : null;
            if (needsGuid && string.IsNullOrEmpty(guid)) { key = default(ProjectileResourceKey); return false; }
            ProjectileResourceKey candidate = new ProjectileResourceKey(guid, state.template, state.kind,
                state.module, state.variant);
            ProjectileResourceKey indexed;
            if (projectilesState.ownerResourceKeys.TryGetValue(state.owner, out indexed) && indexed.Equals(candidate))
            {
                key = indexed;
                return true;
            }
            if (projectilesState.ownerResourceKeys.Count >= OwnerResourceIndexCapacity && !projectilesState.ownerResourceKeys.ContainsKey(state.owner))
            {
                // Bounded: the association index is an optimisation, never the
                // identity.  Dropping the oldest alias cannot change resolution.
                int count = 0;
                foreach (int owner in projectilesState.ownerResourceKeys.Keys)
                {
                    projectilesState.scratchResourceOwners[count++] = owner;
                    if (count == projectilesState.scratchResourceOwners.Length) break;
                }
                for (int i = 0; i < count; i++) projectilesState.ownerResourceKeys.Remove(projectilesState.scratchResourceOwners[i]);
            }
            projectilesState.ownerResourceKeys[state.owner] = candidate;
            projectilesState.SampleOwnerIndex();
            key = candidate;
            return true;
        }

        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state.kind == CorpseProjectileKind)
            {
                KilledEnemiesBecomeProjectileModifier modifier = FullStarModifier();
                return modifier != null ? modifier.BaseProjectile : null;
            }
            if (IsTrapOwner(state.owner) && state.kind == RoomChallengeProjectileKind)
                return ResolveRoomChallengeProjectile(state);
            if (IsTrapOwner(state.owner) && state.kind == ForgeHammerProjectileKind)
                return ResolveForgeHammerProjectilePrefab(state);
            ProjectileResourceKey cacheKey;
            bool named = ResolveResourceKey(state, out cacheKey);
            Projectile cached;
            if (named && projectilesState.enemyBulletTemplates.TryGetValue(cacheKey, out cached) && cached != null) return cached;
            // 陷阱/建筑类炮塔的弹丸（owner 家族 + 32 位内容指纹）。放在敌人那一路**之后**：
            // 万一真有敌人拿到 `0xFFFF` 这个 id，它自己的 bank 解析先跑，只有解析不出来才落到这里。
            if (IsTrapOwner(state.owner))
            {
                Projectile trapPrefab = LookupTrapBulletPrefab(state);
                if (trapPrefab == null && EnsureTrapBulletIndex()) trapPrefab = LookupTrapBulletPrefab(state);
                if (trapPrefab == null) projectilesState.trapBulletIndexMisses++;
                return trapPrefab;
            }
            if (state.kind == 0)
            {
                // The owner's live actor is the fast path; when it is gone the same
                // bullet bank is reachable from the enemy *prefab* the guid names, so a
                // late projectile resolves its real template without reviving the owner
                // or running any AI (plan 8.2 step 3).
                AIActor bankSource = owner != null && owner.actor != null ? owner.actor : ResolveEnemyTemplate(state.owner);
                if (bankSource == null) return null;
                AIBulletBank bank = bankSource.bulletBank;
                if (bank == null || state.template >= bank.Bullets.Count) return null;
                GameObject prefab = bank.Bullets[state.template].BulletObject;
                if (prefab != null) return BankProjectileComponent(prefab);
                Gun gun = bankSource.aiShooter != null ? bankSource.aiShooter.EquippedGun : null;
                return gun != null ? gun.DefaultModule.projectiles[0] : null;
            }
            if (state.kind == BeholsterOverrideProjectileKind)
            {
                Projectile overridePrefab = ResolveBeholsterProjectilePrefab(state, owner);
                if (overridePrefab == null) return null;
                if (owner == null || owner.actor == null)
                {
                    // Glitch DoubleBeholster duplicates tentacles. Select the same prefab
                    // the authority selected, not whichever duplicate Unity enumerated first.
                    NetworkProjectile sourceState;
                    if (projectilesState.hostProjectiles.TryGetValue(state.id, out sourceState))
                        RememberBulletTemplate(sourceState, overridePrefab);
                }
                return overridePrefab;
            }
            return ResolvePlayerShotPrefab(state);
        }

        private AIActor ResolveEnemyTemplate(int ownerId)
        {
            string guid = null;
            EnemyState state;
            if (enemyStates.TryGetValue(ownerId, out state) && !string.IsNullOrEmpty(state.guid)) guid = state.guid;
            if (guid == null) guid = DeadEnemyGuid(ownerId);
            if (guid == null) return null;
            AIActor cached;
            if (projectilesState.enemyTemplateCache.TryGetValue(guid, out cached)) return cached;
            AIActor prefab = null;
            try { prefab = ResolveEnemyResourcePrefab(guid); } catch { }
            if (prefab == null) return null;
            projectilesState.enemyTemplateCache[guid] = prefab;
            return prefab;
        }

        // Both the native object and the network state can be reissued inside Start.
        // A pool boundary also removes the watch/range without necessarily firing OnDestruction.
        private bool ReplicaBorrowCurrent(NetworkProjectile state, uint id, uint generation, Projectile projectile, bool staged)
        {
            if (state.replicaGeneration != generation || state.id != id || !ReferenceEquals(state.projectile, projectile))
                return false;
            var states = staged ? projectilesState.preparedProjectiles : projectilesState.remoteProjectiles;
            var ids = staged ? projectilesState.preparedProjectileIds : projectilesState.remoteProjectileIds;
            NetworkProjectile current;
            uint mapped;
            if (!states.TryGetValue(id, out current) || !ReferenceEquals(current, state)) return false;
            bool paired = ids.TryGetValue(projectile, out mapped) && mapped == id;
            if (paired && projectile != null && projectilesState.watchedProjectiles.Contains(projectile)
                && projectilesState.replicaRangeOverrides.ContainsKey(projectile)) return true;

            // Unlink only this stale pair. Never destroy, restart or reset the next borrow.
            states.Remove(id);
            if (paired) ids.Remove(projectile);
            state.projectile = null;
            return false;
        }

        private bool CreateRemoteProjectile(NetworkProjectile state)
        {
            return CreateRemoteProjectileCore(state, false);
        }

        private static Vector2 InitialRemoteProjectileVelocity(NetworkProjectile state, Vector3 position)
        {
            if (!(BraveTime.DeltaTime > 0f) || !(Time.timeScale > 0f)) return Vector2.zero;
            Vector2 velocity = state.velocity / Time.timeScale;
            float nextX = position.x + velocity.x * BraveTime.DeltaTime;
            float nextY = position.y + velocity.y * BraveTime.DeltaTime;
            if (!SourceClock.Legacy && replicaJumpCap)
                state.clock.ClampCorrection(ref nextX, ref nextY, position.x, position.y,
                    state.motion.RecentSpeed(), Time.unscaledDeltaTime, state.velocity.magnitude);
            return new Vector2(nextX - position.x, nextY - position.y) / BraveTime.DeltaTime;
        }

        // #248 F3：创建路径核心；staged=true 时创建后隐藏、写 prepared 表（不进 live），
        // staged=false 逐字保持现行行为。调用方随后按组账本 prepare/commit。
        private bool CreateRemoteProjectileCore(NetworkProjectile state, bool staged)
        {
            if (auditNoReplicaCreation) return true;
            if (projectilesState.removedProjectileIds.Contains(state.id))
            {
                projectilesState.RecordCreateTombstoneSkip();
                return true;
            }
            // Alive-set convergence (plan V-6 / user ruling #7) does not change this path,
            // and must not: the bullet's own snapshot carries everything that decides
            // whether it can hit a player - damage, damageTypes and the collidesWithPlayer
            // flag are written from `state` further down, independently of the owner - so
            // an enemy bullet still damages the local player with its owner's replica
            // absent, out of scope, or already removed.
            //
            // What convergence changes is how often the owner is missing at all.  The trim
            // stops poses for an out-of-scope enemy, and the client side of that
            // (EnemyReplicaParked) deliberately keeps such a replica - and its guid - alive
            // instead of expiring it, so ResourceGuidFor keeps naming the template.  The
            // owner-absent branches below are therefore reached for the same reasons they
            // always were (a genuinely removed owner, or an owner this client never
            // replicated), not because a live enemy went quiet.  missingEnemyIds.Add stays
            // the recovery of last resort: it asks the authority for the definition only
            // when neither the live state, the terminal descriptor nor the resource cache
            // can name a template.
            EnemyState owner;
            bool liveOwner = enemyStates.TryGetValue(state.owner, out owner) && owner.actor != null;
            bool corpse = state.kind == CorpseProjectileKind;
            tk2dSpriteCollectionData corpseAtlas = null;
            if (corpse)
            {
                liveOwner = false;
                corpseAtlas = ResolveCorpseCollection(state, owner);
                if (corpseAtlas == null)
                {
                    if (!IsTrapOwner(state.owner) && ResourceGuidFor(state.owner) == null) missingEnemyIds.Add(state.owner);
                    if (staged) ReleaseBirthGroupMember(state, true);
                    return false;
                }
            }
            Projectile prefab = null;
            bool fromTerminalCache = false;
            if (liveOwner) prefab = ResolveProjectilePrefab(state, owner);
            if (prefab == null)
            {
                // No live actor: resolve from the owner's guid descriptor (a removed
                // owner keeps its terminal slot), then from the template cache.  The
                // first late bullet of a dead owner is exactly the case the old code
                // lost, because the cache could only be filled by a *successful*
                // earlier create (R1 preserved FAIL T03-02).
                prefab = ResolveProjectilePrefab(state, null);
            }
            if (prefab == null)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(state, out key) || !projectilesState.enemyBulletTemplates.TryGetValue(key, out prefab)
                    || prefab == null)
                {
                    // 陷阱家族的 owner 不是敌人 id（见 `TrapOwnerFamily`）：没有实体描述符可要。
                    if (IsTrapOwner(state.owner)) projectilesState.trapBulletIndexMisses++;
                    else missingEnemyIds.Add(state.owner);
                    if (staged) ReleaseBirthGroupMember(state, true);
                    return false;
                }
                fromTerminalCache = true;
            }
            double createStarted = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (!workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, createStarted))
            {
                workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassProjectile);
                if (staged) projectilesState.captureLedger.DeferCreation();
                return false;
            }
            if (fromTerminalCache || !liveOwner) projectilesState.deadOwnerBulletSpawns++;
            workGovernor.Enter(FrameWorkGovernor.PhaseCreate, createStarted);
            GameObject go = null;
            uint spawnId = state.id, generation = 0;
            Projectile borrowed = null;
            try
            {
                if (projectilesState.remoteProjectiles.ContainsKey(state.id)) DestroyRemoteProjectile(state.id, false);
                float spawnX, spawnY, spawnZ;
                Vector3 spawnPosition = state.motion.TrySample(projectilesState.replicaPresentationTime,
                    out spawnX, out spawnY, out spawnZ) ? new Vector3(spawnX, spawnY, spawnZ) : state.position;
                if (!SourceClock.Legacy && state.motion.Count > 0)
                {
                    state.clock.Align(SourceClock.InitialDisplayTime(projectilesState.replicaPresentationTime, Time.unscaledTime));
                    state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                        state.velocity.x, state.velocity.y, out spawnX, out spawnY, out spawnZ);
                    spawnPosition = new Vector3(spawnX, spawnY, spawnZ);
                }
                // Issue #25 / g178: the fourth argument is `ignoresPools`
                // (decompiled/SpawnManager.cs:233).  Passing `true` forced a raw
                // Instantiate for every replica, which is the per-bullet allocation the
                // dense-barrage budget could not absorb.  `false` routes the borrow
                // through the pool the game already owns; a resource the engine never
                // pooled still gets a real creation, so this is reuse where reuse
                // exists rather than a claim that `false` alone pools anything.
                //
                // #323: `false` is only safe for a prefab whose Start tolerates the state
                // order the pool imposes.  `PoolManager.Spawn` broadcasts `OnSpawned`
                // inside this call (decompiled/PathologicalGames/SpawnPool.cs:230,246),
                // the native `Projectile.OnSpawned` calls the virtual Start right there
                // (decompiled/Projectile.cs:2871), and only then does this method write
                // Owner/Shooter (:1866-1875) and the damage/collision fields (:1876-1882).
                // A subclass Start cannot be proven owner-null safe - the worst case reads
                // `base.Owner.transform` (decompiled/RobotechProjectile.cs:106) and threw
                // the 11 NullReferenceExceptions of window native-89-20261025-092617.
                // The engine's own rule for those prefabs is the deferred pair in
                // `AIBulletBank`: raw Instantiate + a manual `OnSpawned` after the owner is
                // set (decompiled/AIBulletBank.cs:327-333,341-352).  Replicas follow the
                // same contract; plain Projectile keeps the #25 pool borrow unchanged.
                bool deferredReplicaInit = corpse || PrefabNeedsDeferredReplicaInit(prefab);
                spawningRemoteProjectileReplica++;
                try
                {
                    go = SpawnManager.SpawnProjectile(prefab.gameObject, spawnPosition,
                        Quaternion.Euler(0f, 0f, state.angle), deferredReplicaInit);
                }
                finally
                {
                    spawningRemoteProjectileReplica--;
                }
                Projectile projectile = go != null ? go.GetComponent<Projectile>() : null;
                if (projectile == null)
                {
                    if (go != null) UnityEngine.Object.Destroy(go);
                    return false;
                }
                // A re-issued object may still carry the previous network id's identity
                // (mapping and reflection projection), so retire that before native
                // consumers see it and the new shot keeps its own initialization contract.
                ForgetReusedProjectileIdentity(projectile, state.id);
                RestoreProjectileRange(projectile);
                // Raw instantiation skipped the pool prefix. Retire the old borrow before
                // installing the new identity and destruction watcher, not inside Start.
                if (deferredReplicaInit) NetworkProjectileReused(projectile);
                CapturePooledVisualBaseline(projectile);
                RememberBulletTemplate(state, prefab);
                // Register before native initialization, so failure can retire the
                // exact projection rather than leave an untracked dangerous object.
                state.createdAt = Time.unscaledTime;
                Vector2 nativeVelocity = BraveTime.DeltaTime > 0f && Time.timeScale > 0f
                    ? state.velocity / Time.timeScale : Vector2.zero;
                Vector2 initialVelocity = staged
                    ? nativeVelocity
                    : InitialRemoteProjectileVelocity(state, spawnPosition);
                state.clientSmoothVel = initialVelocity;
                state.clientSnapped = false;
                state.clientHasPendingSample = false;
                state.clientPendingSampleTime = 0f;
                state.clientVisualAngle = state.angle;
                state.clientVisualAngleInit = true;
                state.visualPrimed = false;
                state.appliedStoppingTrail = false;
                state.projectile = projectile;
                state.loopBlocked = null;
                if (staged)
                {
                    // 准备期不进 live 映射（§22.1①）；反射投影延后到 commit（§19.3-R3）。
                    projectilesState.preparedProjectiles[state.id] = state;
                    projectilesState.preparedProjectileIds[projectile] = state.id;
                }
                else
                {
                    projectilesState.remoteProjectiles[state.id] = state;
                    projectilesState.remoteProjectileIds[projectile] = state.id;
                    RememberClientReflectionProjection(projectile, state.id);
                }
                if (!corpse && IsTrapOwner(state.owner) && state.kind != RoomChallengeProjectileKind && state.kind != ForgeHammerProjectileKind)
                {
                    // 陷阱家族复制体都计入 materialize 计数（[env-vis trap] 的 hostShots/replicaTotal
                    // 关系式保持成立）；但只有 bank 类（炮塔/LotJ/四柱）才更新炮塔 authority 窗口：
                    // 机关模块弹不是炮塔开火，不能把它的 fail-open 抑制门撑开（#73 D6 修订）。
                    projectilesState.clientTrapReplicas++;
                    if (TrapBulletKindOf(TrapBulletHash(state)) == TrapBulletKindModule)
                        projectilesState.clientTrapModuleReplicas++;
                    else
                        projectilesState.ObserveTrapAuthority();
                }
                if (!staged)
                {
                    // 首显计时点在 commit（§19.4-6），prepare 阶段不记。
                    if (state.receivedAt > 0f) PerfDangerSpawn((state.createdAt - state.receivedAt) * 1000.0);
                    PerfRemoteProjectileSpawn();
                }
                // F1: a dead owner provides neither an actor nor a rigidbody.
                // The old code still read owner.actor.specRigidbody here and
                // threw after the object already existed.  Owner-independent
                // initialisation keeps the network damage, collision flags and
                // the removal path authoritative; only the owner links are
                // absent, exactly like a natively ownerless projectile.
                if (liveOwner)
                {
                    projectile.Owner = owner.actor;
                    projectile.Shooter = owner.actor.specRigidbody;
                }
                else
                {
                    projectile.Owner = null;
                    projectile.Shooter = null;
                }
                projectile.baseData.damage = state.damage;
                projectile.damageTypes = state.damageTypes;
                if (!deferredReplicaInit) ExtendReplicaRange(projectile, pendingSpawn: false);
                projectile.baseData.speed = nativeVelocity.magnitude;
                projectile.collidesWithPlayer = (state.flags & 2) != 0;
                if (corpse)
                {
                    projectile.sprite.SetSprite(corpseAtlas, state.spriteId);
                    projectile.shouldRotate = true;
                }
                else ApplyBelloProjectileOwner(state);
                projectile.collidesWithEnemies = false;
                projectile.collidesWithProjectiles = false;
                WatchProjectile(projectile);
                borrowed = projectile;
                generation = unchecked(++state.replicaGeneration);
                if (deferredReplicaInit)
                {
                    // #323 deferred-init replicas: seed the subclass state that Start cannot
                    // derive without a shooter, then let the native OnSpawned run the virtual
                    // Start the same way the engine does for these prefabs
                    // (decompiled/AIBulletBank.cs:349-352).  Owner/Shooter/damage/collision
                    // were written above, so this is the first and only Start.
                    SeedReplicaSubclassState(state, projectile, spawnPosition, liveOwner);
                    spawningRemoteProjectileReplica++;
                    try
                    {
                        ExtendReplicaRange(projectile);
                        projectile.OnSpawned();
                    }
                    finally
                    {
                        spawningRemoteProjectileReplica--;
                    }
                }
                else
                {
                    projectile.Start();
                }
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                // OnSpawned skips Start for a disabled prefab (Projectile.cs:2869).
                // A disabled object may instead have retired inside the callback.
                if (deferredReplicaInit && !projectile.enabled)
                {
                    projectile.Start();
                    if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                }
                if (auditNoReplicaProjectile) projectile.enabled = false;
                if (auditNoReplicaRender)
                {
                    go.GetComponentsInChildren<Renderer>(true, projectilesState.scratchProjectileRenderers);
                    for (int i = 0; i < projectilesState.scratchProjectileRenderers.Count; i++) projectilesState.scratchProjectileRenderers[i].enabled = false;
                    projectilesState.scratchProjectileRenderers.Clear();
                }
                if ((auditNoReplicaProjectile || auditNoReplicaAnimator || auditNoReplicaRender
                    || auditNoReplicaRigidbody) && !auditLogged)
                {
                    auditLogged = true;
                    LogBoth("REPLICA-AUDIT noProjectile=" + (auditNoReplicaProjectile ? 1 : 0)
                        + " noAnimator=" + (auditNoReplicaAnimator ? 1 : 0)
                        + " noRender=" + (auditNoReplicaRender ? 1 : 0)
                        + " noRigidbody=" + (auditNoReplicaRigidbody ? 1 : 0) + " applied to a client replica");
                }
                // g179: record exactly the components this replica turns off, so the retire
                // path can restore only those.  A component the prefab ships disabled is
                // skipped and never listed, so a parked object keeps the shape it was
                // borrowed in instead of having every disabled component switched on.
                List<MonoBehaviour> disabled = BeginDisabledComponentTracking(projectile);
                go.GetComponentsInChildren<MonoBehaviour>(true, projectilesState.scratchProjectileBehaviours);
                for (int index = 0; index < projectilesState.scratchProjectileBehaviours.Count; index++)
                {
                    MonoBehaviour behavior = projectilesState.scratchProjectileBehaviours[index];
                    if (!(behavior is Projectile) && !(behavior is SpeculativeRigidbody)
                        && !(behavior is tk2dBaseSprite) && behavior.enabled)
                    {
                        behavior.enabled = false;
                        if (disabled != null) disabled.Add(behavior);
                    }
                }
                if (auditNoReplicaAnimator)
                    for (int index = 0; index < projectilesState.scratchProjectileBehaviours.Count; index++)
                        if (projectilesState.scratchProjectileBehaviours[index] is tk2dSpriteAnimator) projectilesState.scratchProjectileBehaviours[index].enabled = false;
                projectilesState.scratchProjectileBehaviours.Clear();
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                if (!staged) StartRemoteProjectilePresentation(projectile);
                if (staged)
                {
                    // P2 pin：上面的 g179 组件禁用/跟踪块照常执行（tracked 列表留退役恢复）；
                    // 这里只做 F4 额外隐藏（renderer/collider/物理/projectile.enabled），跳过正常启用段。
                    ApplyPreparedHide(state, projectile, go);
                    return ReplicaBorrowCurrent(state, spawnId, generation, projectile, true);
                }
                int replicaIgnoreMask = CollisionMask.LayerToMask(
                    CollisionLayer.HighObstacle, CollisionLayer.LowObstacle, CollisionLayer.EnemyCollider, CollisionLayer.EnemyHitBox);
                if (!projectile.collidesWithPlayer)
                    replicaIgnoreMask |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
                AddTrackedCollisionLayerIgnoreOverride(projectile, replicaIgnoreMask);
                projectile.UpdateCollisionMask();
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, false)) return false;
                projectile.specRigidbody.enabled = true;
                projectile.specRigidbody.CollideWithTileMap = false;
                projectile.specRigidbody.Reinitialize();
                // #13: O(1) reflection projection registration & immediate Tier-0 LeaseQuery prefetch.
                RememberClientReflectionProjection(projectile, state.id);
                ApplyProjectileVisual(state);
                if (projectile.IsReflectedBySword)
                {
                    PrefetchTier0Reflection(state, projectile);
                    if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, false)) return false;
                }
                if (auditNoReplicaRigidbody)
                {
                    projectile.specRigidbody.enabled = false;
                    go.GetComponentsInChildren<Collider>(true, projectilesState.scratchProjectileColliders);
                    for (int i = 0; i < projectilesState.scratchProjectileColliders.Count; i++) projectilesState.scratchProjectileColliders[i].enabled = false;
                    projectilesState.scratchProjectileColliders.Clear();
                }
                projectile.specRigidbody.Velocity = visualOnlyReplicas ? Vector2.zero : initialVelocity;
                state.committedFrame = Time.frameCount;
                if (visualOnlyReplicas)
                {
                    projectile.specRigidbody.enabled = false;
                    projectilesState.scratchProjectileRigidbodies.Clear();
                    go.GetComponentsInChildren<Rigidbody2D>(true, projectilesState.scratchProjectileRigidbodies);
                    for (int i = 0; i < projectilesState.scratchProjectileRigidbodies.Count; i++)
                        if (projectilesState.scratchProjectileRigidbodies[i] != null) projectilesState.scratchProjectileRigidbodies[i].simulated = false;
                    projectilesState.scratchProjectileRigidbodies.Clear();
                    projectile.enabled = false;
                }
                return true;
            }
            catch (Exception e)
            {
                projectilesState.projectileCreationFailures++;
                if (!ReferenceEquals(borrowed, null)
                    && !ReplicaBorrowCurrent(state, spawnId, generation, borrowed, staged)) return false;
                RestoreProjectileRange(state.projectile);
                LogBoth("Remote projectile " + state.id + " initialisation failed; destroying the half-created object: "
                    + e.GetType().Name + " " + e.Message);
                if (staged)
                {
                    // prepare 失败：不写永久墓碑/不 QueueContact/不登记租约（§19.3-F4/F3）；
                    // F4 隐藏项先恢复，半初始化对象按既有"原生状态未知"口径销毁、不归还池。
                    projectilesState.preparedProjectiles.Remove(state.id);
                    if (!ReferenceEquals(state.projectile, null))
                    {
                        projectilesState.preparedProjectileIds.Remove(state.projectile);
                        ForgetPooledProjectileState(state.projectile);
                    }
                    AbandonPreparedHideState(state.id, state.projectile);
                    if (go != null) UnityEngine.Object.Destroy(go);
                    state.projectile = null;
                    projectilesState.captureLedger.RecordPrepareFailure();
                    return false;
                }
                NetworkProjectile current;
                if (projectilesState.remoteProjectiles.TryGetValue(state.id, out current) && ReferenceEquals(current, state))
                {
                    // A half-initialised object must never go back to the pool: its native
                    // state is unknown (Start already threw), so it is destroyed rather
                    // than parked for a later borrow.  This is the one retire path that
                    // deliberately bypasses the pool.
                    if (!ReferenceEquals(state.projectile, null))
                    {
                        StopRemoteProjectilePresentation(state.projectile, false, 0);
                        projectilesState.remoteProjectileIds.Remove(state.projectile);
                        ForgetPooledProjectileState(state.projectile);
                    }
                    projectilesState.remoteProjectiles.Remove(state.id);
                    if (!ReferenceEquals(state.projectile, null))
                        UnityEngine.Object.Destroy(state.projectile.gameObject);
                }
                else if (go != null) UnityEngine.Object.Destroy(go);
                return false;
            }
            finally
            {
                double finished = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                workGovernor.Exit(finished);
                workGovernor.SettleProjectileCreate(finished - createStarted);
            }
        }

        // #323: may this prefab be handed to the engine pool at all?  `Projectile.Start`
        // itself is owner-null safe (decompiled/Projectile.cs:698-843 only `is`-tests and
        // null guards), a subclass override is not provably so - the worst case dereferences
        // `base.Owner.transform` with a null owner (decompiled/RobotechProjectile.cs:106),
        // which is exactly the client crash this ticket fixes.  The engine's own answer for
        // such prefabs is `BulletScriptSettings.preventPooling` + a manual OnSpawned after
        // the owner exists (decompiled/AIBulletBank.cs:327-333,341-352); replicas reuse the
        // same predicate instead of inventing a second rule.
        private static bool PrefabNeedsDeferredReplicaInit(Projectile prefab)
        {
            if (prefab == null) return false;
            if (prefab.BulletScriptSettings != null && prefab.BulletScriptSettings.preventPooling) return true;
            return HasCustomStart(prefab.GetType());
        }

        private static bool HasCustomStart(Type type)
        {
            if (type == null || type == typeof(Projectile)) return false;
            bool cached;
            if (customStartTypes.TryGetValue(type, out cached)) return cached;
            MethodInfo start = type.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            customStartTypeReflections++;
            bool custom = start != null && start.DeclaringType != typeof(Projectile);
            customStartTypes[type] = custom;
            return custom;
        }

        // #323: an ownerless replica cannot use `RobotechProjectile.Start`'s owner branches
        // (it would read `base.Owner.transform`, decompiled/RobotechProjectile.cs:106); the
        // native way to give such a robotech bullet a heading is `initialOverrideTargetPoint`
        // (decompiled/RobotechProjectile.cs:76-80).  `SpawnProjModifier` seeds it as
        // "spawn position + 10 units along the spawn angle" right after the spawn
        // (decompiled/SpawnProjModifier.cs:304-308); the replica uses the same arithmetic so
        // the native Start takes the override branch and never touches a null owner.  Local
        // initial state only: no wire, no host path.
        private static void SeedReplicaSubclassState(NetworkProjectile state, Projectile projectile,
            Vector3 spawnPosition, bool liveOwner)
        {
            if (liveOwner || projectile == null || state == null) return;
            RobotechProjectile robotech = projectile as RobotechProjectile;
            if (robotech == null || robotech.initialOverrideTargetPoint.HasValue) return;
            Vector3 aim = Quaternion.Euler(0f, 0f, state.angle) * Vector3.right;
            robotech.initialOverrideTargetPoint =
                new Vector2(spawnPosition.x + aim.x * 10f, spawnPosition.y + aim.y * 10f);
        }

        private static bool EqualLoopCollider(tk2dSpriteDefinition a, tk2dSpriteDefinition b)
        {
            if (a.colliderType != b.colliderType ||
                a.colliderSmoothSphereCollisions != b.colliderSmoothSphereCollisions) return false;
            var x = a.colliderVertices;
            var y = b.colliderVertices;
            if (x == null || y == null) return x == y;
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; ++i)
                if (!((x[i] - y[i]).sqrMagnitude <= 1e-8f)) return false;
            return true;
        }

        private static LoopFrames ClassifyLoop(tk2dSpriteAnimationClip clip)
        {
            if (clip == null || clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.Loop ||
                !(clip.fps > 0f) || float.IsInfinity(clip.fps) ||
                clip.frames == null || clip.frames.Length < 2) return null;
            LoopFrames result = new LoopFrames();
            tk2dSpriteDefinition first = null;
            for (int i = 0; i < clip.frames.Length; ++i)
            {
                var f = clip.frames[i];
                if (f == null || f.triggerEvent || !string.IsNullOrEmpty(f.eventAudio) ||
                    !string.IsNullOrEmpty(f.eventVfx) || f.spriteCollection == null) return null;
                if (i == 0) result.collection = f.spriteCollection;
                if (result.collection != f.spriteCollection) return null;
                var defs = result.collection.spriteDefinitions;
                if (defs == null || f.spriteId < 0 || f.spriteId >= defs.Length ||
                    f.spriteId > ushort.MaxValue || defs[f.spriteId] == null) return null;
                if (i == 0) first = defs[f.spriteId];
                // Require invariant colliders even for bodies that rotate their colliders.
                else if (!EqualLoopCollider(first, defs[f.spriteId])) return null;
                // Require unique spriteId per frame so every authoritative spriteId maps to an unambiguous phase index.
                if (result.indices.ContainsKey(f.spriteId)) return null;
                result.indices.Add(f.spriteId, i);
            }
            return result;
        }

        internal sealed partial class NetworkProjectile
        {
            // Lazy once per borrow, reset at both host and replica assignment.
            internal bool? loopBlocked;

            // ResetForPool clears the active references. Retain only the numeric
            // storage, initialized lazily and fully overwritten on every reuse.
            private RemoteProjectileCollision impactScratch;
            private RemoteProjectileExplosion explosionScratch;

            internal void SetTerminalImpact(Vector2 contact, Vector2 normal)
            {
                if (impactScratch == null) impactScratch = new RemoteProjectileCollision();
                impactScratch.x = contact.x;
                impactScratch.y = contact.y;
                impactScratch.normalX = normal.x;
                impactScratch.normalY = normal.y;
                terminalCollision = impactScratch;
            }

            internal void SetTerminalExplosion(Vector2 position, Vector2 sourceNormal)
            {
                if (explosionScratch == null) explosionScratch = new RemoteProjectileExplosion();
                explosionScratch.position = position;
                explosionScratch.sourceNormal = sourceNormal;
                terminalExplosion = explosionScratch;
            }
        }

        private static tk2dSpriteAnimationClip FindLoop(NetworkProjectile state, int id, bool host, out int index)
        {
            index = 0;
            Projectile p = state.projectile;
            if (p == null) return null;
            var sprite = p.sprite;
            var animator = p.spriteAnimator;
            if (sprite == null || sprite.Collection == null || animator == null) return null;
            if (animator.Library == null || animator.DefaultClipId < 0 ||
                animator.Library.clips == null || animator.DefaultClipId >= animator.Library.clips.Length) return null;
            var defaultClip = animator.Library.clips[animator.DefaultClipId];
            if (defaultClip == null) return null;
            if (host && (!animator.enabled || !animator.Playing || animator.CurrentClip != defaultClip || sprite.spriteId != id)) return null;
            var clip = defaultClip;
            LoopFrames frames;
            if (!loopCache.TryGetValue(clip, out frames))
            {
                if (loopCache.Count >= 512) return null;
                frames = ClassifyLoop(clip);
                loopCache.Add(clip, frames);
            }
            if (frames == null || frames.collection != sprite.Collection || !frames.indices.TryGetValue(id, out index))
                return null;
            if (!state.loopBlocked.HasValue)
                state.loopBlocked = p.GetComponent("ChallengeFriendlyFire") != null || p.GetComponent("CoopPastDuel") != null;
            return state.loopBlocked.Value ? null : clip;
        }

        private static tk2dSpriteAnimationClip HostLoop(NetworkProjectile state)
        {
            int index;
            return FindLoop(state, state.spriteId, true, out index);
        }

        private static bool LoopSpriteDirty(NetworkProjectile state, bool drift, float now)
        {
            var clip = HostLoop(state);
            if (clip != state.hostLoopAnchor) return true;
            if (state.spriteId == state.hostAnchorSpriteId) return false;
            if (clip == null || drift || !loopCache[clip].indices.ContainsKey(state.hostAnchorSpriteId)) return true;
            if (!state.hostConfirmSend && now < state.hostKeepaliveAt) ++hostLoopAnimSuppressedResends;
            return false;
        }

        private static void AcceptLoopSnapshot(NetworkProjectile state, ushort spriteId)
        {
            var p = state.projectile;
            // Pending records need the requested frame for atlas resolution. For
            // live replicas validate before changing either the anchor or tk2d.
            if (state.kind == CorpseProjectileKind && p != null
                && (p.sprite == null || !MatchesCorpseSprite(p.sprite.Collection, TrapBulletHash(state), spriteId))) return;
            state.loopAnimElapsed = 0f;
            if (state.spriteId != spriteId) state.clientLoopClip = null;
            state.spriteId = spriteId;
            if (p != null && p.sprite != null && p.sprite.Collection != null)
            {
                if (state.kind == CorpseProjectileKind)
                    p.sprite.spriteId = spriteId;
                else if (p.sprite.Collection.spriteDefinitions != null && spriteId < p.sprite.Collection.spriteDefinitions.Length)
                    p.sprite.spriteId = spriteId;
            }
        }

        private static void ApplyLoopSprite(NetworkProjectile state, float dt)
        {
            var p = state.projectile;
            if (state.kind == CorpseProjectileKind)
            {
                if (p != null && p.sprite != null && p.sprite.spriteId != state.spriteId
                    && MatchesCorpseSprite(p.sprite.Collection, TrapBulletHash(state), state.spriteId))
                    p.sprite.spriteId = state.spriteId;
                return;
            }
            int anchor;
            var clip = FindLoop(state, state.spriteId, false, out anchor);
            int id = state.spriteId;
            if (clip == null || clip != state.clientLoopClip) state.loopAnimElapsed = 0f;
            state.clientLoopClip = clip;
            if (clip != null)
            {
                if (dt > 0f) state.loopAnimElapsed += dt;
                int idx = (anchor + (int)(state.loopAnimElapsed * clip.fps)) % clip.frames.Length;
                id = clip.frames[idx].spriteId;
            }
            if (p.sprite.Collection.spriteDefinitions != null && id < p.sprite.Collection.spriteDefinitions.Length &&
                p.sprite.spriteId != id) p.sprite.spriteId = id;
        }
        // End loop visuals.

        private void ApplyProjectilePlayerCollision(NetworkProjectile state, Projectile projectile)
        {
            bool predicting = state.reflectionPrediction.Predicting;
            bool collides = !predicting && (state.flags & 2) != 0;
            if (projectile.collidesWithPlayer == collides) return;
            projectile.collidesWithPlayer = collides;
            // Pool-lifetime ignores must never be installed for a temporary prediction.
            if (!collides && !predicting)
                AddTrackedCollisionLayerIgnoreOverride(projectile,
                    CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox));
            projectile.UpdateCollisionMask();
        }

        private void ApplyProjectileVisual(NetworkProjectile state, float loopDelta = 0f)
        {
            Projectile projectile = state.projectile;
            if (projectile == null) return;
            bool primed = state.visualPrimed;
            if (!primed || ((state.flags ^ state.appliedFlags) & 0x40) != 0)
                projectile.IsReflectedBySword = (state.flags & 0x40) != 0
                    || ProjectileReflectionAgunimNative.IsReflectable(projectile);
            if (!primed || state.appliedDamage != state.damage)
            {
                projectile.baseData.damage = state.damage;
                state.appliedDamage = state.damage;
            }
            if (!primed || state.appliedDamageTypes != state.damageTypes)
            {
                projectile.damageTypes = state.damageTypes;
                state.appliedDamageTypes = state.damageTypes;
            }
            ApplyProjectilePlayerCollision(state, projectile);
            if (state.reflection != null) ApplyProjectileReflectionComponents(state);
            ApplyMeduziProjectileVisual(state.id, projectile);
            if (hosting) CaptureMeduziProjectileVisual(state.id, projectile);
            if ((state.flags & 0x10) != 0)
            {
                ProjectileTrailRendererController trailController = projectile.TrailRendererController;
                if (trailController != null && trailController.customTrailRenderer != null)
                {
                    if (!state.appliedStoppingTrail)
                    {
                        trailController.isStopping = true;
                        state.appliedStoppingTrail = true;
                    }
                    if (!primed || state.appliedStoppingTrailLifetime != state.stoppingTrailLifetime)
                    {
                        trailController.customTrailRenderer.lifeTime = state.stoppingTrailLifetime;
                        state.appliedStoppingTrailLifetime = state.stoppingTrailLifetime;
                    }
                    bool emit = (state.flags & 0x20) != 0;
                    if (!primed || ((state.appliedFlags & 0x20) != 0) != emit)
                        trailController.customTrailRenderer.emit = emit;
                }
            }
            if (projectile.sprite == null || projectile.sprite.Collection == null)
            {
                state.appliedFlags = state.flags;
                state.visualPrimed = true;
                return;
            }
            float visualAngle = state.angle;
            if (state.clientVisualAngleInit)
            {
                float diff = (state.angle - state.clientVisualAngle) % 360f;
                if (diff > 180f) diff -= 360f;
                else if (diff < -180f) diff += 360f;
                if (diff > 90f || diff < -90f || (diff > -0.01f && diff < 0.01f))
                    visualAngle = state.angle;
                else
                    visualAngle = state.clientVisualAngle + diff * 0.35f;
            }
            state.clientVisualAngle = visualAngle;
            state.clientVisualAngleInit = true;
            if (!primed || Mathf.Abs(visualAngle - state.appliedAngle) > 0.001f)
            {
                projectile.transform.rotation = Quaternion.Euler(0f, 0f, visualAngle);
                state.appliedAngle = visualAngle;
            }
            ApplyLoopSprite(state, loopDelta);

            if (!primed || state.appliedScale.x != state.scale.x || state.appliedScale.y != state.scale.y)
            {
                projectile.sprite.scale = new Vector3(state.scale.x, state.scale.y, 1f);
                state.appliedScale = state.scale;
            }
            bool flipX = (state.flags & 4) != 0;
            if (!primed || projectile.sprite.FlipX != flipX) projectile.sprite.FlipX = flipX;
            bool flipY = (state.flags & 8) != 0;
            if (!primed || projectile.sprite.FlipY != flipY) projectile.sprite.FlipY = flipY;
            if ((state.flags & 1) != 0 && !projectile.IsBlackBullet) projectile.BecomeBlackBullet();
            else if ((state.flags & 1) == 0 && projectile.IsBlackBullet) projectile.ReturnFromBlackBullet();
            state.appliedFlags = state.flags;
            state.visualPrimed = true;
        }

        private void HandleProjectileRemove(byte[] packet)
        {
            if (packet[6] == 1 && (packet.Length == 28 || packet.Length == 44))
            {
                uint id = BitConverter.ToUInt32(packet, 8);
                NetworkProjectile state;
                if (!projectilesState.remoteProjectiles.TryGetValue(id, out state)
                    && !projectilesState.pendingProjectiles.TryGetValue(id, out state)
                    && !projectilesState.preparedProjectiles.TryGetValue(id, out state)) state = null;
                if (state != null && (packet[7] & 56) != 0)
                {
                    state.SetTerminalImpact(
                        new Vector2(BitConverter.ToSingle(packet, 12), BitConverter.ToSingle(packet, 16)),
                        new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24)));
                }
                if (state != null && packet.Length == 44)
                {
                    state.SetTerminalExplosion(
                        new Vector2(BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32)),
                        new Vector2(BitConverter.ToSingle(packet, 36), BitConverter.ToSingle(packet, 40)));
                }
            }
            for (int i = 0; i < packet[6]; i++)
                DestroyRemoteProjectile(BitConverter.ToUInt32(packet, 8 + i * 4), true, packet[7]);
        }

        private void DestroyRemoteProjectile(uint id, bool tombstone, byte terminalEffects = 0)
        {
            NetworkProjectile state;
            NetworkProjectile pending = null;
            NetworkProjectile prepared = null;
            bool known = projectilesState.remoteProjectiles.TryGetValue(id, out state)
                || projectilesState.pendingProjectiles.TryGetValue(id, out pending)
                || projectilesState.preparedProjectiles.TryGetValue(id, out prepared);
            if (tombstone)
            {
                // #920：可靠 remove 是生命周期终点，未知 id 也入墓碑；已结束短命弹不再危险补首显。
                // 保留已有纯终点效果/投影退休路径，不恢复权威活体；集合沿用楼层/会话清理。
                projectilesState.removedProjectileIds.Add(id);
                if (!known) projectilesState.RecordUnknownRemoval();
                if (pending != null && pending.birthGroupKey != 0u)
                    projectilesState.birthGroupLedger.NoteReleased(pending.birthGroupKey, id, Time.unscaledTime);
                else if (prepared != null)
                {
                    projectilesState.birthGroupLedger.NoteCommitTombstoned(prepared.birthGroupKey, id, Time.unscaledTime);
                    ReplayPreparedRemoteProjectileTerminal(id, prepared, terminalEffects);
                    AbandonPreparedProjectile(prepared, false);
                }
            }
            RetireMineFlayerTrail(id);
            ForgetMeduziProjectileVisual(id);
            projectilesState.pendingProjectiles.Remove(id);
            if (!known || !projectilesState.remoteProjectiles.TryGetValue(id, out state))
            {
                ReturnClientNetworkProjectile(pending);
                return;
            }
            if (state.createdAt > 0f) PerfDangerTerminal((Time.unscaledTime - state.createdAt) * 1000.0);
            // Retire the reflection identity while the mapping is still readable:
            // the host did tell us about this projectile, so it must remain a
            // retired projection instead of becoming locally authoritative.
            RememberClientReflectionProjection(state.projectile, id);
            if (!ReferenceEquals(state.projectile, null)) projectilesState.remoteProjectileIds.Remove(state.projectile);
            // Issue #25 / g178: hand the object back to the engine pool instead of
            // destroying it.  SpawnManager.Despawn broadcasts OnDespawned (so the native
            // Projectile.OnDespawned -> Cleanup runs and the object is deactivated and
            // parked) and returns false for anything the engine never pooled, in which
            // case the real Destroy below still runs unchanged.
            // The disabled-component state this mod wrote is put back *before* the object
            // is parked, so the pool only ever holds a clean object and the next borrow
            // starts from the prefab's own state rather than the previous shot's.
            if (state.reflectionPrediction.Active)
                AbortClientReflectionPrediction(state, "destroyed");
            Projectile retired = state.projectile;
            if (retired != null)
            {
                retired.LastReflectedSlashId = 0;
                retired.IsReflectedBySword = false;
                if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                    retired.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
                projectilesState.watchedProjectiles.Remove(retired);
            }
            DrawSmoothing.Clear(retired);
            StopRemoteProjectilePresentation(retired, tombstone, terminalEffects);
            RestoreProjectileRange(retired);
            RestoreReusedComponentState(retired);
            if (retired != null && !TryReturnProjectileToPool(retired))
                UnityEngine.Object.Destroy(retired.gameObject);
            projectilesState.remoteProjectiles.Remove(id);
            ReturnClientNetworkProjectile(state);
        }

        // #70: bounded "removal before create" markers. The capacity + 2s deadline keep a long
        // session from growing the set; a recovered id is removed immediately, and a stale marker is
        // pruned lazily so it can never suppress an unrelated later create.
        private void RememberLateCreateProjectile(uint id)
        {
            projectilesState.RecordUnknownRemoval();
            PruneLateCreateProjectiles();
            float existing;
            if (projectilesState.lateCreateProjectileIds.TryGetValue(id, out existing))
            {
                // #70 momus-70b: a repeated unknown remove for the same id only refreshes the deadline;
                // re-enqueueing it would break the queue's deadline order and leave duplicate entries.
                projectilesState.lateCreateProjectileIds[id] = Time.unscaledTime + LateCreateProjectileSeconds;
                return;
            }
            // Strict capacity: dequeue until one entry really leaves the map, so stale/duplicate queue
            // entries can never let the set grow past LateCreateProjectileCapacity.
            while (projectilesState.lateCreateProjectileIds.Count >= LateCreateProjectileCapacity
                && projectilesState.lateCreateProjectileOrder.Count > 0)
            {
                uint oldest = projectilesState.lateCreateProjectileOrder.Dequeue();
                if (projectilesState.lateCreateProjectileIds.Remove(oldest)) projectilesState.RecordLateCreateExpiry();
            }
            projectilesState.lateCreateProjectileIds[id] = Time.unscaledTime + LateCreateProjectileSeconds;
            projectilesState.lateCreateProjectileOrder.Enqueue(id);
        }

        private void PruneLateCreateProjectiles()
        {
            if (projectilesState.lateCreateProjectileOrder.Count == 0) return;
            float now = Time.unscaledTime;
            while (projectilesState.lateCreateProjectileOrder.Count > 0)
            {
                uint head = projectilesState.lateCreateProjectileOrder.Peek();
                float deadline;
                if (!projectilesState.lateCreateProjectileIds.TryGetValue(head, out deadline))
                {
                    projectilesState.lateCreateProjectileOrder.Dequeue();
                    continue;
                }
                if (deadline > now) break;
                projectilesState.lateCreateProjectileOrder.Dequeue();
                projectilesState.lateCreateProjectileIds.Remove(head);
                projectilesState.RecordLateCreateExpiry();
            }
        }

        // #70: the tombstone/late-create counts, read by the native probe through the same reflection
        // call bridge every other mod-side counter uses (only called when evidence is written).
        internal static string ProjectileTombstoneCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return null;
            return "tombstoneSkips=" + inst.projectilesState.captureLedger.TombstoneSkips
                + ";createTombstoneSkips=" + inst.projectilesState.projectileCreateTombstoneSkips
                + ";unknownRemovals=" + inst.projectilesState.projectileUnknownRemovals
                + ";lateCreateAttempted=" + inst.projectilesState.captureLedger.LateCreateAttempts
                + ";lateCreateRecovered=" + inst.projectilesState.projectileLateCreateRecovered
                + ";lateCreateExpired=" + inst.projectilesState.projectileLateCreateExpired
                + ";lateCreatePending=" + inst.projectilesState.lateCreateProjectileIds.Count;
        }

        private void RememberBulletTemplate(NetworkProjectile state, Projectile prefab)
        {
            NoteRemoteProjectile(state, prefab);
            if (prefab == null) return;
            ProjectileResourceKey key;
            if (!ResolveResourceKey(state, out key)) return;
            if (projectilesState.enemyBulletTemplates.Count >= EnemyBulletTemplateCapacity
                && !projectilesState.enemyBulletTemplates.ContainsKey(key))
            {
                // Bounded, but never by deleting half the table (plan 8.2 step 5):
                // templates a live or pending projectile still needs are pinned, and
                // only the least recently used unpinned entry is evicted.  Pinning is
                // derived from the authoritative live/pending maps (R5 8.2.5), so the
                // reference counts can never drift or go negative.
                int liveRefs, pendingRefs;
                HashSet<ProjectileResourceKey> pinned = ReferencedResourceKeys(out liveRefs, out pendingRefs);
                if (projectilesState.evictionKeys == null)
                {
                    projectilesState.evictionKeys = new ProjectileResourceKey[EnemyBulletTemplateCapacity];
                    projectilesState.evictionUse = new float[EnemyBulletTemplateCapacity];
                    projectilesState.evictionRefs = new int[EnemyBulletTemplateCapacity];
                }
                int index = 0;
                foreach (KeyValuePair<ProjectileResourceKey, Projectile> entry in projectilesState.enemyBulletTemplates)
                {
                    float used;
                    if (!projectilesState.enemyBulletTemplateUse.TryGetValue(entry.Key, out used)) used = -1f;
                    projectilesState.evictionKeys[index] = entry.Key;
                    projectilesState.evictionUse[index] = used;
                    projectilesState.evictionRefs[index++] = pinned.Contains(entry.Key) ? 1 : 0;
                }
                int victim = ProjectileTemplateCachePolicy.SelectVictim(projectilesState.evictionKeys, projectilesState.evictionUse, projectilesState.evictionRefs);
                if (victim < 0)
                {
                    // The caller already resolved this spawn. Skip caching it, not the spawn.
                    projectilesState.enemyBulletTemplatePinned++;
                    return;
                }
                ProjectileResourceKey evicted = projectilesState.evictionKeys[victim];
                projectilesState.enemyBulletTemplates.Remove(evicted);
                projectilesState.enemyBulletTemplateUse.Remove(evicted);
                projectilesState.enemyBulletTemplateEvictions++;
            }
            projectilesState.enemyBulletTemplates[key] = prefab;
            projectilesState.enemyBulletTemplateUse[key] = Time.unscaledTime;
            ProjectileResourceKey indexed;
            if (projectilesState.ownerResourceKeys.TryGetValue(state.owner, out indexed) && indexed.Equals(key))
                projectilesState.ownerResourceKeys[state.owner] = key;
            // Telemetry is *not* refreshed here: at this point the state is not yet
            // in remoteProjectiles and the caller has not removed it from
            // pendingProjectiles, so a refresh would publish a half-registered
            // view (measured live as liveRefs=2/pendingRefs=1 with three live
            // bullets) and never converge because nothing later recomputed it.
            // The per-tick refresh after TickProjectileSync sees the settled maps.
        }

        // Derived from the authoritative maps: distinct cached resources, the live
        // and pending references that pin them, and how many owners share them.
        // Not called per frame in Update (#1507); observation fixtures invoke it
        // reflectively on demand before asserting these counters.
        private void RefreshResourceTelemetry()
        {
            int liveRefs, pendingRefs;
            ReferencedResourceKeys(out liveRefs, out pendingRefs);
            projectilesState.SampleTemplates(liveRefs, pendingRefs);
            projectilesState.SampleOwnerIndex();
        }

        // R5 (8.2.5): pinning comes from the maps that own the objects, keyed by
        // resource, so two identical owners pin the same entry once.
        private HashSet<ProjectileResourceKey> ReferencedResourceKeys(out int liveRefs, out int pendingRefs)
        {
            projectilesState.scratchReferencedResources.Clear();
            liveRefs = 0;
            pendingRefs = 0;
            foreach (KeyValuePair<uint, NetworkProjectile> entry in projectilesState.remoteProjectiles)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(entry.Value, out key) || !projectilesState.enemyBulletTemplates.ContainsKey(key)) continue;
                projectilesState.scratchReferencedResources.Add(key);
                liveRefs++;
            }
            foreach (KeyValuePair<uint, NetworkProjectile> entry in projectilesState.pendingProjectiles)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(entry.Value, out key) || !projectilesState.enemyBulletTemplates.ContainsKey(key)) continue;
                projectilesState.scratchReferencedResources.Add(key);
                pendingRefs++;
            }
            return projectilesState.scratchReferencedResources;
        }

        private const int RemoteProjectilePresentationPoolCap = 256;
        private readonly Stack<ReplicaProjectileTrailPresentation.RemoteProjectilePresentation> remoteProjectilePresentationPool =
            new Stack<ReplicaProjectileTrailPresentation.RemoteProjectilePresentation>();
        private readonly List<Projectile> scratchRemotePresentationClear = new List<Projectile>();
        private readonly Dictionary<Projectile, ReplicaProjectileTrailPresentation.RemoteProjectilePresentation> remoteProjectilePresentation =
            new Dictionary<Projectile, ReplicaProjectileTrailPresentation.RemoteProjectilePresentation>();
        private readonly Dictionary<Projectile, uint> remoteProjectilePresentationIds =
            new Dictionary<Projectile, uint>();

        private void StartRemoteProjectilePresentation(Projectile projectile)
        {
            if (!IsClient || projectile == null || remoteProjectilePresentation.ContainsKey(projectile)) return;
            ReplicaProjectileTrailPresentation.RemoteProjectilePresentation view = remoteProjectilePresentationPool.Count > 0
                ? remoteProjectilePresentationPool.Pop()
                : new ReplicaProjectileTrailPresentation.RemoteProjectilePresentation();
            view.Reset();
            view.projectile = projectile;
            ReplicaProjectileTrailPresentation.Collect(projectile, view);
            remoteProjectilePresentation.Add(projectile, view);
            uint id;
            if (projectilesState.remoteProjectileIds.TryGetValue(projectile, out id)) remoteProjectilePresentationIds[projectile] = id;
            ReplicaProjectileTrailPresentation.StartTrails(projectile, view);
        }

        private void TickRemoteProjectilePresentation(Projectile projectile, float delta)
        {
            ReplicaProjectileTrailPresentation.RemoteProjectilePresentation view;
            if (projectile == null || !remoteProjectilePresentation.TryGetValue(projectile, out view)) return;
            if (!IsClient || !sessionStarted || !object.ReferenceEquals(view.projectile, projectile))
            {
                StopRemoteProjectilePresentation(projectile, false, 0);
                return;
            }
            ReplicaProjectileTrailPresentation.TickTrails(view);
        }

        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, byte effects,
            bool nativeDestruction = false)
        {
            ReplicaProjectileTrailPresentation.RemoteProjectilePresentation view;
            if (projectile == null || !remoteProjectilePresentation.TryGetValue(projectile, out view)) return;
            // Replay needs the id and terminal geometry before their lifecycle entries retire.
            if (terminal && IsClient) ReplayRemoteProjectileTerminal(projectile, effects);
            remoteProjectilePresentation.Remove(projectile);
            remoteProjectilePresentationIds.Remove(projectile);
            ReplicaProjectileTrailPresentation.StopTrails(projectile, view, nativeDestruction);
            view.Reset();
            if (remoteProjectilePresentationPool.Count < RemoteProjectilePresentationPoolCap)
                remoteProjectilePresentationPool.Push(view);
        }

        private void ReplayRemoteProjectileTerminal(Projectile projectile, byte effects)
        {
            if (projectile == null || projectile.specRigidbody == null) return;
            NetworkProjectile state = null;
            uint terminalId;
            if (remoteProjectilePresentationIds.TryGetValue(projectile, out terminalId))
            {
                if (!projectilesState.remoteProjectiles.TryGetValue(terminalId, out state)
                    && !projectilesState.preparedProjectiles.TryGetValue(terminalId, out state)) state = null;
            }
            ReplicaProjectileTrailPresentation.RenderTerminal(projectile, effects, state);
        }

        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects)
        {
            if (state == null || state.projectile == null || effects == 0 || !IsClient) return;
            // A prepared replica never started its native trail lifecycle. Only the terminal
            // resource is owed; the prepared state itself still takes the normal abandon path.
            remoteProjectilePresentationIds[state.projectile] = id;
            ReplayRemoteProjectileTerminal(state.projectile, effects);
            remoteProjectilePresentationIds.Remove(state.projectile);
        }

        private void ClearRemoteProjectilePresentation()
        {
            scratchRemotePresentationClear.Clear();
            foreach (Projectile projectile in remoteProjectilePresentation.Keys)
                scratchRemotePresentationClear.Add(projectile);
            for (int i = 0; i < scratchRemotePresentationClear.Count; i++)
                StopRemoteProjectilePresentation(scratchRemotePresentationClear[i], false, 0);
            scratchRemotePresentationClear.Clear();
            remoteProjectilePresentation.Clear();
            remoteProjectilePresentationIds.Clear();
        }
    }
}
