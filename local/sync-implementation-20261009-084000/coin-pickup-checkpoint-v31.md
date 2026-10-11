# V31 Ordinary Currency Pickup

Scope: registered ordinary currency pickup and retry, not all currency sources,
native lifecycle closure, the recovery group, or the full synchronization goal.
Protocol 124 is unchanged. No deployment or native execution.

## Product Repair

`CurrencyPickupPrefix` previously permitted the native implementation for an
unregistered coin. Native `OnPreCollision` sets `m_hasBeenPickedUp` before calling
`Pickup`; ordinary `Pickup` credits the primary player's wallet and destroys the
coin. A host registration refusal or client announcement rejection could
therefore bypass authoritative team income and become permanently unretryable.

The prefix now observes an unregistered ordinary coin through the actual host
registration/client announcement path and never falls back to native credit in
an active session. Unavailable registration rearms the native collision latch.
Registered pickup requires the exact native instance, current floor, grounded
phase and nonterminal ledger state. Missing player/manager, foyer/loading and
client floor transition cannot commit income. Ghost touches and refused host
terminal/grant admission rearm; valid host pickup uses the existing team commit
and client pickup uses the existing claim path. Meta currency and no-session
execution remain explicit native exceptions.

## Executed Evidence

All paths below are relative to this ledger unless prefixed `../`.

- Frozen product: `coin-pickup-before-src-20261010-040128-064` (275 sources).
- Matched final fixture: `recovery-coin-snapshot-pickup-before-v31-expanded` and
  `recovery-coin-snapshot-pickup-after-v31-expanded`: 37 identical checks,
  compile exits 0/0, test exits 1/0, failures 30/0.
- Independent product/source/fixture/compiler/reference/Roslyn identity and
  14 actual compiled mutants: `coin-pickup-review-v31-expanded/result.json`.
- Genuine API build: `build-pickup-v31-20261010-0407/result.json`, 275 sources,
  compile exit 0. No Unity runtime proof is inferred.
- Thirteen current controls: snapshot80, adoption55, grant51, order51,
  terminal52, admission55, identity68, plugin114, income38, live38, core30,
  receiver capacity34 and host cut35, all zero failures. Action result directories
  end in `pickup-v31-controls`; capacity/host-cut use
  `recovery-coin-snapshot-pickup-{capacity,host-cut}-v31-controls`.
- `audit-tests-pickup-v31-final/result.json`: 193 audit-tool tests pass.
  F33 recognizes original and repaired source with a source-evidence ceiling;
  four rule cases cover original/current LF/CRLF, owner placement and ordering.
- The extractor now uses case-sensitive C# identifier comparisons. Two tests
  invoke the actual PowerShell/Roslyn extractor to distinguish method
  `NextCoinClaimId` and field `nextCoinClaimId`, and reject an uppercase mismatch.
- Early extraction/compile failures, the original 35-check runs and
  `coin-pickup-review-v31-final` are retained. The initial no-loading mutant
  survived because observation also guarded loading. Registered loading/foyer
  cases were added, then the same final fixture reran against both versions.
- Full audit `../sync-audit-20261010-041244-039`: all nine stages and sixteen
  validation checks pass. Seven stages were forced and matched; resources/derive
  retain exact-key/output-hash matched repeat proof. Ten final outputs and three
  artifact outputs repeat. Tool tests193 and scanner assertions22 pass.
- Current audit observations: inventory378090, relations1347700, coverage86325,
  unresolved168160. These are scanner counts, not a semantic mechanism denominator.
- `audit-integration-v31-20261010-042740-826247/result.json` independently passes:
  all275 current/audited/API sources, indexed audit artifacts, matched pickup
  proof and13 controls, F33 source-only state and retained prior finding states.
- `protection-pickup-v31-final.json`: raw exit1,27275 checked,47 editable changes
  and92 exact user-confirmed historical deleted paths, zero new differences.
  The raw exit and complete path set remain evidence, not a blanket exemption.
- `progress-before-v31-20261010-041244-039.json` preserves the v30 progress
  identity. Progress publication follows audit finalization and independent PASS;
  it is bookkeeping, not permission to rewrite the frozen audit.

Fixture boundary: actual product pickup, observation, registration, grant,
income application, terminal/finish, announcement and claim methods execute.
Unity objects, transport send acceptance, journal I/O and visual flight services
are fixtures. Collision latch field behavior is modeled from native code;
actual Unity collision scheduling, pooling and network delivery are not proven.

## Ten-Fault Map

| Fault | Evidence and Boundary |
| --- | --- |
| Reordering | Unobserved touch before observation registers/announces; terminal repeat cannot remint. Wire order controls rerun separately. |
| Loss | Repeated client touch retains the announcement/claim without duplicate creation; actual packet loss/scheduling remains native acceptance. |
| Conflicting duplicate | Exact native-instance, floor, phase and terminal guards; income/source and identity controls rerun. |
| Wrap | ID/revision exhaustion refuses without native credit or identity consumption; host-cut35 covers no counter restart. |
| Expiry | Refused terminal transition rearms pickup; expiry removal/ClearWorldCoins handling remains independently open. |
| Budget saturation | Full world table, receipt/terminal admission and exhausted revision refuse without native fallback; later freed capacity retries through team income. |
| Pool reuse | A different native instance under a stale reverse key cannot grant; actual Unity pool scheduling remains open. |
| Owner disappearance | Missing player/manager, ghost touch, stopped session and no plugin exceptions; peer delivery and owner lifecycle remain open. |
| Floor change | Loading, foyer, transition and stale-floor guards cover both unregistered and registered touches; floor cleanup remains open. |
| Recovery | Thirteen current controls cover admission, cut, snapshot, readiness and durable wallet paths; no whole-group closure inferred. |

## Isolated Native Probe and Rollback

Only use a newly proven disjoint two-end environment, with isolated saves and
configuration and frozen candidate/source/installed DLL identities. Never restart
the stopped research or touch formal plugins/saves. Record rollback copies before
deployment. Trigger ordinary currency touch before observation, after a safe
admission refusal, after capacity relief, after client announce rejection, during
load and after ghost touch. Verify one authoritative team credit, no native-only
wallet change, original coin retryability and no stale-instance grant on either
end. Include meta/no-session exceptions. Capture native collision/claim/commit,
wallet, terminal, source identity and bounded send records. Any failure requires
rollback and retained evidence. This probe has not been executed.

## Remaining Work

- Host native expiry and `ClearWorldCoins` still ignore failed terminal admission;
  these are confirmed product gaps, not unknowns or exclusions.
- Finish source/provider mapping, individual currency sources and the other
  seven groups, semantic inventory reconciliation and per-item regressions.
- Full semantic denominator remains undetermined; terminal count remains 0.
  Historical four-of-nineteen scoped closeouts are not full-group completion.
- Authorized isolated native acceptance remains required, not "unauthorized".
