using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { }
    public class Transform { public Vector3 position; }
    public class GameObject
    {
        internal bool Destroyed;
        internal tk2dSpriteAnimator Animator = new tk2dSpriteAnimator();
        public readonly Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return Animator as T; }
    }
    public static class Object { public static void Destroy(GameObject target) { target.Destroyed = true; } }
}

public class tk2dBaseSprite { }
public class tk2dSpriteAnimator
{
    internal int RetireCalls;
    internal string LastClip;
    public void PlayAndDestroyObject(string clip) { RetireCalls++; LastClip = clip; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PlayerVitals { }
        private sealed class RemotePresentation { internal bool visible = true; }
        private bool sessionStarted = true;
        private readonly MeterTable meterTable = new MeterTable(3);
        private readonly List<int> meterSlotsScratch = new List<int>();
        private readonly Dictionary<int, MeterSparkState> meterSparks = new Dictionary<int, MeterSparkState>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private long meterPresentFrames, meterPresentSlots, meterUpdates, meterReads, meterBursts, meterVfxMissing;
        private byte meterLastBits;
        private int spawned, fireCalls, smokeCalls;
        private static int ShaderQualityValue() { return 2; }
        private RemotePresentation PresentationFor(int slot) { return new RemotePresentation(); }
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return new tk2dBaseSprite(); }
        private GameObject SpawnRageFace(GameObject ghost, tk2dBaseSprite body) { spawned++; return new GameObject(); }
        private void EmitBurningSparks(MeterSparkState state, Vector3 at, PlayerVitals vitals, float dt, bool quality)
        { fireCalls++; }
        private void EmitRageSparks(MeterSparkState state, Vector3 at, PlayerVitals vitals, float dt, bool quality)
        { smokeCalls++; }
        private static int checks, failures;

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + label);
        }

        private static EtgMultiplayerPlugin Setup()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            for (int slot = 1; slot <= 2; slot++)
            {
                plugin.ghosts[slot] = new GameObject();
                plugin.playerVitals[slot] = new PlayerVitals();
                plugin.NotePlayerMeters(slot, MeterWire.Rage);
            }
            plugin.TickMeterPresentation(0.01f);
            return plugin;
        }

        private static bool Retired(GameObject face)
        { return face.Animator.RetireCalls == 1 && face.Animator.LastClip == "rage_face_vfx_out"; }

        private static void ZeroState()
        {
            EtgMultiplayerPlugin plugin = Setup();
            MeterSparkState firstState = plugin.meterSparks[1];
            GameObject first = firstState.rageVfx;
            GameObject second = plugin.meterSparks[2].rageVfx;
            plugin.NotePlayerMeters(1, 0);
            plugin.TickMeterPresentation(0.01f);
            Check(Retired(first), "zero state retires live face through the native out clip");
            Check(firstState.rageVfx == null && firstState.rageFaceIdle == 0,
                "zero state clears owned face reference and timer");
            Check(!plugin.meterSparks.ContainsKey(1), "zero state removes the retired slot");
            Check(second.Animator.RetireCalls == 0 && plugin.meterSparks[2].rageVfx == second,
                "zero state leaves another slot active");
            plugin.TickMeterPresentation(0.01f);
            plugin.ResetMeterSession();
            Check(first.Animator.RetireCalls == 1, "later zero ticks and reset never retire the old face twice");
            Check(Retired(second), "session reset still retires remaining slots");
        }

        private static void MissingInputs(bool missingGhost)
        {
            EtgMultiplayerPlugin plugin = Setup();
            MeterSparkState state = plugin.meterSparks[1];
            GameObject face = state.rageVfx;
            if (missingGhost) plugin.ghosts.Remove(1); else plugin.playerVitals.Remove(1);
            plugin.TickMeterPresentation(0.01f);
            string label = missingGhost ? "missing ghost" : "missing vitals";
            Check(Retired(face), label + " retires the tracked face before forgetting state");
            Check(!plugin.meterSparks.ContainsKey(1) && state.rageVfx == null,
                label + " removes state after clearing its reference");
            plugin.TickMeterPresentation(0.01f);
            Check(face.Animator.RetireCalls == 1, label + " repeated ticks never retire twice");
        }

        private static void OtherMeterAndNewRage()
        {
            EtgMultiplayerPlugin plugin = Setup();
            MeterSparkState state = plugin.meterSparks[1];
            GameObject face = state.rageVfx;
            plugin.NotePlayerMeters(1, MeterWire.Fire);
            plugin.TickMeterPresentation(0.01f);
            Check(Retired(face) && plugin.meterSparks[1] == state,
                "nonzero nonrage state keeps its meter state and retires face");
            Check(plugin.fireCalls == 1, "nonrage transition preserves burning spark delivery");
            plugin.NotePlayerMeters(1, 0);
            plugin.TickMeterPresentation(0.01f);
            plugin.NotePlayerMeters(1, MeterWire.Rage);
            plugin.TickMeterPresentation(0.01f);
            GameObject renewed = plugin.meterSparks[1].rageVfx;
            Check(renewed != null && renewed != face && plugin.spawned == 3,
                "a later rage state creates a new independent face");
            Check(face.Animator.RetireCalls == 1 && renewed.Animator.RetireCalls == 0,
                "new rage never revives or retires the old face twice");
        }

        private static void ExistingExpiryAndFallback()
        {
            EtgMultiplayerPlugin plugin = Setup();
            GameObject face = plugin.meterSparks[1].rageVfx;
            plugin.TickMeterPresentation(1.1f);
            Check(Retired(face), "existing one second expiry still uses native out clip");
            plugin.NotePlayerMeters(1, 0);
            plugin.TickMeterPresentation(0.01f);
            Check(face.Animator.RetireCalls == 1, "zero state after natural expiry never double retires");
            plugin = Setup();
            face = plugin.meterSparks[1].rageVfx;
            face.Animator = null;
            plugin.NotePlayerMeters(1, 0);
            plugin.TickMeterPresentation(0.01f);
            Check(face.Destroyed, "existing missing animator fallback destroys the owned face");
        }

        public static int Main()
        {
            ZeroState();
            MissingInputs(true);
            MissingInputs(false);
            OtherMeterAndNewRage();
            ExistingExpiryAndFallback();
            Console.WriteLine("RAGE_FACE_RETIREMENT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
