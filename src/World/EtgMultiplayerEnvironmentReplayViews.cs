using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        // The bindings and network operations remain private to the plugin. The value-type
        // adapter carries the current binding without allocating a delegate per door or tick.
        private struct RatTrapdoorPackets : RatTrapdoorState.IPackets
        {
            private readonly EtgMultiplayerPlugin owner;
            private readonly RatTrapdoorBinding binding;

            internal RatTrapdoorPackets(EtgMultiplayerPlugin owner, RatTrapdoorBinding binding)
            {
                this.owner = owner;
                this.binding = binding;
            }

            public void Request(RatTrapdoorMessage value) { owner.SendRatTrapdoorRequest(binding, value); }
            public void Broadcast(RatTrapdoorMessage value) { owner.BroadcastWorldPacket(RatTrapdoorWire.Build(value, ProtocolRevision)); }
        }

        private void TickRatTrapdoors(float dt)
        {
            foreach (RatTrapdoorBinding binding in ratTrapdoors.Values)
            {
                if (binding.Door == null) continue;
                if (IsClient)
                {
                    RatTrapdoorMirror mirror;
                    if (ratTrapdoorMirrors.TryGetValue(binding.Id, out mirror))
                        RatTrapdoorState.Apply(binding.Door, mirror.State, mirror.Pixels, ref mirror.MaskChanged,
                            ref binding.AppliedSequence, ref ratTrapdoorReplay, RatBlendColors, RatBlendTexture,
                            RatUpdateDust, RatHasCreatedRoom);
                }
                if (Time.unscaledTime < binding.SendAt) continue;
                binding.SendAt = Time.unscaledTime + 0.1f;
                RatTrapdoorPackets output = new RatTrapdoorPackets(this, binding);
                if (IsClient)
                    RatTrapdoorState.FlushClient(binding.Digs, binding.PendingGoop, ref binding.GoopPending, output);
                else
                    RatTrapdoorState.Publish(binding.Door, binding.State, binding.ChangedChunks, ref binding.MaskChanged,
                        ref binding.SnapshotCursor, ref binding.SnapshotAt, RatBlendColors, RatCreatedRoom, output);
            }
        }

        private void HandleRatTrapdoorState(RatTrapdoorMessage value)
        {
            RatTrapdoorMirror mirror;
            if (!ratTrapdoorMirrors.TryGetValue(value.Id, out mirror))
            {
                mirror = new RatTrapdoorMirror();
                ratTrapdoorMirrors.Add(value.Id, mirror);
            }
            RatTrapdoorState.Receive(value, ref mirror.State, mirror.ChunkSequences, mirror.Pixels, ref mirror.MaskChanged);
        }

        private void ClearRatTrapdoors()
        {
            ratTrapdoors.Clear();
            ratTrapdoorMirrors.Clear();
            ratTrapdoorReplay = null;
            ratTrapdoorBlankContext.ClearTarget();
        }

        private static bool IsEnvironmentDirection(byte direction)
        {
            return direction == (byte)DungeonData.Direction.NORTH
                || direction == (byte)DungeonData.Direction.EAST
                || direction == (byte)DungeonData.Direction.SOUTH
                || direction == (byte)DungeonData.Direction.WEST;
        }

        private static Vector2 TableWorldPosition(FlippableCover cover)
        {
            return cover.specRigidbody != null ? (Vector2)cover.specRigidbody.transform.position
                : (Vector2)cover.transform.position;
        }

        private static bool TablePushInReach(FlippableCover cover, Vector2 bodyPosition, Vector2 playerPosition)
        {
            if (cover == null || cover.specRigidbody == null) return false;
            // Authored tables can have a distant body origin. Test the collision
            // bounds at the reported pose, not the origin or the old host pose.
            Vector2 minimum = cover.specRigidbody.UnitBottomLeft + bodyPosition - TableWorldPosition(cover);
            Vector2 maximum = minimum + cover.specRigidbody.UnitDimensions;
            float dx = Math.Max(minimum.x - playerPosition.x, Math.Max(0f, playerPosition.x - maximum.x));
            float dy = Math.Max(minimum.y - playerPosition.y, Math.Max(0f, playerPosition.y - maximum.y));
            return dx * dx + dy * dy <= 16f;
        }

        private static void MoveTableToWorldPosition(FlippableCover cover, Vector2 position)
        {
            // Native pushes move the child rigidbody while FlippableCover's root stays put.
            // Translate the hierarchy by the body delta, preserving local sprite/shadow offsets.
            Vector2 delta = position - TableWorldPosition(cover);
            Vector3 root = cover.transform.position;
            cover.transform.position = new Vector3(root.x + delta.x, root.y + delta.y, root.z);
            cover.specRigidbody.Reinitialize();
            OnTeleportedObstacleReinitialized(cover.specRigidbody);
            cover.specRigidbody.Velocity = Vector2.zero;
        }

        public static void TableFlipPostfix(FlippableCover __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.environmentState.replayingTableFlip || plugin.IsClient ||
                !plugin.sessionStarted || __instance == null) return;
            plugin.PublishTableFlip(__instance);
        }

        private void PublishTableFlip(FlippableCover cover, byte pushingSlot = 0)
        {
            if (cover == null || !cover.IsFlipped) return;
            int id = TableId(cover);
            if (id <= 0 || !IsEnvironmentDirection((byte)cover.DirectionFlipped)) return;
            byte direction = (byte)cover.DirectionFlipped;
            uint previous;
            uint revision = environmentState.tableRevisions.TryGetValue(id, out previous) ? previous + 1u : 1u;
            if (revision == 0) revision = 1;
            environmentState.tableRevisions[id] = revision;
            environmentState.tableDirections[id] = direction;
            Vector2 position = TableWorldPosition(cover);
            environmentState.tableFlipPositions[id] = position;
            tableReplay.InvalidatePushSnapshot();
            environmentState.flipDue.Wake();
            environmentState.tablePushAuthors[id] = pushingSlot;
            environmentState.tableFlipSentAt[id] = Time.unscaledTime;
            byte[] packet = new byte[TableFlipPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgTableFlip;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, revision);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = direction;
            packet[25] = cover.IsFlipped ? (byte)1 : (byte)0;
            packet[26] = pushingSlot;
            WriteTableFlipOrigin(packet, id);
            BroadcastWorldPacket(packet);
            // R6-P14: the pose just changed, so the table's index entry is dirty.
            ReindexTableAfterMove(cover);
        }

        private void HandleTableFlip(byte[] packet)
        {
            if (!IsClient || packet.Length != TableFlipPacketSize || packet[7] != ProtocolRevision) return;
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            byte direction = packet[24];
            if (id <= 0 || revision == 0 || packet[25] != 1 || packet[26] > MaxPeers
                || !IsEnvironmentDirection(direction)) return;
            uint previous;
            if (environmentState.tableRevisions.TryGetValue(id, out previous)
                && (unchecked((int)(revision - previous)) < 0
                    || (revision == previous && !environmentState.pendingTableFlips.ContainsKey(id)
                        && !environmentState.pendingTableFlipRetryAt.ContainsKey(id)))) return;
            float retryAt;
            if (revision == previous && environmentState.pendingTableFlipRetryAt.TryGetValue(id, out retryAt)
                && Time.unscaledTime < retryAt) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            if (revision != previous) EnvironmentTableFlipEpisodeClear(id);
            EnvironmentState birth;
            if (environmentState.environmentStates.TryGetValue(id, out birth) && BrokenFoldingTable(birth) != null)
            {
                environmentState.pendingTableFlips.Remove(id);
                EnvironmentTableFlipEpisodeClear(id);
                return;
            }
            FlippableCover target = FindTable(id, position, EnvironmentSourceState);
            uint pendingRevision;
            // An echo acknowledges our earlier body position, not a teleport back into
            // the pushing player (native overlap would disable further collisions).
            bool ownPushAck = packet[26] == mySlot && mySlot != 0 && target != null
                && target.IsFlipped && (byte)target.DirectionFlipped == direction
                && environmentState.tablePendingPushRevisions.TryGetValue(id, out pendingRevision)
                && pendingRevision == previous && revision == (previous == uint.MaxValue ? 1u : previous + 1u)
                && (TableWorldPosition(target) - position).sqrMagnitude < 4f;
            if (target == null && !environmentState.pendingTableFlips.ContainsKey(id) && environmentState.pendingTableFlips.Count >= EnvironmentIndexCapacity) return;
            tableFlipOrigins[id] = new TableFlipOrigin { slot = packet[27], binding = BitConverter.ToUInt32(packet, 28) };
            bool needsReplay = target == null || (!ownPushAck && !TryApplyTableFlip(target, position, direction));
            if (needsReplay && !environmentState.pendingTableFlips.ContainsKey(id) && environmentState.pendingTableFlips.Count >= EnvironmentIndexCapacity) return;
            environmentState.tablePendingPushRevisions.Remove(id);
            environmentState.tableRevisions[id] = revision;
            environmentState.tableDirections[id] = direction;
            environmentState.tableFlipPositions[id] = position;
            tableReplay.InvalidatePushSnapshot();
            environmentState.flipDue.Wake();
            if (needsReplay)
            {
                byte[] retained;
                if (!environmentState.pendingTableFlips.TryGetValue(id, out retained) || !ReferenceEquals(packet, retained))
                    environmentState.pendingTableFlips[id] = (byte[])packet.Clone();
                EnvironmentTableFlipEpisodeStart(id);
                EnvironmentLogThrottled("table-deferred", "Table flip deferred: missing or unapplied table id=" + id + " pos=" + position);
                return;
            }
            environmentState.pendingTableFlips.Remove(id);
            EnvironmentTableFlipEpisodeClear(id);
        }

        private bool IsRemoteBlankTable(FlippableCover table)
        {
            TableFlipOrigin origin;
            if (!tableFlipOrigins.TryGetValue(TableId(table), out origin)) return environmentState.replayingTableFlip;
            return mySlot == 0 || origin.slot != mySlot || origin.binding != LocalOriginBinding();
        }

        private bool TryApplyTableFlip(FlippableCover target, Vector2 position, byte direction)
        {
            bool previousReplay = environmentState.replayingTableFlip;
            FlippableCover previousTable = worldReplayOrigin.ReplayTable;
            try
            {
                environmentState.replayQueue.BeginTableReplay();
                if (!target.IsFlipped)
                {
                    // The host also echoes our own authorized flip. Only other
                    // origins are replays: capture the actual cover before Flip
                    // can schedule the Table Tech coroutine or move the table.
                    bool remote = IsRemoteBlankTable(target);
                    worldReplayOrigin.EnterTableReplay(remote ? target : null);
                    target.ForceSetFlipper(remote ? null : GameManager.Instance.PrimaryPlayer);
                    target.Flip((DungeonData.Direction)direction);
                }
                if (!target.IsFlipped || (byte)target.DirectionFlipped != direction
                    || target.specRigidbody == null) return false;
                // The first received packet may already describe a pushed table
                // if the original flip was lost. Apply its pose after either path.
                MoveTableToWorldPosition(target, position);
                ReindexTableAfterMove(target);
                return true;
            }
            catch (Exception e)
            {
                EnvironmentLogThrottled("table-replay-failed", "Table flip replay failed: " + e.Message);
                return false;
            }
            finally
            {
                worldReplayOrigin.RestoreTableReplay(previousTable);
                environmentState.replayQueue.EndTableReplay(previousReplay);
            }
        }

        private FlippableCover FindTable(int id, Vector2 position, byte source)
        {
            // Same identity rules as the generic lookup (id first, nearest
            // same-id as tie-breaker), but shared with the environment index.
            return FindEnvironmentObject(id, EnvironmentTableSpawn, position, source) as FlippableCover;
        }

        private bool IsRemotePlayerBody(SpeculativeRigidbody body)
        {
            if (body == null) return false;
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
                if (pair.Value == body) return true;
            return false;
        }

        public static bool MinorProjectileCollisionPrefix(MinorBreakable __instance, SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || otherRigidbody == null
                || __instance.IsBroken) return true;
            if (!plugin.IsClient && otherRigidbody.gameActor == null && plugin.IsRemoteTargetBody(otherRigidbody))
            {
                // Remote client shadow rigidbodies have gameActor == null, which would bypass
                // MinorBreakable.OnPreCollision's isInvulnerableToGameActors / isImpermeableToGameActors
                // guards and smash water barrels (KickableObject) on normal walking contact.
                if (__instance.isImpermeableToGameActors)
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                if (__instance.isInvulnerableToGameActors || FindKickable(__instance) != null)
                    return false;
            }
            Projectile projectile = otherRigidbody.projectile;
            if (!plugin.IsClient || projectile == null || !plugin.projectilesState.remoteProjectileIds.ContainsKey(projectile)) return true;
            // Replicas retain local player hits, but only the host's bullet may
            // destroy scenery. Skip this contact before native Break sends a request.
            PhysicsEngine.SkipCollision = true;
            return false;
        }

        public static IEnumerable<CodeInstruction> BeamTargetMinorTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo directionalBreak = AccessTools.Method(typeof(MinorBreakable), "Break", new[] { typeof(Vector2) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(directionalBreak))
                {
                    yield return instruction;
                    continue;
                }
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "BreakBeamTargetMinor"));
            }
        }

        public static void BreakBeamTargetMinor(MinorBreakable minor, Vector2 direction, BasicBeamController beam)
        {
            if (!IsShadowBeam(beam)) minor.Break(direction);
        }

        public static IEnumerable<CodeInstruction> BeamFrameMinorTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo toArray = AccessTools.Method(typeof(List<SpeculativeRigidbody>), "ToArray");
            MethodInfo getMinor = AccessTools.PropertyGetter(typeof(BraveBehaviour), "minorBreakable");
            MethodInfo directionalBreak = AccessTools.Method(typeof(MinorBreakable), "Break", new[] { typeof(Vector2) });
            int queryArray = code.FindIndex(instruction => instruction.Calls(toArray));
            int minorCheck = code.FindIndex(queryArray, instruction => instruction.Calls(getMinor));
            int branch = code.FindIndex(minorCheck, instruction => instruction.opcode.FlowControl == FlowControl.Cond_Branch);
            int breakCall = code.FindIndex(branch, instruction => instruction.Calls(directionalBreak));
            code.InsertRange(branch + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0),
                code[minorCheck - 1].Clone(),
                code[queryArray - 1].Clone(),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShouldBreakBeamFrameMinor")),
                new CodeInstruction(OpCodes.Brfalse, code[breakCall + 1].operand)
            });
            return code;
        }

        public static bool ShouldBreakBeamFrameMinor(BasicBeamController beam, SpeculativeRigidbody hit,
            List<SpeculativeRigidbody> ignored)
        {
            bool shadow = IsShadowBeam(beam);
            EtgMultiplayerPlugin plugin = Instance;
            if (!shadow && (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.environmentState.replayingEnvironment))
                return true;
            ignored.Add(hit);
            return !shadow && hit.minorBreakable.OnlyBrokenByCode;
        }

        public static IEnumerable<CodeInstruction> MinorBlankTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo query = AccessTools.Method(typeof(PlayerController), "AnyoneHasActiveBonusSynergy",
                new[] { typeof(CustomSynergyType), typeof(int).MakeByRefType() });
            MethodInfo blank = AccessTools.Method(typeof(PlayerController), "ForceBlank");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(query)) instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "MinorBlankSynergy");
                else if (instruction.Calls(blank))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExecuteMinorBlank");
                }
                yield return instruction;
            }
        }

        private static bool MinorBlankSynergy(CustomSynergyType synergy, out int count)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || synergy != CustomSynergyType.MINOR_BLANKABLES)
                return PlayerController.AnyoneHasActiveBonusSynergy(synergy, out count);
            count = 0;
            if (plugin.IsClient) return false;
            if (!plugin.IsCoopDown(0)) PlayerController.AnyoneHasActiveBonusSynergy(synergy, out count);
            foreach (Peer peer in plugin.peers.Values)
            {
                PlayerVitals vitals;
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && !peer.recoveryRequired
                    && !peer.transportRecoveryPending && !peer.hostResumeRequired
                    && plugin.playerVitals.TryGetValue(peer.assignedSlot, out vitals) && vitals.minorBlankCount > 0
                    && Time.unscaledTime - vitals.lastPacket <= 3f && !plugin.IsCoopDown(peer.assignedSlot))
                    count += vitals.minorBlankCount;
            }
            return count > 0;
        }

        private static void ExecuteMinorBlank(PlayerController player, float radius, float duration, bool silent,
            bool breaksWalls, Vector2? center, bool breaksObjects, float force)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || !plugin.IsCoopDown(0))
            {
                player.ForceBlank(radius, duration, silent, breaksWalls, center, breaksObjects, force);
                return;
            }
            if (ExecuteBlankEffect(center.Value, radius, duration, silent, breaksWalls, breaksObjects, true) == BlankEffectOutcome.Executed)
                plugin.BroadcastBlankRelay(center.Value, radius, duration, silent, breaksWalls, breaksObjects, 0);
        }

        public static bool MinorBreakPrefix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.environmentState.replayingEnvironment) return true;
            if (!plugin.EnvironmentSceneReady()) return false;
            // A client never destroys locally: it asks the host, whose native
            // break then publishes the authoritative destroyed state.
            plugin.SendEnvironmentRequest(__instance, EnvironmentMinor, 100000f);
            return false;
        }

        public static bool MajorBreakPrefix(MajorBreakable __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            NpcPersonalRewardSource personal = NpcPersonalSource(__instance);
            if (personal != null) return personal.variantRequest == 0;
            if (plugin.IsExcludedMajorEnvironmentView(__instance))
            {
                if (plugin.IsClient && !plugin.environmentState.replayingEnvironment && __instance != null)
                {
                    RewardPedestal pedestal = __instance.GetComponent<RewardPedestal>();
                    if (pedestal != null && plugin.IsReplicaOrConvertedPedestal(pedestal)) return false;
                }
                return true;
            }
            Chest chest = __instance.GetComponent<Chest>();
            if (chest != null && plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, chest))) return false;
            if (!plugin.IsClient || plugin.environmentState.replayingEnvironment) return true;
            if (!plugin.EnvironmentSceneReady()) return false;
            plugin.SendEnvironmentRequest(__instance, EnvironmentMajor, 100000f, __0, false, false, true);
            return false;
        }

        public static void MinorBreakPostfix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance != null && __instance.IsBroken)
                plugin.DropCursePotState(__instance);
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || !__instance.IsBroken) return;
            plugin.PublishBreakable(__instance, EnvironmentMinor, true, 0f);
            plugin.CaptureKickableBreak(__instance);
        }

        public static void MajorBreakPostfix(MajorBreakable __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            if (plugin.IsAuthoritativeDecoyMajor(__instance))
            {
                Decoy decoy = __instance.GetComponent<Decoy>();
                if (decoy != null)
                {
                    plugin.PublishHostDecoyBreak(decoy);
                    plugin.CompleteHostDecoyBreak(decoy);
                }
                return;
            }
            if (plugin.IsExcludedMajorBreakable(__instance)) return;
            Chest chest = __instance.GetComponent<Chest>();
            if (chest != null && plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, chest))) return;
            plugin.PublishBreakable(__instance, EnvironmentMajor, true, 0f, ClampMajorBreakDirection(__0));
        }

        private static Vector2? ClampMajorBreakDirection(Vector2 direction)
        {
            if (!IsFinite(direction.x) || !IsFinite(direction.y)) return null;
            // Square in double so even extreme finite inputs retain their heading.
            const float maxSpeed = 256f;
            double x = direction.x, y = direction.y;
            double speed = Math.Sqrt(x * x + y * y);
            if (speed > maxSpeed) direction *= (float)(maxSpeed / speed);
            return direction;
        }

        public static bool MajorDamagePrefix(MajorBreakable __instance, float __0, Vector2 __1, bool __2,
            bool __3, bool __4)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.environmentState.replayingEnvironment) return true;
            NpcPersonalRewardSource personal = NpcPersonalSource(__instance);
            if (personal != null) return personal.variantRequest == 0;
            if (plugin.IsExcludedMajorEnvironmentView(__instance)) return true;
            // Client-side bullet/explosion damage on a major breakable becomes
            // a host request; the host applies it natively and broadcasts the
            // resulting HP stage back to everyone.
            plugin.SendEnvironmentRequest(__instance, EnvironmentMajor, __0, __1, __2, __3, __4);
            return false;
        }

        public static void BreakableObjectPostfix(BreakableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            plugin.PublishBreakable(__instance, EnvironmentObject, true, 0f);
        }

        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hitPoints, Component target = null)
        {
            if (target == null) target = FindEnvironmentObject(id, EnvironmentMajor, position, EnvironmentSourceState);
            if (target == null) return false;
            MajorBreakable major = (MajorBreakable)target;
            Chest chest = major.GetComponent<Chest>();
            if (BossRewardChestSpawning(chest)) return false;
            // An old HP snapshot (including temporary zero HP) may replace the
            // sprite or call OnDamaged. Neither is valid after a chest terminal.
            if (chest != null && CurrentChestEnd(chest, 0) != ChestEnd.Live) return true;
            if (major.IsDestroyed) return true;
            float delta = major.HitPoints - hitPoints;
            if (delta <= 0f) return true;
            try
            {
                environmentState.replayQueue.BeginEnvironmentReplay();
                major.ApplyDamage(delta, Vector2.zero, false, false, true);
                return major.IsDestroyed || major.HitPoints <= hitPoints;
            }
            catch (Exception e) { LogBoth("Major HP replay failed: " + e.Message); return false; }
            finally { environmentState.replayQueue.EndEnvironmentReplay(); }
        }

        public static bool BreakableObjectPrefix(BreakableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.environmentState.replayingEnvironment) return true;
            plugin.SendEnvironmentRequest(__instance, EnvironmentObject, 100000f);
            return false;
        }

        // R4c（第 22 轮裁定）：翻桌包的"热循环"上限（与 R3 同口径 8 次 / 2 秒）。包按旧 id 落库、
        // 解析又永远落空时，排空循环每慢 tick 白撞一次 —— 这里给出放弃上限与计数。
        private void EnvironmentTableFlipEpisodeStart(int id)
        {
            if (environmentState.pendingTableFlipAttempts.ContainsKey(id)) return;
            environmentState.pendingTableFlipAttempts[id] = 1;
            environmentState.pendingTableFlipFirstAt[id] = Time.unscaledTime;
        }

        private bool EnvironmentTableFlipEpisodeExhausted(int id)
        {
            int attempts;
            float first;
            if (!environmentState.pendingTableFlipAttempts.TryGetValue(id, out attempts)) return false;
            if (!environmentState.pendingTableFlipFirstAt.TryGetValue(id, out first)) return false;
            if (attempts < EnvironmentTableFlipMaxAttempts) return false;
            return Time.unscaledTime - first >= EnvironmentReplayAttemptWindowSeconds;
        }

        private void EnvironmentTableFlipEpisodeClear(int id)
        {
            environmentState.pendingTableFlipAttempts.Remove(id);
            environmentState.pendingTableFlipFirstAt.Remove(id);
            environmentState.pendingTableFlipRetryAt.Remove(id);
        }

        private void DrainPendingEnvironmentObjects(int budget)
        {
            environmentState.pendingEnvironmentScratch.Clear();
            foreach (KeyValuePair<int, byte[]> pending in environmentState.pendingEnvironmentStates) environmentState.pendingEnvironmentScratch.Add(pending);
            int count = environmentState.pendingEnvironmentScratch.Count;
            int scans = 0;
            while (scans++ < count && budget > 0)
            {
                KeyValuePair<int, byte[]> pending = environmentState.pendingEnvironmentScratch[tableReplay.TakeEnvironmentIndex(count)];
                budget--;
                byte[] packet = pending.Value;
                bool done = packet[24] == EnvironmentSpawned && packet[25] == EnvironmentTableSpawn
                    ? TrySpawnFoldingTable(environmentState.environmentStates[pending.Key])
                    : packet[24] == EnvironmentBroken && TryReplayEnvironmentState(packet);
                if (done) environmentState.pendingEnvironmentStates.Remove(pending.Key);
                if (done) ConfirmEnvironmentApplied(packet);
            }
            environmentState.pendingEnvironmentScratch.Clear();
        }

        private void DrainPendingTableFlips(int budget)
        {
            if (tableReplay.FlipSnapshotExhausted(environmentState.pendingTableFlipScratch.Count))
            {
                environmentState.pendingTableFlipScratch.Clear();
                foreach (KeyValuePair<int, byte[]> pending in environmentState.pendingTableFlips) environmentState.pendingTableFlipScratch.Add(pending);
                tableReplay.BeginFlipSnapshot();
            }
            while (!tableReplay.FlipSnapshotExhausted(environmentState.pendingTableFlipScratch.Count) && budget > 0)
            {
                int id = environmentState.pendingTableFlipScratch[tableReplay.TakeFlipIndex()].Key;
                byte[] packet;
                if (!environmentState.pendingTableFlips.TryGetValue(id, out packet)) continue;
                float retryAt;
                if (environmentState.pendingTableFlipRetryAt.TryGetValue(id, out retryAt) && Time.unscaledTime < retryAt) continue;
                budget--;
                int attempts;
                environmentState.pendingTableFlipAttempts.TryGetValue(id, out attempts);
                environmentState.pendingTableFlipAttempts[id] = attempts + 1;
                HandleTableFlip(packet);
                if (!environmentState.pendingTableFlips.ContainsKey(id)) continue;
                if (EnvironmentTableFlipEpisodeExhausted(id))
                {
                    environmentState.pendingTableFlips.Remove(id);
                    EnvironmentTableFlipEpisodeClear(id);
                    environmentState.pendingTableFlipRetryAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
                    environmentState.tableFlipsGaveUp++;
                    if (environmentState.environmentTableFlipsGiveUpLogged < EnvironmentReplayGiveUpLogCap)
                    {
                        environmentState.environmentTableFlipsGiveUpLogged++;
                        LogBoth("ENV-FLIP-GIVEUP id=" + id);
                    }
                }
                else environmentState.pendingTableFlipRetryAt[id] = Time.unscaledTime + 0.75f;
            }
        }

        private void RefreshPushScratch()
        {
            if (!tableReplay.NeedsPushSnapshot()) return;
            environmentState.tablePushScratch.Clear();
            environmentState.tablePushScratch.AddRange(environmentState.tableFlipPositions);
            tableReplay.CommitPushSnapshot();
        }

        private void TickHostTablePush(float dt)
        {
            if (!tableReplay.TakeHostPushTick(dt)) return;
            RefreshPushScratch();
            foreach (KeyValuePair<int, Vector2> flip in environmentState.tablePushScratch)
            {
                FlippableCover table = FindTable(flip.Key, flip.Value, EnvironmentSourceDrain);
                if (table == null || !table.IsFlipped) continue;
                if ((TableWorldPosition(table) - flip.Value).sqrMagnitude > TablePushDistanceSq)
                    PublishTableFlip(table);
            }
        }

        private void TickClientTablePush(float dt)
        {
            if (!tableReplay.TakeClientPushTick(dt)) return;
            if (environmentState.tableFlipPositions.Count == 0 || !HasManualPeer) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return;
            Vector2 playerPosition = player.CenterPosition;
            RefreshPushScratch();
            foreach (KeyValuePair<int, Vector2> flip in environmentState.tablePushScratch)
            {
                byte direction;
                uint revision;
                if (!environmentState.tableDirections.TryGetValue(flip.Key, out direction)
                    || !environmentState.tableRevisions.TryGetValue(flip.Key, out revision)) continue;
                FlippableCover table = FindTable(flip.Key, flip.Value, EnvironmentSourceReporter);
                if (table == null || !table.IsFlipped || table.specRigidbody == null) continue;
                Vector2 now = TableWorldPosition(table);
                if (((Vector2)now - flip.Value).sqrMagnitude <= TablePushDistanceSq) continue;
                // Only a player standing at the table can move it, which also
                // filters physics jitter and remote-caused drift.
                if (!TablePushInReach(table, now, playerPosition)) continue;
                // Keep the last host pose until an authoritative reply arrives.
                // Advancing it on send makes one dropped report lose the push forever.
                SendTablePushReport(flip.Key, direction, revision, now);
            }
        }

        private void SendTablePushReport(int id, byte direction, uint revision, Vector2 position)
        {
            if (!HasManualPeer) return;
            byte[] packet = new byte[TableFlipPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgTableFlip;
            packet[6] = 1;  // push report, not an authoritative flip
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, revision);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = direction;
            packet[25] = 1;
            environmentState.tablePendingPushRevisions[id] = revision;
            SendWorldPacket(packet, manualPeer);
        }

        // Test entry: reports a pushed pose exactly as the drift reporter does,
        // so the client->host->everyone path can be exercised without relying
        // on native push physics inside a scripted run.
        public void ReportTablePushForTest(int id, Vector2 position)
        {
            if (!sessionStarted || !IsClient || id <= 0) return;
            byte direction;
            uint revision;
            if (!environmentState.tableDirections.TryGetValue(id, out direction)
                || !environmentState.tableRevisions.TryGetValue(id, out revision)) return;
            SendTablePushReport(id, direction, revision, position);
        }

        // Host: apply a teammate's reported push to the authoritative table
        // and rebroadcast it, so every process converges on one pose.
        private void HandleClientTablePush(byte[] packet, Peer connection)
        {
            if (packet.Length != TableFlipPacketSize || packet[6] != 1
                || packet[7] != ProtocolRevision) return;
            int id = BitConverter.ToInt32(packet, 8);
            uint reportedRevision = BitConverter.ToUInt32(packet, 12);
            byte direction = packet[24];
            if (id <= 0 || reportedRevision == 0 || packet[25] != 1 || !IsEnvironmentDirection(direction)) return;
            uint currentRevision;
            if (!environmentState.tableRevisions.TryGetValue(id, out currentRevision) || reportedRevision != currentRevision) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            FlippableCover table = FindTable(id, position, EnvironmentSourceHostPush);
            if (table == null || !table.IsFlipped || table.specRigidbody == null) return;
            if ((byte)table.DirectionFlipped != direction) return;
            // The reporting player has to be at the table they claim to push.
            Peer remote;
            if (connection == null || !remotePlayers.TryGetValue(connection.assignedSlot, out remote)
                || !remote.hasPos || !TablePushInReach(table, position, remote.netPos)) return;
            Vector3 previousPosition = table.transform.position;
            try
            {
                environmentState.replayQueue.BeginTableReplay();
                MoveTableToWorldPosition(table, position);
            }
            catch (Exception e)
            {
                // Do not let the movement scanner publish a half-applied pose.
                table.transform.position = previousPosition;
                EnvironmentLogThrottled("table-push-apply", "Table push apply failed: " + e.Message);
                return;
            }
            finally { environmentState.replayQueue.EndTableReplay(); }
            environmentState.tablePushReports++;
            PublishTableFlip(table, (byte)connection.assignedSlot);
            EnvironmentLogThrottled("table-push-report", "Pushed table id=" + id + " accepted from slot "
                + connection.assignedSlot + " at " + position);
        }

        public static void MajorDamagePostfix(MajorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || __instance.IsDestroyed) return;
            plugin.PublishBreakable(__instance, EnvironmentMajor, false, __instance.HitPoints);
        }

        private void PublishBreakable(Component component, byte kind, bool destroyed, float hitPoints,
            Vector2? majorBreakDirection = null)
        {
            if (component == null || !sessionStarted || IsClient) return;
            if (IsNpcPersonalReward(component)) return;
            if (kind == EnvironmentMajor && IsExcludedMajorEnvironmentView(component)) return;
            int id = EnvironmentId(kind, component);
            if (id <= 0) return;
            EnvironmentState state;
            if (environmentState.environmentStates.TryGetValue(id, out state))
            {
                if (destroyed && state.destroyed && state.kind == kind) return;
            }
            else
            {
                state = new EnvironmentState { id = id, kind = kind, position = component.transform.position };
                environmentState.environmentStates[id] = state;
            }
            state.kind = kind;
            state.position = component.transform.position;
            state.hitPoints = hitPoints;
            if (destroyed) state.majorBreakDirection = majorBreakDirection;
            Chest chest = component.GetComponent<Chest>();
            state.coopChest = chest != null
                && chest.overrideOpenAnimName == "coop_chest_open";
            state.destroyed |= destroyed;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            // One line per authoritative publication: the audit needs the
            // host's own view of what it published, not only what the clients
            // logged receiving.
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + kind + " destroyed=" + destroyed
                    + " revision=" + state.revision + " pos=" + state.position);
            PublishEnvironmentState(state, state.destroyed ? EnvironmentBroken : EnvironmentAlive);
        }

        // direction 携带悬挂物的 Trigger index；只有 Chest/Carried 用同一偏移携带 owner slot。
        private void PublishEnvironmentState(EnvironmentState state, byte status, byte direction = 0)
        {
            byte[] packet = BuildEnvironmentStatePacket(state, status, direction);
            if (state.kind == EnvironmentSellPit) SendSellPitSnapshot(state, packet);
            else BroadcastWorldPacket(packet);
            state.lastStatus = status;
            state.lastPublished = Time.unscaledTime;
            state.publishedAudience = environmentState.terminalAudience;
        }

        private byte[] BuildEnvironmentStatePacket(EnvironmentState state, byte status, byte direction = 0)
        {
            ShrineChestResult birth = state.bossRewardChest;
            byte[] packet = new byte[birth == null ? EnvironmentPacketSize : BossRewardChestPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)state.id));
            ProjectileWire.WriteUInt32(packet, 12, state.revision);
            ProjectileWire.WriteSingle(packet, 16, state.position.x);
            ProjectileWire.WriteSingle(packet, 20, state.position.y);
            packet[24] = status;
            packet[25] = state.kind;
            packet[27] = (byte)((state.coopChest ? 1 : 0) | (state.chestRevival ? 2 : 0) | (state.truthChest ? 4 : 0)
                | (birth != null ? 8 : 0));
            ProjectileWire.WriteSingle(packet, 28, state.hitPoints);
            if (direction != 0) packet[EnvironmentFlipDirectionOffset] = direction;
            if (state.kind == EnvironmentTrap && status == EnvironmentTriggered)
            {
                if (state.flamePipeEndsAt.HasValue)
                {
                    packet[27] = 1;
                    ProjectileWire.WriteSingle(packet, 32, Math.Max(0f, state.flamePipeEndsAt.Value - BraveTime.ScaledTimeSinceStartup));
                }
                ProjectileWire.WriteUInt32(packet, 36, state.moduleShotHash);
            }
            if (state.kind == EnvironmentChest && status == EnvironmentChestCarried)
            {
                packet[EnvironmentFlipDirectionOffset] = state.chestCarrySlot;
                ProjectileWire.WriteUInt32(packet, 32, state.chestCarryToken);
            }
            else if (state.kind == EnvironmentChest && status == EnvironmentChestFuseLit)
            {
                // Lit-only extension inside the original 40 bytes. Legacy senders leave @32 zero.
                packet[32] = 1;
                ProjectileWire.WriteSingle(packet, 36,
                    Mathf.Clamp(state.fuseEndsAt - BraveTime.ScaledTimeSinceStartup, 0f, ChestFuseDuration));
            }
            else if (state.kind == EnvironmentMajor && status == EnvironmentBroken && state.majorBreakDirection.HasValue)
            {
                // Major/Broken only: @26 distinguishes explicit zero velocity from a legacy packet.
                packet[26] = 1;
                ProjectileWire.WriteSingle(packet, 32, state.majorBreakDirection.Value.x);
                ProjectileWire.WriteSingle(packet, 36, state.majorBreakDirection.Value.y);
            }
            // Table births use @32 for their stable pickup source, never the environment ID at @8.
            else if (state.kind == EnvironmentTableSpawn && status == EnvironmentSpawned)
            {
                ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)state.tableSourceWire));
                ProjectileWire.WriteUInt32(packet, 36, unchecked((uint)state.tableMajorId));
            }
            if (birth != null)
            {
                packet[40] = birth.prefab; packet[41] = birth.lootKind;
                packet[42] = birth.chestType; packet[43] = birth.identifier;
                ProjectileWire.WriteUInt16(packet, 44, birth.flags);
                ProjectileWire.WriteSingle(packet, 46, birth.z);
            }
            return packet;
        }

        private void HandleEnvironmentState(byte[] packet)
        {
            if (IsClient && packet.Length >= RatTrapdoorWire.Header && packet[25] == RatTrapdoorWire.EnvironmentKind)
            {
                if (packet[24] == RatTrapdoorWire.State) HandleRatTrapdoorState(RatTrapdoorWire.Read(packet));
                return;
            }
            if (IsClient && packet.Length >= CompatCustomChestWire.Header && packet[25] == CompatCustomChestWire.EnvironmentKind)
            {
                HandleCustomChestVisualState(packet);
                return;
            }
            if (IsClient && packet.Length >= CompatChestReconnectWire.Header && packet[25] == CompatChestReconnectWire.EnvironmentKind)
            {
                HandleCompatChestReconnectSnapshot(packet);
                return;
            }
            if (!IsClient || (packet.Length != EnvironmentPacketSize && packet.Length != BossRewardChestPacketSize)
                || packet[7] != ProtocolRevision) return;
            bool hasBirth = packet[25] == EnvironmentChest && (packet[27] & 8) != 0;
            if (hasBirth != (packet.Length == BossRewardChestPacketSize)) return;
            if (hasBirth && (packet[40] < 1 || packet[41] < 1 || packet[41] > 2
                || packet[42] > 2 || packet[43] > 2 || BitConverter.ToUInt16(packet, 44) > 127
                || !IsFinite(BitConverter.ToSingle(packet, 46)))) return;
            if (packet[25] == RatMazeWire.EnvironmentKind)
            {
                HandleRatMazeState(packet);
                return;
            }
            if (packet[25] == RatBossRoomWire.EnvironmentKind)
            {
                HandleRatBossRoomPacket(packet);
                return;
            }
            if (packet[25] == NpcBlocknerWire.EnvironmentKind)
            {
                HandleNpcBlocknerState(packet);
                return;
            }
            if (packet[25] == EnvironmentSellPit)
            {
                HandleSellPitState(packet);
                return;
            }
            if (packet[25] == EnvironmentCursePot)
            {
                HandleCursePotState(packet);
                return;
            }
            if (packet[25] == DemonFaceWaterWire.EnvironmentKind)
            {
                HandleDemonFaceWaterState(DemonFaceWaterWire.Read(packet));
                return;
            }
            if (packet[25] == CrestDoorWire.EnvironmentKind)
            {
                HandleCrestDoorState(packet);
                return;
            }
            if (packet[25] == KickableWire.EnvironmentKind)
            {
                HandleKickableState(packet);
                return;
            }
            if (packet[25] == FireplaceWire.EnvironmentKind)
            {
                HandleFireplaceState(packet);
                return;
            }
            if (packet[25] == PressureDoorWire.EnvironmentKind)
            {
                HandlePressureDoorState(packet);
                return;
            }
            if (packet[25] == TorchWire.EnvironmentKind)
            {
                HandleTorchState(TorchWire.Read(packet));
                return;
            }
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            byte status = packet[24], kind = packet[25];
            // Damaged is a client->host request direction only; clients only
            // ever receive alive/broken/spawned/opened broadcasts.  R87 adds one
            // more host->client status for the column's cracked intermediate
            // stage, which is why that one (kind,status) pair is carved out of
            // the "status > EnvironmentTriggered" ceiling.  A column admits ONLY
            // its two authoritative statuses (cracked / broken); any other
            // status for that kind is rejected here and again at replay.
            if (id <= 0 || revision == 0 || packet[27] > (kind == EnvironmentChest ? 15 : 3)
                || (status > EnvironmentTriggered && !(kind == EnvironmentColumn && status == EnvironmentColumnCracked)
                    && !(kind == EnvironmentChest && (status == EnvironmentChestCarried
                        || status == EnvironmentTruthChestUnsealed || IsChestFuseStatus(status)
                        || status == EnvironmentChestMimicTransformed)))
                || (kind != EnvironmentPedestal && (kind < EnvironmentMinor || kind > EnvironmentColumn))
                || (kind == EnvironmentColumn && status != EnvironmentColumnCracked && status != EnvironmentBroken)
                || (kind == EnvironmentDragunBridge && status != EnvironmentTriggered)) return;
            if (kind == EnvironmentChest && status == EnvironmentChestMimicTransformed
                && (packet[EnvironmentFlipDirectionOffset] != 0 || (packet[27] & 4) != 0)) return;
            if (kind == EnvironmentPedestal
                && (status != EnvironmentBroken || packet[EnvironmentFlipDirectionOffset] != 0 || packet[27] != 0)) return;
            if (kind == EnvironmentChest && status == EnvironmentChestCarried
                && (packet[EnvironmentFlipDirectionOffset] > MaxPeers || BitConverter.ToUInt32(packet, 32) == 0u)) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            float hitPoints = BitConverter.ToSingle(packet, 28);
            if (!IsFinite(position.x) || !IsFinite(position.y) || float.IsNaN(hitPoints) || float.IsInfinity(hitPoints)) return;
            if (kind == EnvironmentTrap && status == EnvironmentTriggered
                && packet[EnvironmentFlipDirectionOffset] == RadialSlowInterfaceTrapAction)
            {
                ReceiveRadialSlowVisualTrap(packet, revision);
                return;
            }
            EnvironmentState old;
            environmentState.environmentStates.TryGetValue(id, out old);
            // Keep the stronger terminal, including while recovery is holding
            // native replay. Never borrow a revision from the other component.
            if (old != null && old.kind == kind && ChestEndFor(kind, status) < ChestEndFor(kind, old.lastStatus))
                return;
            float? flamePipeEndsAt = null;
            if (kind == EnvironmentTrap && status == EnvironmentTriggered && packet[27] == 1)
            {
                float remaining = BitConverter.ToSingle(packet, 32);
                if (!IsFinite(remaining) || remaining < 0f) return;
                flamePipeEndsAt = BraveTime.ScaledTimeSinceStartup + remaining;
                if (old != null && old.kind == kind && old.revision == revision && old.lastStatus == status
                    && old.flamePipeEndsAt.HasValue)
                    old.flamePipeEndsAt = Math.Min(old.flamePipeEndsAt.Value, flamePipeEndsAt.Value);
            }
            float fuseEndsAt = 0f;
            // End the fuse on the replica that started it, even across a recovery hold.
            Chest litChest = old != null && kind == EnvironmentChest
                && (status == EnvironmentChestFuseKilled || status == EnvironmentChestFuseExploded
                    || status == EnvironmentBroken || status == EnvironmentOpened)
                ? old.fuseChest : null;
            if (kind == EnvironmentChest && status == EnvironmentChestFuseLit)
            {
                float remaining = packet[32] == 1 ? BitConverter.ToSingle(packet, 36) : ChestFuseDuration;
                fuseEndsAt = BraveTime.ScaledTimeSinceStartup
                    + (float.IsNaN(remaining) ? ChestFuseDuration : Mathf.Clamp(remaining, 0f, ChestFuseDuration));
                // Same-revision snapshots can advance an active or deferred fuse, never rewind or relight it.
                if (old != null && old.kind == kind && old.lastStatus == status && old.revision == revision)
                    old.fuseEndsAt = Mathf.Min(old.fuseEndsAt, fuseEndsAt);
            }
            ShrineChestResult birth = hasBirth ? new ShrineChestResult {
                prefab = packet[40], lootKind = packet[41], chestType = packet[42], identifier = packet[43],
                flags = BitConverter.ToUInt16(packet, 44), x = position.x, y = position.y,
                z = BitConverter.ToSingle(packet, 46) } : old == null ? null : old.bossRewardChest;
            if (ClientRecoveryEnvironmentHeld())
            {
                bool affected = kind == EnvironmentMajor || kind == EnvironmentMinor || kind == EnvironmentObject
                    || kind == EnvironmentColumn
                    || (kind == EnvironmentPedestal && status == EnvironmentBroken)
                    || kind == EnvironmentChest && (hasBirth || status == EnvironmentOpened
                        || status == EnvironmentChestCarried || (packet[27] & 4) != 0
                        || status == EnvironmentBroken || IsChestFuseStatus(status)
                        || status == EnvironmentChestMimicTransformed);
                if (!affected) return;
                if (old != null && (old.kind != kind || unchecked((int)(revision - old.revision)) <= 0)) return;
                if (old != null) EnvironmentReplayEpisodeClear(id);
                environmentState.environmentStates[id] = new EnvironmentState {
                    id = id, kind = kind, revision = revision, position = position,
                    hitPoints = hitPoints, fuseEndsAt = fuseEndsAt, fuseChest = litChest,
                    destroyed = status == EnvironmentBroken
                        || (kind == EnvironmentChest && (status == EnvironmentChestFuseExploded || status == EnvironmentChestMimicTransformed)),
                    lastStatus = status,
                    terminalTrigger = kind == EnvironmentDragunBridge && old != null && old.terminalTrigger,
                    coopChest = (packet[27] & 1) != 0, chestRevival = (packet[27] & 2) != 0,
                    truthChest = (packet[27] & 4) != 0,
                    bossRewardChest = birth,
                    bossRewardChestSpawned = old != null && old.bossRewardChestSpawned,
                    bossRewardChestInstance = old == null ? null : old.bossRewardChestInstance,
                    chestCarrySlot = packet[EnvironmentFlipDirectionOffset],
                    chestCarryToken = status == EnvironmentChestCarried ? BitConverter.ToUInt32(packet, 32) : 0u
                };
                DeferEnvironmentReplay(id, packet);
                return;
            }
            if (environmentState.environmentStates.TryGetValue(id, out old))
            {
                if (old.kind != kind) return;
                if (kind == EnvironmentChest && old.lastStatus == EnvironmentChestCarried)
                {
                    if (status == EnvironmentChestCarried && !old.chestCarryApplied
                        && !environmentState.pendingEnvironmentReplays.ContainsKey(id))
                    {
                        if (!EnvironmentReplayAllowed()) DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                        else if (!ReplayRetiredChestCarry(id, old.position)) DeferEnvironmentReplay(id, packet);
                    }
                    return;
                }
                // R87 column regression gate: a column's destroyed ledger entry is
                // the irreversible terminal. A *newer* cracked revision after a
                // broken one is a broken host/reorder artifact and must not
                // regress the client back to the cracked visual (the destruction
                // still owns collision/passable/debris). Columns share the
                // EnvironmentBroken ledger, so this is the only place the
                // cracked-after-broken ordering can be tightened without a
                // per-kind revision space.
                if (kind == EnvironmentColumn && old.destroyed && status == EnvironmentColumnCracked)
                {
                    environmentState.replayQueue.RecordColumnRegression();
                    return;
                }
                if (unchecked((int)(revision - old.revision)) <= 0)
                {
                    // Retry a lost receipt, never a failed or deferred native application.
                    if (old.terminalApplied && revision == old.revision && status == old.lastStatus)
                        ConfirmEnvironmentApplied(packet);
                    if (revision == old.revision && status == old.lastStatus && old.replayOnSnapshotAt > 0f
                        && Time.unscaledTime >= old.replayOnSnapshotAt)
                    {
                        old.replayOnSnapshotAt = 0f;
                        DeferEnvironmentReplay(id, packet);
                    }
                    // ͬ版本的可信不可逆终态仍能结束遗留事务，但不得二次重放原生 Break。
                    if (revision == old.revision && old.destroyed && status == EnvironmentBroken
                        && kind >= EnvironmentMinor && kind <= EnvironmentObject)
                        ClearPendingEnvironmentRequestsForObject(id);
                    return;
                }
            }
            if (verboseLogs)
            {
                if (kind == EnvironmentTrap)
                    EnvironmentLogThrottled("trap-state", "Environment state id=" + id + " kind=" + kind
                        + " status=" + status + " revision=" + revision + " pos=" + position);
                else
                    LogBoth("Environment state id=" + id + " kind=" + kind + " status=" + status
                        + " revision=" + revision + " pos=" + position);
            }
            EnvironmentState state = new EnvironmentState { id = id, kind = kind, revision = revision,
                position = position, hitPoints = hitPoints, fuseEndsAt = fuseEndsAt, fuseChest = litChest,
                flamePipeEndsAt = flamePipeEndsAt,
                destroyed = status == EnvironmentBroken
                    || (kind == EnvironmentChest && (status == EnvironmentChestFuseExploded || status == EnvironmentChestMimicTransformed)),
                lastStatus = status,
                terminalTrigger = kind == EnvironmentDragunBridge && old != null && old.terminalTrigger,
                coopChest = kind == EnvironmentChest && (packet[27] & 1) != 0, chestRevival = (packet[27] & 2) != 0, truthChest = (packet[27] & 4) != 0,
                bossRewardChest = birth, bossRewardChestSpawned = old != null && old.bossRewardChestSpawned,
                bossRewardChestInstance = old == null ? null : old.bossRewardChestInstance };
            if (kind == EnvironmentChest && status == EnvironmentChestCarried)
            {
                state.chestCarrySlot = packet[EnvironmentFlipDirectionOffset];
                state.chestCarryToken = BitConverter.ToUInt32(packet, 32);
            }
            else if (kind == EnvironmentChest)
            {
                state.chestCarrySlot = old == null ? (byte)0 : old.chestCarrySlot;
                state.chestCarryToken = old == null ? 0u : old.chestCarryToken;
                state.chestCarryApplied = old != null && old.chestCarryApplied;
            }
            if (kind == EnvironmentTableSpawn && status == EnvironmentSpawned)
            {
                if (!ReadFoldingTableSource(state, BitConverter.ToInt32(packet, 32))) return;
                state.tableMajorId = BitConverter.ToInt32(packet, 36);
            }
            // A newer accepted revision owns replay, even when it applies immediately.
            // Retaining the older packet would let the deferred drain undo this state.
            ClearPendingEnvironmentReplay(id);
            environmentState.environmentStates[id] = state;
            if (kind == EnvironmentDragunBridge)
            {
                if (old != null && old.kind == kind)
                {
                    state.waitingDragunBridge = old.waitingDragunBridge;
                    state.dragunBridgeDiscoveryAt = old.dragunBridgeDiscoveryAt;
                }
                TryReplayDragunBridge(state);
                return;
            }
            // Alive synchronizes HP, not unacknowledged damage transactions.
            // Ignition and extinguishing do not answer a pending chest open.
            bool fuseUpdate = kind == EnvironmentChest && IsChestFuseStatus(status) && status != EnvironmentChestFuseExploded;
            if (status != EnvironmentAlive && !fuseUpdate)
                ClearPendingEnvironmentRequestsForObject(id, status == EnvironmentTruthChestUnsealed ? status : (byte)0,
                    kind == EnvironmentTrap && status == EnvironmentTriggered ? packet[EnvironmentFlipDirectionOffset] : (byte)0);
            if (status == EnvironmentAlive && kind != EnvironmentMajor) return;
            if (!EnvironmentReplayAllowed())
            {
                DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                return;
            }
            Component indexed = null;
            if (kind <= EnvironmentObject)
            {
                indexed = FindEnvironmentObject(id, kind, position, EnvironmentSourceState, indexedOnly: true);
                if (indexed == null)
                {
                    DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                    return;
                }
            }
            if (kind == EnvironmentChest && !TryReplayBossRewardChestBirth(id))
            {
                DeferEnvironmentReplay(id, packet);
                return;
            }
            if (status == EnvironmentSpawned && kind == EnvironmentChest) return;
            if (status == EnvironmentSpawned && kind == EnvironmentTableSpawn)
            {
                if (!environmentState.environmentKindWarm[EnvironmentTableSpawn]) DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                else if (!TrySpawnFoldingTable(state)) DeferEnvironmentReplay(id, packet);
                else environmentState.pendingEnvironmentStates.Remove(id);
                return;
            }
            if (status == EnvironmentOpened && kind == EnvironmentChest)
            {
                if (!TryReplayChestOpen(id, position)) DeferEnvironmentReplay(id, packet);
                else { environmentState.pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (kind == EnvironmentChest && IsChestFuseStatus(status))
            {
                if (!TryReplayChestFuse(id, position, status)) DeferEnvironmentReplay(id, packet);
                else { environmentState.pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (status == EnvironmentTriggered && kind == EnvironmentTrap)
            {
                if (!TryReplayEnvironmentState(packet)) DeferEnvironmentReplay(id, packet);
                else { environmentState.pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (status == EnvironmentAlive && kind == EnvironmentMajor)
            {
                if (!TryReplayMajorHitPoints(id, position, hitPoints, indexed)) DeferEnvironmentReplay(id, packet);
                else environmentState.pendingEnvironmentStates.Remove(id);
                return;
            }
            if (!TryReplayEnvironmentState(packet, indexed, indexedOnly: true)) DeferEnvironmentReplay(id, packet);
            else ConfirmEnvironmentApplied(packet);
        }

        private bool TryReplayEnvironmentState(byte[] packet, Component target = null, bool indexedOnly = false)
        {
            int id = BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (kind == EnvironmentChest && packet[24] == EnvironmentChestCarried)
                return ReplayRetiredChestCarry(id, position);
            if (kind == EnvironmentChest && packet[24] == EnvironmentTruthChestUnsealed)
                return TryReplayTruthChestUnseal(id);
            if (kind == EnvironmentChest && IsChestFuseStatus(packet[24]))
                return TryReplayChestFuse(id, position, packet[24]);
            if (kind == EnvironmentChest && packet[24] == EnvironmentBroken)
                return TryReplayBrokenChest(id, position);
            if (kind == EnvironmentChest && packet[24] == EnvironmentChestMimicTransformed)
                return TryReplayChestMimicTransformed(id, position);
            if (kind == EnvironmentPedestal && packet[24] == EnvironmentBroken)
                return TryReplayPedestalMimicTransformed(id, position);
            if (kind == EnvironmentTrap)
            {
                if (packet[EnvironmentFlipDirectionOffset] == GungeonEggActionHatch)
                {
                    GungeonEggItem egg = FindGungeonEgg(id, position);
                    return egg != null && TryReplayGungeonEggHatch(egg);
                }
                int jailEaten;
                bool jailReleased;
                if (TryDecodeBabyDragunJailAction(packet[EnvironmentFlipDirectionOffset], out jailEaten, out jailReleased))
                {
                    BabyDragunJailController jail = FindBabyDragunJail(id, position);
                    return jail != null && ApplyBabyDragunJailState(jail, jailEaten, jailReleased);
                }
                int bridgeGen;
                if (TryDecodeInvisibleBridgeGeneration(packet[EnvironmentFlipDirectionOffset], out bridgeGen))
                {
                    InvisibleBridgeMaker bridge = FindInvisibleBridge(id, position);
                    return bridge != null && ApplyClientInvisibleBridge(bridge, id, bridgeGen);
                }
                float lookupRefreshAt = trapIndexRefreshAt;
                float? flamePipeEndsAt = environmentState.environmentStates[id].flamePipeEndsAt;
                if (flamePipeEndsAt.HasValue)
                    return TryBurstFlamePipe(FindFlamePipe(id, position, lookupRefreshAt),
                        flamePipeEndsAt.Value - BraveTime.ScaledTimeSinceStartup);
                BasicTrapController trap = FindTrap(id, position);
                uint moduleShotHash = BitConverter.ToUInt32(packet, 36);
                // Only non-timer projectile traps publish a shot fingerprint on an ordinary trigger.
                if (packet[EnvironmentFlipDirectionOffset] == 0 && moduleShotHash != 0
                    && (!(trap is ProjectileTrapController) || trap.triggerMethod == BasicTrapController.TriggerMethod.Timer))
                    return false;
                if (trap != null)
                {
                    if (DiscardExpiredTrapReplay(id)) return false;
                    int curState = ChallengeTrapPhase != null ? Convert.ToInt32(ChallengeTrapPhase.GetValue(trap)) : 0;
                    int action = ClassifyBasicTrapReplayState(curState,
                        trap.triggerMethod == BasicTrapController.TriggerMethod.Timer);
                    if (action == 0) return true;
                    try
                    {
                        environmentState.replayQueue.BeginTrapReplay();
                        replayingModuleTrap = trap as ProjectileTrapController;
                        replayingModuleHash = moduleShotHash;
                        if (action == 2 && ChallengeTrapSetState != null && ChallengeTrapPhase != null)
                            ChallengeTrapSetState.Invoke(trap, new object[] { Enum.ToObject(ChallengeTrapPhase.FieldType, 0) });
                        trap.Trigger();
                        return true;
                    }
                    finally
                    {
                        replayingModuleTrap = null;
                        replayingModuleHash = 0;
                        environmentState.replayQueue.EndTrapReplay();
                    }
                }
                HangingObjectController hanging = FindHanging(id, position);
                if (hanging != null)
                {
                    try
                    {
                        environmentState.replayQueue.BeginTrapReplay();
                        if (CallHangingFall(hanging))
                        {
                            EnvironmentLogThrottled("hanging-replay", "Environment replay id=" + id
                                + " hanging fall index=" + packet[EnvironmentFlipDirectionOffset]);
                            return true;
                        }
                    }
                    finally { environmentState.replayQueue.EndTrapReplay(); }
                }
                // Hanging objects also send an index in this byte. Resolve them before decoding dedicated actions.
                bool altState;
                if (TryDecodeMineCartSwitchDirection(packet[EnvironmentFlipDirectionOffset], out altState))
                {
                    MineCartSwitch mineSwitch = FindMineCartSwitch(id, position, lookupRefreshAt);
                    return mineSwitch != null && ApplyMineCartSwitchRoomState(mineSwitch, altState);
                }
                bool brazierBreak;
                float bx, by;
                if (TryDecodeBrazierAction(packet[EnvironmentFlipDirectionOffset], out brazierBreak, out bx, out by))
                {
                    BrazierController brazier = FindBrazier(id, position, lookupRefreshAt);
                    if (brazier == null) return false;
                    // A local roll can break the brazier before the host's earlier flip is replayed.
                    if (!brazierBreak && brazier.specRigidbody != null && !brazier.specRigidbody.enabled) return true;
                    try
                    {
                        environmentState.replayQueue.BeginTrapReplay();
                        return brazierBreak ? ApplyBrazierBreak(brazier) : ApplyBrazierFlip(brazier, new Vector2(bx, by), false);
                    }
                    finally { environmentState.replayQueue.EndTrapReplay(); }
                }
                ForgeCrushDoorController crushDoor = FindCrushDoor(id, position, lookupRefreshAt);
                if (crushDoor != null)
                {
                    if (DiscardExpiredTrapReplay(id)) return false;
                    try { environmentState.replayQueue.BeginTrapReplay(); return TryStartCrushDoor(crushDoor); }
                    finally { environmentState.replayQueue.EndTrapReplay(); }
                }
                // Older senders omitted the duration. Only an exact ID distinguishes their pipe from an ordinary trap.
                ForgeFlamePipeController legacyPipe = cachedFlamePipes.FindExact(id, position, true);
                if (legacyPipe != null) return TryBurstFlamePipe(legacyPipe);
                AlarmMushroom alarm = FindAlarmMushroom(id, position, lookupRefreshAt);
                if (alarm != null) return TryReplayAlarmMushroomVisuals(alarm);
                SimpleSecretRoomTrigger secretSwitch = FindSimpleSecretSwitch(id, position);
                if (secretSwitch != null) return ApplySimpleSecretSwitch(secretSwitch);
                InteractableDoorController interactableDoor = FindInteractableDoor(id, position);
                if (interactableDoor != null) return ApplyInteractableDoor(interactableDoor);
                ComplexSecretRoomTrigger complexSecret = FindComplexSecretTrigger(id, position);
                if (complexSecret != null) return ApplyComplexSecretTrigger(complexSecret);
                return false;
            }
            if (kind == EnvironmentColumn)
            {
                // Columns use a dedicated find (not the generic index); replay
                // applies only visual/collision/passable/debris, never the native
                // Destroyed branch's Exploder.Explode (the damage authority).
                byte columnStatus = packet[24];
                BreakableColumn column = FindColumn(id, position);
                if (column == null) return false;
                return ReplayColumnState(column, columnStatus);
            }
            if (target == null) target = FindEnvironmentObject(id, kind, position, EnvironmentSourceState, indexedOnly);
            if (verboseLogs)
                EnvironmentLogThrottled("env-target", "Environment target id=" + id + " kind=" + kind + " found=" + (target != null));
            if (target == null) return false;
            try
            {
                environmentState.replayQueue.BeginEnvironmentReplay();
                if (kind == EnvironmentMinor)
                {
                    MinorBreakable minor = (MinorBreakable)target;
                    bool goop = minor.goopsOnBreak;
                    if (!PrepareKickableBreak(minor, position)) return false;
                    // The host's fairy (if any) arrives through enemy sync; a
                    // local replay must not roll its own pot-fairy spawn.
                    bool fairy = minor.canSpawnFairy;
                    minor.canSpawnFairy = false;
                    try { minor.Break(); }
                    finally
                    {
                        minor.canSpawnFairy = fairy;
                        if (!minor.IsBroken) minor.goopsOnBreak = goop;
                    }
                    return minor.IsBroken;
                }
                else if (kind == EnvironmentMajor)
                {
                    return TryReplayBrokenMajor((MajorBreakable)target, id, position, packet);
                }
                else if (kind == EnvironmentObject)
                    ((BreakableObject)target).Break();
                return true;
            }
            catch (Exception e) { LogBoth("Environment replay failed: " + e.Message); return false; }
            finally { environmentState.replayQueue.EndEnvironmentReplay(); replayingCoopChestBreak = false; }
        }

        private bool TryReplayBrokenMajor(MajorBreakable major, int id, Vector2 position, byte[] packet)
        {
            Chest chest = major.GetComponent<Chest>();
            if (chest != null && CurrentChestEnd(chest, 0) == ChestEnd.Retired) return true;
            if (major.IsDestroyed)
                return chest == null || TrackChestEnd(chest, ChestEnd.Broken, null, false);
            if (BossRewardChestSpawning(chest)) return false;
            if (chest != null && ChangeCoopChest(chest, environmentState.environmentStates[id].coopChest).routine != null) return false;
            replayingCoopChestBreak = chest != null && environmentState.environmentStates[id].chestRevival;
            Vector2? direction = null;
            if (packet[24] == EnvironmentBroken && packet[26] == 1)
                direction = ClampMajorBreakDirection(new Vector2(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36)));
            if (chest != null) StopChestIdle(chest);
            major.Break(direction ?? position - (Vector2)major.transform.position);
            return major.IsDestroyed && (chest == null || TrackChestEnd(chest, ChestEnd.Broken, null, true));
        }

        private bool ReadFoldingTableSource(EnvironmentState state, int wire)
        {
            FoldingTableItem item = ReadActiveItem(wire) as FoldingTableItem;
            if (item == null || item.TableToSpawn == null) return false;
            state.tableSourceWire = wire;
            state.tablePrefab = item.TableToSpawn;
            return true;
        }

        private EnvironmentState BrokenFoldingTable(EnvironmentState birth)
        {
            EnvironmentState major;
            return birth.tableMajorId > 0 && environmentState.environmentStates.TryGetValue(birth.tableMajorId, out major)
                && major.kind == EnvironmentMajor && major.destroyed ? major : null;
        }

        private bool TrySpawnFoldingTable(EnvironmentState state)
        {
            int id = state.id;
            Vector2 position = state.position;
            // Repeated births match the same table even after a push. A nearby scene table is not it.
            if (!environmentState.environmentKindWarm[EnvironmentTableSpawn])
            {
                if (!EnvironmentIndexRebuild(EnvironmentTableSpawn, EnvironmentIndexRebuildSeconds)) return false;
            }
            else if (!EnvironmentScanAllowed()) return false;
            foreach (FlippableCover tableCover in environmentState.tableList)
                if (tableCover != null && TableId(tableCover) == id) return true;

            // A break can overtake its table on the state channel. A late birth
            // must not resurrect a replica whose terminal state is already known.
            EnvironmentState major = BrokenFoldingTable(state);
            if (major != null)
            {
                byte[] pending;
                if (verboseLogs) LogBoth("Table already broken id=" + id + " major=" + major.id);
                if (environmentState.pendingTableFlips.Remove(id)) EnvironmentTableFlipEpisodeClear(id);
                if (environmentState.pendingEnvironmentReplays.TryGetValue(major.id, out pending))
                {
                    ClearPendingEnvironmentReplay(major.id);
                    ConfirmEnvironmentApplied(pending);
                }
                return true;
            }
            RoomHandler room = null;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                    room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor));
            }
            catch { }
            if (room == null) return false;
            GameObject go = UnityEngine.Object.Instantiate(state.tablePrefab.gameObject, position, Quaternion.identity);
            go.name = "EtgmReplicaTable";
            FlippableCover cover = go.GetComponent<FlippableCover>();
            try
            {
                room.RegisterInteractable(cover);
                cover.ConfigureOnPlacement(room);
                SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Initialize();
                    OnTeleportedObstacleReinitialized(body);
                }
                if (cover.sprite == null || cover.spriteAnimator == null) cover.Start();
                if (cover.sprite != null && cover.spriteAnimator != null)
                {
                    if (environmentState.environmentSceneObjects.Add(cover)) environmentState.tableList.Add(cover);
                    BindFoldingTable(state, cover, go.GetComponentInChildren<MajorBreakable>());
                    if (verboseLogs) LogBoth("Table replica id=" + id + " major=" + state.tableMajorId + " at=" + position);
                    return true;
                }
                EnvironmentLogThrottled("table-sprite", "Table sprite or animator unavailable id=" + id);
            }
            catch (Exception error)
            {
                EnvironmentLogThrottled("table-placement", "Table placement failed id=" + id + " " + error.Message);
            }
            room.DeregisterInteractable(cover);
            UnityEngine.Object.Destroy(go);
            return false;
        }

        // The authoritative creation of a *room object* that an active item asked for (R9.9, profile 9).
        // It is the same object the item's own `DoEffect` creates and it is made with the same calls the
        // item makes (instantiate the item's own prefab at the resolved cell, register it as the room's
        // interactable, configure it on placement, initialize its body, register the overlapping
        // ghost-collision exceptions), and it is then published through the *existing* environment
        // contract: the same ledger entry, the same kind and the same stable id the flip and break paths
        // already use.  That is the point of the profile - the created object is a first-class member of
        // the contract from the moment it exists, not a special case with its own channel.
        private FlippableCover SpawnFoldingTableAuthoritative(Vector2 cell, FoldingTableItem asset)
        {
            int wire = ActiveItemWireId(asset.PickupObjectId);
            if (wire < 0) return null;
            GameObject go;
            try { go = UnityEngine.Object.Instantiate(asset.TableToSpawn.gameObject, cell, Quaternion.identity); }
            catch (Exception error)
            {
                LogBoth("Authoritative room object instantiate failed: " + error.Message);
                return null;
            }
            FlippableCover cover = go.GetComponent<FlippableCover>();
            if (cover == null)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object failed: the item's own prefab is not a folding table");
                return null;
            }
            RoomHandler room = null;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                    room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell.ToIntVector2(VectorConversions.Floor));
            }
            catch { }
            if (room == null)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object failed: no room at " + cell);
                return null;
            }
            try
            {
                room.RegisterInteractable(cover);
                cover.ConfigureOnPlacement(room);
                SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Initialize();
                    PhysicsEngine engine = PhysicsEngine.Instance;
                    if (engine != null) engine.RegisterOverlappingGhostCollisionExceptions(body);
                }
            }
            catch (Exception error)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object setup failed: " + error.Message);
                return null;
            }
            PublishFoldingTable(cover, wire);
            LogBoth("Authoritative room object created id=" + TableId(cover) + " at " + cover.transform.position
                + " room=" + (room.area != null && room.area.PrototypeRoomName != null
                    ? room.area.PrototypeRoomName : "unknown"));
            return cover;
        }

        private void PublishFoldingTable(FlippableCover cover, int wire)
        {
            // A cell can be reused after a push or a break. Neither the flip
            // history nor the breakable of the previous placement belongs to this one.
            EnvironmentState state = new EnvironmentState { id = AvailableFoldingId(TableId(cover), cover),
                kind = EnvironmentTableSpawn, revision = 1, position = cover.transform.position, tableSourceWire = wire };
            environmentState.environmentStates[state.id] = state;
            MajorBreakable major = cover.GetComponentInChildren<MajorBreakable>();
            if (major != null) state.tableMajorId = AvailableFoldingId(EnvironmentId(EnvironmentMajor, major), major);
            BindFoldingTable(state, cover, major);
            PublishEnvironmentState(state, EnvironmentSpawned);
            if (verboseLogs) LogBoth("Table birth id=" + state.id + " major=" + state.tableMajorId + " at=" + state.position);
        }

        private int AvailableFoldingId(int id, Component instance)
        {
            Component indexed;
            while (id == 0 || environmentState.environmentStates.ContainsKey(id)
                || (environmentState.environmentIndex.TryGetValue(id, out indexed) && indexed != instance))
                id = id == int.MaxValue ? 1 : id + 1;
            return id;
        }

        private void BindFoldingTable(EnvironmentState state, FlippableCover cover, MajorBreakable major)
        {
            environmentState.environmentTableIdByInstance[cover.GetInstanceID()] = state.id;
            IndexEnvironmentObject(state.id, cover);
            // Older births leave the last word zero and use the ordinary scene identity.
            if (major == null || state.tableMajorId <= 0) return;
            environmentState.environmentFrozenIdByInstance[major.GetInstanceID()] = new FrozenEnvironmentId {
                kind = EnvironmentMajor, id = state.tableMajorId };
            environmentState.environmentIndexMissingUntil.Remove(state.tableMajorId);
            IndexEnvironmentObject(state.tableMajorId, major);
        }

        public void PublishExistingTableForTest(FlippableCover cover, FoldingTableItem source)
        {
            if (cover == null || source == null || IsClient || !sessionStarted) return;
            int wire = ActiveItemWireId(source.PickupObjectId);
            if (wire >= 0) PublishFoldingTable(cover, wire);
        }

        public static void FoldingTablePrePrefix()
        {
            tablesBeforeFoldingEffect.Clear();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted) return;
            foreach (FlippableCover cover in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                if (cover != null) tablesBeforeFoldingEffect.Add(cover);
        }

        public static void FoldingTablePostfix(FoldingTableItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted)
            {
                tablesBeforeFoldingEffect.Clear();
                return;
            }
            int wire = plugin.ActiveItemWireId(__instance.PickupObjectId);
            if (wire >= 0)
                foreach (FlippableCover cover in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                {
                    if (cover == null || tablesBeforeFoldingEffect.Contains(cover)) continue;
                    plugin.PublishFoldingTable(cover, wire);
                    plugin.LogBoth("Folding table spawned published at " + cover.transform.position);
                }
            tablesBeforeFoldingEffect.Clear();
        }
    }
}
