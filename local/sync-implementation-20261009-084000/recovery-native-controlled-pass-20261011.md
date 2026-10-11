# Controlled Native Recovery

The supported native run `build/real-play-20261011-123011-067` passed with two
real Unity processes and two floors. This is controlled same-player recovery,
not process-restart, full-run, or whole-goal acceptance.

- Product SHA256: `3F420572E1A152C706C68D3232084CF2AD9136C7EFEE342BEF5A49071A429D40`.
- Fixture SHA256: `46CB1D1CBE04A78E1D54EBD1759BD3EB303FC5C59C1EED7843BA80AD1110D5CF`.
- Result SHA256: `B850C178C3F87E673A1725B292833BCBC98AD53B38D47D1EA73CD17F40C1011F`.
- A receipt SHA256: `32E369B181F8F6B0ACA2DF08CD790FBE14A8E98D4F3D80999F3405AA414E071A`.
- B receipt SHA256: `D112426E1BD6EF2AD91BC3A86C4CB453F0476330F5248554C985074B9F676CA7`.
- B completed two distinct journals on the same native player, with exactly two
  journal restores and two native inventory clears. Four real health callbacks
  exercised four nested recovery calls. One old acknowledgement was rejected.
- The first acknowledgement was dropped in each cycle; retries completed.
  Native inventory, ammunition, currency, and keys were preserved. Successful
  transaction receipts retired, the next journal was persisted, and both peers
  continued to the second floor.
- Native screenshots `B/recovery-cycle2.png` and `B/floor2.png` were inspected.
  The installed plugin remained unchanged.
- `saveChangesAllowed=true`, `nativeIsolationVerified=false`; the user's
  2026-10-11 stop-isolation instruction applies. This was not an isolated run.

The previously failed startup, observer, native owner, and reflection-callback
runs remain intact. Accepted V45/protocol127/281 sources is unchanged; candidate
V46/protocol131/287 sources remains unpublished. All eight groups and broader
player-visible synchronization scope remain open.

## Process-Restart Follow-Up

The new supported `-RecoveryRestart` mode is not yet accepted. It will forcibly
terminate only its verified owned client, retain the product's durable journal,
wait for host-observed transport expiry, then launch a new runtime and endpoint.
The new process must use the native reconnect menu, not command-line auto-join.

Initial preflight failures are retained:

- `build/real-play-20261011-124725-111`: compile-only failure because the game's
  old mscorlib lacks the three-argument `Path.Combine` overload. No game launched.
- `build/probe-restart-contract-20261011-124725-054`: initial contract tests
  failed because the `Case` function's `Name` parameter
  shadowed the outer mutation field name. The helper was not weakened.
- `build/probe-restart-contract-20261011-124826-412`: all 66 argument and receipt
  cases passed after renaming the test parameter and requiring exact rejection
  prefixes. This is offline evidence only.
- `build/real-play-20261011-124826-599`: successful compile-only run, launched=0.
  A later probe-only strengthening verifies that the actual durable journal
  contains the controlled resource values before interruption; it requires a
  new compile-only run before native execution.
- `build/real-play-20261011-125013-897`: the strengthened probe passed
  compile-only, launched=0.
- `build/probe-finalization-20261011-125125-546`: 104 checks, one static
  registration-order failure after adding a second launch site. The original
  global string-position check compared different launch blocks. The revised
  test uses the PowerShell AST to check registration before metadata access in
  both launch blocks, with omitted-registration counterexamples.
- `build/probe-experience-20261011-125125-586`: 164 checks and 23 mutants passed;
  the report can select the retained replacement runtime for role B.
