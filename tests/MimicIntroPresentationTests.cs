using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly string[] MimicTestGuids = {
            "d8d651e3484f471ba8a2daa4bf535ce6", "abfb454340294a0992f4173d6e5898a8",
            "2ebf8ef6728648089babb507dec4edb7" };
        private static EtgMultiplayerPlugin MimicPlugin(bool client, string guid)
        {
            var p = CannonPlugin(client);
            var a = p.enemyStates[0].actor;
            a.EnemyGuid = guid;
            a.aiAnimator.OtherVFX.Clear();
            var pool = Pool("VFX_Mimic_Intro_Muzzleflash");
            a.aiAnimator.OtherVFX.Add(new AIAnimator.NamedVFXPool { name = "intro_shoot", vfxPool = pool });
            return p;
        }
        private static tk2dSprite MimicSpawn(EtgMultiplayerPlugin p)
        {
            var a = p.enemyStates[0].actor;
            var sprite = NativeSprite(a.aiAnimator.OtherVFX[0].vfxPool);
            CannonbalrogEyePostfix(a.aiAnimator, "intro_shoot");
            return sprite;
        }
        private static bool MimicFrame(EtgMultiplayerPlugin p, int count)
        {
            var frame = Last(p);
            return frame != null && frame.Sprites.Length == count
                && (count == 0 || frame.Sprites[0].Kind == 6);
        }
        private static void MimicCase(string name, Func<bool> run)
        {
            bool passed;
            try { passed = run(); }
            catch (Exception e) { Console.WriteLine("CASE_ERROR " + name + " " + e); passed = false; }
            Check(passed, name);
        }
        private static BeholsterChargeWire.Replay.Entry MimicReplay(EtgMultiplayerPlugin p)
        {
            foreach (var entry in p.chargeReplay.Entries)
                if (entry.Key == 0) return entry.Value;
            return null;
        }
        private static void MimicFaultCases(string guid)
        {
            string prefix = "mimic:" + guid + ":";
            MimicCase(prefix + "reorder", delegate {
                var host = MimicPlugin(false, guid); var sprite = MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                byte[] old = host.sent[0];
                sprite.transform.position = new Vector3(9, 8, 7);
                Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
                var client = MimicPlugin(true, guid);
                client.HandleBeholsterCharge(host.sent[host.sent.Count - 1]);
                client.HandleBeholsterCharge(old); client.TickBeholsterCharge(.06f);
                var replay = MimicReplay(client);
                return replay != null && replay.Frame.Sprites[0].X == 9
                    && client.chargeViews[0].sprites[replay.Frame.Sprites[0].Id].transform.position.x == 9;
            });
            MimicCase(prefix + "conflicting-duplicate", delegate {
                var host = MimicPlugin(false, guid); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var frame = Last(host);
                var client = MimicPlugin(true, guid); client.HandleBeholsterCharge(host.sent[0]);
                float arrived = MimicReplay(client).At;
                frame.Sprites[0].X = 77; Time.unscaledTime += .1f;
                client.HandleBeholsterCharge(BeholsterChargeWire.Encode(frame, ProtocolRevision));
                return MimicReplay(client).At == arrived && MimicReplay(client).Frame.Sprites[0].X != 77;
            });
            MimicCase(prefix + "loss", delegate {
                var host = MimicPlugin(false, guid); var sprite = MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                byte[] old = host.sent[0];
                sprite.gameObject.activeInHierarchy = false;
                Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
                Time.unscaledTime += .1f; host.TickBeholsterCharge(.1f);
                var client = MimicPlugin(true, guid);
                client.HandleBeholsterCharge(host.sent[host.sent.Count - 1]);
                client.HandleBeholsterCharge(old); client.TickBeholsterCharge(.06f);
                return MimicReplay(client) != null && MimicReplay(client).Frame.Sprites.Length == 0
                    && client.chargeViews[0].sprites.Count == 0;
            });
            MimicCase(prefix + "wrap", delegate {
                var host = MimicPlugin(false, guid); host.chargeSequence = uint.MaxValue - 1;
                MimicSpawn(host); if (!MimicFrame(host, 1)) return false;
                byte[] old = host.sent[0];
                Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
                var client = MimicPlugin(true, guid);
                client.HandleBeholsterCharge(old); client.HandleBeholsterCharge(host.sent[1]);
                client.HandleBeholsterCharge(old);
                return MimicReplay(client) != null && MimicReplay(client).Frame.Sequence == 1;
            });
            MimicCase(prefix + "expiry", delegate {
                var host = MimicPlugin(false, guid); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, guid); client.HandleBeholsterCharge(host.sent[0]);
                client.TickBeholsterCharge(.06f);
                if (client.chargeViews.Count != 1) return false;
                Time.unscaledTime += BeholsterChargeWire.StaleAfter + .01f;
                client.TickBeholsterCharge(.06f); return client.chargeViews.Count == 0;
            });
            MimicCase(prefix + "saturation", delegate {
                var host = MimicPlugin(false, guid);
                var pool = host.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool;
                for (int i = 0; i <= BeholsterChargeWire.MaxSprites; i++) NativeSprite(pool);
                CannonbalrogEyePostfix(host.enemyStates[0].actor.aiAnimator, "intro_shoot");
                return host.chargeOwners.ContainsKey(0) && host.sent.Count == 0
                    && host.chargeOwners[0].sources.Count == BeholsterChargeWire.MaxSprites
                    && host.chargeErrors == 1 && pool.SpawnCalls == 0;
            });
            MimicCase(prefix + "pool-reuse", delegate {
                var host = MimicPlugin(false, guid); var sprite = MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                uint id = Last(host).Sprites[0].Id;
                sprite.gameObject.activeInHierarchy = false; Time.unscaledTime += .06f;
                host.TickBeholsterCharge(.06f); sprite.gameObject.activeInHierarchy = true;
                CannonbalrogEyePostfix(host.enemyStates[0].actor.aiAnimator, "intro_shoot");
                return MimicFrame(host, 1) && Last(host).Sprites[0].Id != id;
            });
            MimicCase(prefix + "owner-disappearance", delegate {
                var host = MimicPlugin(false, guid); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, guid); client.HandleBeholsterCharge(host.sent[0]);
                client.TickBeholsterCharge(.06f);
                if (client.chargeViews.Count != 1) return false;
                host.enemyStates.Clear(); client.enemyStates.Clear();
                Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f); client.TickBeholsterCharge(.06f);
                return host.chargeOwners.Count == 0 && client.chargeViews.Count == 0;
            });
            MimicCase(prefix + "floor-change", delegate {
                var host = MimicPlugin(false, guid); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, guid); client.HandleBeholsterCharge(host.sent[0]);
                client.TickBeholsterCharge(.06f); host.hostFloorCounter++; client.myFloor++;
                Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f); client.TickBeholsterCharge(.06f);
                return host.chargeOwners.Count == 0 && client.chargeViews.Count == 0;
            });
            MimicCase(prefix + "recovery", delegate {
                var host = MimicPlugin(false, guid); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, guid); client.HandleBeholsterCharge(host.sent[0]);
                client.TickBeholsterCharge(.06f); client.ClearBeholsterCharge(); host.ClearBeholsterCharge();
                if (client.chargeViews.Count != 0 || MimicReplay(client) != null) return false;
                Instance = host; CannonbalrogEyePostfix(host.enemyStates[0].actor.aiAnimator, "intro_shoot");
                if (!MimicFrame(host, 1)) return false;
                client.HandleBeholsterCharge(host.sent[host.sent.Count - 1]); client.TickBeholsterCharge(.06f);
                return client.chargeViews.Count == 1 && MimicReplay(client).Frame.Sequence == 1;
            });
            MimicCase(prefix + "high-risk-multi-sprite-resource-rejected", delegate {
                var host = MimicPlugin(false, guid);
                var prefab = host.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool.effects[0].effects[0].effect;
                var child = new GameObject("unexpected-sprite");
                child.AddComponent<tk2dSprite>();
                ChargeComponentExtensions.Children[prefab] = new System.Collections.Generic.List<GameObject> { child };
                MimicSpawn(host); return host.chargeOwners.Count == 0 && host.sent.Count == 0;
            });
            MimicCase(prefix + "explicit-no-intro-event-exception", delegate {
                var host = MimicPlugin(false, guid);
                NativeSprite(host.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool);
                CannonbalrogEyePostfix(host.enemyStates[0].actor.aiAnimator, "fire");
                return host.sent.Count == 0 && host.chargeOwners.Count == 0;
            });
        }
        public static int RunMimicIntroPresentation()
        {
            int controls = Main();
            checks = failures = 0;
            foreach (string guid in MimicTestGuids)
                MimicCase("authored intro capture " + guid, delegate {
                    var p = MimicPlugin(false, guid); MimicSpawn(p);
                    return MimicFrame(p, 1) && p.enemyStates[0].actor.aiAnimator.NativeCalls == 0;
                });
            MimicCase("host retained instance captures before network enrollment", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]);
                NativeSprite(p.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool);
                p.TickBeholsterCharge(.06f); return MimicFrame(p, 1);
            });
            MimicCase("orphaned native frame and final transform sampled", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]); var sprite = MimicSpawn(p);
                sprite.SetSprite(sprite.Collection, 2); sprite.transform.parent = null;
                sprite.transform.position = new Vector3(22, 23, 24);
                Time.unscaledTime += .06f; p.TickBeholsterCharge(.06f);
                return MimicFrame(p, 1) && Last(p).Sprites[0].Frame == 2 && Last(p).Sprites[0].X == 22;
            });
            MimicCase("client controlled sprite only no native callbacks or components", delegate {
                var host = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, MimicTestGuids[0]);
                client.HandleBeholsterCharge(host.sent[0]); client.TickBeholsterCharge(.06f);
                ChargeView view;
                if (!client.chargeViews.TryGetValue(0, out view) || view.sprites.Count != 1) return false;
                foreach (var s in view.sprites.Values)
                    if (s.GetComponent<AIActor>() != null || s.GetComponent<tk2dSpriteAnimator>() != null
                        || s.GetComponent<BoxCollider>() != null) return false;
                return client.enemyStates[0].actor.aiAnimator.NativeCalls == 0
                    && client.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool.SpawnCalls == 0;
            });
            MimicCase("missing end expires client visual", delegate {
                var host = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                var client = MimicPlugin(true, MimicTestGuids[0]);
                client.HandleBeholsterCharge(host.sent[0]); client.TickBeholsterCharge(.06f);
                Time.unscaledTime += 1; client.TickBeholsterCharge(.06f);
                return client.chargeViews.Count == 0;
            });
            MimicCase("native pool return terminal and reuse new lease", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]); var sprite = MimicSpawn(p);
                if (!MimicFrame(p, 1)) return false;
                uint id = Last(p).Sprites[0].Id;
                sprite.gameObject.activeInHierarchy = false;
                Time.unscaledTime += .06f; p.TickBeholsterCharge(.06f);
                if (!MimicFrame(p, 0)) return false;
                sprite.gameObject.activeInHierarchy = true;
                CannonbalrogEyePostfix(p.enemyStates[0].actor.aiAnimator, "intro_shoot");
                return MimicFrame(p, 1) && Last(p).Sprites[0].Id != id;
            });
            MimicCase("same active pooled object fresh callback remints lease", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(p);
                if (!MimicFrame(p, 1)) return false;
                uint id = Last(p).Sprites[0].Id;
                CannonbalrogEyePostfix(p.enemyStates[0].actor.aiAnimator, "intro_shoot");
                return MimicFrame(p, 1) && Last(p).Sprites[0].Id != id;
            });
            MimicCase("owner disappears releases source and view", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(p);
                if (!MimicFrame(p, 1)) return false;
                p.enemyStates.Clear(); Time.unscaledTime += .06f; p.TickBeholsterCharge(.06f);
                return p.chargeOwners.Count == 0;
            });
            Action<EtgMultiplayerPlugin, AIActor>[] guards = {
                (p,a) => p.IsClient = true, (p,a) => p.hosting = false,
                (p,a) => p.sessionStarted = false, (p,a) => p.ready = false,
                (p,a) => a.CompanionOwner = new object(), (p,a) => a.IsGone = true,
                (p,a) => a.healthHaver.IsDead = true, (p,a) => p.enemyStates[0].floor--,
                (p,a) => p.tombstones.Add(0)
            };
            for (int i = 0; i < guards.Length; i++)
            {
                var guard = guards[i];
                MimicCase("host authority admission " + i, delegate {
                    var p = MimicPlugin(false, MimicTestGuids[0]); var a = p.enemyStates[0].actor;
                    guard(p, a); MimicSpawn(p); return p.sent.Count == 0 && p.chargeOwners.Count == 0;
                });
            }
            foreach (string guid in new[] { "d8fd592b184b4ac9a3be217bc70912a2",
                "6450d20137994881aff0ddd13e3d40c8", "ac9d345575444c9a8d11b799e8719be0" })
                MimicCase("different native variant excluded " + guid, delegate {
                    var p = MimicPlugin(false, guid); MimicSpawn(p); return p.sent.Count == 0;
                });
            MimicCase("ambiguous named pool excluded", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]);
                p.enemyStates[0].actor.aiAnimator.OtherVFX.Add(
                    new AIAnimator.NamedVFXPool { name = "intro_shoot", vfxPool = Pool("impostor") });
                MimicSpawn(p); return p.sent.Count == 0;
            });
            MimicCase("bounded owner registry", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]);
                for (int i = 1; i <= BeholsterChargeWire.MaxOwners; i++) p.chargeOwners[i] = new ChargeOwner();
                MimicSpawn(p); return p.sent.Count == 0 && p.chargeOwners.Count == BeholsterChargeWire.MaxOwners;
            });
            MimicCase("unknown prefab excluded", delegate {
                var p = MimicPlugin(false, MimicTestGuids[0]);
                p.enemyStates[0].actor.aiAnimator.OtherVFX[0].vfxPool.effects[0].effects[0].effect.name = "impostor";
                MimicSpawn(p); return p.sent.Count == 0;
            });
            foreach (string guid in MimicTestGuids) MimicFaultCases(guid);
            MimicCase("122 packet rejected by 120 reader", delegate {
                var host = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                BeholsterChargeWire.Frame ignored;
                return !BeholsterChargeWire.TryRead(host.sent[0], 120, out ignored);
            });
            MimicCase("120 packet rejected by current reader", delegate {
                var frame = new BeholsterChargeWire.Frame { Sequence = 1 };
                BeholsterChargeWire.Frame ignored;
                return ProtocolRevision == 122
                    && !BeholsterChargeWire.TryRead(BeholsterChargeWire.Encode(frame, 120), ProtocolRevision, out ignored);
            });
            MimicCase("122 packet rejected by 121 reader", delegate {
                var host = MimicPlugin(false, MimicTestGuids[0]); MimicSpawn(host);
                if (!MimicFrame(host, 1)) return false;
                BeholsterChargeWire.Frame ignored;
                return ProtocolRevision == 122
                    && !BeholsterChargeWire.TryRead(host.sent[0], 121, out ignored);
            });
            MimicCase("121 packet rejected by current reader", delegate {
                var frame = new BeholsterChargeWire.Frame { Sequence = 1 };
                BeholsterChargeWire.Frame ignored;
                return ProtocolRevision == 122
                    && !BeholsterChargeWire.TryRead(BeholsterChargeWire.Encode(frame, 121), ProtocolRevision, out ignored);
            });
            Console.WriteLine("Lease visual charge: " + checks + " checks, " + failures + " failures.");
            return failures == 0 && controls == 0 ? 0 : 1;
        }
    }
}
public static class MimicIntroPresentationEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunMimicIntroPresentation(); }
}
