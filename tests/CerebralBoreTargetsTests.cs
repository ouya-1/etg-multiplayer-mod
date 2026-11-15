using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string BorePatchOwner = "etgm.1068.bore.fixture";
        private static readonly MethodInfo BoreAcquire = AccessTools.Method(typeof(CerebralBoreProjectile), "AcquireTarget");
        private static readonly FieldInfo BoreTarget = AccessTools.Field(typeof(CerebralBoreProjectile), "m_targetEnemy");

        private AIActor BoreEnemy(float horizontal, float vertical, bool withSprite = true,
            int floor = 7, bool replica = true)
        {
            AIActor actor = AddTarget(horizontal, vertical, floor, replica);
            actor.transform.position = new Vector3(horizontal, vertical, 0f);
            if (withSprite) actor.sprite = new tk2dBaseSprite { WorldCenter = actor.CenterPosition };
            return actor;
        }

        private static CerebralBoreProjectile LocalBore(float horizontal = 0f, float vertical = 0f)
        {
            CerebralBoreProjectile bore = new CerebralBoreProjectile { Owner = GameManager.Instance.PrimaryPlayer };
            bore.transform.position = new Vector3(horizontal, vertical, 0f);
            return bore;
        }

        private static AIActor AcquireBore(CerebralBoreProjectile bore)
        {
            BoreAcquire.Invoke(bore, null);
            return (AIActor)BoreTarget.GetValue(bore);
        }

        public static int RunBore()
        {
            try
            {
                new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(new Harmony(BorePatchOwner));
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }

            Check("bore-il-two-queries-this-preserved", delegate {
                Patches patches = Harmony.GetPatchInfo(BoreAcquire);
                Require(patches != null && patches.Transpilers.Any(patch => patch.owner == BorePatchOwner),
                    "Bore installer did not patch AcquireTarget");
                MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                    new Type[] { typeof(RoomHandler.ActiveEnemyType) });
                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileRoomTargets");
                ILGenerator generator;
                List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(BoreAcquire, out generator);
                Require(original.Count(instruction => instruction.Calls(query)) == 2,
                    "native AcquireTarget must contain both room queries");
                foreach (CodeInstruction instruction in original)
                    if (instruction.Calls(query)) instruction.labels.Add(generator.DefineLabel());
                MethodInfo transpiler = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler");
                List<CodeInstruction> changed = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
                    new object[] { original, BoreAcquire })).ToList();
                int cursor = 0;
                foreach (CodeInstruction instruction in original)
                {
                    if (!instruction.Calls(query))
                    {
                        Require(ReferenceEquals(instruction, changed[cursor++]), "non-query IL was replaced");
                        continue;
                    }
                    Require(changed[cursor].opcode == OpCodes.Ldarg_0
                        && changed[cursor].labels.SequenceEqual(instruction.labels)
                        && changed[cursor].blocks.SequenceEqual(instruction.blocks)
                        && changed[cursor + 1].Calls(adapter), "Bore query did not use room,type,this with original metadata");
                    cursor += 2;
                }
                Require(cursor == changed.Count && changed.Count == original.Count + 2
                    && changed.Count(instruction => instruction.Calls(query)) == 0,
                    "Bore query replacement changed the instruction shape");
            });

            Check("bore-local-aim-selects-replica", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor nearProjectile = plugin.BoreEnemy(0f, 1f);
                AIActor aimed = plugin.BoreEnemy(8f, 0f);
                AIActor native = new AIActor { sprite = new tk2dBaseSprite { WorldCenter = new Vector2(9f, 0f) } };
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                room.enemies.Add(native);
                GameManager.Instance.PrimaryPlayer.unadjustedAimPoint = new Vector3(8f, 0f, 0f);
                AIActor selected = AcquireBore(LocalBore());
                Require(ReferenceEquals(selected, aimed) && aimed.UniquePlayerTargetFlag
                    && !nearProjectile.UniquePlayerTargetFlag && !native.UniquePlayerTargetFlag && room.queries == 0,
                    "local Bore did not choose the replica nearest the owner aim point");
            });

            Check("bore-owner-room-not-projectile-room", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor ownerRoom = plugin.BoreEnemy(90f, 0f);
                AIActor projectileRoom = plugin.BoreEnemy(105f, 0f);
                GameManager.Instance.PrimaryPlayer.unadjustedAimPoint = new Vector3(105f, 0f, 0f);
                Require(ReferenceEquals(AcquireBore(LocalBore(105f)), ownerRoom)
                    && ownerRoom.UniquePlayerTargetFlag && !projectileRoom.UniquePlayerTargetFlag,
                    "Bore did not retain the owner's CurrentRoom query");
            });

            Check("bore-unique-flags-separate-targets", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor reserved = plugin.BoreEnemy(0.1f, 0f); reserved.UniquePlayerTargetFlag = true;
                AIActor first = plugin.BoreEnemy(1f, 0f);
                AIActor second = plugin.BoreEnemy(2f, 0f);
                AIActor firstChoice = AcquireBore(LocalBore());
                AIActor secondChoice = AcquireBore(LocalBore());
                Require(ReferenceEquals(firstChoice, first) && ReferenceEquals(secondChoice, second)
                    && reserved.UniquePlayerTargetFlag && first.UniquePlayerTargetFlag && second.UniquePlayerTargetFlag,
                    "native unique-target exclusion and reservation did not run on replicas");
            });

            Check("bore-query-keeps-native-filter-policy", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor closest = plugin.BoreEnemy(1f, 0f);
                closest.IsWorthShootingAt = false; closest.IsGone = true; closest.dead = true;
                closest.vulnerable = false; closest.IgnoreForRoomClear = true;
                plugin.BoreEnemy(2f, 0f);
                Require(ReferenceEquals(AcquireBore(LocalBore()), closest)
                    && !plugin.enemyStates[1].visible && !plugin.enemyStates[1].hittable,
                    "Bore replica candidates acquired extra Homing or visibility filters");
            });

            Check("bore-room-floor-replica-membership", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                plugin.BoreEnemy(0.1f, 0f, true, 6);
                plugin.BoreEnemy(0.2f, 0f, true, 7, false);
                plugin.BoreEnemy(105f, 0f);
                plugin.BoreEnemy(300f, 0f);
                AIActor current = plugin.BoreEnemy(4f, 0f);
                Require(ReferenceEquals(AcquireBore(LocalBore()), current),
                    "Bore did not select a current-floor replica in the queried room");
            });

            Check("bore-native-closest-transform-fallback", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor noSprite = plugin.BoreEnemy(4f, 0f, false);
                AIActor spriteBased = plugin.BoreEnemy(8f, 0f);
                spriteBased.transform.position = new Vector3(4f, 0f, 0f);
                GameManager.Instance.PrimaryPlayer.unadjustedAimPoint = new Vector3(4f, 0f, 0f);
                Require(ReferenceEquals(AcquireBore(LocalBore()), noSprite),
                    "native closest selector did not use sprite center then transform fallback");
            });

            Check("bore-equal-distance-keeps-enumeration", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                plugin.BoreEnemy(-2f, 0f); plugin.BoreEnemy(2f, 0f);
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                foreach (EnemyState state in plugin.enemyStates.Values) room.enemies.Add(state.actor);
                AIActor first = room.enemies[0];
                Require(ReferenceEquals(AcquireBore(LocalBore()), first), "equal-distance selection changed enumeration priority");
            });

            Check("bore-host-retains-native-aim-and-flag", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = false;
                plugin.BoreEnemy(8f, 0f);
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                AIActor close = new AIActor { sprite = new tk2dBaseSprite { WorldCenter = new Vector2(1f, 0f) } };
                AIActor aimed = new AIActor { sprite = new tk2dBaseSprite { WorldCenter = new Vector2(8f, 0f) } };
                room.enemies.Add(close); room.enemies.Add(aimed);
                GameManager.Instance.PrimaryPlayer.unadjustedAimPoint = new Vector3(8f, 0f, 0f);
                Require(ReferenceEquals(AcquireBore(LocalBore()), aimed) && aimed.UniquePlayerTargetFlag
                    && !close.UniquePlayerTargetFlag && room.queries == 1 && room.lastType == RoomHandler.ActiveEnemyType.All,
                    "host Bore native query or aim selection changed");
            });

            Check("bore-other-player-retains-native-room", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.BoreEnemy(110f, 0f);
                RoomHandler room = GameManager.Instance.Dungeon.data.second;
                AIActor target = new AIActor(); target.transform.position = new Vector3(110f, 0f, 0f);
                room.enemies.Add(target);
                PlayerController other = new PlayerController { CurrentRoom = room,
                    unadjustedAimPoint = new Vector3(110f, 0f, 0f) };
                CerebralBoreProjectile bore = LocalBore(); bore.Owner = other;
                Require(ReferenceEquals(AcquireBore(bore), target) && room.queries == 1
                    && GameManager.Instance.Dungeon.data.first.queries == 0, "other player Bore left its native room query");
            });

            Check("bore-nonplayer-retains-position-selection", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.BoreEnemy(105f, 0f);
                RoomHandler room = GameManager.Instance.Dungeon.data.second;
                AIActor close = new AIActor(); close.transform.position = new Vector3(105f, 0f, 0f);
                AIActor far = new AIActor(); far.transform.position = new Vector3(110f, 0f, 0f);
                room.enemies.Add(far); room.enemies.Add(close);
                CerebralBoreProjectile bore = LocalBore(105f); bore.Owner = new AIActor { absoluteRoom = room };
                Require(ReferenceEquals(AcquireBore(bore), close) && close.UniquePlayerTargetFlag
                    && !far.UniquePlayerTargetFlag && room.queries == 1, "nonplayer Bore no longer selects by projectile position");
            });

            Check("bore-inactive-session-retains-native-query", delegate {
                for (int mode = 0; mode < 2; mode++)
                {
                    EtgMultiplayerPlugin plugin = Fresh(); plugin.BoreEnemy(1f, 0f);
                    RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                    AIActor native = new AIActor(); room.enemies.Add(native);
                    if (mode == 0) Instance = null; else plugin.sessionStarted = false;
                    Require(ReferenceEquals(AcquireBore(LocalBore()), native) && room.queries == 1,
                        "inactive session or missing plugin changed native Bore selection");
                }
            });

            Check("bore-null-owner-does-not-query", delegate {
                Fresh(); CerebralBoreProjectile bore = LocalBore(); bore.Owner = null;
                Require(AcquireBore(bore) == null && GameManager.Instance.Dungeon.data.first.queries == 0
                    && GameManager.Instance.Dungeon.data.second.queries == 0, "ownerless Bore invented a target query");
            });

            Check("bore-null-player-room-keeps-return", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.BoreEnemy(1f, 0f);
                GameManager.Instance.PrimaryPlayer.CurrentRoom = null;
                Require(AcquireBore(LocalBore()) == null && GameManager.Instance.Dungeon.data.first.queries == 0,
                    "null CurrentRoom no longer returns before querying");
            });

            Check("bore-empty-room-clears-target-and-initializes-path", delegate {
                Fresh(); CerebralBoreProjectile bore = LocalBore(3f, 4f);
                BoreTarget.SetValue(bore, new AIActor());
                AccessTools.Field(typeof(CerebralBoreProjectile), "m_currentBezierPoint").SetValue(bore, 0.7f);
                AIActor target = AcquireBore(bore);
                Vector2 start = (Vector2)AccessTools.Field(typeof(CerebralBoreProjectile), "m_startPosition").GetValue(bore);
                Vector2 aim = (Vector2)AccessTools.Field(typeof(CerebralBoreProjectile), "m_initialAimPoint").GetValue(bore);
                float progress = (float)AccessTools.Field(typeof(CerebralBoreProjectile), "m_currentBezierPoint").GetValue(bore);
                Require(target == null && start == new Vector2(3f, 4f) && aim == new Vector2(6f, 4f) && progress == 0f,
                    "empty candidates changed native target or path initialization");
            });

            Check("bore-all-reserved-keeps-target-empty", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor reserved = plugin.BoreEnemy(1f, 0f); reserved.UniquePlayerTargetFlag = true;
                GameManager.Instance.PrimaryPlayer.CurrentRoom.enemies.Add(reserved);
                Require(AcquireBore(LocalBore()) == null && reserved.UniquePlayerTargetFlag,
                    "all-reserved candidates changed native exclusion");
            });

            Console.WriteLine("CEREBRAL_BORE_TARGETS checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class CerebralBoreTargetsTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunBore(); }
}
