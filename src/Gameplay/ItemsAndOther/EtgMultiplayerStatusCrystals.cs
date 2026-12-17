using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class StatusCrystalHost
        {
            public GameObject instance;
            public AIActor actor;
            public RuntimeGameActorEffectData effectData;
            public bool captured;
            public StatusCrystalsWire.Record record;
        }

        private sealed class StatusCrystalClient
        {
            public GameObject instance;
            public tk2dSprite sprite;
            public bool detached;
            public StatusCrystalsWire.Record record;
        }

        private static GameObject[][] statusCrystalResources;
        private readonly Dictionary<GameObject, StatusCrystalHost> statusCrystalHost =
            new Dictionary<GameObject, StatusCrystalHost>();
        private readonly Dictionary<uint, StatusCrystalClient> statusCrystalClient =
            new Dictionary<uint, StatusCrystalClient>();
        private sealed class StatusCrystalsTailState
        {
            internal readonly List<StatusCrystalsWire.Record> statusCrystalQueue =
                new List<StatusCrystalsWire.Record>();
            internal readonly List<GameObject> statusCrystalGone = new List<GameObject>();
            internal uint statusCrystalNextInstance;
            internal uint statusCrystalSequence;
            internal float statusCrystalSampleTimer;
        }

        private readonly StatusCrystalsTailState statusCrystalsTailState = new StatusCrystalsTailState();

        private static GameObject[][] StatusCrystalResources()
        {
            if (statusCrystalResources == null)
            {
                Gun cold45 = (Gun)PickupObjectDatabase.GetById(223);
                Gun elimentaler = (Gun)PickupObjectDatabase.GetById(626);
                statusCrystalResources = new[]
                {
                    cold45.DefaultModule.projectiles[0].freezeEffect.FreezeCrystals.ToArray(),
                    elimentaler.DefaultModule.projectiles[0].cheeseEffect.CheeseCrystals.ToArray()
                };
            }
            return statusCrystalResources;
        }

        private void InstallStatusCrystalHooks(Harmony harmony)
        {
            foreach (Type effectType in new[] { typeof(GameActorFreezeEffect), typeof(GameActorCheeseEffect) })
            {
                harmony.Patch(AccessTools.Method(effectType, "EffectTick"),
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatusCrystalSpawnTranspiler"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatusCrystalEffectTickPostfix"));
                harmony.Patch(AccessTools.Method(effectType, "DestroyCrystals"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "StatusCrystalDetachPostfix"));
            }
        }

        private static IEnumerable<CodeInstruction> StatusCrystalSpawnTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo spawn = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            MethodInfo capture = AccessTools.Method(typeof(EtgMultiplayerPlugin), "StatusCrystalSpawn");
            StatusCrystalKind kind = __originalMethod.DeclaringType == typeof(GameActorFreezeEffect)
                ? StatusCrystalKind.Freeze : StatusCrystalKind.Cheese;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(spawn))
                {
                    CodeInstruction actor = new CodeInstruction(OpCodes.Ldarg_1);
                    actor.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return actor;
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Ldc_I4, (int)kind);
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        private static GameObject StatusCrystalSpawn(GameObject prefab, Vector3 position,
            Quaternion rotation, bool ignoresPools, GameActor actor,
            RuntimeGameActorEffectData effectData, StatusCrystalKind kind)
        {
            GameObject instance = SpawnManager.SpawnVFX(prefab, position, rotation, ignoresPools);
            EtgMultiplayerPlugin plugin = Instance;
            AIActor enemy = actor as AIActor;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || enemy == null
                || !enemy.IsNormalEnemy || enemy.healthHaver.IsBoss || !enemy.healthHaver.IsAlive)
                return instance;
            int enemyId = plugin.EnemyIdForActor(enemy);
            if (enemyId < 0) return instance;
            int resource = Array.IndexOf(StatusCrystalResources()[(int)kind - 1], prefab);
            if (resource < 0)
            {
                plugin.LogBoth("status crystal resource unresolved kind=" + kind + " prefab=" + prefab.name);
                return instance;
            }
            StatusCrystalHost crystal = new StatusCrystalHost();
            crystal.instance = instance;
            crystal.actor = enemy;
            crystal.effectData = effectData;
            crystal.record.enemyId = (ushort)enemyId;
            crystal.record.kind = kind;
            crystal.record.resource = (byte)resource;
            crystal.record.instance = ++plugin.statusCrystalsTailState.statusCrystalNextInstance;
            crystal.record.rotationW = 1f;
            plugin.statusCrystalHost.Add(instance, crystal);
            return instance;
        }

        private static void StatusCrystalEffectTickPostfix(GameActor actor, RuntimeGameActorEffectData effectData)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || effectData.vfxObjects == null) return;
            foreach (Tuple<GameObject, float> entry in effectData.vfxObjects)
            {
                StatusCrystalHost crystal;
                if (!plugin.statusCrystalHost.TryGetValue(entry.First, out crystal) || crystal.captured) continue;
                bool complete = crystal.record.kind == StatusCrystalKind.Freeze ? actor.IsFrozen : actor.IsCheezen;
                if (complete) plugin.CaptureStatusCrystal(crystal);
            }
        }

        private static void StatusCrystalDetachPostfix(RuntimeGameActorEffectData effectData)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            foreach (StatusCrystalHost crystal in plugin.statusCrystalHost.Values)
                if (crystal.effectData == effectData) plugin.CaptureStatusCrystal(crystal);
        }

        private void CaptureStatusCrystal(StatusCrystalHost crystal)
        {
            StatusCrystalsWire.Record record = crystal.record;
            record.sequence = ++statusCrystalsTailState.statusCrystalSequence;
            record.hostFrame = (uint)Time.frameCount;
            DebrisObject debris = crystal.instance != null ? crystal.instance.GetComponent<DebrisObject>() : null;
            bool detached = debris != null && debris.HasBeenTriggered;
            if (crystal.instance == null || (!detached && !enemyStates.ContainsKey(record.enemyId)))
            {
                record.phase = StatusCrystalPhase.Gone;
                record.flags = 0;
            }
            else
            {
                Transform transform = crystal.instance.transform;
                tk2dSprite sprite = crystal.instance.GetComponent<tk2dSprite>();
                record.phase = detached ? StatusCrystalPhase.Debris : StatusCrystalPhase.Attached;
                Vector3 position = detached ? transform.position : transform.localPosition;
                Quaternion rotation = detached ? transform.rotation : transform.localRotation;
                Vector3 scale = detached ? transform.lossyScale : transform.localScale;
                record.positionX = position.x;
                record.positionY = position.y;
                record.positionZ = position.z;
                record.rotationX = rotation.x;
                record.rotationY = rotation.y;
                record.rotationZ = rotation.z;
                record.rotationW = rotation.w;
                record.scaleX = scale.x;
                record.scaleY = scale.y;
                record.scaleZ = scale.z;
                record.height = sprite.HeightOffGround;
                record.spriteId = (ushort)sprite.spriteId;
                record.flags = 0;
                if (sprite.renderer.enabled) record.flags |= StatusCrystalsWire.Visible;
                if (sprite.FlipX) record.flags |= StatusCrystalsWire.FlipX;
                if (sprite.FlipY) record.flags |= StatusCrystalsWire.FlipY;
                if (crystal.actor != null && sprite.attachParent == crystal.actor.sprite)
                    record.flags |= StatusCrystalsWire.RendererAttached;
                if (sprite.IsPerpendicular) record.flags |= StatusCrystalsWire.Perpendicular;
                if (crystal.instance.activeSelf) record.flags |= StatusCrystalsWire.Active;
                Color32 color = sprite.color;
                record.red = color.r;
                record.green = color.g;
                record.blue = color.b;
                record.alpha = color.a;
                record.sortingLayerId = sprite.renderer.sortingLayerID;
                record.sortingOrder = (short)sprite.SortingOrder;
            }
            crystal.captured = true;
            crystal.record = record;
            statusCrystalsTailState.statusCrystalQueue.Add(record);
        }

        private void TickStatusCrystals(float deltaTime)
        {
            if (!sessionStarted) return;
            if (hosting)
            {
                statusCrystalsTailState.statusCrystalSampleTimer -= deltaTime;
                if (statusCrystalsTailState.statusCrystalSampleTimer <= 0f)
                {
                    statusCrystalsTailState.statusCrystalSampleTimer = 0.05f;
                    foreach (KeyValuePair<GameObject, StatusCrystalHost> kv in statusCrystalHost)
                    {
                        StatusCrystalHost crystal = kv.Value;
                        if (!crystal.captured)
                        {
                            if (kv.Key == null || !enemyStates.ContainsKey(crystal.record.enemyId))
                                statusCrystalsTailState.statusCrystalGone.Add(kv.Key);
                            continue;
                        }
                        CaptureStatusCrystal(crystal);
                        if (crystal.record.phase == StatusCrystalPhase.Gone)
                            statusCrystalsTailState.statusCrystalGone.Add(kv.Key);
                    }
                    foreach (GameObject instance in statusCrystalsTailState.statusCrystalGone) statusCrystalHost.Remove(instance);
                    statusCrystalsTailState.statusCrystalGone.Clear();
                }
                while (statusCrystalsTailState.statusCrystalQueue.Count > 0)
                {
                    int count = Math.Min(StatusCrystalsWire.MaxRecords, statusCrystalsTailState.statusCrystalQueue.Count);
                    if (!BroadcastWorldPacket(StatusCrystalsWire.Build(statusCrystalsTailState.statusCrystalQueue, 0, count,
                        ProtocolRevision))) break;
                    statusCrystalsTailState.statusCrystalQueue.RemoveRange(0, count);
                }
            }
            else
            {
                foreach (StatusCrystalClient crystal in statusCrystalClient.Values)
                    if (crystal.instance == null && crystal.record.phase != StatusCrystalPhase.Gone)
                        ApplyStatusCrystal(crystal);
            }
        }

        private void HandleStatusCrystals(byte[] data)
        {
            GameObject[][] resources = StatusCrystalResources();
            for (int index = 0; index < data[5]; index++)
            {
                StatusCrystalsWire.Record record = StatusCrystalsWire.Read(data, index);
                tk2dSprite prefabSprite = resources[(int)record.kind - 1][record.resource].GetComponent<tk2dSprite>();
                if (record.spriteId >= prefabSprite.Collection.spriteDefinitions.Length)
                {
                    LogBoth("status crystal sprite unresolved kind=" + record.kind + " resource=" + record.resource
                        + " sprite=" + record.spriteId);
                    continue;
                }
                StatusCrystalClient crystal;
                if (!statusCrystalClient.TryGetValue(record.instance, out crystal))
                {
                    crystal = new StatusCrystalClient();
                    statusCrystalClient.Add(record.instance, crystal);
                }
                else if (!SourceTickCodec.IsNewer(record.sequence, crystal.record.sequence)) continue;
                crystal.record = record;
                ApplyStatusCrystal(crystal);
            }
        }

        private void SyncReplicaFrozenFlag(int enemyId, AIActor actor)
        {
            if (actor == null) return;
            bool frozen = false;
            foreach (StatusCrystalClient item in statusCrystalClient.Values)
            {
                if (item.record.enemyId == enemyId
                    && item.record.kind == StatusCrystalKind.Freeze
                    && item.record.phase == StatusCrystalPhase.Attached)
                {
                    frozen = true;
                    break;
                }
            }
            actor.IsFrozen = frozen;
        }

        private void ApplyStatusCrystal(StatusCrystalClient crystal)
        {
            StatusCrystalsWire.Record record = crystal.record;
            EnemyState state;
            AIActor actor = enemyStates.TryGetValue(record.enemyId, out state) ? state.actor : null;
            if (record.phase == StatusCrystalPhase.Gone)
            {
                if (crystal.sprite != null && crystal.sprite.attachParent != null)
                    crystal.sprite.attachParent.DetachRenderer(crystal.sprite);
                UnityEngine.Object.Destroy(crystal.instance);
                crystal.instance = null;
                if (record.kind == StatusCrystalKind.Freeze && actor != null)
                    SyncReplicaFrozenFlag(record.enemyId, actor);
                return;
            }
            if (record.phase == StatusCrystalPhase.Attached
                && (actor == null || IsEnemyTombstoned(record.enemyId))) return;
            if (record.kind == StatusCrystalKind.Freeze && actor != null)
            {
                if (record.phase == StatusCrystalPhase.Attached) actor.IsFrozen = true;
                else SyncReplicaFrozenFlag(record.enemyId, actor);
            }
            if (crystal.instance == null)
            {
                crystal.instance = UnityEngine.Object.Instantiate(
                    StatusCrystalResources()[(int)record.kind - 1][record.resource]);
                crystal.instance.name = "EtgmStatusCrystal_" + record.instance;
                crystal.detached = false;
                foreach (MonoBehaviour behavior in crystal.instance.GetComponentsInChildren<MonoBehaviour>(true))
                    if (!(behavior is tk2dBaseSprite))
                    {
                        behavior.enabled = false;
                        UnityEngine.Object.Destroy(behavior);
                    }
                crystal.sprite = crystal.instance.GetComponent<tk2dSprite>();
            }
            Transform transform = crystal.instance.transform;
            transform.parent = record.phase == StatusCrystalPhase.Attached ? actor.transform : SpawnManager.Instance.VFX;
            Vector3 position = new Vector3(record.positionX, record.positionY, record.positionZ);
            Quaternion rotation = new Quaternion(record.rotationX, record.rotationY, record.rotationZ, record.rotationW);
            if (record.phase == StatusCrystalPhase.Attached)
            {
                transform.localPosition = position;
                transform.localRotation = rotation;
            }
            else
            {
                transform.position = position;
                transform.rotation = rotation;
                if (!crystal.detached)
                {
                    crystal.detached = true;
                    crystal.instance.SetLayerRecursively(LayerMask.NameToLayer("FG_Critical"));
                }
            }
            transform.localScale = new Vector3(record.scaleX, record.scaleY, record.scaleZ);
            tk2dBaseSprite attachParent = (record.flags & StatusCrystalsWire.RendererAttached) != 0 && actor != null
                ? actor.sprite : null;
            if (crystal.sprite.attachParent != attachParent)
            {
                if (crystal.sprite.attachParent != null) crystal.sprite.attachParent.DetachRenderer(crystal.sprite);
                if (attachParent != null) attachParent.AttachRenderer(crystal.sprite);
            }
            crystal.sprite.SetSprite(record.spriteId);
            crystal.sprite.HeightOffGround = record.height;
            crystal.sprite.IsPerpendicular = (record.flags & StatusCrystalsWire.Perpendicular) != 0;
            crystal.sprite.FlipX = (record.flags & StatusCrystalsWire.FlipX) != 0;
            crystal.sprite.FlipY = (record.flags & StatusCrystalsWire.FlipY) != 0;
            crystal.sprite.color = new Color32(record.red, record.green, record.blue, record.alpha);
            crystal.sprite.renderer.sortingLayerID = record.sortingLayerId;
            crystal.sprite.SortingOrder = record.sortingOrder;
            crystal.instance.SetActive((record.flags & StatusCrystalsWire.Active) != 0);
            crystal.sprite.renderer.enabled = (record.flags & StatusCrystalsWire.Visible) != 0;
            crystal.sprite.UpdateZDepth();
        }

        private void ClearStatusCrystals()
        {
            foreach (StatusCrystalClient crystal in statusCrystalClient.Values)
            {
                if (crystal.sprite != null && crystal.sprite.attachParent != null)
                    crystal.sprite.attachParent.DetachRenderer(crystal.sprite);
                UnityEngine.Object.Destroy(crystal.instance);
            }
            statusCrystalClient.Clear();
            statusCrystalHost.Clear();
            statusCrystalsTailState.statusCrystalQueue.Clear();
            statusCrystalsTailState.statusCrystalGone.Clear();
            statusCrystalsTailState.statusCrystalNextInstance = 0;
            statusCrystalsTailState.statusCrystalSequence = 0;
            statusCrystalsTailState.statusCrystalSampleTimer = 0f;
        }
    }
}
