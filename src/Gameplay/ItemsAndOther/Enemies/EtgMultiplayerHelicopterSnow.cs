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
        private static readonly FieldInfo HelicopterSnowBoss = AccessTools.Field(typeof(HelicopterSnowController), "m_helicopter");
        private readonly Dictionary<HelicopterSnowController, IEnumerator> helicopterSnowWaits =
            new Dictionary<HelicopterSnowController, IEnumerator>();

        private void InstallHelicopterSnowHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HelicopterSnowController), "OnEnable"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "HelicopterSnowEnablePrefix"));
        }

        public static bool HelicopterSnowEnablePrefix(HelicopterSnowController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            IEnumerator previous;
            if (plugin.helicopterSnowWaits.TryGetValue(__instance, out previous))
            {
                plugin.StopCoroutine(previous);
                plugin.helicopterSnowWaits.Remove(__instance);
            }
            if (!plugin.IsClient) return true;
            HelicopterSnowBoss.SetValue(__instance, null);
            RoomHandler room = __instance.transform.position.GetAbsoluteRoom();
            IEnumerator pending = plugin.BindHelicopterSnow(__instance, room, plugin.myFloor);
            plugin.helicopterSnowWaits.Add(__instance, pending);
            plugin.StartCoroutine(pending);
            return false;
        }

        private IEnumerator BindHelicopterSnow(HelicopterSnowController helper, RoomHandler room, int floor)
        {
            while (helper != null && helper.isActiveAndEnabled && IsClient && floor == myFloor && room != null)
            {
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != floor || state.guid != "41ee1c8538e8474a82a74c4aff99c712" || actor == null) continue;
                    if (actor.transform.position.GetAbsoluteRoom() != room) continue;
                    HelicopterSnowBoss.SetValue(helper, actor);
                    helicopterSnowWaits.Remove(helper);
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            helicopterSnowWaits.Remove(helper);
        }

        private sealed class MineFlayerTrailOwner
        {
            public AIActor actor;
            public MineFlayerTrailResources resources;
        }

        private sealed class MineFlayerTrailCapture : MineFlayerTrailCaptureLoop.Capture { }

        private sealed class MineFlayerTrailCaptureTailState
        {
            public readonly Dictionary<int, MineFlayerTrailOwner> mineFlayerTrailOwners =
                new Dictionary<int, MineFlayerTrailOwner>();
            public readonly List<uint> mineFlayerTrailRemoved = new List<uint>();
            public object mineFlayerTrailGeneration = new object();
            public Coroutine mineFlayerTrailRoutine;
            public int mineFlayerTrailErrors;
        }

        private readonly MineFlayerTrailCaptureTailState mineFlayerTrailCaptureTailState = new MineFlayerTrailCaptureTailState();
        private readonly Dictionary<uint, MineFlayerTrailCapture> mineFlayerTrailCaptures =
            new Dictionary<uint, MineFlayerTrailCapture>();

        private bool CanCaptureMineFlayerTrails()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private void TickMineFlayerTrailCaptures()
        {
            var tail = mineFlayerTrailCaptureTailState;
            if (!HasLiveBosses || tail.mineFlayerTrailRoutine != null || !CanCaptureMineFlayerTrails()) return;
            tail.mineFlayerTrailRoutine = StartCoroutine(MineFlayerTrailCaptureLoop.Observe(
                new MineFlayerTrailCapturePort(this), mineFlayerTrailCaptures, tail.mineFlayerTrailGeneration, ProjectileSnapshotInterval));
        }

        private void RemoveMineFlayerTrailCapture(uint id)
        {
            MineFlayerTrailCaptureLoop.Remove(new MineFlayerTrailCapturePort(this), mineFlayerTrailCaptures, id);
        }

        private void ClearMineFlayerTrailCaptures()
        {
            MineFlayerTrailCaptureLoop.Clear(new MineFlayerTrailCapturePort(this), mineFlayerTrailCaptures);
        }

        private void MineFlayerTrailCaptureFailed(object error)
        {
            if (++mineFlayerTrailCaptureTailState.mineFlayerTrailErrors <= 8)
                try { LogBoth("Mine Flayer trail observation failed: " + error); } catch { }
        }

        private struct MineFlayerTrailCapturePort : MineFlayerTrailCaptureLoop.IPort<MineFlayerTrailCapture>
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineFlayerTrailCapturePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            private MineFlayerTrailCaptureTailState Tail { get { return owner.mineFlayerTrailCaptureTailState; } }

            public bool CanCapture { get { return owner.CanCaptureMineFlayerTrails(); } }
            public bool HasLiveBosses { get { return owner.HasLiveBosses; } }
            public int Floor { get { return owner.hostFloorCounter; } }
            public object Generation
            {
                get { return Tail.mineFlayerTrailGeneration; }
                set { Tail.mineFlayerTrailGeneration = value; }
            }
            public Coroutine Routine
            {
                get { return Tail.mineFlayerTrailRoutine; }
                set { Tail.mineFlayerTrailRoutine = value; }
            }
            public EtgMultiplayerProjectilesState Projectiles { get { return owner.projectilesState; } }
            public List<uint> Removed { get { return Tail.mineFlayerTrailRemoved; } }

            public bool OwnerChanged(MineFlayerTrailCapture capture)
            {
                EnemyState state;
                return owner.enemyStates.TryGetValue(capture.owner, out state)
                    && (state == null || state.floor != capture.floor
                        || !object.ReferenceEquals(state.actor, capture.actor));
            }

            public AIActor FindActor(int id)
            {
                EnemyState state;
                return owner.enemyStates.TryGetValue(id, out state) && state != null
                    && state.floor == owner.hostFloorCounter && !owner.IsEnemyTombstoned(id) ? state.actor : null;
            }

            public MineFlayerTrailCapture NewCapture() { return new MineFlayerTrailCapture(); }

            public MineFlayerTrailResources Resources(int id, AIActor actor)
            {
                var owners = Tail.mineFlayerTrailOwners;
                MineFlayerTrailOwner resource;
                if (!owners.TryGetValue(id, out resource) || !object.ReferenceEquals(resource.actor, actor))
                {
                    if (!owners.ContainsKey(id) && owners.Count >= 32)
                        throw new System.InvalidOperationException("Mine Flayer trail owner capacity");
                    resource = new MineFlayerTrailOwner { actor = actor };
                    owners[id] = resource;
                    resource.resources = new MineFlayerTrailResources(actor);
                }
                if (resource.resources == null)
                    throw new System.InvalidOperationException("Mine Flayer trail resource unavailable");
                return resource.resources;
            }

            public void Publish(MineFlayerTrailCapture capture) { owner.PublishMineFlayerTrailCapture(capture); }
            public void Failed(object error) { owner.MineFlayerTrailCaptureFailed(error); }
            public void Stop(Coroutine routine) { owner.StopCoroutine(routine); }
            public void ClearScratch()
            {
                Tail.mineFlayerTrailOwners.Clear();
                Tail.mineFlayerTrailRemoved.Clear();
                Tail.mineFlayerTrailErrors = 0;
            }
        }
    }
}
