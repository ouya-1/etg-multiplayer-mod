using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct ProjectileReflectionParticipant : IEquatable<ProjectileReflectionParticipant>
    {
        public readonly byte Slot;
        public readonly Guid Incarnation;
        public readonly uint ConnectionGeneration;

        public ProjectileReflectionParticipant(byte slot, Guid incarnation, uint connectionGeneration)
        {
            Slot = slot;
            Incarnation = incarnation;
            ConnectionGeneration = connectionGeneration;
        }

        public bool IsValid
        {
            get { return Slot < 4 && Incarnation != Guid.Empty && ConnectionGeneration != 0u; }
        }

        public bool Equals(ProjectileReflectionParticipant other)
        {
            return Slot == other.Slot && Incarnation == other.Incarnation
                && ConnectionGeneration == other.ConnectionGeneration;
        }

        public override bool Equals(object obj)
        {
            return obj is ProjectileReflectionParticipant && Equals((ProjectileReflectionParticipant)obj);
        }

        public override int GetHashCode()
        {
            return ((Incarnation.GetHashCode() * 397) ^ Slot) * 397 ^ (int)ConnectionGeneration;
        }
    }

    public struct ProjectileReflectionLease : IEquatable<ProjectileReflectionLease>
    {
        public readonly Guid WireSession;
        public readonly Guid Branch;
        public readonly Guid AuthorityIncarnation;
        public readonly ushort Floor;
        public readonly uint ProjectileId;
        public readonly ulong Version;

        public ProjectileReflectionLease(Guid wireSession, Guid branch, Guid authorityIncarnation,
            ushort floor, uint projectileId, ulong version)
        {
            WireSession = wireSession;
            Branch = branch;
            AuthorityIncarnation = authorityIncarnation;
            Floor = floor;
            ProjectileId = projectileId;
            Version = version;
        }

        public bool IsValid
        {
            get
            {
                return WireSession != Guid.Empty && AuthorityIncarnation != Guid.Empty
                    && Floor != 0 && ProjectileId != 0u && Version != 0UL;
            }
        }

        public bool SameProjectile(ProjectileReflectionLease other)
        {
            return WireSession == other.WireSession && Branch == other.Branch
                && AuthorityIncarnation == other.AuthorityIncarnation && Floor == other.Floor
                && ProjectileId == other.ProjectileId;
        }

        public bool Equals(ProjectileReflectionLease other)
        {
            return SameProjectile(other) && Version == other.Version;
        }

        public override bool Equals(object obj)
        {
            return obj is ProjectileReflectionLease && Equals((ProjectileReflectionLease)obj);
        }

        public override int GetHashCode()
        {
            int hash = WireSession.GetHashCode() * 397 ^ Branch.GetHashCode();
            hash = hash * 397 ^ AuthorityIncarnation.GetHashCode();
            hash = hash * 397 ^ Floor;
            hash = hash * 397 ^ (int)ProjectileId;
            return hash * 397 ^ Version.GetHashCode();
        }

        public ProjectileReflectionLease Next()
        {
            if (!IsValid || Version == ulong.MaxValue)
                throw new InvalidOperationException("Reflection lease exhausted; replace the namespace.");
            return new ProjectileReflectionLease(WireSession, Branch, AuthorityIncarnation,
                Floor, ProjectileId, Version + 1UL);
        }
    }

    public sealed class ProjectileReflectionRequest
    {
        public readonly ProjectileReflectionLease ExpectedLease;
        public readonly ProjectileReflectionParticipant Requester;
        public readonly ulong DeliverySequence;
        public readonly TransactionKey Key;
        public readonly uint PayloadHash;

        public ProjectileReflectionRequest(ProjectileReflectionLease expectedLease,
            ProjectileReflectionParticipant requester, ulong deliverySequence, ulong transactionId,
            uint payloadHash)
        {
            ExpectedLease = expectedLease;
            Requester = requester;
            DeliverySequence = deliverySequence;
            Key = new TransactionKey(expectedLease.Branch, requester.Incarnation,
                TransactionDomains.ProjectileReflection, transactionId);
            PayloadHash = payloadHash;
        }

        public bool IsValid
        {
            get
            {
                return ExpectedLease.IsValid && Requester.IsValid && DeliverySequence != 0UL
                    && DeliverySequence != ulong.MaxValue && Key.IsValid && PayloadHash != 0u;
            }
        }

        public bool SameCommand(ProjectileReflectionRequest other)
        {
            return other != null && ExpectedLease.Equals(other.ExpectedLease)
                && Requester.Equals(other.Requester) && Key.Equals(other.Key)
                && PayloadHash == other.PayloadHash;
        }

        public bool SameDelivery(ProjectileReflectionRequest other)
        {
            return SameCommand(other) && DeliverySequence == other.DeliverySequence;
        }
    }

    public sealed class ProjectileReflectionGrant
    {
        public readonly ProjectileReflectionRequest Request;
        public readonly ProjectileReflectionLease Lease;
        public readonly ProjectileReflectionParticipant PreviousHolder;
        public readonly uint ReleasedStateHash;

        internal ProjectileReflectionGrant(ProjectileReflectionRequest request,
            ProjectileReflectionParticipant previousHolder, uint releasedStateHash)
        {
            if (request == null || !request.IsValid || !previousHolder.IsValid || releasedStateHash == 0u)
                throw new ArgumentException("Invalid reflection grant.");
            Request = request;
            Lease = request.ExpectedLease.Next();
            PreviousHolder = previousHolder;
            ReleasedStateHash = releasedStateHash;
        }

        public bool SameGrant(ProjectileReflectionGrant other)
        {
            return other != null && Request.SameDelivery(other.Request) && Lease.Equals(other.Lease)
                && PreviousHolder.Equals(other.PreviousHolder) && ReleasedStateHash == other.ReleasedStateHash;
        }
    }

    public enum ProjectileReflectionPhase
    {
        Stable,
        AwaitingRelease,
        AwaitingApplication,
        Indeterminate,
        Retired
    }

    // One projectile lifetime. Delivery streams are per requester and this projectile;
    // a new binding, recovery namespace or pooled birth must create a new instance.
    public sealed class ProjectileReflectionHandoff
    {
        public const int MaximumParticipants = 4;
        private const uint RejectedStaleLease = 1u;
        private const uint RejectedIneligible = 2u;
        private const uint RejectedExhausted = 3u;

        private sealed class Record
        {
            public ProjectileReflectionRequest Request;
            public Stream Stream;
            public ProjectileReflectionGrant Grant;
        }

        private sealed class Stream
        {
            public readonly ReliableTransactionReceiver Receiver = new ReliableTransactionReceiver();
            public readonly Dictionary<ulong, Record> BySequence = new Dictionary<ulong, Record>();
            public readonly Dictionary<ulong, Record> ByTransaction = new Dictionary<ulong, Record>();
            public readonly Queue<ulong> Terminals = new Queue<ulong>();
            public ulong HighestTransaction;
        }

        private readonly Dictionary<ProjectileReflectionParticipant, Stream> streams =
            new Dictionary<ProjectileReflectionParticipant, Stream>();
        private readonly Dictionary<byte, ProjectileReflectionParticipant> participants =
            new Dictionary<byte, ProjectileReflectionParticipant>();
        private ProjectileReflectionLease currentLease;
        private ProjectileReflectionParticipant holder;
        private readonly ProjectileReflectionParticipant authority;
        private ProjectileReflectionPhase phase;
        private Record pending;

        public ProjectileReflectionHandoff(ProjectileReflectionLease initialLease,
            ProjectileReflectionParticipant initialHolder)
        {
            if (!initialLease.IsValid || !initialHolder.IsValid)
                throw new ArgumentException("Invalid reflection authority identity.");
            currentLease = initialLease;
            holder = initialHolder;
            authority = initialHolder;
            participants.Add(initialHolder.Slot, initialHolder);
        }

        public ProjectileReflectionLease CurrentLease { get { return currentLease; } }
        public ProjectileReflectionParticipant Holder { get { return holder; } }
        public ProjectileReflectionPhase Phase { get { return phase; } }
        public int ParticipantCount { get { return participants.Count; } }

        private static TransactionReceiveResult Reply(ProjectileReflectionRequest request,
            byte outcome, byte state, string reason)
        {
            return new TransactionReceiveResult {
                Seq = request == null ? 0UL : request.DeliverySequence,
                Outcome = outcome, State = state, Reason = reason
            };
        }

        public TransactionReceiveResult Receive(ProjectileReflectionRequest request,
            ProjectileReflectionParticipant authenticatedSource, float now, bool eligible)
        {
            if (request == null || !request.IsValid || !authenticatedSource.Equals(request.Requester)
                || float.IsNaN(now) || float.IsInfinity(now))
                return Reply(request, ReceiveOutcome.RejectInvalid, TxnState.Unknown, "invalid-reflection-request");
            if (phase == ProjectileReflectionPhase.Retired || !currentLease.SameProjectile(request.ExpectedLease))
                return Reply(request, ReceiveOutcome.RejectInvalid, TxnState.Unknown, "stale-reflection-namespace");

            ProjectileReflectionParticipant knownParticipant;
            if (participants.TryGetValue(authenticatedSource.Slot, out knownParticipant)
                && !knownParticipant.Equals(authenticatedSource))
                return Reply(request, ReceiveOutcome.RejectInvalid, TxnState.Unknown, "stale-reflection-binding");
            Stream stream;
            if (!streams.TryGetValue(authenticatedSource, out stream))
            {
                if (!participants.ContainsKey(authenticatedSource.Slot))
                {
                    if (participants.Count >= MaximumParticipants)
                        return Reply(request, ReceiveOutcome.Busy, TxnState.Unknown, "reflection-participant-capacity");
                    participants.Add(authenticatedSource.Slot, authenticatedSource);
                }
                stream = new Stream();
                streams.Add(authenticatedSource, stream);
            }

            Record known;
            if (stream.BySequence.TryGetValue(request.DeliverySequence, out known)
                || stream.ByTransaction.TryGetValue(request.Key.TxnId, out known))
            {
                if (!known.Request.SameCommand(request))
                    return Reply(request, ReceiveOutcome.ProtocolError, stream.Receiver.StateOfSequence(
                        known.Request.DeliverySequence), "same-reflection-identity-different-command");
                if (known.Request.DeliverySequence != request.DeliverySequence)
                {
                    TransactionReceiveResult duplicate = Reply(known.Request, ReceiveOutcome.Duplicate,
                        stream.Receiver.StateOfSequence(known.Request.DeliverySequence),
                        "same-reflection-business-new-delivery");
                    return duplicate;
                }
                return stream.Receiver.Receive(request.DeliverySequence, request.Key, request.PayloadHash, now, false);
            }
            if (request.Key.TxnId <= stream.HighestTransaction)
                return Reply(request, ReceiveOutcome.CoveredNeedsBaseline, TxnState.Unknown,
                    "reflection-business-identity-no-longer-retained");

            // Only the stream head can reserve the projectile. A later delivery
            // stays retryable instead of holding the projectile ahead of its gap.
            bool canAdmit = phase == ProjectileReflectionPhase.Stable
                && request.DeliverySequence == stream.Receiver.NextToCommit;
            TransactionReceiveResult received = stream.Receiver.Receive(request.DeliverySequence,
                request.Key, request.PayloadHash, now, canAdmit);
            if (received.Outcome != ReceiveOutcome.AcceptedInOrder) return received;

            Record record = new Record { Request = request, Stream = stream };
            stream.BySequence.Add(request.DeliverySequence, record);
            stream.ByTransaction.Add(request.Key.TxnId, record);
            stream.HighestTransaction = request.Key.TxnId;
            uint rejection = !eligible ? RejectedIneligible
                : !request.ExpectedLease.Equals(currentLease) ? RejectedStaleLease
                : currentLease.Version == ulong.MaxValue ? RejectedExhausted : 0u;
            if (rejection != 0u)
            {
                stream.Receiver.Abort(request.DeliverySequence, rejection);
                RememberTerminal(record);
                received.State = TxnState.Aborted;
                received.Reason = rejection == RejectedIneligible ? "reflection-ineligible"
                    : rejection == RejectedExhausted ? "reflection-lease-exhausted" : "stale-reflection-lease";
                return received;
            }
            pending = record;
            phase = ProjectileReflectionPhase.AwaitingRelease;
            return received;
        }

        public bool ConfirmReleased(ProjectileReflectionRequest request,
            ProjectileReflectionParticipant authenticatedSource, uint releasedStateHash,
            out ProjectileReflectionGrant grant)
        {
            grant = null;
            if (pending == null || !pending.Request.SameDelivery(request) || releasedStateHash == 0u)
                return false;
            if (phase == ProjectileReflectionPhase.AwaitingApplication)
            {
                grant = pending.Grant;
                if (grant.PreviousHolder.Equals(authenticatedSource)
                    && grant.ReleasedStateHash == releasedStateHash) return true;
                grant = null;
                return false;
            }
            if (phase != ProjectileReflectionPhase.AwaitingRelease || !holder.Equals(authenticatedSource))
                return false;
            grant = new ProjectileReflectionGrant(pending.Request, holder, releasedStateHash);
            pending.Grant = grant;
            currentLease = grant.Lease;
            holder = request.Requester;
            pending.Stream.Receiver.MarkExecuting(pending.Request.DeliverySequence);
            phase = ProjectileReflectionPhase.AwaitingApplication;
            return true;
        }

        private Record Find(ProjectileReflectionRequest request)
        {
            if (request == null) return null;
            Stream stream;
            Record record;
            return streams.TryGetValue(request.Requester, out stream)
                && stream.BySequence.TryGetValue(request.DeliverySequence, out record)
                && record.Request.SameDelivery(request) ? record : null;
        }

        public bool ReportApplied(ProjectileReflectionGrant grant,
            ProjectileReflectionParticipant authenticatedSource, uint resultHash)
        {
            Record record = grant == null ? null : Find(grant.Request);
            if (record == null || record.Grant == null || !record.Grant.SameGrant(grant)
                || !record.Request.Requester.Equals(authenticatedSource) || resultHash == 0u) return false;
            byte state = record.Stream.Receiver.StateOfSequence(record.Request.DeliverySequence);
            if (state == TxnState.Executed)
                return record.Stream.Receiver.ResultHashOf(record.Request.DeliverySequence) == resultHash;
            if (phase != ProjectileReflectionPhase.AwaitingApplication || !object.ReferenceEquals(record, pending)
                || !currentLease.Equals(grant.Lease) || !holder.Equals(authenticatedSource)) return false;
            record.Stream.Receiver.Commit(record.Request.DeliverySequence, resultHash);
            RememberTerminal(record);
            pending = null;
            phase = ProjectileReflectionPhase.Stable;
            return true;
        }

        // The authority takes its own simulation back after the participant it
        // granted the lease to reported what that execution produced. The lease
        // is not renumbered: the reflection really happened under the granted
        // version, and every stream must keep counting from it. Until this runs
        // the authority still names the granted participant as holder, so the
        // projection would stay unowned and its owner would never publish it
        // again.
        public bool ResumeAuthority(ProjectileReflectionGrant grant,
            ProjectileReflectionParticipant authenticatedSource)
        {
            Record record = grant == null ? null : Find(grant.Request);
            if (record == null || record.Grant == null || !record.Grant.SameGrant(grant)
                || phase != ProjectileReflectionPhase.Stable || !holder.Equals(authenticatedSource)
                || !currentLease.Equals(grant.Lease)) return false;
            holder = authority;
            return true;
        }

        public bool ReportIndeterminate(ProjectileReflectionGrant grant,
            ProjectileReflectionParticipant authenticatedSource)
        {
            if (pending == null || grant == null || pending.Grant == null || !pending.Grant.SameGrant(grant)
                || !holder.Equals(authenticatedSource)) return false;
            if (phase == ProjectileReflectionPhase.Indeterminate) return true;
            if (phase != ProjectileReflectionPhase.AwaitingApplication) return false;
            pending.Stream.Receiver.MarkIndeterminate(pending.Request.DeliverySequence);
            phase = ProjectileReflectionPhase.Indeterminate;
            return true;
        }

        public byte StateOf(ProjectileReflectionRequest request)
        {
            Record record = Find(request);
            return record == null ? TxnState.Unknown
                : record.Stream.Receiver.StateOfSequence(record.Request.DeliverySequence);
        }

        public uint ResultHashOf(ProjectileReflectionRequest request)
        {
            Record record = Find(request);
            return record == null ? 0u : record.Stream.Receiver.ResultHashOf(record.Request.DeliverySequence);
        }

        public bool CanSimulate(ProjectileReflectionLease lease, ProjectileReflectionParticipant participant)
        {
            return phase != ProjectileReflectionPhase.Indeterminate && phase != ProjectileReflectionPhase.Retired
                && currentLease.Equals(lease) && holder.Equals(participant);
        }

        public void Retire(uint reasonHash)
        {
            if (reasonHash == 0u) throw new ArgumentException("Retirement requires a reason.");
            if (phase == ProjectileReflectionPhase.Retired) return;
            if (pending != null)
            {
                if (phase == ProjectileReflectionPhase.AwaitingRelease)
                {
                    pending.Stream.Receiver.Abort(pending.Request.DeliverySequence, reasonHash);
                    RememberTerminal(pending);
                }
                else
                    pending.Stream.Receiver.MarkIndeterminate(pending.Request.DeliverySequence);
            }
            phase = ProjectileReflectionPhase.Retired;
        }

        private static void RememberTerminal(Record record)
        {
            Stream stream = record.Stream;
            stream.Terminals.Enqueue(record.Request.DeliverySequence);
            while (stream.Terminals.Count > ReliableTransactionReceiver.RecentResults)
            {
                ulong oldest = stream.Terminals.Dequeue();
                Record old = stream.BySequence[oldest];
                stream.BySequence.Remove(oldest);
                stream.ByTransaction.Remove(old.Request.Key.TxnId);
            }
        }
    }

    // This gate surrounds, but does not implement, the native ReflectBullet call.
    // Snapshot/apply delegates run only after their local authority transition.
    public sealed class ProjectileReflectionEndpoint
    {
        private ProjectileReflectionLease lease;
        private ProjectileReflectionParticipant holder;
        private readonly ProjectileReflectionParticipant local;
        private ProjectileReflectionRequest expected;
        private ProjectileReflectionRequest releasedFor;
        private uint releasedHash;
        private ulong releasedThrough;
        private ProjectileReflectionGrant execution;
        private byte executionState;
        private uint executionResultHash;
        private bool ownsSimulation;
        private bool inNativeCall;
        private bool inReleaseCall;
        private bool closed;

        public ProjectileReflectionEndpoint(ProjectileReflectionLease initialLease,
            ProjectileReflectionParticipant initialHolder, ProjectileReflectionParticipant localParticipant)
        {
            if (!initialLease.IsValid || !initialHolder.IsValid || !localParticipant.IsValid)
                throw new ArgumentException("Invalid reflection endpoint identity.");
            lease = initialLease;
            holder = initialHolder;
            local = localParticipant;
            ownsSimulation = local.Equals(initialHolder);
        }

        public bool CanSimulate { get { return !closed && ownsSimulation; } }
        public byte ExecutionState { get { return executionState; } }
        public uint ExecutionResultHash { get { return executionResultHash; } }
        public ProjectileReflectionLease CurrentLease { get { return lease; } }

        public bool Expect(ProjectileReflectionRequest request)
        {
            if (closed || inNativeCall || inReleaseCall || request == null || !request.IsValid || !request.Requester.Equals(local)
                || !lease.Equals(request.ExpectedLease)) return false;
            if (expected != null) return expected.SameDelivery(request);
            expected = request;
            return true;
        }

        public bool ObserveRejection(ProjectileReflectionRequest request, byte state, uint resultHash)
        {
            if (closed || state != TxnState.Aborted || resultHash == 0u || expected == null
                || !expected.SameDelivery(request)) return false;
            expected = null;
            return true;
        }

        public bool ObserveLease(ProjectileReflectionLease authoritativeLease,
            ProjectileReflectionParticipant authoritativeHolder)
        {
            if (closed || !authoritativeLease.IsValid || !authoritativeHolder.IsValid
                || !lease.SameProjectile(authoritativeLease) || authoritativeLease.Version < lease.Version)
                return false;
            if (authoritativeLease.Version == lease.Version)
                return holder.Equals(authoritativeHolder);
            lease = authoritativeLease;
            holder = authoritativeHolder;
            ownsSimulation = false;
            if (!holder.Equals(local)) releasedThrough = Math.Max(releasedThrough, lease.Version);
            if (expected != null && (!holder.Equals(local)
                || expected.ExpectedLease.Version == ulong.MaxValue
                || expected.ExpectedLease.Version + 1UL != lease.Version)) expected = null;
            return true;
        }

        public bool TryRelease(ProjectileReflectionRequest request, Func<uint> captureStoppedState,
            out uint stateHash)
        {
            stateHash = 0u;
            if (closed || request == null || !request.IsValid || captureStoppedState == null
                || inNativeCall || inReleaseCall)
                return false;
            if (releasedFor != null && releasedFor.SameDelivery(request))
            {
                stateHash = releasedHash;
                return stateHash != 0u;
            }
            if (!ownsSimulation || !lease.Equals(request.ExpectedLease)) return false;
            ownsSimulation = false;
            releasedThrough = Math.Max(releasedThrough, lease.Version);
            releasedFor = request;
            releasedHash = 0u;
            inReleaseCall = true;
            try
            {
                uint captured = captureStoppedState();
                if (captured == 0u || closed || !lease.Equals(request.ExpectedLease) || ownsSimulation)
                {
                    closed = true;
                    return false;
                }
                releasedHash = captured;
                stateHash = releasedHash;
                return true;
            }
            catch
            {
                closed = true;
                return false;
            }
            finally { inReleaseCall = false; }
        }

        public byte Execute(ProjectileReflectionGrant grant, Func<uint> applyNative)
        {
            if (grant != null && execution != null && execution.SameGrant(grant)) return executionState;
            if (applyNative == null || !TryBeginExecution(grant)) return TxnState.Unknown;
            uint result = 0u;
            try { result = applyNative(); }
            catch { }
            return CompleteExecution(grant, result);
        }

        public bool TryBeginExecution(ProjectileReflectionGrant grant)
        {
            if (closed || inNativeCall || inReleaseCall || grant == null || expected == null
                || !expected.SameDelivery(grant.Request) || !grant.Request.Requester.Equals(local)
                || !lease.SameProjectile(grant.Lease) || grant.Lease.Version <= releasedThrough
                || grant.Lease.Version < lease.Version
                || (grant.Lease.Version == lease.Version && !holder.Equals(local))
                || (grant.PreviousHolder.Equals(local) && (releasedFor == null
                    || !releasedFor.SameDelivery(grant.Request) || releasedHash != grant.ReleasedStateHash)))
                return false;
            execution = grant;
            executionState = TxnState.Executing;
            executionResultHash = 0u;
            expected = null;
            lease = grant.Lease;
            holder = local;
            ownsSimulation = true;
            inNativeCall = true;
            return true;
        }

        public byte CompleteExecution(ProjectileReflectionGrant grant, uint resultHash)
        {
            if (grant == null || execution == null || !execution.SameGrant(grant)) return TxnState.Unknown;
            if (!inNativeCall) return executionState;
            if (resultHash == 0u || closed || !ownsSimulation || !lease.Equals(grant.Lease)
                || executionState != TxnState.Executing)
            {
                ownsSimulation = false;
                executionState = TxnState.Indeterminate;
                closed = true;
            }
            else
            {
                executionResultHash = resultHash;
                executionState = TxnState.Executed;
            }
            inNativeCall = false;
            return executionState;
        }

        // The authority resumes its own simulation under the lease the grant
        // created, after the granted participant reported the result of that
        // execution. The version is never rolled back and the released version
        // stays released, so a stale release can never be replayed. The adopted
        // execution is recorded as this endpoint's own executed result, because
        // the authority now simulates the state that execution produced.
        public bool TryResumeAuthority(ProjectileReflectionGrant grant, uint resultHash)
        {
            if (closed || inNativeCall || inReleaseCall || grant == null || resultHash == 0u) return false;
            // Only the participant that actually released this lease may take it
            // back, and only under the very release the grant was issued for.
            // Without this an endpoint could resume a lease another end
            // released, or adopt a grant that belongs to a different release.
            if (!grant.PreviousHolder.Equals(local)) return false;
            if (releasedFor == null || !releasedFor.SameDelivery(grant.Request)) return false;
            if (releasedHash == 0u || releasedHash != grant.ReleasedStateHash) return false;
            ProjectileReflectionLease grantedLease = grant.Lease;
            if (!grantedLease.IsValid || !grantedLease.SameProjectile(lease)
                || grantedLease.Version < lease.Version) return false;
            lease = grantedLease;
            holder = local;
            ownsSimulation = true;
            releasedThrough = Math.Max(releasedThrough, grantedLease.Version);
            execution = grant;
            executionState = TxnState.Executed;
            executionResultHash = resultHash;
            expected = null;
            return true;
        }

        // The granted window is over and the authority that released the lease
        // takes the simulation back. This side must stop claiming the very same
        // lease in the same breath, otherwise both ends would own one lease at
        // once: the granted participant would keep simulating a projectile the
        // authority already resumed, and the next release would be authenticated
        // against two owners. The executed record is kept, so the endpoint still
        // reports what it ran; only the ownership is handed back. The released
        // version stays released, so the same grant can never execute twice.
        public bool HandBackAuthority(ProjectileReflectionGrant grant)
        {
            if (closed || inNativeCall || inReleaseCall || grant == null || execution == null
                || !execution.SameGrant(grant) || !lease.Equals(grant.Lease)) return false;
            // The end that executed the granted work is the end that holds the
            // simulation, and it may only give that ownership back for the very
            // execution it recorded. Handing back on a grant it never ran, or
            // before it finished running it, would drop the ownership while the
            // execution was still open. The hand-back is complete only when the
            // holder recorded here is the end the lease was taken from, so the
            // lease can never look owned by both ends.
            if (executionState != TxnState.Executed) return false;
            if (!ownsSimulation) return false;
            ownsSimulation = false;
            holder = grant.PreviousHolder;
            expected = null;
            releasedThrough = Math.Max(releasedThrough, grant.Lease.Version);
            return true;
        }

        public void Close()
        {
            closed = true;
            ownsSimulation = false;
            if (executionState == TxnState.Executing) executionState = TxnState.Indeterminate;
        }
    }
}
