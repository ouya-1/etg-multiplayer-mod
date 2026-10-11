# V32 Coin Expiry And Native View Retirement

Status: offline product regression, full audit and independent integration verified.
The full player-visible synchronization goal remains in progress. No semantic
inventory item or native acceptance is closed by this checkpoint.

## Product Scope

- Host expiry and floor cleanup require a confirmed terminal before removing
  world metadata or publishing removal. Existing Collected decisions are kept,
  never rebroadcast as Expired.
- Refused expiry detaches the obsolete view, retains bounded world metadata and
  pending identity, invalidates queued snapshots, and holds new snapshots/cuts.
  It does not restart an exhausted revision namespace.
- Clients clear floor views without inventing terminal authority. Wallet and
  income history survive floor cleanup; new branch reset clears pending expiry.
- Reverse index cleanup handles Unity fake-null. Destruction and active flight
  motion require the matching reverse owner. Detached collection flight views,
  stale removal retries, floor claims and snapshot jobs are retired.
- Protocol124 and all packet layouts are unchanged. Product edits are limited
  to src/EtgMultiplayerCurrency.cs and src/EtgMultiplayerCoinBaselineTransfer.cs.

## Executed Evidence

All paths below are relative to this sole implementation ledger.

- Frozen before sources: coin-expiry-before-src-20261010-043343-363.
- Matched36 checks: recovery-coin-snapshot-expiry-before-v32-mutation-final and
  recovery-coin-snapshot-expiry-after-v32-mutation-final; compile0 in both,
  test1/18 failures before, test0/zero failures after.
- coin-expiry-review-v32-final-proof/result.json verifies all source, compiler,
  fixture, runner, reference and raw log identities; exact Roslyn UTF16 spans
  for expiry, flight-prefix and immutable removal retry blocks; 21 actual
  compiled product mutants all fail named assertions and complete all36 checks.
- build-expiry-v32-owner-final/result.json: all275 product C# sources compile
  against genuine game API references; no game execution or deployment.
- audit-tests-expiry-v32-owner-final/result.json:197 audit tool tests pass.
- Fourteen current controls pass: snapshot80, adoption55, grant51, order51,
  terminal52, admission55, identity68, plugin114, income38, live coins38, core30,
  receiver capacity34, host cut35 and ordinary pickup37. Raw directories have
  expiry-v32-owner-controls or expiry-CoinCapacity/CoinHostCut/CoinPickup-v32-owner-controls suffixes.
- Earlier30/33/36-case runs and failed verifier attempts remain intact. One
  mutant exposed a fixture indexing a missing removal packet after detecting
  its absence; the dependent assertion now also fails without aborting the
  remaining cases. Two subsequent mutation-target ambiguity failures are
  preserved; the final selector uniquely identifies the host terminal branch.
- Full audit: ../sync-audit-20261010-045500-032. All nine stages and16 final
  validation checks pass. Seven stages were forced and matched; resources and
  derive retain exact-key/output-hash matched repeat proof. Ten final outputs
  and three artifact outputs repeat;197 tool tests and22 scanner assertions pass.
- audit-integration-v32-20261010-050945-136739/result.json independently binds
  all275 current/audited/API sources, the36 matched cases,21 compiled mutants,
  fourteen controls, indexed artifacts and source-only F34. Prior finding
  states remain unchanged. Counts378114 inventory,1347748 relations,86325
  coverage and168182 unresolved are scanner observations, not a semantic total.
- protection-expiry-v32-final.json retains raw exit1:27275 checked,47 editable
  changes and the exact92 user-confirmed historical deleted paths. Independent
  comparison found zero new violations; there is no directory-wide exception.
- progress-before-v32-20261010-045500-032.json preserves the v31 progress bytes
  before publication. Progress bookkeeping changes only after audit completion;
  the immutable audited product freeze remains the source of that audit proof.

## Ten Faults

| Fault | Current scoped proof and remaining boundary |
| --- | --- |
| Reorder | delayed-spawn-after-expiry-cannot-revive; Collected is never republished as Expired. Actual network envelope scheduling remains native acceptance. |
| Loss | Existing snapshot80 and immutable retry host-cut35 controls rerun. This change does not prove eventual delivery after the bounded retry window. |
| Conflicting duplicates | repeat-expiry-is-idempotent and collected-decision-is-not-republished-as-expired; authoritative conflict and grant controls retained. |
| Wrap | Exhausted terminal allocation stays pending without publishing the old grounded revision; no counter restart. Operational namespace recovery remains open. |
| Expiry | Real TickCurrency expiry statement, interval exception, host-only authority and exact terminal revision publication. |
| Saturation | Pending world identities remain within the existing world bound; snapshots and cuts hold. Capacity34 and host-cut35 controls retained. No claim of throughput or all-source liveness. |
| Pool reuse | Rebound reverse owner cannot be destroyed or animated by the old flight; legitimate owner continues. Unity object reuse timing is a fixture boundary. |
| Owner disappearance | Fake-null grounded and flight indices retire; detached floor/reset flights retire; lost reverse owner stops before motion. |
| Floor change | Host confirmed expiry, retained refusal, cleared claims/outbox, client no invented terminal, announcement unlock and preserved income. |
| Recovery | New-branch reset clears pending/retry state. External InstallTerminal test injection demonstrates release after confirmation, NOT an implemented recovery producer. |

## Authorized Native Probe, Not Yet Executed

Before launch, prove two new isolated copies do not overlap the stopped research
or its terminals. Record candidate DLL/source/API hashes, separate save/config
roots, initial directory hashes and exact rollback copies. Do not modify formal
plugins, saves, game assemblies or original resources.

Use host plus client to observe ordinary expiry, collection flight during floor
exit, reconnect/snapshot traffic during refused expiry, and reused pooled coin
objects. Collect sender/receiver terminal revisions, native instance ownership,
world/index/flight counts, pending count, wallet/commit, readiness and packet
traces. Compare screenshots for orphaned/moving replacement views.

Pass only with no unauthorized credit or client terminal creation, no stale
grounded-revision removal, no obsolete snapshot publication while pending, no
destruction/motion of a rebound owner, and correct current-floor convergence.
Revision exhaustion must be observed as fail-closed, not declared recovered.
On failure stop only the new test processes, restore the isolated candidate and
save/config rollback copies, verify hashes and retain logs/screenshots. Never
restart the stopped experiment or alter formal installations.

## Remaining Work

The full semantic denominator, per-provider and per-resource mappings, all eight
groups, all currency sources/transaction interactions, revision exhaustion
recovery and authorized isolated dual-end acceptance remain open. Source rule
F34 is source_evidence only. Failed terminal confirmation is no longer silently
published as success, but this is not a whole recovery-system closeout.
