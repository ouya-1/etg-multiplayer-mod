using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class ChallengeRoomGroup
        {
            public readonly Dictionary<SpeculativeRigidbody, ChallengePoisonPoint> PoisonPoints =
                new Dictionary<SpeculativeRigidbody, ChallengePoisonPoint>();
            public readonly List<BasicTrapController> FlameTraps = new List<BasicTrapController>();
            public readonly List<SkyRocket> SkyRockets = new List<SkyRocket>();
            public readonly List<MinorBreakable> ProjectileBreakables = new List<MinorBreakable>();
            public ZoneControlChallengeModifier ZoneModifier;
            public FlippableCover[] ZoneBoxes = new FlippableCover[0];
            public PlayerController[] ZoneSubscribers = EmptyRoomSubscribers;
            public ZoneScratch PendingZone;
            public float ZoneProgress;
            public Vector2[] ZonePositions = new Vector2[0];
            public bool[] ZoneOccupied = new bool[0];
        }

        private sealed class ChallengePoisonPoint
        {
            public Vector2 Point;
            public Vector2 Velocity;
        }


        private static readonly Action<ZoneControlChallengeModifier, tk2dSpriteAnimator, bool> RoomChallengeZoneAnimation =
            (Action<ZoneControlChallengeModifier, tk2dSpriteAnimator, bool>)Delegate.CreateDelegate(
                typeof(Action<ZoneControlChallengeModifier, tk2dSpriteAnimator, bool>),
                AccessTools.Method(typeof(ZoneControlChallengeModifier), "UpdateAnimation"));
        private static readonly Action<ZoneControlChallengeModifier> RoomChallengePopZoneBoxes =
            (Action<ZoneControlChallengeModifier>)Delegate.CreateDelegate(
                typeof(Action<ZoneControlChallengeModifier>), AccessTools.Method(typeof(ZoneControlChallengeModifier), "PopBox"));
        private static readonly Func<ZoneControlChallengeModifier, FlippableCover, IEnumerator> RoomChallengePopZoneBox =
            (Func<ZoneControlChallengeModifier, FlippableCover, IEnumerator>)Delegate.CreateDelegate(
                typeof(Func<ZoneControlChallengeModifier, FlippableCover, IEnumerator>),
                AccessTools.Method(typeof(ZoneControlChallengeModifier), "HandleBoxPop"));
        private static readonly FieldInfo RoomChallengeZoneBoxField = AccessTools.Field(typeof(ZoneControlChallengeModifier), "m_instanceBox");
        private static readonly FieldInfo RoomChallengeZoneTimeField = AccessTools.Field(typeof(ZoneControlChallengeModifier), "m_timeElapsed");
        private static readonly MethodInfo RoomChallengeBreakableCallback = AccessTools.Method(typeof(BreakableProjectileChallengeModifier), "HandleBroken");
        private static readonly Action<BreakableProjectileChallengeModifier, Vector3, Vector2> RoomChallengeFireBreakableBullet =
            (Action<BreakableProjectileChallengeModifier, Vector3, Vector2>)Delegate.CreateDelegate(
                typeof(Action<BreakableProjectileChallengeModifier, Vector3, Vector2>),
                AccessTools.Method(typeof(BreakableProjectileChallengeModifier), "FireBullet"));

        private void InstallRoomChallengeConsumerHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            InstallBossDeathRoomHooks(harmony);
            foreach (MethodInfo method in new[] {
                AccessTools.Method(typeof(PoisonTrailChallengeModifier), "DoGoop"),
                AccessTools.Method(typeof(SkyRocketChallengeModifier), "Update"),
                AccessTools.Method(typeof(SkyRocketChallengeModifier), "FireRocket") })
                harmony.Patch(method, transpiler: new HarmonyMethod(hooks, "ChallengeDeathCamTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PoisonTrailChallengeModifier), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengePoisonTrailUpdatePrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(FlameTrapChallengeModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeFlameTrapStartPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(FlameTrapChallengeModifier), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeFlameTrapDestroyPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(SkyRocketChallengeModifier), "FireRocket"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeSkyRocketFirePrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(SkyRocketChallengeModifier), "Cleanup"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeSkyRocketCleanupPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(BooRoomChallengeModifier), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBooUpdatePrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(ZoneControlChallengeModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeZoneStartPrefix") { priority = Priority.Last },
                postfix: new HarmonyMethod(hooks, "RoomChallengeZoneStartPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ZoneControlChallengeModifier), "Update"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeZoneUpdatePrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(ZoneControlChallengeModifier), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeZoneDestroyPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(CursePotChallengeModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeCursePotStartPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(BreakableProjectileChallengeModifier), "Start"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBreakableStartPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(BreakableProjectileChallengeModifier), "HandleBroken"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBreakableBrokenPrefix") { priority = Priority.Last });
            harmony.Patch(AccessTools.Method(typeof(BreakableProjectileChallengeModifier), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "RoomChallengeBreakableDestroyPrefix") { priority = Priority.Last });
        }

        private static bool DeathCamBlocksChallengeRoom(RoomHandler room)
        {
            return BossKillCam.BossDeathCamRunning && (Instance == null || !Instance.sessionStarted
                || Instance.scopedDeathCam == null || Instance.scopedDeathRoom == null
                || room == null || Instance.scopedDeathRoom == room);
        }

        private static bool DeathCamBlocksChallenge(ChallengeModifier modifier)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(modifier);
            return DeathCamBlocksChallengeRoom(group != null ? group.Room : null);
        }

        private static IEnumerable<CodeInstruction> ChallengeDeathCamTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            FieldInfo flag = AccessTools.Field(typeof(BossKillCam), "BossDeathCamRunning");
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.opcode == OpCodes.Ldsfld && Equals(ins.operand, flag))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ins).MoveBlocksFrom(ins);
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DeathCamBlocksChallenge");
                }
                yield return ins;
            }
        }

        public static bool RoomChallengePoisonTrailUpdatePrefix(PoisonTrailChallengeModifier __instance,
            float ___MaxSmoothSpeed, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient || BraveTime.DeltaTime <= 0f) return false;
            foreach (ChallengeParticipant participant in group.Participants)
            {
                ChallengePoisonPoint point;
                if (!group.PoisonPoints.TryGetValue(participant.Body, out point))
                {
                    point = new ChallengePoisonPoint { Point = participant.Position };
                    group.PoisonPoints.Add(participant.Body, point);
                }
                point.Point = Vector2.SmoothDamp(point.Point, participant.Body.UnitCenter, ref point.Velocity,
                    __instance.DampSmoothTime, ___MaxSmoothSpeed, Time.deltaTime);
                if (!DeathCamBlocksChallengeRoom(group.Room))
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(__instance.Goop).AddGoopCircle(point.Point, __instance.GoopRadius);
            }
            return false;
        }

        public static bool RoomChallengeFlameTrapStartPrefix(FlameTrapChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient) return false;
            Dungeon dungeon = GameManager.Instance.Dungeon;
            float decrement = 0f;
            switch (dungeon.tileIndices.tilesetId)
            {
                case GlobalDungeonData.ValidTilesets.GUNGEON: decrement = __instance.TrapChanceDecrementPerFloor; break;
                case GlobalDungeonData.ValidTilesets.MINEGEON: decrement = __instance.TrapChanceDecrementPerFloor * 2f; break;
                case GlobalDungeonData.ValidTilesets.CATACOMBGEON: decrement = __instance.TrapChanceDecrementPerFloor * 3f; break;
                case GlobalDungeonData.ValidTilesets.FORGEGEON:
                case GlobalDungeonData.ValidTilesets.HELLGEON: decrement = __instance.TrapChanceDecrementPerFloor * 4f; break;
            }
            for (int column = 0; column < group.Room.area.dimensions.x; column++)
            {
                for (int row = 0; row < group.Room.area.dimensions.y; row++)
                {
                    IntVector2 position = group.Room.area.basePosition + new IntVector2(column, row);
                    if (!dungeon.data.CheckInBoundsAndValid(position)) continue;
                    CellData cell = dungeon.data[position];
                    if (cell.parentRoom != group.Room || cell.type != CellType.FLOOR || cell.containsTrap
                        || cell.isOccupied || cell.isOccludedByTopWall || cell.PreventRewardSpawn) continue;
                    bool nearParticipant = false;
                    foreach (ChallengeParticipant participant in group.Participants)
                        if (Vector2.Distance(cell.position.ToCenterVector2(), participant.Position) < 5f)
                        {
                            nearParticipant = true;
                            break;
                        }
                    if (nearParticipant || UnityEngine.Random.value >= __instance.ChanceToTrap - decrement) continue;
                    GameObject trap = Instance.SpawnRoomChallengePlaceable(__instance, __instance.FlameTrap,
                        cell.position - group.Room.area.basePosition, ChallengePlaceableWire.Flame);
                    group.FlameTraps.Add(trap.GetComponent<BasicTrapController>());
                    Exploder.DoRadialMinorBreakableBreak(cell.position.ToCenterVector3(cell.position.y), 1f);
                    cell.containsTrap = true;
                }
            }
            return false;
        }

        public static bool RoomChallengeFlameTrapDestroyPrefix(FlameTrapChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            foreach (BasicTrapController trap in group.FlameTraps)
                if (trap != null) trap.triggerMethod = BasicTrapController.TriggerMethod.Script;
            group.FlameTraps.Clear();
            return false;
        }

        public static bool RoomChallengeSkyRocketFirePrefix(SkyRocketChallengeModifier __instance,
            ref int ___m_spawnedRockets, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient || DeathCamBlocksChallengeRoom(group.Room)
                || GameManager.Instance.PreventPausing || group.Participants.Count == 0) return false;
            ChallengeParticipant target = group.Participants[UnityEngine.Random.Range(0, group.Participants.Count)];
            SkyRocket rocket = SpawnManager.SpawnProjectile(__instance.Rocket, Vector3.zero, Quaternion.identity).GetComponent<SkyRocket>();
            rocket.Target = target.Body;
            tk2dSprite sprite = rocket.GetComponentInChildren<tk2dSprite>();
            rocket.transform.position = rocket.transform.position.WithY(rocket.transform.position.y - sprite.transform.localPosition.y);
            group.SkyRockets.Add(rocket);
            ___m_spawnedRockets++;
            return false;
        }

        public static bool RoomChallengeSkyRocketCleanupPrefix(SkyRocketChallengeModifier __instance,
            ref int ___m_spawnedRockets, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            ___m_spawnedRockets = 0;
            foreach (SkyRocket rocket in group.SkyRockets)
                if (rocket != null) rocket.DieInAir();
            group.SkyRockets.Clear();
            return false;
        }

        public static bool RoomChallengeBooUpdatePrefix(BooRoomChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (__runOriginal && !Instance.IsClient) UpdateRoomChallengeBooCone(group, __instance);
            return false;
        }

        private static void UpdateRoomChallengeBooCone(ChallengeRoomGroup group, BooRoomChallengeModifier modifier)
        {
            foreach (AIActor enemy in group.Room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
            {
                if (enemy == null || enemy.healthHaver == null || !enemy.IsNormalEnemy
                    || enemy.healthHaver.IsBoss || enemy.healthHaver.IsDead) continue;
                bool inCone = false;
                foreach (ChallengeParticipant participant in group.Participants)
                    if (BraveMathCollege.AbsAngleBetween(participant.Aim,
                        BraveMathCollege.Atan2Degrees(enemy.CenterPosition - participant.Position)) < modifier.ConeAngle)
                    {
                        inCone = true;
                        break;
                    }
                if (inCone)
                {
                    if (enemy.behaviorSpeculator != null) enemy.behaviorSpeculator.Stun(0.25f);
                    if (enemy.IsBlackPhantom) enemy.UnbecomeBlackPhantom();
                }
                else if (!enemy.IsBlackPhantom) enemy.BecomeBlackPhantom();
            }
        }

        public static bool RoomChallengeZoneStartPrefix(ZoneControlChallengeModifier __instance,
            ref FlippableCover[] ___m_instanceBox, ref float ___m_timeElapsed, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            group.ZoneModifier = __instance;
            if (!Instance.IsClient) return true;
            ___m_instanceBox = new FlippableCover[0];
            ___m_timeElapsed = 0f;
            group.ZoneBoxes = ___m_instanceBox;
            return false;
        }

        private sealed class ZoneScratch
        {
            public readonly List<Vector2> Positions = new List<Vector2>();
            public readonly List<bool> Occupied = new List<bool>();
        }

        private static ZoneScratch TakeZoneScratch(ChallengeRoomGroup group)
        {
            // Detach during callbacks so a nested update cannot overwrite the outer sample.
            ZoneScratch sample = group.PendingZone ?? new ZoneScratch();
            group.PendingZone = null;
            return sample;
        }

        private static void PublishZoneSample(ChallengeRoomGroup group, ZoneScratch sample)
        {
            int count = sample.Positions.Count;
            if (group.ZonePositions.Length != count) group.ZonePositions = new Vector2[count];
            if (group.ZoneOccupied.Length != count) group.ZoneOccupied = new bool[count];
            sample.Positions.CopyTo(group.ZonePositions, 0);
            sample.Occupied.CopyTo(group.ZoneOccupied, 0);
            sample.Positions.Clear();
            sample.Occupied.Clear();
            group.PendingZone = sample;
        }

        public static void RoomChallengeZoneStartPostfix(ZoneControlChallengeModifier __instance,
            FlippableCover[] ___m_instanceBox, float ___m_timeElapsed, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null || !__runOriginal || Instance.IsClient) return;
            group.ZoneBoxes = ___m_instanceBox;
            group.ZoneProgress = ___m_timeElapsed;
            ZoneScratch sample = TakeZoneScratch(group);
            foreach (FlippableCover box in ___m_instanceBox)
            {
                if (box == null) continue;
                sample.Positions.Add(box.transform.position.XY());
                bool inRadius = false;
                foreach (ChallengeParticipant participant in group.Participants)
                    if (Vector2.Distance(box.specRigidbody.UnitCenter, participant.Position) < __instance.AuraRadius)
                    {
                        inRadius = true;
                        break;
                    }
                sample.Occupied.Add(inRadius);
            }
            PublishZoneSample(group, sample);
        }

        public static bool RoomChallengeZoneUpdatePrefix(ZoneControlChallengeModifier __instance,
            FlippableCover[] ___m_instanceBox, ref float ___m_timeElapsed, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            bool client = Instance.IsClient;
            if (client) ___m_timeElapsed = group.ZoneProgress;
            group.ZoneSubscribers = group.Subscribers;
            foreach (PlayerController player in group.ZoneSubscribers) player.IsGunLocked = true;
            ZoneScratch sample = client ? null : TakeZoneScratch(group);
            bool anyBox = false;
            for (int index = 0; index < ___m_instanceBox.Length; index++)
            {
                FlippableCover box = ___m_instanceBox[index];
                if (box == null) continue;
                anyBox = true;
                bool inRadius = client && group.ZoneOccupied[index];
                if (!client)
                {
                    int insideCount = 0;
                    foreach (ChallengeParticipant participant in group.Participants)
                        if (Vector2.Distance(box.specRigidbody.UnitCenter, participant.Position) < __instance.AuraRadius)
                            insideCount++;
                    ___m_timeElapsed = Mathf.Clamp(___m_timeElapsed + BraveTime.DeltaTime
                        * (insideCount - (group.Participants.Count - insideCount) * __instance.DecayScale),
                        0f, __instance.WinTimer + 1f);
                    inRadius = insideCount > 0;
                    sample.Positions.Add(box.transform.position.XY());
                    sample.Occupied.Add(inRadius);
                }
                foreach (PlayerController player in group.ZoneSubscribers)
                    if (Vector2.Distance(box.specRigidbody.UnitCenter, player.CenterPosition) < __instance.AuraRadius)
                        player.IsGunLocked = false;
                RoomChallengeZoneAnimation(__instance, box.spriteAnimator, inRadius);
            }
            if (!anyBox)
                foreach (PlayerController player in group.ZoneSubscribers) player.IsGunLocked = false;
            float scale = Mathf.Lerp(0.01f, 1f, ___m_timeElapsed / __instance.WinTimer);
            foreach (FlippableCover box in ___m_instanceBox)
                if (box != null) box.outlineEast.GetComponent<tk2dSprite>().scale = new Vector3(scale, scale, scale);
            if (!client)
            {
                group.ZoneProgress = ___m_timeElapsed;
                if (___m_timeElapsed >= __instance.WinTimer)
                {
                    RoomChallengePopZoneBoxes(__instance);
                    sample.Positions.Clear();
                    sample.Occupied.Clear();
                }
                PublishZoneSample(group, sample);
            }
            return false;
        }

        private static void ReleaseRoomChallengeConsumerLocalState(ChallengeRoomGroup group)
        {
            foreach (PlayerController player in group.ZoneSubscribers) player.IsGunLocked = false;
            group.ZoneSubscribers = EmptyRoomSubscribers;
        }

        public static bool RoomChallengeZoneDestroyPrefix(ZoneControlChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            ReleaseRoomChallengeConsumerLocalState(group);
            RoomChallengePopZoneBoxes(__instance);
            group.ZonePositions = new Vector2[0];
            group.ZoneOccupied = new bool[0];
            return false;
        }

        private void ApplyRoomChallengeConsumerState(ChallengeRoomGroup group, ChallengeRoomWire.GroupRecord record)
        {
            group.ZoneProgress = record.ZoneProgress;
            if (group.ZonePositions.Length != record.ZonePositions.Length)
                group.ZonePositions = new Vector2[record.ZonePositions.Length];
            for (int index = 0; index < group.ZonePositions.Length; index++)
                group.ZonePositions[index] = new Vector2(record.ZonePositions[index].X, record.ZonePositions[index].Y);
            group.ZoneOccupied = record.ZoneOccupied;
            ZoneControlChallengeModifier modifier = group.ZoneModifier;
            if (modifier == null) return;
            RoomChallengeZoneTimeField.SetValue(modifier, group.ZoneProgress);
            if (group.ZonePositions.Length == 0)
            {
                RoomChallengePopZoneBoxes(modifier);
                ReleaseRoomChallengeConsumerLocalState(group);
                return;
            }
            FlippableCover[] boxes = group.ZoneBoxes;
            if (boxes.Length != group.ZonePositions.Length)
            {
                boxes = new FlippableCover[group.ZonePositions.Length];
                Array.Copy(group.ZoneBoxes, boxes, Math.Min(group.ZoneBoxes.Length, boxes.Length));
            }
            for (int index = boxes.Length; index < group.ZoneBoxes.Length; index++)
                if (group.ZoneBoxes[index] != null)
                    GameManager.Instance.Dungeon.StartCoroutine(RoomChallengePopZoneBox(modifier, group.ZoneBoxes[index]));
            for (int index = 0; index < boxes.Length; index++)
            {
                Vector2 position = group.ZonePositions[index];
                if (boxes[index] == null)
                {
                    int variant;
                    GameObject instance = modifier.BoxPlaceable.InstantiateObject(group.Room,
                        position.ToIntVector2(VectorConversions.Floor) - group.Room.area.basePosition, out variant, 0);
                    boxes[index] = instance.GetComponent<FlippableCover>();
                    boxes[index].GetComponentInChildren<tk2dSpriteAnimator>().Play("moving_box_in");
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(boxes[index].specRigidbody);
                }
                boxes[index].transform.position = new Vector3(position.x, position.y, boxes[index].transform.position.z);
                boxes[index].specRigidbody.Reinitialize();
                OnChallengeZoneBoxReinitialized(boxes[index].specRigidbody);
                RoomChallengeZoneAnimation(modifier, boxes[index].spriteAnimator, group.ZoneOccupied[index]);
                float scale = Mathf.Lerp(0.01f, 1f, group.ZoneProgress / modifier.WinTimer);
                boxes[index].outlineEast.GetComponent<tk2dSprite>().scale = new Vector3(scale, scale, scale);
            }
            group.ZoneBoxes = boxes;
            RoomChallengeZoneBoxField.SetValue(modifier, boxes);
        }

        public static bool RoomChallengeCursePotStartPrefix(CursePotChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient) return false;
            int count = Mathf.Max(1, group.Room.CellsWithoutExits.Count / __instance.RoughAreaPerCursePot);
            CellValidator validator = delegate(IntVector2 position)
            {
                foreach (ChallengeParticipant participant in group.Participants)
                    if (Vector2.Distance(participant.Position, position.ToCenterVector2()) < 8f) return false;
                return true;
            };
            for (int index = 0; index < count; index++)
            {
                IntVector2? position = group.Room.GetRandomAvailableCell(IntVector2.One, CellTypes.FLOOR, false, validator);
                if (!position.HasValue) continue;
                CellData cell = GameManager.Instance.Dungeon.data[position.Value];
                if (cell.parentRoom == group.Room && cell.type == CellType.FLOOR && !cell.isOccupied
                    && !cell.containsTrap && !cell.isOccludedByTopWall)
                {
                    cell.containsTrap = true;
                    Instance.SpawnRoomChallengePlaceable(__instance, __instance.CursePot,
                        cell.position - group.Room.area.basePosition, ChallengePlaceableWire.Curse);
                }
            }
            return false;
        }

        public static bool RoomChallengeBreakableStartPrefix(BreakableProjectileChallengeModifier __instance,
            ref AIBulletBank ___m_bulletBank, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient) return false;
            ___m_bulletBank = __instance.GetComponent<AIBulletBank>();
            Action<MinorBreakable> callback = (Action<MinorBreakable>)Delegate.CreateDelegate(
                typeof(Action<MinorBreakable>), __instance, RoomChallengeBreakableCallback);
            foreach (MinorBreakable breakable in StaticReferenceManager.AllMinorBreakables)
                if (breakable != null && !breakable.IsBroken && breakable.CenterPoint.GetAbsoluteRoom() == group.Room
                    && !breakable.IgnoredForPotShotsModifier)
                {
                    breakable.OnBreakContext += callback;
                    group.ProjectileBreakables.Add(breakable);
                }
            return false;
        }

        public static bool RoomChallengeBreakableBrokenPrefix(BreakableProjectileChallengeModifier __instance,
            MinorBreakable mb, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal || Instance.IsClient || __instance == null || mb == null) return false;
            ChallengeParticipant target = null;
            float closestDistance = float.MaxValue;
            foreach (ChallengeParticipant participant in group.Participants)
            {
                float distance = Vector2.Distance(participant.Position, mb.CenterPoint);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    target = participant;
                }
            }
            if (target == null || target.EntryAge < 3f) return false;
            if (__instance.AimAtPlayer)
            {
                if (closestDistance > 1f) RoomChallengeFireBreakableBullet(__instance, mb.CenterPoint, target.Position - mb.CenterPoint);
            }
            else RoomChallengeFireBreakableBullet(__instance, mb.CenterPoint, UnityEngine.Random.insideUnitCircle.normalized);
            return false;
        }

        public static bool RoomChallengeBreakableDestroyPrefix(BreakableProjectileChallengeModifier __instance, bool __runOriginal)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null) return true;
            if (!__runOriginal) return false;
            Action<MinorBreakable> callback = (Action<MinorBreakable>)Delegate.CreateDelegate(
                typeof(Action<MinorBreakable>), __instance, RoomChallengeBreakableCallback);
            foreach (MinorBreakable breakable in group.ProjectileBreakables)
                if (breakable != null) breakable.OnBreakContext -= callback;
            group.ProjectileBreakables.Clear();
            return false;
        }

        static partial void OnChallengeZoneBoxReinitialized(object obstacle);
    }
}
