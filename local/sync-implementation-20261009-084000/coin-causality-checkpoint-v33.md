# V33: Grounded-to-terminal causality

## Scope and ordering

The operational revision-exhaustion investigation found a prerequisite defect:
CanInstallTerminal rejected an incoming terminal revision <= the known grounded
revision, but InstallTerminal and TryPrepareBaseline did not. A complete baseline
could replace the newer grounded record, compact away the contradictory evidence,
credit the wallet and delete the live view. Fixing these actual write paths first
prevents a future namespace recovery from using a false terminal as a repair.
Operational namespace rollover is still open; this is not its implementation.

Only src/EtgMultiplayerIncome.cs changed in product since v32. Both write paths now
reject the conflict before mutation. The cloned baseline validates before cut
reclamation and wallet installation. Authoritative terminal duplicates remain
immutable; a provisional terminal may still import a lower host revision. The
wire format and protocol 124 are unchanged. No local counter reset was added.

## Executed evidence

All paths below are relative to this ledger unless they start with src/, tests/
or tools/. Old artifacts and failed attempts remain intact.

- Frozen 275-source before: coin-causality-before-src-20261010-052318-652.
- Matched before: recovery-coin-snapshot-causality-before-v33-spawn-20261010-0528/result.json,
  compile exit 0, test exit 1, 60 checks, 41 failures.
- Matched after: recovery-coin-snapshot-causality-after-v33-spawn-20261010-0528/result.json,
  compile/test exit 0, the same 60 checks, zero failures.
- Independent proof: coin-causality-review-v33-20261010-0536/result.json,
  twelve actual compiled mutants detected by named assertions, matching fixture,
  Roslyn extraction spans, compiler, references, source and output identities.
- Genuine API compilation: build-causality-v33-controls-20261010-0532/result.json,
  all 275 current product C# files, compile exit 0, no deployment.
- Fifteen controls, all zero failures: suffix causality-v33-controls-20261010-0532
  for snapshot 80, adoption 55, grant 51, order 51, terminal 52, admission 55,
  identity 68, plugin 114, income 38, live coins 38, core recovery 30;
  snapshot suffix causality-CoinCapacity-v33-controls-20261010-0532 for 34,
  CoinHostCut for 35, CoinPickup for 37, CoinExpiry for 36.
- Audit tool tests: audit-tests-causality-v33-20261010-0536/result.json,
  201 passed, ResourceWarning treated as an error.
- F35-recovery-coin-causality recognizes original_terminal_writes_without_grounded_order
  and grounded_to_terminal_causality_only, with source_evidence ceiling.
- Full audit local/sync-audit-20261010-053101-722 completed: all nine stages and
  sixteen validation checks pass. Seven stages were forced and matched;
  resources/derive retained exact-key/output-hash matched prior repeat evidence.
  Ten final outputs and all three artifact outputs repeat. All 201 tool tests
  and 22 scanner assertions pass. Evidence collection retained 284038 raw
  artifact records and 22 zips with zero collection errors.
- Independent integration: audit-integration-v33-20261010-054602-797453/result.json,
  PASS. All 275 current/audited/genuine-API source identities match; only Income
  differs from v32. All prior finding states remain, with F35 source-only.
  Audit counts changed from 378114/1347748/86325/168182 to
  378122/1347757/86325/168182 (inventory/relations/coverage/unresolved).
  These are scanner observations, not a semantic mechanism denominator.
- Protection: protection-causality-v33-final.json, raw exit 1, 27275 checked,
  47 editable changes and the same 92 user-confirmed historical deleted paths.
  Independent exact-record comparison found zero new differences.
- Pre-publication progress: progress-before-v33-20261010-053101-722.json,
  SHA256 49C0AC87C881D1E9B40B386C2FD99B18B4280DDF41ED302A7F67A99E0DE39992.
  Progress bookkeeping is updated only after immutable audit finalization and
  independent verification; it is not a reason to rewrite that audit freeze.

The first fixture used InstallCoinPacket, which also installed income commit 7
and credited 50 before the test action. The first after-run therefore had ten
wallet failures. CausalClient now uses actual HandleCoinSpawn with the real spawn
header/fields; no wallet assertions were weakened. Both frozen before and current
were rerun with this identical corrected fixture. Earlier attempts are not used
as final wallet proof.

## Fault applicability

| Fault | Evidence and boundary |
| --- | --- |
| Reordering | Grounded revision 10 followed by terminal 9, 10 or 11, both states and entry paths. |
| Loss | Shared complete-chunk loss/retry control; this change does not add retransmission. |
| Conflicting duplicate | Stale terminal rejected; exact authoritative terminal accepted once, changed revision rejected. |
| Wrap | Grounded uint.MaxValue rejects terminal 1 and uint.MaxValue; no reset, credit or reclaimed conflict. |
| Expiry | Expired and Collected tested independently; lifecycle control rerun. |
| Budget saturation | Full 4096 ledger accepts a valid newer transition of an existing grounded ID. |
| Pool reuse | Rejected baseline preserves the identical native view; full pooled lifetime remains native scope. |
| Owner disappearance | Shared snapshot owner-retirement control; this ledger change creates no emitter/owner protocol. |
| Floor change | Shared transfer and lifecycle floor controls; this change does not redefine namespace isolation. |
| Recovery | Invalid baseline holds Ready and has no wallet/persist/view effects; newer repair then credits exactly once. |

## Native probe and rollback

Not executed. Before any new dual-end native run, prove its directory, processes,
save/config roots and plugin deployment are disjoint from the stopped research and
formal installation. Freeze both candidate binaries, all source/reference hashes,
test configuration and isolated rollback copies. In that isolated environment,
delay an old terminal behind a newer grounded coin, then inject complete stale
and current baselines through the existing test transport boundary. Observe both
native currencies, grounded view identity, recovery readiness, terminal revision
and commit watermark; a refused stale baseline must not credit or destroy, and a
newer valid repair must settle once. Include reconnect/floor changes and packet
loss, without forcing health or gameplay progression. On mismatch, stop the new
run, restore its isolated candidate/config/save rollback only, retain raw logs.

## Remaining full goal

Operational revision exhaustion still requires a properly isolated namespace
rollover and delayed old-message rejection, not clearing counters in place.
Other recovery providers, source authority, audio transport, resource/visible
mechanism mapping and all eight groups remain open. Semantic denominator is still
unproven; terminal count remains 0. Historical 4/19 scoped offline closeout rows
are not four completed groups. No native acceptance or full-goal completion claim.
