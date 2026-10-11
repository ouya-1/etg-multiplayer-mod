# V40 Receiver Lifecycle And Blank Admission

Only `src/EtgMultiplayerReliableStream.cs` and `src/EtgMultiplayerBlanks.cs`
changed since v39. Protocol125 and 277 product sources remain. All eight
groups remain open, semantic denominator unknown, terminal0. The 19
historical closeouts, including four verified-offline entries, are unchanged.

## Product Evidence

- Matched245 executable checks: before42 failures, after0. Both compile.
- Full queue refusal no longer records work that cannot be queued. Host
  global/per-peer limits, relay first-base refusal, corrected retry,
  duplicate/conflict responses and full-queue own echoes execute in fixtures.
- NaN and both infinities are refused before admission; corrected same-ID
  requests are checked for the actual admitted duration, not just queue size.
- Near-maximum window arithmetic, unrepresentable successor, repeated terminal
  writes, retained results/cache/counters and indeterminate execution guards
  have executable receiver counterexamples.
- Fourteen separately compiled mutations fail their intended checks.
  The first mutation-proof attempt with a mistaken expected case name remains;
  only that mapping was corrected, without weakening a product assertion.
- Full277-source genuine game API build,237 raw tool tests,30 recovery and114
  plugin controls are hash-bound by independent verification.

## Independent Audit

`audit-integration-v40-20261010-115826-249484/result.json` passed, verifying
current inputs/tools/runtime/stage keys, raw outputs and test logs, exact
source extraction, compiler identities, before freezes and compiled mutations.
Nine stages passed, seven executed twice; ten final and three artifact outputs
repeat. Resources/derive are reused only with matching keys and raw outputs.
Prior findings remain; F43/F44 have source_evidence ceilings.

`protection-reliable-lifecycle-v40-final.json` retains its raw exit1:
27275 checked,49 editable changes,92 violations. Every violation matches
the exact prior historical deletion; no new protected exception is accepted.

## Limits And Remaining Work

Native effects, capability lookup and ACK transmission are fixture boundaries.
These checks do not establish native playback, transport loss recovery or all
ten faults for every mechanism. No Unity process or deployment was started.

Continue reliable authored-audio transport, remote emitter mapping and
playback recovery, followed by all remaining eight-group and full-inventory
items. Authorized new isolated dual-client execution requires nonoverlap,
save/config separation, version freeze and rollback evidence first.
Do not rerun or refinalize this frozen audit after the progress publication.
