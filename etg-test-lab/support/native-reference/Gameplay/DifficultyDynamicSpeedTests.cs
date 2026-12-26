using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayerMod;
using HarmonyLib;

// The runner supplies the native Flee, Update and turbo logic. Only path selection
// and Unity's actor/geometry boundaries are simulated.
static class GameManager { public static bool IsTurboMode; }
struct IntVector2 { public IntVector2 ToCenterVector2() { return this; } }
class AIActor
{
    public float MovementSpeed = 3.5f, DistanceToTarget = 1f;
    public bool TargetRigidbody, IsBlackPhantom, DoDustUps;
    public float SpeedAtPathStart;
    public Phantom BlackPhantomProperties = new Phantom();
    public void ClearPath() { }
    public void PathfindToPosition(IntVector2 point) { SpeedAtPathStart = MovementSpeed; }
}
class Phantom { public float MovementSpeedMultiplier = 2f; }
partial class KeybulletFleeBehavior
{
    enum State { Idle, Fleeing }
    State m_state;
    IntVector2 m_targetPos;
    float m_repathTimer, PathInterval;
    public AIActor m_aiActor;
    public bool FoundPoint = true;
    IntVector2? GetFleePoint() { return FoundPoint ? new IntVector2() : (IntVector2?)null; }
    public void Trigger() { Flee(); }
}
enum BehaviorResult { Continue }
abstract class Movement { public abstract BehaviorResult Update(); }
partial class ModifySpeedBehavior : Movement
{
    public AIActor m_aiActor;
    float minSpeed = 4f, maxSpeed = 8f, minSpeedDistance = 0f, maxSpeedDistance = 2f;
}
static class Mathf
{
    public static float InverseLerp(float a, float b, float v) { return (v - a) / (b - a); }
    public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
}

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
        bool sessionStarted = true, hosting = true;
        float elite = 1f;
        float GetActiveEliteMoveSpeedMultiplier(AIActor actor) { return elite; }
        static int failures;

        static void Expect(string label, float expected, float actual)
        {
            if (Math.Abs(actual - expected) < 0.0001f) return;
            Console.Error.WriteLine("FAIL {0}: expected {1}, got {2}", label, expected, actual);
            failures++;
        }

        void CheckFlee(RunDifficultyRules rules, float expected)
        {
            var actor = new AIActor();
            var state = new DifficultyActorState { started = true, baseMove = actor.MovementSpeed,
                move = DifficultyScalingPolicy.ComputeMobMoveSpeedScale(false, false, rules) };
            difficultyActors.Add(actor, state);
            actor.MovementSpeed *= state.move;
            var flee = new KeybulletFleeBehavior { m_aiActor = actor, FoundPoint = false };
            flee.Trigger();
            Expect("no path", 3.5f * state.move, actor.MovementSpeed);
            flee.FoundPoint = true;
            float configured = flee.FleeMoveSpeed;
            flee.FleeMoveSpeed = 0f;
            flee.Trigger();
            Expect("no override", 3.5f * state.move, actor.MovementSpeed);
            flee.FleeMoveSpeed = configured;
            flee.Trigger();
            Expect("path start", expected, actor.SpeedAtPathStart);
            Expect("flee", expected, actor.MovementSpeed);
            Expect("escape speed setting", 9.5f, flee.FleeMoveSpeed);
            GameManager.IsTurboMode = true;
            flee.Trigger();
            Expect("turbo once", expected * 1.5f, actor.MovementSpeed);
            GameManager.IsTurboMode = false;
            actor.IsBlackPhantom = true;
            flee.Trigger();
            Expect("jammed", 9.5f, actor.MovementSpeed);
            actor.IsBlackPhantom = false;
            hosting = false;
            flee.Trigger();
            Expect("client", 9.5f, actor.MovementSpeed);
            hosting = true;
            sessionStarted = false;
            flee.Trigger();
            Expect("outside session", 9.5f, actor.MovementSpeed);
            sessionStarted = true;
        }

        public static int Run()
        {
            Instance.InstallSpeedHooks(new Harmony("test.difficulty.speed"));
            Instance.CheckFlee(RunDifficultyRules.CreateNormal(), 9.5f);
            Instance.CheckFlee(RunDifficultyRules.CreateHard(), 9.975f);
            Instance.CheckFlee(RunDifficultyRules.CreateHell(), 10.45f);
            var custom = RunDifficultyRules.CreateNormal();
            custom.MobMoveBps = 7500;
            Instance.CheckFlee(custom, 7.125f);

            var actor = new AIActor();
            var change = new ModifySpeedBehavior { m_aiActor = actor };
            Instance.difficultyActors.Add(actor, new DifficultyActorState { started = true, move = 1.1f });
            Instance.elite = 1.15f;
            change.Update();
            Expect("no target", 3.5f, actor.MovementSpeed);
            actor.TargetRigidbody = true;
            change.Update();
            change.Update();
            Expect("dynamic swift", 6f * 1.1f * 1.15f, actor.MovementSpeed);
            actor.IsBlackPhantom = true;
            change.Update();
            Expect("native jam speed", 12f, actor.MovementSpeed);
            Console.WriteLine("Dynamic speed failures={0}", failures);
            return failures;
        }
    }

    class Entry
    {
        public static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string file = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
            try { return EtgMultiplayerPlugin.Run(); }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
