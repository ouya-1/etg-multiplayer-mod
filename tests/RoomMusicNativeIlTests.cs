using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    // Real game types and production transpiler, without constructing Unity objects.
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted;
        private sealed class NetworkRoom { public int enemies; public byte flags; }
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private bool CanCreateEnemyDummies() { return false; }
        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }
        private void LogBoth(string message) { }
    }
}
internal static class RoomMusicNativeIlTests
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        return Run();
    }
    private static int Run()
    {
        int checkedInstructions = 0;
        foreach (string name in new string[] { "NotifyEnteredNewRoom", "NotifyRoomSuddenlyHasEnemies" })
        {
            MethodInfo method = typeof(DungeonFloorMusicController).GetMethod(name);
            ILGenerator generator = new DynamicMethod("ReadOnlyMusicShape", typeof(void), Type.EmptyTypes).GetILGenerator();
            List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(method, generator);
            List<CodeInstruction> result = new List<CodeInstruction>(
                EtgMultiplayer.EtgMultiplayerPlugin.RoomMusicEnemiesTranspiler(original));
            if (original.Count != result.Count) throw new Exception("Instruction count changed");
            int replacements = 0;
            for (int i = 0; i < original.Count; i++)
            {
                CodeInstruction a = original[i], b = result[i];
                if (Equals(b.operand, typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("RoomMusicHasEnemies")))
                {
                    if (b.opcode != OpCodes.Call ||
                        !Equals(a.operand, typeof(RoomHandler).GetMethod("HasActiveEnemies")))
                        throw new Exception("Unexpected replacement");
                    replacements++;
                }
                else if (a.opcode != b.opcode || !Equals(a.operand, b.operand))
                    throw new Exception("Native music instruction changed");
                if (a.labels.Count != b.labels.Count || a.blocks.Count != b.blocks.Count)
                    throw new Exception("Native music control flow metadata changed");
                for (int j = 0; j < a.labels.Count; j++)
                    if (!a.labels[j].Equals(b.labels[j])) throw new Exception("Native branch label changed");
                checkedInstructions++;
            }
            if (replacements != 1) throw new Exception("Missing exact replacement");
            Console.WriteLine(name + ": preserved native instructions=" + original.Count);
        }
        Console.WriteLine("ROOM-MUSIC-NATIVE-IL PASS instructions=" + checkedInstructions
            + " nativeUnityExecution=false");
        return 0;
    }
}
