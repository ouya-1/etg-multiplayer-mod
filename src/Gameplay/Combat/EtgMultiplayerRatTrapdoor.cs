using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class RatTrapdoorBlankContextCore
    {
        private ResourcefulRatMinesHiddenTrapdoor ratTrapdoorBlank;

        internal void ReplayBlank(ResourcefulRatMinesHiddenTrapdoor door)
        {
            ratTrapdoorBlank = door;
            try { door.OnBlank(); }
            finally { ClearTarget(); }
        }

        internal RoomHandler ResolveRoom(PlayerController player)
        {
            return ratTrapdoorBlank != null ? ratTrapdoorBlank.transform.position.GetAbsoluteRoom() : player.CurrentRoom;
        }

        internal void ClearTarget()
        {
            ratTrapdoorBlank = null;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class RatTrapdoorBinding
        {
            internal ResourcefulRatMinesHiddenTrapdoor Door;
            internal int Id;
            internal Color[] LocalGoopColors = new Color[4096];
            internal byte[] ReportedGoop = new byte[32], PendingGoop = new byte[32];
            internal readonly Dictionary<int, float> Digs = new Dictionary<int, float>();
            internal bool GoopPending, MaskChanged = true;
            internal readonly bool[] ChangedChunks = new bool[RatTrapdoorWire.Chunks];
            internal uint AppliedSequence;
            internal float SendAt, SnapshotAt;
            internal int SnapshotCursor = -1;
            internal RatTrapdoorMessage State;
        }

        private sealed class RatTrapdoorMirror
        {
            internal readonly uint[] ChunkSequences = new uint[RatTrapdoorWire.Chunks];
            internal readonly byte[] Pixels = new byte[RatTrapdoorWire.MaskBytes];
            internal RatTrapdoorMessage State;
            internal bool MaskChanged;
        }

        private static readonly FieldInfo RatBlendColors = AccessTools.Field(typeof(ResourcefulRatMinesHiddenTrapdoor), "m_blendTexColors");
        private static readonly FieldInfo RatBlendTexture = AccessTools.Field(typeof(ResourcefulRatMinesHiddenTrapdoor), "m_blendTex");
        private static readonly FieldInfo RatBlendDirty = AccessTools.Field(typeof(ResourcefulRatMinesHiddenTrapdoor), "m_blendTexDirty");
        private static readonly FieldInfo RatCreatedRoom = AccessTools.Field(typeof(ResourcefulRatMinesHiddenTrapdoor), "m_createdRoom");
        private static readonly FieldInfo RatHasCreatedRoom = AccessTools.Field(typeof(ResourcefulRatMinesHiddenTrapdoor), "m_hasCreatedRoom");
        private static readonly MethodInfo RatUpdatePositions = AccessTools.Method(typeof(ResourcefulRatMinesHiddenTrapdoor), "UpdatePlayerPositions");
        private static readonly MethodInfo RatUpdateGoop = AccessTools.Method(typeof(ResourcefulRatMinesHiddenTrapdoor), "UpdateGoopedCells");
        private static readonly MethodInfo RatUpdateDust = AccessTools.Method(typeof(ResourcefulRatMinesHiddenTrapdoor), "UpdatePlayerDustups");
        private static readonly MethodInfo RatSoftRadius = AccessTools.Method(typeof(ResourcefulRatMinesHiddenTrapdoor), "SoftUpdateRadius");
        private readonly Dictionary<int, RatTrapdoorBinding> ratTrapdoors = new Dictionary<int, RatTrapdoorBinding>();
        private readonly Dictionary<int, RatTrapdoorMirror> ratTrapdoorMirrors = new Dictionary<int, RatTrapdoorMirror>();
        private RatTrapdoorMessage ratTrapdoorReplay;
        private readonly RatTrapdoorBlankContextCore ratTrapdoorBlankContext = new RatTrapdoorBlankContextCore();

        private void InstallRatTrapdoorHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin), native = typeof(ResourcefulRatMinesHiddenTrapdoor);
            harmony.Patch(AccessTools.Method(native, "LateUpdate"),
                prefix: new HarmonyMethod(hooks, "RatTrapdoorLatePrefix"),
                transpiler: new HarmonyMethod(hooks, "RatTrapdoorUploadTranspiler"));
            harmony.Patch(RatSoftRadius, prefix: new HarmonyMethod(hooks, "RatTrapdoorDigPrefix"));
            harmony.Patch(AccessTools.Method(native, "OnBlank"),
                prefix: new HarmonyMethod(hooks, "RatTrapdoorBlankPrefix"),
                transpiler: new HarmonyMethod(hooks, "RatTrapdoorBlankTranspiler"));
            harmony.Patch(AccessTools.Method(native, "OnNearbyExplosion"),
                prefix: new HarmonyMethod(hooks, "RatTrapdoorExplosionPrefix"));
            harmony.Patch(AccessTools.Method(native, "Open"), prefix: new HarmonyMethod(hooks, "RatTrapdoorOpenPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Dungeon), "AddRuntimeRoomCluster"),
                postfix: new HarmonyMethod(hooks, "RatTrapdoorClusterPostfix"),
                transpiler: new HarmonyMethod(hooks, "RatTrapdoorClusterTranspiler"));
        }

        private RatTrapdoorBinding BindRatTrapdoor(ResourcefulRatMinesHiddenTrapdoor door)
        {
            int id = EnvironmentId(RatTrapdoorWire.EnvironmentKind, door);
            RatTrapdoorBinding binding;
            if (!ratTrapdoors.TryGetValue(id, out binding))
            {
                binding = new RatTrapdoorBinding { Door = door, Id = id,
                    State = new RatTrapdoorMessage { Id = id, Operation = RatTrapdoorWire.State,
                        X = door.transform.position.x, Y = door.transform.position.y, Pixels = new byte[RatTrapdoorWire.MaskBytes] } };
                ratTrapdoors.Add(id, binding);
            }
            return binding;
        }

        public static bool RatTrapdoorLatePrefix(ResourcefulRatMinesHiddenTrapdoor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (!plugin.EnvironmentSceneReady()) return false;
            RatTrapdoorBinding binding = plugin.BindRatTrapdoor(__instance);
            if (!plugin.IsClient) return true;
            if (__instance.RevealPercentage >= 1f || binding.State.Reveal >= 1f) return false;
            Color[] authoritative = (Color[])RatBlendColors.GetValue(__instance);
            RatBlendColors.SetValue(__instance, binding.LocalGoopColors);
            try { RatUpdateGoop.Invoke(__instance, null); }
            finally { RatBlendColors.SetValue(__instance, authoritative); }
            if ((bool)RatBlendDirty.GetValue(__instance))
            {
                for (int cell = 0; cell < 256; cell++)
                {
                    int pixel = (cell / 16) * 4 * 64 + (cell % 16) * 4;
                    byte bit = (byte)(1 << (cell % 8));
                    if (binding.LocalGoopColors[pixel].r != 1f || (binding.ReportedGoop[cell / 8] & bit) != 0) continue;
                    binding.ReportedGoop[cell / 8] |= bit;
                    binding.PendingGoop[cell / 8] |= bit;
                    binding.GoopPending = true;
                }
                RatBlendDirty.SetValue(__instance, false);
            }
            RatUpdatePositions.Invoke(__instance, null);
            return false;
        }

        public static bool RatTrapdoorDigPrefix(ResourcefulRatMinesHiddenTrapdoor __instance,
            IntVector2 __0, int __1, float __2, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            RatTrapdoorBinding binding = plugin.BindRatTrapdoor(__instance);
            int pixel = __0.y * 64 + __0.x;
            float amount;
            binding.Digs.TryGetValue(pixel, out amount);
            binding.Digs[pixel] = amount + __2;
            __result = false;
            return false;
        }

        public static IEnumerable<CodeInstruction> RatTrapdoorUploadTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo apply = AccessTools.Method(typeof(Texture2D), "Apply", Type.EmptyTypes);
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(apply))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(instruction.labels);
                    load.blocks.AddRange(instruction.blocks);
                    yield return load;
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatTrapdoorUpload"));
                }
                else yield return instruction;
            }
        }

        public static void RatTrapdoorUpload(Texture2D texture, ResourcefulRatMinesHiddenTrapdoor door)
        {
            texture.Apply();
            RatBlendDirty.SetValue(door, false);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted) plugin.BindRatTrapdoor(door).MaskChanged = true;
        }

        public static bool RatTrapdoorBlankPrefix(ResourcefulRatMinesHiddenTrapdoor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (GameManager.Instance.BestActivePlayer.CurrentRoom == __instance.transform.position.GetAbsoluteRoom())
                plugin.SendRatTrapdoorRequest(plugin.BindRatTrapdoor(__instance), new RatTrapdoorMessage { Operation = RatTrapdoorWire.Blank });
            return false;
        }

        public static IEnumerable<CodeInstruction> RatTrapdoorBlankTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo room = AccessTools.PropertyGetter(typeof(PlayerController), "CurrentRoom");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(room))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatTrapdoorBlankRoom");
                }
                yield return copy;
            }
        }

        public static RoomHandler RatTrapdoorBlankRoom(PlayerController player)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null ? plugin.ratTrapdoorBlankContext.ResolveRoom(player) : player.CurrentRoom;
        }

        public static bool RatTrapdoorExplosionPrefix(ResourcefulRatMinesHiddenTrapdoor __instance, Vector3 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (!plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource)) return false;
            if ((__instance.transform.position.XY() + new Vector2(2f, 2f) - __0.XY()).sqrMagnitude
                < __instance.ExplosionReactDistance * __instance.ExplosionReactDistance)
                plugin.SendRatTrapdoorRequest(plugin.BindRatTrapdoor(__instance), new RatTrapdoorMessage {
                    Operation = RatTrapdoorWire.Explosion, ExplosionX = __0.x, ExplosionY = __0.y });
            return false;
        }

        private void SendRatTrapdoorRequest(RatTrapdoorBinding binding, RatTrapdoorMessage value)
        {
            value.Id = binding.Id; value.X = binding.State.X; value.Y = binding.State.Y;
            value.Slot = mySlot; value.Sequence = ResolveEnvironmentTransaction();
            DispatchEnvironmentRequest(RatTrapdoorWire.Build(value, ProtocolRevision), value.Id, value.Sequence);
        }

        private byte ApplyRatTrapdoorRequest(RatTrapdoorMessage value)
        {
            RatTrapdoorBinding binding;
            if (!ratTrapdoors.TryGetValue(value.Id, out binding) || binding.Door == null) return EnvironmentAckBusy;
            ResourcefulRatMinesHiddenTrapdoor door = binding.Door;
            if (value.Operation == RatTrapdoorWire.Dig)
                foreach (RatTrapdoorDig dig in value.Digs)
                    RatSoftRadius.Invoke(door, new object[] { new IntVector2(dig.Pixel % 64, dig.Pixel / 64), (int)dig.Radius, dig.Amount });
            else if (value.Operation == RatTrapdoorWire.Goop)
            {
                Color[] colors = (Color[])RatBlendColors.GetValue(door);
                for (int cell = 0; cell < 256; cell++)
                    if ((value.Pixels[cell / 8] & (1 << (cell % 8))) != 0)
                        for (int horizontal = 0; horizontal < 4; horizontal++)
                            for (int vertical = 0; vertical < 4; vertical++)
                                colors[((cell / 16) * 4 + vertical) * 64 + (cell % 16) * 4 + horizontal] = Color.white;
                RatBlendDirty.SetValue(door, true);
            }
            else if (value.Operation == RatTrapdoorWire.Blank)
                ratTrapdoorBlankContext.ReplayBlank(door);
            else if (value.Operation == RatTrapdoorWire.Explosion)
                door.OnNearbyExplosion(new Vector3(value.ExplosionX, value.ExplosionY, 0f));
            return EnvironmentAckApplied;
        }

        public static bool RatTrapdoorOpenPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.ratTrapdoorReplay != null;
        }

        public static void RatTrapdoorClusterPostfix(Dungeon __instance, List<RoomHandler> __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.ratTrapdoorReplay == null) return;
            ClientJournalRestore restore = plugin.pendingTeleporterJournalPosition;
            if (restore == null) return;
            IntVector2 journalCell = restore.snapshot.position.ToIntVector2(VectorConversions.Floor);
            DungeonData data = __instance.data;
            if (data.CheckInBoundsAndValid(journalCell) && data[journalCell].type == CellType.FLOOR
                && __result.Contains(data[journalCell].parentRoom))
                plugin.StartCoroutine(plugin.RestoreTeleporterJournalPosition(restore));
        }

        public static IEnumerable<CodeInstruction> RatTrapdoorClusterTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo width = AccessTools.PropertyGetter(typeof(DungeonData), "Width");
            bool originRead = false;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (!originRead && copy.Calls(width))
                {
                    originRead = true;
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatTrapdoorClusterWidth");
                }
                MethodInfo method = copy.operand as MethodInfo;
                if (copy.opcode == OpCodes.Call && method != null && method.DeclaringType == typeof(BraveUtility)
                    && method.Name == "MultidimensionalArrayResize" && method.IsGenericMethod
                    && method.GetGenericArguments()[0] == typeof(CellData))
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RatTrapdoorResizeCells");
                yield return copy;
            }
        }

        public static int RatTrapdoorClusterWidth(DungeonData data)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.ratTrapdoorReplay != null ? plugin.ratTrapdoorReplay.TargetX - 6 : data.Width;
        }

        public static CellData[][] RatTrapdoorResizeCells(CellData[][] cells, int oldWidth, int oldHeight, int newWidth, int newHeight)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.ratTrapdoorReplay != null)
                newWidth = Math.Max(oldWidth, newWidth - oldWidth + plugin.ratTrapdoorReplay.TargetX - 6);
            return BraveUtility.MultidimensionalArrayResize(cells, oldWidth, oldHeight, newWidth, Math.Max(oldHeight, newHeight));
        }
    }
}
