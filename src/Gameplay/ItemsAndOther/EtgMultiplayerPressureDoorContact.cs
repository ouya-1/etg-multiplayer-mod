using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PressurePixels
        {
            public int x, y, width, height, layer;
            public bool trigger;
            public byte[] mask;
        }

        private sealed class PressureContact
        {
            public Vector3 playerPosition;
            public uint sourceTick;
            public int frame;
            public bool deferred, inverse, overlap;
            public bool moverKnown, playerIsMover;
            // Raw native result: NewPixelsToMove excludes the final LinearCast hit step.
            public int moveX, moveY;
            public Vector2 hitPoint, hitNormal;
            public float hitTime;
            public bool collidedX, collidedY, pushCollision;
            public int collisionType;
            public PressurePixels player, plate;
        }

        private sealed class PressureContactScope
        {
            public EtgMultiplayerPlugin owner;
            public PressureContactScope previous;
            public uint generation;
            public PressurePlate plate;
            public PlayerController player;
            public PressureContact contact;
        }

        private sealed class PressureDoorContact
        {
            public PressureDoorEvent door;
            public PressureContact contact;
        }

        private static readonly System.Reflection.FieldInfo PressureDepressors =
            AccessTools.Field(typeof(PressurePlate), "m_currentDepressors");
        private PressureContactScope activePressureContact;
        private uint pressureContactGeneration;
        private readonly List<PressureDoorContact> pressureDoorContacts = new List<PressureDoorContact>();

        private void InstallPressureDoorContactHooks(Harmony harmony)
        {
            InstallPressureCollisionOriginHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(PressurePlate), "HandleEnterTriggerCollision"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureContactPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureContactFinalizer"));
        }

        public static bool PressureContactPrefix(PressurePlate __instance, SpeculativeRigidbody __0,
            SpeculativeRigidbody __1, CollisionData __2, out object __state)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            if (plugin.sessionStarted && __0 != null)
            {
                PlayerController toucher = __0.GetComponent<PlayerController>();
                if (toucher != null && toucher.IsGhost) return false;
            }
            if (plugin.IsClient && plugin.sessionStarted)
                for (int index = 0; index < plugin.pressureDoorTerminals.Count; index++)
                    if (plugin.pressureDoorTerminals[index].applied
                        && plugin.pressureDoorTerminals[index].plate == __instance) return false;
            // Even an ineligible nested call must hide its parent's contact.
            if (plugin.activePressureContact == null && (!plugin.IsClient || !plugin.sessionStarted)) return true;
            var scope = new PressureContactScope { owner = plugin, previous = plugin.activePressureContact,
                generation = plugin.pressureContactGeneration, plate = __instance };
            plugin.activePressureContact = scope;
            __state = scope;
            try { plugin.SamplePressureContact(scope, __0, __1, __2); }
            catch (Exception e)
            {
                plugin.ReportPressureContactFailure("pressure-contact", "Pressure contact capture failed: " + e.Message);
            }
            return true;
        }

        private void SamplePressureContact(PressureContactScope scope, SpeculativeRigidbody playerBody,
            SpeculativeRigidbody plateBody, CollisionData collision)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm == null ? null : gm.PrimaryPlayer;
            PressurePlate plate = scope.plate;
            if (!IsClient || !sessionStarted || !EnvironmentSceneReady() || localDowned
                || player == null || player.IsGhost || player.healthHaver == null || player.healthHaver.IsDead
                || playerBody == null || playerBody != player.specRigidbody
                || plate == null || plateBody == null || plateBody != plate.specRigidbody
                || (!plate.PlayersCanTrigger && !plate.ArbitraryObjectsCanTrigger)
                || (plate.PlayersCanTrigger && gm.IsFoyer && player.IsDodgeRolling
                    && !player.IsGrounded && !player.IsFlying)) return;
            var depressors = PressureDepressors == null ? null
                : PressureDepressors.GetValue(plate) as HashSet<GameObject>;
            if (depressors == null || depressors.Count != 0) return;
            bool bound = false;
            for (int i = 0; i < pressureDoorBindings.Count; i++)
                if (pressureDoorBindings[i].plate == plate && PressureDoorBindingInWorld(pressureDoorBindings[i]))
                    bound = true;
            if (!bound) return;

            PixelCollider platePixels = null, playerPixels = null;
            if (collision != null)
            {
                // PhysicsEngine sends the plate its own orientation of the collision.
                // The movement has NOT been applied yet; retain it rather than testing
                // current AABBs or substituting a later player pose.
                if (collision.MyRigidbody != plateBody || collision.OtherRigidbody != playerBody
                    || collision.MyPixelCollider == null || collision.OtherPixelCollider == null
                    || !plateBody.PixelColliders.Contains(collision.MyPixelCollider)
                    || !playerBody.PixelColliders.Contains(collision.OtherPixelCollider)
                    || !IsFinite(collision.Contact.x) || !IsFinite(collision.Contact.y)
                    || !IsFinite(collision.Normal.x) || !IsFinite(collision.Normal.y)
                    || !IsFinite(collision.TimeUsed) || collision.TimeUsed < 0f) return;
                platePixels = collision.MyPixelCollider;
                playerPixels = collision.OtherPixelCollider;
            }
            else
            {
                // The foyer's landing callback has no CollisionData. Require a retained
                // native trigger pair and actual pixel contact, not a nearby rectangle.
                if (!gm.IsFoyer || !FindDeferredPressurePair(plateBody, playerBody, out platePixels, out playerPixels))
                    return;
            }
            if (!platePixels.Enabled || !playerPixels.Enabled || (!platePixels.IsTrigger && !playerPixels.IsTrigger))
                return;
            PressurePixels plateCopy = CopyPressurePixels(platePixels), playerCopy = CopyPressurePixels(playerPixels);
            Vector3 position = player.transform.position;
            if (plateCopy == null || playerCopy == null || !IsFinite(position.x)
                || !IsFinite(position.y) || !IsFinite(position.z)) return;
            scope.player = player;
            scope.contact = new PressureContact {
                playerPosition = position, sourceTick = (uint)(Time.unscaledTime * 1000f), frame = Time.frameCount,
                deferred = collision == null, inverse = collision != null && collision.IsInverse,
                overlap = collision != null && collision.Overlap,
                moveX = collision == null ? 0 : collision.NewPixelsToMove.x,
                moveY = collision == null ? 0 : collision.NewPixelsToMove.y,
                hitPoint = collision == null ? new Vector2() : collision.Contact,
                hitNormal = collision == null ? new Vector2() : collision.Normal,
                hitTime = collision == null ? 0f : collision.TimeUsed,
                collidedX = collision != null && collision.CollidedX,
                collidedY = collision != null && collision.CollidedY,
                pushCollision = collision != null && collision.IsPushCollision,
                collisionType = collision == null ? 0 : (int)collision.collisionType,
                player = playerCopy, plate = plateCopy
            };
            ResolvePressureCollisionOrigin(scope.contact, collision, playerPixels);
        }

        partial void InstallPressureCollisionOriginHooks(Harmony harmony);
        partial void ResolvePressureCollisionOrigin(PressureContact contact, CollisionData collision,
            PixelCollider playerPixels);
        partial void ClearPressureCollisionOrigins();

        private static bool FindDeferredPressurePair(SpeculativeRigidbody plateBody, SpeculativeRigidbody playerBody,
            out PixelCollider platePixels, out PixelCollider playerPixels)
        {
            platePixels = playerPixels = null;
            for (int i = 0; i < plateBody.PixelColliders.Count; i++)
            {
                PixelCollider candidate = plateBody.PixelColliders[i];
                if (candidate == null || !candidate.Enabled) continue;
                for (int j = 0; j < candidate.TriggerCollisions.Count; j++)
                {
                    TriggerCollisionData trigger = candidate.TriggerCollisions[j];
                    PixelCollider other = trigger.PixelCollider;
                    if (trigger.SpecRigidbody != playerBody || other == null || !other.Enabled
                        || !playerBody.PixelColliders.Contains(other) || (!candidate.IsTrigger && !other.IsTrigger)
                        || !candidate.Overlaps(other)) continue;
                    platePixels = candidate;
                    playerPixels = other;
                    return true;
                }
            }
            return false;
        }

        private static PressurePixels CopyPressurePixels(PixelCollider collider)
        {
            int width = collider.Width, height = collider.Height;
            if (width <= 0 || height <= 0 || width > 64 || height > 64) return null;
            var copy = new PressurePixels { x = collider.MinX, y = collider.MinY,
                width = width, height = height, layer = (int)collider.CollisionLayer, trigger = collider.IsTrigger,
                mask = new byte[(width * height + 7) / 8] };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    if (collider[x, y])
                    {
                        int bit = y * width + x;
                        copy.mask[bit >> 3] |= (byte)(1 << (bit & 7));
                    }
            return copy;
        }

        public static void PressureDoorContactPrefix(DungeonDoorController __instance, PressurePlate __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            try { plugin.RememberPressureDoorContact(__instance, __0); }
            catch (Exception e)
            {
                plugin.ReportPressureContactFailure("pressure-contact-door", "Pressure door contact failed: " + e.Message);
            }
        }

        private void ReportPressureContactFailure(string key, string message)
        {
            // Observation must not abort the original plate/door callback even when
            // its diagnostic sink is unavailable. Native exceptions are not handled
            // here: the Harmony finalizer returns those unchanged.
            try { EnvironmentLogThrottled(key, message); }
            catch (Exception) { }
        }

        private void RememberPressureDoorContact(DungeonDoorController door, PressurePlate plate)
        {
            PressureContactScope scope = activePressureContact;
            if (!IsClient || !sessionStarted || !EnvironmentSceneReady() || scope == null
                || scope.generation != pressureContactGeneration || scope.contact == null || scope.plate != plate
                || door == null || pressureDoorContacts.Count >= PressureDoorTerminalCapacity) return;
            // Earlier plate subscribers can kill/replace the player or end the session
            // before this door subscriber runs. Entry-time eligibility is not a lease.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (localDowned || gm == null || scope.player == null || gm.PrimaryPlayer != scope.player
                || scope.player.IsGhost || scope.player.healthHaver == null || scope.player.healthHaver.IsDead) return;
            var depressors = PressureDepressors.GetValue(plate) as HashSet<GameObject>;
            if (depressors == null || !depressors.Contains(scope.player.gameObject)) return;
            Vector3 position = door.transform.position, platePosition = plate.transform.position;
            var value = new PressureDoorEvent { DoorId = EnvironmentId(PressureDoorWire.EnvironmentKind, door),
                DoorX = position.x, DoorY = position.y, PlateX = platePosition.x, PlateY = platePosition.y };
            DungeonDoorController boundDoor;
            PressurePlate boundPlate;
            if (!TryFindPressureDoorBinding(value, out boundDoor, out boundPlate)
                || boundDoor != door || boundPlate != plate) return;
            for (int i = 0; i < pressureDoorContacts.Count; i++)
                if (pressureDoorContacts[i].door.DoorId == value.DoorId) return;
            // Only a door callback reached within the native empty-to-occupied call
            // commits evidence. This is not a network request or an open permission.
            pressureDoorContacts.Add(new PressureDoorContact { door = value, contact = scope.contact });
        }

        public static Exception PressureContactFinalizer(Exception __exception, object __state)
        {
            PressureContactScope scope = __state as PressureContactScope;
            if (scope != null && scope.owner.activePressureContact == scope)
                scope.owner.activePressureContact = scope.generation == scope.owner.pressureContactGeneration
                    ? scope.previous : null;
            return __exception;
        }

        private void ClearPressureDoorContacts()
        {
            ClearPressureCollisionOrigins();
            pressureDoorContacts.Clear();
            activePressureContact = null;
            pressureContactGeneration++;
        }
    }
}
