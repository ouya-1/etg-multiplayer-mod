# V41 Authored Audio Capture Journal

Status: verified offline capture handoff only. Full goal remains in progress.
Protocol 125 is unchanged. No native execution or deployment took place.

## Product Change

`src/EtgMultiplayerAuthoredAudioCapture.cs` now reserves journal capacity before
the original native PostEvent, completes an immutable record before the lossy
diagnostic ring can replace it, and cancels unfinished reservations in finally.
The new `src/EtgMultiplayerAuthoredAudioJournal.cs` retains 1024 entries in
invocation order, including nested native callbacks. It refuses mutation of
completed records and accepts local handoff acknowledgement only for the exact
completed head. Overflow latches the first missing sequence; exhaustion never
wraps to zero. Scope invalidation closes the old journal and clears references.

This is not a reliable network outbox. Its consumer, remote emitter mapping,
native playback and overflow/reconnect playback baselines remain open. A
consumer must revalidate owner/emitter leases before using retained records.
The 256-entry diagnostic observation ring remains intentionally lossy.

## Executed Evidence

All paths below are relative to this implementation ledger unless stated.

- Frozen before source: `authored-audio-journal-before-src-20261010-121038-231`.
- Exact matched before: `authored-audio-journal-before-final-20261010-122437-126/result.json`.
  Compilation succeeds; 216 checks execute with 27 failures.
- Exact matched after: `authored-audio-journal-after-final-20261010-122437-265/result.json`.
  Compilation succeeds; the same 216 checks pass, including 187 prior controls.
- Independent proof: `authored-audio-journal-review-v41-final/result.json`.
  All 15 compiled mutations are detected by executable regression cases.
  Exact Roslyn extraction, actual Harmony patches, four native callsite IL
  bindings and listener Start metadata are hash-bound. Unity and native
  PostEvent execution remain stand-ins, not native acceptance.
- Genuine API build: `build-authored-audio-journal-v41-exact/result.json`.
  All 278 current product sources compile against the actual game APIs.
- Audit tools: `audit-tests-authored-audio-journal-v41/result.json`.
  All 245 tests pass with ResourceWarning treated as an error.
- Earlier failed fixtures and proof attempts remain preserved; no failed
  artifact has been relabeled as current success.

Cases cover retention beyond 256, full capacity and latched gaps, nested entry
order and outer capacity reservation, native exceptions, zero playing IDs,
nonadmission during callbacks, stale owners/emitters, scope changes during
native calls, immutable completion, reserved-head barriers and ulong exhaustion.

## Incremental Audit

Project-relative audit: `local/sync-audit-20261010-122702-655`.
Nine stages pass; seven affected stages executed twice. Resources and derive
reuse are validated by exact stage keys and output hashes. Ten final outputs
and three artifact outputs repeat. Counts are 378310 inventory observations,
1348089 relations, 86325 coverage rows and 168256 unresolved rows. These are
structural observations, not the semantic mechanism denominator.

Independent integration:
`audit-integration-v41-20261010-124555-157660/result.json`.
It rehashes frozen inputs, current tools/runtime/stage keys and outputs, full
current/API/audit source identities, raw regression and mutation logs, and
unchanged 30 core/114 plugin controls. Prior finding states remain; new F45 is
source_evidence only. The audit must not be refinalized after publication edits.

Protection before publication:
`protection-authored-audio-journal-v41-final.json`.
27275 baseline files checked. Raw exit 1 is retained: exactly the same 92
historically deleted paths as v40, independently compared path by path; no new
protected-file violation. Final checkpoint protection and its independent
validator are recorded separately after publication.

## Remaining Goal

All eight groups and full-inventory item-level regressions remain open.
The semantic denominator is unknown, terminal count remains zero, and the
19 historical closeout rows / four offline settlements are not promoted.
Next product work is journal consumption, reliable audio wire delivery,
authority-bound remote emitters and playing-state recovery.

Native API inspection found two relevant integration boundaries: a null
callback strips flags in AkCallbackManager.EventCallbackPackage.Create, and
replica creation disables AkGameObj alongside most MonoBehaviours. Remote audio
cannot assume source-position queries or ongoing native spatial updates work
without an explicit implementation and regression.

Authorized dual-client acceptance still requires a new nonoverlapping isolated
environment, separate saves/configuration, frozen version and rollback proof.
No stopped research was restarted and no production installation was changed.
