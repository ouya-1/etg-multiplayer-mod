# v23 Terminal Import Checkpoint

## Product Change

`src/EtgMultiplayerCurrency.cs` decoded the host terminal revision but called
`MarkTerminal`, replacing it with a local counter. Host revision 100 with cut 50
could become local revision 1 and be compacted. A late live baseline revision 99
then created a visible replica. This was reproduced through actual extracted
HandleCoinBaseline, installer, ledger and replica code, not a copied algorithm.

`CoinTerminalLedger.InstallTerminal` now preserves the authoritative revision,
relabels provisional same-state records, and keeps installed host decisions and
revisions immutable. Failed installation returns before live readiness publication;
the existing finally revokes previously latched Ready. Counter exhaustion refuses
new local allocation rather than wrapping to zero. Wire protocol remains 122.

## Verified Evidence

All paths below are relative to this existing implementation ledger unless stated.

- Original sources: `coin-terminal-before-src-20261009-231614-524`.
- Matched final fixture: `recovery-coin-terminal-before-v23-final-20261009-232300`
  has compile 0/test 1, 52 checks/29 failures; corresponding
  `recovery-coin-terminal-after-v23-final-20261009-232300` has compile 0/test 0,
  52 checks/0 failures. Earlier fixture attempts remain as raw evidence.
- `coin-terminal-review-v23-20261009-232500/result.json` verifies raw commands,
  logs, hashes, parser/extractor UTF-16 spans, equal fixtures/compiler/runner,
  matching case names, unchanged protocol and current API source set. Eleven
  compiled product mutants all failed their expected assertions.
- Current controls: plugin 114, income 38, live coins 38, row identity 68, core 30;
  all pass. Exact result paths are in progress and matrix evidence identities.
- `build-coin-terminal-v23-20261009-232300`: all 273 current sources compile
  against actual game API assemblies, no deployment. Independent
  `local/floor-readiness-native-20261009-231946-388` also compiles current sources
  and passes 48 floor metadata assertions; metadata is not Unity execution.
- Actual audit rule F25 recognizes frozen original and current source states.
  Full audit tool suite passes 147 tests. The valid v22 full nine-stage audit
  predates these product changes and is explicitly pending refresh.

## Fault Applicability

- Reorder: terminal then late live baseline cannot resurrect the coin. General
  baseline cut monotonicity and grant/remove cross-channel order remain open.
- Loss: duplicate/retry installation retains identity without extra income.
  Real datagram loss and retry scheduling are not simulated here.
- Conflicting duplicate: same state with changed authoritative revision, or
  same revision with different terminal state, refuses publication.
- Wrap: zero revision rejected; maximum revision retained above cut; exhausted
  local counter cannot mutate an existing ground record or restart at zero.
  Coin-ID exhaustion and every host caller's refusal handling remain open.
- Expiry: Expired and Collected are independent tested terminal states.
  Transport TTL and expired-session envelopes are separate boundaries.
- Saturation: 4096 occupied records block terminal insertion and revoke Ready.
  Fixture clears capacity to test retry/no recredit; production capacity recovery
  and ignored live-row MarkGrounded failures still require implementation.
- Pool reuse: terminal suppression avoids allocation, but Unity pooling is stubbed;
  actual pool lease/instance-ID reuse remains unverified.
- Owner disappearance: current plugin 114 retains prerequisite controls; no new
  claim about native owner destruction is made.
- Floor change: current plugin/core namespace controls retained. Wire envelope
  authentication and real floor lifecycle are outside this fixture.
- Recovery: fresh, grounded and provisional terminal records, duplicates,
  capacity refusal/retry and Ready revocation tested through product code.

Explicit exceptions: live baseline members below cut remain live. Exact terminal
cut may compact terminal records. Provisional local terminal revisions, including
larger values, do not override the authoritative host revision.

## Native Plan And Next Work

Native dual-end acceptance is authorized, not performed. First establish a new
disjoint isolated pair, separate saves/config, frozen DLL/source/protocol/assets,
rollback point and proof of nonoverlap with stopped research. Never restart its
old terminals or alter official saves/plugins.

Then collect paired logs and visible replica counts for host terminal rev 100/cut
50 followed by delayed live rev 99, both states, reconnect and floor transitions;
expect no recreated coin and no extra wallet credit. Inject conflicting imports
and terminal capacity exhaustion; expect no Ready until a valid repair, with
native input locks and wallet unchanged except already-authorized income.
On failure stop the isolated candidate, restore only its recorded rollback point,
and preserve raw evidence. No old native failure is closed by these offline runs.

Continue with grant/remove revision propagation, cut admission, live-row ledger
capacity and host allocation refusal paths, then the other eight-group/full
inventory work. Full scope remains active: four of nineteen scoped closeouts,
zero full inventory terminal items, semantic denominator unresolved.
