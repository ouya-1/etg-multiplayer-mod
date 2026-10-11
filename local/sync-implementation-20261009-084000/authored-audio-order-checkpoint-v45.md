# V45 Pending Event Position Barrier

This is bounded actual-product offline evidence, not full-goal completion.
The full V43 continuation remains authoritative. All eight groups remain open;
the semantic denominator is unknown and no semantic item is made terminal here.

## Product Counterexample

V44 scanned moving emitters before draining older captured events. It could emit
Position(P2), then Event(P1), moving a remote emitter backwards to the older pose.
The defect also survived partial 32-event drains and required-peer backpressure.
A reentrant native PostEvent with no journal reservation required a separate
in-flight guard; journal Count alone was insufficient.

The sole product change is in EtgMultiplayerAuthoredAudioTransport.cs. Position
sampling is deferred whenever authoredAudioPostsInFlight or journal Count is
nonzero. Deferred emitters retain their fair queue entry. End remains eligible
so owner/pool termination can free bounded emitter capacity during a pending post.
Protocol 127 and immutable delivery bytes are unchanged.

## Evidence

- Complete 281-source V44 freeze: audio-order-barrier-before-src-20261010-193124-025.
- Matched actual-product runs: authored-audio-order-barrier-before-20261010-193218-160
  and authored-audio-order-barrier-after-20261010-193249-154, 338 identical cases,
  five assertion failures before and none after. All previous 332 cases retained.
- authored-audio-order-barrier-review-20261010-1936/result.json independently
  verifies compiler/source identities and seven compiled, detected mutants.
- build-authored-audio-order-barrier-20261010-1933/result.json compiles all 281
  sources against genuine game APIs; authored-audio-order-barrier-route-20261010-1935
  has 69 actual full-DLL framing checks, not socket/Unity execution.
- audit-tests-authored-audio-order-v45-final/result.json: 276 raw tool tests.
  Recovery controls under authored-audio-order-v45-controls: 30/114/51/80 cases.

The retained lifecycle suite covers disorder, loss, conflicting duplicates,
sequence exhaustion, expiry/scope, budgets, pooling, owner loss, floor changes and
recovery boundaries. This does not mean all resources have ten-fault acceptance.

## Native Safety And Remaining Work

Readonly launch tests execute the actual runner AST and prelaunch block.
Eight matched cases change from two authorized-bypass failures to zero failures.
The legacy 17-case gate regression rejects three mutants; independent verification
readonly-launch-verification-20261010-191705-987/result.json records 311 checks.
The actual build/real-play-20261010-190954-998 run is COMPILE_ONLY, launched=0,
with unchanged observed formal file/save contents and metadata. It used V44's DLL;
this is safety evidence, not a current-product native run.

Authorization is present but cannot substitute for protection before the known
Unity Analytics first write. Both authorized and unauthorized live launches now
stop before resource allocation. No Sandbox, old native study, game, deployment,
global input, forced readiness, boss kill, health or physics modification is used.

The native pose contract has ten genuine managed-IL checks at
audio-pose-native-contract-20261010-192636-574/result.json. It proves method order,
not native queue timing or audibility. Full nine-float command-space pose,
registration/static/virtual/manual-setter semantics, RTPC, resource-specific
one-shot/loop/stop, active-playing overflow/reconnect baselines, full inventory
mapping and new protected isolated two-end acceptance remain required.

## Audit Gate

The candidate audit is local/sync-audit-20261010-194527-218. Publication is permitted
only after its two pipeline invocations, validation, evidence/final repeat checks,
and independent verify-audit-v45.py pass. Published audits are never refinalized
after progress changes. Checkpoint acceptance also requires verify-checkpoint-v45.py.
Pi review reports are source-derived review leads, never executed acceptance.
# Accepted Integration

Independent integration
`audit-integration-v45-20261010-200616-690141/result.json` passed 1,320 checks
with 21 bound identities. The new frozen audit is
`local/sync-audit-20261010-194527-218`: 378,606 inventory observations,
1,348,870 relations, 86,325 coverage rows and 168,428 unresolved observations.
These counts are not the independent semantic denominator. Publication retains
all eight open groups, zero terminal items and no native execution claim.
