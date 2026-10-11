# V42 Authored Audio Peer Storage

Status: verified offline, implementation still in progress. No mechanism or
group is closed. The full semantic denominator is unknown and terminal count is
zero. The nineteen historical closeouts, including four verified-offline
subitems, are unchanged.

## Product Changes

- Added actual journal-to-peer delivery and bounded receiver storage. Admission
  is atomic across current peers, with scope and owner/emitter lease checks.
- Added open/event storage ACK, retransmission, immutable packet retention,
  exact ulong sequences and authenticated peer-incarnation checks.
- Captured position before native PostEvent and added strict BF/C0 framing,
  protocol126, reliable transport policy, tick, clear and dispatch integration.
- The complete candidate DLL exposed a missed world allowlist: valid inner
  packets failed real envelope and outer-entry validation. The allowlist is
  now repaired. The original twelve failing route checks are preserved.
- Bounds: three peers, sixty-four pending events per peer, 1024 receiver
  records, thirty-two journal handoffs per tick, eight sends per peer per tick
  and 0.25-second retry. Overflow/reconnect debt requires a future baseline.

## Evidence

All paths below are relative to this ledger unless explicitly project-relative.

- `authored-audio-transport-review-v42-final/result.json`: matched269 checks,
  53 failures before and zero after, plus27 compiled mutants detected.
- `authored-audio-world-route-before-exact-v42/result.json` and
  `authored-audio-world-route-after-v42/result.json`: matched42 checks,
  twelve failures before and zero after, using full candidate DLLs.
- `build-authored-audio-transport-route-v42/result.json`: all280 current product
  sources compile against real game APIs. Five existing source changes and two
  additions are bound to the original278-source freeze. Protocol125 becomes126.
- `audit-tests-authored-audio-transport-v42-exact/result.json`:254 tool tests.
  Recovery controls under the `authored-audio-transport-v42-controls` label:
  core30, plugin114, coin grant51 and coin snapshot80.
- Project audit `local/sync-audit-20261010-133107-829`: nine stages verified,
  seven executed twice, ten final and three artifact outputs repeat exactly.
  Resources/derive were reused only after exact key and raw output checks.
- `audit-integration-v42-20261010-135123-159206/result.json`: independent PASS
  over current/audit/API source identities, raw regressions, mutations, tool
  tests, controls, frozen inputs, stage keys, runtime tools and repeatability.
  Counts:378487 inventory,1348586 relations,86325 coverage,168364 unresolved.
  These are observations, not a count of independent visible mechanisms.
- `protection-authored-audio-transport-v42-final.json`:27275 checked,
  fifty editable changes and the exact92 historical deleted paths; no new
  protected-file violation. The sole added editable path versus v41 is the
  intended `src/EtgMultiplayerWorld.cs`.

Failed compile, route, tool and mutation attempts remain preserved. The frozen
audit was finalized and independently verified before editing progress; it
must not be refinalized after publication.

## Verification Limits And Remaining Work

The managed fixture executes actual capture, tick and delivery code with
Unity/native-call and send stand-ins. Native callsite IL and dependency loading
are metadata evidence only. The full-DLL route test exercises static framing
and envelope checks, not sockets, instance dispatch or native playback.

Storage ACK is not Wwise execution. The receiver inbox still needs a playback
consumer, remote emitter binding, position/lifetime maintenance, native failure
handling, loop/stop semantics and live-playing/reconnect/overflow baselines.
It currently backpressures when full. No native game was launched or deployed.
All eight groups, full per-item inventory reconciliation/regression and the
authorized new isolated dual-client acceptance remain required.
