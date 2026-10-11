using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool PixelAt(PressurePixels pixels, int worldX, int worldY)
        {
            int x = worldX - pixels.x, y = worldY - pixels.y;
            if (x < 0 || y < 0 || x >= pixels.width || y >= pixels.height) return false;
            int bit = y * pixels.width + x;
            return (pixels.mask[bit >> 3] & (1 << (bit & 7))) != 0;
        }
        private static ContactFixture SweepFixture(int playerX, int playerY, int plateX, int plateY)
        {
            var f = new ContactFixture();
            f.playerPixels.Width = f.playerPixels.Height = f.platePixels.Width = f.platePixels.Height = 1;
            f.playerPixels.MinX = playerX; f.playerPixels.MinY = playerY;
            f.platePixels.MinX = plateX; f.platePixels.MinY = plateY;
            return f;
        }
        private static PressureContact SweepCapture(ContactFixture f, bool playerMoves, IntVector2 movement,
            List<PixelCollider.StepData> explicitSteps = null)
        {
            PixelCollider mover = playerMoves ? f.playerPixels : f.platePixels;
            PixelCollider other = playerMoves ? f.platePixels : f.playerPixels;
            LinearCastResult result;
            bool hit = explicitSteps == null ? mover.LinearCast(other, movement, out result)
                : mover.LinearCast(other, movement, explicitSteps, out result);
            Check(hit, "extracted native LinearCast finds selected contact");
            var original = new CollisionData();
            original.SetAll(result); // Extracted native transfer, not hand-populated hit data.
            original.MyRigidbody = playerMoves ? f.player.specRigidbody : f.plate.specRigidbody;
            original.OtherRigidbody = playerMoves ? f.plate.specRigidbody : f.player.specRigidbody;
            f.collision = playerMoves ? original.GetInverse() : original;
            f.WireNative();
            f.NativeEnter();
            Check(f.plugin.pressureDoorContacts.Count == 1 && f.door.Calls == 1,
                "native-result stand-in enters sampler and one-shot door consumer");
            PressureContact sample = f.plugin.pressureDoorContacts[0].contact;
            float hitTime = sample.hitTime, hitX = sample.hitPoint.x, normalX = sample.hitNormal.x;
            // Use the extracted Cleanup methods to simulate pooled values being reused.
            LinearCastResult.Cleanup(result);
            CollisionData.Cleanup(original);
            CollisionData.Cleanup(f.collision);
            Check(sample.hitTime == hitTime && sample.hitPoint.x == hitX && sample.hitNormal.x == normalX
                && sample.player.mask[0] != 0,
                "extracted pool cleanup cannot mutate retained hit evidence");
            return sample;
        }
        private static void TestPressureNativeSweep()
        {
            int before = checks;
            ContactFixture f = SweepFixture(10, 10, 11, 10);
            Check(!f.playerPixels.Overlaps(f.platePixels), "adjacent single pixels initially do not overlap");
            PressureContact s = SweepCapture(f, true, new IntVector2(1, 0));
            Check(s.inverse && s.moveX == 0 && s.moveY == 0 && s.collidedX && !s.collidedY
                && s.hitTime == 1 && s.hitNormal.x == 1 && s.hitNormal.y == 0
                && s.hitPoint.x == 11.5f / 16 && s.hitPoint.y == 10.5f / 16,
                "adjacent inverse hit preserves last-step evidence despite zero raw movement");
            Check(PixelAt(s.plate, 11, 10) && !PixelAt(s.player, 11, 10) && PixelAt(s.player, 10, 10),
                "raw zero translation is not already-overlapping hit proof");

            f = SweepFixture(10, 10, 11, 10);
            s = SweepCapture(f, false, new IntVector2(-1, 0));
            Check(!s.inverse && s.moveX == 0 && s.hitNormal.x == 1 && s.hitPoint.x == 10.5f / 16,
                "forward plate movement keeps world hit point without inverse reinterpretation");

            f = SweepFixture(7, 10, 10, 10);
            s = SweepCapture(f, true, new IntVector2(3, 0));
            Check(s.moveX == -2 && s.moveY == 0 && s.hitPoint.x == 10.5f / 16
                && !PixelAt(s.player, 10 + s.moveX, 10) && PixelAt(s.player, 10 + s.moveX - 1, 10),
                "nonzero inverse movement still excludes the final native hit step");

            f = SweepFixture(-3, -1, -3, -2);
            s = SweepCapture(f, true, new IntVector2(0, -1));
            Check(!s.collidedX && s.collidedY && s.hitNormal.y == -1
                && s.hitPoint.x == -2.5f / 16 && s.hitPoint.y == -1.5f / 16,
                "negative world pixel centers preserve vertical inverse orientation");

            f = SweepFixture(10, 10, 11, 11);
            s = SweepCapture(f, true, new IntVector2(1, 1));
            Check(s.moveX == 0 && s.moveY == -1 && s.collidedX && !s.collidedY
                && s.hitPoint.x == 11.5f / 16 && s.hitPoint.y == 11.5f / 16,
                "native generated two-axis path reports only the final hit axis");

            f = SweepFixture(10, 10, 11, 11);
            s = SweepCapture(f, true, new IntVector2(1, 1), new List<PixelCollider.StepData> {
                new PixelCollider.StepData(new IntVector2(1, 1), .25f) });
            Check(s.collidedX && s.collidedY && s.moveX == 0 && s.moveY == 0 && s.hitTime == .25f,
                "explicit native-kernel step preserves both collided axes and nonunit time");

            f = SweepFixture(10, 10, 11, 10);
            f.platePixels.NormalModifier = normal => new Vector2(.25f, -2);
            s = SweepCapture(f, true, new IntVector2(1, 0));
            Check(s.hitNormal.x == -.25f && s.hitNormal.y == 2 && s.hitPoint.x == 11.5f / 16
                && s.collidedX && !s.collidedY,
                "NormalModifier prevents treating negated normal as actual final movement");

            // Sparse target: bounds intersect after step one, but only step two hits a set bit.
            f = SweepFixture(10, 10, 11, 10);
            f.platePixels.Width = 2;
            f.platePixels.Mask[0, 0] = false;
            f.platePixels.Mask[1, 0] = true;
            s = SweepCapture(f, true, new IntVector2(2, 0));
            Check(s.moveX == -1 && s.hitPoint.x == 12.5f / 16 && s.plate.mask[0] == 2,
                "native sparse mask skips AABB-only contact and reports actual hit pixel");

            f = SweepFixture(10, 10, 11, 10);
            f.platePixels.Mask[0, 0] = false;
            LinearCastResult miss;
            Check(!f.playerPixels.LinearCast(f.platePixels, new IntVector2(1, 0), out miss),
                "native kernel rejects absent target pixel despite intersecting bounds");
            f.platePixels.Mask[0, 0] = true;
            f.platePixels.DirectionIgnorer = move => true;
            Check(!f.playerPixels.LinearCast(f.platePixels, new IntVector2(1, 0), out miss) && miss == null,
                "native direction admission can reject an otherwise valid pixel hit");
            f.platePixels.DirectionIgnorer = null;
            f.playerPixels.Enabled = false;
            Check(!f.playerPixels.LinearCast(f.platePixels, new IntVector2(1, 0), out miss),
                "native disabled collider does not generate contact");
            TestPressureCollisionCopies();
            TestPressureCollisionOrigins();
            Console.WriteLine("NATIVE-SWEEP checks=" + (checks - before)
                + " extractedNativeMethods=true engineScheduling=false nativeUnityExecution=false");
        }

        private static void TestPressureCollisionCopies()
        {
            ContactFixture f = SweepFixture(7, 10, 10, 10);
            LinearCastResult result;
            Check(f.playerPixels.LinearCast(f.platePixels, new IntVector2(3, 0), out result),
                "copy-chain starts with an extracted native hit");
            var original = new CollisionData();
            original.SetAll(result);
            original.MyRigidbody = f.player.specRigidbody;
            original.OtherRigidbody = f.plate.specRigidbody;
            var copied = new CollisionData();
            copied.SetAll(original);
            LinearCastResult.Cleanup(result);
            CollisionData.Cleanup(original);
            Check(copied.MyRigidbody == f.player.specRigidbody
                && copied.OtherRigidbody == f.plate.specRigidbody
                && copied.MyPixelCollider == f.playerPixels && copied.OtherPixelCollider == f.platePixels
                && copied.NewPixelsToMove.x == 2 && copied.TimeUsed == 1f && copied.CollidedX,
                "native collision copy survives source pool cleanup");

            CollisionData inverse = copied.GetInverse();
            f.collision = new CollisionData();
            f.collision.SetAll(inverse);
            CollisionData.Cleanup(copied);
            CollisionData.Cleanup(inverse);
            f.WireNative();
            f.NativeEnter();
            Check(f.plugin.pressureDoorContacts.Count == 1,
                "copied inverse reaches the exact plate consumer after source cleanup");
            if (f.plugin.pressureDoorContacts.Count != 1) return;
            PressureContact sample = f.plugin.pressureDoorContacts[0].contact;
            Check(sample.inverse && sample.moveX == -2 && sample.hitTime == 1f
                && sample.hitPoint.x == 10.5f / 16 && sample.hitPoint.y == 10.5f / 16
                && sample.hitNormal.x == 1 && sample.collidedX && !sample.collidedY,
                "native copy preserves inverse hit evidence without reinterpreting it");

            CollisionData twice = f.collision.GetInverse();
            Check(twice.IsInverse && twice.MyRigidbody == f.player.specRigidbody
                && twice.MyPixelCollider == f.playerPixels && twice.NewPixelsToMove.x == 2,
                "GetInverse sets a flag rather than toggling orientation parity");
            CollisionData.Cleanup(twice);
            CollisionData.Cleanup(f.collision);
            Check(sample.moveX == -2 && sample.hitPoint.x == 10.5f / 16,
                "copied contact sample is independent of later pool cleanup");
        }

        // Call the real hook bodies around the extracted methods; Harmony dispatch
        // itself remains outside this fixture.
        private static void TraceSet(CollisionData target, LinearCastResult source)
        {
            object state, caller;
            SpeculativeRigidbody player = GameManager.Instance.PrimaryPlayer.specRigidbody;
            SpeculativeRigidbody body = player.PixelColliders.Contains(source.MyPixelCollider) ? player
                : Instance.pressureDoorBindings[0].plate.specRigidbody;
            PressureOriginSinglePrefix(body, source.MyPixelCollider, source.OtherPixelCollider, out caller);
            PressureOriginSetPrefix(target, source, out state);
            target.SetAll(source);
            PressureOriginSetPostfix(target, state);
            target.MyRigidbody = body;
            PressureOriginSinglePostfix(target, caller);
        }

        private static void TraceCopy(CollisionData target, CollisionData source)
        {
            object state;
            PressureOriginCopyPrefix(target, source, out state);
            target.SetAll(source);
            PressureOriginSetPostfix(target, state);
        }

        private static CollisionData TraceInverse(CollisionData source)
        {
            CollisionData target = source.GetInverse();
            PressureOriginInversePostfix(source, target);
            return target;
        }

        private static void TestPressureCollisionOrigins()
        {
            ContactFixture f = SweepFixture(7, 10, 10, 10);
            LinearCastResult result;
            Check(f.playerPixels.LinearCast(f.platePixels, new IntVector2(3, 0), out result),
                "origin fixture starts from native cast");
            var source = new CollisionData();
            TraceSet(source, result);
            source.MyRigidbody = f.player.specRigidbody;
            source.OtherRigidbody = f.plate.specRigidbody;
            TraceCopy(source, source);
            Check(f.plugin.FindPressureOrigin(source) != null,
                "self-copy preserves source before destination invalidation");
            f.collision = TraceInverse(source);
            CollisionData twice = TraceInverse(f.collision);
            Check(twice.IsInverse && f.plugin.FindPressureOrigin(twice).mover == f.playerPixels,
                "origin mover survives twice-inverse independently of inverse flag");
            var copy = new CollisionData();
            TraceCopy(copy, f.collision);
            PressureOriginCleanupPrefix(source);
            CollisionData.Cleanup(source);
            PressureOriginCleanupPrefix(f.collision);
            CollisionData.Cleanup(f.collision);
            f.collision = copy;
            f.WireNative();
            f.NativeEnter();
            Check(f.plugin.pressureDoorContacts.Count == 1
                && f.plugin.pressureDoorContacts[0].contact.moverKnown
                && f.plugin.pressureDoorContacts[0].contact.playerIsMover,
                "native contact consumes surviving copy origin after source cleanup");
            Time.frameCount++;
            Check(f.plugin.FindPressureOrigin(copy) == null, "origin cannot cross frame boundary");
            Time.frameCount--;
            f.plugin.ClearPressureDoorContacts();
            Check(f.plugin.FindPressureOrigin(copy) == null, "origin cannot cross scene generation");
            object late;
            PressureOriginSinglePrefix(f.player.specRigidbody, f.playerPixels, f.platePixels, out late);
            source.SetAll(result);
            source.MyRigidbody = f.player.specRigidbody;
            f.plugin.ClearPressureDoorContacts();
            PressureOriginSinglePostfix(source, late);
            Check(f.plugin.FindPressureOrigin(source) == null,
                "scene reset during native assignment cannot publish captured origin");
            PressureOriginSetPrefix(source, result, out late);
            source.SetAll(result);
            PressureOriginSetPostfix(source, late);
            Check(f.plugin.FindPressureOrigin(source) == null,
                "unscoped result assignment does not establish original caller");
            PressureOriginSinglePrefix(f.player.specRigidbody, f.playerPixels, f.platePixels, out late);
            source.MyPixelCollider = f.platePixels;
            source.OtherPixelCollider = f.playerPixels;
            PressureOriginSinglePostfix(source, late);
            Check(f.plugin.FindPressureOrigin(source) == null,
                "pre-collision result reversal cannot impersonate original caller");

            TraceSet(source, result);
            object interrupted;
            PressureOriginCopyPrefix(source, new CollisionData(), out interrupted);
            Check(f.plugin.FindPressureOrigin(source) == null && interrupted == null,
                "failed or unobserved overwrite invalidates destination before native call");
            TraceSet(source, result);
            PressureOriginCleanupPrefix(source);
            Check(f.plugin.FindPressureOrigin(source) == null, "pool cleanup invalidates tracked object");
            TraceSet(source, result);
            source.OtherPixelCollider = new PixelCollider();
            Check(f.plugin.FindPressureOrigin(source) == null, "changed collider pair cannot reuse origin");

            // A plate moving toward the player is distinct from player movement.
            LinearCastResult reverse;
            Check(f.platePixels.LinearCast(f.playerPixels, new IntVector2(-3, 0), out reverse),
                "plate-origin fixture starts from native cast");
            TraceSet(source, reverse);
            var sample = new PressureContact();
            f.plugin.ResolvePressureCollisionOrigin(sample, source, f.playerPixels);
            Check(sample.moverKnown && !sample.playerIsMover, "plate mover is not inferred to be player");
            CollisionData plateInverse = TraceInverse(source);
            f.plugin.ResolvePressureCollisionOrigin(sample, plateInverse, f.playerPixels);
            Check(sample.moverKnown && !sample.playerIsMover && plateInverse.IsInverse,
                "inverse flag cannot turn a plate mover into a player mover");
            for (int i = 0; i < PressureDoorTerminalCapacity + 20; i++)
                TraceSet(new CollisionData(), result);
            Check(f.plugin.pressureCollisionOrigins.Count == PressureDoorTerminalCapacity,
                "origin side table has bounded capacity");
            Time.frameCount++;
            TraceSet(new CollisionData(), result);
            Check(f.plugin.pressureCollisionOrigins.Count == 1, "new frame prunes retained origins");
        }
    }
}
