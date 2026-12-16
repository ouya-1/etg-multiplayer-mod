using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // R2 recovery readiness (plan 3.3 / 5.2 step 10).  The existing recovery
    // code installs inventory/income watermarks as they arrive; what was
    // missing is a barrier that says "every required domain reported done for
    // THIS baseline id", so gameplay requests can be refused until then and a
    // stale install can be cancelled as a unit.  This file is the barrier and
    // its bookkeeping only - the per-batch domains (inventory/income in R3,
    // goop in R4, effects in R9, life/phase in R10) register as providers.
    //
    // UnityEngine-free so the offline contract suite exercises the same source.

    public static class RecoveryStage
    {
        public const byte Bound = 0;
        public const byte LoadingFloor = 1;
        public const byte BaselineStaging = 2;
        public const byte BaselineInstalling = 3;
        public const byte CatchingUp = 4;
        public const byte Ready = 5;
        public const byte Suspended = 6;
        public const byte RecoveryError = 7;
        public const byte Disposed = 8;

        public static string Name(byte stage)
        {
            switch (stage)
            {
                case LoadingFloor: return "LoadingFloor";
                case BaselineStaging: return "BaselineStaging";
                case BaselineInstalling: return "BaselineInstalling";
                case CatchingUp: return "CatchingUp";
                case Ready: return "Ready";
                case Suspended: return "Suspended";
                case RecoveryError: return "RecoveryError";
                case Disposed: return "Disposed";
                default: return "Bound";
            }
        }

        public static bool IsFailure(byte stage) { return stage == Suspended || stage == RecoveryError; }
    }

    public struct RecoveryBaseline
    {
        public Guid BaselineId;
        public Guid RunId;
        public Guid BranchId;
        public Guid WireSessionId;
        public uint SessionEpoch;
        public uint OriginBinding;
        public ushort Floor;
        public uint InventoryRevision;
        public uint ContentHash;

        public bool IsValid
        {
            get
            {
                return BaselineId != Guid.Empty && RunId != Guid.Empty && BranchId != Guid.Empty
                    && WireSessionId != Guid.Empty && SessionEpoch != 0 && Floor != 0;
            }
        }

        public bool SameNamespace(RecoveryBaseline other)
        {
            return RunId.Equals(other.RunId) && WireSessionId.Equals(other.WireSessionId)
                && BranchId.Equals(other.BranchId) && SessionEpoch == other.SessionEpoch
                && OriginBinding == other.OriginBinding && Floor == other.Floor;
        }

        public bool SameDescriptor(RecoveryBaseline other)
        {
            return BaselineId == other.BaselineId && SameNamespace(other)
                && InventoryRevision == other.InventoryRevision && ContentHash == other.ContentHash;
        }

        public override string ToString()
        {
            return "baseline=" + WireSessionKey.ShortId(BaselineId) + " run=" + WireSessionKey.ShortId(RunId)
                + " branch=" + WireSessionKey.ShortId(BranchId) + " wire=" + WireSessionKey.ShortId(WireSessionId)
                + " epoch=" + SessionEpoch + " binding=" + OriginBinding
                + " floor=" + Floor + " inv=" + InventoryRevision + " content=" + ContentHash.ToString("X8");
        }
    }

    // A domain that must report completion before gameplay may resume.  The
    // coordinator never assumes a domain is done because a player count or a
    // timer says so.
    public interface IRecoveryDomainProvider
    {
        string Domain { get; }
        bool IsReady(RecoveryBaseline baseline);
        void OnRecoveryCancelled(string reason);
    }

    // The R2 provider the plugin registers: it reports the completion of the
    // recovery flow that already exists (the handshake/journal installation),
    // so the barrier has a real signal instead of a timer or a player count.
    public sealed class RecoveryHandshakeProvider : IRecoveryDomainProvider
    {
        public delegate bool ReadyProbe(RecoveryBaseline baseline);
        private readonly ReadyProbe probe;

        public RecoveryHandshakeProvider(ReadyProbe probe) { this.probe = probe; }

        public string Domain { get { return "recovery-handshake"; } }

        public bool IsReady(RecoveryBaseline baseline)
        {
            return probe != null && probe(baseline);
        }

        public void OnRecoveryCancelled(string reason) { }
    }

    public sealed class RecoveryCancellationException : Exception
    {
        public readonly Exception[] Errors;

        public RecoveryCancellationException(List<Exception> errors)
            : base("Recovery domain cancellation failed.", errors[0])
        {
            Errors = errors.ToArray();
        }
    }

    public sealed class RecoveryProbeException : Exception
    {
        public readonly RecoveryCancellationException Cancellation;

        public RecoveryProbeException(Exception probe, RecoveryCancellationException cancellation)
            : base("Recovery provider probe and domain cancellation failed.", probe)
        {
            Cancellation = cancellation;
        }

        public override string ToString()
        {
            return base.ToString() + Environment.NewLine + Cancellation.ToString();
        }
    }

    public sealed class RecoveryReadiness
    {
        private readonly List<IRecoveryDomainProvider> providers = new List<IRecoveryDomainProvider>();
        private readonly List<string> missingScratch = new List<string>();

        private byte stage = RecoveryStage.Bound;
        private RecoveryBaseline current;
        private RecoveryBaseline installed;
        private bool hasInstalled;
        private bool ownsDomains;
        private bool notifyingCancellation;
        private bool evaluating;
        private ulong mutation;
        private string lastReason = "";
        private string failureReason = "";

        public long InstallsCompleted;
        public long InstallsCancelled;
        public long Failures;
        public long StaleInstallRejections;
        public long BlockedGameplayRequests;

        public byte Stage { get { return stage; } }
        public string StageName { get { return RecoveryStage.Name(stage); } }
        public RecoveryBaseline Current { get { return current; } }
        public RecoveryBaseline Installed { get { return installed; } }
        public bool HasInstalledBaseline { get { return hasInstalled; } }
        public string LastReason { get { return lastReason; } }
        public string FailureReason { get { return failureReason; } }
        public int ProviderCount { get { return providers.Count; } }

        // Gameplay traffic is refused until the barrier is genuinely Ready.
        public bool GameplayAllowed { get { return stage == RecoveryStage.Ready; } }

        public void Register(IRecoveryDomainProvider provider)
        {
            if (provider == null || stage == RecoveryStage.Disposed || notifyingCancellation) return;
            if (string.IsNullOrEmpty(provider.Domain)) throw new ArgumentException("Recovery provider requires a domain.");
            for (int i = 0; i < providers.Count; i++)
                if (providers[i].Domain == provider.Domain)
                {
                    if (ReferenceEquals(providers[i], provider)) return;
                    if (ownsDomains) CancelInstall("provider-replaced");
                    if (stage == RecoveryStage.Disposed) return;
                    providers[i] = provider;
                    mutation++;
                    return;
                }
            if (ownsDomains) CancelInstall("provider-added");
            if (stage == RecoveryStage.Disposed) return;
            providers.Add(provider);
            mutation++;
        }

        public void Bind(WireSessionKey session, Guid runId, Guid branchId, ushort floor, uint originBinding = 0)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return;
            if (!session.IsValid || runId == Guid.Empty || branchId == Guid.Empty || floor == 0)
            {
                Fail("invalid-binding");
                return;
            }
            RecoveryBaseline next = new RecoveryBaseline();
            next.RunId = runId;
            next.BranchId = branchId;
            next.WireSessionId = session.WireSessionId;
            next.SessionEpoch = session.SessionEpoch;
            next.OriginBinding = originBinding;
            next.Floor = floor;
            if (current.IsValid && current.SameNamespace(next) && !RecoveryStage.IsFailure(stage)) return;
            CancelInstall("namespace-changed-bind");
            if (stage == RecoveryStage.Disposed) return;
            next.BaselineId = Guid.NewGuid();
            current = next;
            installed = new RecoveryBaseline();
            hasInstalled = false;
            ownsDomains = true;
            failureReason = "";
            stage = RecoveryStage.LoadingFloor;
            mutation++;
            lastReason = "bind";
        }

        public void BeginStaging(RecoveryBaseline baseline)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return;
            if (!baseline.IsValid) { Fail("invalid-baseline-descriptor"); return; }
            if (!current.IsValid || RecoveryStage.IsFailure(stage))
            {
                StaleInstallRejections++;
                return;
            }
            if (current.IsValid && !baseline.SameNamespace(current))
            {
                StaleInstallRejections++;
                lastReason = "unbound-baseline-staging";
                return;
            }
            if (current.IsValid && baseline.BaselineId == current.BaselineId)
            {
                // Bind leaves metadata open until staging; thereafter an id names
                // exactly one immutable descriptor, including run and incarnation.
                bool canStage = stage == RecoveryStage.LoadingFloor && baseline.SameNamespace(current);
                if (!canStage && !baseline.SameDescriptor(current))
                {
                    StaleInstallRejections++;
                    lastReason = "conflicting-baseline-staging";
                    return;
                }
                if (!canStage && !RecoveryStage.IsFailure(stage)) return;
            }
            else if (ownsDomains && stage != RecoveryStage.LoadingFloor)
            {
                CancelInstall("new-baseline-staging");
                if (stage == RecoveryStage.Disposed) return;
            }
            current = baseline;
            installed = new RecoveryBaseline();
            hasInstalled = false;
            ownsDomains = true;
            failureReason = "";
            stage = RecoveryStage.BaselineStaging;
            mutation++;
            lastReason = "staging";
        }

        public bool BeginInstalling()
        {
            if (notifyingCancellation || stage != RecoveryStage.BaselineStaging) return false;
            stage = RecoveryStage.BaselineInstalling;
            mutation++;
            lastReason = "installing";
            return true;
        }

        // The per-domain install loop calls this; it publishes the watermarks of
        // exactly one baselineId and refuses to publish a different one.
        public bool TryPublish(RecoveryBaseline baseline)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return false;
            if (!baseline.IsValid || !baseline.SameDescriptor(current))
            {
                StaleInstallRejections++;
                lastReason = "stale-baseline-publish";
                return false;
            }
            if (stage == RecoveryStage.CatchingUp || stage == RecoveryStage.Ready) return true;
            if (stage != RecoveryStage.BaselineInstalling) return false;
            stage = RecoveryStage.CatchingUp;
            mutation++;
            lastReason = "catching-up";
            return true;
        }

        // All required domains must report ready for the SAME baseline id.  A
        // player-count or a timer is not a substitute.
        public bool Evaluate()
        {
            if (stage != RecoveryStage.CatchingUp || evaluating || notifyingCancellation) return false;
            if (providers.Count == 0)
            {
                missingScratch.Clear();
                missingScratch.Add("unregistered");
                lastReason = "waiting-domains=unregistered";
                return false;
            }
            ulong started = mutation;
            RecoveryBaseline candidate = current;
            missingScratch.Clear();
            evaluating = true;
            try
            {
                for (int i = 0; i < providers.Count; i++)
                {
                    IRecoveryDomainProvider provider = providers[i];
                    bool ready = provider.IsReady(candidate);
                    if (started != mutation || stage != RecoveryStage.CatchingUp) return false;
                    if (!ready)
                    {
                        string domain = provider.Domain;
                        if (started != mutation || stage != RecoveryStage.CatchingUp) return false;
                        missingScratch.Add(domain);
                    }
                }
            }
            catch (Exception probe)
            {
                // A reentrant provider can replace this install before throwing.
                if (started == mutation && stage == RecoveryStage.CatchingUp)
                {
                    try { Fail("provider-probe-threw"); }
                    catch (RecoveryCancellationException cancellation)
                    {
                        throw new RecoveryProbeException(probe, cancellation);
                    }
                }
                throw;
            }
            finally { evaluating = false; }
            if (missingScratch.Count > 0)
            {
                lastReason = "waiting-domains=" + string.Join(",", missingScratch.ToArray());
                return false;
            }
            installed = candidate;
            hasInstalled = true;
            stage = RecoveryStage.Ready;
            mutation++;
            InstallsCompleted++;
            lastReason = "ready";
            return true;
        }

        public List<string> MissingDomains()
        {
            // Diagnostics must not invoke arbitrary provider code outside Evaluate.
            return new List<string>(missingScratch);
        }

        // A gameplay request while not Ready is refused and counted; the
        // caller answers NeedBaseline instead of executing.
        public bool AllowGameplayRequest()
        {
            if (GameplayAllowed) return true;
            BlockedGameplayRequests++;
            return false;
        }

        public void CancelInstall(string reason)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return;
            CloseInstall(RecoveryStage.Suspended, "cancelled:" + reason, reason);
        }

        public void Fail(string reason)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return;
            failureReason = reason;
            Failures++;
            CloseInstall(RecoveryStage.RecoveryError, "error:" + reason, reason);
        }

        private void CloseInstall(byte next, string diagnostic, string reason)
        {
            stage = next;
            hasInstalled = false;
            installed = new RecoveryBaseline();
            missingScratch.Clear();
            mutation++;
            lastReason = diagnostic;
            ReleaseDomains(reason);
        }

        public void Suspend(string reason)
        {
            if (stage == RecoveryStage.Disposed || notifyingCancellation) return;
            CancelInstall(reason);
            if (stage == RecoveryStage.Disposed) return;
            lastReason = "suspended:" + reason;
        }

        public void Dispose()
        {
            if (stage == RecoveryStage.Disposed) return;
            stage = RecoveryStage.Disposed;
            hasInstalled = false;
            installed = new RecoveryBaseline();
            missingScratch.Clear();
            mutation++;
            lastReason = "disposed";
            if (notifyingCancellation) return;
            try { ReleaseDomains("disposed"); }
            finally { providers.Clear(); }
        }

        private void ReleaseDomains(string reason)
        {
            if (!ownsDomains) return;
            ownsDomains = false;
            InstallsCancelled++;
            notifyingCancellation = true;
            List<Exception> errors = null;
            try
            {
                for (int i = 0; i < providers.Count; i++)
                {
                    try { providers[i].OnRecoveryCancelled(reason); }
                    catch (Exception error)
                    {
                        if (errors == null) errors = new List<Exception>();
                        errors.Add(error);
                    }
                }
            }
            finally
            {
                notifyingCancellation = false;
                if (stage == RecoveryStage.Disposed) providers.Clear();
            }
            if (errors != null) throw new RecoveryCancellationException(errors);
        }

        public string Describe()
        {
            return "stage=" + StageName + " providers=" + providers.Count + " installed=" + hasInstalled
                + " completed=" + InstallsCompleted + " cancelled=" + InstallsCancelled
                + " failures=" + Failures + " stalePublish=" + StaleInstallRejections
                + " blockedGameplay=" + BlockedGameplayRequests
                + " baseline=" + (current.IsValid ? WireSessionKey.ShortId(current.BaselineId) : "none")
                + " reason=" + lastReason;
        }
    }
}
