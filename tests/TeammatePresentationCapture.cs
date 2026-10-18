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
//   * bytes: explicit hard partition (maxBytes): samples <=55%, the seven row channels share >=40%,
//     the rest is reserve; a channel that runs out truncates only itself and records used/dropped
//   * samples: change-driven delta rows (schema 2): sample 0 is full, later rows carry changed fields
//     only, aligned by actor key; unchanged/added/removed markers and field definitions are published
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

    // Event-stream bounds (per channel: vfx, vfxPools, sound and their enemy copies; see
    // WriteBounds for the exact channel list).
    public int maxEventRowsPerChannel = 1024;
    public int maxPrefabNames = 256;
    public int maxStringLength = 96;
    public int maxBytes = 4000000;

    // Explicit byte-budget shares (#237).  The document is split so one channel can never crowd
    // out another: samples get sampleBudgetPercent, the seven event channels (six row channels
    // plus the enemy lifecycle ledger) share eventBudgetPercent, and the remainder is reserve for
    // the header/counters/counts/bounds.  A channel that runs out only truncates itself; unused
    // bytes are not stolen back by another channel.
    public int sampleBudgetPercent = 55;
    public int eventBudgetPercent = 40;

    // A VFX/sound position within this distance of the last sampled teammate position is labelled
    // "remote-near".  It is an attribution HINT recorded next to the raw x/y, not a verdict.
    public float attributionRadius = 2f;

    // Enemy-channel bounds.  maxEnemiesPerSample caps the full reflection read and the rows stored
    // for one sample (the tracked count and the drop count are still recorded); the other four cap
    // the enemy event streams, the appear/disappear ledger, the enemy name tables and the
    // per-enemy event key table.
    public int maxEnemiesPerSample = 64;
    public int maxEnemyEventRowsPerChannel = 1024;
    public int maxEnemyLifecycleRows = 256;
    public int maxEnemyNames = 256;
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
        copy.sampleBudgetPercent = sampleBudgetPercent;
        copy.eventBudgetPercent = eventBudgetPercent;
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
        if (sampleBudgetPercent < 0) sampleBudgetPercent = 0;
        if (sampleBudgetPercent > 95) sampleBudgetPercent = 95;
        if (eventBudgetPercent < 0) eventBudgetPercent = 0;
        if (eventBudgetPercent > 95) eventBudgetPercent = 95;
        // The reserve is what is left; two shares may not claim more than 95% of the document.
        if (sampleBudgetPercent + eventBudgetPercent > 95)
            eventBudgetPercent = 95 - sampleBudgetPercent;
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
    private const int ChannelEnemyVfx = 3;
    private const int ChannelEnemyPool = 4;
    private const int ChannelEnemySound = 5;
    private const int ChannelLifecycle = 6;
    private const int ChannelCount = 7;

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

    // The product's remote authored-audio playback emitter (src/EtgMultiplayerAuthoredAudioPlayback.cs:252).
    // It is the only object the receiver builds specifically to play audio that arrived from another
    // peer, so an event emitted from it is remote by construction, not by distance.
    private const string RemoteAudioPrefix = "EtgmAudio_";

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

    // ---------------------------------------------------------------- explicit byte budget (#237)
    // Every channel has its own hard quota (computed once per receipt in BuildJson) and its own
    // used/omitted accounting.  No writer consults the global document length, so a full samples
    // channel cannot empty the event arrays (the defect this section fixes: with a single
    // first-come-first-served cap, samples consumed 3.97 MB and every event array was written empty).
    private long sampleBudgetBytes;
    private long eventBudgetBytes;
    private long reserveBudgetBytes;
    private long countsBudgetBytes;
    private long samplesUsedBytes;
    private int samplesWritten;
    private long countsUsedBytes;
    private readonly long[] channelBudgetBytes = new long[ChannelCount];
    private readonly long[] channelUsedBytes = new long[ChannelCount];
    private readonly long[] channelRowsWritten = new long[ChannelCount];
    private readonly long[] channelRowsOmittedByBytes = new long[ChannelCount];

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
            sampleBudgetBytes = 0;
            eventBudgetBytes = 0;
            reserveBudgetBytes = 0;
            countsBudgetBytes = 0;
            samplesUsedBytes = 0;
            samplesWritten = 0;
            countsUsedBytes = 0;
            for (int i = 0; i < ChannelCount; i++)
            {
                channelBudgetBytes[i] = 0;
                channelUsedBytes[i] = 0;
                channelRowsWritten[i] = 0;
                channelRowsOmittedByBytes[i] = 0;
            }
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
            // Attribution positions follow presentation, not the 1 Hz sample grid (#237).
            RefreshLivePositions();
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

    // The distance hint used to be recomputed only once per 1 Hz sample (RememberPositions ran at
    // sample time), so an event that happened after the teammate had walked more than the radius was
    // labelled "other".  The positions are now refreshed on every Tick, which is the cadence the
    // product itself presents remote bodies at; a sample still overwrites the cache with its own
    // values, so receipt rows and attribution cannot disagree at a sample boundary.
    private void RefreshLivePositions()
    {
        object pluginNow = ResolvePlugin();
        object local = ReadMember(GameManagerInstance(), "PrimaryPlayer");
        lastLocalKnown = local != null;
        if (lastLocalKnown)
        {
            float lx, ly;
            if (TryVector(ReadMember(ReadMember(local, "transform"), "position"), out lx, out ly))
            {
                lastLocalX = lx;
                lastLocalY = ly;
            }
            else lastLocalKnown = false;
        }
        lastRemotePoints.Clear();
        IDictionary peers = AsDictionary(pluginNow, "remotePlayers");
        if (peers == null) return;
        foreach (DictionaryEntry entry in peers)
        {
            object peer = entry.Value;
            if (peer == null || !BoolValue(ReadMember(peer, "hasPos"), false)) continue;
            float px, py;
            if (!TryVector(ReadMember(peer, "netPos"), out px, out py)
                && !TryVector(ReadMember(peer, "lastPos"), out px, out py)) continue;
            ActorPoint point = new ActorPoint();
            point.x = px;
            point.y = py;
            lastRemotePoints.Add(point);
        }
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

    private string Classify(float x, float y, bool hasPos, string detail)
    {
        string name = detail ?? "";
        // The product builds exactly these objects for a remote peer: its ghost body
        // (src/EtgMultiplayerMod.cs:4220,4316) and its gun visual (src/EtgMultiplayerWeapons.cs:973).
        if (name.StartsWith("EtgmGhost_slot", StringComparison.Ordinal)
            || name.StartsWith("EtgmRemoteGun_", StringComparison.Ordinal)) return "remote";
        // EtgmAudio_ is the receiver's emitter for audio relayed from the HOST's enemy/companion
        // animation events (src/EtgMultiplayerAuthoredAudioPlayback.cs:252, fed only by
        // CaptureAuthoredAudioEnemyOwner), so it is a relayed source, not a remote teammate.
        if (name.StartsWith(RemoteAudioPrefix, StringComparison.Ordinal)) return "relayed";
        if (name.Equals("local", StringComparison.Ordinal)
            || name.StartsWith("local:", StringComparison.Ordinal)) return "local";
        // An event with no readable position (x=y=0 is how NoteSound marks an emitter that could not
        // be resolved) must not be distance-matched against the world origin.
        if (!hasPos) return "other";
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
        string owner = Classify(x, y, hasPos, hint);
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

    // ---------------------------------------------------------------- delta sample encoding (#237)
    //
    // Root cause of the empty event arrays: samples were written first into one 4 MB document and the
    // global cap (maxBytes - TailReserveBytes) was checked before every sample, so 210 samples of
    // ~30 KB each consumed the whole file; the event writer then saw the builder almost at the cap and
    // wrote every channel as [].  The encoding below keeps every declared field but stores only the
    // fields that changed since the previous sample; the first sample is a full row, so a reader that
    // ignores deltas still sees the complete legacy shape once.  Field definitions live in the
    // top-level sampleEncoding block, so omitting an unchanged value never drops a field definition.

    private static readonly string[] ActorScalarFields = new string[]
    {
        "role", "slot", "key", "present", "character", "floor", "x", "y", "hasPos",
        "staleSeconds", "speed", "hasSpeed", "downed", "bodyHidden", "stealthed",
        "firing", "walking", "dodgeRolling"
    };

    private static readonly string[] BodyFields = new string[]
    {
        "present", "animator", "clip", "frame", "flipX", "visible", "spriteId", "sprite",
        "clipIndex", "clipFrame"
    };

    private static readonly string[] GunFields = new string[]
    {
        "present", "gunId", "spriteId", "sprite", "collection", "angle", "angleRaw",
        "stateFlags", "phase", "firing", "charging", "reloading", "chargeProgress",
        "visible", "drawReady", "mirrored", "inHand"
    };

    private static readonly string[] EnemyScalarFields = new string[]
    {
        "key", "name", "wireId", "present", "activeInHierarchy", "actorName", "actorType",
        "guid", "displayName", "floor", "roomX", "roomY", "hasRoom", "x", "y", "hasPos",
        "appeared", "age", "poses", "lastPose"
    };

    private static readonly string[] EnemyBodyFields = new string[]
    {
        "present", "animator", "clip", "frame", "flipX", "visible", "spriteId", "sprite",
        "clipIndex", "clipFrame", "enabled", "activeInHierarchy"
    };

    private static readonly string[] CombatFields = new string[]
    {
        "health", "maxHealth", "boss", "dead", "vulnerable", "targetable", "gone",
        "hittable", "stateVisible", "inactive"
    };

    private static readonly string[] BehaviorFields = new string[] { "phase", "name", "stunned" };

    private static readonly string[] SampleFields = new string[]
    {
        "second", "at", "frame", "local", "remotes", "remotesRemoved", "enemies", "removed",
        "enemiesTotal"
    };

    private sealed class ActorState
    {
        public string[] scalar;
        public string[] body;
        public string[] gun;
    }

    private sealed class EnemyState
    {
        public string[] scalar;
        public string[] body;
        public string[] combat;
        public string[] behavior;
    }

    private sealed class SampleState
    {
        public ActorState local;
        public readonly Dictionary<int, ActorState> remotes = new Dictionary<int, ActorState>();
        public readonly Dictionary<int, EnemyState> enemies = new Dictionary<int, EnemyState>();
    }

    private static string TokenInt(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string TokenFloat(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return "0";
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static string TokenBool(bool value)
    {
        return value ? "true" : "false";
    }

    // Same truncation rule as Bound, without touching truncatedStrings: the token must equal the
    // text the full-row writer would emit, and a delta row must not inflate the counter.
    private string BoundValue(string value)
    {
        if (value == null) return "";
        int max = options != null ? options.maxStringLength : 96;
        if (value.Length <= max) return value;
        return value.Substring(0, max) + "...";
    }

    private string TokenString(string value)
    {
        StringBuilder builder = new StringBuilder((value == null ? 0 : value.Length) + 2);
        JsonBuilder.AppendEscaped(builder, BoundValue(value));
        return builder.ToString();
    }

    private void ActorTokens(ActorSample actor, string[] scalar, string[] body, string[] gun)
    {
        scalar[0] = TokenString(actor.role);
        scalar[1] = TokenInt(actor.slot);
        scalar[2] = TokenInt(actor.key);
        scalar[3] = TokenBool(actor.present);
        scalar[4] = TokenInt(actor.character);
        scalar[5] = TokenInt(actor.floor);
        scalar[6] = TokenFloat(actor.x);
        scalar[7] = TokenFloat(actor.y);
        scalar[8] = TokenBool(actor.hasPos);
        scalar[9] = TokenFloat(actor.staleSeconds);
        scalar[10] = TokenFloat(actor.speed);
        scalar[11] = TokenBool(actor.hasSpeed);
        scalar[12] = TokenBool(actor.downed);
        scalar[13] = TokenBool(actor.bodyHidden);
        scalar[14] = TokenBool(actor.stealthed);
        scalar[15] = TokenBool(actor.firing);
        scalar[16] = TokenBool(actor.walking);
        scalar[17] = TokenBool(actor.dodgeRolling);
        body[0] = TokenBool(actor.body.present);
        body[1] = TokenString(actor.body.animator);
        body[2] = TokenString(actor.body.clip);
        body[3] = TokenInt(actor.body.frame);
        body[4] = TokenBool(actor.body.flipX);
        body[5] = TokenBool(actor.body.visible);
        body[6] = TokenInt(actor.body.spriteId);
        body[7] = TokenString(actor.body.spriteName);
        body[8] = TokenInt(actor.body.clipIndex);
        body[9] = TokenInt(actor.body.clipFrame);
        gun[0] = TokenBool(actor.gun.present);
        gun[1] = TokenInt(actor.gun.gunId);
        gun[2] = TokenInt(actor.gun.spriteId);
        gun[3] = TokenString(actor.gun.spriteName);
        gun[4] = TokenString(actor.gun.collection);
        gun[5] = TokenFloat(actor.gun.angle);
        gun[6] = TokenInt(actor.gun.angleRaw);
        gun[7] = TokenInt(actor.gun.stateFlags);
        gun[8] = TokenInt(actor.gun.phase);
        gun[9] = TokenBool(actor.gun.firing);
        gun[10] = TokenBool(actor.gun.charging);
        gun[11] = TokenBool(actor.gun.reloading);
        gun[12] = TokenFloat(actor.gun.chargeProgress);
        gun[13] = TokenBool(actor.gun.visible);
        gun[14] = TokenBool(actor.gun.drawReady);
        gun[15] = TokenBool(actor.gun.mirrored);
        gun[16] = TokenBool(actor.gun.inHand);
    }

    private void EnemyTokens(EnemySample enemy, string[] scalar, string[] body, string[] combat,
        string[] behavior)
    {
        scalar[0] = TokenInt(enemy.key);
        scalar[1] = TokenString(enemy.name);
        scalar[2] = TokenInt(enemy.wireId);
        scalar[3] = TokenBool(enemy.present);
        scalar[4] = TokenBool(enemy.activeInHierarchy);
        scalar[5] = TokenString(enemy.actorName);
        scalar[6] = TokenString(enemy.actorType);
        scalar[7] = TokenString(enemy.guid);
        scalar[8] = TokenString(enemy.displayName);
        scalar[9] = TokenInt(enemy.floor);
        scalar[10] = TokenInt(enemy.roomX);
        scalar[11] = TokenInt(enemy.roomY);
        scalar[12] = TokenBool(enemy.hasRoom);
        scalar[13] = TokenFloat(enemy.x);
        scalar[14] = TokenFloat(enemy.y);
        scalar[15] = TokenBool(enemy.hasPos);
        scalar[16] = TokenBool(enemy.appearedNow);
        scalar[17] = TokenFloat(enemy.ageSeconds);
        scalar[18] = TokenInt(enemy.poses);
        scalar[19] = TokenFloat(enemy.lastPoseSeconds);
        body[0] = TokenBool(enemy.body.present);
        body[1] = TokenString(enemy.body.animator);
        body[2] = TokenString(enemy.body.clip);
        body[3] = TokenInt(enemy.body.frame);
        body[4] = TokenBool(enemy.body.flipX);
        body[5] = TokenBool(enemy.body.visible);
        body[6] = TokenInt(enemy.body.spriteId);
        body[7] = TokenString(enemy.body.spriteName);
        body[8] = TokenInt(enemy.body.clipIndex);
        body[9] = TokenInt(enemy.body.clipFrame);
        body[10] = TokenBool(enemy.body.enabled);
        body[11] = TokenBool(enemy.body.activeInHierarchy);
        combat[0] = TokenFloat(enemy.health);
        combat[1] = TokenFloat(enemy.maxHealth);
        combat[2] = TokenBool(enemy.boss);
        combat[3] = TokenBool(enemy.dead);
        combat[4] = TokenBool(enemy.vulnerable);
        combat[5] = TokenBool(enemy.targetable);
        combat[6] = TokenBool(enemy.gone);
        combat[7] = TokenBool(enemy.hittable);
        combat[8] = TokenBool(enemy.stateVisible);
        combat[9] = TokenBool(enemy.inactive);
        behavior[0] = TokenInt(enemy.phase);
        behavior[1] = TokenString(enemy.behavior);
        behavior[2] = TokenBool(enemy.stunned);
    }

    private ActorState BuildActorState(ActorSample actor)
    {
        ActorState state = new ActorState();
        state.scalar = new string[ActorScalarFields.Length];
        state.body = new string[BodyFields.Length];
        state.gun = new string[GunFields.Length];
        ActorTokens(actor, state.scalar, state.body, state.gun);
        return state;
    }

    private EnemyState BuildEnemyState(EnemySample enemy)
    {
        EnemyState state = new EnemyState();
        state.scalar = new string[EnemyScalarFields.Length];
        state.body = new string[EnemyBodyFields.Length];
        state.combat = new string[CombatFields.Length];
        state.behavior = new string[BehaviorFields.Length];
        EnemyTokens(enemy, state.scalar, state.body, state.combat, state.behavior);
        return state;
    }

    private static bool SameTokens(string[] previous, string[] current, int index)
    {
        return previous != null && string.Equals(previous[index], current[index], StringComparison.Ordinal);
    }

    private static void WriteChangedGroup(JsonBuilder builder, string name, string[] fields,
        string[] previous, string[] current, ref bool changed)
    {
        int first = -1;
        for (int i = 0; i < fields.Length; i++)
        {
            if (SameTokens(previous, current, i)) continue;
            first = i;
            break;
        }
        if (first < 0) return;
        builder.Name(name);
        builder.OpenObject();
        for (int i = 0; i < fields.Length; i++)
        {
            if (SameTokens(previous, current, i)) continue;
            builder.Name(fields[i]);
            builder.Raw(current[i]);
        }
        builder.CloseObject();
        changed = true;
    }

    private void WriteActorDelta(JsonBuilder builder, ActorSample actor, ActorState previous,
        ActorState next)
    {
        next.scalar = new string[ActorScalarFields.Length];
        next.body = new string[BodyFields.Length];
        next.gun = new string[GunFields.Length];
        ActorTokens(actor, next.scalar, next.body, next.gun);
        builder.OpenObject();
        // Identity is always written: a reader aligns rows without replaying unchanged values.
        builder.Name("role"); builder.Raw(next.scalar[0]);
        builder.Name("slot"); builder.Raw(next.scalar[1]);
        builder.Name("key"); builder.Raw(next.scalar[2]);
        bool changed = false;
        for (int i = 3; i < ActorScalarFields.Length; i++)
        {
            if (SameTokens(previous.scalar, next.scalar, i)) continue;
            builder.Name(ActorScalarFields[i]); builder.Raw(next.scalar[i]);
            changed = true;
        }
        WriteChangedGroup(builder, "body", BodyFields, previous.body, next.body, ref changed);
        WriteChangedGroup(builder, "gun", GunFields, previous.gun, next.gun, ref changed);
        if (!changed)
        {
            builder.Name("unchanged"); builder.Bool(true);
        }
        builder.CloseObject();
    }

    private void WriteEnemyDelta(JsonBuilder builder, EnemySample enemy, EnemyState previous,
        EnemyState next)
    {
        next.scalar = new string[EnemyScalarFields.Length];
        next.body = new string[EnemyBodyFields.Length];
        next.combat = new string[CombatFields.Length];
        next.behavior = new string[BehaviorFields.Length];
        EnemyTokens(enemy, next.scalar, next.body, next.combat, next.behavior);
        builder.OpenObject();
        builder.Name("key"); builder.Raw(next.scalar[0]);
        bool changed = false;
        for (int i = 1; i < EnemyScalarFields.Length; i++)
        {
            if (SameTokens(previous.scalar, next.scalar, i)) continue;
            builder.Name(EnemyScalarFields[i]); builder.Raw(next.scalar[i]);
            changed = true;
        }
        WriteChangedGroup(builder, "body", EnemyBodyFields, previous.body, next.body, ref changed);
        WriteChangedGroup(builder, "combat", CombatFields, previous.combat, next.combat, ref changed);
        WriteChangedGroup(builder, "behavior", BehaviorFields, previous.behavior, next.behavior,
            ref changed);
        if (!changed)
        {
            builder.Name("unchanged"); builder.Bool(true);
        }
        builder.CloseObject();
    }

    private string BuildJson()
    {
        current = this;
        try
        {
            // Every channel is built into its own fragment with its own hard quota first; only then
            // are the fragments assembled.  The old writer checked one global length while appending,
            // so the samples array could consume the document and the event arrays were written as [].
            ComputeBudgets();
            string samplesFragment = BuildSamplesFragment();
            string vfxFragment = BuildEventFragment(vfxRows, ChannelVfx);
            string vfxPoolFragment = BuildEventFragment(vfxPoolRows, ChannelPool);
            string soundFragment = BuildEventFragment(soundRows, ChannelSound);
            string enemyVfxFragment = BuildEventFragment(enemyVfxRows, ChannelEnemyVfx);
            string enemyVfxPoolFragment = BuildEventFragment(enemyVfxPoolRows, ChannelEnemyPool);
            string enemySoundFragment = BuildEventFragment(enemySoundRows, ChannelEnemySound);
            string lifecycleFragment = BuildLifecycleFragment();
            string countsFragment = BuildCountsFragment();
            eventRowsOmittedByBytes = (int)(channelRowsOmittedByBytes[ChannelVfx]
                + channelRowsOmittedByBytes[ChannelPool]
                + channelRowsOmittedByBytes[ChannelSound]
                + channelRowsOmittedByBytes[ChannelEnemyVfx]
                + channelRowsOmittedByBytes[ChannelEnemyPool]
                + channelRowsOmittedByBytes[ChannelEnemySound]);

            JsonBuilder builder = new JsonBuilder();
            builder.OpenObject();
            builder.Name("schema"); builder.Integer(2);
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
            builder.Name("sampleEncoding"); WriteSampleEncoding(builder);
            builder.Name("attribution"); WriteAttribution(builder);
            builder.Name("counters"); WriteCounters(builder);
            builder.Name("samples"); builder.Raw(samplesFragment);
            builder.Name("events"); builder.OpenObject();
            builder.Name("vfx"); builder.Raw(vfxFragment);
            builder.Name("vfxPools"); builder.Raw(vfxPoolFragment);
            builder.Name("sound"); builder.Raw(soundFragment);
            builder.Name("enemyVfx"); builder.Raw(enemyVfxFragment);
            builder.Name("enemyVfxPools"); builder.Raw(enemyVfxPoolFragment);
            builder.Name("enemySound"); builder.Raw(enemySoundFragment);
            builder.CloseObject();
            builder.Name("enemyLifecycle"); builder.Raw(lifecycleFragment);
            builder.Name("counts"); builder.Raw(countsFragment);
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

    // Split maxBytes into the explicit shares.  samples and the seven event channels may not borrow
    // from each other; the reserve is what remains for header/counters/counts/bounds.  For small
    // documents a metadata floor is taken from the samples share first (and only from the event
    // share if samples alone cannot cover it).
    private void ComputeBudgets()
    {
        long maxBytes = options.maxBytes;
        sampleBudgetBytes = maxBytes * options.sampleBudgetPercent / 100;
        eventBudgetBytes = maxBytes * options.eventBudgetPercent / 100;
        reserveBudgetBytes = maxBytes - sampleBudgetBytes - eventBudgetBytes;
        if (reserveBudgetBytes < TailReserveBytes)
        {
            long need = TailReserveBytes - reserveBudgetBytes;
            long take = Math.Min(need, sampleBudgetBytes);
            sampleBudgetBytes -= take;
            need -= take;
            if (need > 0) eventBudgetBytes = Math.Max(0, eventBudgetBytes - Math.Min(need, eventBudgetBytes));
            reserveBudgetBytes = maxBytes - sampleBudgetBytes - eventBudgetBytes;
        }
        countsBudgetBytes = reserveBudgetBytes * 3 / 4;
        long share = eventBudgetBytes / ChannelCount;
        for (int i = 0; i < ChannelCount; i++) channelBudgetBytes[i] = share;
        long remainder = eventBudgetBytes - share * ChannelCount;
        for (int i = 0; i < remainder && i < ChannelCount; i++) channelBudgetBytes[i]++;
    }

    private string BuildSamplesFragment()
    {
        JsonBuilder builder = new JsonBuilder();
        builder.OpenArray();
        SampleState previous = null;
        int written = 0;
        for (; written < samples.Count; written++)
        {
            JsonBuilder row = new JsonBuilder();
            SampleState next = new SampleState();
            if (previous == null) WriteSampleFull(row, samples[written], next);
            else WriteSampleDelta(row, samples[written], previous, next);
            // +2 is the separating comma plus the array's closing bracket, both charged here so
            // usedBytes can never exceed the channel's hard quota.
            if (builder.Bytes + row.Bytes + 2 > sampleBudgetBytes) break;
            builder.Raw(row.ToString());
            previous = next;
        }
        samplesWritten = written;
        samplesOmittedByBytes = samples.Count - written;
        enemyRowsOmittedByBytes = 0;
        for (int i = written; i < samples.Count; i++)
            enemyRowsOmittedByBytes += samples[i].enemies.Count;
        builder.CloseArray();
        samplesUsedBytes = builder.Bytes;
        return builder.ToString();
    }

    private void WriteSampleFull(JsonBuilder builder, SampleRow row, SampleState state)
    {
        builder.OpenObject();
        builder.Name("second"); builder.Integer(row.second);
        builder.Name("at"); builder.Number(row.at);
        builder.Name("frame"); builder.Integer(row.frame);
        builder.Name("local");
        if (row.local == null) builder.Null();
        else
        {
            WriteActor(builder, row.local);
            state.local = BuildActorState(row.local);
        }
        builder.Name("remotes"); builder.OpenArray();
        for (int r = 0; r < row.remotes.Count; r++)
        {
            WriteActor(builder, row.remotes[r]);
            state.remotes[row.remotes[r].key] = BuildActorState(row.remotes[r]);
        }
        builder.CloseArray();
        builder.Name("enemies"); builder.OpenArray();
        for (int e = 0; e < row.enemies.Count; e++)
        {
            WriteEnemy(builder, row.enemies[e], false);
            state.enemies[row.enemies[e].key] = BuildEnemyState(row.enemies[e]);
        }
        builder.CloseArray();
        builder.Name("enemiesTotal"); builder.Integer(row.enemiesTotal);
        builder.CloseObject();
    }

    private void WriteSampleDelta(JsonBuilder builder, SampleRow row, SampleState previous,
        SampleState next)
    {
        builder.OpenObject();
        builder.Name("second"); builder.Integer(row.second);
        builder.Name("at"); builder.Number(row.at);
        builder.Name("frame"); builder.Integer(row.frame);
        builder.Name("local");
        if (row.local == null) builder.Null();
        else if (previous.local == null)
        {
            WriteActor(builder, row.local);
            next.local = BuildActorState(row.local);
        }
        else
        {
            next.local = new ActorState();
            WriteActorDelta(builder, row.local, previous.local, next.local);
        }
        builder.Name("remotes"); builder.OpenArray();
        for (int r = 0; r < row.remotes.Count; r++)
        {
            ActorSample remote = row.remotes[r];
            ActorState prior;
            if (previous.remotes.TryGetValue(remote.key, out prior))
            {
                ActorState state = new ActorState();
                WriteActorDelta(builder, remote, prior, state);
                next.remotes[remote.key] = state;
            }
            else
            {
                WriteActor(builder, remote);
                next.remotes[remote.key] = BuildActorState(remote);
            }
        }
        builder.CloseArray();
        WriteRemovedKeys(builder, "remotesRemoved", previous.remotes.Keys, next.remotes);
        builder.Name("enemies"); builder.OpenArray();
        for (int e = 0; e < row.enemies.Count; e++)
        {
            EnemySample enemy = row.enemies[e];
            EnemyState prior;
            if (previous.enemies.TryGetValue(enemy.key, out prior))
            {
                EnemyState state = new EnemyState();
                WriteEnemyDelta(builder, enemy, prior, state);
                next.enemies[enemy.key] = state;
            }
            else
            {
                WriteEnemy(builder, enemy, true);
                next.enemies[enemy.key] = BuildEnemyState(enemy);
            }
        }
        builder.CloseArray();
        WriteRemovedKeys(builder, "removed", previous.enemies.Keys, next.enemies);
        builder.Name("enemiesTotal"); builder.Integer(row.enemiesTotal);
        builder.CloseObject();
    }

    private static void WriteRemovedKeys<T>(JsonBuilder builder, string name,
        Dictionary<int, T>.KeyCollection previous, Dictionary<int, T> current)
    {
        List<int> removed = null;
        foreach (int key in previous)
        {
            if (current.ContainsKey(key)) continue;
            if (removed == null) removed = new List<int>();
            removed.Add(key);
        }
        if (removed == null) return;
        removed.Sort();
        builder.Name(name);
        builder.OpenArray();
        for (int i = 0; i < removed.Count; i++) builder.Integer(removed[i]);
        builder.CloseArray();
    }

    private string BuildEventFragment(List<EventRow> rows, int channel)
    {
        JsonBuilder builder = new JsonBuilder();
        builder.OpenArray();
        int written = 0;
        for (; written < rows.Count; written++)
        {
            JsonBuilder row = new JsonBuilder();
            WriteEventRow(row, rows[written]);
            if (builder.Bytes + row.Bytes + 2 > channelBudgetBytes[channel]) break;
            builder.Raw(row.ToString());
        }
        channelRowsWritten[channel] = written;
        channelRowsOmittedByBytes[channel] = rows.Count - written;
        builder.CloseArray();
        channelUsedBytes[channel] = builder.Bytes;
        return builder.ToString();
    }

    private void WriteEventRow(JsonBuilder builder, EventRow row)
    {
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
    }

    private string BuildLifecycleFragment()
    {
        JsonBuilder builder = new JsonBuilder();
        builder.OpenArray();
        int written = 0;
        for (; written < enemyLifecycle.Count; written++)
        {
            LifecycleRow entry = enemyLifecycle[written];
            JsonBuilder row = new JsonBuilder();
            row.OpenObject();
            row.Name("key"); row.Integer(entry.key);
            row.Name("name"); row.String(Bound(entry.name));
            row.Name("event"); row.String(entry.kind);
            row.Name("second"); row.Integer(entry.second);
            row.Name("at"); row.Number(entry.at);
            row.CloseObject();
            if (builder.Bytes + row.Bytes + 2 > channelBudgetBytes[ChannelLifecycle]) break;
            builder.Raw(row.ToString());
        }
        channelRowsWritten[ChannelLifecycle] = written;
        channelRowsOmittedByBytes[ChannelLifecycle] = enemyLifecycle.Count - written;
        enemyLifecycleOmittedByBytes = (int)(enemyLifecycle.Count - written);
        builder.CloseArray();
        channelUsedBytes[ChannelLifecycle] = builder.Bytes;
        return builder.ToString();
    }

    private void WriteSampleEncoding(JsonBuilder builder)
    {
        builder.OpenObject();
        builder.Name("version"); builder.Integer(2);
        builder.Name("mode"); builder.String("delta");
        builder.Name("base"); builder.String("sample 0 is a full row; later samples carry only fields that changed");
        builder.Name("unchanged"); builder.String("unchanged");
        builder.Name("added"); builder.String("added");
        builder.Name("removed"); builder.String("removed");
        builder.Name("remotesRemoved"); builder.String("remotesRemoved");
        builder.Name("alignment");
        builder.String("remotes by slot and key, enemies by key; keys missing from a sample are listed in removed/remotesRemoved");
        builder.Name("fields"); builder.OpenObject();
        WriteFieldList(builder, "sample", SampleFields);
        WriteFieldList(builder, "actor", ActorScalarFields);
        WriteFieldList(builder, "actorBody", BodyFields);
        WriteFieldList(builder, "actorGun", GunFields);
        WriteFieldList(builder, "enemy", EnemyScalarFields);
        WriteFieldList(builder, "enemyBody", EnemyBodyFields);
        WriteFieldList(builder, "combat", CombatFields);
        WriteFieldList(builder, "behavior", BehaviorFields);
        builder.CloseObject();
        builder.CloseObject();
    }

    private static void WriteFieldList(JsonBuilder builder, string name, string[] fields)
    {
        builder.Name(name);
        builder.OpenArray();
        for (int i = 0; i < fields.Length; i++) builder.String(fields[i]);
        builder.CloseArray();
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

        // Explicit byte partition (#237): every channel reports its own hard quota, actual use,
        // rows refused by its row cap and rows held in memory but omitted by its byte quota.
        builder.Name("sampleBudgetPercent"); builder.Integer(options.sampleBudgetPercent);
        builder.Name("eventBudgetPercent"); builder.Integer(options.eventBudgetPercent);
        builder.Name("sampleBudgetBytes"); builder.Integer(sampleBudgetBytes);
        builder.Name("eventBudgetBytes"); builder.Integer(eventBudgetBytes);
        builder.Name("reserveBudgetBytes"); builder.Integer(reserveBudgetBytes);
        builder.Name("countsBudgetBytes"); builder.Integer(countsBudgetBytes);
        builder.Name("samplesUsedBytes"); builder.Integer(samplesUsedBytes);
        builder.Name("countsUsedBytes"); builder.Integer(countsUsedBytes);
        builder.Name("channels"); builder.OpenObject();
        WriteChannelBounds(builder, "samples", sampleBudgetBytes, samplesUsedBytes, samplesWritten,
            0, samplesOmittedByBytes, options.sampleBudgetPercent);
        WriteChannelBounds(builder, "vfx", channelBudgetBytes[ChannelVfx], channelUsedBytes[ChannelVfx],
            channelRowsWritten[ChannelVfx], vfxDropped, channelRowsOmittedByBytes[ChannelVfx],
            EventChannelPercent());
        WriteChannelBounds(builder, "vfxPools", channelBudgetBytes[ChannelPool], channelUsedBytes[ChannelPool],
            channelRowsWritten[ChannelPool], vfxPoolDropped, channelRowsOmittedByBytes[ChannelPool],
            EventChannelPercent());
        WriteChannelBounds(builder, "sound", channelBudgetBytes[ChannelSound], channelUsedBytes[ChannelSound],
            channelRowsWritten[ChannelSound], soundDropped, channelRowsOmittedByBytes[ChannelSound],
            EventChannelPercent());
        WriteChannelBounds(builder, "enemyVfx", channelBudgetBytes[ChannelEnemyVfx], channelUsedBytes[ChannelEnemyVfx],
            channelRowsWritten[ChannelEnemyVfx], enemyVfxDropped, channelRowsOmittedByBytes[ChannelEnemyVfx],
            EventChannelPercent());
        WriteChannelBounds(builder, "enemyVfxPools", channelBudgetBytes[ChannelEnemyPool], channelUsedBytes[ChannelEnemyPool],
            channelRowsWritten[ChannelEnemyPool], enemyVfxPoolDropped, channelRowsOmittedByBytes[ChannelEnemyPool],
            EventChannelPercent());
        WriteChannelBounds(builder, "enemySound", channelBudgetBytes[ChannelEnemySound], channelUsedBytes[ChannelEnemySound],
            channelRowsWritten[ChannelEnemySound], enemySoundDropped, channelRowsOmittedByBytes[ChannelEnemySound],
            EventChannelPercent());
        WriteChannelBounds(builder, "enemyLifecycle", channelBudgetBytes[ChannelLifecycle], channelUsedBytes[ChannelLifecycle],
            channelRowsWritten[ChannelLifecycle], enemyLifecycleDropped,
            channelRowsOmittedByBytes[ChannelLifecycle], EventChannelPercent());
        builder.CloseObject();
        builder.Name("channelNote");
        builder.String("usedBytes is the UTF-8 size of that channel's JSON array; quotas are hard and never borrow from each other");
        builder.CloseObject();
    }

    private float EventChannelPercent()
    {
        return options.eventBudgetPercent / (float)ChannelCount;
    }

    private void WriteChannelBounds(JsonBuilder builder, string name, long budgetBytes, long usedBytes,
        long rows, long rowsDropped, long omittedByBytes, float budgetPercent)
    {
        builder.Name(name); builder.OpenObject();
        builder.Name("budgetPercent"); builder.Number(budgetPercent);
        builder.Name("budgetBytes"); builder.Integer(budgetBytes);
        builder.Name("usedBytes"); builder.Integer(usedBytes);
        builder.Name("rows"); builder.Integer(rows);
        builder.Name("rowsDropped"); builder.Integer(rowsDropped);
        builder.Name("omittedByBytes"); builder.Integer(omittedByBytes);
        builder.Name("withinBudget"); builder.Bool(usedBytes <= budgetBytes);
        builder.CloseObject();
    }

    private void WriteAttribution(JsonBuilder builder)
    {
        builder.OpenObject();
        builder.Name("rule");
        builder.String("owner tag/emitter ancestor name prefix, else nearest of the live local and remote positions refreshed every Tick");
        builder.Name("remoteNamePrefixes"); builder.OpenArray();
        builder.String("EtgmGhost_slot"); builder.String("EtgmRemoteGun_");
        builder.CloseArray();
        builder.Name("relayedNamePrefixes"); builder.OpenArray();
        builder.String(RemoteAudioPrefix);
        builder.CloseArray();
        builder.Name("localNamePrefixes"); builder.OpenArray();
        builder.String("local"); builder.String("local:");
        builder.CloseArray();
        builder.Name("remoteLabels"); builder.OpenArray();
        builder.String("remote"); builder.String("remote-near");
        builder.CloseArray();
        builder.Name("relayedLabel"); builder.String("relayed");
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
    private void WriteEnemy(JsonBuilder builder, EnemySample enemy, bool added)
    {
        builder.OpenObject();
        builder.Name("key"); builder.Integer(enemy.key);
        // added=true marks a key that did not exist in the previous sample; the whole row is written
        // because there is no prior value to carry forward.
        if (added) { builder.Name("added"); builder.Bool(true); }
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

    // Counts are metadata, not a row channel: they are built into their own fragment with a quota
    // carved out of the reserve (3/4 of it), and a table that no longer fits is truncated entry by
    // entry and counted in countsOmittedByBytes instead of being allowed to push the document over
    // maxBytes.  The row channels are unaffected either way.
    private string BuildCountsFragment()
    {
        JsonBuilder builder = new JsonBuilder();
        builder.OpenObject();
        long budget = Math.Max(0, countsBudgetBytes - 256);
        long omitted = 0;
        WriteNameTable(builder, "vfxByPrefab", vfxByName, vfxRemoteByName, budget, ref omitted);
        WriteNameTable(builder, "vfxPoolsByPrefab", poolByName, poolRemoteByName, budget, ref omitted);
        WriteNameTable(builder, "soundByEvent", soundByName, soundRemoteByName, budget, ref omitted);
        WriteEnemyNameTable(builder, "enemyVfxByPrefab", enemyVfxByName, budget, ref omitted);
        WriteEnemyNameTable(builder, "enemyVfxPoolsByPrefab", enemyVfxPoolByName, budget, ref omitted);
        WriteEnemyNameTable(builder, "enemySoundByEvent", enemySoundByName, budget, ref omitted);
        WriteEnemyKeyTable(builder, "enemyEventsByKey", budget, ref omitted);
        builder.Name("byOwner"); builder.OpenArray();
        List<string> owners = new List<string>(ownerCounts.Keys);
        owners.Sort(StringComparer.Ordinal);
        for (int i = 0; i < owners.Count; i++)
        {
            JsonBuilder row = new JsonBuilder();
            row.OpenObject();
            row.Name("name"); row.String(Bound(owners[i]));
            row.Name("count"); row.Integer(ownerCounts[owners[i]]);
            row.CloseObject();
            if (!TryAppendEntry(builder, row, budget))
            {
                omitted += owners.Count - i;
                break;
            }
        }
        builder.CloseArray();
        builder.CloseObject();
        countsOmittedByBytes = (int)omitted;
        countsUsedBytes = builder.Bytes;
        return builder.ToString();
    }

    private static bool TryAppendEntry(JsonBuilder builder, JsonBuilder entry, long budget)
    {
        if (builder.Bytes + entry.Bytes + 1 > budget) return false;
        builder.Raw(entry.ToString());
        return true;
    }

    private void WriteEnemyNameTable(JsonBuilder builder, string name, Dictionary<string, int> table,
        long budget, ref long omitted)
    {
        builder.Name(name); builder.OpenArray();
        List<string> names = new List<string>(table.Keys);
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            JsonBuilder row = new JsonBuilder();
            row.OpenObject();
            row.Name("name"); row.String(Bound(names[i]));
            row.Name("count"); row.Integer(table[names[i]]);
            row.CloseObject();
            if (!TryAppendEntry(builder, row, budget))
            {
                omitted += names.Count - i;
                break;
            }
        }
        builder.CloseArray();
    }

    private void WriteEnemyKeyTable(JsonBuilder builder, string name, long budget, ref long omitted)
    {
        builder.Name(name); builder.OpenArray();
        List<int> keys = new List<int>(enemyKeysSeen);
        keys.Sort();
        for (int i = 0; i < keys.Count; i++)
        {
            int key = keys[i];
            int vfx, pools, sound;
            enemyVfxByKey.TryGetValue(key, out vfx);
            enemyVfxPoolByKey.TryGetValue(key, out pools);
            enemySoundByKey.TryGetValue(key, out sound);
            JsonBuilder row = new JsonBuilder();
            row.OpenObject();
            row.Name("enemy"); row.Integer(key);
            row.Name("name"); row.String(EnemyNamePrefix + key.ToString(CultureInfo.InvariantCulture));
            row.Name("vfx"); row.Integer(vfx);
            row.Name("vfxPools"); row.Integer(pools);
            row.Name("sound"); row.Integer(sound);
            row.Name("total"); row.Integer(vfx + pools + sound);
            row.CloseObject();
            if (!TryAppendEntry(builder, row, budget))
            {
                omitted += keys.Count - i;
                break;
            }
        }
        builder.CloseArray();
    }

    private void WriteNameTable(JsonBuilder builder, string name, Dictionary<string, int> all,
        Dictionary<string, int> remote, long budget, ref long omitted)
    {
        builder.Name(name); builder.OpenArray();
        List<string> names = new List<string>(all.Keys);
        names.Sort(StringComparer.Ordinal);
        for (int i = 0; i < names.Count; i++)
        {
            int remoteCount;
            remote.TryGetValue(names[i], out remoteCount);
            JsonBuilder row = new JsonBuilder();
            row.OpenObject();
            row.Name("name"); row.String(Bound(names[i]));
            row.Name("count"); row.Integer(all[names[i]]);
            row.Name("remote"); row.Integer(remoteCount);
            row.CloseObject();
            if (!TryAppendEntry(builder, row, budget))
            {
                omitted += names.Count - i;
                break;
            }
        }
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
        "VFX/audio ownership is a name-prefix, owner-tag or live-distance hint, not a native owner id; raw x/y and sampled positions are kept for re-derivation",
        "sampling is one row per sampleIntervalSeconds; events between samples are counted globally and rows carry their own timestamps",
        "numeric AkSoundEngine.PostEvent(uint, ...) overloads have no reverse event-name lookup; they are hooked and recorded as id:<n>, so timing and owner are usable but the Wwise event name is not",
        "samples are delta encoded (schema 2): sample 0 is a full row, later samples omit unchanged fields; sampleEncoding.fields keeps every field definition and removed/remotesRemoved list disappeared keys",
        "byte quotas are hard per channel: samples 55%, the seven event channels share 40%, the remaining 5% is reserve for header/counters/counts/bounds; unused bytes are not reallocated",
        "the receiver builds no Gun/Wwise emitter for EtgmRemoteGun_<slot>, so remote teammate firing audio is observable only if the game emits it from the ghost body (EtgmGhost_slot<key>); in the captured runs Play_WPN_gun_shot_01 had remote=0, so a real remote-gunshot PostEvent is not yet proven",
        "EtgmAudio_ rows are labelled relayed, not remote: that emitter replays the host's enemy/companion animation audio (AuthoredAudioSourceActor), not a teammate's own sound",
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
        // Exact UTF-8 byte count of everything appended so far.  The budget is in bytes, while a
        // StringBuilder is in UTF-16 chars; without this counter a non-ASCII event name could make
        // usedBytes under-report and let a channel pass its hard quota.
        private long bytes;

        public int Length { get { return text.Length; } }
        public long Bytes { get { return bytes; } }

        public override string ToString()
        {
            return text.ToString();
        }

        private void AppendChar(char value)
        {
            text.Append(value);
            bytes++;
        }

        private void AppendAscii(string value)
        {
            text.Append(value);
            bytes += value.Length;
        }

        private void AppendEscapedValue(string value)
        {
            int before = text.Length;
            AppendEscaped(text, value ?? "");
            bytes += Encoding.UTF8.GetByteCount(text.ToString(before, text.Length - before));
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
            if (hasItems[index]) AppendChar(',');
            else hasItems[index] = true;
        }

        public void OpenObject()
        {
            BeforeValue();
            AppendChar('{');
            hasItems.Add(false);
        }

        public void CloseObject()
        {
            AppendChar('}');
            hasItems.RemoveAt(hasItems.Count - 1);
        }

        public void OpenArray()
        {
            BeforeValue();
            AppendChar('[');
            hasItems.Add(false);
        }

        public void CloseArray()
        {
            AppendChar(']');
            hasItems.RemoveAt(hasItems.Count - 1);
        }

        public void Name(string name)
        {
            BeforeValue();
            AppendEscapedValue(name);
            AppendChar(':');
            afterName = true;
        }

        public void String(string value)
        {
            BeforeValue();
            AppendEscapedValue(value);
        }

        // Pre-encoded JSON token (used by the delta encoder, whose tokens are produced by the same
        // escaping rules).  It is appended verbatim and counted in UTF-8 bytes.
        public void Raw(string value)
        {
            BeforeValue();
            text.Append(value);
            bytes += Encoding.UTF8.GetByteCount(value);
        }

        public void Integer(long value)
        {
            BeforeValue();
            AppendAscii(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Number(float value)
        {
            BeforeValue();
            if (float.IsNaN(value) || float.IsInfinity(value)) AppendChar('0');
            else AppendAscii(value.ToString("0.######", CultureInfo.InvariantCulture));
        }

        public void Bool(bool value)
        {
            BeforeValue();
            AppendAscii(value ? "true" : "false");
        }

        public void Null()
        {
            BeforeValue();
            AppendAscii("null");
        }

        internal static void AppendEscaped(StringBuilder builder, string value)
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
