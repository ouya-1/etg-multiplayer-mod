# Shrine Identity Integration Candidate

Status: UNPUBLISHED CANDIDATE, OFFLINE PRODUCT PATHS ONLY.

The accepted checkpoint remains V45, protocol 127, 281 sources. The V46
candidate remains protocol 130, 285 sources. The full goal in
`goal-continuation-v45-20261011-002804.txt` is active. All eight groups and
the wider player-visible scope remain open; the semantic denominator is
unknown and terminal mechanisms remain zero.

Paths below are relative to this ledger unless prefixed with `../../`.
Earlier notes and frozen evidence remain unchanged.

## Product Change

Only `../../src/EtgMultiplayerShrineTransactions.cs` and
`../../src/EtgMultiplayerShrines.cs` changed relative to the verified
285-source player-shot production freeze. No source or wire format was added.

Actual identity announcements create a separate admitted player object from
the physical transport Peer. A client physical host can legitimately have
binding zero and an empty participant ID. The previous shrine fixture used
one object for both roles, so its passing lifecycle cases missed this
integration failure.

- Shrine leases now capture physical host and admitted host identity
  separately, and do the same for the requester. Both exact objects,
  handles, slots, generations, bindings and participant identities are
  checked against their own registries and actual identity admission.
- Host envelope admission uses the admitted host binding, not the physical
  connection's possibly zero binding.
- Original-audience delivery snapshots retain separate connection and
  admitted-identity objects. A send callback that retires either identity
  cannot authorize a completion receipt or a following outcome.
- Same-context recovery settlement requires the original physical and
  admitted identities. Paid work cannot transfer to a replacement identity,
  connection, generation, binding or participant.
- Floor/admission tracking includes the new host snapshots. Existing
  transaction, replay, reservation and native-failure rules are preserved.
  No native cost, reward, RNG or gameplay rule was replaced.

## Matched Evidence

- Before: `shrine-identity-matched-before-20261011-082606-791/result.json`,
  42 checks, 39 failures; SHA256
  `5BF443B124044401AE60F18A6707545856ACFAD94098366BB62F62059F7B6D32`.
  Source: `player-shot-production-review-20261011-075957-749/full-source`.
- After: `shrine-identity-matched-after-20261011-082606-774/result.json`,
  42 checks, zero failures; SHA256
  `3B743E895AFF79B835D3BDA592889D3E736545B45A3314EE6DC7E8A7229A9A4F`.
- Independent review:
  `shrine-identity-review-20261011-082743-166/result.json`, SHA256
  `570905A76768D01D594DC9CB24A534EF7061E699FB2CB18EF8C22FA0C6CAEC7F`.
  Status `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`: 28 compiled mutants
  rejected by their named counterexamples, zero unverified mutations,
  16 evidence-corruption checks and six source-span corruption checks.

The two runs use identical ordered cases, fixture, runner, compiler and
four library inputs. Five complete product files are compiled with exact
projections from three further files. The independent verifier reconstructs
all 22 ordered UTF-16 source spans and complete generated text, including
parser and generated-source identities. It rejects changed offsets, lengths,
missing/duplicate spans and altered parser/generated identities.

Actual roster and identity producers/admission run before the actual shrine
request, host decision, result, deferred native fixture and delivery paths.
Real Harmony executes against controlled native substitutes. Fixture codec
241 remains distinct from product protocol 130. Unity objects, costs,
effects, conversations, clock and transport are fixtures; this suite does
not execute the outer world envelope dispatch or native Unity.
Expected-failure wrappers preserve counterexamples, not product passes.
Failed development runs remain retained.

## Build And Controls

`build-shrine-identity-review-20261011-081852-570/result.json`, SHA256
`FF0AE2F7ED29D0315EDB22CFF8D1207547A80166EE6386C884E3A110B0B9005A`,
compiles all 285 sources against 17 genuine API references. The independent
review verifies the complete 285-to-285 source set, exactly two changed
files, no additions, compiler/response/reference/log/artifact identities,
and freezes all current sources. The shared whole-build verifier's optional
zero-addition contract preserves its previous declared-addition checks.

The DLL is 3,706,880 bytes:
`build-shrine-identity-review-20261011-081852-570/EtgMultiplayerMod.dll`,
SHA256 `1EDAAB7719F8980F57E55143189E0C29939A1AC14A7F48CC2359DD4F772C06F3`.
All 26 genuine game/plugin ABI and IL checks pass. These inspect assemblies;
they are not native Unity execution.

Current shared controls:

- `shrine-identity-lifecycle-final-20261011-082301-411`: 153 checks pass;
  result SHA256
  `614C38AAFE2BA00BCA5E78C533E3358D9FDE96AFC85B173D29C8099DDB328979`.
  The review verifies identical shared inputs. The earlier delivery review's
  78 mutants remain historical evidence, not a new 78-mutant run.
- `player-shot-production-shrine-identity-20261011-082858-339`:
  74 checks pass.
- `identity-production-shrine-identity-20261011-082943-077`:
  80 checks pass, including the actual identity-to-shot-envelope chain.
- `audit-tests-shrine-identity-20261011-082606-949`: 330 tests pass;
  result SHA256
  `15FD8AABA82076E5285C8BD7D70416C4926828498D02F8CD977ED0AC11D61177`.

## Preflight And Protection

`../../build/real-play-20261011-082943-178/result.json`, SHA256
`CBCEF27E9CC0AA15D07DC98F416A75A963A5FDC99B3D49B8179C01020CE3AD3B`,
is current-DLL COMPILE_ONLY, launched zero. Strict structured verification
confirms zero ports, links, processes and cleanup failures, read-only audits,
70 save files and 105 entries with no changes/errors, and five formal file
hashes unchanged before, after and on disk. This is not native first-write,
ACL/ADS/registry, gameplay or audible/visual acceptance.

`protection-shrine-identity-20261011-082943-094.json`, SHA256
`27F3C3AC69C6E69F1BD1BCA8DF39AD8FE6BED8D09C0B3DF1B014C62D98E5157C`,
reports 27,275 checked, 69 editable changes and 104 violations. Exact
case-sensitive path/before/after comparison matches the preceding producer
check's 104 triples. The 12 changed triples match the original `drift`
records in `v46-protection-drift-20261010-210442-460/protection-check.json`;
the other 92 are previously acknowledged historical missing paths.

No formal change was adopted, restored or exempted. No baseline was reset,
failed audit re-finalized, checkpoint published, plugin deployed or game
launched. The formal DLL remains SHA256
`81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5`.
Accepted evidence remains unchanged:

- `matrix-v45.json`:
  `0E9CDBCC5AA47E0CC2161F7FD66E91A97D065978954FABC7D4EE4560DA5C18C6`.
- `../../tools/sync_implementation_progress.json`:
  `33C88FC1382AE28F2AFEE022651F4AECDD6850940C65B2F085DCC25222B5E875`.

## Remaining Work

This resolves the executed shrine identity integration counterexamples, not
the full shrine/native mechanism scope. Native transaction rollback and
partial-effect recovery, owner disappearance after commit, checkpoint
reconstruction and all applicable native fault cases remain required.
Recovery atomicity, receiver terminal latches, companion/orbital/hovering
coverage, Agunim resources, audio pose/RTPC/lifetime/audibility, exact semantic
inventory joins and isolated dual-end acceptance remain part of the goal.

The 12 unconfirmed formal changes and Unity Analytics first-native-write
isolation still block publication/native launch.

Cleanup: resolved project/ledger containment and reparse checks passed,
with no EtG/compiler/Python/dotnet task processes. The standard ledger
entrypoint completed successfully: all three cleaners reported
`NOTHING_TO_REMOVE`, zero files, and `STORAGE_CLEANUP_COMPLETE`. No evidence
or formal file was deleted. All 12 hashes in this note were checked against
retained files.
