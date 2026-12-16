using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private NetworkProjectile RentHostNetworkProjectile()
        {
            RecycleHostProjectileStates();
            return projectilesState.hostProjectileStatePool.Count > 0 ? projectilesState.hostProjectileStatePool.Pop() : new NetworkProjectile();
        }

        private void ReturnHostNetworkProjectile(NetworkProjectile state)
        {
            RecycleHostProjectileStates();
            if (projectilesState.hostProjectileStatePool.Count + projectilesState.retiredHostProjectileStates.Count < MaxPooledNetworkProjectiles)
                projectilesState.retiredHostProjectileStates.Add(state);
        }

        private void RecycleHostProjectileStates()
        {
            int frame = Time.frameCount;
            if (projectilesState.hostProjectileRetirementFrame == frame) return;
            projectilesState.hostProjectileRetirementFrame = frame;
            foreach (NetworkProjectile state in projectilesState.retiredHostProjectileStates)
            {
                state.ResetForPool();
                projectilesState.hostProjectileStatePool.Push(state);
            }
            projectilesState.retiredHostProjectileStates.Clear();
        }

        // SpawnManager.SpawnBulletScript clones the authored bank into a temporary
        // spawner, then BulletSpawnedHandler calls CreateProjectileFromBank.  Capture
        // that same native callback too: Owner may later be cleared while the bullet
        // script is still animating, so the generic Owner-based scan cannot recover it.
        public static void MeduziBulletSpawned(AIBulletBank __instance, Brave.BulletScript.Bullet bullet)
        {
            Projectile projectile = bullet != null ? bullet.Projectile : null;
            if (projectile == null || __instance == null) return;
            // CreateProjectileFromBank usually captured this same borrow already.
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.projectilesState.hostProjectileIds.ContainsKey(projectile)) return;
            plugin.CaptureBankProjectile(__instance, bullet.BankName, projectile.gameObject, projectile);
        }

        public static void EnemyBulletScriptInitializing(BulletScriptSource __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            AIBulletBank bank = __instance.BulletManager;
            AIActor actor = bank != null ? bank.aiActor : null;
            if (actor == null || bank == actor.bulletBank) return;
            int owner;
            if (!plugin.TryFindEnemyActor(actor, out owner)) owner = plugin.EnemyVfxDyingIdFor(actor);
            if (owner >= 0) plugin.projectilesState.enemyScriptOwners[bank] = owner;
        }

        public static void EnemyBulletScriptDestroyed(BulletScriptSource __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !ReferenceEquals(__instance.BulletManager, null))
                plugin.projectilesState.enemyScriptOwners.Remove(__instance.BulletManager);
        }

        // Bank entries name prefabs, never pooled live instances. Recheck a Unity-destroyed
        // component and discard all templates on floor teardown.
        private Projectile BankProjectileComponent(GameObject prefab)
        {
            Projectile component;
            if (projectilesState.bankProjectileComponents.TryGetValue(prefab, out component) && component != null)
                return component;
            component = prefab.GetComponent<Projectile>();
            if (component != null)
            {
                if (projectilesState.bankProjectileComponents.Count >= 512) projectilesState.bankProjectileComponents.Clear();
                projectilesState.bankProjectileComponents[prefab] = component;
            }
            return component;
        }

        private int MeduziBankProjectileIndex(AIBulletBank bank, string bulletName, Projectile projectile)
        {
            AIBulletBank original = bank != null && bank.aiActor != null ? bank.aiActor.bulletBank : null;
            if (original == null || projectile == null) return -1;
            // The authored bank, not the temporary copy, defines the client template.
            // Match its exact prefab (including native pooled Clone### suffixes) so a
            // missing requested bank entry cannot masquerade as GetBullet's default.
            for (int i = 0; i < original.Bullets.Count; i++)
            {
                AIBulletBank.Entry entry = original.Bullets[i];
                if (entry.BulletObject != null
                    && ProjectileMatches(BankProjectileComponent(entry.BulletObject), projectile, true))
                    return i;
            }
            return -1;
        }

        public static void EnemyBankProjectileCreated(AIBulletBank __instance, string bulletName, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null || __instance == null) return;
            plugin.CaptureBankProjectile(__instance, bulletName, __result, null);
        }

        private void CaptureBankProjectile(AIBulletBank bank, string bulletName, GameObject created, Projectile actual)
        {
            // One burst typically uses one bank. Cache its fixed components, not the
            // owner, trap binding or selected bullet (all can change during a burst).
            if (projectilesState.inspectedBank != bank)
            {
                projectilesState.inspectedBank = bank;
                projectilesState.bankHammer = bank.GetComponent<ForgeHammerController>();
                projectilesState.bankStatue = bank.GetComponent<BossStatuesController>();
            }
            if (projectilesState.bankHammer != null && TryCaptureForgeHammerProjectile(bank, bulletName, created)) return;
            // P5-19②（用户裁定 2026-09-22）："LotJ 镰刀弹幕纳入敌人弹丸通道"。`SuperReaperController`
            // 不登记进 `enemyStates`，它的 bank 走**无主**形态那条路（炮塔同款的登记/抑制/指纹索引），
            // 所以在两个分支之前统一短路：`IsLotJBank` 按父子链判、不依赖 `aiActor`/`gameActor` 的
            // 取值 ⇒ prefab 带不带 AIActor（`LOTJ-PROBE: aiactor=0/1` 的两种实机形态）都由这一处覆盖。
            if (IsLotJBank(bank))
            {
                HandleTrapBankProjectile(bank, bulletName, created, true);
                return;
            }
            if (projectilesState.bankStatue != null && projectilesState.bankStatue.bulletBank == bank)
            {
                HandleTrapBankProjectile(bank, bulletName, created, false);
                return;
            }
            int owner;
            bool scriptOwner = projectilesState.enemyScriptOwners.TryGetValue(bank, out owner);
            if (bank.aiActor == null && !scriptOwner)
            {
                HandleTrapBankProjectile(bank, bulletName, created, false);
                return;
            }
            if (IsClient || !hosting) return;
            if (actual == null) actual = created.GetComponent<Projectile>();
            if (actual == null || projectilesState.hostProjectileIds.ContainsKey(actual)) return;
            if (!scriptOwner && !TryFindEnemyActor(bank.aiActor, out owner))
            {
                owner = EnemyVfxDyingIdFor(bank.aiActor);
                if (owner < 0) return;
            }
            int index;
            if (bank.aiActor != null && bank.aiActor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833")
            {
                // GetBullet can fall back to `default` when a requested name is missing.
                // A temporary bank shares BulletObject with the authored bank: use that
                // exact resource reference rather than silently using the fallback entry.
                index = MeduziBankProjectileIndex(bank, bulletName, actual);
                if (projectilesState.meduziBankCaptureLogs.Add(bank.GetInstanceID()))
                    LogBoth("meduzi bank projectile host bank=" + bank.name + " aiActor=" + bank.aiActor.name
                        + " bullet=" + bulletName + " index=" + index + " owner=" + (actual != null && actual.Owner != null ? 1 : 0));
            }
            else index = bank.Bullets.IndexOf(bank.GetBullet(bulletName));
            if (index < 0 || index > ushort.MaxValue) return;
            RegisterHostProjectile(actual, owner, 0, (ushort)index, 0, 0);
        }

        // Only the controller's own serialized root bank owns the opening rings/cross.
        // A child statue's bank must retain its ordinary enemy identity and template index.
        private static bool IsStatueRootBank(AIBulletBank bank)
        {
            if (bank == null) return false;
            BossStatuesController root = bank.GetComponent<BossStatuesController>();
            return root != null && root.bulletBank == bank;
        }

        public static bool NetworkProjectileUpdate(Projectile __instance)
        {
            if (Instance != null && !Instance.HostReflectionAllowsUpdate(__instance)) return false;
            return Instance == null || !Instance.projectilesState.remoteProjectileIds.ContainsKey(__instance);
        }

        private void ExtendReplicaRange(Projectile projectile, bool pendingSpawn = true)
        {
            if (!projectilesState.replicaRangeOverrides.ContainsKey(projectile))
                projectilesState.replicaRangeOverrides.Add(projectile, new ReplicaRangeOverride {
                    Data = projectile.baseData, Range = projectile.baseData.range, PendingSpawn = pendingSpawn
                });
            projectile.baseData.range = 10000f;
        }

        private void RestoreProjectileRange(Projectile projectile)
        {
            if (ReferenceEquals(projectile, null)) return;
            if (playerShotRangeOverrides.Remove(projectile) && projectile != null)
                projectile.SkipDistanceElapsedCheck = false;
            ReplicaRangeOverride saved;
            if (!projectilesState.replicaRangeOverrides.TryGetValue(projectile, out saved)) return;
            projectilesState.replicaRangeOverrides.Remove(projectile);
            saved.Data.range = saved.Range;
        }

        private static void NetworkProjectilePoolBoundary(Projectile __instance, MethodBase __originalMethod)
        {
            // Consume only this borrow's manual OnSpawned, before native Start can re-enter
            // the pool. Despawns and other objects in the same spawn scope are real boundaries.
            ReplicaRangeOverride saved;
            if (Instance != null && Instance.spawningRemoteProjectileReplica > 0 && __originalMethod.Name == "OnSpawned"
                && Instance.projectilesState.replicaRangeOverrides.TryGetValue(__instance, out saved) && saved.PendingSpawn)
            {
                saved.PendingSpawn = false;
                Instance.projectilesState.replicaRangeOverrides[__instance] = saved;
                return;
            }
            if (Instance != null) Instance.RestoreProjectileRange(__instance);
            NetworkProjectileReused(__instance);
        }

        public static void NetworkProjectileReused(Projectile __instance)
        {
            ForgetShadowProjectile(__instance);
            if (Instance == null) return;
            // Retire this borrow's source, including the forced-relay sentinel.
            Instance.firedShotSources.Remove(__instance);
            if (__instance != null)
            {
                if (Instance.projectilesState.cachedOnNetworkProjectileDestroyed != null)
                    __instance.OnDestruction -= Instance.projectilesState.cachedOnNetworkProjectileDestroyed;
                Instance.projectilesState.watchedProjectiles.Remove(__instance);
            }
            Instance.RetireProjectileReflectionLease(__instance);
            Instance.RetireHostProjectileReflection(__instance, false);
            // The pool may already have moved this object to its next spawn.
            Instance.ForgetLocalPlayerShot(__instance, false);
            Instance.ForgetReusedPlayerMeshes(__instance);
            if (Instance.projectilesState.unresolvedEnemyProjectiles.Count != 0) Instance.projectilesState.unresolvedEnemyProjectiles.Remove(__instance);
            uint id;
            if (Instance.projectilesState.hostProjectileIds.TryGetValue(__instance, out id)) Instance.RemoveHostProjectile(id);
        }

        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            EnemyState state, current;
            if (TryGetEnemyStateByActor(actor, out state) && state != null && state.actor == actor
                && (!sessionStarted || state.floor == hostFloorCounter) && enemyStatesByActor.Count == enemyStates.Count
                && enemyStates.TryGetValue(state.wireId, out current) && object.ReferenceEquals(current, state))
            { id = state.wireId; return true; } else return ScanProjectileOwner(actor, out id);
        }

        private void ObserveEnemyShooter(AIActor actor)
        {
            AIShooter shooter = actor != null ? actor.aiShooter : null;
            if (shooter == null || projectilesState.projectileShooterHooks.ContainsKey(shooter)) return;
            Action<Projectile> observer = delegate(Projectile projectile) { CaptureEnemyProjectile(projectile); };
            shooter.PostProcessProjectile += observer;
            projectilesState.projectileShooterHooks[shooter] = observer;
        }

        // Kind 5 has no native owner. The owner field is only a victim resource
        // hint; the descriptor carries the actual atlas fingerprint, not gun 539.
        private static uint CorpseCollectionKey(tk2dSpriteCollectionData collection)
        {
            if (collection == null) return 0;
            string key = collection.spriteCollectionGUID;
            if (string.IsNullOrEmpty(key)) key = collection.spriteCollectionName;
            if (string.IsNullOrEmpty(key)) key = collection.name;
            if (string.IsNullOrEmpty(key)) return 0;
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < key.Length; i++) hash = (hash ^ key[i]) * 16777619u;
                return hash == 0 ? 1u : hash;
            }
        }

        private bool CaptureCorpseProjectile(Projectile shot, SpeculativeRigidbody victim)
        {
            if (shot == null || shot.Owner != null || shot.Shooter != null || shot.sprite == null
                || projectilesState.hostProjectileIds.ContainsKey(shot)) return false;
            int spriteId = shot.sprite.spriteId;
            if (spriteId < 0 || spriteId > ushort.MaxValue) return false;
            uint key = CorpseCollectionKey(shot.sprite.Collection);
            if (key == 0) return false;
            int hint;
            if (victim == null || victim.aiActor == null || !TryFindEnemyActor(victim.aiActor, out hint))
                hint = TrapOwnerFamily;
            RegisterHostProjectile(shot, hint, CorpseProjectileKind,
                (ushort)key, (byte)(key >> 16), (byte)(key >> 24));
            uint id;
            NetworkProjectile state;
            return projectilesState.hostProjectileIds.TryGetValue(shot, out id) && projectilesState.hostProjectiles.TryGetValue(id, out state)
                && state.projectile == shot && state.kind == CorpseProjectileKind
                && TrapBulletHash(state) == key && state.spriteId == spriteId;
        }

        private void DiscardCorpseProjectile(GameObject clone, Projectile shot)
        {
            try
            {
                if (shot == null) return;
                OnNetworkProjectileDestroyed(shot);
                // Registration can throw after indexing, before WatchProjectile.
                uint id;
                if (projectilesState.hostProjectileIds.TryGetValue(shot, out id)) RemoveHostProjectile(id);
            }
            finally { UnityEngine.Object.Destroy(clone); }
        }

        private static bool HasValidCorpseSpriteFrame(tk2dSpriteCollectionData atlas, int id)
        {
            if (atlas == null || id < 0) return false;
            tk2dSpriteCollectionData inst = atlas.inst;
            if (inst == null || inst.spriteDefinitions == null || id >= inst.spriteDefinitions.Length) return false;
            tk2dSpriteDefinition def = inst.spriteDefinitions[id];
            // tk2dSpriteDefinition.Valid reads name.Length without a null check.
            return def != null && !string.IsNullOrEmpty(def.name) && def.Valid;
        }

        private static bool MatchesCorpseSprite(tk2dSpriteCollectionData atlas, uint key, ushort id)
        {
            if (atlas == null || key == 0 || CorpseCollectionKey(atlas) != key) return false;
            // A missing platform asset can throw from inst.Init(). Keep looking
            // for another matching collection or let the normal pending pass retry.
            try { return HasValidCorpseSpriteFrame(atlas, id); }
            catch (Exception) { return false; }
        }

        private tk2dSpriteCollectionData CachedCorpseCollection(uint key, ushort spriteId)
        {
            List<tk2dSpriteCollectionData> candidates;
            if (!projectilesState.corpseCollections.TryGetValue(key, out candidates)) return null;
            for (int i = 0; i < candidates.Count; i++)
            {
                tk2dSpriteCollectionData atlas = candidates[i];
                if (!MatchesCorpseSprite(atlas, key, spriteId)) continue;
                // Try the working instance first next time, ahead of any throwing duplicates.
                if (i != 0) { candidates[i] = candidates[0]; candidates[0] = atlas; }
                return atlas;
            }
            return null;
        }

        private tk2dSpriteCollectionData ResolveCorpseCollection(NetworkProjectile state, EnemyState hint)
        {
            uint key = TrapBulletHash(state);
            tk2dSpriteCollectionData atlas = CachedCorpseCollection(key, state.spriteId);
            if (atlas != null) return atlas;
            AIActor actor = hint != null ? hint.actor : null;
            if (actor == null && !IsTrapOwner(state.owner)) actor = ResolveEnemyTemplate(state.owner);
            if (actor != null && actor.sprite != null && MatchesCorpseSprite(actor.sprite.Collection, key, state.spriteId))
                return actor.sprite.Collection;
            // A death frame may use a different atlas than the default actor.
            // Throttle the fallback across pending retries, not once per projectile.
            if (Time.unscaledTime < projectilesState.nextCorpseCollectionScan) return null;
            projectilesState.nextCorpseCollectionScan = Time.unscaledTime + 0.25f;
            foreach (tk2dSpriteCollectionData candidate in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
            {
                // Same-GUID platform collections can differ by frame or throw from inst.
                // Keep alternatives without initializing every unrelated atlas during a scan.
                uint hash = CorpseCollectionKey(candidate);
                if (hash == 0) continue;
                List<tk2dSpriteCollectionData> candidates;
                if (!projectilesState.corpseCollections.TryGetValue(hash, out candidates))
                    projectilesState.corpseCollections[hash] = candidates = new List<tk2dSpriteCollectionData>(1);
                if (!candidates.Contains(candidate)) candidates.Add(candidate);
            }
            return CachedCorpseCollection(key, state.spriteId);
        }

        private void CaptureEnemyProjectile(Projectile projectile, bool rescan = false)
        {
            if (projectile == null || projectilesState.hostProjectileIds.ContainsKey(projectile) || projectilesState.remoteProjectileIds.ContainsKey(projectile)
                || projectilesState.unresolvedEnemyProjectiles.Contains(projectile)) return;
            // 不变量：本地玩家弹道通道（`localPlayerShots`）已认领的对象属于 0x77 通道，敌方弹道通道
            // 不得再认领。否则会铸出新的敌方网络 id、写进 `hostProjectileIds`，随后池复用时的
            // `ForgetLocalPlayerShot` 又丢掉玩家通道条目，对象被两条通道各复制一次且都不落定。
            if (localPlayerShots.ContainsKey(projectile)) return;
            AIActor actor = projectile.Owner as AIActor;
            if (actor == null && projectile.Owner == null && projectile.Shooter != null)
                actor = projectile.Shooter.aiActor;
            int owner;
            if (actor == null || actor.CompanionOwner != null || projectile.GetComponent<BeamController>() != null) return;
            if (rescan) projectilesState.enemyRescanLookups++;
            if (!TryFindEnemyActor(actor, out owner)) return;
            AIBulletBank bank = actor.bulletBank;
            if (bank != null)
            {
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < bank.Bullets.Count; i++)
                    {
                        GameObject bullet = bank.Bullets[i].BulletObject;
                        if (bullet != null && ProjectileMatches(BankProjectileComponent(bullet), projectile, pass == 0))
                        { RegisterHostProjectile(projectile, owner, 0, (ushort)i, 0, 0); return; }
                    }
            }
            Gun gun = actor.aiShooter != null ? actor.aiShooter.CurrentGun : null;
            if (gun != null)
            {
                for (int matchMode = 0; matchMode < 2; matchMode++)
                {
                    NetworkProjectile description = DescribeGunShot(gun, projectile, matchMode, false);
                    if (description == null) continue;
                    RegisterHostProjectile(projectile, owner, description.kind, description.template,
                        description.module, description.variant);
                    return;
                }
            }
            projectilesState.unresolvedEnemyProjectiles.Add(projectile);
            if (projectilesState.unknownProjectileTemplates.Count < 20)
            {
                string key = actor.EnemyGuid + ":" + projectile.name;
                if (projectilesState.unknownProjectileTemplates.Add(key)) LogBoth("Projectile template unresolved: " + key);
            }
        }

        // Only the periodic fallback shares this budget. Shooter and reflection hooks
        // need synchronous capture. Resume after the last visit even if a lookup failed.
        private void RescanEnemyProjectiles()
        {
            int frame = Time.frameCount;
            if (projectilesState.enemyRescanFrame != frame)
            {
                projectilesState.enemyRescanFrame = frame;
                projectilesState.enemyRescanVisits = projectilesState.enemyRescanLookups = 0;
            }
            var all = StaticReferenceManager.AllProjectiles;
            int remaining = all.Count;
            while (remaining-- > 0 && all.Count != 0 && projectilesState.enemyRescanVisits < EnemyRescanVisitBudget
                && projectilesState.enemyRescanLookups < EnemyRescanLookupBudget)
            {
                if (projectilesState.enemyRescanCursor >= all.Count) projectilesState.enemyRescanCursor = 0;
                Projectile projectile = all[projectilesState.enemyRescanCursor++];
                projectilesState.enemyRescanVisits++;
                if (projectile != null && projectile.gameObject.activeInHierarchy)
                    CaptureEnemyProjectile(projectile, true);
            }
        }

        private static bool ProjectileMatches(Projectile prefab, Projectile live, bool nameOnly)
        {
            if (prefab == null || live == null) return false;
            string prefabName = prefab.name;
            string liveName = live.name;
            if (liveName == prefabName) return true;
            // PrefabPool.nameInstance appends (totalCount + 1).ToString("#000").
            // Match that suffix before the sprite fallback, which fails after an animated bullet advances.
            const string cloneSuffix = "(Clone)";
            int prefixLength = prefabName == null ? 0 : prefabName.Length;
            int cloneLength = prefixLength + cloneSuffix.Length;
            if (liveName != null && (liveName.Length == cloneLength || liveName.Length >= cloneLength + 3)
                && (prefabName == null || liveName.StartsWith(prefabName, StringComparison.Ordinal))
                && string.CompareOrdinal(liveName, prefixLength, cloneSuffix, 0, cloneSuffix.Length) == 0)
            {
                if (liveName.Length == cloneLength) return true;
                bool digits = true, positive = false;
                for (int i = cloneLength; i < liveName.Length; i++)
                {
                    char digit = liveName[i];
                    if (digit < '0' || digit > '9') { digits = false; break; }
                    if (digit != '0') positive = true;
                }
                if (digits && positive) return true;
            }
            return !nameOnly && prefab.sprite != null && live.sprite != null
                && prefab.sprite.Collection == live.sprite.Collection && prefab.sprite.spriteId == live.sprite.spriteId;
        }

        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        {
            if (projectile == null || NativeReflectionQuarantined(projectile)
                || projectilesState.hostProjectileIds.ContainsKey(projectile)) return;
            NetworkProjectile state = RentHostNetworkProjectile();
            state.id = ++projectilesState.nextProjectileId;
            if (state.id == 0) state.id = ++projectilesState.nextProjectileId;
            state.projectile = projectile;
            state.loopBlocked = null;
            state.owner = owner;
            state.kind = kind;
            state.template = template;
            state.module = module;
            state.variant = variant;
            bool isTier0Reflectable = ProjectileReflectionAgunimNative.IsReflectable(projectile);
            state.isTier0Reflectable = isTier0Reflectable;
            if (isTier0Reflectable) projectile.IsReflectedBySword = true;
            projectilesState.hostProjectiles[state.id] = state;
            projectilesState.hostProjectileIds[projectile] = state.id;
            if (isTier0Reflectable || projectile.IsReflectedBySword)
                EnsureHostProjectileReflection(projectile);
            WatchProjectile(projectile);
            ReadHostProjectile(state);
            uint captureMillis = SourceMillisNow();
            state.sourceMillis = captureMillis;
            if (birthGroupOff || projectilesState.birthGroupScanCapture)
            {
                // OFF 或 50ms 扫描补捕获（帧不可证）：保持旧逐弹单条包路径，不入组/不封口。
                if (projectilesState.birthGroupScanCapture) projectilesState.birthGroupLateCaptures++;
                projectilesState.scratchSingleHostProjectile.Clear();
                projectilesState.scratchSingleHostProjectile.Add(state);
                BroadcastProjectileChunk(projectilesState.scratchSingleHostProjectile, 0, 1, captureMillis);
                projectilesState.scratchSingleHostProjectile.Clear();
                MarkHostProjectileSent(state, Time.unscaledTime);
                return;
            }
            CaptureBirthGroupMember(state, captureMillis);
            MarkHostProjectileSent(state, Time.unscaledTime);
        }

        private Action<Projectile> NetworkProjectileDestroyedHandler()
        {
            if (projectilesState.cachedOnNetworkProjectileDestroyed == null)
                projectilesState.cachedOnNetworkProjectileDestroyed = OnNetworkProjectileDestroyed;
            return projectilesState.cachedOnNetworkProjectileDestroyed;
        }

        private void WatchProjectile(Projectile projectile)
        {
            if (projectilesState.watchedProjectiles.Add(projectile)) projectile.OnDestruction += NetworkProjectileDestroyedHandler();
        }

        private static void OnWatchedProjectileDestroying(Projectile __instance)
        {
            ForgetFiredShot(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.OnNetworkProjectileDestroyed(__instance);
        }

        private void OnNetworkProjectileDestroyed(Projectile projectile)
        {
            // Player post-processing can uncap a shot before capture decides not to watch it.
            RestoreProjectileRange(projectile);
            projectilesState.unresolvedEnemyProjectiles.Remove(projectile);
            if (!projectilesState.watchedProjectiles.Remove(projectile)) return;
            if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                projectile.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
            ForgetShadowProjectile(projectile);
            RetireHostProjectileReflection(projectile, false);
            ForgetLocalPlayerShot(projectile);
            uint preparedId;
            if (projectilesState.preparedProjectileIds.TryGetValue(projectile, out preparedId))
            {
                // §19.3-F4：准备期被原生销毁 ⇒ 只清 prepared 表并计数，不写墓碑/不 QueueContact/不登记租约；
                // 对象仍可能回池复用，需恢复 F4 隐藏项（不强开刚体）与组件/忽略位状态。
                projectilesState.preparedProjectileIds.Remove(projectile);
                NetworkProjectile prepared;
                if (projectilesState.preparedProjectiles.TryGetValue(preparedId, out prepared))
                {
                    prepared.projectile = null;
                    projectilesState.preparedProjectiles.Remove(preparedId);
                    // #266 F2b：prepared 被原生提前销毁也让账本结案（prepared-only Failed，不扣 held）。
                    projectilesState.birthGroupLedger.NotePrepareFailed(prepared.birthGroupKey, preparedId, Time.unscaledTime);
                }
                RestorePreparedDestroyedState(preparedId, projectile);
                projectilesState.birthGroupPrepareFailures++;
                return;
            }
            uint id;
            if (projectilesState.remoteProjectileIds.TryGetValue(projectile, out id))
            {
                if (localProjectileContacts.Remove(id))
                    QueueProjectileContact(id, (projectilesState.remoteProjectiles[id].terminalEffects & 128) != 0);
                projectilesState.removedProjectileIds.Add(id);
                RetireMineFlayerTrail(id);
                ForgetMeduziProjectileVisual(id);
                DrawSmoothing.Clear(projectile);
                // Same boundary from the object's own destruction path: the
                // reflection identity is retired while `projectile` and `id` are
                // still paired, so a bare teardown can never re-localise it.
                RememberClientReflectionProjection(projectile, id);
                StopRemoteProjectilePresentation(projectile, false, 0, true);
                RestoreReusedComponentState(projectile);
                projectilesState.remoteProjectileIds.Remove(projectile);
                projectilesState.remoteProjectiles.Remove(id);
            }
            else if (projectilesState.hostProjectileIds.TryGetValue(projectile, out id)) RemoveHostProjectile(id);
        }

        private static void ObserveRemoteProjectileAirDeath(Projectile __instance, bool suppressInAirEffects, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            uint id;
            if (plugin.IsClient)
            {
                if (plugin.projectilesState.remoteProjectileIds.TryGetValue(__instance, out id))
                    plugin.projectilesState.remoteProjectiles[id].terminalEffects = (byte)(killedEarly ? 128 : 0);
                return;
            }
            if (!plugin.hosting || suppressInAirEffects) return;
            if (plugin.projectilesState.hostProjectileIds.TryGetValue(__instance, out id)
                && __instance.hitEffects != null
                && ((killedEarly && __instance.hitEffects.overrideEarlyDeathVfx != null)
                    || !__instance.hitEffects.suppressMidairDeathVfx))
                plugin.projectilesState.hostProjectiles[id].terminalEffects |= (byte)(2 | (killedEarly ? 128 : 0));
        }

        private static void ObserveRemoteProjectileDestruction(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || __instance == null
                || __instance.hitEffects == null || !__instance.hitEffects.HasProjectileDeathVFX) return;
            uint id;
            if (plugin.projectilesState.hostProjectileIds.TryGetValue(__instance, out id))
                plugin.projectilesState.hostProjectiles[id].terminalEffects |= 4;
        }

        private static void ObserveRemoteProjectileExplosion(ExplosiveModifier __instance,
            Vector2 sourceNormal, CollisionData cd)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || __instance == null || !__instance.doExplosion) return;
            Projectile projectile = __instance.projectile;
            uint id;
            if (projectile != null && plugin.projectilesState.hostProjectileIds.TryGetValue(projectile, out id))
            {
                NetworkProjectile state = plugin.projectilesState.hostProjectiles[id];
                state.terminalEffects |= 1;
                state.SetTerminalExplosion(cd != null ? cd.Contact : __instance.specRigidbody.UnitCenter, sourceNormal);
            }
        }

        private static void ObserveRemoteProjectileTileImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 8, playProjectileDeathVfx);
        }

        private static void ObserveRemoteProjectileEnemyImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 16, playProjectileDeathVfx);
        }

        private static void ObserveRemoteProjectileObjectImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 32, playProjectileDeathVfx);
        }

        private static void NoteRemoteProjectileImpact(Projectile projectile, CollisionData collision,
            byte kind, bool projectileDeath)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || projectile == null || collision == null) return;
            uint id;
            if (!plugin.projectilesState.hostProjectileIds.TryGetValue(projectile, out id)) return;
            NetworkProjectile state = plugin.projectilesState.hostProjectiles[id];
            if (state.terminalCollision != null) return;
            state.SetTerminalImpact(collision.Contact, collision.Normal);
            state.terminalEffects |= kind;
            if (projectileDeath) state.terminalEffects |= 64;
        }

        // A forced host retirement (client-reported contact, active-item shield, room escape)
        // must let the native death run first. DieInAir is the only place the midair, explosion
        // and death visuals are observed; retiring first published 0x31 with effects=0 while the
        // host still played the impact a frame later, so the client silently lost it.
        private void RetireHostProjectileAfterNativeDeath(uint id, bool suppressInAirEffects = false, bool killedEarly = false)
        {
            NetworkProjectile state;
            bool died = projectilesState.hostProjectiles.TryGetValue(id, out state) && state.projectile != null;
            if (died) state.projectile.DieInAir(suppressInAirEffects, true, true, killedEarly);
            RemoveHostProjectile(id);
        }

        private void RemoveHostProjectile(uint id)
        {
            NetworkProjectile state;
            if (!projectilesState.hostProjectiles.TryGetValue(id, out state)) return;
            UnlinkHostProjectile(id, state.projectile);
            if (state.terminalEffects == 0 && state.terminalCollision == null && state.terminalExplosion == null)
            {
                // Retire immediately. Only IDs survive until the end of this frame,
                // never the pooled projectile or its mutable state.
                ReturnHostNetworkProjectile(state);
                int frame = Time.frameCount;
                if (projectilesState.plainRemoveFrame != frame)
                {
                    FlushPlainProjectileRemoves();
                    projectilesState.plainRemoveFrame = frame;
                }
                projectilesState.scratchPlainRemoveIds.Add(id);
                if (projectilesState.scratchPlainRemoveIds.Count == 64) FlushPlainProjectileRemoves();
                return;
            }
            // Preserve reliable order across plain / FX / plain runs.
            FlushPlainProjectileRemoves();
            bool hasExplosion = (state.terminalEffects & 1) != 0 && state.terminalExplosion != null;
            byte[] packet = hasExplosion ? projectilesState.projectileExplosionPacket
                : state.terminalCollision == null ? projectilesState.projectileRemovePacket : projectilesState.projectileImpactPacket;
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileRemove;
            packet[5] = 0;
            packet[6] = 1;
            packet[7] = state.terminalEffects;
            ProjectileWire.WriteUInt32(packet, 8, id);
            if (state.terminalCollision != null)
            {
                ProjectileWire.WriteSingle(packet, 12, state.terminalCollision.x);
                ProjectileWire.WriteSingle(packet, 16, state.terminalCollision.y);
                ProjectileWire.WriteSingle(packet, 20, state.terminalCollision.normalX);
                ProjectileWire.WriteSingle(packet, 24, state.terminalCollision.normalY);
            }
            if (hasExplosion)
            {
                if (state.terminalCollision == null) Array.Clear(packet, 12, 16);
                ProjectileWire.WriteSingle(packet, 28, state.terminalExplosion.position.x);
                ProjectileWire.WriteSingle(packet, 32, state.terminalExplosion.position.y);
                ProjectileWire.WriteSingle(packet, 36, state.terminalExplosion.sourceNormal.x);
                ProjectileWire.WriteSingle(packet, 40, state.terminalExplosion.sourceNormal.y);
            }
            ReturnHostNetworkProjectile(state);
            BroadcastProjectilePacket(packet);
        }

        private static void ClearHostReflectionFlags(Projectile projectile)
        {
            if (projectile == null) return;
            projectile.IsReflectedBySword = false;
            projectile.LastReflectedSlashId = 0;
        }

        private void UnlinkHostProjectile(uint id, Projectile projectile)
        {
            uint bound;
            if (!ReferenceEquals(projectile, null) && projectilesState.hostProjectileIds.TryGetValue(projectile, out bound) && bound == id)
            {
                // An unsettled lease can call DieInAir and reissue this object. Retire
                // while the pair is readable, without erasing the next borrow.
                ClearHostReflectionFlags(projectile);
                RetireHostProjectileReflection(projectile);
                if (projectilesState.hostProjectileIds.TryGetValue(projectile, out bound) && bound == id)
                    projectilesState.hostProjectileIds.Remove(projectile);
            }
            RemoveMineFlayerTrailCapture(id);
            projectilesState.hostProjectiles.Remove(id);
            ForgetMeduziProjectileVisual(id);
        }

        private void RemoveHostProjectilesBatched(List<uint> ids)
        {
            // Tick and native death callbacks share the same ordered 0x31 queue.
            for (int i = 0; i < ids.Count; i++) RemoveHostProjectile(ids[i]);
        }

        private void FlushPlainProjectileRemoves()
        {
            int count = projectilesState.scratchPlainRemoveIds.Count;
            if (count <= 0) return;
            byte[] packet = projectilesState.plainProjectileRemovePackets[count] ?? new byte[8 + count * 4];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileRemove;
            packet[5] = 0;
            packet[6] = (byte)count;
            packet[7] = 0;
            for (int i = 0; i < count; i++)
                ProjectileWire.WriteUInt32(packet, 8 + i * 4, projectilesState.scratchPlainRemoveIds[i]);
            projectilesState.scratchPlainRemoveIds.Clear();
            // World sends copy into an envelope (or clone for reset). A nested
            // flush must not overwrite this exact-size packet during the call.
            projectilesState.plainProjectileRemovePackets[count] = null;
            try { BroadcastProjectilePacket(packet); }
            finally { projectilesState.plainProjectileRemovePackets[count] = packet; }
        }

        private static bool HostProjectileNeedsSend(NetworkProjectile state, float now, int activeHostProjectileCount = 0)
        {
            float gameDelta = BraveTime.DeltaTime;
            if (!(gameDelta > 0f))
            {
                if (!state.hostPaused)
                    state.hostKeepaliveAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                state.hostPaused = true;
                state.hostResumeAt = 0f;
                state.hostAnchorTime += now - state.hostLastReadTime;
                state.hostLastReadPos = (Vector2)state.position;
                state.hostLastReadTime = now;
                if (!(now >= state.hostKeepaliveAt)) return false;
                enemySendReasons.keepalive++;
                return true;
            }
            state.hostLastReadPos = (Vector2)state.position;
            state.hostLastReadTime = now;
            bool velocityChanged = (state.velocity - state.hostAnchorVel).sqrMagnitude > 0.0625f;
            if (state.hostSendCount < 1 || (state.hostSendCount == 1 && velocityChanged))
            {
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                state.hostConfirmSend = state.hostSendCount == 1;
                if (state.hostConfirmSend) enemySendReasons.velocity++;
                else enemySendReasons.first++;
                return true;
            }
            if (state.hostPaused)
            {
                if (state.hostResumeAt <= 0f)
                    state.hostResumeAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                if (now < state.hostResumeAt) return false;
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                enemySendReasons.keepalive++;
                return true;
            }
            // #13: Tier-0 high-interaction reflectable projectiles (e.g. Agunim ball / sword-reflectable)
            // run at 60Hz (16ms) and bypass the 0.4s straight-line keepalive so clients stay in ModeInterp.
            bool tier0Reflectable = state.isTier0Reflectable || (state.flags & 0x40) != 0;
            if (tier0Reflectable)
            {
                if (velocityChanged)
                {
                    enemySendReasons.velocity++;
                    state.hostConfirmSend = true;
                    return true;
                }
                if (now - state.hostAnchorTime < 0.016f) return false;
                enemySendReasons.tier0++;
                return true;
            }
            // 按活跃敌弹海密度自适应纠偏上限（<=60 弹 30Hz / 61~140 弹 20Hz / >140 弹 15Hz），
            // 防止 Boss 满屏变速/曲率弹幕海在 30Hz 纠偏下爆包。
            float minInterval = ProjectileCorrectionRules.HostProjectileMinCorrectionInterval(activeHostProjectileCount);
            if (now - state.hostAnchorTime < minInterval) return false;
            if (velocityChanged)
            {
                enemySendReasons.velocity++;
                state.hostConfirmSend = true;
                return true;
            }
            if (state.flags != state.hostAnchorFlags
                || (state.scale - state.hostAnchorScale).sqrMagnitude > 0.0001f
                || Mathf.Abs(state.stoppingTrailLifetime - state.hostAnchorStoppingTrail) > 0.01f) { enemySendReasons.other++; return true; }
            if (Mathf.Abs(Mathf.DeltaAngle(state.angle, state.hostAnchorAngle)) > 2.0f) { enemySendReasons.velocity++; return true; }
            Vector2 predicted = state.hostAnchorPos + state.hostAnchorVel * (now - state.hostAnchorTime);
            bool drift = ((Vector2)state.position - predicted).sqrMagnitude > HostProjectileDriftUnits * HostProjectileDriftUnits;
            // Sprite changes bypass the drift confirmation mutation even if both changed.
            if (LoopSpriteDirty(state, drift, now))
            {
                if (drift) enemySendReasons.drift++;
                else enemySendReasons.sprite++;
                return true;
            }
            if (drift)
            {
                enemySendReasons.drift++;
                state.hostConfirmSend = true;
                return true;
            }
            if (state.hostConfirmSend) { state.hostConfirmSend = false; enemySendReasons.confirm++; return true; }
            if (!(now >= state.hostKeepaliveAt)) return false;
            enemySendReasons.keepalive++;
            return true;
        }

        private static void MarkHostProjectileSent(NetworkProjectile state, float now)
        {
            Vector2 pos = (Vector2)state.position;
            if (state.hostSendCount == 0 || BraveTime.DeltaTime > 0f)
                state.hostAnchorVel = state.velocity;
            if (state.hostSendCount == 0 || BraveTime.DeltaTime > 0f) state.hostSendCount++;
            state.hostAnchorPos = pos;
            state.hostAnchorTime = now;
            float interval = BraveTime.DeltaTime > 0f ? HostProjectileKeepaliveSeconds : 2f;
            float phase = (state.id % 16u) * (interval / 16f);
            state.hostKeepaliveAt = (float)((Math.Floor((now - phase) / interval) + 1.0) * interval + phase);
            if (state.hostKeepaliveAt - now < 0.0329f) state.hostKeepaliveAt += interval;
            state.hostLastReadPos = pos;
            state.hostLastReadTime = now;
            state.hostAnchorAngle = state.angle;
            state.hostAnchorStoppingTrail = state.stoppingTrailLifetime;
            state.hostAnchorScale = state.scale;
            state.hostAnchorFlags = state.flags;
            state.hostAnchorSpriteId = state.spriteId; state.hostLoopAnchor = HostLoop(state);
        }

        private void ReadHostProjectile(NetworkProjectile state)
        {
            Projectile projectile = state.projectile;
            Vector3 currentPos = projectile.transform.position;
            Vector2 rawVelocity = projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero;
            // ManualControl bullets (e.g. BossFinalMarineBelch1.SnakeBullet) move by directly writing transform.position
            // while leaving specRigidbody.Velocity == Vector2.zero; synthesize velocity from position delta so clients
            // interpolate smoothly instead of stalling at zero velocity.
            bool synthesizedWallVelocity = false;
            Vector2 synthesizedVelocity = Vector2.zero;
            if (rawVelocity.sqrMagnitude < 0.0001f && state.hostLastReadTime > 0f
                && BraveTime.DeltaTime > 0f && !state.hostPaused)
            {
                float readDt = Time.unscaledTime - state.hostLastReadTime;
                if (readDt > 0.001f && readDt < 0.25f)
                {
                    Vector2 delta = new Vector2(currentPos.x - state.hostLastReadPos.x, currentPos.y - state.hostLastReadPos.y);
                    float deltaSqr = delta.sqrMagnitude;
                    // Ignore tiny jitter (<0.01u) and teleport jumps (>5u in a single sample window).
                    if (deltaSqr > 0.0001f && deltaSqr <= 25f)
                    {
                        synthesizedVelocity = delta / readDt;
                        float maxSpeed = projectile.baseData != null && projectile.baseData.speed > 0f
                            ? Mathf.Max(projectile.baseData.speed * 2.5f, 40f)
                            : 60f;
                        if (synthesizedVelocity.sqrMagnitude > maxSpeed * maxSpeed)
                            synthesizedVelocity = synthesizedVelocity.normalized * maxSpeed;
                        synthesizedWallVelocity = true;
                    }
                }
            }
            state.position = currentPos;
            // delta / readDt uses wall-clock unscaledTime so it is already scaled by Time.timeScale;
            // do not multiply by Time.timeScale a second time.
            state.velocity = synthesizedWallVelocity
                ? synthesizedVelocity
                : rawVelocity * (BraveTime.DeltaTime > 0f ? Time.timeScale : 0f);
            state.damage = projectile.baseData != null ? projectile.baseData.damage : 0.5f;
            state.damageTypes = projectile.damageTypes;
            state.angle = projectile.transform.eulerAngles.z;
            state.flags = (byte)((projectile.IsBlackBullet ? 1 : 0) | (projectile.collidesWithPlayer ? 2 : 0)
                | (projectile.IsReflectedBySword ? 0x40 : 0));
            state.stoppingTrailLifetime = 0f;
            ProjectileTrailRendererController trailController = projectile.TrailRendererController;
            if (trailController != null && trailController.customTrailRenderer != null
                && trailController.isStopping)
            {
                state.flags |= 0x10;
                state.stoppingTrailLifetime = trailController.customTrailRenderer.lifeTime;
                if (trailController.customTrailRenderer.emit) state.flags |= 0x20;
            }
            if (projectile.sprite != null)
            {
                state.spriteId = (ushort)Mathf.Clamp(projectile.sprite.spriteId, 0, ushort.MaxValue);
                state.scale = projectile.sprite.scale;
                if (projectile.sprite.FlipX) state.flags |= 4;
                if (projectile.sprite.FlipY) state.flags |= 8;
            }
        }
    }
}
