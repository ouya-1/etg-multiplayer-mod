using System;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ContactFixture
        {
            public EtgMultiplayerPlugin plugin;
            public PressurePlate plate = new PressurePlate();
            public PlayerController player = new PlayerController();
            public DungeonDoorController door;
            public CollisionData collision;
            public PixelCollider platePixels = new PixelCollider { IsTrigger = true, MinX = 10, MinY = 10 };
            public PixelCollider playerPixels = new PixelCollider { MinX = 10, MinY = 10 };
            public ContactFixture()
            {
                plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
                GameManager.HasInstance = true;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                var room = RoomExtensions.Room = new RoomHandler();
                GameManager.Instance.Dungeon.data.rooms.Add(room);
                door = new DungeonDoorController { Id = 71, upstreamRoom = room };
                platePixels.Mask[0, 0] = playerPixels.Mask[0, 0] = true;
                platePixels.Mask[2, 2] = playerPixels.Mask[2, 2] = true;
                plate.specRigidbody.PixelColliders.Add(platePixels);
                player.specRigidbody.PixelColliders.Add(playerPixels);
                collision = new CollisionData { MyRigidbody = plate.specRigidbody,
                    OtherRigidbody = player.specRigidbody, MyPixelCollider = platePixels, OtherPixelCollider = playerPixels,
                    NewPixelsToMove = new IntVector2 { x = -3, y = 2 }, IsInverse = true,
                    Contact = new Vector2(.75f, .25f), Normal = new Vector2(-1, 0),
                    CollidedX = true, TimeUsed = .25f, IsPushCollision = true };
                Time.unscaledTime = 12.5f;
                Time.frameCount = 42;
                player.transform.position = new Vector3 { x = 2, y = 3 };
                PressureDoorAssignedPostfix(door, plate);
            }
            public object Begin()
            {
                object state;
                PressureContactPrefix(plate, player.specRigidbody, plate.specRigidbody, collision, out state);
                return state;
            }
            public void Commit()
            {
                plate.Occupy(player);
                PressureDoorContactPrefix(door, plate);
            }
            public void WireNative()
            {
                door.BeforeTrigger = PressureDoorContactPrefix;
                door.AssignPressurePlate(plate);
            }
            public void NativeEnter()
            {
                object state = Begin();
                Exception nativeError = null;
                try { plate.Depress(player); }
                catch (Exception e) { nativeError = e; throw; }
                finally { PressureContactFinalizer(nativeError, state); }
            }
            public void Enter()
            {
                object state = Begin();
                try { Commit(); }
                finally { PressureContactFinalizer(null, state); }
            }
        }

        private static void TestPressureDoorContact()
        {
            var f = new ContactFixture();
            PressureDoorContactPrefix(f.door, f.plate);
            Check(f.plugin.pressureDoorContacts.Count == 0, "unscoped door replay is not contact");
            object state = f.Begin();
            PressureDoorContactPrefix(f.door, f.plate);
            Check(f.plugin.pressureDoorContacts.Count == 0, "entry prefix alone does not commit contact");
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 1, "native occupied door call commits contact");
            PressureContact sample = f.plugin.pressureDoorContacts[0].contact;
            Check(sample.sourceTick == 12500 && sample.frame == 42 && sample.playerPosition.x == 2
                && sample.moveX == -3 && sample.moveY == 2 && sample.inverse && !sample.deferred,
                "capture preserves event time position and native movement");
            Check(sample.hitPoint.x == .75f && sample.hitPoint.y == .25f
                && sample.hitNormal.x == -1 && sample.hitNormal.y == 0 && sample.hitTime == .25f
                && sample.collidedX && !sample.collidedY && sample.pushCollision && sample.collisionType == 0,
                "capture preserves native hit point normal time axes and collision kind");
            Check(sample.plate.mask.Length == 2 && sample.plate.mask[0] == 1 && sample.plate.mask[1] == 1
                && sample.player.mask[0] == 1 && sample.player.mask[1] == 1,
                "capture packs both pixel masks with row stride and trailing bits");
            f.collision.NewPixelsToMove = new IntVector2();
            f.collision.Contact = f.collision.Normal = new Vector2();
            f.collision.TimeUsed = 0;
            f.collision.CollidedX = f.collision.IsPushCollision = false;
            f.playerPixels.Mask[0, 0] = false;
            f.platePixels.Mask[2, 2] = false;
            f.playerPixels.MinX = 400;
            f.player.transform.position = new Vector3 { x = 500 };
            Time.unscaledTime = 99f;
            Check(sample.moveX == -3 && sample.playerPosition.x == 2 && sample.sourceTick == 12500
                && sample.player.x == 10 && sample.player.mask[0] == 1 && sample.plate.mask[1] == 1
                && sample.hitPoint.x == .75f && sample.hitNormal.x == -1 && sample.hitTime == .25f
                && sample.collidedX && sample.pushCollision,
                "pooled collision and later pose cannot alter captured evidence");
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 1, "contact duplicate does not append");
            var original = new Exception("original native exception");
            Check(PressureContactFinalizer(original, state) == original && f.plugin.activePressureContact == null,
                "finalizer retains original exception and clears scope");
            Check(f.door.IsSealed && f.door.Calls == 0 && f.plugin.broadcasts.Count == 0
                && f.plugin.pressureDoorTerminals.Count == 0, "capture does not invoke door or send authority");

            f = new ContactFixture();
            f.playerPixels.MinX = 7;
            Check(!f.platePixels.Overlaps(f.playerPixels), "swept fixture starts without current overlap");
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1, "native swept contact does not require already applied movement");

            Action<ContactFixture>[] rejected = {
                x => x.plugin.IsClient = false,
                x => x.plugin.sessionStarted = false,
                x => x.plugin.ready = false,
                x => x.plugin.localDowned = true,
                x => x.player.IsGhost = true,
                x => x.player.healthHaver.IsDead = true,
                x => x.player.healthHaver = null,
                x => GameManager.HasInstance = false,
                x => GameManager.Instance.PrimaryPlayer = new PlayerController(),
                x => x.plate.PlayersCanTrigger = false,
                x => x.plate.Occupy(x.player),
                x => x.plugin.pressureDoorBindings.Clear(),
                x => GameManager.Instance.Dungeon.data.rooms.Clear(),
                x => x.collision.MyRigidbody = x.player.specRigidbody,
                x => x.collision.OtherRigidbody = x.plate.specRigidbody,
                x => x.collision.MyPixelCollider = new PixelCollider(),
                x => x.collision.OtherPixelCollider = new PixelCollider(),
                x => x.platePixels.Enabled = false,
                x => x.playerPixels.Enabled = false,
                x => x.platePixels.IsTrigger = false,
                x => x.playerPixels.Width = 65,
                x => x.platePixels.Height = 0,
                x => x.player.transform.position = new Vector3 { z = float.NaN },
                x => x.collision = null,
                x => x.collision.Contact.x = float.NaN,
                x => x.collision.Contact.y = float.PositiveInfinity,
                x => x.collision.Normal.x = float.NegativeInfinity,
                x => x.collision.Normal.y = float.NaN,
                x => x.collision.TimeUsed = float.NaN,
                x => x.collision.TimeUsed = -1
            };
            for (int i = 0; i < rejected.Length; i++)
            {
                f = new ContactFixture();
                rejected[i](f);
                f.Enter();
                Check(f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                    "ineligible contact rejected " + i);
            }
            f = new ContactFixture();
            f.plate.PlayersCanTrigger = false;
            f.plate.ArbitraryObjectsCanTrigger = true;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1, "native arbitrary-object branch can accept local player");

            f = new ContactFixture();
            GameManager.Instance.IsFoyer = true;
            f.player.IsDodgeRolling = true;
            f.player.IsGrounded = false;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 0, "foyer airborne queued entry is not committed contact");
            f.player.IsGrounded = true;
            f.plate.Vacate();
            f.collision = null;
            f.platePixels.TriggerCollisions.Add(new TriggerCollisionData {
                SpecRigidbody = f.player.specRigidbody, PixelCollider = f.playerPixels });
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1 && f.plugin.pressureDoorContacts[0].contact.deferred
                && f.plugin.pressureDoorContacts[0].contact.moveX == 0, "foyer landing uses retained native pixel pair");
            f.plugin.ClearPressureDoorContacts();
            Check(f.plugin.pressureDoorContacts.Count == 0, "contact clear discards retained evidence");
            f.plate.Vacate();
            f.playerPixels.Mask[0, 0] = f.playerPixels.Mask[2, 2] = false;
            f.playerPixels.Mask[1, 1] = true;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 0, "deferred bounds overlap without matching pixels rejected");
            f.playerPixels.Mask[0, 0] = true;
            f.plate.Vacate();
            f.platePixels.TriggerCollisions.Clear();
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 0, "deferred geometric overlap without native trigger pair rejected");

            f = new ContactFixture();
            state = f.Begin();
            var otherPlate = new PressurePlate();
            object nested;
            PressureContactPrefix(otherPlate, f.player.specRigidbody, otherPlate.specRigidbody, f.collision, out nested);
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 0, "ineligible nested call shadows outer contact");
            PressureContactFinalizer(null, nested);
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 1, "outer contact restored after nested call");
            Instance = new EtgMultiplayerPlugin();
            PressureContactFinalizer(null, state);
            Check(f.plugin.activePressureContact == null, "finalizer cleans original owner after singleton replacement");

            f = new ContactFixture();
            state = f.Begin();
            f.plugin.ClearPressureDoorTerminals();
            f.Commit();
            PressureContactFinalizer(null, state);
            Check(f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                "world clear invalidates in-flight contact and finalizer");
            f.plate.Vacate();
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1, "new world scope can capture after clear");
            f.plugin.ClearPressureDoorTerminals();
            Check(f.plugin.pressureDoorContacts.Count == 0, "world clear discards retained contacts");

            f = new ContactFixture();
            state = f.Begin();
            f.plate.Occupy(new PlayerController());
            PressureDoorContactPrefix(f.door, f.plate);
            Check(f.plugin.pressureDoorContacts.Count == 0, "different native occupant cannot commit local player evidence");
            var otherDoor = new DungeonDoorController { Id = 99, upstreamRoom = f.door.upstreamRoom };
            f.plate.Occupy(f.player);
            PressureDoorContactPrefix(otherDoor, f.plate);
            Check(f.plugin.pressureDoorContacts.Count == 0, "unbound door cannot consume contact");
            PressureDoorAssignedPostfix(otherDoor, f.plate);
            PressureDoorContactPrefix(otherDoor, f.plate);
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 2, "one native plate can record distinct bound door consumers");
            PressureContactFinalizer(null, state);
            Action<ContactFixture>[] invalidated = {
                x => x.plugin.localDowned = true,
                x => x.player.IsGhost = true,
                x => x.player.healthHaver.IsDead = true,
                x => x.player.healthHaver = null,
                x => GameManager.Instance.PrimaryPlayer = new PlayerController(),
                x => GameManager.HasInstance = false,
                x => x.plugin.sessionStarted = false,
                x => x.plugin.ready = false
            };
            for (int i = 0; i < invalidated.Length; i++)
            {
                f = new ContactFixture();
                state = f.Begin();
                invalidated[i](f);
                f.Commit();
                PressureContactFinalizer(null, state);
                Check(f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                    "actor invalidated before native door callback rejected " + i);
            }

            f = new ContactFixture();
            state = f.Begin();
            PressureContactFinalizer(new Exception("native admission failed before occupancy"), state);
            f.Commit();
            Check(f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                "native exception before occupancy leaves no stale contact");
            f = new ContactFixture();
            f.playerPixels.ThrowRead = true;
            state = f.Begin();
            f.Commit();
            PressureContactFinalizer(null, state);
            Check(f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                "pixel capture exception leaves native scope clean and uncommitted");
            f = new ContactFixture();
            f.playerPixels.ThrowRead = true;
            f.plugin.throwEnvironmentLog = true;
            bool observerThrew = false;
            state = null;
            try { state = f.Begin(); }
            catch { observerThrew = true; }
            finally { PressureContactFinalizer(null, state); }
            Check(!observerThrew && f.plugin.environmentLogCalls == 1
                && f.plugin.activePressureContact == null && f.plugin.pressureDoorContacts.Count == 0,
                "capture and logging failures cannot escape observer prefix");

            f = new ContactFixture();
            state = f.Begin();
            f.plate.Occupy(f.player);
            f.plugin.pressureDoorContacts.Add(null); // Inject a commit observer failure, not a native failure.
            f.plugin.throwEnvironmentLog = true;
            observerThrew = false;
            try { PressureDoorContactPrefix(f.door, f.plate); }
            catch { observerThrew = true; }
            finally { PressureContactFinalizer(null, state); }
            Check(!observerThrew && f.plugin.environmentLogCalls == 1 && f.plugin.activePressureContact == null,
                "commit and logging failures cannot escape observer prefix");

            f = new ContactFixture();
            f.platePixels.IsTrigger = false;
            f.playerPixels.IsTrigger = true;
            f.collision.Overlap = true;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1 && f.plugin.pressureDoorContacts[0].contact.overlap,
                "player-side trigger and native overlap preserved");
            f = new ContactFixture();
            f.playerPixels.Width = 5;
            f.playerPixels.Height = 3;
            f.playerPixels.Mask[4, 1] = true;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1
                && f.plugin.pressureDoorContacts[0].contact.player.mask.Length == 2
                && f.plugin.pressureDoorContacts[0].contact.player.mask[0] == 1
                && f.plugin.pressureDoorContacts[0].contact.player.mask[1] == 18,
                "asymmetric pixel mask preserves row stride and unused tail bits");
            f = new ContactFixture();
            f.playerPixels.Width = f.playerPixels.Height = 64;
            f.playerPixels.Mask[63, 63] = true;
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == 1
                && f.plugin.pressureDoorContacts[0].contact.player.mask.Length == 512
                && f.plugin.pressureDoorContacts[0].contact.player.mask[511] == 128,
                "largest accepted pixel mask preserves final bit");

            f = new ContactFixture();
            f.WireNative();
            int unrelated = 0;
            f.plate.OnPressurePlateDepressed += p => unrelated++;
            f.NativeEnter();
            f.plate.Vacate();
            f.NativeEnter();
            Check(f.door.Calls == 1 && !f.door.IsSealed && f.plugin.pressureDoorContacts.Count == 1
                && unrelated == 2 && f.plugin.activePressureContact == null,
                "native delegate stand-in consumes door once without replaying unrelated consumers");
            f = new ContactFixture();
            f.WireNative();
            f.playerPixels.ThrowRead = true;
            f.plugin.throwEnvironmentLog = true;
            f.NativeEnter();
            Check(f.door.Calls == 1 && !f.door.IsSealed && f.plate.OnPressurePlateDepressed == null
                && f.plugin.pressureDoorContacts.Count == 0 && f.plugin.activePressureContact == null,
                "capture and log failure do not prevent native one-shot consumption");
            f.playerPixels.ThrowRead = false;
            f.plate.Vacate();
            f.NativeEnter();
            Check(f.door.Calls == 1 && f.plugin.pressureDoorContacts.Count == 0,
                "failed capture cannot assume later step restores consumed subscription");
            f = new ContactFixture();
            f.WireNative();
            f.door.ThrowNative = true;
            Exception observedNative = null;
            try { f.NativeEnter(); }
            catch (Exception e) { observedNative = e; }
            Check(observedNative != null && observedNative.Message == "native substitute failure"
                && f.door.Calls == 1 && f.door.IsSealed && f.plate.OnPressurePlateDepressed == null
                && f.plugin.pressureDoorContacts.Count == 1 && f.plugin.activePressureContact == null,
                "native exception after unsubscribe propagates and contact is not open authority");
            f.plate.Vacate();
            f.NativeEnter();
            Check(f.door.Calls == 1, "failed native open does not resubscribe pressure door");

            f = new ContactFixture();
            object outer = f.Begin();
            object inner = f.Begin();
            f.plugin.ClearPressureDoorTerminals();
            object fresh = f.Begin();
            var nestedError = new Exception("inner native failure");
            Check(PressureContactFinalizer(nestedError, inner) == nestedError
                && f.plugin.activePressureContact == fresh, "old inner finalizer cannot erase new world scope");
            PressureContactFinalizer(null, outer);
            Check(f.plugin.activePressureContact == fresh, "old outer finalizer cannot erase new world scope");
            f.Commit();
            PressureContactFinalizer(null, fresh);
            Check(f.plugin.pressureDoorContacts.Count == 1 && f.plugin.activePressureContact == null,
                "fresh contact survives reset plus nested exceptional unwind");

            f = new ContactFixture();
            for (int i = 0; i < PressureDoorTerminalCapacity; i++)
                f.plugin.pressureDoorContacts.Add(new PressureDoorContact());
            f.Enter();
            Check(f.plugin.pressureDoorContacts.Count == PressureDoorTerminalCapacity, "contact retention is bounded");
        }
    }
}
