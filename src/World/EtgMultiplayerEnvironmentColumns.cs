using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // R87 — TankTreader BreakableColumn sync over the host-authoritative
    // environment path.
    //
    // Native (decompiled/BreakableColumn.cs): OnPreRigidbodyCollision on a
    // TankTreader projectile drives Default->Damaged (SetSprite + SpawnFlakes)
    // ->Destroyed (Exploder.Explode [damage authority] + destroyedSprite +
    // disable rigidbody + SetAreaPassable + HeightOffGround -1.95 + BG_Critical
    // + BreakableChunk.Trigger). Host publishes cracked/broken; client
    // suppresses the native transition and re-applies via ReplayColumnState,
    // which never runs Exploder.
    public partial class EtgMultiplayerPlugin
    {
        private const int NativeColumnDefault = 0;
        private const int NativeColumnDamaged = 1;
        private const int NativeColumnDestroyed = 2;
        // ReadColumnState returns this when the reflected m_state field is
        // unavailable; callers fail closed instead of inventing an authority.
        private const int NativeColumnUnknown = -1;

        // Native hard-coded visual displacement (decompiled/BreakableColumn.cs).
        private const float ColumnDestroyedHeightOffGround = -1.95f;
        private static readonly FieldInfo NativeColumnState =
            AccessTools.Field(typeof(BreakableColumn), "m_state");
        private static readonly MethodInfo NativeColumnSpawnFlakes =
            AccessTools.Method(typeof(BreakableColumn), "SpawnFlakes");

        private sealed class ColumnStatsState
        {
            public long environmentColumnPublishes;
            public long environmentColumnReplays;
            public long environmentColumnReadFailures;
        }

        private readonly ColumnStatsState columnStats = new ColumnStatsState();

        private void ClearColumnState()
        {
            columnStats.environmentColumnPublishes = 0;
            columnStats.environmentColumnReplays = 0;
            columnStats.environmentColumnReadFailures = 0;
            environmentState.replayQueue.ClearColumnRegressions();
        }

        // Mirrors the native TankTreader projectile-prefix guard.
        private static bool IsTankTreaderColumnProjectile(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith("TankTreader_Fast_Projectile")
                || name.StartsWith("TankTreader_Scatter_Projectile")
                || name.StartsWith("TankTreader_Spawn_Projectile")
                || name.StartsWith("TankTreader_Rocket_Projectile");
        }

        // Client suppression: on a remote TankTreader hit, skip the whole native
        // transition (no local Exploder, no divergent state). The host state
        // packet is applied later via the replay path.
        public static bool BreakableColumnCollisionPrefix(BreakableColumn __instance,
            SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (plugin.environmentState.replayingEnvironment) return true;
            if (__instance == null || otherRigidbody == null || otherRigidbody.projectile == null) return true;
            if (!IsTankTreaderColumnProjectile(otherRigidbody.name)) return true;
            return false;
        }

        // Host publish: after the native transition, read m_state and publish only
        // a genuinely new authoritative state.
        public static void BreakableColumnCollisionPostfix(BreakableColumn __instance,
            SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;
            if (__instance == null || otherRigidbody == null || otherRigidbody.projectile == null) return;
            if (!IsTankTreaderColumnProjectile(otherRigidbody.name)) return;
            plugin.PublishColumnState(__instance);
        }

        // Terminal states that must survive the drain's hot-loop give-up. For the
        // generic environment kinds that is the irreversible Break
        // (minor/major/object). A column is special: its *cracked* intermediate is
        // unpublished terminal-like state too (a scene that has not arrived yet
        // cannot find the column), and a forgotten cracked packet would leave the
        // cracked visual permanently missing on a late joiner while the identical
        // revision dedup blocks any host resend of that same revision. So both of
        // the column's authoritative statuses are latched here, not just broken.
        private static bool IsColumnTerminalStatus(byte kind, byte status)
        {
            if (kind == EnvironmentColumn)
                return status == EnvironmentColumnCracked || status == EnvironmentBroken;
            return status == EnvironmentBroken && kind >= EnvironmentMinor && kind <= EnvironmentObject;
        }

        // Fail closed: an unavailable/invalid m_state yields NativeColumnUnknown
        // after a bounded diagnostic, so no authority is fabricated.
        private static int ReadColumnState(BreakableColumn column)
        {
            if (column == null || NativeColumnState == null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null) plugin.columnStats.environmentColumnReadFailures++;
                return NativeColumnUnknown;
            }
            object raw = NativeColumnState.GetValue(column);
            if (raw == null) return NativeColumnUnknown;
            int value;
            try { value = Convert.ToInt32(raw); }
            catch (Exception) { return NativeColumnUnknown; }
            if (value < NativeColumnDefault || value > NativeColumnDestroyed) return NativeColumnUnknown;
            return value;
        }

        private static void WriteColumnState(BreakableColumn column, int state)
        {
            if (NativeColumnState == null || column == null) return;
            NativeColumnState.SetValue(column, Enum.ToObject(NativeColumnState.FieldType, state));
        }

        // Host: publish the column's current authority. Greys out duplicate hits
        // that did not change the accepted state, and treats Destroyed as an
        // irreversible terminal so no duplicate revision/log/broadcast is emitted.
        private void PublishColumnState(BreakableColumn column)
        {
            if (column == null || !sessionStarted || IsClient) return;
            int state = ReadColumnState(column);
            if (state == NativeColumnUnknown || state == NativeColumnDefault) return;
            int id = EnvironmentId(EnvironmentColumn, column);
            if (id <= 0) return;
            byte status = state >= NativeColumnDestroyed ? EnvironmentBroken : EnvironmentColumnCracked;
            EnvironmentState entry;
            if (!environmentState.environmentStates.TryGetValue(id, out entry))
            {
                entry = new EnvironmentState { id = id, kind = EnvironmentColumn, position = column.transform.position };
                environmentState.environmentStates[id] = entry;
            }
            // Terminal: once destroyed (irreversible), never re-publish.
            if (entry.destroyed) return;
            // Same accepted non-terminal state -> not a new authoritative event.
            // (Broken is excluded here because it is covered by the terminal gate.)
            if (entry.revision != 0 && entry.lastStatus == status && status != EnvironmentBroken) return;
            entry.kind = EnvironmentColumn;
            entry.position = column.transform.position;
            entry.destroyed = state >= NativeColumnDestroyed;
            entry.revision++;
            if (entry.revision == 0) entry.revision = 1;
            columnStats.environmentColumnPublishes++;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentColumn + " status=" + status
                + " revision=" + entry.revision + " pos=" + entry.position);
            PublishEnvironmentState(entry, status);
        }

        private static BreakableColumn FindColumn(int id, Vector2 position)
        {
            foreach (BreakableColumn column in HiddenFloorCandidates<BreakableColumn>())
            {
                if (column == null || !column.gameObject.activeInHierarchy) continue;
                if (((Vector2)column.transform.position - position).sqrMagnitude > 64f) continue;
                if (EnvironmentId(EnvironmentColumn, column) == id) return column;
            }
            return null;
        }

        // Client replay. Accepts ONLY the two host-authoritative statuses; the
        // cracked stage applies the authored pure-visual flakes/puff, and the
        // destroyed stage applies the visual/collision/passable subset + debris.
        // Never calls Exploder (the damage authority).
        private bool ReplayColumnState(BreakableColumn column, byte status)
        {
            if (column == null) return false;
            if (status != EnvironmentColumnCracked && status != EnvironmentBroken) return false;
            if (ReadColumnState(column) == NativeColumnUnknown) return false;
            if (status == EnvironmentColumnCracked && NativeColumnSpawnFlakes == null) return false;
            bool previousReplayFlag = environmentState.replayingEnvironment;
            try
            {
                environmentState.replayQueue.BeginEnvironmentReplay();
                if (status == EnvironmentColumnCracked)
                    ReplayColumnCrackedVisual(column);
                else
                    ReplayColumnDestroyed(column);
                columnStats.environmentColumnReplays++;
                return true;
            }
            catch (Exception error)
            {
                LogBoth("Column replay failed: " + error.Message);
                return false;
            }
            finally { environmentState.replayQueue.EndEnvironmentReplay(previousReplayFlag); }
        }

        // SpawnFlakes only schedules the authored puff and flake sprites.
        // Preserve its count, area and timing without invoking native collision.
        private void ReplayColumnCrackedVisual(BreakableColumn column)
        {
            int current = ReadColumnState(column);
            if (current == NativeColumnDamaged || current == NativeColumnDestroyed) return;
            if (column.sprite != null && !string.IsNullOrEmpty(column.damagedSprite))
                column.sprite.SetSprite(column.damagedSprite);
            WriteColumnState(column, NativeColumnDamaged);
            NativeColumnSpawnFlakes.Invoke(column, null);
        }

        // Destroyed stage: authoritative visual + collision + passable subset.
        // Irreversible: an already-destroyed column is not re-applied, so a
        // duplicate/stale broken packet cannot re-trigger the chunk debris.
        private void ReplayColumnDestroyed(BreakableColumn column)
        {
            if (ReadColumnState(column) == NativeColumnDestroyed) return;
            if (column.sprite != null && !string.IsNullOrEmpty(column.destroyedSprite))
                column.sprite.SetSprite(column.destroyedSprite);
            if (column.specRigidbody != null) column.specRigidbody.enabled = false;
            SetColumnAreaPassable(column);
            if (column.sprite != null)
            {
                column.sprite.IsPerpendicular = false;
                column.sprite.HeightOffGround = ColumnDestroyedHeightOffGround;
                column.sprite.UpdateZDepth();
            }
            int critical = LayerMask.NameToLayer("BG_Critical");
            if (critical >= 0) column.gameObject.layer = critical;
            BreakableChunk chunk = column.GetComponent<BreakableChunk>();
            if (chunk != null) chunk.Trigger(false, (Vector3)column.transform.position);
            WriteColumnState(column, NativeColumnDestroyed);
        }

        // Replicates DungeonPlaceableBehaviour.SetAreaPassable(); null-guards the
        // dungeon data chain (out-of-bounds CellData returns null).
        private static void SetColumnAreaPassable(IntVector2 origin, int width, int height)
        {
            if (GameManager.Instance == null || GameManager.Instance.Dungeon == null) return;
            DungeonData data = GameManager.Instance.Dungeon.data;
            if (data == null) return;
            for (int i = origin.x; i < origin.x + width; i++)
                for (int j = origin.y; j < origin.y + height; j++)
                {
                    CellData cell = data[i, j];
                    if (cell != null) cell.isOccupied = false;
                }
        }

        private static void SetColumnAreaPassable(BreakableColumn column)
        {
            if (column == null) return;
            SetColumnAreaPassable(column.PlacedPosition, column.placeableWidth, column.placeableHeight);
        }
    }
}
