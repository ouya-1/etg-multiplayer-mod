using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        private static readonly List<GameObject> pending = new List<GameObject>();
        public static void Destroy(Object value)
        {
            GameObject target = value as GameObject;
            if (target != null && !pending.Contains(target)) pending.Add(target);
        }
        internal static void FlushDestroy()
        {
            foreach (GameObject target in pending)
            {
                foreach (Component component in target.Components)
                {
                    MethodInfo callback = component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (callback != null) callback.Invoke(component, null);
                }
                target.destroyed = true;
            }
            pending.Clear();
        }
        public static bool operator ==(Object first, Object second)
        {
            bool firstMissing = ReferenceEquals(first, null) || first.destroyed;
            bool secondMissing = ReferenceEquals(second, null) || second.destroyed;
            return firstMissing || secondMissing ? firstMissing == secondMissing : ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object { public GameObject gameObject; }
    public class MonoBehaviour : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        internal readonly List<Component> Components = new List<Component>();
        public readonly Transform transform = new Transform();
        public readonly string name;
        public GameObject(string value) { name = value; }
        public T AddComponent<T>() where T : Component
        {
            T component = (T)Activator.CreateInstance(typeof(T), true);
            component.gameObject = this;
            Components.Add(component);
            return component;
        }
    }
}

public enum AKRESULT { AK_Fail, AK_Success }
public static class AkSoundEngine
{
    internal static bool Initialized = true, RefuseRegistration;
    internal static int Registers, Unregisters, Posts, InvalidUnregisters;
    internal static readonly HashSet<GameObject> Registered = new HashSet<GameObject>();
    internal static bool IsInitialized() { return Initialized; }
    internal static AKRESULT RegisterGameObj(GameObject emitter)
    {
        if (RefuseRegistration) return AKRESULT.AK_Fail;
        Registers++;
        Registered.Add(emitter);
        return AKRESULT.AK_Success;
    }
    internal static AKRESULT UnregisterGameObj(GameObject emitter)
    {
        Unregisters++;
        if (!Initialized || !Registered.Remove(emitter)) InvalidUnregisters++;
        return AKRESULT.AK_Success;
    }
    internal static AKRESULT SetObjectPosition(GameObject emitter, float x, float y, float z,
        float forwardX, float forwardY, float forwardZ, float upX, float upY, float upZ)
    { return AKRESULT.AK_Success; }
    internal static uint PostEvent(string eventName, GameObject emitter) { Posts++; return 1; }
    internal static void Reset()
    {
        Initialized = true; RefuseRegistration = false;
        Registers = Unregisters = Posts = InvalidUnregisters = 0;
        Registered.Clear();
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private struct PlayerImpactPlayback { internal string token; internal float x, y, z; }
        private long playerImpactEmitterPoolExhausted;
        private int playerImpactNativePlaybackDepth;
        private static int checks, failures;
        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) failures++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + label);
        }
        private bool PlayImpact()
        {
            return PlayerImpactPlayEvent(new PlayerImpactPlayback { token = "ak47", x = 1, y = 2, z = 3 });
        }
        private static void SceneAndPluginLifetime()
        {
            AkSoundEngine.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Check(plugin.PlayImpact() && AkSoundEngine.Posts == 1, "actual impact playback still posts once");
            Check(AkSoundEngine.Registers == 8 && AkSoundEngine.Registered.Count == 8,
                "actual impact entry creates its existing eight-slot pool");
            GameObject impact = plugin.playerImpactEmitters[0];
            GameObject kick = plugin.KickableKickAudioEmitter();
            Check(impact.Components.Count == 1 && impact.Components[0] is OwnedAudioEmitter,
                "successful impact registration owns one destroy-only component");
            Check(kick.Components.Count == 1 && kick.Components[0] is OwnedAudioEmitter,
                "successful kick registration owns one destroy-only component");
            bool reused = true;
            for (int index = 0; index < 16; index++) reused &= plugin.PlayImpact();
            for (int index = 0; index < 8; index++) plugin.KickableKickAudioEmitter();
            Check(reused && AkSoundEngine.Registers == 12 && plugin.playerImpactEmitters[0] == impact
                && plugin.kickableKickAudioEmitters[0] == kick, "both fixed pools reuse their registered objects");
            int posts = AkSoundEngine.Posts;
            UnityEngine.Object.Destroy(impact);
            UnityEngine.Object.Destroy(kick);
            Check(AkSoundEngine.Unregisters == 0, "scene destruction unregisters at the destroy callback");
            UnityEngine.Object.FlushDestroy();
            Check(AkSoundEngine.Unregisters == 2 && !AkSoundEngine.Registered.Contains(impact)
                && !AkSoundEngine.Registered.Contains(kick), "scene destruction retires both live registrations");
            for (int index = 0; index < 8; index++) plugin.PlayerImpactNextEmitter();
            for (int index = 0; index < 4; index++) plugin.KickableKickAudioEmitter();
            Check(AkSoundEngine.Registers == 14 && AkSoundEngine.Registered.Count == 12,
                "destroyed slots are recreated once through actual pool factories");
            plugin.DestroyOwnedPools();
            UnityEngine.Object.FlushDestroy();
            Check(AkSoundEngine.Unregisters == 14 && AkSoundEngine.Registered.Count == 0,
                "actual plugin destroy statement retires all surviving pool registrations");
            Check(Array.TrueForAll(plugin.playerImpactEmitters, emitter => emitter == null)
                && Array.TrueForAll(plugin.kickableKickAudioEmitters, emitter => emitter == null),
                "plugin destruction destroys both owned pools");
            plugin.DestroyOwnedPools();
            UnityEngine.Object.FlushDestroy();
            Check(AkSoundEngine.Unregisters == 14 && AkSoundEngine.InvalidUnregisters == 0,
                "scene then plugin destruction never unregisters a destroyed slot twice");
            Check(AkSoundEngine.Posts == posts, "pool retirement never replays audio");
        }
        private static void FailedRegistration()
        {
            AkSoundEngine.Reset();
            AkSoundEngine.RefuseRegistration = true;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.PlayerImpactEnsureEmitter(0);
            Check(plugin.KickableKickAudioEmitter() == null && plugin.playerImpactEmitters[0] == null,
                "failed registrations remain outside both pools");
            UnityEngine.Object.FlushDestroy();
            Check(AkSoundEngine.Unregisters == 0 && AkSoundEngine.Registered.Count == 0,
                "registration refusal destroys objects without a spurious unregister");
        }
        private static void EngineShutdown()
        {
            AkSoundEngine.Reset();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.PlayerImpactNextEmitter(); plugin.KickableKickAudioEmitter();
            AkSoundEngine.Initialized = false;
            AkSoundEngine.Registered.Clear();
            plugin.DestroyOwnedPools();
            UnityEngine.Object.FlushDestroy();
            Check(Array.TrueForAll(plugin.playerImpactEmitters, emitter => emitter == null)
                && Array.TrueForAll(plugin.kickableKickAudioEmitters, emitter => emitter == null),
                "plugin destroys its objects after the audio engine has shut down");
            Check(AkSoundEngine.Unregisters == 0 && AkSoundEngine.InvalidUnregisters == 0,
                "destroy callbacks follow native IsInitialized shutdown behavior");
        }
        public static int Main()
        {
            SceneAndPluginLifetime(); FailedRegistration(); EngineShutdown();
            Console.WriteLine("OWNED_AUDIO_EMITTER checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
