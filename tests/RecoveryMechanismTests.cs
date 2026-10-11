using System;
using EtgMultiplayer;

public static class RecoveryMechanismTests
{
    private static int failures;
    private static int checks;
    private static readonly Guid Wire = new Guid("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Run = new Guid("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Branch = new Guid("33333333-3333-3333-3333-333333333333");

    private sealed class Provider : IRecoveryDomainProvider
    {
        public string Name = "fixture";
        public string Domain { get { return Name; } }
        public bool Ready = true;
        public int Cancels;
        public Func<bool> Probe;
        public Action Cancel;
        public bool IsReady(RecoveryBaseline baseline) { return Probe == null ? Ready : Probe(); }
        public void OnRecoveryCancelled(string reason) { Cancels++; if (Cancel != null) Cancel(); }
    }

    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
    }

    private static RecoveryReadiness New(out Provider provider)
    {
        RecoveryReadiness gate = new RecoveryReadiness();
        provider = new Provider();
        gate.Register(provider);
        gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
        return gate;
    }

    private static RecoveryBaseline Publish(RecoveryReadiness gate)
    {
        RecoveryBaseline baseline = gate.Current;
        gate.BeginStaging(baseline);
        gate.BeginInstalling();
        gate.TryPublish(baseline);
        return baseline;
    }

    private static void Case(string name, Action body)
    {
        try { body(); }
        catch (Exception ex) { Check(false, name + " threw " + ex.GetType().Name + ": " + ex.Message); }
    }

    public static int Main()
    {
        Case("initial", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Check(!gate.AllowGameplayRequest(), "first-bind-blocks-gameplay");
            Publish(gate);
            Check(gate.Evaluate() && gate.GameplayAllowed && gate.InstallsCompleted == 1, "first-published-install");
        });
        Case("stable-bind", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            RecoveryBaseline baseline = Publish(gate);
            gate.Evaluate();
            for (int i = 0; i < 1000; i++) gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
            Check(gate.GameplayAllowed && gate.Current.BaselineId == baseline.BaselineId
                && gate.InstallsCompleted == 1 && provider.Cancels == 0, "stable-bind-does-not-remint");
        });
        Case("duplicate-install", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            RecoveryBaseline baseline = gate.Current;
            gate.BeginStaging(baseline); gate.BeginInstalling();
            gate.BeginStaging(baseline);
            Check(gate.Stage == RecoveryStage.BaselineInstalling && provider.Cancels == 0, "duplicate-staging-preserves-install");
            gate.TryPublish(baseline); gate.Evaluate();
            gate.BeginStaging(baseline);
            Check(gate.GameplayAllowed && gate.InstallsCompleted == 1, "duplicate-staging-preserves-ready");
        });
        Case("publish-identity", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            RecoveryBaseline baseline = gate.Current;
            gate.BeginStaging(baseline); gate.BeginInstalling();
            baseline.ContentHash++;
            Check(!gate.TryPublish(baseline), "same-id-conflicting-content-refused");
            gate = New(out provider);
            gate.BeginStaging(gate.Current); gate.BeginInstalling();
            baseline = gate.Current; baseline.RunId = Guid.NewGuid();
            Check(!gate.TryPublish(baseline), "same-id-conflicting-run-refused");
        });
        Case("publish-before-ready", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            gate.BeginStaging(gate.Current); gate.BeginInstalling();
            Check(!gate.Evaluate() && !gate.GameplayAllowed, "provider-ready-cannot-bypass-publish");
        });
        Case("missing-providers", delegate {
            RecoveryReadiness gate = new RecoveryReadiness();
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
            Publish(gate);
            Check(!gate.Evaluate(), "empty-provider-set-fails-closed");
        });
        Case("namespace-cancel", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate); gate.Evaluate();
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 2);
            Check(provider.Cancels == 1 && !gate.GameplayAllowed && !gate.HasInstalledBaseline,
                "floor-bind-cancels-old-domain-install");
            Publish(gate); gate.Evaluate();
            gate.Bind(new WireSessionKey(Wire, 10), Run, Branch, 2);
            Check(provider.Cancels == 2 && !gate.GameplayAllowed, "epoch-change-invalidates-install");
        });
        Case("reentrant-provider", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate);
            provider.Probe = delegate { gate.CancelInstall("during-probe"); return true; };
            Check(!gate.Evaluate() && !gate.GameplayAllowed && !gate.HasInstalledBaseline,
                "cancel-during-provider-probe-cannot-publish-ready");
        });
        Case("reentrant-install", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate);
            provider.Probe = delegate {
                gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 2);
                return true;
            };
            Check(!gate.Evaluate() && !gate.GameplayAllowed, "changed-baseline-during-probe-cannot-publish-ready");
        });
        Case("cancel-reentry", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate); gate.Evaluate();
            provider.Cancel = delegate { gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 3); };
            gate.CancelInstall("outer");
            Check(gate.Stage == RecoveryStage.Suspended && !gate.HasInstalledBaseline,
                "cancellation-callback-cannot-rebind");
            gate.CancelInstall("duplicate");
            Check(provider.Cancels == 1, "duplicate-cancellation-idempotent");
        });
        Case("disposed", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate); gate.Evaluate(); gate.Dispose(); gate.Dispose();
            gate.Bind(new WireSessionKey(Wire, 10), Run, Branch, 2);
            gate.BeginStaging(new RecoveryBaseline()); gate.CancelInstall("late"); gate.Suspend("late"); gate.Fail("late");
            gate.Register(provider);
            Check(gate.Stage == RecoveryStage.Disposed && !gate.HasInstalledBaseline && gate.ProviderCount == 0
                && provider.Cancels == 1, "disposed-is-terminal-and-releases-once");
        });
        Case("pending-domains", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            provider.Ready = false; Publish(gate);
            Check(!gate.Evaluate() && !gate.GameplayAllowed, "incomplete-domain-blocks-gameplay");
            provider.Ready = true;
            Check(gate.Evaluate(), "domain-completion-unblocks-once");
        });
        Case("cancelled-staging", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            RecoveryBaseline cancelled = Publish(gate);
            gate.CancelInstall("owner-gone");
            gate.BeginStaging(cancelled); gate.BeginInstalling(); gate.TryPublish(cancelled); gate.Evaluate();
            Check(!gate.GameplayAllowed && gate.Stage == RecoveryStage.Suspended,
                "late-staging-cannot-revive-cancelled-lease");
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
            RecoveryBaseline next = Publish(gate);
            Check(next.BaselineId != cancelled.BaselineId && gate.Evaluate(), "explicit-bind-restarts-cancelled-namespace");
        });
        Case("stale-staging", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            RecoveryBaseline previous = Publish(gate);
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 2);
            gate.BeginStaging(previous);
            Check(gate.Current.Floor == 2 && !gate.GameplayAllowed, "previous-floor-staging-rejected");
        });
        Case("nested-probe", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate);
            bool inner = true;
            bool entered = false;
            provider.Probe = delegate {
                if (!entered) { entered = true; inner = gate.Evaluate(); }
                return true;
            };
            Check(gate.Evaluate() && !inner && gate.InstallsCompleted == 1, "nested-evaluate-publishes-once");
        });
        Case("probe-exception", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate);
            provider.Probe = delegate { throw new InvalidOperationException("fixture-probe-error"); };
            bool thrown = false;
            try { gate.Evaluate(); }
            catch (InvalidOperationException ex) { thrown = ex.Message == "fixture-probe-error"; }
            Check(thrown && gate.Stage == RecoveryStage.RecoveryError && provider.Cancels == 1,
                "probe-exception-propagates-and-releases");
        });
        Case("cancel-exception", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Provider second = new Provider(); second.Name = "second";
            gate.CancelInstall("registering"); gate.Register(second);
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
            Publish(gate);
            provider.Cancel = delegate { throw new InvalidOperationException("fixture-cancel-error"); };
            int calls = provider.Cancels;
            bool thrown = false;
            try { gate.CancelInstall("test"); }
            catch (Exception ex) { thrown = ex.InnerException != null
                && ex.InnerException.Message == "fixture-cancel-error"; }
            Check(thrown && !gate.GameplayAllowed && provider.Cancels == calls + 1 && second.Cancels == 1,
                "cancellation-error-reported-after-all-domains-release");
            gate.CancelInstall("duplicate");
            Check(provider.Cancels == calls + 1 && second.Cancels == 1, "failed-release-not-repeated");
        });
        Case("probe-and-cancel-exceptions", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Provider second = new Provider(); second.Name = "second";
            gate.CancelInstall("registering"); gate.Register(second);
            gate.Bind(new WireSessionKey(Wire, 9), Run, Branch, 1);
            Publish(gate);
            var probe = new InvalidOperationException("fixture-original-probe");
            var cancel = new InvalidOperationException("fixture-first-cancel");
            var secondCancel = new InvalidOperationException("fixture-second-cancel");
            provider.Probe = delegate { throw probe; };
            provider.Cancel = delegate { throw cancel; };
            second.Cancel = delegate { throw secondCancel; };
            Exception observed = null;
            int calls = provider.Cancels;
            try { gate.Evaluate(); }
            catch (Exception error) { observed = error; }
            var field = observed == null ? null : observed.GetType().GetField("Cancellation");
            var cancellation = field == null ? null : field.GetValue(observed) as RecoveryCancellationException;
            Check(observed != null && ReferenceEquals(observed.InnerException, probe)
                && cancellation != null && cancellation.Errors.Length == 2
                && ReferenceEquals(cancellation.Errors[0], cancel)
                && ReferenceEquals(cancellation.Errors[1], secondCancel),
                "combined-failure-preserves-original-probe-and-every-cancellation");
            gate.CancelInstall("duplicate-after-errors");
            Check(!gate.GameplayAllowed && !gate.HasInstalledBaseline
                && provider.Cancels == calls + 1 && second.Cancels == 1,
                "combined-failure-releases-all-domains-once");
        });
        Case("superseded-probe-exception", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            Publish(gate);
            var original = new InvalidOperationException("fixture-obsolete-probe");
            provider.Probe = delegate {
                gate.Bind(new WireSessionKey(Wire, 10), Run, Branch, 2);
                throw original;
            };
            Exception observed = null;
            try { gate.Evaluate(); }
            catch (Exception error) { observed = error; }
            Check(ReferenceEquals(observed, original) && gate.Current.Floor == 2
                && gate.Current.SessionEpoch == 10 && gate.Stage == RecoveryStage.LoadingFloor
                && provider.Cancels == 1 && gate.Failures == 0,
                "obsolete-probe-exception-cannot-cancel-reentrant-new-namespace");
            provider.Probe = null;
            Publish(gate);
            Check(gate.Evaluate() && gate.GameplayAllowed, "new-namespace-recovers-after-obsolete-probe-error");
        });
        Case("dispose-reentry", delegate {
            Provider provider;
            RecoveryReadiness gate = New(out provider);
            provider.Cancel = delegate { gate.Dispose(); };
            gate.CancelInstall("outer");
            Check(gate.Stage == RecoveryStage.Disposed && gate.ProviderCount == 0 && provider.Cancels == 1,
                "dispose-from-cancellation-is-terminal");
        });
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
