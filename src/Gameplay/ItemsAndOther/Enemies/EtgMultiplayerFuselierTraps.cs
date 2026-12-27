using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class FuselierTrapOwner
        {
            public int key;
            public TrapSpawnerController spawner;
            public AIActor actor;
            public int enemy;
            public ushort nextOrdinal = 1;
        }

        private sealed class FuselierTrapBinding
        {
            public FuselierTrapOwner owner;
            public int enemy;
            public ushort ordinal;
        }

        private sealed class FuselierTrapCapture
        {
            public FuselierTrapOwner owner;
            public FuselierTrapBinding binding;
            public GameObject poofPrefab;
            public ushort ordinal;
            public int priorCount;
        }

        private sealed class FuselierTrapReplica
        {
            public GameObject trapPrefab;
            public GameObject poofPrefab;
            public GameObject instance;
            public int enemy;
            public ushort ordinal;
            public float additionalTriggerDelay;
            public RoomHandler room;
        }

        private sealed class FuselierTrapsState
        {
            internal readonly Dictionary<int, FuselierTrapOwner> fuselierTrapOwners =
                new Dictionary<int, FuselierTrapOwner>();
            internal readonly Dictionary<int, FuselierTrapBinding> fuselierTrapBindings =
                new Dictionary<int, FuselierTrapBinding>();
            internal readonly Dictionary<int, FuselierTrapReplica> fuselierTrapReplicas =
                new Dictionary<int, FuselierTrapReplica>();
            internal readonly Dictionary<int, List<FuselierTrapPoof>> fuselierTrapPoofs =
                new Dictionary<int, List<FuselierTrapPoof>>();
            internal readonly Dictionary<int, List<FuselierTrapWire.Record>> fuselierTrapPending =
                new Dictionary<int, List<FuselierTrapWire.Record>>();
            internal readonly Dictionary<int, float> fuselierTrapPendingExpiry = new Dictionary<int, float>();
            internal readonly List<int> fuselierTrapRetryKeys = new List<int>();
            internal int fuselierTrapRetryCursor;
            internal int fuselierTrapHostFloor;
            internal int fuselierTrapClientFloor;
            internal RoomHandler fuselierTrapRoom;
            internal bool fuselierTrapRoomKnown;
            internal uint fuselierTrapSequence;
        }

        private readonly FuselierTrapsState fuselierTrapsState = new FuselierTrapsState();

        private const int FuselierPendingCapacity = 128, FuselierPendingPerTrap = 16, FuselierPendingPerTick = 4;
        private const float FuselierPendingLifetime = 15f;
        private static readonly FieldInfo FuselierTrapList =
            AccessTools.Field(typeof(TrapSpawnerController), "m_traps");
        [ThreadStatic] private static FuselierTrapCapture fuselierTrapCapture;

        private sealed class FuselierTrapPoof
        {
            public GameObject instance;
            public RoomHandler room;
        }

        private void InstallFuselierTrapHooks(Harmony harmony)
        {
            MethodInfo spawnTrap = AccessTools.Method(typeof(TrapSpawnerController), "SpawnTrap",
                new Type[] { typeof(Vector2) });
            MethodInfo destroyTrap = AccessTools.Method(typeof(TrapSpawnerController), "DestroyTrap",
                new Type[] { typeof(GameObject) });
            MethodInfo spawnVfx = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            if (spawnTrap == null || destroyTrap == null || spawnVfx == null || FuselierTrapList == null)
                throw new MissingMemberException("Fuselier trap lifecycle");
            harmony.Patch(spawnTrap,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FuselierSpawnTrapPostfix"));
            harmony.Patch(destroyTrap,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FuselierDestroyTrapPostfix"));
            harmony.Patch(spawnVfx,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FuselierSpawnVfxPostfix"));
        }

        public static void FuselierSpawnTrapPostfix(TrapSpawnerController __instance,
            ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || __result == null) return;
            FuselierTrapOwner owner = plugin.TrackFuselierTrapOwner(__instance);
            if (owner != null) __result = new FuselierSpawnTrapIterator(plugin, owner, __result);
        }

        public static void FuselierDestroyTrapPostfix(TrapSpawnerController __instance,
            GameObject __0, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || __instance == null || __0 == null || __result == null) return;
            FuselierTrapBinding binding;
            if (!plugin.fuselierTrapsState.fuselierTrapBindings.TryGetValue(__0.GetInstanceID(), out binding)) return;
            __result = new FuselierDestroyTrapIterator(plugin, binding, __0, __result);
        }

        public static void FuselierSpawnVfxPostfix(GameObject __0, Vector3 __1, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            FuselierTrapCapture capture = fuselierTrapCapture;
            if (plugin == null || capture == null || __0 == null || __result == null
                || capture.poofPrefab == null || __0 != capture.poofPrefab
                || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            plugin.CaptureFuselierTrapPoof(capture, __1);
        }

        private sealed class FuselierSpawnTrapIterator : IEnumerator
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly FuselierTrapOwner owner;
            private readonly FuselierTrapCapture capture;
            private readonly IEnumerator inner;

            public FuselierSpawnTrapIterator(EtgMultiplayerPlugin plugin, FuselierTrapOwner owner,
                IEnumerator inner)
            {
                this.plugin = plugin;
                this.owner = owner;
                this.inner = inner;
                List<GameObject> traps =
                    (List<GameObject>)FuselierTrapList.GetValue(owner.spawner);
                this.capture = new FuselierTrapCapture {
                    owner = owner,
                    poofPrefab = owner.spawner.PoofVfx,
                    priorCount = traps.Count
                };
            }

            public object Current { get { return inner.Current; } }

            public bool MoveNext()
            {
                bool moved;
                FuselierTrapCapture prior = fuselierTrapCapture;
                fuselierTrapCapture = capture;
                try { moved = inner.MoveNext(); }
                finally { fuselierTrapCapture = prior; }
                if (!moved) plugin.CaptureFuselierTrapSpawn(owner, capture);
                return moved;
            }

            public void Reset()
            {
                inner.Reset();
            }
        }

        private sealed class FuselierDestroyTrapIterator : IEnumerator
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly FuselierTrapBinding binding;
            private readonly FuselierTrapCapture capture;
            private readonly IEnumerator inner;
            private readonly GameObject trap;
            private readonly int instance;
            private Vector3 position;

            public FuselierDestroyTrapIterator(EtgMultiplayerPlugin plugin, FuselierTrapBinding binding,
                GameObject trap, IEnumerator inner)
            {
                this.plugin = plugin;
                this.binding = binding;
                this.trap = trap;
                this.inner = inner;
                this.instance = trap.GetInstanceID();
                this.position = trap.transform.position;
                this.capture = new FuselierTrapCapture {
                    owner = binding.owner,
                    binding = binding,
                    poofPrefab = binding.owner.spawner == null
                        ? null : binding.owner.spawner.PoofVfx,
                    ordinal = binding.ordinal
                };
            }

            public object Current { get { return inner.Current; } }

            public bool MoveNext()
            {
                if (trap != null) position = trap.transform.position;
                bool moved;
                FuselierTrapCapture prior = fuselierTrapCapture;
                fuselierTrapCapture = capture;
                try { moved = inner.MoveNext(); }
                finally { fuselierTrapCapture = prior; }
                if (!moved) plugin.CaptureFuselierTrapDestroy(binding, instance, position);
                return moved;
            }

            public void Reset()
            {
                inner.Reset();
            }
        }

        private FuselierTrapOwner TrackFuselierTrapOwner(TrapSpawnerController spawner)
        {
            if (spawner.Trap == null) return null;
            AIActor actor = spawner.GetComponent<AIActor>();
            int enemy = EnemyIdForActor(actor);
            if (enemy < 0 || enemy > ushort.MaxValue) return null;
            int key = spawner.GetInstanceID();
            FuselierTrapOwner owner;
            if (fuselierTrapsState.fuselierTrapOwners.TryGetValue(key, out owner)) return owner;
            if (fuselierTrapsState.fuselierTrapHostFloor == 0) fuselierTrapsState.fuselierTrapHostFloor = hostFloorCounter;
            owner = new FuselierTrapOwner {
                key = key,
                spawner = spawner,
                actor = actor,
                enemy = enemy
            };
            fuselierTrapsState.fuselierTrapOwners[key] = owner;
            return owner;
        }

        private void CaptureFuselierTrapPoof(FuselierTrapCapture capture, Vector3 position)
        {
            if (capture.binding != null)
            {
                SendFuselierTrap(FuselierTrapWire.KindDestroyPoof, capture.binding.enemy,
                    capture.binding.ordinal, position);
                return;
            }
            if (capture.ordinal == 0) capture.ordinal = capture.owner.nextOrdinal++;
            SendFuselierTrap(FuselierTrapWire.KindSpawnPoof, capture.owner.enemy,
                capture.ordinal, position);
        }

        private void CaptureFuselierTrapSpawn(FuselierTrapOwner owner, FuselierTrapCapture capture)
        {
            List<GameObject> traps = (List<GameObject>)FuselierTrapList.GetValue(owner.spawner);
            if (traps.Count <= capture.priorCount) return;
            GameObject added = traps[traps.Count - 1];
            if (added == null) return;
            int instance = added.GetInstanceID();
            if (fuselierTrapsState.fuselierTrapBindings.ContainsKey(instance)) return;
            ushort ordinal = capture.ordinal;
            if (ordinal == 0) ordinal = capture.ordinal = owner.nextOrdinal++;
            fuselierTrapsState.fuselierTrapBindings[instance] = new FuselierTrapBinding {
                owner = owner,
                enemy = owner.enemy,
                ordinal = ordinal
            };
            SendFuselierTrap(FuselierTrapWire.KindSpawn, owner.enemy, ordinal,
                added.transform.position);
        }

        private void CaptureFuselierTrapDestroy(FuselierTrapBinding binding, int instance,
            Vector3 position)
        {
            FuselierTrapBinding current;
            if (!fuselierTrapsState.fuselierTrapBindings.TryGetValue(instance, out current) || current != binding) return;
            fuselierTrapsState.fuselierTrapBindings.Remove(instance);
            SendFuselierTrap(FuselierTrapWire.KindDestroy, binding.enemy, binding.ordinal, position);
        }

        private void SendFuselierTrap(byte kind, int enemy, ushort ordinal, Vector3 position)
        {
            fuselierTrapsState.fuselierTrapSequence++;
            FuselierTrapWire.Record record = new FuselierTrapWire.Record {
                enemy = (ushort)enemy,
                ordinal = ordinal,
                kind = kind,
                sequence = fuselierTrapsState.fuselierTrapSequence,
                positionX = position.x,
                positionY = position.y,
                positionZ = position.z
            };
            byte[] packet = FuselierTrapWire.Build(ProtocolRevision, record);
            if (packet != null) BroadcastWorldPacket(packet);
        }

        private void ClearFuselierTrapPending(int enemy)
        {
            List<int> keys = new List<int>();
            foreach (KeyValuePair<int, List<FuselierTrapWire.Record>> pair in fuselierTrapsState.fuselierTrapPending)
                if (((uint)pair.Key >> 16) == enemy) keys.Add(pair.Key);
            for (int index = 0; index < keys.Count; index++)
                RemoveFuselierTrapPending(keys[index]);
        }

        private void DropFuselierTrapOwner(FuselierTrapOwner owner)
        {
            SendFuselierTrap(FuselierTrapWire.KindClear, owner.enemy, 0, Vector3.zero);
            ClearFuselierTrapPending(owner.enemy);
            List<int> bindings = new List<int>();
            foreach (KeyValuePair<int, FuselierTrapBinding> pair in fuselierTrapsState.fuselierTrapBindings)
                if (pair.Value.owner == owner) bindings.Add(pair.Key);
            for (int index = 0; index < bindings.Count; index++)
                fuselierTrapsState.fuselierTrapBindings.Remove(bindings[index]);
            fuselierTrapsState.fuselierTrapOwners.Remove(owner.key);
        }

        private void TickFuselierTraps()
        {
            if (!sessionStarted)
            {
                if (fuselierTrapsState.fuselierTrapOwners.Count != 0 || fuselierTrapsState.fuselierTrapReplicas.Count != 0
                    || fuselierTrapsState.fuselierTrapPoofs.Count != 0 || fuselierTrapsState.fuselierTrapPending.Count != 0)
                    ClearFuselierTraps();
                return;
            }
            if (IsClient)
            {
                if (fuselierTrapsState.fuselierTrapClientFloor != myFloor)
                {
                    if (fuselierTrapsState.fuselierTrapClientFloor != 0 && myFloor != 0) ClearFuselierTraps();
                    fuselierTrapsState.fuselierTrapClientFloor = myFloor;
                }
                GameManager manager = GameManager.Instance;
                RoomHandler room = manager != null && manager.PrimaryPlayer != null
                    ? manager.PrimaryPlayer.CurrentRoom : null;
                if (fuselierTrapsState.fuselierTrapRoomKnown && room != null && fuselierTrapsState.fuselierTrapRoom != room)
                {
                    ClearFuselierTrapsOutsideRoom(room);
                    ClearFuselierTrapPendingOutsideRoom(room);
                    fuselierTrapsState.fuselierTrapClientFloor = myFloor;
                }
                fuselierTrapsState.fuselierTrapRoom = room;
                fuselierTrapsState.fuselierTrapRoomKnown = room != null;
                if (fuselierTrapsState.fuselierTrapPending.Count != 0) RetryFuselierTrapPending();
                return;
            }
            if (!hosting)
            {
                if (fuselierTrapsState.fuselierTrapOwners.Count != 0) ClearFuselierTraps();
                return;
            }
            if (fuselierTrapsState.fuselierTrapHostFloor != 0 && fuselierTrapsState.fuselierTrapHostFloor != hostFloorCounter)
            {
                ClearFuselierTraps();
                return;
            }
            List<FuselierTrapOwner> dropped = null;
            foreach (FuselierTrapOwner owner in fuselierTrapsState.fuselierTrapOwners.Values)
            {
                if (owner.spawner != null && owner.actor != null) continue;
                if (dropped == null) dropped = new List<FuselierTrapOwner>();
                dropped.Add(owner);
            }
            if (dropped == null) return;
            for (int index = 0; index < dropped.Count; index++)
                DropFuselierTrapOwner(dropped[index]);
        }

        private void HandleFuselierTraps(byte[] data)
        {
            if (!IsClient || !sessionStarted) return;
            FuselierTrapWire.Record record;
            if (!FuselierTrapWire.TryRead(data, ProtocolRevision, out record)) return;
            if (fuselierTrapsState.fuselierTrapClientFloor == 0) fuselierTrapsState.fuselierTrapClientFloor = myFloor;
            if (record.kind == FuselierTrapWire.KindClear)
            {
                ClearFuselierTrapEnemy(record.enemy);
                return;
            }
            int key = ((int)record.enemy << 16) | record.ordinal;
            List<FuselierTrapWire.Record> queued;
            if (fuselierTrapsState.fuselierTrapPending.TryGetValue(key, out queued) && Time.unscaledTime >= fuselierTrapsState.fuselierTrapPendingExpiry[key])
            {
                RemoveFuselierTrapPending(key);
                queued = null;
            }
            if (queued == null)
            {
                FuselierTrapReplica existing;
                if (fuselierTrapsState.fuselierTrapReplicas.TryGetValue(key, out existing) || TryCreateFuselierTrapReplica(record, key, out existing))
                { HandleFuselierTrapRecord(record, existing); return; }
                if (fuselierTrapsState.fuselierTrapPending.Count >= FuselierPendingCapacity) return;
                fuselierTrapsState.fuselierTrapPending[key] = queued = new List<FuselierTrapWire.Record>();
                fuselierTrapsState.fuselierTrapPendingExpiry[key] = Time.unscaledTime + FuselierPendingLifetime;
            }
            if (queued.Count >= FuselierPendingPerTrap)
            {
                if (record.kind != FuselierTrapWire.KindDestroy) return;
                queued.RemoveAt(queued.Count - 1);
            }
            queued.Add(record);
        }

        private void DrainFuselierTrapPending(int key)
        {
            List<FuselierTrapWire.Record> queued;
            if (!fuselierTrapsState.fuselierTrapPending.TryGetValue(key, out queued)) return;
            if (Time.unscaledTime >= fuselierTrapsState.fuselierTrapPendingExpiry[key]) { RemoveFuselierTrapPending(key); return; }
            FuselierTrapReplica replica;
            fuselierTrapsState.fuselierTrapReplicas.TryGetValue(key, out replica);
            int consumed = 0;
            while (consumed < queued.Count)
            {
                if (replica == null && !TryCreateFuselierTrapReplica(queued[consumed], key,
                    out replica)) break;
                HandleFuselierTrapRecord(queued[consumed], replica);
                consumed++;
            }
            if (consumed == 0) return;
            queued.RemoveRange(0, consumed);
            if (queued.Count == 0) RemoveFuselierTrapPending(key);
        }

        private void RetryFuselierTrapPending()
        {
            fuselierTrapsState.fuselierTrapRetryKeys.Clear();
            fuselierTrapsState.fuselierTrapRetryKeys.AddRange(fuselierTrapsState.fuselierTrapPending.Keys);
            int count = fuselierTrapsState.fuselierTrapRetryKeys.Count;
            if (count == 0) return;
            fuselierTrapsState.fuselierTrapRetryCursor %= count;
            for (int index = 0; index < Math.Min(count, FuselierPendingPerTick); index++)
            {
                DrainFuselierTrapPending(fuselierTrapsState.fuselierTrapRetryKeys[fuselierTrapsState.fuselierTrapRetryCursor]);
                if (++fuselierTrapsState.fuselierTrapRetryCursor == count) fuselierTrapsState.fuselierTrapRetryCursor = 0;
            }
        }

        private void RemoveFuselierTrapPending(int key)
        {
            fuselierTrapsState.fuselierTrapPending.Remove(key);
            fuselierTrapsState.fuselierTrapPendingExpiry.Remove(key);
        }

        private void HandleFuselierTrapRecord(FuselierTrapWire.Record record,
            FuselierTrapReplica replica)
        {
            Vector3 position = new Vector3(record.positionX, record.positionY, record.positionZ);
            if (record.kind == FuselierTrapWire.KindSpawn)
            {
                replica.room = FuselierTrapRoomAt(position);
                SpawnFuselierTrap(replica, position);
            }
            else if (record.kind == FuselierTrapWire.KindSpawnPoof
                || record.kind == FuselierTrapWire.KindDestroyPoof)
                SpawnFuselierPoof(replica.enemy, replica.poofPrefab, position);
            else if (record.kind == FuselierTrapWire.KindDestroy)
                DestroyFuselierTrapReplica(replica);
        }

        private bool TryCreateFuselierTrapReplica(FuselierTrapWire.Record record, int key,
            out FuselierTrapReplica replica)
        {
            replica = null;
            EnemyState state;
            if (!enemyStates.TryGetValue(record.enemy, out state)
                || state.actor == null) return false;
            TrapSpawnerController source = state.actor.GetComponent<TrapSpawnerController>();
            if (source == null || source.Trap == null) return false;
            replica = new FuselierTrapReplica {
                trapPrefab = source.Trap,
                poofPrefab = source.PoofVfx,
                enemy = record.enemy,
                ordinal = record.ordinal,
                additionalTriggerDelay = source.AdditionalTriggerDelayTime,
                room = FuselierTrapRoomAt(new Vector3(record.positionX, record.positionY,
                    record.positionZ))
            };
            fuselierTrapsState.fuselierTrapReplicas[key] = replica;
            return true;
        }

        private static RoomHandler FuselierTrapRoomAt(Vector3 position)
        {
            GameManager manager = GameManager.Instance;
            if (manager == null || manager.Dungeon == null || manager.Dungeon.data == null)
                return null;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x),
                Mathf.FloorToInt(position.y));
            return manager.Dungeon.data.CheckInBoundsAndValid(cell)
                ? manager.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
        }

        private void SpawnFuselierPoof(int enemy, GameObject poofPrefab, Vector3 position)
        {
            if (poofPrefab == null) return;
            GameObject poof = SpawnManager.SpawnVFX(poofPrefab, position, Quaternion.identity);
            if (poof == null) return;
            List<FuselierTrapPoof> poofs;
            if (!fuselierTrapsState.fuselierTrapPoofs.TryGetValue(enemy, out poofs))
            {
                poofs = new List<FuselierTrapPoof>();
                fuselierTrapsState.fuselierTrapPoofs[enemy] = poofs;
            }
            poofs.Add(new FuselierTrapPoof {
                instance = poof,
                room = FuselierTrapRoomAt(position)
            });
        }

        private void SpawnFuselierTrap(FuselierTrapReplica replica, Vector3 position)
        {
            if (replica.trapPrefab == null || replica.instance != null) return;
            GameObject instance = UnityEngine.Object.Instantiate(replica.trapPrefab, position,
                Quaternion.identity);
            if (instance == null) return;
            replica.instance = instance;
            if (replica.additionalTriggerDelay > 0f)
            {
                BasicTrapController trap = instance.GetComponent<BasicTrapController>();
                if (trap != null) trap.TemporarilyDisableTrap(replica.additionalTriggerDelay);
            }
        }

        private void DestroyFuselierTrapReplica(FuselierTrapReplica replica)
        {
            int key = ((int)replica.enemy << 16) | replica.ordinal;
            RemoveFuselierTrapPending(key);
            if (replica.instance != null)
                UnityEngine.Object.Destroy(replica.instance);
            fuselierTrapsState.fuselierTrapReplicas.Remove(key);
        }

        private void ClearFuselierTrapEnemy(int enemy)
        {
            ClearFuselierTrapPending(enemy);
            List<int> replicas = new List<int>();
            foreach (KeyValuePair<int, FuselierTrapReplica> pair in fuselierTrapsState.fuselierTrapReplicas)
                if (pair.Value.enemy == enemy) replicas.Add(pair.Key);
            for (int index = 0; index < replicas.Count; index++)
            {
                FuselierTrapReplica replica = fuselierTrapsState.fuselierTrapReplicas[replicas[index]];
                DestroyFuselierTrapReplica(replica);
            }
            List<FuselierTrapPoof> poofs;
            if (!fuselierTrapsState.fuselierTrapPoofs.TryGetValue(enemy, out poofs)) return;
            for (int index = 0; index < poofs.Count; index++)
                if (poofs[index].instance != null) SpawnManager.Despawn(poofs[index].instance);
            fuselierTrapsState.fuselierTrapPoofs.Remove(enemy);
        }

        private void ClearFuselierTrapsOutsideRoom(RoomHandler room)
        {
            List<int> replicas = new List<int>();
            foreach (KeyValuePair<int, FuselierTrapReplica> pair in fuselierTrapsState.fuselierTrapReplicas)
            {
                FuselierTrapReplica replica = pair.Value;
                RoomHandler current = replica.instance != null
                    ? FuselierTrapRoomAt(replica.instance.transform.position) : replica.room;
                if (current == null || current == room) continue;
                replicas.Add(pair.Key);
            }
            for (int index = 0; index < replicas.Count; index++)
                DestroyFuselierTrapReplica(fuselierTrapsState.fuselierTrapReplicas[replicas[index]]);
            List<int> enemies = new List<int>(fuselierTrapsState.fuselierTrapPoofs.Keys);
            for (int index = 0; index < enemies.Count; index++)
            {
                List<FuselierTrapPoof> poofs = fuselierTrapsState.fuselierTrapPoofs[enemies[index]];
                int write = 0;
                for (int read = 0; read < poofs.Count; read++)
                {
                    FuselierTrapPoof poof = poofs[read];
                    RoomHandler current = poof.instance != null
                        ? FuselierTrapRoomAt(poof.instance.transform.position) : poof.room;
                    if (current == null || current == room)
                    {
                        poofs[write++] = poof;
                        continue;
                    }
                    if (poof.instance != null) SpawnManager.Despawn(poof.instance);
                }
                poofs.RemoveRange(write, poofs.Count - write);
                if (poofs.Count == 0) fuselierTrapsState.fuselierTrapPoofs.Remove(enemies[index]);
            }
        }

        private void ClearFuselierTrapPendingOutsideRoom(RoomHandler room)
        {
            List<int> keys = new List<int>();
            foreach (KeyValuePair<int, List<FuselierTrapWire.Record>> pair in fuselierTrapsState.fuselierTrapPending)
            {
                RoomHandler source = null;
                for (int index = 0; index < pair.Value.Count; index++)
                {
                    FuselierTrapWire.Record record = pair.Value[index];
                    if (record.kind != FuselierTrapWire.KindSpawn
                        && record.kind != FuselierTrapWire.KindDestroy) continue;
                    source = FuselierTrapRoomAt(new Vector3(record.positionX, record.positionY,
                        record.positionZ));
                    break;
                }
                if (source == null || source == room) continue;
                keys.Add(pair.Key);
            }
            for (int index = 0; index < keys.Count; index++)
                RemoveFuselierTrapPending(keys[index]);
        }

        private void ClearFuselierTraps()
        {
            if (!IsClient && hosting && sessionStarted)
                foreach (FuselierTrapOwner owner in new List<FuselierTrapOwner>(fuselierTrapsState.fuselierTrapOwners.Values))
                    SendFuselierTrap(FuselierTrapWire.KindClear, owner.enemy, 0, Vector3.zero);
            foreach (FuselierTrapReplica replica in fuselierTrapsState.fuselierTrapReplicas.Values)
                if (replica.instance != null)
                    UnityEngine.Object.Destroy(replica.instance);
            foreach (List<FuselierTrapPoof> poofs in fuselierTrapsState.fuselierTrapPoofs.Values)
                for (int index = 0; index < poofs.Count; index++)
                    if (poofs[index].instance != null) SpawnManager.Despawn(poofs[index].instance);
            fuselierTrapsState.fuselierTrapPoofs.Clear();
            fuselierTrapsState.fuselierTrapReplicas.Clear();
            fuselierTrapsState.fuselierTrapBindings.Clear();
            fuselierTrapsState.fuselierTrapOwners.Clear();
            fuselierTrapsState.fuselierTrapPending.Clear();
            fuselierTrapsState.fuselierTrapPendingExpiry.Clear();
            fuselierTrapsState.fuselierTrapRetryKeys.Clear();
            fuselierTrapsState.fuselierTrapRetryCursor = 0;
            fuselierTrapsState.fuselierTrapRoom = null;
            fuselierTrapsState.fuselierTrapRoomKnown = false;
            fuselierTrapsState.fuselierTrapHostFloor = 0;
            fuselierTrapsState.fuselierTrapClientFloor = 0;
        }
    }
}
