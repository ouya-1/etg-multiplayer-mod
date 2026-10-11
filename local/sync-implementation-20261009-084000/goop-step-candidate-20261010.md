# Goop Player-Step Candidate (Not Published)

This candidate continues the complete V43 goal from accepted V45. All eight
groups remain open, the semantic denominator is unknown, and zero additional
semantic items are closed. It is not native two-end acceptance.

## Product Change

`src/EtgMultiplayerGoop.cs` installs a bounded Harmony transpiler on the exact
`DeadlyDeadlyGoopManager.ProcessGameActor(GameActor)` method. Only the native
`GoopPositionData.remainingLifespan` store is gated. A connected client can no
longer age the shared goop cell as a side effect of its otherwise permitted local
victim contact. Host/offline behavior and the original contact, poison, ammo and
effect call instructions remain intact. Installation/replay cannot use this
store to advance gameplay. The authority check runs at each write, rather than
holding an entry-time permission through a reentrant role change.

The converter requires exactly one matching instance float field store, rejects
unknown method/exception-region shapes, clones the input instructions and moves
incoming labels onto the guard. Both branches consume the original two stack
values. No wire format, protocol, game resource, formal plugin or save changed.

## Evidence

All paths below are within this implementation ledger unless noted otherwise.

- Full 281-source before freeze: `goop-step-before-src-20261010-220941-413`.
  This is the prepared-recovery candidate, not the older published V45 source.
- Matched actual-product/Harmony runs:
  `goop-step-final-before-20261010-221619-195/result.json` has 33 checks and 17
  failures; `goop-step-final-after-20261010-221619-299/result.json` has the same
  33 checks and zero failures.
- `goop-step-review-final-20261010-2225/result.json` independently binds exact
  Roslyn UTF16 spans, compiler inputs, before/current sources, dependencies, raw
  cases and twelve compiled mutants. All mutants complete the 33-case suite
  and fail their specified counterexample.
- `build-goop-step-20261010-2215/result.json` compiles all 281 current sources
  against the real game API. Only the goop source differs from the before freeze.
- `goop-step-native-il-20261010-221901-950/result.json`: twelve checks execute
  the full candidate DLL converter against the actual game's original method IL,
  preserving every other instruction and named player-effect call. This does
  not execute that method in Unity.
- `goop-effects-goop-step-controls/result.json`: 39 existing victim-effect
  authority checks. Their Harmony stand-in explicitly does not test rewriting;
  the separate 33-case actual-Harmony suite covers that boundary.
- `audit-tests-goop-step-final/result.json`: 297 audit-tool tests pass. F52
  remains `source_evidence`, state
  `player_step_lifetime_host_only_native_acceptance_open`.
- `verify-goop-step-candidate.py` independently rechecks the above raw evidence,
  current sources and exact unchanged protection drift. Its timestamped result
  is `PASS_OFFLINE_CANDIDATE_NOT_ACCEPTED`, not checkpoint acceptance.

Earlier compile/verification failures are retained. The first test runner lacked
a `System.Core` reference; the first independent verifier did not normalize CRLF
for log matching. Both corrections affect verification plumbing, not product
assertions or native behavior.

## Fault Boundaries And Remaining Work

The actual-Harmony cases cover client/host/offline/install/replay scopes,
remote/AI/unbound/loading/foyer rejection, role changes between native writes,
native exceptions, 1024 repeated contacts, missing/duplicate/foreign-field/wrong-
method/exception-region shapes and incoming labels without source mutation.
Loss, reorder, conflict, sequence wrap, stale epochs, recovery and pooled-owner
replacement still require the corresponding networked goop workflows; there is
no packet path in this one write-site change. This is not a ten-fault goop
group closeout.

Client shape/transform creation still has publication-only postfix guards;
host request/result authority and pre-mutation prevention remain unfinished.
Autonomous native cell lifetime/spread/fire updates and authoritative causes
for victim effects are also separate open work. No claim is made about full
resource coverage, native visual fidelity, native startup isolation or global
goop consistency. Recovery post-inventory atomicity, audio native pose/RTPC/
live-playing baseline, all other group work and the full semantic inventory
remain part of the goal.

Published V45 and its progress identity remain unchanged. Failed
`../sync-audit-20261010-203940-539` remains frozen. Protection still contains the
same 92 historical deletions plus twelve formal runtime changes from
20:52-20:57, with two newly observed logs retained separately. Those changes
are not accepted or reverted; no new exceptions or V46 matrix are created.
The native first-write safety gate remains active. No game was launched.
