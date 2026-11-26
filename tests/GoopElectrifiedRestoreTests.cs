using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0f, 1f, 0f); } }
        public static Vector3 operator +(Vector3 first, Vector3 second)
        { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator *(Vector3 vector, float factor)
        { return new Vector3(vector.x * factor, vector.y * factor, vector.z * factor); }
        public Vector3 Quantize(float step) { return this; }
    }

    public static class Random
    {
        public static float value = 0.05f;
        public static float Range(float minimum, float maximum) { return (minimum + maximum) / 2f; }
    }

    public static class Time
    {
        public static float realtimeSinceStartup = 1f;
    }

    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Lerp(float first, float last, float fraction)
        { return first + (last - first) * Math.Max(0f, Math.Min(1f, fraction)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }

    public sealed class ParticleSystem
    {
        public struct EmitParams
        {
            public Vector3 position, velocity;
            public float startSize, startLifetime;
            public int startColor;
            public uint randomSeed;
        }
        public float startSize = 1f;
        public int startColor;
        public int Emitted;
        public void Emit(EmitParams parameters, int count) { Emitted += count; }
    }
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
    public Vector3 ToVector3(float depth) { return new Vector3(x, y, depth); }
}

public sealed partial class GoopDefinition
{
    public bool usesLifespan = true;
    public bool CanBeElectrified, CanBeFrozen, CanBeIgnited, ignitionChangesLifetime;
    public float fadePeriod = 2f, electrifiedTime = 2f, freezeLifespan = 10f, ignitedLifetime = 5f;
    public float lifespan = 10f, lifespanRadialReduction = 3f;
}

public static class GameOptions
{
    public enum GenericHighMedLowOption { VERY_LOW, MEDIUM, HIGH }
}

public static class GameManager
{
    public static class Options
    {
        public static GameOptions.GenericHighMedLowOption ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH;
    }
}

public static class GlobalSparksDoer
{
    public static void DoRandomParticleBurst(int count, Vector3 minimum, Vector3 maximum,
        Vector3 direction, float angle, float speed) { }
}

public partial class DeadlyDeadlyGoopManager
{
    public sealed class GoopPositionData
    {
        public int baseIndex, GoopUpdateBin, hasBeenFrozen, lastSourceID, frameGooped;
        public int NeighborsAsInt, NeighborsAsIntFuckDiagonals;
        public uint elecTriggerSemaphore;
        public bool IsOnFire, IsElectrified, IsFrozen, eternal, selfIgnites, lifespanOverridden;
        public bool HasPlayedFireIntro, HasPlayedFireOutro, unfrozeLastFrame;
        public float remainingLifespan, remainingFireTimer, remainingFreezeTimer, remainingElecTimer;
        public float remainingElectrifiedTime, remainingTimeTilSelfIgnition, totalOnFireTime, totalFrozenTime;
    }

    private readonly Dictionary<IntVector2, GoopPositionData> m_goopedCells =
        new Dictionary<IntVector2, GoopPositionData>();
    private readonly HashSet<IntVector2> m_goopedPositions = new HashSet<IntVector2>();
    private readonly Dictionary<object, object> m_containedActors = new Dictionary<object, object>();
    private readonly bool[,] m_dirtyFlags = new bool[2, 2];
    private bool m_DoGoopSpawnSplashes;
    private readonly ParticleSystem m_fireSystem = new ParticleSystem();
    private readonly ParticleSystem m_elecSystem = new ParticleSystem();
    public GoopDefinition goopDefinition;
    public int ExistingAdds;
    public int Emitted { get { return m_elecSystem.Emitted; } }
    public GoopPositionData Cell(IntVector2 cell) { return m_goopedCells[cell]; }

    public GoopPositionData Seed(IntVector2 cell)
    {
        GoopPositionData data = new GoopPositionData { remainingLifespan = 20f,
            remainingFireTimer = 0.75f, lastSourceID = 31, frameGooped = 100 };
        m_goopedCells.Add(cell, data);
        m_goopedPositions.Add(cell);
        return data;
    }

    public void Electrify(IntVector2 cell) { ElectrifyCell(cell); }
    public void Freeze(IntVector2 cell) { FreezeCell(cell); }
    public void Ignite(IntVector2 cell) { IgniteCell(cell); }
    private void AddGoopedPosition(IntVector2 cell, float fraction, bool suppressSplashes,
        int sourceId, int sourceFrameCount)
    {
        if (!suppressSplashes) throw new InvalidOperationException("Fixture covers splash-suppressed adds only.");
        if (m_goopedCells.ContainsKey(cell))
        {
            ExistingAdds++;
            RefreshExistingCell(cell, fraction, sourceId);
            return;
        }
        m_goopedCells.Add(cell, new GoopPositionData {
            remainingLifespan = goopDefinition.GetLifespan(fraction),
            lastSourceID = sourceId, frameGooped = sourceFrameCount });
        m_goopedPositions.Add(cell);
        SetDirty(cell);
    }
    private void RemoveGoopedPosition(IntVector2 cell) { }
    public static void ForceClearGoopsInCell(IntVector2 cell) { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long goopNativeUnsupported, goopNativeReads, goopUnknownDefinitions;
        private long goopNativeInstalls, goopNativeInstallCells, goopNativeRestoreFails;
        private long goopNativeBlockCells, goopNativeBlockExtras;
        private float goopNativeInstallMsPeak;
        private double goopNativeInstallMsTotal;
        private bool goopNativeInstalling;
        private int goopBaselineUnknownLogged;
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private static int checks, failures;
        private void LogBoth(string text) { Console.WriteLine(text); }
        private void RequestGoopReplay(string reason) { }
        private GoopDefinition GoopDefinitionByIndexForClaim(ushort index)
        { return index < goopDefinitions.Count ? goopDefinitions[index] : null; }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + name);
        }

        private static DeadlyDeadlyGoopManager Manager(bool oil)
        {
            return new DeadlyDeadlyGoopManager { goopDefinition = new GoopDefinition {
                CanBeElectrified = !oil, CanBeFrozen = !oil, CanBeIgnited = oil,
                ignitionChangesLifetime = oil } };
        }

        private GoopCellRecord Capture(DeadlyDeadlyGoopManager source, IntVector2 cell)
        {
            GoopNativeLightCell native;
            Check(GoopNativeTryReadLight(source, cell, out native), "source-cell-captured");
            GoopCellRecord wire = GoopNativeLightToWire(native, 0);
            byte[] bytes = new byte[GoopWire.CellRecordSize];
            GoopWire.EncodeCell(wire, bytes, 0);
            return GoopWire.DecodeCell(bytes, 0);
        }

        private GoopCellRecord CaptureFull(DeadlyDeadlyGoopManager source, IntVector2 cell)
        {
            GoopNativeCell native;
            Check(GoopNativeTryRead(source, cell, out native), "source-cell-full-captured");
            return GoopNativeToWire(native, 0);
        }

        private DeadlyDeadlyGoopManager Restore(GoopCellRecord wire, GoopDefinition definition,
            IntVector2 cell, out DeadlyDeadlyGoopManager.GoopPositionData restored)
        {
            goopDefinitions.Clear();
            goopDefinitions.Add(definition);
            GoopNativeCell native;
            Check(GoopWireCellToNative(wire, out native), "wire-cell-decoded");
            DeadlyDeadlyGoopManager destination = new DeadlyDeadlyGoopManager { goopDefinition = definition };
            Check(RestoreBatch(destination, cell, native) == 1, "actual-restore-batch-installed-cell");
            restored = destination.Cell(cell);
            Check(restored.IsElectrified == ((wire.stateFlags & GoopCellFlags.Electrified) != 0)
                && restored.IsFrozen == ((wire.stateFlags & GoopCellFlags.Frozen) != 0)
                && restored.IsOnFire == ((wire.stateFlags & GoopCellFlags.OnFire) != 0),
                "native-status-flags-preserved");
            Check(restored.remainingElectrifiedTime == wire.electrifiedTime / (float)GoopWire.TicksPerSecond
                && restored.remainingFreezeTimer == wire.freezeTimer / (float)GoopWire.TicksPerSecond
                && restored.remainingFireTimer == wire.fireTimer / (float)GoopWire.TicksPerSecond,
                "independent-effect-timers-preserved");
            Check(restored.remainingLifespan == wire.remainingLife / (float)GoopWire.TicksPerSecond
                && restored.lastSourceID == wire.sourceId && restored.frameGooped == (int)wire.frameGooped,
                "life-and-source-preserved");
            return destination;
        }

        private int RestoreBatch(DeadlyDeadlyGoopManager destination, IntVector2 cell, GoopNativeCell native)
        {
            return GoopNativeRestoreBatch(destination, new List<IntVector2> { cell },
                new List<GoopNativeCell> { native }, true, 0, 0, null, false);
        }

        private void ElectricCase(float sourceAge, bool frozen, IntVector2 cell, string label)
        {
            UnityEngine.Random.value = 0.05f;
            DeadlyDeadlyGoopManager source = Manager(false);
            source.Seed(cell);
            source.Electrify(cell);
            if (sourceAge > 0f) source.TickElectric(cell, sourceAge);
            if (frozen) source.Freeze(cell);
            GoopCellRecord wire = Capture(source, cell);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            DeadlyDeadlyGoopManager destination = Restore(wire, source.goopDefinition, cell, out data);
            float before = data.remainingElectrifiedTime;
            destination.TickElectric(cell, 0.1f);
            bool canEmit = cell.x % 2 == 0 && cell.y % 2 == 0 && before > 0.1f;
            Check(destination.Emitted == (canEmit ? 1 : 0), label + "-native-emission-opportunity");
            Check(Math.Abs(data.remainingElectrifiedTime - Math.Max(0f, before - 0.1f)) < 0.0001f,
                label + "-damage-window-unchanged");
            for (int step = 0; step < 30; step++) destination.TickElectric(cell, 0.1f);
            Check(!data.IsElectrified && data.remainingElectrifiedTime == 0f,
                label + "-native-electric-expiry");
            int endedEmissions = destination.Emitted;
            destination.TickElectric(cell, 1f);
            Check(destination.Emitted == endedEmissions, label + "-no-emission-after-expiry");
            Console.WriteLine("CASE " + label + " remainder=" + before + " emissions=" + endedEmissions);
        }

        private void InactiveCase(bool oil)
        {
            IntVector2 cell = new IntVector2(8, 10);
            DeadlyDeadlyGoopManager source = Manager(oil);
            source.Seed(cell);
            if (oil) source.Ignite(cell); else source.Freeze(cell);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            DeadlyDeadlyGoopManager destination = Restore(Capture(source, cell), source.goopDefinition, cell, out data);
            data.remainingElecTimer = 0.73f;
            GoopNativeCell native;
            Check(GoopWireCellToNative(Capture(source, cell), out native), "inactive-wire-decoded");
            Check(RestoreBatch(destination, cell, native) == 1, "inactive-repeat-restore-batch");
            destination.TickElectric(cell, 0.1f);
            Check(!data.IsElectrified && data.remainingElecTimer == 0f && destination.Emitted == 0,
                oil ? "burning-oil-clears-inactive-cooldown" : "frozen-water-clears-inactive-cooldown");
        }

        private void RandomAndExpiryControls()
        {
            IntVector2 cell = new IntVector2(8, 10);
            DeadlyDeadlyGoopManager source = Manager(false);
            source.Seed(cell);
            source.Electrify(cell);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            DeadlyDeadlyGoopManager destination = Restore(Capture(source, cell), source.goopDefinition, cell, out data);
            UnityEngine.Random.value = 0.5f;
            destination.TickElectric(cell, 0.1f);
            Check(destination.Emitted == 0, "native-random-miss-remains-a-miss");
            float cooldown = data.remainingElecTimer;
            Check(cooldown > 0f && cooldown < data.remainingElectrifiedTime, "native-cooldown-refilled-independently");
            UnityEngine.Random.value = 0.05f;
            destination.TickElectric(cell, cooldown + 0.01f);
            Check(destination.Emitted == 1, "later-native-random-hit-can-emit");
            source.TickElectric(cell, 2f);
            destination = Restore(Capture(source, cell), source.goopDefinition, cell, out data);
            destination.TickElectric(cell, 0.1f);
            Check(!data.IsElectrified && destination.Emitted == 0, "expired-source-stays-inactive");
        }

        private void ReelectrifyExpiredCell()
        {
            const float step = 0.125f;
            UnityEngine.Random.value = 0.05f;
            IntVector2 cell = new IntVector2(8, 10);
            DeadlyDeadlyGoopManager source = Manager(false);
            source.Seed(cell);
            source.Electrify(cell);
            DeadlyDeadlyGoopManager.GoopPositionData data;
            DeadlyDeadlyGoopManager destination = Restore(Capture(source, cell), source.goopDefinition,
                cell, out data);
            for (int tick = 0; tick < (int)(source.goopDefinition.electrifiedTime / step); tick++)
            {
                source.TickElectric(cell, step);
                destination.TickElectric(cell, step);
            }
            float expiredCooldown = data.remainingElecTimer;
            Check(!data.IsElectrified && data.remainingElectrifiedTime == 0f && expiredCooldown > step,
                "expired-cell-retains-positive-native-cooldown");
            source.Electrify(cell);
            GoopNativeCell snapshot;
            Check(GoopWireCellToNative(Capture(source, cell), out snapshot), "reelectrified-wire-decoded");
            int before = destination.Emitted;
            Check(RestoreBatch(destination, cell, snapshot) == 1
                && object.ReferenceEquals(data, destination.Cell(cell)) && destination.ExistingAdds == 1,
                "reelectrifies-same-expired-cell-through-batch");
            Check(data.IsElectrified && data.remainingElectrifiedTime == source.goopDefinition.electrifiedTime,
                "reelectrified-cell-uses-new-duration");
            Check(data.remainingElecTimer == 0f, "reelectrified-cell-clears-expired-cooldown");
            destination.TickElectric(cell, step);
            Check(destination.Emitted == before + 1, "reelectrified-cell-can-emit-on-first-native-update");
            Console.WriteLine("CASE expired-then-reelectrified cooldown-before=" + expiredCooldown
                + " next-update-emissions=" + (destination.Emitted - before));
        }

        private void RepeatedSnapshotCase(float cadence, string label)
        {
            const float step = 0.125f;
            int stepsPerSnapshot = (int)(cadence / step);
            IntVector2 cell = new IntVector2(8, 10);
            DeadlyDeadlyGoopManager source = Manager(false);
            source.Seed(cell);
            source.Electrify(cell);
            DeadlyDeadlyGoopManager.GoopPositionData refreshed;
            DeadlyDeadlyGoopManager destination = Restore(Capture(source, cell), source.goopDefinition,
                cell, out refreshed);
            DeadlyDeadlyGoopManager control = Manager(false);
            control.Seed(cell);
            control.Electrify(cell);
            for (int interval = 0; interval < 4; interval++)
            {
                for (int tick = 0; tick < stepsPerSnapshot; tick++)
                {
                    source.TickElectric(cell, step);
                    destination.TickElectric(cell, step);
                    control.TickElectric(cell, step);
                }
                source.Electrify(cell);
                control.Electrify(cell);
                GoopNativeCell snapshot;
                Check(GoopWireCellToNative(Capture(source, cell), out snapshot),
                    label + "-wire-decoded-" + interval);
                float localCooldown = refreshed.remainingElecTimer;
                Check(RestoreBatch(destination, cell, snapshot) == 1,
                    label + "-batch-" + interval);
                Check(object.ReferenceEquals(refreshed, destination.Cell(cell))
                    && destination.ExistingAdds == interval + 1, label + "-same-manager-existing-add-" + interval);
                Check(refreshed.remainingElecTimer == localCooldown,
                    label + "-preserves-local-cooldown-" + interval);
                Check(refreshed.IsElectrified && refreshed.remainingElectrifiedTime == 2f,
                    label + "-refreshes-authoritative-duration-" + interval);
                Check(destination.Emitted == control.Emitted,
                    label + "-matches-native-refresh-without-snapshot-" + interval);
            }
            Console.WriteLine("CASE " + label + " emissions=" + destination.Emitted + " native=" + control.Emitted);
        }

        private void SelfIgnitionCase(float initialDelay, ushort expectedInitialTicks, float sourceAdvance,
            float destinationAdvance, ushort expectedTicks, string label)
        {
            IntVector2 cell = new IntVector2(4, 6);
            DeadlyDeadlyGoopManager source = Manager(true);
            DeadlyDeadlyGoopManager.GoopPositionData sourceData = source.Seed(cell);
            sourceData.selfIgnites = true;
            sourceData.remainingTimeTilSelfIgnition = initialDelay;
            Check(QuantizeSeconds(initialDelay) == expectedInitialTicks,
                label + "-real-definition-delay-floors-to-50hz-ticks");
            source.TickSelfIgnition(cell, sourceAdvance);
            GoopCellRecord captured = Capture(source, cell);
            GoopCellRecord fullCaptured = CaptureFull(source, cell);
            Check((captured.stateFlags & GoopCellFlags.SelfIgnites) != 0, label + "-flag-captured");
            Check(fullCaptured.selfIgnitionTimer == captured.selfIgnitionTimer,
                label + "-full-and-light-projections-carry-same-wire-timer");
            Check(captured.selfIgnitionTimer == expectedTicks,
                label + "-timer-floored-at-50hz");
            float sourceRemainder = initialDelay - sourceAdvance;
            Check(Math.Abs(captured.selfIgnitionTimer / (float)GoopWire.TicksPerSecond - sourceRemainder) < 0.02f,
                label + "-timer-quantization-error-under-20ms");
            DeadlyDeadlyGoopManager.GoopPositionData restored;
            DeadlyDeadlyGoopManager destination = Restore(captured, source.goopDefinition, cell, out restored);
            Check(restored.selfIgnites && Math.Abs(restored.remainingTimeTilSelfIgnition
                - captured.selfIgnitionTimer / (float)GoopWire.TicksPerSecond) < 0.02f,
                label + "-timer-restored-within-20ms");
            CheckSelfIgnitionProgress(source, destination, cell, restored,
                captured.selfIgnitionTimer / (float)GoopWire.TicksPerSecond, destinationAdvance, label);
        }

        private void CheckSelfIgnitionProgress(DeadlyDeadlyGoopManager source, DeadlyDeadlyGoopManager destination,
            IntVector2 cell, DeadlyDeadlyGoopManager.GoopPositionData data, float capturedRemainder,
            float elapsed, string label)
        {
            destination.TickSelfIgnition(cell, elapsed);
            Check(data.selfIgnites && !data.IsOnFire &&
                Math.Abs(data.remainingTimeTilSelfIgnition - Math.Max(0f,
                    capturedRemainder - elapsed)) < 0.02f,
                label + "-native-waiting-branch");
            for (int step = 0; step < 100 && data.selfIgnites; step++)
                destination.TickSelfIgnition(cell, 0.1f);
            Check(!data.selfIgnites && data.IsOnFire, label + "-native-expiry-ignites");
            Check(source.Cell(cell).selfIgnites, label + "-source-independent");
        }

        private void SelfIgnitionDisabledCase()
        {
            IntVector2 cell = new IntVector2(4, 6);
            DeadlyDeadlyGoopManager source = Manager(true);
            DeadlyDeadlyGoopManager.GoopPositionData initial = source.Seed(cell);
            initial.remainingTimeTilSelfIgnition = 0.125f;
            DeadlyDeadlyGoopManager.GoopPositionData restored;
            DeadlyDeadlyGoopManager destination = Restore(Capture(source, cell), source.goopDefinition,
                cell, out restored);
            destination.TickSelfIgnition(cell, 1f);
            Check(!restored.selfIgnites && !restored.IsOnFire
                && Math.Abs(restored.remainingTimeTilSelfIgnition - 0.12f) < 0.02f,
                "non-self-igniting-cell-skips-native-ignition-branch");
        }

        private void NegativeRemainderQuantizationCase()
        {
            IntVector2 cell = new IntVector2(4, 6);
            DeadlyDeadlyGoopManager source = Manager(true);
            DeadlyDeadlyGoopManager.GoopPositionData initial = source.Seed(cell);
            initial.selfIgnites = true;
            initial.remainingTimeTilSelfIgnition = -0.01f;
            GoopCellRecord captured = Capture(source, cell);
            Check(captured.selfIgnitionTimer == 0, "negative-self-ignition-remainder-quantizes-to-zero");
            DeadlyDeadlyGoopManager.GoopPositionData restored;
            DeadlyDeadlyGoopManager destination = Restore(captured, source.goopDefinition, cell, out restored);
            destination.TickSelfIgnition(cell, 0.001f);
            Check(!restored.selfIgnites && restored.IsOnFire,
                "zero-quantized-expired-remainder-uses-native-expiry-branch");
        }

        private void SelfIgnitionRleAndControls()
        {
            IntVector2 first = new IntVector2(4, 6);
            IntVector2 second = new IntVector2(5, 6);
            DeadlyDeadlyGoopManager source = Manager(true);
            DeadlyDeadlyGoopManager.GoopPositionData firstData = source.Seed(first);
            DeadlyDeadlyGoopManager.GoopPositionData secondData = source.Seed(second);
            firstData.selfIgnites = secondData.selfIgnites = true;
            firstData.remainingTimeTilSelfIgnition = 0.1f;
            secondData.remainingTimeTilSelfIgnition = 0.125f;
            GoopCellRecord firstWire = Capture(source, first);
            GoopCellRecord secondWire = Capture(source, second);
            int encoded;
            List<byte[]> parts = EncodeCellParts(new List<GoopCellRecord> { firstWire, secondWire }, out encoded);
            Check(parts.Count == 1 && encoded == 44 && parts[0][0] == 1 && parts[0][22] == 1,
                "adjacent-equal-state-different-timers-not-rle-merged");
            Check(GoopWire.CellRecordSize == 21, "self-ignition-wire-record-is-21-bytes");
            List<GoopCellRecord> roundTrip;
            GoopWireError error;
            Check(GoopWire.TryDecodeCells(parts[0], 0, parts[0].Length, out roundTrip, out error)
                && roundTrip.Count == 2 && roundTrip[0].selfIgnitionTimer != roundTrip[1].selfIgnitionTimer,
                "rle-codec-roundtrips-independent-self-ignition-timers");
            List<GoopCellRecord> hashChanged = new List<GoopCellRecord> { roundTrip[0], roundTrip[1] };
            GoopCellRecord changed = hashChanged[1];
            changed.selfIgnitionTimer = hashChanged[0].selfIgnitionTimer;
            hashChanged[1] = changed;
            Check(GoopWire.HashCells(roundTrip) != GoopWire.HashCells(hashChanged),
                "cell-hash-includes-self-ignition-timer");
            List<GoopCellRecord> incorrectlyMerged;
            Check(GoopWire.TryDecodeCells(GoopWire.EncodeCellRun(firstWire, 2), 0,
                1 + GoopWire.CellRecordSize, out incorrectlyMerged, out error)
                && incorrectlyMerged.Count == 2
                && incorrectlyMerged[1].selfIgnitionTimer != secondWire.selfIgnitionTimer,
                "negative-control-merged-rle-run-loses-second-timer");

            firstWire.selfIgnitionTimer = 0;
            DeadlyDeadlyGoopManager.GoopPositionData oldBaseline;
            DeadlyDeadlyGoopManager oldDestination = Restore(firstWire, source.goopDefinition, first,
                out oldBaseline);
            oldDestination.TickSelfIgnition(first, 0.02f);
            Check(!oldBaseline.selfIgnites && oldBaseline.IsOnFire,
                "missing-field-zero-timer-scene-control-ignites-early");
        }

        private void RepeatedSelfIgnitionInstall()
        {
            IntVector2 cell = new IntVector2(4, 6);
            DeadlyDeadlyGoopManager source = Manager(true);
            DeadlyDeadlyGoopManager.GoopPositionData sourceData = source.Seed(cell);
            sourceData.selfIgnites = true;
            sourceData.remainingTimeTilSelfIgnition = 0.125f;
            GoopCellRecord initial = Capture(source, cell);
            DeadlyDeadlyGoopManager.GoopPositionData restored;
            DeadlyDeadlyGoopManager destination = Restore(initial, source.goopDefinition, cell, out restored);
            source.TickSelfIgnition(cell, 0.1f);
            GoopCellRecord shorter = Capture(source, cell);
            GoopNativeCell native;
            Check(GoopWireCellToNative(shorter, out native), "shorter-self-ignition-native-decode");
            Check(shorter.selfIgnitionTimer < initial.selfIgnitionTimer && shorter.selfIgnitionTimer == 1,
                "source-native-progress-produces-shorter-repeated-snapshot");
            Check(RestoreBatch(destination, cell, native) == 1
                && object.ReferenceEquals(restored, destination.Cell(cell))
                && destination.ExistingAdds == 1,
                "shorter-self-ignition-snapshot-uses-existing-add");
            Check(restored.selfIgnites && Math.Abs(restored.remainingTimeTilSelfIgnition - 0.02f) < 0.02f,
                "existing-add-preserves-shorter-self-ignition-remainder");
            destination.TickSelfIgnition(cell, 0.01f);
            Check(restored.selfIgnites && !restored.IsOnFire,
                "existing-add-remainder-still-waits-on-native-branch");
            destination.TickSelfIgnition(cell, 0.02f);
            Check(restored.selfIgnites && restored.remainingTimeTilSelfIgnition <= 0f,
                "native-branch-reaches-expiry-before-next-late-update");
            destination.TickSelfIgnition(cell, 0.001f);
            Check(!restored.selfIgnites && restored.IsOnFire,
                "existing-add-remainder-reaches-native-expiry");
        }

        private void SelfIgnitionBaselineCapacity()
        {
            const int runCount = 2560;
            List<GoopCellRecord> cells = new List<GoopCellRecord>(runCount);
            for (int index = 0; index < runCount; index++)
            {
                cells.Add(new GoopCellRecord {
                    stateFlags = GoopCellFlags.SelfIgnites,
                    selfIgnitionTimer = (ushort)(index + 1)
                });
            }
            int encoded;
            List<byte[]> parts = EncodeCellParts(cells, out encoded);
            Check(GoopBaselinePartPayload == 40 * (1 + GoopWire.CellRecordSize)
                && GoopBaselinePartPayload == 880,
                "part-payload-capacity-scales-with-21-byte-wire-record");
            Check(parts.Count == 64 && encoded == runCount * (1 + GoopWire.CellRecordSize),
                "2560-distinct-timer-runs-fit-existing-64-part-capacity");
            Check(GoopWire.MaxChunkParts == 64, "wire-part-limit-remains-64");
            List<GoopCellRecord> decodedAll = new List<GoopCellRecord>(runCount);
            for (int partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                byte[] payload = parts[partIndex];
                List<GoopCellRecord> decoded;
                GoopWireError error;
                Check(payload.Length == 880, "full-part-is-880-bytes-" + partIndex);
                Check(GoopWire.TryDecodeCells(payload, 0, payload.Length, out decoded, out error)
                    && decoded.Count == 40, "full-part-decodes-40-runs-" + partIndex);
                decodedAll.AddRange(decoded);
                byte[] chunk = GoopWire.BuildChunk(1, (ushort)partIndex, (ushort)parts.Count,
                    0, 0, 0, 0, decoded.Count, payload, GoopFixtureProtocol.Revision);
                GoopChunkWire chunkWire;
                List<GoopCellRecord> decodedChunk;
                Check(chunk.Length + GoopFixtureProtocol.EnvelopeSize <= GoopFixtureProtocol.DatagramBudget,
                    "chunk-plus-world-envelope-fits-datagram-" + partIndex);
                Check(GoopWire.ValidateChunk(chunk, GoopFixtureProtocol.Revision, 1, 1,
                    out chunkWire, out decodedChunk, out error), "built-chunk-validates-" + partIndex);
            }
            Check(decodedAll.Count == runCount, "all-2560-runs-decode");
            for (int index = 0; index < decodedAll.Count; index++)
                if (decodedAll[index].selfIgnitionTimer != index + 1)
                {
                    Check(false, "decoded-self-ignition-timer-order-and-values");
                    break;
                }
            if (decodedAll.Count == runCount
                && decodedAll[decodedAll.Count - 1].selfIgnitionTimer == runCount)
                Check(true, "decoded-self-ignition-timer-order-and-values");
        }

        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ProbeGoopNativeAdapter();
            Check(goopLens.supported, "native-adapter-contract-probed");
            plugin.ElectricCase(0f, false, new IntVector2(8, 10), "water-newly-electrified");
            plugin.ElectricCase(0.5f, false, new IntVector2(8, 10), "water-partly-spent");
            plugin.ElectricCase(0f, true, new IntVector2(8, 10), "water-electrified-then-frozen");
            plugin.ElectricCase(0f, false, new IntVector2(9, 10), "native-odd-cell-exclusion");
            plugin.ElectricCase(1.95f, false, new IntVector2(8, 10), "expires-before-first-opportunity");
            plugin.InactiveCase(false);
            plugin.InactiveCase(true);
            plugin.RandomAndExpiryControls();
            plugin.ReelectrifyExpiredCell();
            plugin.RepeatedSnapshotCase(1f, "snapshot-1s");
            plugin.RepeatedSnapshotCase(0.5f, "snapshot-0.5s");
            plugin.SelfIgnitionCase(0.1f, 5, 0.025f, 0.035f, 3, "self-ignition-0.1-to-0.075");
            plugin.SelfIgnitionCase(0.125f, 6, 0.1f, 0.01f, 1, "self-ignition-0.125-to-0.025");
            plugin.SelfIgnitionDisabledCase();
            plugin.NegativeRemainderQuantizationCase();
            plugin.SelfIgnitionRleAndControls();
            plugin.RepeatedSelfIgnitionInstall();
            plugin.SelfIgnitionBaselineCapacity();
            Console.WriteLine("GOOP_ELECTRIFIED_RESTORE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
