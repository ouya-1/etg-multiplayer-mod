# v29: validated receiver-side coin capacity reclamation

The full player-visible synchronization goal remains active. This checkpoint
does not close a mechanism family or inventory item. Protocol 124 is unchanged.
No game launch, deployment, save/config access or stopped research was resumed.

## Product repair

A full 4096-record receiver ledger tried to admit terminal/live rows before
reclaiming cut-covered records. Baseline wallet application could also precede
discovery of an invalid terminal prefix.

The receiver now stages a copy of the actual ledger, validates terminal rows,
exact duplicates, immutable terminal revisions and complete snapshot bounds,
then reclaims eligible records before installing the staged ledger. Validation
failure returns before wallet adoption/credit, persistence and Ready publication.
An absent grounded record requires both the complete snapshot frontier and the
installed cut: frontier alone cannot stop a delayed incremental spawn.

Explicit live members survive reclamation. Same-snapshot terminal blockers stay
until live application has suppressed resurrection. Final equal-cut compaction
then removes them. Revision exhaustion remains exhausted after a maximum cut.
Native allocation failure retains admitted records and holds Ready for retry,
without recrediting the wallet. Existing per-row live admission semantics remain;
this is not a claim of atomic native object allocation for the whole snapshot.

Host cut production and host capacity/refusal handling are still open. This
receiver repair is a prerequisite, not a claim that long-run capacity is solved.

## Evidence

All paths below are relative to this same implementation ledger.

- Before: `coin-capacity-before-src-20261010-022222-177`, all 275 sources frozen.
- Matched runs: `recovery-coin-snapshot-capacity-before-v29-final/result.json`
  and `recovery-coin-snapshot-capacity-after-v29-final/result.json`.
  Identical 34 case names, fixture/compiler/reference/runner identities;
  before compile 0/test 1 with 24 failures, after compile/test 0 with no failures.
- Independent proof: `coin-capacity-review-v29-anchor-final/result.json`.
  Actual Roslyn member spans, raw logs, source, response and executable hashes;
  12 compiled product mutations each fail a named case and complete all 34 cases.
- Genuine game API: `build-capacity-v29-final/result.json`, 275 sources, exit 0.
- Current controls, each `ACTION-capacity-v29-final/result.json`:
  snapshot80, terminal52, admission55, grant51, adopt55, order51, plugin114,
  income38, live-coins38, identity68 and recovery30, all zero failures.
- Audit unit tests: `audit-tests-anchor-after-v29/result.json`, 183 pass.
  F31 distinguishes the original compaction-after-admission defect and the
  staged receiver repair. F25 continues to validate staged terminal import.
  Both remain source evidence, never runtime acceptance.
- Fresh full audit: `../sync-audit-20261010-024351-526`, all nine stages pass.
  Seven stages forced and matched; resources/derive retain exact-key and output
  hash matched repeat proof. Ten final outputs and three artifact outputs repeat.
  Audit validation: 183 unit tests and 22 scanner assertions pass.
- Independent integration: `audit-integration-v29-20261010-025651-428749/result.json`,
  PASS. All 275 current/audited/genuine-API sources match, indexed audit artifacts
  and all raw capacity/anchor/control results verify. F24-F31 are source evidence
  only. Counts: 378052 inventory, 1347613 relations, 86325 coverage, 168148
  unresolved; these are scanner observations, not a semantic mechanism denominator.
  Prior v22 counts were 377889/1347188/86325/168081 respectively.
- Protection: `protection-capacity-v29-final.json`, raw exit 1, 27275 checked,
  47 editable changes, exactly the 92 previously confirmed historical deletions.
  Independent comparison found no new violation; no blanket waiver was added.

Chunk assembly, baseline parsing, terminal ledger and wallet/application methods
are extracted from actual product source. Native Unity object allocation,
transport delivery, file I/O and recovery providers include fixture boundaries.
Initial 28-case runs are retained separately; only the final matched 34-case
pair supports the claims above.

The first full audit `../sync-audit-20261010-023900-291` failed at review because
anchor extraction checked a multiline marker against individual source lines.
The failure log is retained. Actual anchor extraction now checks every line of
the contiguous marker without discarding text or weakening frozen source hashes.
Seven new tests include build's actual anchor-collection statements, LF/CRLF,
exact start lines, missing/changed lines, baseline absence and hash drift.
Matched `audit-tests-anchor-before-v29` / `audit-tests-anchor-after-v29` runs
execute the same 183 tests: four error instances before, none after. Original
rule bytes are frozen in `audit-anchor-before-v29.py`. The previous 176-test
and capacity-review outputs remain historical evidence, not overwritten.

## Ten Faults

| Fault | Current evidence and boundary |
| --- | --- |
| Reordering | Post-frontier and above-cut records survive; frontier alone refuses reclamation. Real cross-channel scheduling remains open. |
| Loss | Missing chunk never reclaims; newer complete retry recovers all 65 live rows. Real delivery remains open. |
| Conflicting duplicate | Conflicting terminal state/revision rejected before credit or destructive reclamation; exact duplicate accepted. |
| Wrap | Maximum cut cannot restart exhausted local allocator; invalid cut above frontier rejected. |
| Expiry | Terminal rows at/below cut reclaimed; above-cut terminal retained. Host cut production remains open. |
| Budget saturation | Full 4096 grounded/terminal ledgers, incoming live/terminal rows and explicit live exceptions. Host production relief remains open. |
| Pooling | Existing replica identity retained; null native allocation holds Ready and retries. Actual Unity pool lifecycle remains open. |
| Owner loss | Existing provider controls cover missing native prerequisites; object/owner destruction during Unity application remains open. |
| Floor change | Current-floor live IDs are used; full delayed-packet/floor/pool integration remains open. |
| Recovery | Candidate preflight before wallet; incomplete assembly and native allocation failure hold Ready; retry does not recredit. Real reconnect remains open. |

## Isolated Probe And Rollback

Before native execution prove new test paths/processes do not overlap stopped
research, separate both save/config roots, freeze candidate/source/API/native
bridge identities and record rollback points. Leave formal plugins and saves
untouched. Populate receiver terminal capacity, transfer a complete authorized
cut snapshot, reorder stale spawn/remove/grant messages, drop a middle chunk,
retry, reconnect and change floors. Observe both wallets, object registry,
terminal revision/cut, pending state and Ready. Confirm explicit live survivors
and post-frontier arrivals persist, absent cut-covered coins never resurrect,
and native allocation retry cannot duplicate credit or objects. Abort and roll
back only the new isolated pair on any invariant or isolation failure; retain
raw evidence. This authorized probe has not yet executed.

## Cleanup And Completion Boundary

Use Python -B/PYTHONDONTWRITEBYTECODE=1 to avoid new disposable bytecode.
The earlier policy-blocked 88-file cache removal was not bypassed. Frozen
sources, raw failure/success logs and referenced compiled artifacts are evidence
and remain preserved. Protection retains the raw historical 92-deletion result
and compares exact paths/hashes, without a general exemption for build files.

Full terminal count remains zero; the semantic mechanism denominator remains
undetermined. Four of 19 historical scoped closeouts do not mean four groups
or four independently proven full-game mechanisms. Full provider/item mapping,
host cut/refusal lifecycle, all other group requirements and native acceptance
remain unfinished.
