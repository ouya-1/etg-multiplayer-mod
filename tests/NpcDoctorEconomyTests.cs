using System;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public bool DoctorRuntimeEmpty
        {
            get
            {
                return doctorRemoteShows.Count == 0 && doctorTents.Count == 0
                    && doctorLocalShow == null && doctorDungeon == null && doctorSequence == 0;
            }
        }

        public bool DoctorDepartedState(int slot)
        {
            return doctorRemoteShows.Where(show => show.Frame.Slot == slot).All(show => show.Sequence == 0
                && !show.BottleSoundPending && (show.Frame.Visuals[4].Flags & 1) == 0);
        }

        public bool HasDoctorLocalSource { get { return doctorLocalShow != null && doctorSequence > 0; } }
    }
}

public static partial class Fixture
{
    private static void DoctorEconomyCases()
    {
        DoctorWireScalarCases();
        DoctorDepartureAndClearCases();
        DoctorAllocationShapeCases();
    }

    private static EtgMultiplayer.NpcDoctorFrame DoctorTestFrame(byte slot)
    {
        EtgMultiplayer.NpcDoctorFrame frame = new EtgMultiplayer.NpcDoctorFrame {
            Slot = slot, Sequence = 17, Phase = EtgMultiplayer.NpcDoctorPhase.Active,
            X = 4, Y = 5, GreetIdle = 1, SmashIdle = 2 };
        for (int index = 0; index < 5; index++)
            frame.Visuals[index] = new EtgMultiplayer.NpcDoctorVisual {
                Sprite = index + 8, Flags = 7, X = -10.5f - index, Y = 21.25f + index,
                Z = -32.125f - index, Height = 0.625f + index, ScaleX = -1.5f - index, ScaleY = 2.75f + index };
        return frame;
    }

    private static void DoctorWireScalarCases()
    {
        foreach (EtgMultiplayer.NpcDoctorPhase phase in new[] { EtgMultiplayer.NpcDoctorPhase.Active,
            EtgMultiplayer.NpcDoctorPhase.Complete, EtgMultiplayer.NpcDoctorPhase.Interrupted })
        foreach (bool replay in new[] { false, true })
        {
            EtgMultiplayer.NpcDoctorFrame frame = DoctorTestFrame(3);
            frame.Phase = phase; frame.Sequence = uint.MaxValue; frame.GreetIdle = 123; frame.SmashIdle = 456;
            byte[] packet = EtgMultiplayer.NpcDoctorWire.Write(frame, 255, replay);
            Check(packet.Length == 169 && EtgMultiplayer.NpcDoctorWire.Valid(packet, 255),
                "doctor economy codec preserves valid 169-byte packet " + phase + " replay=" + replay);
            Check(BitConverter.ToUInt32(packet, 0) == 0x4D475445 && packet[4] == 0x6B && packet[5] == 3
                && packet[6] == ((byte)phase | (replay ? 4 : 0)) && packet[7] == 255
                && BitConverter.ToUInt32(packet, 8) == uint.MaxValue && BitConverter.ToSingle(packet, 12) == 4
                && BitConverter.ToSingle(packet, 16) == 5 && BitConverter.ToUInt16(packet, 20) == 123
                && BitConverter.ToUInt16(packet, 22) == 456, "doctor economy codec preserves header offsets");
            EtgMultiplayer.NpcDoctorFrame decoded = EtgMultiplayer.NpcDoctorWire.Read(packet);
            Check(decoded.Slot == frame.Slot && decoded.Sequence == frame.Sequence && decoded.Phase == phase
                && decoded.Replay == replay && decoded.X == frame.X && decoded.Y == frame.Y
                && decoded.GreetIdle == frame.GreetIdle && decoded.SmashIdle == frame.SmashIdle,
                "doctor economy codec roundtrips header");
            for (int index = 0; index < 5; index++)
            {
                int offset = 24 + index * 29;
                EtgMultiplayer.NpcDoctorVisual source = frame.Visuals[index], result = decoded.Visuals[index];
                Check(BitConverter.ToInt32(packet, offset) == source.Sprite && packet[offset + 4] == source.Flags
                    && BitConverter.ToSingle(packet, offset + 5) == source.X
                    && BitConverter.ToSingle(packet, offset + 9) == source.Y
                    && BitConverter.ToSingle(packet, offset + 13) == source.Z
                    && BitConverter.ToSingle(packet, offset + 17) == source.Height
                    && BitConverter.ToSingle(packet, offset + 21) == source.ScaleX
                    && BitConverter.ToSingle(packet, offset + 25) == source.ScaleY,
                    "doctor economy codec preserves all visual offsets index=" + index);
                Check(result.Sprite == source.Sprite && result.Flags == source.Flags && result.X == source.X
                    && result.Y == source.Y && result.Z == source.Z && result.Height == source.Height
                    && result.ScaleX == source.ScaleX && result.ScaleY == source.ScaleY,
                    "doctor economy codec roundtrips distinct visual scalars index=" + index);
            }
        }
    }

    private static void DoctorDepartureAndClearCases()
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(true, 3, out tent);
        tent.DrGreet.renderer.enabled = false;
        for (byte slot = 1; slot <= 2; slot++)
        {
            plugin.Remote(slot, new GameObject("economy-patient-" + slot));
            plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(DoctorTestFrame(slot), 255));
        }
        plugin.Tick();
        Check(plugin.RemoteCount == 2 && plugin.Visual(1, 0).renderer.enabled && plugin.Visual(2, 4).renderer.enabled
            && !tent.DrSmash.renderer.enabled, "doctor economy multiple patients materialize and mask native doctors");
        plugin.Remove(1); plugin.Tick();
        Check(plugin.Phase(1) == "Interrupted" && plugin.DoctorDepartedState(1) && !plugin.Visual(1, 4).renderer.enabled
            && plugin.Phase(2) == "Active" && plugin.Visual(2, 0).renderer.enabled && plugin.Visual(2, 4).renderer.enabled,
            "doctor economy departure changes only matching patient and hands display to survivor");
        tk2dSprite[] visuals = new tk2dSprite[10];
        for (int index = 0; index < 5; index++)
        {
            visuals[index] = plugin.Visual(1, index);
            visuals[index + 5] = plugin.Visual(2, index);
        }
        int sounds = audio.Count;
        plugin.Remove(2); plugin.Tick();
        Check(plugin.RemoteCount == 2 && plugin.DoctorDepartedState(2) && !plugin.Visual(2, 4).renderer.enabled,
            "doctor economy final departure retains interrupted visual terminal without patient effect");
        plugin.sessionStarted = false; plugin.Tick();
        Check(plugin.DoctorRuntimeEmpty && visuals.All(sprite => sprite.gameObject.destroyed),
            "doctor economy offline clear retires every remote visual and runtime entry");
        Check(!tent.DrGreet.renderer.enabled && tent.DrSmash.renderer.enabled && tent.TableBottleSprite.renderer.enabled,
            "doctor economy offline clear restores each original renderer state");
        for (int iteration = 0; iteration < 8; iteration++) plugin.Tick();
        Check(plugin.DoctorRuntimeEmpty && audio.Count == sounds && heals == 0
            && GameManager.Instance.PrimaryPlayer.locks.Count == 0,
            "doctor economy repeated empty clear creates no native side effects or stale state");
        plugin = Reset(false, 0, out tent);
        tent.DrGreet.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
        tent.DoSmash();
        Check(plugin.HasDoctorLocalSource, "doctor economy native coroutine owns local presentation before clear");
        plugin.sessionStarted = false; plugin.Tick();
        Check(plugin.DoctorRuntimeEmpty && tent.IsProcessing && GameManager.Instance.PrimaryPlayer.locks.Contains("smash test"),
            "doctor economy clear retires local presentation without taking over native treatment cleanup");
    }

    private static void DoctorAllocationShapeCases()
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(Assembly.GetExecutingAssembly().Location))
        {
            TypeDefinition wire = assembly.MainModule.GetType("EtgMultiplayer.NpcDoctorWire");
            MethodDefinition write = wire.Methods.Single(method => method.Name == "Write");
            Check(!write.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Newarr
                && ((TypeReference)instruction.Operand).FullName == "System.Single"),
                "doctor economy Write has no temporary float-array allocation (IL only)");
            TypeDefinition plugin = assembly.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            foreach (string name in new[] { "RemoveDoctorParticipant", "ClearDoctorPresentation" })
            {
                MethodDefinition method = plugin.Methods.Single(value => value.Name == name);
                Check(!method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Newobj
                    && ((MethodReference)instruction.Operand).DeclaringType.FullName.StartsWith(
                        "System.Collections.Generic.List`1", StringComparison.Ordinal)),
                    "doctor economy " + name + " has no temporary collection allocation (IL only)");
            }
        }
    }
}
