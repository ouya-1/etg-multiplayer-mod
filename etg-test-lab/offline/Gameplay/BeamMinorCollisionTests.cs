using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

internal static class BeamMinorCollisionTests
{
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        Run();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run() { EtgMultiplayer.EtgMultiplayerPlugin.CheckBeamMinor(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        sealed class EnvironmentState { public bool replayingEnvironment; }
        readonly EnvironmentState environmentState = new EnvironmentState();
        bool sessionStarted = true, IsClient = true;
        bool ready = true;
        readonly List<MinorBreakable> requests = new List<MinorBreakable>();
        bool EnvironmentSceneReady() { return ready; }
        void SendEnvironmentRequest(MinorBreakable minor, byte kind, float amount) { requests.Add(minor); }

        static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            Console.WriteLine("PASS " + description);
        }

        internal static void CheckBeamMinor()
        {
            MethodInfo query = AccessTools.Method(typeof(BasicBeamController), "FindBeamTarget");
            MethodInfo frame = AccessTools.Method(typeof(BasicBeamController), "HandleBeamFrame");
            Type hooks = typeof(EtgMultiplayerPlugin);
#if GAME_IL
            var targetCode = new List<CodeInstruction>(BeamTargetMinorTranspiler(PatchProcessor.GetOriginalInstructions(query)));
            var frameCode = new List<CodeInstruction>(BeamFrameMinorTranspiler(PatchProcessor.GetOriginalInstructions(frame)));
            MethodInfo directional = AccessTools.Method(typeof(MinorBreakable), "Break", new[] { typeof(Vector2) });
            MethodInfo targetHook = AccessTools.Method(hooks, "BreakBeamTargetMinor");
            MethodInfo frameHook = AccessTools.Method(hooks, "ShouldBreakBeamFrameMinor");
            Check(targetCode.FindAll(item => item.Calls(targetHook)).Count == 1 && !targetCode.Exists(item => item.Calls(directional)),
                "installed game: target Break routed through shadow check");
            int filter = frameCode.FindIndex(item => item.Calls(frameHook));
            int firstQuery = frameCode.FindIndex(item => item.Calls(query));
            int artQuery = frameCode.FindLastIndex(item => item.Calls(query));
            int minor = frameCode.FindIndex(item => item.Calls(AccessTools.PropertyGetter(typeof(BraveBehaviour), "minorBreakable")));
            Check(firstQuery < minor && minor < filter && filter < artQuery && frameCode[filter - 3].opcode == OpCodes.Ldarg_0
                && frameCode[filter - 2].IsLdloc() && Equals(frameCode[filter - 2].operand, frameCode[minor - 1].operand)
                && frameCode[filter - 1].IsLdloc() && Equals(frameCode[filter - 1].operand, frameCode[firstQuery - 2].operand)
                && Equals(frameCode[filter - 1].operand, frameCode[artQuery - 2].operand),
                "installed game: hit body and shared collision/art ignore list, not damage list");
            int normal = frameCode.FindIndex(item => item.Calls(directional));
            int noNormal = frameCode.FindIndex(item => item.Calls(AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes)));
            Check(filter < normal && normal < noNormal && frameCode[filter + 1].opcode == OpCodes.Brfalse
                && frameCode[noNormal + 1].labels.Contains((Label)frameCode[filter + 1].operand)
                && ((FieldInfo)frameCode[noNormal + 2].operand).Name == "m_beamGoopModifier",
                "installed game: bypass both outer overloads but retain impact processing");
#else
            var pot = new SpeculativeRigidbody { minorBreakable = new MinorBreakable() };
            var mirror = new SpeculativeRigidbody { minorBreakable = new MinorBreakable { OnlyBrokenByCode = true } };
            var target = new SpeculativeRigidbody();
            var beam = new BasicBeamController { Path = new[] { pot, target } };
            var sent = Instance.requests;
            Check(beam.HandleBeamFrame(true) == null && beam.Queries == 100 && sent.Count == 200,
                "fixture before patch: unbroken obstacle reaches query cap");
            var harmony = new Harmony("etgm.test.beam-minor");
            harmony.Patch(query, transpiler: new HarmonyMethod(hooks, "BeamTargetMinorTranspiler"));
            harmony.Patch(frame, transpiler: new HarmonyMethod(hooks, "BeamFrameMinorTranspiler"));
            sent.Clear();
            Check(beam.HandleBeamFrame(true) == target && beam.Queries == 2 && beam.Impacts == 1
                && sent.Count == 1 && sent[0] == pot.minorBreakable && pot.minorBreakable.LastDirection == 1,
                "client: two queries, one request with initial direction, one impact and rear target");
            beam.Path = new[] { pot, mirror, target };
            sent.Clear();
            Check(beam.HandleBeamFrame(false) == target && beam.Queries == 3 && beam.Impacts == 2 && sent.Count == 2
                && sent[0] == pot.minorBreakable && sent[1] == mirror.minorBreakable && mirror.minorBreakable.LastDirection == 0,
                "next frame retries; distinct obstacles and no-normal code-only break");
            sent.Clear();
            Check(beam.HandleBeamFrame(true, pot) == target && beam.Queries == 2 && sent.Count == 1
                && sent[0] == mirror.minorBreakable && mirror.minorBreakable.LastDirection == -1,
                "existing ignore entry and directional code-only break");
            sent.Clear();
            shadowBeams.Add(beam);
            Check(beam.HandleBeamFrame(true) == target && beam.Queries == 3 && sent.Count == 0
                && beam.FindBeamTarget(new SpeculativeRigidbody[0]) == pot && sent.Count == 0,
                "shadow: no request from frame or independent target query");
            Instance.IsClient = false;
            Check(beam.HandleBeamFrame(false) == target && beam.Queries == 3 && !pot.Broken && !mirror.Broken,
                "host shadow: neither native destruction nor repeated queries");
            shadowBeams.Clear();
            foreach (string role in new[] { "host", "solo", "replay" })
            {
                Instance.IsClient = role != "host";
                Instance.sessionStarted = role != "solo";
                Instance.environmentState.replayingEnvironment = role == "replay";
                pot.minorBreakable.NativeCalls = mirror.minorBreakable.NativeCalls = 0;
                Check(beam.HandleBeamFrame(true) == target && pot.minorBreakable.NativeCalls == 2
                    && mirror.minorBreakable.NativeCalls == 1 && sent.Count == 0, role + ": original Break paths");
            }
            Instance.environmentState.replayingEnvironment = false;
            pot.minorBreakable.NativeCalls = mirror.minorBreakable.NativeCalls = 0;
            Instance.ready = false;
            Check(beam.HandleBeamFrame(false) == target && sent.Count == 0 && beam.Queries == 3,
                "scene not ready: still no requests or repeated queries");
            Instance.ready = true;
            pot.Blocks = true;
            Check(beam.HandleBeamFrame(true) == pot && beam.Queries == 1 && beam.Impacts == 0 && sent.Count == 1,
                "blocker takes precedence over the minor branch");
#endif
        }
    }
}

#if !GAME_IL
namespace UnityEngine { public struct Vector2 { public int Direction; } }
public class BeamController { }
public class BraveBehaviour { public MinorBreakable minorBreakable { get; set; } }
public class SpeculativeRigidbody : BraveBehaviour
{
    public bool Blocks;
    public bool Broken { get { return minorBreakable != null && minorBreakable.NativeCalls > 0; } }
}
public class MinorBreakable
{
    public bool OnlyBrokenByCode;
    public int NativeCalls, LastDirection;
    public void Break() { Break(new Vector2()); }
    public void Break(Vector2 direction)
    {
        LastDirection = direction.Direction;
        if (EtgMultiplayer.EtgMultiplayerPlugin.MinorBreakPrefix(this)) NativeCalls++;
    }
}
public class BasicBeamController : BeamController
{
    public SpeculativeRigidbody[] Path;
    public int Queries, Impacts;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public SpeculativeRigidbody FindBeamTarget(SpeculativeRigidbody[] ignored)
    {
        Queries++;
        foreach (var body in Path)
        {
            if (body.Broken || Array.IndexOf(ignored, body) >= 0) continue;
            if (body.minorBreakable != null && !body.minorBreakable.OnlyBrokenByCode)
                body.minorBreakable.Break(new Vector2 { Direction = 1 });
            return body;
        }
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public SpeculativeRigidbody HandleBeamFrame(bool normal, params SpeculativeRigidbody[] initial)
    {
        Queries = Impacts = 0;
        var ignored = new List<SpeculativeRigidbody>(initial);
        while (Queries < 100)
        {
            SpeculativeRigidbody hit = FindBeamTarget(ignored.ToArray());
            if (hit == null || hit.Blocks) return hit;
            if (hit.minorBreakable != null)
            {
                if (normal) hit.minorBreakable.Break(new Vector2 { Direction = -1 });
                else hit.minorBreakable.Break();
                Impacts++;
            }
            else return hit;
        }
        return null;
    }
}
#endif
