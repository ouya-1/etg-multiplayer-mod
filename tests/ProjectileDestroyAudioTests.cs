using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using EtgMultiplayer;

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
            bool left = ReferenceEquals(first, null) || first.destroyed;
            bool right = ReferenceEquals(second, null) || second.destroyed;
            return left || right ? left == right : ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
    }
    public class MonoBehaviour : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        internal readonly List<Component> Components = new List<Component>();
        public readonly Transform transform = new Transform();
        public readonly string name;
        public bool activeInHierarchy = true;
        public GameObject(string value) { name = value; }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T AddComponent<T>() where T : Component
        {
            T value = (T)Activator.CreateInstance(typeof(T), true);
            value.gameObject = this;
            Components.Add(value);
            return value;
        }
        internal T GetComponent<T>() where T : Component
        {
            foreach (Component component in Components) if (component is T) return (T)component;
            return null;
        }
    }
}

public enum AKRESULT { AK_Fail, AK_Success }
public enum AkCallbackType { AK_EndOfEvent = 1 }
public class AkCallbackInfo { }
public static class AkCallbackManager
{
    public delegate void EventCallback(object cookie, AkCallbackType type, AkCallbackInfo info);
}
public static class AkSoundEngine
{
    internal sealed class Call
    {
        internal string name;
        internal GameObject emitter;
        internal Vector3 position;
        internal AkCallbackManager.EventCallback callback;
        internal object cookie;
    }
    internal static readonly List<Call> calls = new List<Call>();
    internal static readonly HashSet<GameObject> registered = new HashSet<GameObject>();
    internal static Action duringPost;
    internal static bool refuseRegistration, refusePosition, refusePost;
    internal static int unregisters, stops;
    public static bool IsInitialized() { return true; }
    public static AKRESULT RegisterGameObj(GameObject emitter)
    {
        if (refuseRegistration) return AKRESULT.AK_Fail;
        registered.Add(emitter);
        return AKRESULT.AK_Success;
    }
    public static AKRESULT UnregisterGameObj(GameObject emitter)
    {
        if (!registered.Remove(emitter)) throw new Exception("unregister without registration");
        unregisters++;
        return AKRESULT.AK_Success;
    }
    public static AKRESULT SetObjectPosition(GameObject emitter, float x, float y, float z,
        float forwardX, float forwardY, float forwardZ, float upX, float upY, float upZ)
    {
        if (refusePosition) return AKRESULT.AK_Fail;
        if (z != y) throw new Exception("wrong native audio depth projection");
        return AKRESULT.AK_Success;
    }
    public static uint PostEvent(string eventName, GameObject emitter)
    { return PostEvent(eventName, emitter, 0, null, null); }
    public static uint PostEvent(string eventName, GameObject emitter, uint flags,
        AkCallbackManager.EventCallback callback, object cookie)
    {
        calls.Add(new Call { name = eventName, emitter = emitter, position = emitter.transform.position,
            callback = callback, cookie = cookie });
        Action action = duringPost;
        duringPost = null;
        if (action != null) action();
        return refusePost ? 0u : (uint)calls.Count;
    }
    public static void StopAll(GameObject emitter) { stops++; }
    internal static void Reset()
    {
        UnityEngine.Object.FlushDestroy();
        calls.Clear(); registered.Clear(); duringPost = null;
        refuseRegistration = refusePosition = refusePost = false;
        unregisters = stops = 0;
    }
}
public static class GameManager { public static bool AUDIO_ENABLED = true; }
public static class SpawnManager
{
    public static bool Despawn(GameObject target, object pool)
    {
        Projectile projectile = target.GetComponent<Projectile>();
        projectile.Owner = null;
        target.SetActive(false);
        return true;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool hosting, sessionStarted = true;
        private bool IsClient { get { return !hosting; } }
        private uint sessionEpoch = 7;
        private Guid wireSessionId = new Guid("a6000000-0000-0000-0000-000000000066");
        private int hostFloorCounter = 2;
        private sealed class NetworkProjectile
        {
            public uint id;
            public Projectile projectile;
            public bool destroyAudioPosted;
        }
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        internal readonly List<byte[]> packets = new List<byte[]>();
        internal bool rejectSend;
        internal long Captured { get { return projectileDestroyAudioCaptured; } }
        internal long Played { get { return projectileDestroyAudioReplayed; } }
        internal long Failed { get { return projectileDestroyAudioReplayFailed; } }
        internal long SendFailed { get { return projectileDestroyAudioSendFailed; } }
        internal int ActiveEmitters { get { return projectileDestroyAudioEmitters.Count; } }

        internal EtgMultiplayerPlugin(bool host) { hosting = host; Instance = this; }
        internal Func<bool> FixtureWatch(Projectile projectile, uint id)
        {
            hostProjectileIds.Add(projectile, id);
            NetworkProjectile state = new NetworkProjectile { id = id, projectile = projectile };
            hostProjectiles.Add(id, state);
            projectile.OnDestruction = delegate { FixtureRemove(projectile); };
            return delegate { return state.destroyAudioPosted; };
        }
        internal void FixtureRemove(Projectile projectile)
        {
            uint id;
            if (!hostProjectileIds.TryGetValue(projectile, out id)) return;
            hostProjectileIds.Remove(projectile);
            hostProjectiles.Remove(id);
        }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (rejectSend) return false;
            packets.Add(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)hostFloorCounter,
                sessionEpoch, wireSessionId, 1));
            return true;
        }
        internal bool FixtureReceive(byte[] packet)
        {
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)
                || envelope.SessionEpoch != sessionEpoch || envelope.WireSessionId != wireSessionId
                || envelope.Scope != WireProtocol.ScopeFloor || envelope.Floor != hostFloorCounter) return false;
            byte[] inner = new byte[envelope.InnerLength];
            Buffer.BlockCopy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            if (!ProjectileDestroyAudioWire.Valid(inner, ProtocolRevision)) return false;
            HandleProjectileDestroyAudio(inner);
            return true;
        }
        internal void FixtureNextFloor()
        {
            ClearProjectileDestroyAudio();
            hostProjectiles.Clear(); hostProjectileIds.Clear();
            hostFloorCounter++;
        }
        internal void FixtureChangeEpoch() { sessionEpoch++; }
        internal void FixtureChangeSession() { wireSessionId = Guid.NewGuid(); }
        internal void FixtureInstall(Harmony harmony) { InstallProjectileDestroyAudioHooks(harmony); }
    }
}

public static class ProjectileDestroyAudioTests
{
    private static int checks, failures;
    private static void Require(bool value, string message)
    {
        checks++;
        if (!value) throw new Exception("ASSERT " + message);
    }
    private static void Test(string name, Action run)
    {
        AkSoundEngine.Reset(); GameManager.AUDIO_ENABLED = true;
        try { run(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
    }
    private static Projectile Parent(string name)
    {
        Projectile parent = new GameObject(name).AddComponent<Projectile>();
        parent.Owner = new object();
        parent.onDestroyEventName = "Play_BOSS_lichC_zap_01";
        parent.transform.position = new Vector3(11f, 23f, -2f);
        return parent;
    }
    private static byte[] Capture(EtgMultiplayerPlugin host, Projectile parent, uint id)
    {
        EtgMultiplayerPlugin.Instance = host;
        host.FixtureWatch(parent, id);
        parent.NativeDestroy();
        Require(host.packets.Count > 0, "real native post must produce wire fact");
        return host.packets[host.packets.Count - 1];
    }
    private static void Run()
    {
        new EtgMultiplayerPlugin(true).FixtureInstall(new Harmony("etgm.r10.projectile-destroy-audio.tests"));
        Test("real-post-after-despawn-reaches-observer-once", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var parent = Parent("astral");
            bool postSawRetiredOwner = false;
            AkSoundEngine.duringPost = delegate {
                postSawRetiredOwner = parent.Owner == null && !parent.gameObject.activeInHierarchy;
                Require(host.packets.Count == 0, "no fact before native PostEvent finishes");
            };
            byte[] packet = Capture(host, parent, 41);
            Require(postSawRetiredOwner && host.Captured == 1 && AkSoundEngine.calls.Count == 1,
                "native post stays exactly once after despawn");
            var observer = new EtgMultiplayerPlugin(false);
            Require(observer.FixtureReceive(packet) && observer.Played == 1 && AkSoundEngine.calls.Count == 2,
                "captured terminal reaches real receiver code");
            Require(AkSoundEngine.calls[1].name == "Play_BOSS_lichC_zap_01", "zap event identity");
            Require(!ReferenceEquals(AkSoundEngine.calls[1].emitter, parent.gameObject), "independent emitter");
            Require(AkSoundEngine.calls[1].position.x == 11f && AkSoundEngine.calls[1].position.y == 23f
                && AkSoundEngine.calls[1].position.z == -2f, "actual PostEvent position");
            Require(parent.nativeDestroyCalls == 1 && observer.FixtureReceive(packet)
                && observer.Played == 1 && AkSoundEngine.calls.Count == 2, "duplicate does not replay or redestroy");
        });
        Test("audio-disabled-and-empty-name-have-no-fact", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var first = Parent("disabled"); host.FixtureWatch(first, 1);
            GameManager.AUDIO_ENABLED = false; first.NativeDestroy();
            GameManager.AUDIO_ENABLED = true;
            var second = Parent("empty"); host.FixtureWatch(second, 2);
            second.onDestroyEventName = ""; second.NativeDestroy();
            Require(host.Captured == 0 && host.packets.Count == 0 && AkSoundEngine.calls.Count == 0,
                "original AUDIO_ENABLED and nonempty gates preserved");
        });
        Test("plain-removal-bit4-and-time-are-not-audio", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var parent = Parent("removed"); host.FixtureWatch(parent, 1);
            host.FixtureRemove(parent);
            Require(host.packets.Count == 0 && host.Captured == 0 && AkSoundEngine.calls.Count == 0,
                "remove-only has no audio producer");
            byte[] removal = new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, removal, 0, 4);
            removal[4] = 0x31; removal[6] = 1; removal[7] = 4;
            Require(!ProjectileDestroyAudioWire.Valid(removal, WireProtocol.Revision), "bit4 does not decode as audio");
        });
        Test("other-original-event-and-pop-remain-independent", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var parent = Parent("other"); host.FixtureWatch(parent, 1);
            parent.onDestroyEventName = "Play_WPN_wandbundle_shot_01"; parent.NativeDestroy();
            Require(AkSoundEngine.calls.Count == 1 && AkSoundEngine.calls[0].name == "Play_WPN_wandbundle_shot_01"
                && host.packets.Count == 0, "pop does not masquerade as zap");
        });
        Test("pool-reborrow-and-owner-retirement-keep-independent-facts", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var parent = Parent("pooled");
            byte[] first = Capture(host, parent, 31);
            parent.gameObject.SetActive(true); parent.Owner = new object();
            parent.transform.position = new Vector3(70f, 80f, 1f);
            byte[] second = Capture(host, parent, 32);
            parent.Owner = null; parent.transform.position = Vector3.zero;
            var observer = new EtgMultiplayerPlugin(false);
            Require(observer.FixtureReceive(second) && observer.FixtureReceive(first) && observer.Played == 2,
                "same-floor late original survives owner retirement and reversed arrival");
            Require(AkSoundEngine.calls[2].position.x == 70f && AkSoundEngine.calls[3].position.x == 11f,
                "reborrow cannot rewrite captured position");
            Require(!ReferenceEquals(AkSoundEngine.calls[2].emitter, AkSoundEngine.calls[3].emitter),
                "overlapping voices cannot move each other");
            observer.FixtureReceive(first); observer.FixtureReceive(second);
            Require(observer.Played == 2, "both old and new ids remain consumed");
        });
        Test("nested-destruction-keeps-method-local-identity", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var outer = Parent("outer"); var inner = Parent("inner");
            host.FixtureWatch(inner, 12); host.FixtureWatch(outer, 11);
            Action<Projectile> remove = outer.OnDestruction;
            outer.OnDestruction = delegate(Projectile current) { inner.NativeDestroy(); remove(current); };
            outer.NativeDestroy();
            Require(host.packets.Count == 2, "both real nested calls publish");
            Require(BitConverter.ToUInt32(host.packets[0], WireProtocol.EnvelopeSize + 8) == 12
                && BitConverter.ToUInt32(host.packets[1], WireProtocol.EnvelopeSize + 8) == 11,
                "local token is not overwritten by nested destruction");
        });
        Test("floor-session-epoch-changes-reject-old-facts", delegate {
            var host = new EtgMultiplayerPlugin(true); byte[] packet = Capture(host, Parent("old"), 9);
            var observer = new EtgMultiplayerPlugin(false); observer.FixtureNextFloor();
            Require(!observer.FixtureReceive(packet) && observer.Played == 0, "old floor rejected by envelope");
            observer = new EtgMultiplayerPlugin(false); observer.FixtureChangeEpoch();
            Require(!observer.FixtureReceive(packet), "old epoch rejected");
            observer = new EtgMultiplayerPlugin(false); observer.FixtureChangeSession();
            Require(!observer.FixtureReceive(packet), "old wire session rejected");
        });
        Test("floor-change-during-native-call-cannot-relabel-token", delegate {
            var host = new EtgMultiplayerPlugin(true); var parent = Parent("cross-floor");
            host.FixtureWatch(parent, 7);
            AkSoundEngine.duringPost = delegate { host.FixtureNextFloor(); };
            parent.NativeDestroy();
            Require(host.packets.Count == 0 && AkSoundEngine.calls.Count == 1, "old token does not acquire new floor");
        });
        Test("callback-releases-voice-and-floor-stops-unfinished-voices", delegate {
            var host = new EtgMultiplayerPlugin(true); byte[] packet = Capture(host, Parent("end"), 4);
            var observer = new EtgMultiplayerPlugin(false); observer.FixtureReceive(packet);
            var call = AkSoundEngine.calls[1];
            call.callback(call.cookie, AkCallbackType.AK_EndOfEvent, new AkCallbackInfo());
            Require(!call.emitter.destroyed && AkSoundEngine.unregisters == 0, "audio callback only records completion");
            typeof(ProjectileDestroyAudioEmitter).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(call.cookie, null);
            UnityEngine.Object.FlushDestroy();
            Require(call.emitter.destroyed && AkSoundEngine.unregisters == 1 && observer.ActiveEmitters == 0,
                "main-thread cleanup unregisters and removes the live reference once");
            observer.FixtureNextFloor(); UnityEngine.Object.FlushDestroy();
            Require(AkSoundEngine.unregisters == 1, "floor cleanup skips finished destroyed emitter");
        });
        Test("repeated-normal-voices-release-references-and-floor-clears-live-voices", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var observer = new EtgMultiplayerPlugin(false);
            for (uint id = 1; id <= 32; id++)
            {
                byte[] packet = Capture(host, Parent("repeat"), id);
                observer.FixtureReceive(packet);
                var call = AkSoundEngine.calls[AkSoundEngine.calls.Count - 1];
                Require(observer.ActiveEmitters == 1, "only unfinished voice stays active");
                call.callback(call.cookie, AkCallbackType.AK_EndOfEvent, new AkCallbackInfo());
                typeof(ProjectileDestroyAudioEmitter).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(call.cookie, null);
                UnityEngine.Object.FlushDestroy();
                Require(observer.ActiveEmitters == 0, "normal completion does not accumulate wrappers");
            }
            observer.FixtureReceive(Capture(host, Parent("unfinished-a"), 33));
            observer.FixtureReceive(Capture(host, Parent("unfinished-b"), 34));
            Require(observer.ActiveEmitters == 2, "unfinished voices remain independently tracked");
            observer.FixtureNextFloor();
            Require(observer.ActiveEmitters == 0 && AkSoundEngine.stops == 2, "clear detaches before Stop and Destroy");
            UnityEngine.Object.FlushDestroy();
            Require(observer.ActiveEmitters == 0 && AkSoundEngine.registered.Count == 0,
                "later OnDestroy callbacks do not invalidate clear or retain references");
        });
        Test("native-post-replay-errors-stay-consumed", delegate {
            var host = new EtgMultiplayerPlugin(true); byte[] packet = Capture(host, Parent("failed-play"), 5);
            var observer = new EtgMultiplayerPlugin(false); AkSoundEngine.refusePost = true;
            observer.FixtureReceive(packet); observer.FixtureReceive(packet);
            Require(observer.Played == 0 && observer.Failed == 1 && AkSoundEngine.calls.Count == 2,
                "failed post does not blindly retry on duplicate");
            UnityEngine.Object.FlushDestroy();
            Require(AkSoundEngine.registered.Count == 0 && observer.ActiveEmitters == 0, "failed voice is released");
        });
        Test("host-invalid-playing-id-has-no-fact-and-reborrow-can-post", delegate {
            var host = new EtgMultiplayerPlugin(true);
            var parent = Parent("host-post-zero");
            Func<bool> failedPosted = host.FixtureWatch(parent, 50);
            AkSoundEngine.refusePost = true;
            parent.NativeDestroy();
            Require(AkSoundEngine.calls.Count == 1 && parent.nativeDestroyCalls == 1,
                "failed native Post is entered once through real destruction");
            Require(host.packets.Count == 0 && host.Captured == 0 && host.SendFailed == 0,
                "failed host Post publishes zero packets and no capture");
            Require(!failedPosted(), "failed host Post leaves the one-shot flag unconsumed");
            AkSoundEngine.refusePost = false;
            parent.gameObject.SetActive(true);
            parent.Owner = new object();
            parent.transform.position = new Vector3(17f, 29f, -3f);
            Func<bool> nextPosted = host.FixtureWatch(parent, 51);
            parent.NativeDestroy();
            Require(host.packets.Count == 1 && host.Captured == 1 && nextPosted() && !failedPosted(),
                "same pooled source with a new id publishes one successful capture");
            byte[] packet = host.packets[0];
            Require(BitConverter.ToUInt32(packet, WireProtocol.EnvelopeSize + 8) == 51,
                "successful reborrow keeps the new id rather than the failed lifetime");
            var observer = new EtgMultiplayerPlugin(false);
            Require(observer.FixtureReceive(packet) && observer.Played == 1 && AkSoundEngine.calls.Count == 3,
                "only the successful source Post reaches observer playback");
            Require(observer.FixtureReceive(packet) && observer.Played == 1 && AkSoundEngine.calls.Count == 3,
                "successful reborrow duplicate remains consumed once");
        });
        Test("send-rejection-is-not-counted-as-observer-playback", delegate {
            var host = new EtgMultiplayerPlugin(true); host.rejectSend = true;
            var parent = Parent("send-reject"); host.FixtureWatch(parent, 6); parent.NativeDestroy();
            Require(host.Captured == 1 && host.SendFailed == 1 && host.packets.Count == 0,
                "capture and transport acceptance are separate");
        });
        Test("wire-boundary-rejects-malformed-event-id-and-position", delegate {
            byte[] valid = ProjectileDestroyAudioWire.Build(8, 1f, 2f, 3f, WireProtocol.Revision);
            Require(ProjectileDestroyAudioWire.Valid(valid, WireProtocol.Revision), "normal wire");
            for (int index = 4; index <= 8; index++)
            {
                byte[] altered = (byte[])valid.Clone(); altered[index] ^= 0xff;
                if (index == 8) Array.Clear(altered, 8, 4);
                Require(!ProjectileDestroyAudioWire.Valid(altered, WireProtocol.Revision), "malformed field " + index);
            }
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                Require(!ProjectileDestroyAudioWire.Valid(ProjectileDestroyAudioWire.Build(8, invalid, 2f, 3f,
                    WireProtocol.Revision), WireProtocol.Revision), "nonfinite position");
        });
    }
    private static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { Run(); }
        catch (Exception error) { Console.WriteLine("HARNESS_ERROR " + error); return 2; }
        Console.WriteLine("PROJECTILE_DESTROY_AUDIO checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
