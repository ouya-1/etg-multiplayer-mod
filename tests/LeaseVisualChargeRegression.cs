using System;
using UnityEngine;

// Compiles with the unchanged product charge/muzzle/eyes code and the existing
// deterministic Unity boundary fixture. No native Unity or game code is executed.
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void LeaseChargeCheck(bool value, string name)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + name);
        }
        public static int RunLeaseChargeRegression()
        {
            int original = Main();
            checks = failures = 0;
            LeaseChargeCheck(original == 0, "charge and eyes suite");
            LeaseChargeOwnerCases(); LeaseChargeCatalogCases(); LeaseCannonPoolCases();
            Console.WriteLine("Lease visual charge: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
        private static void LeaseChargeOwnerCases()
        {
            var host = Plugin(false);
            var actor = host.enemyStates[0].actor;
            var controller = actor.GetComponent<BeholsterController>();
            NativeSprite(controller.chargeUpVfx);
            BeholsterChargePostfix(controller);
            var replacement = new GameObject("same-id-new-beholster").AddComponent<AIActor>();
            var next = replacement.gameObject.AddComponent<BeholsterController>();
            next.aiActor = replacement; next.chargeUpVfx = Pool("new-up"); next.chargeDownVfx = Pool("new-down");
            var native = NativeSprite(next.chargeUpVfx); native.transform.position = new Vector3(91,92,93);
            host.enemyStates[0].actor = replacement;
            BeholsterChargePostfix(next);
            LeaseChargeCheck(host.chargeOwners[0].actor == replacement
                && Last(host).Sprites.Length == 1 && Last(host).Sprites[0].X == 91,
                "Beholster replacement owner cannot retain old source registry");
            host.ClearBeholsterCharge();
            BeholsterChargePostfix(next); // Independently prime the component-replacement case.
            var another = replacement.gameObject.AddComponent<BeholsterController>();
            another.aiActor = replacement; another.chargeUpVfx = Pool("component-up"); another.chargeDownVfx = Pool("component-down");
            native = NativeSprite(another.chargeUpVfx); native.transform.position = new Vector3(81,82,83);
            BeholsterChargePostfix(another);
            LeaseChargeCheck(host.chargeOwners[0].controller == another
                && Last(host).Sprites.Length == 1 && Last(host).Sprites[0].X == 81,
                "Beholster same-actor controller replacement obtains exact owner lease");
            host.ClearBeholsterCharge();

            host = Plugin(false); actor = host.enemyStates[0].actor; controller = actor.GetComponent<BeholsterController>();
            NativeSprite(controller.chargeUpVfx); host.enemyStates[0].floor--;
            BeholsterChargePostfix(controller);
            LeaseChargeCheck(host.chargeOwners.Count == 0 && host.sent.Count == 0,
                "wrong-floor first callback cannot consume owner capacity");
            host.ClearBeholsterCharge(); // The tombstone assertion is independent of wrong-floor allocation.
            host.enemyStates[0].floor++; host.tombstones.Add(0);
            BeholsterChargePostfix(controller);
            LeaseChargeCheck(host.chargeOwners.Count == 0 && host.sent.Count == 0,
                "tombstoned first callback cannot consume owner capacity");
            host.tombstones.Clear(); BeholsterChargePostfix(controller);
            LeaseChargeCheck(host.chargeOwners.Count == 1 && Last(host).Sprites.Length == 1,
                "valid host owner remains admitted after rejected callbacks");
            host.enemyStates.Clear(); Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
            LeaseChargeCheck(host.chargeOwners.Count == 0, "owner disappearance releases source references");
            host.ClearBeholsterCharge();

            host = Plugin(false); actor = host.enemyStates[0].actor; controller = actor.GetComponent<BeholsterController>();
            NativeSprite(controller.chargeUpVfx); BeholsterChargePostfix(controller);
            host.chargeOwners[0].nextId = uint.MaxValue;
            NativeSprite(controller.chargeDownVfx); BeholsterChargePostfix(controller);
            LeaseChargeCheck(Last(host).Sprites.Length == 2 && Last(host).Sprites[0].Id != Last(host).Sprites[1].Id,
                "retained pool discovery wrap skips live lease identity");
            host.ClearBeholsterCharge();
        }
        private static void LeaseChargeCatalogCases()
        {
            var client = Plugin(true);
            var controller = client.enemyStates[0].actor.GetComponent<BeholsterController>();
            var template = SingleChargePrefab(controller.chargeUpVfx).GetComponent<tk2dSprite>();
            var animator = template.GetComponent<tk2dSpriteAnimator>();
            animator.Library.clips[0].frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = template.Collection },
                new tk2dSpriteAnimationFrame { spriteCollection = template.Collection } };
            client.HandleBeholsterCharge(Packet(1,1)); client.TickBeholsterCharge(.06f);
            LeaseChargeCheck(client.chargeViews[0].sprites.Count == 1,
                "same exact collection repeated in animation is unambiguous");
            client.ClearBeholsterCharge();
            var distinct = Collection(template.Collection.name);
            animator.Library.clips[0].frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = distinct } };
            client.HandleBeholsterCharge(Packet(2,1)); client.TickBeholsterCharge(.06f);
            LeaseChargeCheck(client.chargeViews[0].sprites.Count == 0 && client.chargeResourceErrors != 0,
                "same-name distinct collection is not silently selected as resource");
            client.ClearBeholsterCharge();
        }
        private static void LeaseCannonPoolCases()
        {
            var host = CannonPlugin(false);
            var actor = host.enemyStates[0].actor;
            NativeSprite(CannonbalrogEyePool(actor, 4));
            CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
            uint oldId = Last(host).Sprites[0].Id;
            VFXPool replacement = Pool("replacement-eye");
            var native = NativeSprite(replacement);
            native.transform.position = new Vector3(71, 72, 73);
            actor.aiAnimator.OtherVFX[1].vfxPool = replacement;
            CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
            LeaseChargeCheck(Last(host).Sprites.Length == 1 && Last(host).Sprites[0].X == 71
                && Last(host).Sprites[0].Id != oldId, "same actor replacement eye pool obtains fresh source lease");
            actor.aiAnimator.OtherVFX.Clear();
            Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
            LeaseChargeCheck(Last(host).Sprites.Length == 0, "removed eye catalog cannot retain previous pool sources");
            host.ClearBeholsterCharge();

            host = CannonPlugin(false); actor = host.enemyStates[0].actor;
            NativeSprite(CannonbalrogEyePool(actor, 4));
            CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
            var frame = Last(host);
            var client = CannonPlugin(true);
            client.HandleBeholsterCharge(host.sent[host.sent.Count - 1]); client.TickBeholsterCharge(.06f);
            var clientActor = client.enemyStates[0].actor;
            var old = client.chargeViews[0].sprites[frame.Sprites[0].Id];
            replacement = Pool("replacement-eye");
            SingleChargePrefab(replacement).GetComponent<tk2dSprite>().Collection = Collection("replacement-eye");
            clientActor.aiAnimator.OtherVFX[1].vfxPool = replacement;
            var part = frame.Sprites[0];
            part.Id += 10; part.Collection = BossChildrenWire.Key("replacement-eye");
            frame.Sprites = new[] { part }; frame.Sequence++;
            client.HandleBeholsterCharge(BeholsterChargeWire.Encode(frame, ProtocolRevision));
            client.TickBeholsterCharge(.06f);
            LeaseChargeCheck(client.chargeViews[0].sprites.ContainsKey(part.Id)
                && old.gameObject.destroyed, "client exact pool replacement invalidates cached template");
            client.ClearBeholsterCharge();
        }
    }
}
public static class LeaseVisualChargeEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunLeaseChargeRegression(); }
}
