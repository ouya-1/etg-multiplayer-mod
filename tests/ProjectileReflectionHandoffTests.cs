using System;
using EtgMultiplayer;

internal static class ProjectileReflectionHandoffTests
{
    private static int checks;
    private static int failures;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Check(string name, Action test)
    {
        checks++;
        try { test(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
    }

    private sealed class Scenario
    {
        public readonly ProjectileReflectionParticipant[] People = new ProjectileReflectionParticipant[4];
        public readonly ProjectileReflectionEndpoint[] Ends = new ProjectileReflectionEndpoint[4];
        public readonly ProjectileReflectionHandoff Host;
        public readonly int[] NativeCalls = new int[4];
        public int Captures;

        public Scenario() : this(1UL) { }

        public Scenario(ulong version)
        {
            for (byte i = 0; i < 4; i++)
                People[i] = new ProjectileReflectionParticipant(i,
                    new Guid("00000000-0000-0000-0000-" + (i + 1).ToString("D12")), 1u);
            ProjectileReflectionLease lease = new ProjectileReflectionLease(
                new Guid("10000000-0000-0000-0000-000000000001"),
                new Guid("20000000-0000-0000-0000-000000000001"),
                People[0].Incarnation, 7, 91u, version);
            Host = new ProjectileReflectionHandoff(lease, People[0]);
            for (int i = 0; i < 4; i++)
                Ends[i] = new ProjectileReflectionEndpoint(lease, People[0], People[i]);
        }

        public ProjectileReflectionRequest Request(byte slot, ulong seq, ulong txn)
        {
            return new ProjectileReflectionRequest(Host.CurrentLease, People[slot], seq, txn, 123u);
        }

        public void Accept(ProjectileReflectionRequest request)
        {
            Require(Ends[request.Requester.Slot].Expect(request), "Local request was not retained.");
            TransactionReceiveResult received = Host.Receive(request, request.Requester, 0f, true);
            Require(received.Outcome == ReceiveOutcome.AcceptedInOrder && received.State == TxnState.Accepted,
                "A valid ordered request was not accepted: " + received.Reason);
        }

        public ProjectileReflectionGrant Release(ProjectileReflectionRequest request)
        {
            byte oldSlot = Host.Holder.Slot;
            uint stateHash;
            Require(Ends[oldSlot].TryRelease(request, delegate {
                Require(!Ends[oldSlot].CanSimulate, "Snapshot ran before the old simulator stopped.");
                Captures++;
                return 77u;
            }, out stateHash), "Old simulator did not release.");
            ProjectileReflectionGrant grant;
            Require(Host.ConfirmReleased(request, People[oldSlot], stateHash, out grant),
                "Authenticated release did not authorize the new holder.");
            return grant;
        }

        public void Apply(ProjectileReflectionGrant grant)
        {
            byte slot = grant.Request.Requester.Slot;
            byte state = Ends[slot].Execute(grant, delegate {
                NativeCalls[slot]++;
                Require(ActiveCount() == 1, "Native callback ran with multiple or no simulators.");
                return 900u + (uint)grant.Lease.Version;
            });
            Require(state == TxnState.Executed, "Native delegate did not complete.");
            Require(Host.ReportApplied(grant, People[slot], Ends[slot].ExecutionResultHash),
                "Authority did not retain the native result.");
            for (int i = 0; i < 4; i++)
                Require(Ends[i].ObserveLease(Host.CurrentLease, Host.Holder), "Lease observation failed.");
        }

        public ProjectileReflectionGrant Round(byte slot, ulong seq, ulong txn)
        {
            ProjectileReflectionRequest request = Request(slot, seq, txn);
            Accept(request);
            ProjectileReflectionGrant grant = Release(request);
            Apply(grant);
            return grant;
        }

        public int ActiveCount()
        {
            int count = 0;
            foreach (ProjectileReflectionEndpoint endpoint in Ends) if (endpoint.CanSimulate) count++;
            return count;
        }
    }

    private static void Admission()
    {
        Check("initial-authority-is-host-only", delegate {
            Scenario s = new Scenario();
            Require(s.ActiveCount() == 1 && s.Ends[0].CanSimulate, "Initial authority was duplicated.");
            Require(s.Host.CanSimulate(s.Host.CurrentLease, s.People[0]), "Host lost initial authority.");
            Require(!s.Host.CanSimulate(s.Host.CurrentLease, s.People[1]), "Replica received initial authority.");
        });
        Check("accepted-is-not-a-native-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            Require(s.Host.Phase == ProjectileReflectionPhase.AwaitingRelease && !s.Ends[1].CanSimulate,
                "Admission authorized the requester before release.");
            Require(s.NativeCalls[1] == 0 && s.Host.StateOf(r) == TxnState.Accepted, "Admission ran native code.");
        });
        Check("invalid-source-does-not-admit", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            Require(s.Host.Receive(r, s.People[2], 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Unauthenticated requester was accepted.");
            Require(s.Host.Phase == ProjectileReflectionPhase.Stable && s.Host.ParticipantCount == 1,
                "Bad source changed authority state.");
        });
        Check("nonfinite-arrival-does-not-admit", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            Require(s.Host.Receive(r, r.Requester, float.NaN, true).Outcome == ReceiveOutcome.RejectInvalid,
                "NaN admission clock accepted.");
            Require(s.Host.Receive(r, r.Requester, float.PositiveInfinity, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Infinite admission clock accepted.");
        });
        Check("zero-identities-do-not-admit", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = new ProjectileReflectionRequest(s.Host.CurrentLease,
                s.People[1], 0, 1, 123u);
            Require(s.Host.Receive(r, r.Requester, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Zero delivery accepted.");
            r = new ProjectileReflectionRequest(s.Host.CurrentLease, s.People[1], 1, 0, 123u);
            Require(s.Host.Receive(r, r.Requester, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Zero transaction accepted.");
            r = new ProjectileReflectionRequest(s.Host.CurrentLease, s.People[1], 1, 1, 0u);
            Require(s.Host.Receive(r, r.Requester, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Zero payload hash accepted.");
        });
        for (int kind = 0; kind < 5; kind++)
        {
            int change = kind;
            Check("namespace-change-" + kind, delegate {
                Scenario s = new Scenario();
                ProjectileReflectionLease a = s.Host.CurrentLease;
                ProjectileReflectionLease b = new ProjectileReflectionLease(
                    change == 0 ? Guid.NewGuid() : a.WireSession,
                    change == 1 ? Guid.NewGuid() : a.Branch,
                    change == 2 ? Guid.NewGuid() : a.AuthorityIncarnation,
                    change == 3 ? (ushort)8 : a.Floor,
                    change == 4 ? 92u : a.ProjectileId, a.Version);
                ProjectileReflectionRequest r = new ProjectileReflectionRequest(b, s.People[1], 1, 1, 123u);
                Require(s.Host.Receive(r, r.Requester, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                    "Another namespace admitted a request.");
                Require(!s.Ends[1].Expect(r), "Another namespace entered the endpoint.");
            });
        }
        Check("ordered-gap-remains-retryable", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest second = s.Request(1, 2, 2);
            Require(s.Host.Receive(second, second.Requester, 0f, true).Outcome == ReceiveOutcome.Busy,
                "Later delivery reserved the projectile before its missing head.");
            Require(s.Host.Phase == ProjectileReflectionPhase.Stable, "Gap blocked the head.");
            s.Round(1, 1, 1);
            s.Round(1, 2, 2);
            Require(s.NativeCalls[1] == 2, "Head/gap retry was lost.");
        });
        Check("ineligible-is-terminal-without-release", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            TransactionReceiveResult result = s.Host.Receive(r, r.Requester, 0f, false);
            Require(result.State == TxnState.Aborted && s.Host.ResultHashOf(r) != 0u,
                "Ineligible request lacks a terminal rejection.");
            Require(s.Host.Phase == ProjectileReflectionPhase.Stable && s.Ends[0].CanSimulate,
                "Rejected request disturbed the old holder.");
        });
        Check("terminal-rejection-clears-only-the-matching-request", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(0, 1, 1);
            Require(s.Ends[0].Expect(r), "Setup request missing.");
            Require(!s.Ends[0].ObserveRejection(r, TxnState.Accepted, 12u), "Accepted ACK discarded the request.");
            Require(!s.Ends[0].ObserveRejection(s.Request(0, 2, 2), TxnState.Aborted, 12u),
                "Unrelated rejection discarded a request.");
            Require(s.Ends[0].ObserveRejection(r, TxnState.Aborted, 12u), "Matching rejection was not consumed.");
            Require(s.Ends[0].CanSimulate && s.Ends[0].Expect(s.Request(0, 2, 2)),
                "Rejected reflection either stopped the old simulator or blocked the next request.");
        });
        Check("lease-version-exhaustion-never-wraps", delegate {
            Scenario s = new Scenario(ulong.MaxValue);
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            Require(s.Host.Receive(r, r.Requester, 0f, true).State == TxnState.Aborted,
                "Exhausted lease was granted.");
            Require(s.Host.CurrentLease.Version == ulong.MaxValue, "Lease version wrapped.");
        });
        Check("same-slot-new-binding-requires-new-namespace", delegate {
            Scenario s = new Scenario();
            s.Round(1, 1, 1);
            ProjectileReflectionParticipant rebound = new ProjectileReflectionParticipant(1, Guid.NewGuid(), 2u);
            ProjectileReflectionRequest r = new ProjectileReflectionRequest(s.Host.CurrentLease, rebound, 1, 1, 123u);
            Require(s.Host.Receive(r, rebound, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "A rebound participant inherited an old lifetime's authority.");
        });
        Check("same-incarnation-new-connection-rejected", delegate {
            Scenario s = new Scenario();
            s.Round(1, 1, 1);
            ProjectileReflectionParticipant rebound =
                new ProjectileReflectionParticipant(1, s.People[1].Incarnation, 2u);
            ProjectileReflectionRequest r = new ProjectileReflectionRequest(s.Host.CurrentLease, rebound, 1, 1, 123u);
            Require(s.Host.Receive(r, rebound, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Connection generation was ignored.");
        });
    }

    private static void DeliveryAndResults()
    {
        Check("pending-duplicate-retains-accepted", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            TransactionReceiveResult result = s.Host.Receive(r, r.Requester, 999999f, true);
            Require(result.Outcome == ReceiveOutcome.Duplicate && result.State == TxnState.Accepted,
                "A delayed duplicate became a new grant.");
            Require(s.Host.Phase == ProjectileReflectionPhase.AwaitingRelease, "Time alone released the old holder.");
        });
        Check("same-key-changed-payload-is-protocol-error", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionRequest changed =
                new ProjectileReflectionRequest(r.ExpectedLease, r.Requester, 1, 1, 456u);
            Require(s.Host.Receive(changed, changed.Requester, 0f, true).Outcome == ReceiveOutcome.ProtocolError,
                "Changed native payload was accepted.");
        });
        Check("same-key-changed-lease-is-protocol-error", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionRequest changed =
                new ProjectileReflectionRequest(r.ExpectedLease.Next(), r.Requester, 1, 1, 123u);
            Require(s.Host.Receive(changed, changed.Requester, 0f, true).Outcome == ReceiveOutcome.ProtocolError,
                "Unchanged payload digest hid a changed expected lease.");
        });
        Check("same-sequence-different-business-is-protocol-error", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            Require(s.Host.Receive(s.Request(1, 1, 2), s.People[1], 0f, true).Outcome == ReceiveOutcome.ProtocolError,
                "Occupied delivery was reassigned.");
        });
        Check("terminal-duplicate-preserves-result", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionGrant g = s.Round(1, 1, 1);
            uint resultHash = s.Host.ResultHashOf(g.Request);
            TransactionReceiveResult duplicate = s.Host.Receive(g.Request, s.People[1], 2f, true);
            Require(duplicate.Outcome == ReceiveOutcome.Duplicate && duplicate.State == TxnState.Executed
                && resultHash == s.Host.ResultHashOf(g.Request), "Terminal result was lost.");
        });
        Check("terminal-business-new-delivery-does-not-execute", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionGrant g = s.Round(1, 1, 1);
            ProjectileReflectionRequest again = new ProjectileReflectionRequest(
                g.Request.ExpectedLease, g.Request.Requester, 2, 1, g.Request.PayloadHash);
            TransactionReceiveResult result = s.Host.Receive(again, s.People[1], 1f, true);
            Require(result.Outcome == ReceiveOutcome.Duplicate && result.State == TxnState.Executed && result.Seq == 1UL,
                "Retained business result was not returned for a reassigned delivery.");
            Require(s.Host.Phase == ProjectileReflectionPhase.Stable, "Duplicate reserved another handoff.");
        });
        Check("compacted-business-cannot-resurrect", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionGrant first = s.Round(1, 1, 1);
            for (ulong i = 2; i <= 260; i++) s.Round(1, i, i);
            ProjectileReflectionRequest replay = new ProjectileReflectionRequest(
                s.Host.CurrentLease, s.People[1], 261, 1, 123u);
            Require(s.Host.Receive(replay, s.People[1], 0f, true).Outcome == ReceiveOutcome.CoveredNeedsBaseline,
                "An evicted transaction ran under a fresh delivery.");
            Require(s.Host.Receive(first.Request, s.People[1], 0f, true).Outcome == ReceiveOutcome.CoveredNeedsBaseline,
                "Evicted original delivery did not require baseline.");
            s.Round(1, 261, 261);
            Require(s.NativeCalls[1] == 261, "Coverage fence poisoned a fresh transaction.");
        });
        Check("accepted-sender-keeps-business-outbox", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            ReliableTransactionSender sender = new ReliableTransactionSender();
            Require(sender.Enqueue(r.Key, r.PayloadHash, 0f) == 1UL, "Sender sequence mismatch.");
            s.Accept(r);
            sender.Acknowledge(1UL, s.Host.StateOf(r));
            Require(sender.OutboxCount == 1, "Admission ACK discarded the business result.");
            ProjectileReflectionGrant grant = s.Release(r);
            s.Apply(grant);
            sender.Acknowledge(1UL, s.Host.StateOf(r));
            Require(sender.OutboxCount == 0, "Terminal native result did not settle the sender.");
        });
        Check("competing-request-does-not-poison-retry", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest winner = s.Request(1, 1, 1);
            ProjectileReflectionRequest loser = s.Request(2, 1, 1);
            s.Accept(winner);
            Require(s.Host.Receive(loser, s.People[2], 0f, true).Outcome == ReceiveOutcome.Busy,
                "Two contenders were admitted.");
            s.Apply(s.Release(winner));
            Require(s.Host.Receive(loser, s.People[2], 0f, true).State == TxnState.Aborted,
                "Stale retry did not receive an explicit terminal rejection.");
            s.Round(2, 2, 2);
            Require(s.Host.Holder.Equals(s.People[2]), "Next legitimate reflection remained poisoned.");
        });
    }

    private static void HandoffAndExecution()
    {
        Check("four-participant-handoff-single-simulator", delegate {
            Scenario s = new Scenario();
            s.Round(1, 1, 1);
            s.Round(2, 1, 1);
            s.Round(3, 1, 1);
            s.Round(0, 1, 1);
            Require(s.ActiveCount() == 1 && s.Ends[0].CanSimulate && s.Host.CurrentLease.Version == 5UL,
                "Four-way handoff did not return sole authority to host.");
            for (int i = 0; i < 4; i++) Require(s.NativeCalls[i] == 1, "Wrong callback participant.");
        });
        Check("same-holder-still-crosses-release-gate", delegate {
            Scenario s = new Scenario();
            s.Round(1, 1, 1);
            s.Round(1, 2, 2);
            Require(s.Captures == 2 && s.NativeCalls[1] == 2 && s.ActiveCount() == 1,
                "Self-handoff skipped quiescence or duplicated execution.");
        });
        Check("wrong-source-release-does-not-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant grant;
            Require(!s.Host.ConfirmReleased(r, s.People[2], 77u, out grant) && grant == null,
                "Another peer released the old holder.");
            Require(s.Host.Phase == ProjectileReflectionPhase.AwaitingRelease, "Bad release changed phase.");
        });
        Check("wrong-delivery-release-does-not-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionRequest wrong =
                new ProjectileReflectionRequest(r.ExpectedLease, r.Requester, 2, 1, 123u);
            ProjectileReflectionGrant grant;
            Require(!s.Host.ConfirmReleased(wrong, s.People[0], 77u, out grant),
                "Release from another delivery authorized native code.");
        });
        Check("zero-release-state-does-not-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant grant;
            Require(!s.Host.ConfirmReleased(r, s.People[0], 0u, out grant), "Empty release state was trusted.");
        });
        Check("lost-release-confirmation-reuses-stopped-snapshot", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant first = s.Release(r);
            uint stateHash;
            Require(s.Ends[0].TryRelease(r, delegate { throw new Exception("recaptured"); }, out stateHash),
                "Duplicate release lost its stopped snapshot.");
            ProjectileReflectionGrant second;
            Require(s.Host.ConfirmReleased(r, s.People[0], stateHash, out second) && first.SameGrant(second),
                "Release retry changed the grant.");
            Require(s.Captures == 1 && !s.Ends[0].CanSimulate, "Old simulator resumed on retry.");
        });
        Check("own-lease-observation-before-grant-does-not-execute", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].ObserveLease(g.Lease, s.People[1]) && !s.Ends[1].CanSimulate,
                "Lease observation executed or simulated before the native grant.");
            s.Apply(g);
            Require(s.NativeCalls[1] == 1, "Early lease observation lost the legitimate grant.");
        });
        Check("foreign-new-lease-clears-stale-local-request", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest losing = s.Request(2, 1, 1);
            Require(s.Ends[2].Expect(losing), "Setup request missing.");
            s.Round(1, 1, 1);
            Require(s.Ends[2].Expect(s.Request(2, 2, 2)), "New authority left an obsolete local request pinned.");
        });
        Check("changed-release-state-is-not-another-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            s.Release(r);
            ProjectileReflectionGrant changed;
            Require(!s.Host.ConfirmReleased(r, s.People[0], 78u, out changed) && changed == null,
                "Changed quiescent snapshot replaced the original grant.");
        });
        Check("result-loss-retries-without-native-reexecution", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            int calls = 0;
            Require(s.Ends[1].Execute(g, delegate { calls++; return 909u; }) == TxnState.Executed,
                "First native call failed.");
            Require(s.Host.StateOf(r) == TxnState.Executing, "Unreported result became terminal.");
            Require(s.Ends[1].Execute(g, delegate { calls++; return 999u; }) == TxnState.Executed && calls == 1,
                "Duplicate grant reran native callbacks.");
            Require(s.Ends[1].ExecutionResultHash == 909u, "Duplicate changed the result.");
            Require(s.Host.ReportApplied(g, s.People[1], 909u), "Retried result was not accepted.");
        });
        Check("wrong-result-sender-cannot-complete", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(!s.Host.ReportApplied(g, s.People[2], 909u)
                && s.Host.StateOf(r) == TxnState.Executing, "Foreign result completed native execution.");
        });
        Check("completed-result-is-immutable", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionGrant first = s.Round(1, 1, 1);
            uint hash = s.Host.ResultHashOf(first.Request);
            s.Round(2, 1, 1);
            Require(s.Host.ReportApplied(first, s.People[1], hash), "Duplicate terminal result was forgotten.");
            Require(!s.Host.ReportApplied(first, s.People[1], hash + 1u), "Conflicting result was accepted.");
            Require(s.Host.Holder.Equals(s.People[2]) && s.Ends[2].CanSimulate, "Old result rewound authority.");
        });
        Check("unrequested-grant-never-runs-native", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            Require(s.Host.Receive(r, r.Requester, 0f, true).State == TxnState.Accepted, "Setup admission failed.");
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].Execute(g, delegate { throw new Exception("unrequested native"); }) == TxnState.Unknown,
                "A local endpoint without the request executed a grant.");
        });
        Check("previous-holder-needs-local-release-before-execute", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(0, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g;
            Require(s.Host.ConfirmReleased(r, s.People[0], 77u, out g), "Setup grant failed.");
            int calls = 0;
            byte result = s.Ends[0].Execute(g, delegate { calls++; return 909u; });
            Require(result == TxnState.Unknown && calls == 0,
                "A previous-holder endpoint skipped its own stop/snapshot boundary.");
        });
        Check("stale-grant-cannot-reactivate-former-holder", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionGrant old = s.Round(1, 1, 1);
            s.Round(2, 1, 1);
            s.Ends[1].Execute(old, delegate { throw new Exception("old grant executed"); });
            Require(!s.Ends[1].CanSimulate && s.ActiveCount() == 1, "An old grant reactivated a former holder.");
        });
        Check("reentrant-native-same-grant-only-once", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            int calls = 0;
            byte result = s.Ends[1].Execute(g, delegate {
                calls++;
                Require(s.Ends[1].Execute(g, delegate { calls++; return 999u; }) == TxnState.Executing,
                    "Reentrant duplicate did not see the in-flight native call.");
                return 909u;
            });
            Require(result == TxnState.Executed && calls == 1, "Native callback reentered.");
        });
        Check("release-cannot-ack-inside-native-call", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            byte result = s.Ends[1].Execute(g, delegate {
                uint hash;
                ProjectileReflectionRequest next =
                    new ProjectileReflectionRequest(g.Lease, s.People[2], 1, 1, 123u);
                Require(!s.Ends[1].TryRelease(next, delegate { return 12u; }, out hash),
                    "Release acknowledged while the native callback could still mutate state.");
                return 909u;
            });
            Require(result == TxnState.Executed, "Reentry control damaged normal completion.");
        });
        Check("second-release-cannot-reuse-first-snapshot-during-reentry", delegate {
            Scenario s = new Scenario();
            s.Round(0, 1, 1);
            ProjectileReflectionRequest next = s.Request(1, 1, 1);
            s.Accept(next);
            uint resultHash;
            bool nestedSucceeded = false;
            Require(s.Ends[0].TryRelease(next, delegate {
                uint nestedHash;
                nestedSucceeded = s.Ends[0].TryRelease(next, delegate { return 100u; }, out nestedHash);
                return 88u;
            }, out resultHash), "Outer release failed.");
            Require(!nestedSucceeded && resultHash == 88u, "Reentrant release leaked an earlier stopped snapshot.");
        });
        Check("release-snapshot-reentry-cannot-run-a-grant", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(0, 1, 1);
            s.Accept(r);
            uint hash;
            int calls = 0;
            Require(s.Ends[0].TryRelease(r, delegate {
                ProjectileReflectionGrant early = new ProjectileReflectionGrant(r, s.People[0], 77u);
                Require(s.Ends[0].Execute(early, delegate { calls++; return 909u; }) == TxnState.Unknown,
                    "Native code ran before stopped-state capture completed.");
                return 77u;
            }, out hash), "Outer capture failed.");
            Require(calls == 0 && hash == 77u, "Release callback entered native execution.");
        });
        Check("native-reentry-cannot-stage-another-request", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].Execute(g, delegate {
                ProjectileReflectionRequest next = new ProjectileReflectionRequest(g.Lease, s.People[1], 2, 2, 123u);
                Require(!s.Ends[1].Expect(next), "Nested native call staged another mutation of this projectile.");
                return 909u;
            }) == TxnState.Executed, "Reentry control failed.");
        });
    }

    private static void SplitExecution()
    {
        Check("split-completion-before-begin-is-unknown", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].CompleteExecution(g, 909u) == TxnState.Unknown
                && !s.Ends[1].CanSimulate && s.Ends[1].ExecutionResultHash == 0u,
                "Completion manufactured an execution that never began.");
            Require(s.Ends[1].TryBeginExecution(g), "Premature completion consumed the legitimate grant.");
        });
        Check("split-begin-is-at-most-once", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g) && !s.Ends[1].TryBeginExecution(g)
                && s.Ends[1].ExecutionState == TxnState.Executing
                && s.Ends[1].ExecutionResultHash == 0u,
                "Duplicate begin admitted another native call.");
        });
        Check("split-mismatched-completion-preserves-inflight-execution", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g), "Setup begin failed.");
            ProjectileReflectionGrant changed = new ProjectileReflectionGrant(r, s.People[0],
                g.ReleasedStateHash + 1u);
            Require(s.Ends[1].CompleteExecution(changed, 909u) == TxnState.Unknown
                && s.Ends[1].CompleteExecution(null, 909u) == TxnState.Unknown
                && s.Ends[1].ExecutionState == TxnState.Executing,
                "An unrelated completion changed the in-flight call.");
            Require(s.Ends[1].CompleteExecution(g, 909u) == TxnState.Executed,
                "Wrong completion consumed the real completion boundary.");
        });
        Check("split-terminal-result-is-immutable", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g), "Setup begin failed.");
            Require(s.Ends[1].CompleteExecution(g, 909u) == TxnState.Executed
                && s.Ends[1].CompleteExecution(g, 123u) == TxnState.Executed
                && s.Ends[1].ExecutionResultHash == 909u && !s.Ends[1].TryBeginExecution(g),
                "Repeated completion rewrote or reopened terminal execution.");
        });
        Check("split-zero-result-closes-the-endpoint", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g), "Setup begin failed.");
            Require(s.Ends[1].CompleteExecution(g, 0u) == TxnState.Indeterminate
                && s.Ends[1].CompleteExecution(g, 909u) == TxnState.Indeterminate
                && !s.Ends[1].CanSimulate && !s.Ends[1].TryBeginExecution(g)
                && s.Ends[1].ExecutionResultHash == 0u, "Missing result was later upgraded to success.");
        });
        Check("split-closed-call-cannot-commit", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g), "Setup begin failed.");
            s.Ends[1].Close();
            Require(s.Ends[1].CompleteExecution(g, 909u) == TxnState.Indeterminate
                && !s.Ends[1].CanSimulate && s.Ends[1].ExecutionResultHash == 0u,
                "Completion committed after the endpoint was revoked.");
        });
        Check("split-newer-lease-revokes-inflight-completion", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].TryBeginExecution(g), "Setup begin failed.");
            Require(s.Ends[1].ObserveLease(g.Lease.Next(), s.People[2]), "New lease was rejected.");
            Require(s.Ends[1].CompleteExecution(g, 909u) == TxnState.Indeterminate
                && !s.Ends[1].CanSimulate && s.Ends[1].ExecutionResultHash == 0u,
                "Old completion undid a newer authoritative lease.");
        });
    }

    private static void UncertainAndRetired()
    {
        Check("native-exception-is-indeterminate-and-not-retried", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            int calls = 0;
            Require(s.Ends[1].Execute(g, delegate { calls++; throw new Exception("after partial effect"); })
                == TxnState.Indeterminate, "Native exception was recorded as success or rejection.");
            Require(!s.Ends[1].CanSimulate && s.Host.ReportIndeterminate(g, s.People[1]),
                "Indeterminate simulator remained authoritative.");
            Require(s.Ends[1].Execute(g, delegate { calls++; return 909u; }) == TxnState.Indeterminate && calls == 1,
                "An uncertain native callback was retried.");
            Require(!s.Host.ReportApplied(g, s.People[1], 909u), "Uncertain execution was overwritten as success.");
            Require(s.Host.Receive(s.Request(2, 1, 1), s.People[2], 999999f, true).Outcome == ReceiveOutcome.Busy,
                "Timeout gave an uncertain projectile to another simulator.");
        });
        Check("zero-native-result-is-indeterminate", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].Execute(g, delegate { return 0u; }) == TxnState.Indeterminate
                && !s.Ends[1].CanSimulate, "Missing native result became success.");
        });
        Check("closed-during-callback-never-resumes", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].Execute(g, delegate { s.Ends[1].Close(); return 909u; }) == TxnState.Indeterminate,
                "A retired callback became successful.");
            Require(!s.Ends[1].CanSimulate, "Callback completion reopened a closed endpoint.");
        });
        Check("newer-lease-during-callback-never-resumes", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            Require(s.Ends[1].Execute(g, delegate {
                Require(s.Ends[1].ObserveLease(g.Lease.Next(), s.People[2]), "Newer authority observation failed.");
                return 909u;
            }) == TxnState.Indeterminate && !s.Ends[1].CanSimulate,
                "Native completion undid a newer lease.");
        });
        Check("uncertain-endpoint-cannot-expect-another-native-call", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            s.Ends[1].Execute(g, delegate { return 0u; });
            ProjectileReflectionRequest next = new ProjectileReflectionRequest(g.Lease, s.People[1], 2, 2, 123u);
            Require(!s.Ends[1].Expect(next), "An uncertain endpoint remained reusable in the same namespace.");
        });
        Check("snapshot-exception-stops-without-a-release-ack", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            uint stateHash;
            Require(!s.Ends[0].TryRelease(r, delegate { throw new Exception("snapshot failed"); }, out stateHash),
                "Failed snapshot acknowledged release.");
            Require(stateHash == 0u && s.ActiveCount() == 0
                && s.Host.Phase == ProjectileReflectionPhase.AwaitingRelease, "Snapshot failure enabled another simulator.");
        });
        Check("retired-during-capture-does-not-ack-release", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            uint hash;
            Require(!s.Ends[0].TryRelease(r, delegate { s.Ends[0].Close(); return 77u; }, out hash)
                && hash == 0u, "Retired snapshot was acknowledged.");
        });
        Check("retired-before-grant-is-explicit-nonexecution", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            s.Host.Retire(555u);
            ProjectileReflectionGrant g;
            Require(s.Host.StateOf(r) == TxnState.Aborted && s.Host.ResultHashOf(r) == 555u,
                "Pre-grant retirement lacks a terminal nonexecution.");
            Require(!s.Host.ConfirmReleased(r, s.People[0], 77u, out g), "Retired authority issued a grant.");
        });
        Check("retired-after-grant-preserves-unknown-native-outcome", delegate {
            Scenario s = new Scenario();
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            s.Accept(r);
            ProjectileReflectionGrant g = s.Release(r);
            s.Host.Retire(555u);
            s.Ends[1].Close();
            Require(s.Host.StateOf(r) == TxnState.Indeterminate && s.Host.ResultHashOf(r) == 0u,
                "A possibly delivered native grant was falsely aborted.");
            Require(!s.Host.ReportApplied(g, s.People[1], 909u), "Retired namespace accepted a late result.");
            Require(s.Ends[1].Execute(g, delegate { throw new Exception("retired native"); }) == TxnState.Unknown,
                "Closed endpoint accepted a delayed grant.");
        });
        Check("retired-authority-rejects-all-new-admissions", delegate {
            Scenario s = new Scenario();
            s.Host.Retire(555u);
            ProjectileReflectionRequest r = s.Request(1, 1, 1);
            Require(s.Host.Receive(r, r.Requester, 0f, true).Outcome == ReceiveOutcome.RejectInvalid,
                "Retired namespace admitted a new request.");
            Require(!s.Host.CanSimulate(s.Host.CurrentLease, s.People[0]), "Retired authority still permits simulation.");
        });
    }

    public static int Main()
    {
        Admission();
        DeliveryAndResults();
        HandoffAndExecution();
        SplitExecution();
        UncertainAndRetired();
        Console.WriteLine("REFLECTION_HANDOFF_CHECKS=" + checks + " FAIL=" + failures
            + " UNITY=0 NATIVE_REFLECTION=0 NETWORK=0");
        return failures == 0 ? 0 : 1;
    }
}
