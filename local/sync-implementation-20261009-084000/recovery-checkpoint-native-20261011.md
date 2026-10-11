# Checkpoint Native Preparation Increment

Status: unpublished protocol-131 candidate, not a checkpoint or full-goal
acceptance. Accepted V45 and its matrix/progress remain unchanged.

## Native Counterexample

`build/real-play-20261011-152732-417` remains FAIL. After real native inventory
restoration and `ApplyCheckpointNativeContext`, a test postfix threw once.
Retry entered inventory and native context again: both counts changed from
one to two, `hostContinuationPrepared` became true, and no failed receipt
existed. This was a controlled same-process checkpoint attempt after ordinary
second-floor checks, not a host-process restart.

Result SHA256:
`74F0B67E87A8EBABE1C28FDF4C50C57CB0659ABD65F5879ECB62A798EEBD10B9`.
Baseline DLL:
`8543211BB7B58FE15E0B3F4BB404FF46A08ECE43EBDE140AA3CDE499CCE04E4A`.

## Product Change

Only `src/EtgMultiplayerHostContinuation.cs` changed relative to
`pf-rv-20261011-145048/full-source`.

- The whole native checkpoint preparation now has a bounded eight-actor
  receipt, an active reentry guard, and exact native/session/transport leases.
- Native inventory, NPC, stats, context, floor-entry, cooperative cleanup,
  floor invocation, and final input release validate the captured lease.
- Partial failure retains a failed receipt and restores input/damage
  protection only for the still-current captured owner. It cannot replay on
  that actor. This is quarantine, not rollback.
- Host preparation and final restoration counters are published only after
  their guarded native stages succeed. Retired leases cannot publish.
- Client transport and admitted host identities are checked independently.
  An empty client run ID remains valid.
- Captured checkpoint ID/epoch/participant/host, not decoded object reference,
  distinguishes a genuinely new checkpoint from equivalent or conflicting
  duplicates. Destroyed actors release capacity; a live failed actor does not.

`build-checkpoint-native-identity` compiled all 287 sources against 17 actual
game/API references. Candidate DLL SHA256:
`44CE4C811DC83CB2708F8555B3314CEE051887C8F9BED7CB13D97A9820F9DDE5`.

## Offline Review

Matched runs:
`recovery-journal-income-host-lease-final-before-20261011-155936-360`
(63 checks, 53 failures) and
`recovery-journal-income-host-lease-final-after-20261011-155936-346`
(63 checks, zero failures).

Independent review `hc-rv-20261011-1600` passed all 22 compiled mutants,
17 evidence corruptions, eight projection corruptions, and the exact
76-before/85-after member projections. Shared controls: 479 equipment,
90 post-inventory, and 244 completion checks. Native objects, NPC operations,
checkpoint codec, and admission in these regressions are explicit fixtures.
This review does not execute Unity.

Review result SHA256:
`B47C70F8E62090B715317B000DDCF80BDD08724F051787876B431D69A1F695D8`.
Complete source descriptor SHA256:
`2B789E11AF53916F568266401FA5F577C4A694E7CC1DDB8C7E69D752B82C9637`.

The incomplete `hc-rv-20261011-1555` is retained: its Dungeon mutant survived
because the fixture changed both Dungeon and data. The corrected fixture
changes Dungeon while retaining the same data; the fresh review rejects
that mutant independently. Earlier 15/10, 31/7, and 60/1 counterexamples are
also retained. The completion fixture compilation failure in
`../tc-hc-control-20261011-155123-363` is retained; an explicit active-checkpoint
fixture field fixed that projection boundary, without changing the product.

## Native After Results

`build/real-play-20261011-153555-013` PASS exercised the earlier receipt build.
Result SHA256:
`B242D7B2316C6A0FC4BCD7F8FDD1174995920291C7489BF15735253B25D35D6E`.

`build/real-play-20261011-155123-431` PASS exercised the current candidate.
Result SHA256:
`0485959A68380DA0278C1C5AB97750670D615C0BBAC1992897470990AF578935`.
Host PID 10292, process `67d5a6b2e05e4246bb8b73e190edb2f8`, checkpoint
`7fa2fa8164514a1dacfc12ed593439a0`, epoch 105568531, floor 2.
Inventory/context calls stayed at one across three retries; failed receipt,
pending state, input/damage protection, and durable bytes were retained;
prepared remained false and completed-restores remained zero.

Frozen checkpoint SHA256:
`22BBB2A656C82AC67599C7FE5B894C7D346AB455F1A56DA8A68EAFF4ABEB818C`.
`probe-host-fault-contract-20261011-155443-069` passed 268 receipt checks and
revalidated the actual pair and durable hash. Its earlier six newline/type
counterexamples remain preserved; it is not another Unity run.

All three native runs disposed both owned processes with no finalization
failures. Their five formal non-save files were unchanged. Tests used the
user's save waiver: `saveChangesAllowed=true`, `nativeIsolationVerified=false`.
There was no deployment or new isolation acceptance.

## Visual Evidence And Remaining Scope

OMP read the current fault screenshot and both floor-2 screenshots; the
coordinator did not view images. Nonblank rooms and the intentional host
failure banner are visible. Player identity, HUD numeric meaning, and a
possible bottom-edge layout/cropping issue remain unconfirmed. Static images
do not establish input, audio, restore counts, or complete synchronization.

OMP archive `host-continuation-native-vision-20261011-155123.json` SHA256:
`81B2C43D78A09D2971A45549BC78505A478DC5428D505C1098201E96FC904A0D`.
The completed ordinary worker was closed after archival.

Actual host-process interruption, durable checkpoint startup, native Continue
Host menu, surviving-client re-admission, and subsequent floor continuation
still need a dedicated native test. The controlled entrance/direct native
floor transitions here are not natural campaign progression. All wider
player-visible mechanisms/effects, complete denominator, ten fault classes,
audio/resource lifecycles, independent integration, and final native acceptance
remain required. No terminal mechanism acceptance count was advanced.
