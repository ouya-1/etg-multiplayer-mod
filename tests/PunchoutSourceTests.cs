using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures, errors;
        private static EtgMultiplayerPlugin installed;
        private sealed class Assertion : Exception { public Assertion(string message) : base(message) { } }
        private sealed class Context
        {
            public EtgMultiplayerPlugin plugin;
            public PlayerController player;
            public Gun glove;
            public PunchoutGunController controller;
            public SpeculativeRigidbody target;
        }
        private static void Require(bool value, string message) { if (!value) throw new Assertion(message); }
        private static void Case(string name, Action test)
        {
            checks++;
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Assertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { Instance = null; }
        }
        private static int Stars(PunchoutGunController controller)
        { return ((List<dfSprite>)AccessTools.Field(typeof(PunchoutGunController), "m_extantStars").GetValue(controller)).Count; }
        private static Gun Glove(PlayerController owner, out PunchoutGunController controller)
        {
            GameObject root = new GameObject();
            Gun gun = root.AddComponent<Gun>(); gun.PickupObjectId = 539; gun.CurrentOwner = owner;
            controller = root.AddComponent<PunchoutGunController>();
            controller.OverrideChargeAnimation = "super";
            controller.Awake();
            AccessTools.Method(typeof(PunchoutGunController), "Update").Invoke(controller, null);
            return gun;
        }
        private static Context Setup()
        {
            GameUIRoot.Instance = new GameUIRoot();
            Context context = new Context(); context.player = new PlayerController();
            context.glove = Glove(context.player, out context.controller); context.player.CurrentGun = context.glove;
            GameManager.Instance = new GameManager { PrimaryPlayer = context.player };
            context.plugin = new EtgMultiplayerPlugin(); Instance = context.plugin;
            AIActor actor = new AIActor { healthHaver = new HealthHaver() };
            context.target = actor.specRigidbody = new SpeculativeRigidbody { healthHaver = actor.healthHaver, aiActor = actor, gameActor = actor };
            context.plugin.enemyStates.Add(1, new EnemyState { actor = actor });
            context.plugin.punchoutHandleEnemyHit = installed.punchoutHandleEnemyHit;
            context.plugin.punchoutHooked = installed.punchoutHooked;
            return context;
        }
        private static Projectile Fire(Context context, Gun gun)
        {
            Projectile projectile = new Projectile { Owner = context.player };
            gun.Emit(projectile);
            return projectile;
        }
        private static uint Hit(Context context, Projectile projectile)
        {
            projectile.Hit(context.target);
            Require(context.plugin.pendingEnemyHits.ContainsKey(context.plugin.nextHitSequence), "hit did not submit pending");
            Require(Stars(context.controller) == 0, "local suppressed hit added a star");
            return context.plugin.nextHitSequence;
        }
        private static byte[] Ack(uint sequence, float applied = 7f, float remaining = 0f)
        {
            byte[] packet = new byte[22]; packet[4] = MsgEnemyHitAck;
            Buffer.BlockCopy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(applied), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(remaining), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)1), 0, packet, 20, 2);
            return packet;
        }
        private static void Receive(Context context, byte[] packet)
        { context.plugin.HandleWorldPacket(packet, new PeerHandle()); }
        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.punchout.source.fixture");
            EtgMultiplayerPlugin installation = new EtgMultiplayerPlugin();
            installation.InstallPunchoutStarHooks(harmony);
            installed = installation;
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            Case("installer", delegate { Require(installation.punchoutHooked == 1, "installer failed"); });
            Case("glove-fatal", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                Receive(context, Ack(sequence)); Require(Stars(context.controller) == 1, "glove fatal lost star");
            });
            Case("roll", delegate {
                Context context = Setup(); context.target.healthHaver.ApplyDamage(7f, Vector2.zero, "DODGEROLL");
                Receive(context, Ack(context.plugin.nextHitSequence)); Require(Stars(context.controller) == 0, "roll added star");
            });
            Case("other-inflight", delegate {
                Context context = Setup(); Gun other = new Gun { PickupObjectId = 19, CurrentOwner = context.player };
                context.player.CurrentGun = other; Projectile projectile = Fire(context, other);
                context.player.CurrentGun = context.glove; uint sequence = Hit(context, projectile);
                Receive(context, Ack(sequence)); Require(Stars(context.controller) == 0, "other projectile added star");
            });
            Case("unsubscribed-539", delegate {
                Context context = Setup(); uint sequence = Hit(context, new Projectile { Owner = context.player });
                Receive(context, Ack(sequence)); Require(Stars(context.controller) == 0, "gun id replaced subscription");
            });
            Case("nonfatal", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                Receive(context, Ack(sequence, 7f, 5f)); Require(Stars(context.controller) == 0, "nonfatal added star");
            });
            Case("zero-damage", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                Receive(context, Ack(sequence, 0f)); Require(Stars(context.controller) == 0, "zero damage added star");
            });
            Case("duplicate-ack", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove)); byte[] packet = Ack(sequence);
                PunchoutHitAckPrefix(packet, new PeerHandle()); PunchoutHitAckPrefix(packet, new PeerHandle());
                Receive(context, packet); Receive(context, packet);
                Require(Stars(context.controller) == 1 && context.plugin.pendingEnemyHits.Count == 0, "ack replay duplicated star");
            });
            Case("switch-before-hit", delegate {
                Context context = Setup(); Projectile projectile = Fire(context, context.glove);
                context.controller.OnDisable(); context.player.CurrentGun = new Gun { PickupObjectId = 19 };
                uint sequence = Hit(context, projectile); Receive(context, Ack(sequence));
                Require(Stars(context.controller) == 1, "switch before hit lost original controller");
            });
            Case("switch-before-ack", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                context.controller.OnDisable(); context.player.CurrentGun = new Gun { PickupObjectId = 19 };
                Receive(context, Ack(sequence)); Require(Stars(context.controller) == 1, "switch before ack lost original controller");
            });
            Case("same-id-before-hit", delegate {
                Context context = Setup(); Projectile projectile = Fire(context, context.glove);
                PunchoutGunController replacement; context.player.CurrentGun = Glove(context.player, out replacement);
                uint sequence = Hit(context, projectile); Receive(context, Ack(sequence));
                Require(Stars(context.controller) == 1 && Stars(replacement) == 0, "same id hit reassigned controller");
            });
            Case("same-id-before-ack", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                PunchoutGunController replacement; context.player.CurrentGun = Glove(context.player, out replacement);
                Receive(context, Ack(sequence));
                Require(Stars(context.controller) == 1 && Stars(replacement) == 0, "same id ack reassigned controller");
            });
            Case("projectile-gone-before-ack", delegate {
                Context context = Setup(); Projectile projectile = Fire(context, context.glove); uint sequence = Hit(context, projectile);
                UnityEngine.Object.Destroy(projectile); Receive(context, Ack(sequence));
                Require(Stars(context.controller) == 1, "projectile lifetime erased captured controller");
            });
            Case("dropped-before-ack", delegate {
                Context context = Setup(); uint sequence = Hit(context, Fire(context, context.glove));
                context.glove.CurrentOwner = null; context.glove.OnDropped(); Receive(context, Ack(sequence));
                Require(Stars(context.controller) == 0, "dropped gun bypassed native owner rule");
            });
            Case("roll-after-glove", delegate {
                Context context = Setup(); Hit(context, Fire(context, context.glove));
                context.target.healthHaver.ApplyDamage(7f, Vector2.zero, "DODGEROLL");
                Receive(context, Ack(context.plugin.nextHitSequence)); Require(Stars(context.controller) == 0, "projectile context leaked to roll");
            });
            Case("star-cap", delegate {
                Context context = Setup(); Projectile projectile = Fire(context, context.glove);
                for (int index = 0; index < 4; index++) { projectile.Hit(context.target); Receive(context, Ack(context.plugin.nextHitSequence)); }
                Require(Stars(context.controller) == 3 && context.glove.chargeAnimation == "super", "native cap or charge override changed");
                context.player.ReceiveDamage(); Require(Stars(context.controller) == 0, "native damage clear changed");
            });
            Console.WriteLine("PUNCHOUT_SOURCE cases=" + checks + " failures=" + failures + " errors=" + errors);
            return failures + errors == 0 ? 0 : 1;
        }
    }
}
