// Teammate presentation evidence capture (#216 gun representation/visibility, #217 fire VFX,
// #220 fire audio, #236 remote body animation).
//
// This file is a RECORDER, not a checker.  It never decides pass/fail, never throws into the
// caller and never writes to the product's own state: every read is a reflection read of fields
// the product already maintains for its own rendering, and every entry point is wrapped in a
// try/catch whose failures are counted in the receipt.  A missing or renamed field therefore
// shows up as an absent value plus a counter, never as a failed run.
//
// Why reflection instead of direct product types: this file is compiled twice - into the native
// fixture assembly (tests/run_real_play_probe.ps1, with Unity/Assembly-CSharp references) and
// alone with csc for the pure offline self-check (tests/test_teammate_presentation_offline.ps1,
// no Unity at all).  Referring to UnityEngine/Assembly-CSharp types here would make the offline
// compile impossible.  The reflection surface is deliberately small and cached:
//
//   local player .... GameManager.Instance.PrimaryPlayer            (same reading the product's own
//                     WriteWeaponFooter uses, src/EtgMultiplayerWeapons.cs:190-191)
//   remote peers .... EtgMultiplayerPlugin.remotePlayers (key = slot, Peer class at
//                     src/EtgMultiplayerMod.cs:184-349)
//   remote body ..... EtgMultiplayerPlugin.ghostBodies (GhostBody cache,
//                     src/EtgMultiplayerPlayerPresentation.cs:277-330) and, for the raw sample,
//                     Peer.clipIndex / clipFrame / flipX (src/EtgMultiplayerMod.cs:261-263)
//   remote gun ...... EtgMultiplayerPlugin.remoteGunVisuals (RemoteGunVisual struct,
//                     src/EtgMultiplayerWeapons.cs:86-102) and the mirrored footer fields
//                     Peer.remoteGunId/remoteGunSprite/remoteGunAngle/remoteGunState/remotePhase
//                     (src/EtgMultiplayerMod.cs:301-327, decoded at src/EtgMultiplayerWeapons.cs:731-768)
//   gun sprite ...... tk2dBaseSprite backing field "collection" (NOT the Collection property: that
//                     getter runs ForceInvisibleSpriteUpdate), spriteId and spriteDefinitions[name]
//
// The VFX/audio streams are fed by the wiring's read-only Harmony hooks (see the report): the hook
// extracts only primitives (prefab/event name, position, emitter name) and calls NoteVfx / NoteVfxPool
// / NoteSound.  Nothing here patches, changes or re-sends anything.
//
// The enemy channel reads the product's own replica/authority cache, never a live scene scan:
//   enemy cache ..... EtgMultiplayerPlugin.enemyStates (Dictionary<int, EnemyState>,
//                     src/EtgMultiplayerMod.cs:875).  On the host an entry's actor is the native
//                     AIActor registered in OnEnemyEnabled (src/EtgMultiplayerMod.cs:2222-2241); on a
//                     client it is the frozen replica built in HandleEnemySpawn and named
//                     "EtgmEnemy_<id>" (src/EtgMultiplayerMod.cs:2335-2405, rename at :2360).  Boss
//                     replicas live in the same dictionary keyed by BossFrame.id
//                     (src/EtgMultiplayerBosses.cs:364-368); the per-tick driver is TickEnemyGhosts
//                     (src/EtgMultiplayerMod.cs:3755).
//   enemy events .... a VFX/audio owner tag whose name prefix is "EtgmEnemy_" is attributed to that
//                     replica key (the tag may be an ancestor chain such as
//                     "BulletManHand(Clone)<-EtgmEnemy_3"); the owner label itself is unchanged.
//
// Bounds (all enforced, all recorded in the receipt):
//   * sampling: one row per sampleIntervalSeconds, at most maxSamples rows and never past maxSeconds
//   * event rows: at most maxEventRowsPerChannel rows per channel; excess is counted, not stored
//   * enemy rows: at most maxEnemiesPerSample enemy rows per sample (default 64); excess is counted
//   * enemy events: at most maxEnemyEventRowsPerChannel enemy rows per channel
//   * enemy lifecycle: at most maxEnemyLifecycleRows appear/disappear entries
//   * name tables: at most maxPrefabNames distinct names per channel; excess is counted
//   * strings: at most maxStringLength characters before a "..." suffix
//   * bytes: writing stops adding rows once maxBytes - 32 KiB is reached; the tail is bounded
//
// Main-thread only (Unity): Tick is meant to be called from a per-frame Update/LateUpdate, the
// Note* methods from Harmony prefixes/postfixes on the same thread.  No locks are taken.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

public sealed class TeammatePresentationCaptureOptions
{
    // Free-form identity carried into the receipt; the ticket can tell two peers apart by role.
    public string mode = "floor-progression";
    public string role = "";
    public string note = "";

    // Sampling bounds.
    public int maxSeconds = 300;
    public float sampleIntervalSeconds = 1f;
    public int maxSamples = 3600;

    // Event-stream bounds (per channel: vfx, vfxPools, sound).
    public int maxEventRowsPerChannel = 64;
    public int maxPrefabNames = 48;
    public int maxStringLength = 96;
    public int maxBytes = 4000000;

    // A VFX/sound position within this distance of the last sampled teammate position is labelled
    // "remote-near".  It is an attribution HINT recorded next to the raw x/y, not a verdict.
    public float attributionRadius = 2f;

    // Enemy-channel bounds.  maxEnemiesPerSample caps the full reflection read and the rows stored
    // for one sample (the tracked count and the drop count are still recorded); the other four cap
    // the enemy event streams, the appear/disappear ledger, the enemy name tables and the
    // per-enemy event key table.
    public int maxEnemiesPerSample = 64;
    public int maxEnemyEventRowsPerChannel = 64;
    public int maxEnemyLifecycleRows = 256;
    public int maxEnemyNames = 48;
    public int maxEnemyAttributionKeys = 256;

    public TeammatePresentationCaptureOptions Clone()
    {
        TeammatePresentationCaptureOptions copy = new TeammatePresentationCaptureOptions();
        copy.mode = mode;
        copy.role = role;
        copy.note = note;
        copy.maxSeconds = maxSeconds;
        copy.sampleIntervalSeconds = sampleIntervalSeconds;
        copy.maxSamples = maxSamples;
        copy.maxEventRowsPerChannel = maxEventRowsPerChannel;
        copy.maxPrefabNames = maxPrefabNames;
        copy.maxStringLength = maxStringLength;
        copy.maxBytes = maxBytes;
        copy.attributionRadius = attributionRadius;
        copy.maxEnemiesPerSample = maxEnemiesPerSample;
        copy.maxEnemyEventRowsPerChannel = maxEnemyEventRowsPerChannel;
        copy.maxEnemyLifecycleRows = maxEnemyLifecycleRows;
        copy.maxEnemyNames = maxEnemyNames;
        copy.maxEnemyAttributionKeys = maxEnemyAttributionKeys;
        return copy;
    }

    internal void Clamp()
    {
        if (maxSeconds < 1) maxSeconds = 1;
        if (maxSeconds > 3600) maxSeconds = 3600;
        if (sampleIntervalSeconds < 0.1f) sampleIntervalSeconds = 0.1f;
        if (sampleIntervalSeconds > 60f) sampleIntervalSeconds = 60f;
        if (maxSamples < 1) maxSamples = 1;
        if (maxSamples > 20000) maxSamples = 20000;
        if (maxEventRowsPerChannel < 0) maxEventRowsPerChannel = 0;
        if (maxEventRowsPerChannel > 4096) maxEventRowsPerChannel = 4096;
        if (maxPrefabNames < 0) maxPrefabNames = 0;
        if (maxPrefabNames > 512) maxPrefabNames = 512;
        if (maxStringLength < 8) maxStringLength = 8;
        if (maxStringLength > 512) maxStringLength = 512;
        if (maxBytes < 65536) maxBytes = 65536;
        if (maxBytes > 67108864) maxBytes = 67108864;
        if (attributionRadius < 0f) attributionRadius = 0f;
        if (attributionRadius > 50f) attributionRadius = 50f;
        if (maxEnemiesPerSample < 0) maxEnemiesPerSample = 0;
        if (maxEnemiesPerSample > 1024) maxEnemiesPerSample = 1024;
        if (maxEnemyEventRowsPerChannel < 0) maxEnemyEventRowsPerChannel = 0;
        if (maxEnemyEventRowsPerChannel > 4096) maxEnemyEventRowsPerChannel = 4096;
        if (maxEnemyLifecycleRows < 0) maxEnemyLifecycleRows = 0;
        if (maxEnemyLifecycleRows > 4096) maxEnemyLifecycleRows = 4096;
        if (maxEnemyNames < 0) maxEnemyNames = 0;
        if (maxEnemyNames > 512) maxEnemyNames = 512;
        if (maxEnemyAttributionKeys < 0) maxEnemyAttributionKeys = 0;
        if (maxEnemyAttributionKeys > 4096) maxEnemyAttributionKeys = 4096;
    }
}

public sealed class TeammateCaptureWriteResult
{
    public bool success;
    public string path = "";
    public int bytes;
    public int samples;
    public int vfxRows;
    public int soundRows;
    public string error = "";
}

public sealed class TeammatePresentationCapture
{
    private const int ChannelVfx = 0;
    private const int ChannelPool = 1;
    private const int ChannelSound = 2;

    // GunStateFlags bits, exactly as the product writes/reads them
    // (src/EtgMultiplayerWeapons.cs:325-343): 1 firing, 2 reloading, 4 charging, 8 dodge rolling,
    // 16 no gun in hand, 32 gun left the hand.
    private const int StateFiring = 1;
    private const int StateReloading = 2;
    private const int StateCharging = 4;
    private const int StateDodgeRolling = 8;
    private const int StateNoGun = 16;
    private const int StateNotInHand = 32;

    // Weapon footer phase values (src/EtgMultiplayerWeapons.cs:56): 0 idle, 1 fire, 2 reload,
    // 3 charge, 4 throw prep, 5 thrown out, 6 transform.
    private const int PhaseFire = 1;
    private const int PhaseReload = 2;
    private const int PhaseCharge = 3;

    private const int TailReserveBytes = 32768;

    // The product's replica game-object prefix (src/EtgMultiplayerMod.cs:2360).  An owner tag that
    // contains it anywhere in its ancestor chain is attributed to that replica key.
    private const string EnemyNamePrefix = "EtgmEnemy_";

    private static readonly Dictionary<string, FieldInfo> FieldCache =
        new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
    private static readonly Dictionary<string, PropertyInfo> PropertyCache =
        new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Type> TypeCache =
        new Dictionary<string, Type>(StringComparer.Ordinal);
    private static readonly Dictionary<string, MethodInfo> MethodCache =
        new Dictionary<string, MethodInfo>(StringComparer.Ordinal);
    private static readonly HashSet<string> MissKeys = new HashSet<string>(StringComparer.Ordinal);

    private TeammatePresentationCaptureOptions options = new TeammatePresentationCaptureOptions();
    private object plugin;
    private bool started;
    private bool stopped;
    private bool autoStarted;
    private bool bounded;
    private DateTime startedUtc;
    private DateTime completedUtc;
    private float lastSeconds;
    // The caller's clock (Time.unscaledTime) is absolute; a receipt is about the capture window, so
    // everything published is relative to the first Tick/Note.  The absolute value is still used to
    // compute Peer.lastPacketTime staleness.
    private float clockStart;
    private bool clockStarted;
    private float nextSampleAt;
    private long ticks;
    private long ticksAfterStop;
    private long missedSampleSlots;
    private long exceptions;
    private long readFailures;
    private long reflectionMisses;
    private long truncatedStrings;
    private long invalidNumbers;

    private readonly List<SampleRow> samples = new List<SampleRow>();
    private readonly List<EventRow> vfxRows = new List<EventRow>();
    private readonly List<EventRow> vfxPoolRows = new List<EventRow>();
    private readonly List<EventRow> soundRows = new List<EventRow>();

    private readonly Dictionary<string, int> vfxByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> vfxRemoteByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> poolByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> poolRemoteByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> soundByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> soundRemoteByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> ownerCounts = new Dictionary<string, int>(StringComparer.Ordinal);

    private long vfxTotal;
    private long vfxRemote;
    private long vfxPoolTotal;
    private long vfxPoolRemote;
    private long soundTotal;
    private long soundRemote;
    private long vfxDropped;
    private long vfxPoolDropped;
    private long soundDropped;
    private long vfxNameOverflow;
    private long vfxPoolNameOverflow;
    private long soundNameOverflow;

    private readonly List<ActorPoint> lastRemotePoints = new List<ActorPoint>();
    private bool lastLocalKnown;
    private float lastLocalX;
    private float lastLocalY;
    private int samplesOmittedByBytes;
    private int eventRowsOmittedByBytes;
    private int countsOmittedByBytes;

    // ---------------------------------------------------------------- enemy channel
    // The tracked key set of the previous sample.  Two sets are swapped every sample so the diff
    // costs no allocation; enemyKeysKnown stays false until the first sample has been taken.
    private HashSet<int> lastEnemyKeys = new HashSet<int>();
    private HashSet<int> enemyScratchKeys = new HashSet<int>();
    private bool enemyKeysKnown;
    private readonly List<LifecycleRow> enemyLifecycle = new List<LifecycleRow>();
    private long enemySamples;
    private int enemyActorsPeak;
    private long enemyRowsDropped;
    private long enemiesAppeared;
    private long enemiesDisappeared;
    private long enemyLifecycleDropped;
    private long enemyVfxTotal;
    private long enemyVfxPoolTotal;
    private long enemySoundTotal;
    private long enemyVfxDropped;
    private long enemyVfxPoolDropped;
    private long enemySoundDropped;
    private long enemyVfxNameOverflow;
    private long enemyVfxPoolNameOverflow;
    private long enemySoundNameOverflow;
    private long enemyUnkeyedEvents;
    private long enemyAttributionKeysDropped;
    private int enemyRowsOmittedByBytes;
    private int enemyLifecycleOmittedByBytes;
    private readonly HashSet<int> enemyKeysSeen = new HashSet<int>();
    private readonly Dictionary<int, int> enemyVfxByKey = new Dictionary<int, int>();
    private readonly Dictionary<int, int> enemyVfxPoolByKey = new Dictionary<int, int>();
    private readonly Dictionary<int, int> enemySoundByKey = new Dictionary<int, int>();
    private readonly List<EventRow> enemyVfxRows = new List<EventRow>();
    private readonly List<EventRow> enemyVfxPoolRows = new List<EventRow>();
    private readonly List<EventRow> enemySoundRows = new List<EventRow>();
    private readonly Dictionary<string, int> enemyVfxByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> enemyVfxPoolByName = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> enemySoundByName = new Dictionary<string, int>(StringComparer.Ordinal);

    // ---------------------------------------------------------------- public API

    public bool Started { get { return started; } }
    public bool Bounded { get { return bounded; } }
    public long ExceptionCount { get { return exceptions; } }
    public long ReflectionMisses { get { return reflectionMisses; } }
    public int SampleCount { get { return samples.Count; } }
    public long VfxTotal { get { return vfxTotal; } }
    public long VfxRemote { get { return vfxRemote; } }
    public long SoundTotal { get { return soundTotal; } }
    public long SoundRemote { get { return soundRemote; } }

    // Wiring hint: a pool label is expensive to build (it walks VFXPool.effects).  The hook may
    // skip building it once this channel's row budget is full; the call is still counted.
    public bool WantsVfxPoolLabel { get { return vfxPoolRows.Count < options.maxEventRowsPerChannel; } }

    // Start may be called once per run.  pluginInstance may be null: the plugin is then resolved by
    // type from the loaded assemblies on the first Tick (EtgMultiplayer.EtgMultiplayerPlugin.Instance),
    // which keeps the wiring to a single per-frame call when the fixture has no direct handle.
    public void Start(TeammatePresentationCaptureOptions value)
    {
        Start(value, null);
    }

    public void Start(TeammatePresentationCaptureOptions value, object pluginInstance)
    {
        try
        {
            options = value != null ? value.Clone() : new TeammatePresentationCaptureOptions();
            options.Clamp();
            current = this;
            plugin = pluginInstance;
            started = true;
            stopped = false;
            bounded = false;
            startedUtc = DateTime.UtcNow;
            completedUtc = DateTime.MinValue;
            lastSeconds = 0f;
            clockStart = 0f;
            clockStarted = false;
            nextSampleAt = 0f;
            ticks = 0;
            ticksAfterStop = 0;
            missedSampleSlots = 0;
            exceptions = 0;
            readFailures = 0;
            reflectionMisses = 0;
            truncatedStrings = 0;
            invalidNumbers = 0;
            samples.Clear();
            vfxRows.Clear();
            vfxPoolRows.Clear();
            soundRows.Clear();
            vfxByName.Clear();
            vfxRemoteByName.Clear();
            poolByName.Clear();
            poolRemoteByName.Clear();
            soundByName.Clear();
            soundRemoteByName.Clear();
            ownerCounts.Clear();
            vfxTotal = 0;
            vfxRemote = 0;
            vfxPoolTotal = 0;
            vfxPoolRemote = 0;
            soundTotal = 0;
            soundRemote = 0;
            vfxDropped = 0;
            vfxPoolDropped = 0;
            soundDropped = 0;
            vfxNameOverflow = 0;
            vfxPoolNameOverflow = 0;
            soundNameOverflow = 0;
            lastRemotePoints.Clear();
            lastLocalKnown = false;
            lastLocalX = 0f;
            lastLocalY = 0f;
            samplesOmittedByBytes = 0;
            eventRowsOmittedByBytes = 0;
            countsOmittedByBytes = 0;
            lastEnemyKeys.Clear();
            enemyScratchKeys.Clear();
            enemyKeysKnown = false;
            enemyLifecycle.Clear();
            enemySamples = 0;
            enemyActorsPeak = 0;
            enemyRowsDropped = 0;
            enemiesAppeared = 0;
            enemiesDisappeared = 0;
            enemyLifecycleDropped = 0;
            enemyVfxTotal = 0;
            enemyVfxPoolTotal = 0;
            enemySoundTotal = 0;
            enemyVfxDropped = 0;
            enemyVfxPoolDropped = 0;
            enemySoundDropped = 0;
            enemyVfxNameOverflow = 0;
            enemyVfxPoolNameOverflow = 0;
            enemySoundNameOverflow = 0;
            enemyUnkeyedEvents = 0;
            enemyAttributionKeysDropped = 0;
            enemyRowsOmittedByBytes = 0;
            enemyLifecycleOmittedByBytes = 0;
            enemyKeysSeen.Clear();
            enemyVfxByKey.Clear();
            enemyVfxPoolByKey.Clear();
            enemySoundByKey.Clear();
            enemyVfxRows.Clear();
            enemyVfxPoolRows.Clear();
            enemySoundRows.Clear();
            enemyVfxByName.Clear();
            enemyVfxPoolByName.Clear();
            enemySoundByName.Clear();
        }
        catch (Exception)
        {
            exceptions++;
        }
    }

    public void Stop()
    {
        try { stopped = true; }
        catch (Exception) { exceptions++; }
    }

    // Called by a wiring hook's own catch block when reading the hook arguments failed.  It only
    // counts: the hook must never let its own failure reach the patched product method.
    public void NoteHookFailure()
    {
        try { exceptions++; }
        catch (Exception) { }
    }

    // Call once per frame on the Unity main thread, ideally from LateUpdate after the product's own
    // ghost/presentation tick.  seconds should be the same clock the product uses for
    // Peer.lastPacketTime, i.e. Time.unscaledTime (see src/EtgMultiplayerMod.cs:295).
    public void Tick(float seconds)
    {
        Tick(seconds, -1L);
    }

    public void Tick(float seconds, long frame)
    {
        try
        {
            current = this;
            if (stopped)
            {
                ticksAfterStop++;
                return;
            }
            if (!started)
            {
                autoStarted = true;
                Start(new TeammatePresentationCaptureOptions(), plugin);
            }
            if (float.IsNaN(seconds) || float.IsInfinity(seconds))
            {
                invalidNumbers++;
                return;
            }
            if (seconds < 0f) seconds = 0f;
            float relative = RelativeSeconds(seconds);
            ticks++;
            lastSeconds = seconds;
            if (samples.Count >= options.maxSamples)
            {
                bounded = true;
                return;
            }
            if (relative > options.maxSeconds + 0.001f)
            {
                bounded = true;
                return;
            }
            if (relative + 0.0005f < nextSampleAt) return;

            SampleRow row = BuildRow(relative, seconds, frame);
            samples.Add(row);
            RememberPositions(row);

            float interval = options.sampleIntervalSeconds;
            nextSampleAt += interval;
            int guard = 0;
            while (nextSampleAt <= relative + 0.0005f && guard < 100000)
            {
                nextSampleAt += interval;
                missedSampleSlots++;
                guard++;
            }
            // A pause longer than the guard must not leave nextSampleAt permanently in the past.
            if (guard >= 100000) nextSampleAt = relative + interval;
        }
        catch (Exception)
        {
            exceptions++;
        }
    }

    // ---------------------------------------------------------------- event streams (read-only hooks)

    public void NoteVfx(string prefabName, float x, float y)
    {
        NoteVfx(prefabName, x, y, lastSeconds, null);
    }

    public void NoteVfx(string prefabName, float x, float y, float seconds)
    {
        NoteVfx(prefabName, x, y, seconds, null);
    }

    // ownerTag: an optional classification computed by the wiring (for example the ancestor object
    // name of the spawned effect: "EtgmRemoteGun_2").  Empty/null means "classify here".
    public void NoteVfx(string prefabName, float x, float y, float seconds, string ownerTag)
    {
        try
        {
            if (!started) { autoStarted = true; Start(new TeammatePresentationCaptureOptions(), plugin); }
            if (stopped) return;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = lastSeconds;
            Record(ChannelVfx, prefabName, null, ownerTag, x, y, true, seconds);
        }
        catch (Exception) { exceptions++; }
    }

    public void NoteVfxPool(string poolLabel, float x, float y)
    {
        NoteVfxPool(poolLabel, x, y, lastSeconds, null);
    }

    public void NoteVfxPool(string poolLabel, float x, float y, float seconds)
    {
        NoteVfxPool(poolLabel, x, y, seconds, null);
    }

    public void NoteVfxPool(string poolLabel, float x, float y, float seconds, string ownerTag)
    {
        try
        {
            if (!started) { autoStarted = true; Start(new TeammatePresentationCaptureOptions(), plugin); }
            if (stopped) return;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = lastSeconds;
            Record(ChannelPool, poolLabel, null, ownerTag, x, y, true, seconds);
        }
        catch (Exception) { exceptions++; }
    }

    public void NoteSound(string eventName, string emitterName)
    {
        NoteSound(eventName, emitterName, 0f, 0f, lastSeconds, null);
    }

    public void NoteSound(string eventName, string emitterName, float x, float y)
    {
        NoteSound(eventName, emitterName, x, y, lastSeconds, null);
    }

    public void NoteSound(string eventName, string emitterName, float x, float y, float seconds)
    {
        NoteSound(eventName, emitterName, x, y, seconds, null);
    }

    public void NoteSound(string eventName, string emitterName, float x, float y, float seconds, string ownerTag)
    {
        try
        {
            if (!started) { autoStarted = true; Start(new TeammatePresentationCaptureOptions(), plugin); }
            if (stopped) return;
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = lastSeconds;
            Record(ChannelSound, eventName, emitterName, ownerTag, x, y, !(x == 0f && y == 0f), seconds);
        }
        catch (Exception) { exceptions++; }
    }

    // ---------------------------------------------------------------- receipt

    // Writes <directory>/teammate-presentation.json once.  Never throws: a failure is reported in the
    // returned result and counted.  Writing stops the capture (later Tick calls are counted, not
    // sampled) so the receipt and the in-memory state cannot disagree.
    public TeammateCaptureWriteResult WriteReceipt(string directory)
    {
        TeammateCaptureWriteResult result = new TeammateCaptureWriteResult();
        try
        {
            if (!started)
            {
                autoStarted = true;
                Start(new TeammatePresentationCaptureOptions(), plugin);
            }
            if (string.IsNullOrEmpty(directory))
            {
                result.error = "directory-empty";
                return result;
            }
            stopped = true;
            completedUtc = DateTime.UtcNow;
            Directory.CreateDirectory(directory);
            string body = BuildJson();
            string json = body;
            // bytesWritten describes the final document; a small fixed-point insert keeps the claim
            // true instead of reporting the pre-insert length.
            for (int pass = 0; pass < 4; pass++)
            {
                int bytes = new UTF8Encoding(false).GetByteCount(json);
                string candidate = "{" + "\"bytesWritten\":" + bytes.ToString(CultureInfo.InvariantCulture)
                    + "," + body.Substring(1);
                if (string.Equals(candidate, json, StringComparison.Ordinal)) break;
                json = candidate;
            }
            byte[] encoded = new UTF8Encoding(false).GetBytes(json);
            string path = Path.Combine(directory, "teammate-presentation.json");
            File.WriteAllBytes(path, encoded);
            result.success = true;
            result.path = path;
            result.bytes = encoded.Length;
        }
        catch (Exception e)
        {
            exceptions++;
            result.success = false;
            result.error = e.GetType().Name + ": " + e.Message;
        }
        result.samples = samples.Count;
        result.vfxRows = vfxRows.Count;
        result.soundRows = soundRows.Count;
        return result;
    }

    // ---------------------------------------------------------------- sampling

    private sealed class ActorPoint
    {
        public float x;
        public float y;
    }

    private sealed class SpriteInfo
    {
        public bool present;
        public int spriteId = -1;
        public string spriteName = "";
        public string collection = "";
        public bool visible;
        public bool flipX;
        public bool hasFlip;
    }

    private sealed class BodySample
    {
        public bool present;
        public string animator = "";
        public string clip = "";
        public int frame = -1;
        public bool flipX;
        public bool visible;
        public int spriteId = -1;
        public string spriteName = "";
        public int clipIndex = -1;
        public int clipFrame = -1;
        // Read for enemy bodies only (a replica's own tk2dSpriteAnimator stays disabled); the
        // teammate rows keep their old JSON shape, these two are written in the enemy body block.
        public bool enabled;
        public bool activeInHierarchy;
    }

    private sealed class GunSample
    {
        public bool present;
        public int gunId = -1;
        public int spriteId = -1;
        public string spriteName = "";
        public string collection = "";
        public float angle;
        public bool hasAngle;
        public int angleRaw = -1;
        public int stateFlags;
        public int phase = -1;
        public bool firing;
        public bool charging;
        public bool reloading;
        public float chargeProgress = -1f;
        public bool visible;
        public bool drawReady;
        public bool mirrored;
        public bool inHand;
    }

    private sealed class ActorSample
    {
        public string role = "";
        public int slot = -1;
        public int key = -1;
        public bool present;
        public int character = -1;
        public int floor = -1;
        public float x;
        public float y;
        public bool hasPos;
        public float staleSeconds = -1f;
        public float speed;
        public bool hasSpeed;
        public bool downed;
        public bool bodyHidden;
        public bool stealthed;
        public bool firing;
        public bool walking;
        public bool dodgeRolling;
        public BodySample body = new BodySample();
        public GunSample gun = new GunSample();
    }

    private sealed class EnemySample
    {
        public int key = -1;
        public int wireId = -1;
        public bool present;
        public string name = "";
        public string actorName = "";
        public string actorType = "";
        public string guid = "";
        public string displayName = "";
        public int floor = -1;
        public int roomX = -1;
        public int roomY = -1;
        public bool hasRoom;
        public float x;
        public float y;
        public bool hasPos;
        public bool activeInHierarchy;
        public float health = -1f;
        public float maxHealth = -1f;
        public bool boss;
        public bool dead;
        public bool vulnerable;
        public bool targetable;
        public bool gone;
        public bool hittable;
        public bool stateVisible;
        public bool inactive;
        public int phase = -1;
        public string behavior = "";
        public bool stunned;
        public float ageSeconds = -1f;
        public float lastPoseSeconds = -1f;
        public int poses = -1;
        public bool appearedNow;
        public readonly BodySample body = new BodySample();
    }

    private sealed class LifecycleRow
    {
        public int key = -1;
        public string name = "";
        public string kind = "";
        public int second;
        public float at;
    }

    private sealed class SampleRow
    {
        public int second;
        public float at;
        public long frame;
        public ActorSample local;
        public readonly List<ActorSample> remotes = new List<ActorSample>();
        public readonly List<EnemySample> enemies = new List<EnemySample>();
        public int enemiesTotal;
    }

    private sealed class EventRow
    {
        public int second;
        public float at;
        public string name = "";
        public string detail = "";
        public string owner = "";
        public float x;
        public float y;
        public bool hasPos;
        // Set only when the owner tag named an EtgmEnemy_<key> ancestor; the owner label itself is
        // untouched, so every pre-existing owner statistic keeps its old value.
        public bool hasEnemy;
        public int enemy = -1;
    }

    private float RelativeSeconds(float seconds)
    {
        if (!clockStarted)
        {
            clockStarted = true;
            clockStart = seconds;
            nextSampleAt = 0f;
        }
        return seconds - clockStart;
    }

    private SampleRow BuildRow(float at, float absoluteSeconds, long frame)
    {
        SampleRow row = new SampleRow();
        row.at = at;
        row.frame = frame;
        row.second = (int)Math.Floor(at + 0.0001f);
        object pluginNow = ResolvePlugin();
        row.local = BuildLocal(pluginNow, absoluteSeconds);
        IDictionary peers = AsDictionary(pluginNow, "remotePlayers");
        if (peers != null)
        {
            List<DictionaryEntry> entries = new List<DictionaryEntry>();
            foreach (DictionaryEntry entry in peers) entries.Add(entry);
            entries.Sort(CompareEntries);
            for (int i = 0; i < entries.Count; i++)
                row.remotes.Add(BuildRemote(pluginNow, entries[i], absoluteSeconds));
        }
        // Enemies are read from the product's own replica/authority cache (enemyStates), never by
        // scanning the scene.  Every tracked key participates in the appear/disappear diff; only
        // the first maxEnemiesPerSample entries get the full reflection read and a stored row, the
        // rest are counted (enemyRowsDropped) so one crowded floor cannot make a sample expensive.
        List<EnemySample> enemies = BuildEnemies(pluginNow, absoluteSeconds, options.maxEnemiesPerSample);
        row.enemiesTotal = enemies.Count;
        if (enemies.Count > enemyActorsPeak) enemyActorsPeak = enemies.Count;
        for (int i = 0; i < enemies.Count; i++)
        {
            if (i < options.maxEnemiesPerSample) row.enemies.Add(enemies[i]);
            else enemyRowsDropped++;
        }
        enemySamples += row.enemies.Count;
        TrackEnemyLifecycle(row, enemies);
        return row;
    }

    private static int CompareEntries(DictionaryEntry left, DictionaryEntry right)
    {
        int a;
        int b;
        TryIntStatic(left.Key, out a);
        TryIntStatic(right.Key, out b);
        return a.CompareTo(b);
    }

    private ActorSample BuildLocal(object pluginNow, float seconds)
    {
        ActorSample actor = new ActorSample();
        actor.role = "local";
        actor.slot = -1;
        actor.key = -1;
        object player = ReadMember(GameManagerInstance(), "PrimaryPlayer");
        actor.present = player != null;
        if (player == null) return actor;

        actor.character = IntValue(ReadMember(player, "characterIdentity"), -1);
        actor.floor = LocalFloor(pluginNow);
        actor.downed = BoolValue(ReadMember(pluginNow, "localDowned"), false);

        float x, y;
        object transform = ReadMember(player, "transform");
        if (TryVector(ReadMember(transform, "position"), out x, out y))
        {
            actor.x = x;
            actor.y = y;
            actor.hasPos = true;
        }
        float vx, vy;
        object body = ReadMember(player, "specRigidbody");
        if (TryVector(ReadMember(body, "Velocity"), out vx, out vy))
        {
            actor.speed = Length(vx, vy);
            actor.hasSpeed = true;
        }

        actor.dodgeRolling = BoolValue(ReadMember(player, "IsDodgeRolling"), false);

        object animator = ReadMember(player, "spriteAnimator");
        actor.body.present = animator != null;
        actor.body.animator = ObjectName(animator);
        object clip = ReadMember(animator, "CurrentClip");
        actor.body.clip = StringValue(ReadMember(clip, "name"));
        if (clip != null) actor.body.frame = IntValue(ReadMember(animator, "CurrentFrame"), -1);
        SpriteInfo bodySprite = DescribeSprite(ReadMember(player, "sprite"));
        ApplyBodySprite(actor.body, bodySprite);
        if (bodySprite.present) actor.body.present = true;

        object gun = ReadMember(player, "CurrentGun");
        DescribeLocalGun(actor.gun, gun, player);
        actor.firing = actor.gun.firing;
        actor.walking = actor.speed > 0.05f || ContainsWalk(actor.body.clip);
        return actor;
    }

    private ActorSample BuildRemote(object pluginNow, DictionaryEntry entry, float seconds)
    {
        ActorSample actor = new ActorSample();
        actor.role = "remote";
        int key;
        TryIntStatic(entry.Key, out key);
        actor.key = key;
        actor.slot = key;
        object peer = entry.Value;
        actor.present = peer != null;
        if (peer == null) return actor;

        actor.slot = IntValue(ReadMember(peer, "assignedSlot"), key);
        actor.character = IntValue(ReadMember(peer, "charIdentity"), -1);
        actor.floor = IntValue(ReadMember(peer, "floor"), -1);
        bool peerHasPos = BoolValue(ReadMember(peer, "hasPos"), false);
        bool positionRead = false;
        float x, y;
        if (TryVector(ReadMember(peer, "netPos"), out x, out y))
        {
            actor.x = x;
            actor.y = y;
            positionRead = true;
        }
        else if (TryVector(ReadMember(peer, "lastPos"), out x, out y))
        {
            actor.x = x;
            actor.y = y;
            positionRead = true;
        }
        // A position is only claimed when both the peer says it has one and the value could be
        // read; an unreadable vector must not be published as (0,0).
        actor.hasPos = peerHasPos && positionRead;
        float lastPacket;
        if (TryFloat(ReadMember(peer, "lastPacketTime"), out lastPacket))
            actor.staleSeconds = Math.Max(0f, seconds - lastPacket);
        float vx, vy;
        if (TryVector(ReadMember(peer, "velocity"), out vx, out vy))
        {
            actor.speed = Length(vx, vy);
            actor.hasSpeed = true;
        }

        actor.bodyHidden = BoolValue(ReadMember(peer, "remoteBodyHidden"), false);
        actor.stealthed = BoolValue(ReadMember(peer, "remoteStealthed"), false);
        actor.downed = RemoteDowned(pluginNow, actor.slot);
        actor.body.clipIndex = IntValue(ReadMember(peer, "clipIndex"), -1);
        actor.body.clipFrame = IntValue(ReadMember(peer, "clipFrame"), -1);
        actor.body.flipX = BoolValue(ReadMember(peer, "flipX"), false);

        object ghostBody = DictionaryValue(AsDictionary(pluginNow, "ghostBodies"), key);
        if (ghostBody != null)
        {
            object animator = ReadMember(ghostBody, "animator");
            actor.body.present = animator != null;
            actor.body.animator = ObjectName(animator);
            object clip = ReadMember(animator, "CurrentClip");
            actor.body.clip = StringValue(ReadMember(clip, "name"));
            if (clip != null) actor.body.frame = IntValue(ReadMember(animator, "CurrentFrame"), -1);
            SpriteInfo bodySprite = DescribeSprite(ReadMember(ghostBody, "sprite"));
            ApplyBodySprite(actor.body, bodySprite);
            if (bodySprite.present) actor.body.present = true;
        }

        GunSample gun = actor.gun;
        gun.gunId = IntValue(ReadMember(peer, "remoteGunId"), -1);
        if (gun.gunId > 65534) gun.gunId = -1;             // NoRemoteGun = 0xffff
        gun.spriteId = IntValue(ReadMember(peer, "remoteGunSprite"), -1);
        gun.angleRaw = IntValue(ReadMember(peer, "remoteGunAngle"), -1);
        gun.stateFlags = IntValue(ReadMember(peer, "remoteGunState"), 0);
        gun.phase = IntValue(ReadMember(peer, "remotePhase"), -1);
        if (gun.angleRaw >= 0)
        {
            gun.angle = gun.angleRaw * 360f / 65535f;
            gun.hasAngle = true;
        }
        gun.present = gun.gunId >= 0 && (gun.stateFlags & StateNoGun) == 0;

        object visual = DictionaryValue(AsDictionary(pluginNow, "remoteGunVisuals"), actor.slot);
        if (visual != null)
        {
            object go = ReadMember(visual, "go");
            object sprite = ReadMember(visual, "sprite");
            gun.drawReady = BoolValue(ReadMember(visual, "drawReady"), false);
            gun.mirrored = BoolValue(ReadMember(visual, "mirrored"), false);
            gun.gunId = IntValue(ReadMember(visual, "gunId"), gun.gunId);
            gun.spriteId = IntValue(ReadMember(visual, "spriteId"), gun.spriteId);
            int visualAngle = IntValue(ReadMember(visual, "aimAngle"), -1);
            if (visualAngle >= 0)
            {
                gun.angle = visualAngle * 360f / 65535f;
                gun.hasAngle = true;
            }
            int visualState = IntValue(ReadMember(visual, "stateFlags"), -1);
            if (visualState >= 0) gun.stateFlags = visualState;
            if (go != null && sprite != null) gun.present = true;
            SpriteInfo gunSprite = DescribeSprite(sprite);
            if (gunSprite.present)
            {
                gun.visible = gunSprite.visible;
                gun.spriteId = gunSprite.spriteId;
                gun.spriteName = gunSprite.spriteName;
                gun.collection = gunSprite.collection;
            }
        }
        // Derive the booleans from the *final* state flags (the drawn visual may carry a newer
        // footer copy than the peer record read above).
        gun.firing = (gun.stateFlags & StateFiring) != 0 || gun.phase == PhaseFire;
        gun.reloading = (gun.stateFlags & StateReloading) != 0 || gun.phase == PhaseReload;
        gun.charging = (gun.stateFlags & StateCharging) != 0 || gun.phase == PhaseCharge;
        gun.inHand = gun.present && (gun.stateFlags & StateNotInHand) == 0;
        actor.dodgeRolling = (gun.stateFlags & StateDodgeRolling) != 0;
        actor.firing = gun.firing;
        if (gun.spriteName.Length == 0 && gun.gunId >= 0)
        {
            // The receiver draws the sprite id the shooter reported (Peer.remoteGunSprite), so the
            // name is resolved from the resource's atlas with *that* id, not the resource default.
            SpriteInfo resource = DescribeGunResource(pluginNow, gun.gunId, gun.spriteId);
            if (resource.present)
            {
                gun.spriteName = resource.spriteName;
                gun.collection = resource.collection;
                gun.spriteId = resource.spriteId;
            }
        }
        actor.walking = actor.speed > 0.05f || ContainsWalk(actor.body.clip);
        return actor;
    }

    // ---------------------------------------------------------------- enemy sampling

    // Host: an EnemyState per native enemy registered in OnEnemyEnabled.  Client: one per
    // "EtgmEnemy_<id>" replica built in HandleEnemySpawn.  Bosses share the same dictionary, keyed
    // by BossFrame.id.  Returns entries sorted by key so a receipt is byte-stable across runs.
    // maxDetailed caps the expensive per-actor reads; beyond it only the key is kept (for the
    // lifecycle difference and the peak counter).
    private List<EnemySample> BuildEnemies(object pluginNow, float seconds, int maxDetailed)
    {
        List<EnemySample> result = new List<EnemySample>();
        IDictionary states = AsDictionary(pluginNow, "enemyStates");
        if (states == null) return result;
        List<DictionaryEntry> entries = new List<DictionaryEntry>();
        foreach (DictionaryEntry entry in states) entries.Add(entry);
        entries.Sort(CompareEntries);
        for (int i = 0; i < entries.Count; i++)
        {
            EnemySample sample = new EnemySample();
            TryIntStatic(entries[i].Key, out sample.key);
            sample.name = EnemyNamePrefix + sample.key.ToString(CultureInfo.InvariantCulture);
            if (i < maxDetailed) BuildEnemy(sample, entries[i].Value, seconds);
            result.Add(sample);
        }
        return result;
    }

    private void BuildEnemy(EnemySample enemy, object state, float seconds)
    {
        enemy.wireId = IntValue(ReadMember(state, "wireId"), -1);
        enemy.floor = IntValue(ReadMember(state, "floor"), -1);
        enemy.guid = StringValue(ReadMember(state, "guid"));
        enemy.hittable = BoolValue(ReadMember(state, "hittable"), true);
        enemy.stateVisible = BoolValue(ReadMember(state, "visible"), true);
        enemy.gone = BoolValue(ReadMember(state, "gone"), false);
        enemy.inactive = BoolValue(ReadMember(state, "inactive"), false);
        enemy.body.clipIndex = IntValue(ReadMember(state, "clipIndex"), -1);
        enemy.body.clipFrame = IntValue(ReadMember(state, "frameIndex"), -1);
        enemy.body.flipX = BoolValue(ReadMember(state, "flip"), false);
        enemy.poses = IntValue(ReadMember(state, "poses"), -1);
        float createdAt;
        if (TryFloat(ReadMember(state, "createdAt"), out createdAt))
            enemy.ageSeconds = Math.Max(0f, seconds - createdAt);
        float lastPose;
        if (TryFloat(ReadMember(state, "lastPoseAt"), out lastPose))
            enemy.lastPoseSeconds = lastPose > 0f ? Math.Max(0f, seconds - lastPose) : -1f;

        object actor = ReadMember(state, "actor");
        enemy.present = actor != null;
        enemy.name = EnemyNamePrefix + enemy.key.ToString(CultureInfo.InvariantCulture);
        enemy.actorType = TypeName(actor);
        if (!enemy.present) return;

        object gameObject = ReadMember(actor, "gameObject");
        // name stays the product's EtgmEnemy_<key> identity; actorName records what the object is
        // really called (a host-side native actor has no EtgmEnemy_ prefix).
        enemy.actorName = StringValue(ReadMember(gameObject, "name"));
        enemy.activeInHierarchy = BoolValue(ReadMember(gameObject, "activeInHierarchy"), true);
        if (enemy.guid.Length == 0) enemy.guid = StringValue(ReadMember(actor, "EnemyGuid"));
        enemy.displayName = StringValue(ReadMember(actor, "OverrideDisplayName"));

        float x, y;
        if (TryVector(ReadMember(ReadMember(actor, "transform"), "position"), out x, out y))
        {
            enemy.x = x;
            enemy.y = y;
            enemy.hasPos = true;
        }
        // RoomHandler.area.basePosition is an IntVector2 (x/y ints).  A client replica has no
        // native ParentRoom registration, so hasRoom=false there rather than a made-up (0,0).
        object basePosition = ReadMember(ReadMember(ReadMember(actor, "ParentRoom"), "area"), "basePosition");
        int roomX, roomY;
        if (TryIntStatic(ReadMember(basePosition, "x"), out roomX)
            && TryIntStatic(ReadMember(basePosition, "y"), out roomY))
        {
            enemy.roomX = roomX;
            enemy.roomY = roomY;
            enemy.hasRoom = true;
        }

        object animator = ReadMember(actor, "spriteAnimator");
        enemy.body.present = animator != null;
        enemy.body.animator = ObjectName(animator);
        object clip = ReadMember(animator, "CurrentClip");
        enemy.body.clip = StringValue(ReadMember(clip, "name"));
        if (clip != null) enemy.body.frame = IntValue(ReadMember(animator, "CurrentFrame"), -1);
        enemy.body.enabled = BoolValue(ReadMember(animator, "enabled"), false);
        enemy.body.activeInHierarchy =
            BoolValue(ReadMember(ReadMember(animator, "gameObject"), "activeInHierarchy"), false);
        SpriteInfo bodySprite = DescribeSprite(ReadMember(actor, "sprite"));
        ApplyBodySprite(enemy.body, bodySprite);
        if (bodySprite.present) enemy.body.present = true;

        object health = ReadMember(actor, "healthHaver");
        if (health != null)
        {
            float current;
            if (TryFloat(ReadMember(health, "currentHealth"), out current)
                || TryFloat(ReadMethod(health, "GetCurrentHealth"), out current)) enemy.health = current;
            float maximum;
            if (TryFloat(ReadMember(health, "maximumHealth"), out maximum)
                || TryFloat(ReadMethod(health, "GetMaxHealth"), out maximum)) enemy.maxHealth = maximum;
            enemy.boss = BoolValue(ReadMember(health, "IsBoss"), false);
            enemy.dead = BoolValue(ReadMember(health, "IsDead"), false);
            enemy.vulnerable = BoolValue(ReadMember(health, "IsVulnerable"), false);
        }
        if (BoolValue(ReadMember(actor, "IsGone"), false)) enemy.gone = true;
        // targetable is a derived HINT for the enemy channel (HealthHaver.IsVulnerable && !IsDead &&
        // !GameActor.IsGone && EnemyState.hittable); the raw booleans are kept next to it.
        enemy.targetable = enemy.vulnerable && !enemy.dead && !enemy.gone && enemy.hittable;

        enemy.phase = IntValue(ReadMember(actor, "CurrentPhase"), -1);
        object speculator = ReadMember(actor, "behaviorSpeculator");
        enemy.stunned = BoolValue(ReadMember(speculator, "IsStunned"), false);
        object group = ReadMember(speculator, "AttackBehaviorGroup");
        object currentBehavior = ReadMember(group, "CurrentBehavior");
        enemy.behavior = TypeName(currentBehavior);
    }

    private void TrackEnemyLifecycle(SampleRow row, List<EnemySample> enemies)
    {
        HashSet<int> current = enemyScratchKeys;
        current.Clear();
        for (int i = 0; i < enemies.Count; i++) current.Add(enemies[i].key);
        if (enemyKeysKnown)
        {
            foreach (int key in lastEnemyKeys)
            {
                if (current.Contains(key)) continue;
                enemiesDisappeared++;
                AddEnemyLifecycle(key, "disappear", row.at, row.second);
            }
        }
        for (int i = 0; i < enemies.Count; i++)
        {
            int key = enemies[i].key;
            if (!enemyKeysKnown || !lastEnemyKeys.Contains(key))
            {
                enemies[i].appearedNow = true;
                enemiesAppeared++;
                AddEnemyLifecycle(key, "appear", row.at, row.second);
            }
        }
        HashSet<int> previous = lastEnemyKeys;
        lastEnemyKeys = current;
        enemyScratchKeys = previous;
        enemyKeysKnown = true;
    }

    private void AddEnemyLifecycle(int key, string kind, float at, int second)
    {
        if (enemyLifecycle.Count >= options.maxEnemyLifecycleRows)
        {
            enemyLifecycleDropped++;
            return;
        }
        LifecycleRow entry = new LifecycleRow();
        entry.key = key;
        entry.name = EnemyNamePrefix + key.ToString(CultureInfo.InvariantCulture);
        entry.kind = kind;
        entry.at = at;
        entry.second = second;
        enemyLifecycle.Add(entry);
    }

    private void DescribeLocalGun(GunSample gun, object nativeGun, object player)
    {
        gun.present = nativeGun != null;
        if (!gun.present) return;
        gun.inHand = GunInHand(nativeGun, player);
        gun.gunId = IntValue(ReadMember(nativeGun, "PickupObjectId"), -1);
        float angle;
        if (TryFloat(ReadMember(nativeGun, "CurrentAngle"), out angle))
        {
            gun.angle = angle;
            gun.hasAngle = true;
        }
        gun.firing = BoolValue(ReadMember(nativeGun, "IsFiring"), false);
        gun.reloading = BoolValue(ReadMember(nativeGun, "IsReloading"), false);
        gun.charging = BoolValue(ReadMember(nativeGun, "IsCharging"), false);
        gun.chargeProgress = LocalChargeProgress(nativeGun);
        SpriteInfo sprite = DescribeSprite(ReadMember(nativeGun, "sprite"));
        if (sprite.present)
        {
            gun.spriteId = sprite.spriteId;
            gun.spriteName = sprite.spriteName;
            gun.collection = sprite.collection;
            gun.visible = sprite.visible;
        }
    }

    // Same reading as the product's GunInHand (src/EtgMultiplayerWeapons.cs:352-367): walk the
    // transform parent chain.  Gun.IsInWorld stays true after a thrown gun comes back, so it is not
    // used; the parent the game moves is the only in-hand evidence.
    private bool GunInHand(object nativeGun, object player)
    {
        object gunTransform = ReadMember(nativeGun, "transform");
        object playerTransform = ReadMember(player, "transform");
        if (gunTransform == null || playerTransform == null) return false;
        object cursor = ReadMember(gunTransform, "parent");
        for (int depth = 0; cursor != null && depth < 8; depth++)
        {
            if (object.ReferenceEquals(cursor, playerTransform)) return true;
            cursor = ReadMember(cursor, "parent");
        }
        return false;
    }

    // Charge progress is not on the wire (the footer has no charge amount; only PhaseCharge and the
    // charging bit travel - src/EtgMultiplayerWeapons.cs:171-258,731-768).  It is therefore readable
    // for the LOCAL gun only, from Gun.m_moduleData[DefaultModule].chargeTime / LongestChargeTime
    // (decompiled/Gun.cs:535, ProjectileModule.cs:180-190, ModuleShootData.cs:13).  -1 = unreadable.
    private float LocalChargeProgress(object nativeGun)
    {
        IDictionary moduleData = AsDictionary(nativeGun, "m_moduleData");
        object module = ReadMember(nativeGun, "DefaultModule");
        if (moduleData == null || module == null) return -1f;
        object shootData = null;
        try { shootData = moduleData.Contains(module) ? moduleData[module] : null; }
        catch (Exception) { readFailures++; return -1f; }
        float chargeTime;
        if (!TryFloat(ReadMember(shootData, "chargeTime"), out chargeTime)) return -1f;
        float longest;
        if (!TryFloat(ReadMember(module, "LongestChargeTime"), out longest) || longest <= 0f) return -1f;
        return Math.Max(0f, Math.Min(1f, chargeTime / longest));
    }

    private SpriteInfo DescribeSprite(object sprite)
    {
        SpriteInfo info = new SpriteInfo();
        if (sprite == null) return info;
        info.present = true;
        // _spriteId is the backing field: the public spriteId getter runs
        // ForceInvisibleSpriteUpdate on the cached animator (decompiled/tk2dBaseSprite.cs:327-335),
        // and a read-only capture must not trigger that update.
        info.spriteId = IntValue(ReadMember(sprite, "_spriteId"), int.MinValue);
        if (info.spriteId == int.MinValue)
            info.spriteId = IntValue(ReadMember(sprite, "spriteId"), -1);
        bool flip;
        if (TryBool(ReadMember(sprite, "FlipX"), out flip))
        {
            info.flipX = flip;
            info.hasFlip = true;
        }
        object renderer = ReadMember(sprite, "renderer");
        info.visible = BoolValue(ReadMember(renderer, "enabled"), false);
        // The backing field, not the Collection property: that getter calls
        // ForceInvisibleSpriteUpdate on the cached animator (decompiled/tk2dBaseSprite.cs:152-167).
        object collection = ReadMember(sprite, "collection");
        if (collection == null) collection = ReadMember(sprite, "collectionInst");
        info.collection = StringValue(ReadMember(collection, "spriteCollectionName"));
        info.spriteName = SpriteDefinitionName(collection, info.spriteId);
        return info;
    }

    private SpriteInfo DescribeGunResource(object pluginNow, int gunId, int preferredSpriteId)
    {
        SpriteInfo info = new SpriteInfo();
        IDictionary resources = AsDictionary(pluginNow, "gunVisualResources");
        if (resources == null) return info;
        foreach (DictionaryEntry entry in resources)
        {
            int id = IntValue(entry.Key, -1);
            if (id != gunId) continue;
            object resource = entry.Value;
            info.present = true;
            int defaultSpriteId = IntValue(ReadMember(resource, "spriteId"), -1);
            info.spriteId = preferredSpriteId >= 0 ? preferredSpriteId : defaultSpriteId;
            object collection = ReadMember(resource, "collection");
            info.collection = StringValue(ReadMember(collection, "spriteCollectionName"));
            info.spriteName = SpriteDefinitionName(collection, info.spriteId);
            return info;
        }
        return info;
    }

    private static string SpriteDefinitionName(object collection, int spriteId)
    {
        if (collection == null || spriteId < 0) return "";
        Array definitions = ReadMemberStatic(collection, "spriteDefinitions") as Array;
        if (definitions == null || spriteId >= definitions.Length) return "";
        object definition = definitions.GetValue(spriteId);
        return StringValue(ReadMemberStatic(definition, "name"));
    }

    private static void ApplyBodySprite(BodySample body, SpriteInfo sprite)
    {
        if (!sprite.present) return;
        body.visible = sprite.visible;
        body.spriteId = sprite.spriteId;
        body.spriteName = sprite.spriteName;
        if (sprite.hasFlip) body.flipX = sprite.flipX;
    }

    private int LocalFloor(object pluginNow)
    {
        bool client = BoolValue(ReadMember(pluginNow, "IsClient"), false);
        return IntValue(ReadMember(pluginNow, client ? "myFloor" : "hostFloorCounter"), -1);
    }

    private bool RemoteDowned(object pluginNow, int slot)
    {
        object life = DictionaryValue(AsDictionary(pluginNow, "coopLives"), slot);
        return BoolValue(ReadMember(life, "downed"), false);
    }

    private void RememberPositions(SampleRow row)
    {
        lastRemotePoints.Clear();
        for (int i = 0; i < row.remotes.Count; i++)
        {
            ActorSample remote = row.remotes[i];
            if (!remote.hasPos) continue;
            ActorPoint point = new ActorPoint();
            point.x = remote.x;
            point.y = remote.y;
            lastRemotePoints.Add(point);
        }
        lastLocalKnown = row.local != null && row.local.hasPos;
        if (lastLocalKnown)
        {
            lastLocalX = row.local.x;
            lastLocalY = row.local.y;
        }
    }

    private string Classify(float x, float y, string detail)
    {
        string name = detail ?? "";
        if (name.StartsWith("EtgmGhost_slot", StringComparison.Ordinal)
            || name.StartsWith("EtgmRemoteGun_", StringComparison.Ordinal)) return "remote";
        if (name.StartsWith("local:", StringComparison.Ordinal)) return "local";
        float radius = options.attributionRadius;
        float limit = radius * radius;
        float bestRemote = float.MaxValue;
        for (int i = 0; i < lastRemotePoints.Count; i++)
        {
            float dx = lastRemotePoints[i].x - x;
            float dy = lastRemotePoints[i].y - y;
            float distance = dx * dx + dy * dy;
            if (distance < bestRemote) bestRemote = distance;
        }
        float bestLocal = float.MaxValue;
        if (lastLocalKnown)
        {
            float dx = lastLocalX - x;
            float dy = lastLocalY - y;
            bestLocal = dx * dx + dy * dy;
        }
        // Nearest wins: co-op players often stand inside the same radius, and a local muzzle flash
        // must not be labelled "remote-near" only because a teammate is nearby.
        if (bestRemote <= limit && bestRemote < bestLocal) return "remote-near";
        if (bestLocal <= limit) return "local-near";
        if (bestRemote <= limit) return "remote-near";
        return "other";
    }

    private void Record(int channel, string name, string detail, string ownerTag, float x, float y,
        bool hasPos, float seconds)
    {
        if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = lastSeconds;
        // ownerTag is an ancestry hint (an object name such as "EtgmRemoteGun_2"), not a final
        // label: it goes through the same prefix/distance rule so both paths use one vocabulary.
        string hint = string.IsNullOrEmpty(ownerTag) ? detail : ownerTag;
        string owner = Classify(x, y, hint);
        bool remote = owner == "remote" || owner == "remote-near";
        Count(ownerCounts, owner);
        // Independent of the owner label above: an ancestor named EtgmEnemy_<key> in the same tag
        // also counts the event against that enemy replica.  The owner statistics do not change.
        bool hasEnemy;
        int enemyKey = EnemyKeyFromTag(hint, out hasEnemy);
        if (channel == ChannelVfx)
        {
            vfxTotal++;
            if (remote) vfxRemote++;
            AddName(vfxByName, vfxRemoteByName, name, remote, ref vfxNameOverflow);
            AddRow(vfxRows, name, detail, owner, x, y, hasPos, seconds, enemyKey, hasEnemy, ref vfxDropped);
        }
        else if (channel == ChannelPool)
        {
            vfxPoolTotal++;
            if (remote) vfxPoolRemote++;
            AddName(poolByName, poolRemoteByName, name, remote, ref vfxPoolNameOverflow);
            AddRow(vfxPoolRows, name, detail, owner, x, y, hasPos, seconds, enemyKey, hasEnemy, ref vfxPoolDropped);
        }
        else
        {
            soundTotal++;
            if (remote) soundRemote++;
            AddName(soundByName, soundRemoteByName, name, remote, ref soundNameOverflow);
            AddRow(soundRows, name, detail, owner, x, y, hasPos, seconds, enemyKey, hasEnemy, ref soundDropped);
        }
        if (hasEnemy) RecordEnemyEvent(channel, name, detail, x, y, hasPos, seconds, enemyKey);
    }

    private void AddName(Dictionary<string, int> all, Dictionary<string, int> remote, string name,
        bool isRemote, ref long overflow)
    {
        string key = string.IsNullOrEmpty(name) ? "<none>" : name;
        int count;
        if (all.TryGetValue(key, out count))
        {
            all[key] = count + 1;
            if (isRemote)
            {
                int remoteCount;
                remote.TryGetValue(key, out remoteCount);
                remote[key] = remoteCount + 1;
            }
            return;
        }
        if (all.Count >= options.maxPrefabNames)
        {
            overflow++;
            return;
        }
        all[key] = 1;
        if (isRemote) remote[key] = 1;
    }

    private void AddRow(List<EventRow> rows, string name, string detail, string owner, float x, float y,
        bool hasPos, float seconds, int enemyKey, bool hasEnemy, ref long dropped)
    {
        if (rows.Count >= options.maxEventRowsPerChannel)
        {
            dropped++;
            return;
        }
        EventRow row = new EventRow();
        float at = RelativeSeconds(seconds);
        row.second = (int)Math.Floor(at + 0.0001f);
        row.at = at;
        row.name = Bound(name);
        row.detail = Bound(detail);
        row.owner = Bound(owner);
        row.x = x;
        row.y = y;
        row.hasPos = hasPos;
        row.hasEnemy = hasEnemy;
        row.enemy = enemyKey;
        rows.Add(row);
    }

    // "EtgmEnemy_" may appear as the whole tag or anywhere in an ancestor chain such as
    // "BulletManHand(Clone)<-EtgmEnemy_3".  The digits after the prefix are the replica key; a tag
    // with the prefix but no digits is still an enemy event (key -1) and is counted separately.
    private static int EnemyKeyFromTag(string tag, out bool hasEnemy)
    {
        hasEnemy = false;
        if (string.IsNullOrEmpty(tag)) return -1;
        int at = tag.IndexOf(EnemyNamePrefix, StringComparison.Ordinal);
        if (at < 0) return -1;
        hasEnemy = true;
        int cursor = at + EnemyNamePrefix.Length;
        long value = 0L;
        bool any = false;
        while (cursor < tag.Length && tag[cursor] >= '0' && tag[cursor] <= '9' && value < 1000000L)
        {
            value = value * 10L + (long)(tag[cursor] - '0');
            cursor++;
            any = true;
        }
        if (!any || value > int.MaxValue) return -1;
        return (int)value;
    }

    private void RecordEnemyEvent(int channel, string name, string detail, float x, float y,
        bool hasPos, float seconds, int enemyKey)
    {
        if (enemyKey < 0) enemyUnkeyedEvents++;
        if (channel == ChannelVfx)
        {
            enemyVfxTotal++;
            AddEnemyName(enemyVfxByName, name, ref enemyVfxNameOverflow);
            AddEnemyRow(enemyVfxRows, name, detail, x, y, hasPos, seconds, enemyKey, ref enemyVfxDropped);
        }
        else if (channel == ChannelPool)
        {
            enemyVfxPoolTotal++;
            AddEnemyName(enemyVfxPoolByName, name, ref enemyVfxPoolNameOverflow);
            AddEnemyRow(enemyVfxPoolRows, name, detail, x, y, hasPos, seconds, enemyKey, ref enemyVfxPoolDropped);
        }
        else
        {
            enemySoundTotal++;
            AddEnemyName(enemySoundByName, name, ref enemySoundNameOverflow);
            AddEnemyRow(enemySoundRows, name, detail, x, y, hasPos, seconds, enemyKey, ref enemySoundDropped);
        }
        if (enemyKey >= 0) CountEnemyKeyEvent(channel, enemyKey);
    }

    private void AddEnemyName(Dictionary<string, int> table, string name, ref long overflow)
    {
        string key = string.IsNullOrEmpty(name) ? "<none>" : name;
        int count;
        if (table.TryGetValue(key, out count))
        {
            table[key] = count + 1;
            return;
        }
        if (table.Count >= options.maxEnemyNames)
        {
            overflow++;
            return;
        }
        table[key] = 1;
    }

    private void AddEnemyRow(List<EventRow> rows, string name, string detail, float x, float y,
        bool hasPos, float seconds, int enemyKey, ref long dropped)
    {
        if (rows.Count >= options.maxEnemyEventRowsPerChannel)
        {
            dropped++;
            return;
        }
        EventRow row = new EventRow();
        float at = RelativeSeconds(seconds);
        row.second = (int)Math.Floor(at + 0.0001f);
        row.at = at;
        row.name = Bound(name);
        row.detail = Bound(detail);
        row.hasPos = hasPos;
        row.x = x;
        row.y = y;
        row.hasEnemy = true;
        row.enemy = enemyKey;
        rows.Add(row);
    }

    private void CountEnemyKeyEvent(int channel, int enemyKey)
    {
        if (!enemyKeysSeen.Contains(enemyKey))
        {
            if (enemyKeysSeen.Count >= options.maxEnemyAttributionKeys)
            {
                enemyAttributionKeysDropped++;
                return;
            }
            enemyKeysSeen.Add(enemyKey);
        }
        Dictionary<int, int> table = channel == ChannelVfx ? enemyVfxByKey
            : (channel == ChannelPool ? enemyVfxPoolByKey : enemySoundByKey);
        int count;
        table.TryGetValue(enemyKey, out count);
        table[enemyKey] = count + 1;
    }

    private static void Count(Dictionary<string, int> table, string key)
    {
        string safe = string.IsNullOrEmpty(key) ? "other" : key;
        int value;
        table.TryGetValue(safe, out value);
        table[safe] = value + 1;
    }

    // ---------------------------------------------------------------- reflection

    private object ResolvePlugin()
    {
        if (plugin != null) return plugin;
        Type type = FindLoadedType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (type == null) return null;
        plugin = ReadStaticMember(type, "Instance");
        return plugin;
    }

    private object GameManagerInstance()
    {
        Type type = FindLoadedType("GameManager");
        if (type == null) return null;
        return ReadStaticMember(type, "Instance");
    }

    private static Type FindLoadedType(string fullName)
    {
        Type cached;
        if (TypeCache.TryGetValue(fullName, out cached)) return cached;
        Type found = null;
        try
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try { found = assemblies[i].GetType(fullName, false); }
                catch (Exception) { found = null; }
                if (found != null) break;
            }
            if (found == null) found = Type.GetType(fullName, false);
        }
        catch (Exception) { found = null; }
        if (found != null) TypeCache[fullName] = found;
        return found;
    }

    private object ReadStaticMember(Type type, string name)
    {
        if (type == null) return null;
        try
        {
            FieldInfo field = FindField(type, name);
            if (field != null && field.IsStatic) return field.GetValue(null);
            PropertyInfo property = FindProperty(type, name);
            if (property != null && property.CanRead)
            {
                MethodInfo getter = property.GetGetMethod(true);
                if (getter != null && getter.IsStatic) return property.GetValue(null, null);
            }
        }
        catch (Exception) { readFailures++; }
        return null;
    }

    private object ReadMember(object target, string name)
    {
        return ReadMemberStatic(target, name);
    }

    // A few product facts (HealthHaver.GetCurrentHealth/GetMaxHealth) exist only as zero-argument
    // getters.  They are pure field reads inside the game; invoking them is still read-only and is
    // the last fallback after the backing field probe.  Everything else here stays field/property.
    private object ReadMethod(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        try
        {
            MethodInfo method = FindMethod(target.GetType(), name);
            if (method == null) return null;
            return method.Invoke(target, null);
        }
        catch (Exception)
        {
            readFailures++;
            return null;
        }
    }

    private static object ReadMemberStatic(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        try
        {
            Type type = target.GetType();
            FieldInfo field = FindField(type, name);
            if (field != null) return field.GetValue(target);
            PropertyInfo property = FindProperty(type, name);
            if (property != null && property.CanRead && property.GetIndexParameters().Length == 0)
                return property.GetValue(target, null);
        }
        catch (Exception)
        {
            if (Current != null) Current.readFailures++;
        }
        return null;
    }

    // ReadMemberStatic is used from static helpers (sprite definitions).  It keeps one capture
    // instance for failure accounting; captures are only ever driven by one thread.
    [ThreadStatic]
    private static TeammatePresentationCapture current;

    private static TeammatePresentationCapture Current { get { return current; } }

    private static FieldInfo FindField(Type type, string name)
    {
        string key = type.FullName + "|" + name;
        FieldInfo field;
        if (FieldCache.TryGetValue(key, out field)) return field;
        Type cursor = type;
        while (cursor != null && field == null)
        {
            field = cursor.GetField(name, BindingFlags.Instance | BindingFlags.Static
                | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            cursor = cursor.BaseType;
        }
        FieldCache[key] = field;
        if (field == null && Current != null) Current.NoteMiss(key);
        return field;
    }

    private static MethodInfo FindMethod(Type type, string name)
    {
        string key = type.FullName + "|M|" + name;
        MethodInfo method;
        if (MethodCache.TryGetValue(key, out method)) return method;
        Type cursor = type;
        while (cursor != null && method == null)
        {
            try
            {
                method = cursor.GetMethod(name, BindingFlags.Instance | BindingFlags.Static
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                    null, Type.EmptyTypes, null);
            }
            catch (AmbiguousMatchException) { method = null; }
            cursor = cursor.BaseType;
        }
        MethodCache[key] = method;
        if (method == null && Current != null) Current.NoteMiss(key);
        return method;
    }

    private static PropertyInfo FindProperty(Type type, string name)
    {
        string key = type.FullName + "|P|" + name;
        PropertyInfo property;
        if (PropertyCache.TryGetValue(key, out property)) return property;
        Type cursor = type;
        while (cursor != null && property == null)
        {
            try
            {
                property = cursor.GetProperty(name, BindingFlags.Instance | BindingFlags.Static
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            }
            catch (AmbiguousMatchException) { property = null; }
            cursor = cursor.BaseType;
        }
        PropertyCache[key] = property;
        if (property == null && Current != null) Current.NoteMiss(key);
        return property;
    }

    private void NoteMiss(string key)
    {
        reflectionMisses++;
        if (MissKeys.Count < 512) MissKeys.Add(key);
    }

    private static IDictionary AsDictionary(object target, string name)
    {
        object value = ReadMemberStatic(target, name);
        return value as IDictionary;
    }

    private static object DictionaryValue(IDictionary dictionary, object key)
    {
        if (dictionary == null) return null;
        try { return dictionary.Contains(key) ? dictionary[key] : null; }
        catch (Exception) { if (Current != null) Current.readFailures++; return null; }
    }

    private static bool TryVector(object value, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (value == null) return false;
        if (!TryFloat(ReadMemberStatic(value, "x"), out x)) return false;
        if (!TryFloat(ReadMemberStatic(value, "y"), out y)) return false;
        return true;
    }

    private static float Length(float x, float y)
    {
        return (float)Math.Sqrt(x * x + y * y);
    }

    private static bool ContainsWalk(string clip)
    {
        return !string.IsNullOrEmpty(clip)
            && clip.IndexOf("walk", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string ObjectName(object component)
    {
        if (component == null) return "";
        object gameObject = ReadMemberStatic(component, "gameObject");
        return StringValue(ReadMemberStatic(gameObject, "name"));
    }

    private static string TypeName(object value)
    {
        if (value == null) return "";
        try { return value.GetType().Name; }
        catch (Exception) { return ""; }
    }

    private static int IntValue(object value, int fallback)
    {
        int result;
        return TryIntStatic(value, out result) ? result : fallback;
    }

    private static float FloatValue(object value, float fallback)
    {
        float result;
        return TryFloat(value, out result) ? result : fallback;
    }

    private static bool BoolValue(object value, bool fallback)
    {
        bool result;
        return TryBool(value, out result) ? result : fallback;
    }

    private static string StringValue(object value)
    {
        return value as string ?? "";
    }

    private static bool TryBool(object value, out bool result)
    {
        result = false;
        if (value == null) return false;
        if (value is bool) { result = (bool)value; return true; }
        try
        {
            if (value is string)
            {
                string text = (string)value;
                if (text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase)) { result = true; return true; }
                if (text == "0" || text.Equals("false", StringComparison.OrdinalIgnoreCase)) { result = false; return true; }
                return false;
            }
            result = Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0L;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static bool TryIntStatic(object value, out int result)
    {
        result = 0;
        if (value == null) return false;
        try
        {
            result = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception) { return false; }
    }

    private static bool TryFloat(object value, out float result)
    {
        result = 0f;
        if (value == null) return false;
        try
        {
            result = Convert.ToSingle(value, CultureInfo.InvariantCulture);
            return !float.IsNaN(result) && !float.IsInfinity(result);
        }
        catch (Exception) { return false; }
    }

    // ---------------------------------------------------------------- JSON

    private string BuildJson()
    {
        current = this;
        try
        {
            JsonBuilder builder = new JsonBuilder();
            builder.OpenObject();
            builder.Name("schema"); builder.Integer(1);
            builder.Name("kind"); builder.String("teammate-presentation-capture");
            builder.Name("mode"); builder.String(Bound(options.mode));
            builder.Name("role"); builder.String(Bound(options.role));
            builder.Name("note"); builder.String(Bound(options.note));
            builder.Name("startedUtc"); builder.String(Iso(startedUtc));
            builder.Name("completedUtc");
            builder.String(completedUtc == DateTime.MinValue ? "" : Iso(completedUtc));
            builder.Name("captureSeconds");
            builder.Number(clockStarted ? lastSeconds - clockStart : 0f);
            builder.Name("autoStarted"); builder.Bool(autoStarted);
            builder.Name("attribution"); WriteAttribution(builder);
            builder.Name("counters"); WriteCounters(builder);
            builder.Name("samples"); WriteSamples(builder);
            builder.Name("events"); WriteEvents(builder);
            builder.Name("enemyLifecycle"); WriteEnemyLifecycle(builder);
            builder.Name("counts"); WriteCounts(builder);
            // bounds is written after the arrays so its truncation counts describe this document.
            builder.Name("bounds"); WriteBounds(builder);
            builder.Name("uncovered"); WriteUncovered(builder);
            builder.CloseObject();
            return builder.ToString();
        }
        finally
        {
            current = null;
        }
    }

    private void WriteBounds(JsonBuilder builder)
    {
        builder.OpenObject();
        builder.Name("maxSeconds"); builder.Integer(options.maxSeconds);
        builder.Name("sampleIntervalSeconds"); builder.Number(options.sampleIntervalSeconds);
        builder.Name("maxSamples"); builder.Integer(options.maxSamples);
        builder.Name("maxEventRowsPerChannel"); builder.Integer(options.maxEventRowsPerChannel);
        builder.Name("maxPrefabNames"); builder.Integer(options.maxPrefabNames);
        builder.Name("maxStringLength"); builder.Integer(options.maxStringLength);
        builder.Name("maxBytes"); builder.Integer(options.maxBytes);
        builder.Name("tailReserveBytes"); builder.Integer(TailReserveBytes);
        builder.Name("attributionRadius"); builder.Number(options.attributionRadius);
        builder.Name("maxEnemiesPerSample"); builder.Integer(options.maxEnemiesPerSample);
        builder.Name("maxEnemyEventRowsPerChannel"); builder.Integer(options.maxEnemyEventRowsPerChannel);
        builder.Name("maxEnemyLifecycleRows"); builder.Integer(options.maxEnemyLifecycleRows);
        builder.Name("maxEnemyNames"); builder.Integer(options.maxEnemyNames);
        builder.Name("maxEnemyAttributionKeys"); builder.Integer(options.maxEnemyAttributionKeys);
        builder.Name("bounded"); builder.Bool(bounded);
        builder.Name("samples"); builder.Integer(samples.Count);
        builder.Name("samplesOmittedByBytes"); builder.Integer(samplesOmittedByBytes);
        builder.Name("eventRowsOmittedByBytes"); builder.Integer(eventRowsOmittedByBytes);
        builder.Name("countsOmittedByBytes"); builder.Integer(countsOmittedByBytes);
        builder.Name("enemyRowsOmittedByBytes"); builder.Integer(enemyRowsOmittedByBytes);
        builder.Name("enemyLifecycleOmittedByBytes"); builder.Integer(enemyLifecycleOmittedByBytes);
        builder.Name("sampleSlotsMissed"); builder.Integer(missedSampleSlots);
        builder.CloseObject();
    }

    private void WriteAttribution(JsonBuilder builder)
    {
        builder.OpenObject();
        builder.Name("rule");
        builder.String("emitter/ancestor name prefix, else nearest of local and remote sampled positions");
        builder.Name("remoteNamePrefixes"); builder.OpenArray();
        builder.String("EtgmGhost_slot"); builder.String("EtgmRemoteGun_");
        builder.CloseArray();
        builder.Name("remoteLabels"); builder.OpenArray();
        builder.String("remote"); builder.String("remote-near");
        builder.CloseArray();
        builder.Name("note"); builder.String("labels are hints; raw x/y and sampled positions are kept");
        builder.Name("enemyNamePrefix"); builder.String(EnemyNamePrefix);
        builder.Name("enemyRule");
        builder.String("owner tag (or emitter name) containing EtgmEnemy_<key>; added beside the owner label, never instead of it");
        builder.CloseObject();
    }

    private void WriteCounters(JsonBuilder builder)
    {
        builder.OpenObject();
        builder.Name("ticks"); builder.Integer(ticks);
        builder.Name("samples"); builder.Integer(samples.Count);
        builder.Name("ticksAfterStop"); builder.Integer(ticksAfterStop);
        builder.Name("exceptions"); builder.Integer(exceptions);
        builder.Name("readFailures"); builder.Integer(readFailures);
        builder.Name("reflectionMisses"); builder.Integer(reflectionMisses);
        builder.Name("truncatedStrings"); builder.Integer(truncatedStrings);
        builder.Name("invalidNumbers"); builder.Integer(invalidNumbers);
        builder.Name("vfxTotal"); builder.Integer(vfxTotal);
        builder.Name("vfxRemote"); builder.Integer(vfxRemote);
        builder.Name("vfxRows"); builder.Integer(vfxRows.Count);
        builder.Name("vfxRowsDropped"); builder.Integer(vfxDropped);
        builder.Name("vfxNamesDropped"); builder.Integer(vfxNameOverflow);
        builder.Name("vfxPoolTotal"); builder.Integer(vfxPoolTotal);
        builder.Name("vfxPoolRemote"); builder.Integer(vfxPoolRemote);
        builder.Name("vfxPoolRows"); builder.Integer(vfxPoolRows.Count);
        builder.Name("vfxPoolRowsDropped"); builder.Integer(vfxPoolDropped);
        builder.Name("vfxPoolNamesDropped"); builder.Integer(vfxPoolNameOverflow);
        builder.Name("soundTotal"); builder.Integer(soundTotal);
        builder.Name("soundRemote"); builder.Integer(soundRemote);
        builder.Name("soundRows"); builder.Integer(soundRows.Count);
        builder.Name("soundRowsDropped"); builder.Integer(soundDropped);
        builder.Name("soundNamesDropped"); builder.Integer(soundNameOverflow);
        builder.Name("enemySamples"); builder.Integer(enemySamples);
        builder.Name("enemyActorsPeak"); builder.Integer(enemyActorsPeak);
        builder.Name("enemyRowsDropped"); builder.Integer(enemyRowsDropped);
        builder.Name("enemiesAppeared"); builder.Integer(enemiesAppeared);
        builder.Name("enemiesDisappeared"); builder.Integer(enemiesDisappeared);
        builder.Name("enemyLifecycleRows"); builder.Integer(enemyLifecycle.Count);
        builder.Name("enemyLifecycleRowsDropped"); builder.Integer(enemyLifecycleDropped);
        builder.Name("enemyVfxTotal"); builder.Integer(enemyVfxTotal);
        builder.Name("enemyVfxPoolTotal"); builder.Integer(enemyVfxPoolTotal);
        builder.Name("enemySoundTotal"); builder.Integer(enemySoundTotal);
        builder.Name("enemyVfxRows"); builder.Integer(enemyVfxRows.Count);
        builder.Name("enemyVfxPoolRows"); builder.Integer(enemyVfxPoolRows.Count);
        builder.Name("enemySoundRows"); builder.Integer(enemySoundRows.Count);
        builder.Name("enemyVfxRowsDropped"); builder.Integer(enemyVfxDropped);
        builder.Name("enemyVfxPoolRowsDropped"); builder.Integer(enemyVfxPoolDropped);
        builder.Name("enemySoundRowsDropped"); builder.Integer(enemySoundDropped);
        builder.Name("enemyVfxNamesDropped"); builder.Integer(enemyVfxNameOverflow);
        builder.Name("enemyVfxPoolNamesDropped"); builder.Integer(enemyVfxPoolNameOverflow);
        builder.Name("enemySoundNamesDropped"); builder.Integer(enemySoundNameOverflow);
        builder.Name("enemyUnkeyedEvents"); builder.Integer(enemyUnkeyedEvents);
        builder.Name("enemyAttributionKeysDropped"); builder.Integer(enemyAttributionKeysDropped);
        builder.CloseObject();
    }

    private void WriteSamples(JsonBuilder builder)
    {
        builder.OpenArray();
        int written = 0;
        for (int i = 0; i < samples.Count; i++)
        {
            if (builder.Length > options.maxBytes - TailReserveBytes)
            {
                samplesOmittedByBytes = samples.Count - i;
                for (int j = i; j < samples.Count; j++)
                    enemyRowsOmittedByBytes += samples[j].enemies.Count;
                break;
            }
            SampleRow row = samples[i];
            builder.OpenObject();
            builder.Name("second"); builder.Integer(row.second);
            builder.Name("at"); builder.Number(row.at);
            builder.Name("frame"); builder.Integer(row.frame);
            builder.Name("local");
            if (row.local == null) builder.Null(); else WriteActor(builder, row.local);
            builder.Name("remotes"); builder.OpenArray();
            for (int r = 0; r < row.remotes.Count; r++) WriteActor(builder, row.remotes[r]);
            builder.CloseArray();
            builder.Name("enemies"); builder.OpenArray();
            for (int e = 0; e < row.enemies.Count; e++)
            {
                if (builder.Length > options.maxBytes - TailReserveBytes)
                {
                    enemyRowsOmittedByBytes += row.enemies.Count - e;
                    break;
                }
                WriteEnemy(builder, row.enemies[e]);
            }
            builder.CloseArray();
            builder.Name("enemiesTotal"); builder.Integer(row.enemiesTotal);
            builder.CloseObject();
            written++;
        }
        samplesOmittedByBytes = samples.Count - written;
        builder.CloseArray();
    }

    private void WriteActor(JsonBuilder builder, ActorSample actor)
    {
        builder.OpenObject();
        builder.Name("role"); builder.String(Bound(actor.role));
        builder.Name("slot"); builder.Integer(actor.slot);
        builder.Name("key"); builder.Integer(actor.key);
        builder.Name("present"); builder.Bool(actor.present);
        builder.Name("character"); builder.Integer(actor.character);
        builder.Name("floor"); builder.Integer(actor.floor);
        builder.Name("x"); builder.Number(actor.x);
        builder.Name("y"); builder.Number(actor.y);
        builder.Name("hasPos"); builder.Bool(actor.hasPos);
        builder.Name("staleSeconds"); builder.Number(actor.staleSeconds);
        builder.Name("speed"); builder.Number(actor.speed);
        builder.Name("hasSpeed"); builder.Bool(actor.hasSpeed);
        builder.Name("downed"); builder.Bool(actor.downed);
        builder.Name("bodyHidden"); builder.Bool(actor.bodyHidden);
        builder.Name("stealthed"); builder.Bool(actor.stealthed);
        builder.Name("firing"); builder.Bool(actor.firing);
        builder.Name("walking"); builder.Bool(actor.walking);
        builder.Name("dodgeRolling"); builder.Bool(actor.dodgeRolling);
        builder.Name("body"); builder.OpenObject();
        builder.Name("present"); builder.Bool(actor.body.present);
        builder.Name("animator"); builder.String(Bound(actor.body.animator));
        builder.Name("clip"); builder.String(Bound(actor.body.clip));
        builder.Name("frame"); builder.Integer(actor.body.frame);
        builder.Name("flipX"); builder.Bool(actor.body.flipX);
        builder.Name("visible"); builder.Bool(actor.body.visible);
        builder.Name("spriteId"); builder.Integer(actor.body.spriteId);
        builder.Name("sprite"); builder.String(Bound(actor.body.spriteName));
        builder.Name("clipIndex"); builder.Integer(actor.body.clipIndex);
        builder.Name("clipFrame"); builder.Integer(actor.body.clipFrame);
        builder.CloseObject();
        builder.Name("gun"); builder.OpenObject();
        builder.Name("present"); builder.Bool(actor.gun.present);
        builder.Name("gunId"); builder.Integer(actor.gun.gunId);
        builder.Name("spriteId"); builder.Integer(actor.gun.spriteId);
        builder.Name("sprite"); builder.String(Bound(actor.gun.spriteName));
        builder.Name("collection"); builder.String(Bound(actor.gun.collection));
        builder.Name("angle"); builder.Number(actor.gun.angle);
        builder.Name("angleRaw"); builder.Integer(actor.gun.angleRaw);
        builder.Name("stateFlags"); builder.Integer(actor.gun.stateFlags);
        builder.Name("phase"); builder.Integer(actor.gun.phase);
        builder.Name("firing"); builder.Bool(actor.gun.firing);
        builder.Name("charging"); builder.Bool(actor.gun.charging);
        builder.Name("reloading"); builder.Bool(actor.gun.reloading);
        builder.Name("chargeProgress"); builder.Number(actor.gun.chargeProgress);
        builder.Name("visible"); builder.Bool(actor.gun.visible);
        builder.Name("drawReady"); builder.Bool(actor.gun.drawReady);
        builder.Name("mirrored"); builder.Bool(actor.gun.mirrored);
        builder.Name("inHand"); builder.Bool(actor.gun.inHand);
        builder.CloseObject();
        builder.CloseObject();
    }

    // One enemy row.  "name" is the product's EtgmEnemy_<key> identity; "actorName" is the object
    // name actually read, so a renamed/odd object is visible instead of silently normalized.
    private void WriteEnemy(JsonBuilder builder, EnemySample enemy)
    {
        builder.OpenObject();
        builder.Name("key"); builder.Integer(enemy.key);
        builder.Name("name"); builder.String(Bound(enemy.name));
        builder.Name("wireId"); builder.Integer(enemy.wireId);
        builder.Name("present"); builder.Bool(enemy.present);
        builder.Name("activeInHierarchy"); builder.Bool(enemy.activeInHierarchy);
        builder.Name("actorName"); builder.String(Bound(enemy.actorName));
        builder.Name("actorType"); builder.String(Bound(enemy.actorType));
        builder.Name("guid"); builder.String(Bound(enemy.guid));
        builder.Name("displayName"); builder.String(Bound(enemy.displayName));
        builder.Name("floor"); builder.Integer(enemy.floor);
        builder.Name("roomX"); builder.Integer(enemy.roomX);
        builder.Name("roomY"); builder.Integer(enemy.roomY);
        builder.Name("hasRoom"); builder.Bool(enemy.hasRoom);
        builder.Name("x"); builder.Number(enemy.x);
        builder.Name("y"); builder.Number(enemy.y);
        builder.Name("hasPos"); builder.Bool(enemy.hasPos);
        builder.Name("appeared"); builder.Bool(enemy.appearedNow);
        builder.Name("body"); builder.OpenObject();
        builder.Name("present"); builder.Bool(enemy.body.present);
        builder.Name("animator"); builder.String(Bound(enemy.body.animator));
        builder.Name("clip"); builder.String(Bound(enemy.body.clip));
        builder.Name("frame"); builder.Integer(enemy.body.frame);
        builder.Name("flipX"); builder.Bool(enemy.body.flipX);
        builder.Name("visible"); builder.Bool(enemy.body.visible);
        builder.Name("spriteId"); builder.Integer(enemy.body.spriteId);
        builder.Name("sprite"); builder.String(Bound(enemy.body.spriteName));
        builder.Name("clipIndex"); builder.Integer(enemy.body.clipIndex);
        builder.Name("clipFrame"); builder.Integer(enemy.body.clipFrame);
        builder.Name("enabled"); builder.Bool(enemy.body.enabled);
        builder.Name("activeInHierarchy"); builder.Bool(enemy.body.activeInHierarchy);
        builder.CloseObject();
        builder.Name("combat"); builder.OpenObject();
        builder.Name("health"); builder.Number(enemy.health);
        builder.Name("maxHealth"); builder.Number(enemy.maxHealth);
        builder.Name("boss"); builder.Bool(enemy.boss);
        builder.Name("dead"); builder.Bool(enemy.dead);
        builder.Name("vulnerable"); builder.Bool(enemy.vulnerable);
        builder.Name("targetable"); builder.Bool(enemy.targetable);
        builder.Name("gone"); builder.Bool(enemy.gone);
        builder.Name("hittable"); builder.Bool(enemy.hittable);
        builder.Name("stateVisible"); builder.Bool(enemy.stateVisible);
        builder.Name("inactive"); builder.Bool(enemy.inactive);
        builder.CloseObject();
        builder.Name("behavior"); builder.OpenObject();
        builder.Name("phase"); builder.Integer(enemy.phase);
        builder.Name("name"); builder.String(Bound(enemy.behavior));
        builder.Name("stunned"); builder.Bool(enemy.stunned);
        builder.CloseObject();
        builder.Name("age"); builder.Number(enemy.ageSeconds);
        builder.Name("poses"); builder.Integer(enemy.poses);
        builder.Name("lastPose"); builder.Number(enemy.lastPoseSeconds);
        builder.CloseObject();
    }

    private void WriteEvents(JsonBuilder builder)
    {
        builder.OpenObject();
        WriteEventRows(builder, "vfx", vfxRows);
        WriteEventRows(builder, "vfxPools", vfxPoolRows);
        WriteEventRows(builder, "sound", soundRows);
        // Enemy-attributed copies of the same calls: the owner channels above stay exactly as they
        // were, these per-enemy streams are the additive view.
        WriteEventRows(builder, "enemyVfx", enemyVfxRows);
        WriteEventRows(builder, "enemyVfxPools", enemyVfxPoolRows);
        WriteEventRows(builder, "enemySound", enemySoundRows);
        builder.CloseObject();
    }

    private void WriteEventRows(JsonBuilder builder, string name, List<EventRow> rows)
    {
        builder.Name(name);
        builder.OpenArray();
        int written = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (builder.Length > options.maxBytes - TailReserveBytes)
            {
                eventRowsOmittedByBytes += rows.Count - i;
                break;
            }
            EventRow row = rows[i];
            builder.OpenObject();
            builder.Name("second"); builder.Integer(row.second);
            builder.Name("at"); builder.Number(row.at);
            builder.Name("name"); builder.String(row.name);
            builder.Name("owner"); builder.String(row.owner);
            if (row.hasEnemy)
            {
                builder.Name("enemy"); builder.Integer(row.enemy);
            }
            if (row.detail.Length > 0)
            {
                builder.Name("detail"); builder.String(row.detail);
            }
            if (row.hasPos)
            {
                builder.Name("x"); builder.Number(row.x);
                builder.Name("y"); builder.Number(row.y);
            }
            builder.CloseObject();
            written++;
        }
        if (written < rows.Count)
            eventRowsOmittedByBytes += rows.Count - written;
        builder.CloseArray();
    }

    private void WriteCounts(JsonBuilder builder)
    {
        builder.OpenObject();
        WriteNameTable(builder, "vfxByPrefab", vfxByName, vfxRemoteByName);
        WriteNameTable(builder, "vfxPoolsByPrefab", poolByName, poolRemoteByName);
        WriteNameTable(builder, "soundByEvent", soundByName, soundRemoteByName);
        WriteEnemyNameTable(builder, "enemyVfxByPrefab", enemyVfxByName);
        WriteEnemyNameTable(builder, "enemyVfxPoolsByPrefab", enemyVfxPoolByName);
        WriteEnemyNameTable(builder, "enemySoundByEvent", enemySoundByName);
        WriteEnemyKeyTable(builder, "enemyEventsByKey");
        builder.Name("byOwner"); builder.OpenArray();
        List<string> owners = new List<string>(ownerCounts.Keys);
        owners.Sort(StringComparer.Ordinal);
        for (int i = 0; i < owners.Count; i++)
        {
            if (builder.Length > options.maxBytes - 8192)
            {
                countsOmittedByBytes += owners.Count - i;
                break;
            }
            builder.OpenObject();
            builder.Name("name"); builder.String(Bound(owners[i]));
            builder.Name("count"); builder.Integer(ownerCounts[owners[i]]);
            builder.CloseObject();
        }
        builder.CloseArray();
        builder.CloseObject();
    }

    private void WriteEnemyNameTable(JsonBuilder builder, string name, Dictionary<string, int> table)
    {
        builder.Name(name); builder.OpenArray();
        List<string> names = new List<string>(table.Keys);
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            if (builder.Length > options.maxBytes - 8192)
            {
                countsOmittedByBytes += names.Count - i;
                break;
            }
            builder.OpenObject();
            builder.Name("name"); builder.String(Bound(names[i]));
            builder.Name("count"); builder.Integer(table[names[i]]);
            builder.CloseObject();
        }
        builder.CloseArray();
    }

    private void WriteEnemyKeyTable(JsonBuilder builder, string name)
    {
        builder.Name(name); builder.OpenArray();
        List<int> keys = new List<int>(enemyKeysSeen);
        keys.Sort();
        for (int i = 0; i < keys.Count; i++)
        {
            if (builder.Length > options.maxBytes - 8192)
            {
                countsOmittedByBytes += keys.Count - i;
                break;
            }
            int key = keys[i];
            int vfx, pools, sound;
            enemyVfxByKey.TryGetValue(key, out vfx);
            enemyVfxPoolByKey.TryGetValue(key, out pools);
            enemySoundByKey.TryGetValue(key, out sound);
            builder.OpenObject();
            builder.Name("enemy"); builder.Integer(key);
            builder.Name("name"); builder.String(EnemyNamePrefix + key.ToString(CultureInfo.InvariantCulture));
            builder.Name("vfx"); builder.Integer(vfx);
            builder.Name("vfxPools"); builder.Integer(pools);
            builder.Name("sound"); builder.Integer(sound);
            builder.Name("total"); builder.Integer(vfx + pools + sound);
            builder.CloseObject();
        }
        builder.CloseArray();
    }

    private void WriteNameTable(JsonBuilder builder, string name, Dictionary<string, int> all,
        Dictionary<string, int> remote)
    {
        builder.Name(name); builder.OpenArray();
        List<string> names = new List<string>(all.Keys);
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            if (builder.Length > options.maxBytes - 8192)
            {
                countsOmittedByBytes += names.Count - i;
                break;
            }
            int remoteCount;
            remote.TryGetValue(names[i], out remoteCount);
            builder.OpenObject();
            builder.Name("name"); builder.String(Bound(names[i]));
            builder.Name("count"); builder.Integer(all[names[i]]);
            builder.Name("remote"); builder.Integer(remoteCount);
            builder.CloseObject();
        }
        builder.CloseArray();
    }

    private void WriteEnemyLifecycle(JsonBuilder builder)
    {
        builder.OpenArray();
        int written = 0;
        for (int i = 0; i < enemyLifecycle.Count; i++)
        {
            if (builder.Length > options.maxBytes - TailReserveBytes)
            {
                enemyLifecycleOmittedByBytes += enemyLifecycle.Count - i;
                break;
            }
            LifecycleRow entry = enemyLifecycle[i];
            builder.OpenObject();
            builder.Name("key"); builder.Integer(entry.key);
            builder.Name("name"); builder.String(Bound(entry.name));
            builder.Name("event"); builder.String(entry.kind);
            builder.Name("second"); builder.Integer(entry.second);
            builder.Name("at"); builder.Number(entry.at);
            builder.CloseObject();
            written++;
        }
        if (written < enemyLifecycle.Count)
            enemyLifecycleOmittedByBytes += enemyLifecycle.Count - written;
        builder.CloseArray();
    }

    private void WriteUncovered(JsonBuilder builder)
    {
        builder.OpenArray();
        string[] notes = UncoveredNotes;
        for (int i = 0; i < notes.Length; i++) builder.String(notes[i]);
        builder.CloseArray();
    }

    private static readonly string[] UncoveredNotes = new string[]
    {
        "remote gun charge amount: the pose footer carries no charge value, only the charging bit and phase 3; chargeProgress is local-only",
        "VFX and audio rows exist only where the fixture's read-only hooks call NoteVfx/NoteVfxPool/NoteSound; the hooks are wiring, not this file",
        "VFX/audio ownership is a name-prefix or distance hint, not a native owner id; raw x/y and sampled positions are kept for re-derivation",
        "sampling is one row per sampleIntervalSeconds; events between samples are counted globally and rows carry their own timestamps",
        "numeric AkSoundEngine.PostEvent(uint, ...) overloads have no reverse event-name lookup and are not named here",
        "reflection reads product private fields by name; a renamed field yields an absent value and increments counters.reflectionMisses",
        "body animation is read from the receiver's ghost animator (CurrentClip/CurrentFrame) and, when that cache is empty, from the raw Peer.clipIndex/clipFrame",
        "the local player is GameManager.Instance.PrimaryPlayer, the same reading the product's own footer uses; a multi-player-one-process setup is not distinguished",
        "the enemy channel reads EtgMultiplayerPlugin.enemyStates only: host entries are native AIActors, client entries are EtgmEnemy_<id> replicas; scene actors the product does not track are not listed",
        "a client replica has no native ParentRoom registration, so hasRoom=false there; roomX/roomY are only the authority's room cell when the product exposes it",
        "enemy combat.targetable is a derived hint (HealthHaver.IsVulnerable && !IsDead && !GameActor.IsGone && EnemyState.hittable); the raw booleans are recorded next to it",
        "enemy behavior.name is the type name of BehaviorSpeculator.AttackBehaviorGroup.CurrentBehavior when that group is present; enemies without an attack group report an empty name",
        "enemy health is read from the HealthHaver backing fields (currentHealth/maximumHealth), falling back to GetCurrentHealth/GetMaxHealth; -1 means unreadable, not zero health",
        "enemiesAppeared/enemiesDisappeared and enemyLifecycle are computed by key-set difference between captured samples only; a disappearance after the last sample is not observed",
        "enemy VFX/sound attribution needs the wiring to pass an owner tag containing EtgmEnemy_<key>; the owner label, byOwner table and all pre-existing counters are unchanged",
        "no pass/fail is produced: missing data is recorded as absent/zero and this capture never aborts the run"
    };

    private string Bound(string value)
    {
        if (value == null) return "";
        int max = options != null ? options.maxStringLength : 96;
        if (value.Length <= max) return value;
        truncatedStrings++;
        return value.Substring(0, max) + "...";
    }

    private static string Iso(DateTime value)
    {
        return value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- JSON builder

    private sealed class JsonBuilder
    {
        private readonly StringBuilder text = new StringBuilder(8192);
        private readonly List<bool> hasItems = new List<bool>();
        private bool afterName;

        public int Length { get { return text.Length; } }

        public override string ToString()
        {
            return text.ToString();
        }

        private void BeforeValue()
        {
            if (afterName)
            {
                afterName = false;
                return;
            }
            if (hasItems.Count == 0) return;
            int index = hasItems.Count - 1;
            if (hasItems[index]) text.Append(',');
            else hasItems[index] = true;
        }

        public void OpenObject()
        {
            BeforeValue();
            text.Append('{');
            hasItems.Add(false);
        }

        public void CloseObject()
        {
            text.Append('}');
            hasItems.RemoveAt(hasItems.Count - 1);
        }

        public void OpenArray()
        {
            BeforeValue();
            text.Append('[');
            hasItems.Add(false);
        }

        public void CloseArray()
        {
            text.Append(']');
            hasItems.RemoveAt(hasItems.Count - 1);
        }

        public void Name(string name)
        {
            BeforeValue();
            AppendEscaped(text, name ?? "");
            text.Append(':');
            afterName = true;
        }

        public void String(string value)
        {
            BeforeValue();
            AppendEscaped(text, value ?? "");
        }

        public void Integer(long value)
        {
            BeforeValue();
            text.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Number(float value)
        {
            BeforeValue();
            if (float.IsNaN(value) || float.IsInfinity(value)) text.Append('0');
            else text.Append(value.ToString("0.######", CultureInfo.InvariantCulture));
        }

        public void Bool(bool value)
        {
            BeforeValue();
            text.Append(value ? "true" : "false");
        }

        public void Null()
        {
            BeforeValue();
            text.Append("null");
        }

        private static void AppendEscaped(StringBuilder builder, string value)
        {
            builder.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '"') builder.Append("\\\"");
                else if (c == '\\') builder.Append("\\\\");
                else if (c == '\n') builder.Append("\\n");
                else if (c == '\r') builder.Append("\\r");
                else if (c == '\t') builder.Append("\\t");
                else if (c < ' ')
                {
                    builder.Append("\\u");
                    builder.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                }
                else builder.Append(c);
            }
            builder.Append('"');
        }
    }
}
