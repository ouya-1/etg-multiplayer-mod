// lane #297-a1 shared snapshot/receipt DTO v1 (tests-only).
// Owner: lane 297-a1 (hephaestus-297-a1). #298 reads this file only; do not edit it from #298 lanes.
// Self-written from this repository's own fixture shapes and vanilla API names only. No code, binary
// or resource from ETG-Gameplay-Dashboard (GPL-3.0-only) is copied or loaded.
//
// Contract: docs/current/issue297-fixture-v1-contract-20261024.md (schema=1).
// Hard rules baked into the shape:
//   cameraView must be "room" for this lane's runs (runner/analyzer enforce it);
//   productAcceptance is a constant false (a fixture observation is never product acceptance);
//   uncovered[] is mandatory (empty only when every item was actually covered);
//   inputRestored is "NA" with an explicit note because this fixture injects no input.
// Versioning: v1 is frozen. Fields may be added; changing a field's meaning requires schema=2 and
// agreement with the #298 lane and sisyphus.
using System;
using System.Collections.Generic;

namespace EtgMultiplayer.Tests
{
    [Serializable]
    public sealed class RoomSnapshotV1
    {
        public int schema = 1;
        public string lane = "297-a1";
        public int issue;
        public string runId;
        public string suiteRunId;
        public string caseId;
        public int repeatIndex;
        public string mode;
        public RoomScopeV1 room = new RoomScopeV1();
        public CameraScopeV1 camera = new CameraScopeV1();
        public EntryScopeV1 entry = new EntryScopeV1();
        public List<EnemySnapshotV1> enemies = new List<EnemySnapshotV1>();
        public List<DecorationSnapshotV1> decorations = new List<DecorationSnapshotV1>();
        public BossIntroSnapshotV1 boss = new BossIntroSnapshotV1();
    }

    [Serializable]
    public sealed class RoomScopeV1
    {
        public string name;
        public string guid;
        public string category;
        public int baseX;
        public int baseY;
        public int width;
        public int height;
        public bool procedural;
        public bool visibilityCurrent;
        public string visibility;
    }

    [Serializable]
    public sealed class CameraScopeV1
    {
        public string view;
        public float zoom;
        public float width;
        public float height;
    }

    [Serializable]
    public sealed class EntryScopeV1
    {
        public int frame;
        public float seconds;
        public string phase;
    }

    [Serializable]
    public sealed class EnemySnapshotV1
    {
        public int slot;
        public string enemyGuid;
        public string name;
        public int cellX;
        public int cellY;
        public float posX;
        public float posY;
        public float health;
        public float maxHealth;
        public string spawnGroup;
        public int wave;
        public string phase;              // enter | combat | exit
        public int spawnFrame;            // frame the fixture spawned it (respawn path), else -1
        public int firstSeenFrame;        // first frame this slot was captured in the current round
        public string clip;
        public bool rendererEnabled;
        public List<string> vfx = new List<string>();   // child ParticleSystem/tk2dSprite object names only
    }

    [Serializable]
    public sealed class DecorationSnapshotV1
    {
        public string kind;               // Door | FlippableCover | MinorBreakable | TallGrassPatch | DecalObject | Light | Other
        public string name;
        public int cellX;
        public int cellY;
        public float posX;
        public float posY;
        public bool present;
        public bool visible;
        public bool broken;
        public string materialState;      // object-level state only (door open/locked, light intensity, ...)
        public string note;
    }

    [Serializable]
    public sealed class BossIntroSnapshotV1
    {
        public string introDoer;          // GenericIntroDoer | none (GatlingGullIntroDoer is #298 UNCOVERED)
        public List<string> phases = new List<string>();
        public List<int> phaseFrames = new List<int>();
        public List<string> clips = new List<string>();
        public List<string> musicEvents = new List<string>();
        public bool bossCardSeen;
        public string skipPath;           // off | on | mid (fixture-side instrumented, never product acceptance)
    }

    [Serializable]
    public sealed class SnapshotRefV1
    {
        public string path;
        public string sha256;
        public string kind;               // baseline | after-rewind | after-respawn | intro | snapshot
    }

    [Serializable]
    public sealed class SnapshotDiffV1
    {
        public string item;
        public string expected;
        public string observed;
        public bool equal;
        public string reason;
    }

    [Serializable]
    public sealed class NegativeControlV1
    {
        public string name;
        public bool passed;
        public string detail;
    }

    [Serializable]
    public sealed class ExternalMonitoringV1
    {
        public string tool = "none";      // none | Very Sleepy | WPR | MonoProfiler
        public bool attached;
        public bool startedBeforeTargetFrame;
        public float durationSeconds;
        public int samples;
        public int coverageFrames;
        public bool covered;
        public string note = "offline; native windows must record attach/coverage or emit UNCOVERED(no-coverage)";
    }

    [Serializable]
    public sealed class SnapshotReceiptV1
    {
        public int schema = 1;
        public int issue;
        public string runId;
        public string suiteRunId;
        public string caseId;
        public string action;
        public int repeatIndex;
        public int repeatsRequested;
        public int observeFrames;
        public string status;             // SNAPSHOT_OBSERVED | INVALID(...)
        public string error;
        public string[] argv;
        public string candidateSha256;
        public string fixtureSha256;
        public string deployedSha256;
        public string cameraView;
        public float cameraZoom;
        public string roleMode;           // actor | observer (future two-peer observation)
        public string roleA, roleB;
        public string launchStartUtc, launchEndUtc;
        public float launchSeconds;
        public int windowStartFrame, windowEndFrame, windowFrames;
        public int observationDrops;
        public string inputRestored = "NA";
        public string inputRestoredNote = "fixture-injects-no-input";
        public bool nativeUnityExecution;
        public bool productAcceptance = false;
        public List<SnapshotRefV1> snapshots = new List<SnapshotRefV1>();
        public List<SnapshotDiffV1> diffs = new List<SnapshotDiffV1>();
        public List<NegativeControlV1> negativeControls = new List<NegativeControlV1>();
        public ExternalMonitoringV1 externalMonitoring = new ExternalMonitoringV1();
        public List<string> uncovered = new List<string>();
    }

    [Serializable]
    public sealed class SuiteCaseV1
    {
        public string caseId;
        public string action;
        public int repeatIndex;
        public string status;
        public string receiptPath;
        public string receiptSha256;
        public int snapshotCount;
        public int diffCount;
        public int unequalDiffs;
        public int uncoveredCount;
    }

    [Serializable]
    public sealed class SuiteReceiptV1
    {
        public int schema = 1;
        public string lane = "297-a1";
        public int issue;
        public string suiteRunId;
        public string status;             // SNAPSHOT_OBSERVED | INVALID(...)
        public string error;
        public string[] argv;
        public string mode;
        public string roleMode;
        public string roleA, roleB;
        public string cameraView = "room";
        public string candidateSha256;
        public string fixtureSha256;
        public string deployedSha256;
        public string launchStartUtc, launchEndUtc;
        public float launchSeconds;
        public float wallClockSeconds;
        public int windowStartFrame, windowEndFrame, windowFrames;
        public int repeatsRequested;
        public int observeFrames;
        public string inputRestored = "NA";
        public string inputRestoredNote = "fixture-injects-no-input";
        public bool nativeUnityExecution;
        public bool productAcceptance = false;
        public ExternalMonitoringV1 externalMonitoring = new ExternalMonitoringV1();
        public List<SuiteCaseV1> cases = new List<SuiteCaseV1>();
        public List<string> uncovered = new List<string>();
    }
}
