using System;
using System.Collections.Generic;
using UnityEngine;

public partial class AIActor { public AIAnimator aiAnimator; }
public class AIAnimator : Component
{
    public class NamedVFXPool { public string name; public VFXPool vfxPool; }
    public AIActor aiActor;
    public List<NamedVFXPool> OtherVFX = new List<NamedVFXPool>();
    public int NativeCalls;
    public void PlayVfx(string name, Vector2? normal, Vector2? velocity, Vector2? position) { NativeCalls++; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static AIActor CannonActor()
        {
            var actor = new GameObject("Cannonbalrog").AddComponent<AIActor>();
            actor.EnemyGuid = CannonbalrogEyeGuid;
            actor.aiAnimator = actor.gameObject.AddComponent<AIAnimator>();
            actor.aiAnimator.aiActor = actor;
            foreach (string name in new[] { "pound_vfx", "eyeflash", "shoot_vfx" })
            {
                VFXPool pool = Pool(name);
                pool.effects[0].effects[0].effect.GetComponent<tk2dSprite>().Collection = Collection(name);
                actor.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = name, vfxPool = pool });
            }
            return actor;
        }
        private static EtgMultiplayerPlugin CannonPlugin(bool client)
        {
            Time.unscaledTime = 10;
            var plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            plugin.enemyStates[0] = new EnemyState { actor = CannonActor() };
            if (!client) plugin.RegisterChargeCandidate(0, plugin.enemyStates[0]);
            Instance = plugin;
            return plugin;
        }
        private static void CannonbalrogEyeCases()
        {
            CannonbalrogPoolCases();
            CannonbalrogCaptureCases();
            CannonbalrogGuardCases();
            CannonbalrogViewCases();
        }
        private static void CannonbalrogPoolCases()
        {
            var actor = CannonActor();
            Check(CannonbalrogEyePool(actor, 4) == actor.aiAnimator.OtherVFX[1].vfxPool
                && CannonbalrogEyePool(actor, 5) == actor.aiAnimator.OtherVFX[2].vfxPool,
                "cannon exact named pools");
            Check(CannonbalrogEyePool(actor, 1) == null && CannonbalrogEyePool(actor, 3) == null
                && CannonbalrogEyePool(actor, 6) == null, "cannon unrelated kinds rejected");
            actor.EnemyGuid += "0";
            Check(CannonbalrogEyePool(actor, 4) == null, "cannon exact guid required for resource");
            actor.EnemyGuid = CannonbalrogEyeGuid;
            actor.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = "eyeflash", vfxPool = Pool("other") });
            Check(CannonbalrogEyePool(actor, 4) == null, "cannon ambiguous pool rejected");
            actor.aiAnimator.OtherVFX.RemoveAt(3);
            actor.aiAnimator.OtherVFX[1].name = "EyeFlash";
            Check(CannonbalrogEyePool(actor, 4) == null, "cannon exact pool spelling required");
            actor.aiAnimator.OtherVFX.Clear();
            actor.aiAnimator.OtherVFX.Add(null);
            Check(CannonbalrogEyePool(actor, 4) == null, "cannon missing pool rejected");
            actor.aiAnimator.OtherVFX = null;
            Check(CannonbalrogEyePool(actor, 4) == null, "cannon missing list rejected");
            actor.aiAnimator = null;
            Check(CannonbalrogEyePool(actor, 4) == null && CannonbalrogEyePool(null, 5) == null,
                "cannon missing actor animator rejected");
        }
        private static void CannonbalrogCaptureCases()
        {
            var plugin = CannonPlugin(false);
            var actor = plugin.enemyStates[0].actor;
            var flashPool = CannonbalrogEyePool(actor, 4);
            var loopPool = CannonbalrogEyePool(actor, 5);
            var flash = NativeSprite(flashPool); var loop = NativeSprite(loopPool);
            NativeSprite(actor.aiAnimator.OtherVFX[0].vfxPool);
            var harmony = new HarmonyLib.Harmony();
            plugin.InstallCannonbalrogEyeHooks(harmony);
            Check(harmony.Patched.Count == 1 && harmony.Patched[0] == "PlayVfx:postfix",
                "cannon native completed event hook installed");
            CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
            var first = Last(plugin);
            bool pair = first != null && first.Sprites.Length == 2;
            Check(pair && first.Sprites[0].Kind == 4 && first.Sprites[1].Kind == 5,
                "cannon both native eye pools captured");
            uint flashId = pair ? first.Sprites[0].Id : 0;
            uint loopId = pair ? first.Sprites[1].Id : 0;
            Check(flashPool.Observations == 1 && loopPool.Observations == 1
                && actor.aiAnimator.OtherVFX[0].vfxPool.Observations == 0 && actor.aiAnimator.NativeCalls == 0
                && flashPool.SpawnCalls == 0 && loopPool.SpawnCalls == 0, "cannon capture is native read only");
            flash.SetSprite(flash.Collection, 2); flash.transform.position = new Vector3(8, 9, 10);
            flash.HeightOffGround = .1f; flash.transform.parent = null;
            loop.transform.parent = actor.transform; loop.transform.position = new Vector3(11, 12, 13);
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            var moved = Last(plugin);
            Check(moved != null && moved.Sprites.Length == 2 && moved.Sprites[0].Id == flashId
                && moved.Sprites[0].Frame == 2 && moved.Sprites[0].X == 8 && moved.Sprites[0].Height == .1f
                && moved.Sprites[1].Id == loopId && moved.Sprites[1].X == 11,
                "cannon attached and orphaned authoritative frames sampled");
            int before = plugin.sent.Count;
            plugin.TickBeholsterCharge(.001f);
            Check(plugin.sent.Count == before, "cannon regular sampling bounded");
            loop.renderer.enabled = false;
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin) != null && Last(plugin).Sprites.Length == 1
                && Last(plugin).Sprites[0].Kind == 4, "cannon hidden eye loop omitted");
            flash.gameObject.activeInHierarchy = false; loop.gameObject.activeInHierarchy = false;
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin) != null && Last(plugin).Sprites.Length == 0, "cannon native end captured");
            flash.gameObject.activeInHierarchy = true;
            CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
            Check(Last(plugin) != null && Last(plugin).Sprites.Length == 1 && Last(plugin).Sprites[0].Id != flashId,
                "cannon pooled reuse gets new identity");
            actor.healthHaver.IsDead = true;
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin) != null && Last(plugin).Sprites.Length == 0, "cannon death clears retained effects");
            var replacement = CannonActor(); plugin.enemyStates[0].actor = replacement;
            // Pool assets can be shared by different actor leases.
            replacement.aiAnimator.OtherVFX = actor.aiAnimator.OtherVFX;
            flash.gameObject.activeInHierarchy = false;
            NativeSprite(CannonbalrogEyePool(replacement, 5));
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeOwners.ContainsKey(0) && plugin.chargeOwners[0].actor == replacement
                && Last(plugin) != null && Last(plugin).Sprites.Length == 1 && Last(plugin).Sprites[0].Kind == 5,
                "cannon replacement does not inherit old effects");
            plugin.enemyStates.Clear();
            Time.unscaledTime += .06f; plugin.TickBeholsterCharge(.06f);
            Check(plugin.chargeOwners.Count == 0, "cannon absent owner retired");
            plugin = CannonPlugin(false); actor = plugin.enemyStates[0].actor;
            NativeSprite(CannonbalrogEyePool(actor, 4));
            plugin.TickBeholsterCharge(.06f);
            Check(Last(plugin) != null && Last(plugin).Sprites.Length == 1 && Last(plugin).Sprites[0].Kind == 4,
                "cannon pre-enrollment native event catches up");
            plugin.ClearBeholsterCharge();
            Check(plugin.chargeOwners.Count == 0, "cannon world clear releases native references");
        }
        private static void CannonbalrogGuardCases()
        {
            Action<EtgMultiplayerPlugin, AIActor>[] guards = {
                (p,a) => p.IsClient = true, (p,a) => p.hosting = false,
                (p,a) => p.sessionStarted = false, (p,a) => p.ready = false,
                (p,a) => a.EnemyGuid += "0", (p,a) => a.CompanionOwner = new object(),
                (p,a) => a.IsGone = true, (p,a) => a.healthHaver.IsDead = true,
                (p,a) => a.healthHaver = null, (p,a) => p.enemyStates[0].floor--,
                (p,a) => p.tombstones.Add(0)
            };
            for (int i = 0; i < guards.Length; i++)
            {
                var plugin = CannonPlugin(false); var actor = plugin.enemyStates[0].actor;
                NativeSprite(CannonbalrogEyePool(actor, 4));
                // A cached owner must still be subject to every admission guard.
                plugin.TrackCannonbalrogEyeOwner(0, actor);
                guards[i](plugin, actor);
                Check(plugin.TrackCannonbalrogEyeOwner(0, actor) == null, "cannon owner guard " + i);
                CannonbalrogEyePostfix(actor.aiAnimator, "eyeflash");
                Check(plugin.sent.Count == 0, "cannon hook guard " + i);
            }
            var host = CannonPlugin(false); var source = host.enemyStates[0].actor;
            Check(host.TrackCannonbalrogEyeOwner(-1, source) == null
                && host.TrackCannonbalrogEyeOwner(65536, source) == null
                && host.TrackCannonbalrogEyeOwner(1, source) == null
                && host.TrackCannonbalrogEyeOwner(0, CannonActor()) == null, "cannon authoritative identity required");
            CannonbalrogEyePostfix(source.aiAnimator, "pound_vfx");
            var other = new GameObject("child animator").AddComponent<AIAnimator>(); other.aiActor = source;
            CannonbalrogEyePostfix(other, "eyeflash");
            Check(host.chargeOwners.Count == 0 && host.sent.Count == 0, "cannon unrelated event animator ignored");
            for (int i = 1; i <= BeholsterChargeWire.MaxOwners; i++)
                host.chargeOwners[i] = new ChargeOwner { actor = CannonActor() };
            Check(host.TrackCannonbalrogEyeOwner(0, source) == null
                && host.chargeOwners.Count == BeholsterChargeWire.MaxOwners, "cannon owner capacity bounded");
            host.chargeOwners.Remove(1);
            Check(host.TrackCannonbalrogEyeOwner(0, source) != null, "cannon released owner slot reusable");
        }
        private static void CannonbalrogViewCases()
        {
            var host = CannonPlugin(false); var actor = host.enemyStates[0].actor;
            var flash = NativeSprite(CannonbalrogEyePool(actor, 4));
            var loop = NativeSprite(CannonbalrogEyePool(actor, 5));
            flash.HeightOffGround = .125f; flash.FlipX = true; flash.transform.position = new Vector3(1, 2, 3);
            loop.color = new Color32(4, 5, 6, 7); loop.transform.eulerAngles = new Vector3(0, 0, 45);
            CannonbalrogEyePostfix(actor.aiAnimator, "shoot_vfx");
            byte[] packet = host.sent.Count > 0 ? host.sent[0] : null;
            var client = CannonPlugin(true);
            client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
            ChargeView view;
            bool drawn = client.chargeViews.TryGetValue(0, out view) && view.sprites.Count == 2;
            Check(drawn, "cannon host wire client draws both effects");
            var a = drawn ? view.sprites[1] : null;
            var b = drawn ? view.sprites[2] : null;
            Check(drawn && a.Collection.name == "eyeflash" && b.Collection.name == "shoot_vfx"
                && a.spriteId == 1 && a.transform.position.x == 1 && a.HeightOffGround == .125f
                && a.FlipX && b.color.a == 7 && b.transform.rotation.z == 45, "cannon exact resource pose and tint");
            Check(drawn && !a.ignoresTiltworldDepth && !b.ignoresTiltworldDepth, "cannon native tilted geometry");
            Check(drawn && a.transform.parent == null && b.transform.parent == null
                && a.GetComponent<tk2dSpriteAnimator>() == null && b.GetComponent<tk2dSpriteAnimator>() == null
                && a.GetComponent<BoxCollider>() == null && b.GetComponent<SpeculativeRigidbody>() == null,
                "cannon independent pure visual replicas");
            Time.unscaledTime += .4f;
            client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
            Check(client.chargeViews.Count == 0, "cannon duplicate cannot revive stale view");
            client = CannonPlugin(true); client.enemyStates[0].actor.EnemyGuid += "0";
            client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
            Check(client.chargeViews.TryGetValue(0, out view) && view.sprites.Count == 0,
                "cannon wrong owner cannot resolve client resource");
            client = CannonPlugin(true);
            var clientActor = client.enemyStates[0].actor;
            CannonbalrogEyePool(clientActor, 4).effects[0].effects[0].effect.GetComponent<tk2dSprite>().ignoresTiltworldDepth = true;
            CannonbalrogEyePool(clientActor, 5).effects[0].effects[0].effect.GetComponent<tk2dSprite>().ignoresTiltworldDepth = true;
            client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
            Check(client.chargeViews.TryGetValue(0, out view) && view.sprites.Count == 2
                && view.sprites[1].ignoresTiltworldDepth && view.sprites[2].ignoresTiltworldDepth,
                "cannon resource tilt flag preserved both ways");
            Check(flash.gameObject.activeInHierarchy && loop.gameObject.activeInHierarchy
                && flash.transform.position.x == 1 && loop.color.a == 7 && actor.aiAnimator.NativeCalls == 0,
                "cannon client does not modify captured native objects");
            Action<VFXPool>[] invalidResources = {
                p => p.effects = null,
                p => p.effects = new[] { p.effects[0], p.effects[0] },
                p => p.effects[0].effects = null,
                p => p.effects[0].effects = new[] { p.effects[0].effects[0], p.effects[0].effects[0] },
                p => p.effects[0].effects[0].effect = null,
                p => p.effects[0].effects[0].effect.GetComponent<tk2dSprite>().Collection = Collection("unknown"),
                p => p.effects[0].effects[0].effect.GetComponent<tk2dSprite>().Collection.spriteDefinitions = null,
                p => p.effects[0].effects[0].effect.GetComponent<tk2dSprite>().Collection.spriteDefinitions[1] = null
            };
            for (int i = 0; i < invalidResources.Length; i++)
            {
                client = CannonPlugin(true);
                invalidResources[i](CannonbalrogEyePool(client.enemyStates[0].actor, 5));
                client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
                Check(client.chargeViews.TryGetValue(0, out view) && view.sprites.Count == 0,
                    "cannon invalid second resource rejects whole frame " + i);
            }
        }
    }
}
