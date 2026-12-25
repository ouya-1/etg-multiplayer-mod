using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        class HarmonyMethod { public HarmonyMethod(Type owner, string method) { throw new NotSupportedException(); } }
        class Harmony
        {
            public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
                HarmonyMethod finalizer = null) { throw new NotSupportedException(); }
        }
        static class AccessTools
        {
            public static FieldInfo Field(Type owner, string name) { return owner.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
            public static MethodInfo Method(Type owner, string name) { throw new NotSupportedException(); }
        }
        class PhysicsEngine { }
        static class Time { public static int frameCount; public static float unscaledTime = 4.5f; }
        static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
        public struct Vector2 { public float x, y; }
        public struct Vector3
        {
            public float x, y, z;
            public RoomHandler room;
            public RoomHandler GetAbsoluteRoom() { return room; }
        }
        public struct Pixels { public int x, y; }
        public class Transform { public Vector3 position; }
        public class GameObject { }
        public class RoomHandler { }
        class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
        class Dungeon { public readonly DungeonData data = new DungeonData(); }
        class GameManager
        {
            public static GameManager Instance;
            public static bool HasInstance { get { return Instance != null; } }
            public bool IsFoyer;
            public readonly Dungeon Dungeon = new Dungeon();
            public readonly PlayerController PrimaryPlayer = new PlayerController();
        }
        public class Component
        {
            public readonly Transform transform = new Transform();
            public bool destroyed;
            public static bool operator ==(Component left, Component right)
            {
                if (ReferenceEquals(left, null)) return ReferenceEquals(right, null) || right.destroyed;
                return ReferenceEquals(right, null) ? left.destroyed : ReferenceEquals(left, right);
            }
            public static bool operator !=(Component left, Component right) { return !(left == right); }
            public override bool Equals(object other) { return ReferenceEquals(this, other); }
            public override int GetHashCode() { return base.GetHashCode(); }
        }
        public class DungeonDoorController : Component
        {
            public int id;
            public RoomHandler upstreamRoom, downstreamRoom;
        }
        public class PressurePlate : Component
        {
            readonly HashSet<GameObject> m_currentDepressors = new HashSet<GameObject>();
            public bool PlayersCanTrigger = true, ArbitraryObjectsCanTrigger;
            public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
            public PressurePlate() { specRigidbody.pixel.IsTrigger = true; }
            public void Occupy(PlayerController player) { m_currentDepressors.Add(player.gameObject); }
            public void Release() { m_currentDepressors.Clear(); }
        }
        public class HealthHaver { public bool IsDead; }
        public class PlayerController : Component
        {
            public bool IsGhost, IsDodgeRolling, IsGrounded, IsFlying;
            public readonly GameObject gameObject = new GameObject();
            public readonly HealthHaver healthHaver = new HealthHaver();
            public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
            public PlayerController() { specRigidbody.player = this; }
        }
        public class SpeculativeRigidbody
        {
            public PlayerController player;
            public readonly List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider() };
            public PixelCollider pixel { get { return PixelColliders[0]; } }
            public T GetComponent<T>() where T : class { return player as T; }
        }
        public class PixelCollider
        {
            public bool Enabled = true, IsTrigger;
            public int Width = 2, Height = 2, MinX, MinY, CollisionLayer;
            public readonly bool[,] pixels = { { true, false }, { false, true } };
            public bool this[int column, int row] { get { return pixels[column, row]; } }
            public readonly List<TriggerCollisionData> TriggerCollisions = new List<TriggerCollisionData>();
            public bool Overlaps(PixelCollider other) { throw new NotSupportedException(); }
        }
        public class TriggerCollisionData { public SpeculativeRigidbody SpecRigidbody; public PixelCollider PixelCollider; }
        public class LinearCastResult { }
        public class CollisionData
        {
            public SpeculativeRigidbody MyRigidbody, OtherRigidbody;
            public PixelCollider MyPixelCollider, OtherPixelCollider;
            public Vector2 Contact, Normal;
            public float TimeUsed = 0.25f;
            public bool IsInverse, Overlap, CollidedX, CollidedY, IsPushCollision;
            public int collisionType;
            public Pixels NewPixelsToMove = new Pixels { x = 3, y = -2 };
            public CollisionData(SpeculativeRigidbody mine, SpeculativeRigidbody other)
            {
                MyRigidbody = mine;
                OtherRigidbody = other;
                MyPixelCollider = mine.pixel;
                OtherPixelCollider = other.pixel;
            }
        }

        static EtgMultiplayerPlugin Instance;
        bool IsClient = true, sessionStarted, localDowned;
        readonly List<string> errors = new List<string>();
        bool EnvironmentSceneReady() { return true; }
        void EnvironmentLogThrottled(string channel, string message) { errors.Add(channel + ": " + message); }
        static int EnvironmentId(byte kind, DungeonDoorController door) { return door.id; }
        static void Check(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException(scenario);
        }

        readonly RoomHandler room = new RoomHandler();
        readonly PressurePlate first = new PressurePlate(), second = new PressurePlate();
        readonly DungeonDoorController door = new DungeonDoorController { id = 11 };
        readonly DungeonDoorController next = new DungeonDoorController { id = 22 };
        readonly DungeonDoorController shared = new DungeonDoorController { id = 33 };
        PlayerController primary { get { return GameManager.Instance.PrimaryPlayer; } }
        SpeculativeRigidbody body { get { return primary.specRigidbody; } }

        void Bind(DungeonDoorController target, PressurePlate plate)
        {
            target.upstreamRoom = room;
            target.transform.position = new Vector3 { x = target.id, y = 7, room = room };
            PressureDoorAssignedPostfix(target, plate);
        }

        static EtgMultiplayerPlugin Scene()
        {
            Time.frameCount = 16;
            GameManager.Instance = new GameManager();
            var scene = Instance = new EtgMultiplayerPlugin();
            GameManager.Instance.Dungeon.data.rooms.Add(scene.room);
            scene.primary.transform.position = new Vector3 { x = 2, y = 6 };
            scene.first.transform.position = new Vector3 { x = 3, y = 6, room = scene.room };
            scene.second.transform.position = new Vector3 { x = 8, y = 6, room = scene.room };
            scene.Bind(scene.door, scene.first);
            scene.Bind(scene.next, scene.second);
            scene.Bind(scene.shared, scene.first);
            scene.sessionStarted = true;
            return scene;
        }

        bool Resolves(DungeonDoorController target, PressurePlate plate)
        {
            var value = new PressureDoorEvent { DoorId = target.id, DoorX = target.transform.position.x,
                DoorY = target.transform.position.y, PlateX = plate.transform.position.x, PlateY = plate.transform.position.y };
            DungeonDoorController foundDoor;
            PressurePlate foundPlate;
            bool found = TryFindPressureDoorBinding(value, out foundDoor, out foundPlate);
            Check(found ? foundDoor == target && foundPlate == plate : foundDoor == null && foundPlate == null,
                "binding returned a different door or plate");
            return found;
        }

        void Bindings()
        {
            PressureDoorAssignedPostfix(door, first);
            PressureDoorAssignedPostfix(shared, first);
            Check(pressureDoorBindings.Count == 3 && Resolves(door, first) && Resolves(shared, first) && Resolves(next, second),
                "duplicate assignment must preserve both doors on a shared plate");
            Check(!Resolves(door, second), "wrong plate resolved");
            door.upstreamRoom = new RoomHandler();
            Check(!Resolves(door, first), "detached door still resolved");
            door.downstreamRoom = room;
            Check(Resolves(door, first), "live downstream room ignored");

            var staleDoor = new DungeonDoorController { id = 44 };
            var stalePlate = new PressurePlate();
            stalePlate.transform.position = second.transform.position;
            var orphan = new DungeonDoorController { id = 55 };
            Bind(staleDoor, first);
            Bind(orphan, stalePlate);
            Check(pressureDoorBindings.Count == 5, "missing setup for invalid binding removal");
            staleDoor.destroyed = true;
            stalePlate.destroyed = true;
            var fresh = new DungeonDoorController { id = 66 };
            Bind(fresh, second);
            Check(pressureDoorBindings.Count == 4 && Resolves(door, first) && Resolves(shared, first)
                && Resolves(next, second) && Resolves(fresh, second), "assignment must prune dead door and dead plate only");
            Bind(new DungeonDoorController { id = shared.id }, first);
            Check(!Resolves(shared, first), "ambiguous same-id same-pose pair must not select a door");
            second.destroyed = true;
            Check(!Resolves(next, second) && pressureDoorBindings.Count == 3 && Resolves(door, first),
                "lookup failed to prune every binding of a destroyed plate");
        }

        static CollisionData Single(SpeculativeRigidbody mover, SpeculativeRigidbody target)
        {
            object state;
            PressureOriginSinglePrefix(mover, mover.pixel, target.pixel, out state);
            var hit = new CollisionData(mover, target);
            PressureOriginSinglePostfix(hit, state);
            return hit;
        }

        void ExpectMover(CollisionData hit, bool? playerMoves, string scenario)
        {
            var contact = new PressureContact();
            ResolvePressureCollisionOrigin(contact, hit, body.pixel);
            Check(contact.moverKnown == playerMoves.HasValue && contact.playerIsMover == playerMoves.GetValueOrDefault(), scenario);
        }

        void Origins()
        {
            var plate = first.specRigidbody;
            object state;
            PressureOriginSinglePrefix(body, body.pixel, body.pixel, out state);
            Check(state == null, "self collision accepted");
            body.PixelColliders.Add(new PixelCollider());
            PressureOriginSinglePrefix(body, body.pixel, body.PixelColliders[1], out state);
            Check(state == null, "two colliders on player body accepted");
            PressureOriginSinglePrefix(plate, body.pixel, plate.pixel, out state);
            Check(state == null, "mover collider not owned by supplied body");
            ExpectMover(Single(new PlayerController().specRigidbody, plate), null, "non-primary mover attributed");
            ExpectMover(Single(body, new PressurePlate().specRigidbody), null, "unbound target attributed");

            var forward = Single(body, plate);
            ExpectMover(forward, true, "player mover missing");
            var reverse = Single(plate, body);
            ExpectMover(reverse, false, "plate mover missing");
            var inverse = new CollisionData(plate, body) { IsInverse = true };
            PressureOriginInversePostfix(forward, inverse);
            ExpectMover(inverse, true, "inverse changed mover to plate");
            PressureOriginCopyPrefix(reverse, inverse, out state);
            PressureOriginSetPostfix(reverse, state);
            ExpectMover(reverse, true, "copy kept old plate mover");
            PressureOriginCopyPrefix(reverse, reverse, out state);
            PressureOriginSetPostfix(reverse, state);
            ExpectMover(reverse, true, "self-copy lost origin");
            PressureOriginCleanupPrefix(inverse);
            ExpectMover(inverse, null, "cleanup left source on pooled collision");
            ExpectMover(reverse, true, "cleaning source invalidated independent copy");
            PressureOriginCopyPrefix(reverse, inverse, out state);
            PressureOriginSetPostfix(reverse, state);
            ExpectMover(reverse, null, "copy from cleaned collision retained old mover");

            var otherDoor = Single(second.specRigidbody, body);
            PressureOriginInversePostfix(forward, otherDoor);
            ExpectMover(otherDoor, null, "inverse crossed to another plate or retained stale origin");
            PressureOriginCopyPrefix(otherDoor, forward, out state);
            PressureOriginSetPostfix(otherDoor, state);
            ExpectMover(otherDoor, null, "copy crossed to another plate");
            forward.OtherPixelCollider = second.specRigidbody.pixel;
            ExpectMover(forward, null, "changed collider inherited first plate origin");
            forward.OtherPixelCollider = plate.pixel;
            PressureOriginSetPrefix(forward, new LinearCastResult(), out state);
            ExpectMover(forward, null, "raw SetAll did not clear pooled source on entry");
            PressureOriginSetPostfix(forward, state);
            ExpectMover(forward, null, "raw cast fabricated movement origin");

            var reused = Single(body, plate);
            PressureOriginSinglePrefix(body, body.pixel, plate.pixel, out state);
            reused.MyRigidbody = new SpeculativeRigidbody();
            PressureOriginSinglePostfix(reused, state);
            ExpectMover(reused, null, "wrong result body retained origin");
            reused.MyRigidbody = body;
            PressureOriginSinglePrefix(body, body.pixel, plate.pixel, out state);
            reused.OtherPixelCollider = second.specRigidbody.pixel;
            PressureOriginSinglePostfix(reused, state);
            ExpectMover(reused, null, "replacement target inherited the first plate's movement");
            var expired = Single(body, plate);
            Time.frameCount++;
            ExpectMover(expired, null, "origin survived frame boundary");
            PressureOriginSinglePrefix(body, body.pixel, plate.pixel, out state);
            ClearPressureDoorContacts();
            PressureOriginSinglePostfix(expired, state);
            ExpectMover(expired, null, "in-flight collision repopulated cleared session");
            Check(errors.Count == 0, string.Join("; ", errors));
        }

        void Trigger(PressurePlate plate, CollisionData hit, Action native)
        {
            object state;
            Check(PressureContactPrefix(plate, body, plate.specRigidbody, hit, out state), "unexpected trigger veto");
            Exception failure = null;
            try { native(); }
            catch (ApplicationException error) { failure = error; }
            Exception result = PressureContactFinalizer(failure, state);
            if (result != null) throw result;
        }

        void Guards()
        {
            var hit = Single(first.specRigidbody, body);
            object state;
            primary.IsGhost = true;
            Check(!PressureContactPrefix(first, body, first.specRigidbody, hit, out state) && state == null
                && activePressureContact == null, "ghost not rejected before native trigger");
            primary.IsGhost = false;
            var terminal = new PressureDoorTerminal { applied = true, plate = first };
            pressureDoorTerminals.Add(terminal);
            Check(!PressureContactPrefix(first, body, first.specRigidbody, hit, out state) && state == null
                && activePressureContact == null, "replayed terminal allowed native trigger");
            Trigger(second, Single(second.specRigidbody, body), () => {
                second.Occupy(primary);
                PressureDoorContactPrefix(next, second);
            });
            Check(pressureDoorContacts.Count == 1 && pressureDoorContacts[0].door.DoorId == next.id,
                "terminal blocked another plate");
            terminal.applied = false;
            Trigger(first, hit, () => {
                PressureDoorContactPrefix(door, first);
                first.Occupy(new PlayerController());
                PressureDoorContactPrefix(door, first);
                first.Occupy(primary);
                primary.healthHaver.IsDead = true;
                PressureDoorContactPrefix(door, first);
                primary.healthHaver.IsDead = false;
            });
            Check(pressureDoorContacts.Count == 1, "absent, foreign or dead depressor authorized contact");
            Trigger(first, hit, () => PressureDoorContactPrefix(door, first));
            Check(pressureDoorContacts.Count == 1, "already occupied plate produced a fresh contact");
            first.Release();
            hit.OtherPixelCollider = new PixelCollider();
            Trigger(first, hit, () => {
                first.Occupy(primary);
                PressureDoorContactPrefix(door, first);
            });
            Check(pressureDoorContacts.Count == 1, "foreign collider produced contact");
            first.Release();
            Trigger(first, Single(first.specRigidbody, body), () => {
                first.Occupy(primary);
                PressureDoorContactPrefix(door, first);
                PressureDoorContactPrefix(shared, first);
            });
            Check(pressureDoorContacts.Count == 3 && pressureDoorContacts[1].door.DoorId == door.id
                && pressureDoorContacts[2].door.DoorId == shared.id
                && pressureDoorContacts[1].contact.moverKnown && !pressureDoorContacts[1].contact.playerIsMover,
                "pending terminal suppressed a valid contact or lost a door on the same plate");
            Check(errors.Count == 0, string.Join("; ", errors));
        }

        void Scopes()
        {
            var source = Single(body, first.specRigidbody);
            var hit = new CollisionData(first.specRigidbody, body) { IsInverse = true };
            PressureOriginInversePostfix(source, hit);
            var failure = new ApplicationException("native trigger");
            Trigger(first, hit, () => {
                var outer = activePressureContact;
                first.Occupy(primary);
                primary.transform.position = new Vector3 { x = 70 };
                body.pixel.pixels[0, 0] = false;
                hit.NewPixelsToMove = new Pixels();
                PressureDoorContactPrefix(next, first);
                second.Occupy(primary);
                PressureDoorContactPrefix(next, second);
                second.Release();
                Check(pressureDoorContacts.Count == 0, "another bound and occupied plate borrowed the active contact");
                Exception caught = null;
                try
                {
                    Trigger(first, hit, () => {
                        PressureDoorContactPrefix(shared, first);
                        throw failure;
                    });
                }
                catch (ApplicationException error) { caught = error; }
                Check(caught == failure && activePressureContact == outer && pressureDoorContacts.Count == 0,
                    "ineligible nested trigger leaked parent evidence or failed to restore it on throw");
                PressureDoorContactPrefix(door, first);
                PressureDoorContactPrefix(door, first);
            });
            PressureDoorContactPrefix(shared, first);
            Check(activePressureContact == null && pressureDoorContacts.Count == 1 && pressureDoorContacts[0].door.DoorId == door.id,
                "completed trigger leaked to another door or duplicated evidence");
            var saved = pressureDoorContacts[0].contact;
            Check(saved.moverKnown && saved.playerIsMover && saved.inverse && saved.moveX == 3 && saved.moveY == -2
                && saved.playerPosition.x == 2 && saved.player.mask[0] == 9 && saved.frame == 16 && saved.sourceTick == 4500,
                "contact did not preserve entry pose, native movement, time, pixel mask and original mover");

            first.Release();
            Exception escaped = null;
            try
            {
                Trigger(first, Single(first.specRigidbody, body), () => {
                    first.Occupy(primary);
                    throw failure;
                });
            }
            catch (ApplicationException error) { escaped = error; }
            PressureDoorContactPrefix(shared, first);
            Check(escaped == failure && activePressureContact == null && pressureDoorContacts.Count == 1,
                "failed outer trigger swallowed the exception or left evidence for the next door");
            var reused = new CollisionData(second.specRigidbody, body);
            PressureOriginInversePostfix(source, reused);
            Trigger(second, reused, () => {
                second.Occupy(primary);
                PressureDoorContactPrefix(next, second);
            });
            Check(pressureDoorContacts.Count == 2 && pressureDoorContacts[1].door.DoorId == next.id
                && !pressureDoorContacts[1].contact.moverKnown && pressureDoorContacts[1].contact.playerPosition.x == 70,
                "fresh contact on the next door inherited the first door's origin or position");
            Check(errors.Count == 0, string.Join("; ", errors));
        }

        public static void RunPressureDoorInteractionsTests()
        {
            Scene().Bindings();
            Scene().Origins();
            Scene().Guards();
            Scene().Scopes();
        }
    }
}
