# v24 Live Coin Admission

## Implementation And Evidence

The actual live baseline installer ignored `MarkGrounded` refusal and reused
existing copies before even checking ledger admission. At capacity this created
or retained a visible coin without its bounded ledger record, then published
Ready. Admission now precedes both reuse and allocation; refusal retains pending
readiness and requests throttled repair. Partial successes remain reusable.
Protocol 122 and wire bytes are unchanged.

All evidence below is in this existing implementation ledger:

- Original freeze: `coin-live-admission-before-src-20261009-232900-039`.
- Final matched runs: `recovery-coin-admission-before-v24-final-20261009-234000`
  and `recovery-coin-admission-after-v24-final-20261009-234000`: 55 checks,
  49 failures before, zero after; compile 0 for both, test 1/0 respectively.
- `coin-admission-review-v24-20261009-234100/result.json` binds raw commands,
  result/log/executable/compiler/reference hashes, fixture equality and actual
  Roslyn UTF-16 extraction spans. Eleven compiled mutants fail expected checks.
- The first verifier attempt at `coin-admission-review-v24-20261009-233800`
  remains failed evidence: always-refuse exposed a fixture dictionary lookup.
  The fixture now explicitly checks missing replicas; no assertion was removed.
- Current controls: plugin 114, income 38, live coins 38, identity 68, terminal 52,
  recovery core 30; all pass. Exact runs are referenced by matrix identities.
- `build-live-admission-v24-20261009-233200` compiles all 273 current sources
  against real game APIs; no deployment. F26 recognizes original/repaired
  source shapes, with owner/order mutations. All 152 audit tool tests pass.
  The v22 nine-stage audit is still a valid older freeze, not current evidence.

## Ten Faults And Exceptions

- Reorder: ledger revision refusal is honored with or without a visible copy.
  General cross-packet cut and other-channel ordering remains open.
- Loss: failed installation stays pending, requests repair, and retries without
  recrediting. Actual dropped transport packets and retry delivery are not tested.
- Conflicting duplicate: incoming revision rejected by the ledger cannot bypass
  admission. Existing same-packet identity 68 controls remain passing.
- Wrap: this change forwards the wire revision unchanged. Current terminal 52
  tests cover exhausted ledger allocation; live ID/revision wrap remains open.
- Expiry: terminal-first suppression is preserved. Transport TTL and stale
  baseline expiry remain separate, unclosed requirements.
- Saturation: full 4096 entries, fresh/Ready states and four replica states are
  covered, including partial two-row installation. Explicit fixture compaction
  enables retry; it does not prove production cut scheduling or capacity relief.
- Pool reuse: destroyed, retained and unmaterialized fixture copies are covered.
  Real Unity pooling and instance-ID/lease reuse remain unverified.
- Owner disappearance: no allocation occurs on refusal. Native owner loss remains
  open; current prerequisite regression retains its missing-owner controls.
- Floor change: foreign-floor rows consume no capacity; current core/plugin
  namespace regressions remain passing. Native loading and envelope are bounds.
- Recovery: previous Ready revocation, pending flags, throttled requests, partial
  retention and capacity-relieved retry use actual receiver/installer/ledger code.

Exceptions are explicit: already-admitted grounded rows need no new slot;
terminal rows suppress visible copies at capacity; foreign-floor rows are ignored.
Unity allocation/lifetime, delivery and journal I/O remain fixture boundaries.

## Native Acceptance And Continuation

Authorized isolated acceptance remains pending a fresh disjoint pair, save/config
separation, frozen source/DLL/assets/protocol identities and rollback point, with
proof of nonoverlap with stopped research. Do not restart old terminals or alter
official saves/plugins.

Probe a full ledger on both fresh join and resumed Ready, with absent/retained/
destroyed replicas and a two-coin partial batch. Compare paired visible counts,
ledger admission, wallet and input readiness. Expect no unadmitted new copy or
Ready; after real authorized capacity relief, only missing copies materialize.
Observe throttled repair under bounded loss/duplication and floor changes.
On failure stop only the new isolated candidate, restore only its recorded
rollback point and retain raw paired evidence.

Next implementation follows the same recovery chain: production capacity relief,
host refusal handling and spawn/grant/remove/cut ordering. Refresh the full audit
and continue audio, other eight-group work and the exact full inventory.
No additional closeout or full inventory item is declared terminal: four of
nineteen scoped closeouts, full terminal count zero, semantic denominator unknown.
