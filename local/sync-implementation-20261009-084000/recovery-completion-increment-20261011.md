# Recovery Completion Increment

Status: independently reviewed offline candidate, not a published checkpoint.
Accepted V45 / protocol 127 / 281 sources is unchanged. Candidate V46 uses
protocol 131 and 287 sources. All eight groups and the wider synchronization
goal remain open; these checks do not establish a semantic denominator.

## Product And Evidence

- New `src/EtgMultiplayerRecoveryCompletion.cs` reserves an exact native player
  before callback-capable completion, validates captured native and managed
  state after each boundary, and publishes managed changes once.
- Failed native attempts remain quarantined (capacity eight). Successful
  completion retires only the captured successful journal receipt and inventory
  preparation, allowing a later journal on the same player.
- Shared lifecycle native helpers retain ordinary caller behavior. Armor-only
  recovery temporarily enables the native armor setter on dead non-robot
  players, then restores the intended health under the same validation.
- Review: `tc2-review-20261011-113450/result.json`,
  SHA256 `CF4512F66FBDD9FA3FC9642B22712057BCBFB04EB8928740421B36F919B040D4`.
  Status `PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE`: 235 matched cases, 233 failures
  before and zero after, 97 compiled mutations rejected, 21 evidence and eight
  span corruptions rejected. Independent Roslyn spans: 42 before, 59 after
  including the 14 full-file completion members.
- Controls: 479 equipment, 89 post-inventory, and 81 nonce cases pass.
- Next incremental source baseline:
  `tc2-review-20261011-113450/full-source`; `inputs.json` SHA256
  `EAE299A1C376252197797A85BBF98D8E682F73763D5E343233D7A3AEC57EFF6B`.
- Genuine API build: `build-recovery-completion-armor`, 287 sources and 17
  references. DLL SHA256
  `CF707BFE84A9635869A98C8D4BF17B7849CE60546BFCF3C8280BE47C6332221F`.
- Earlier failed compiles, the armor-only counterexample, and incomplete
  `tc-review-20261011-112330` remain intact. Its destroyed-retirement mutation
  had invalid C# after removing a foreach body; only the mutation construction
  was corrected for the successful fresh review.

## Native Boundary

The supported two-peer, two-floor run
`../../build/real-play-20261011-113641-864/result.json` passed with this DLL.
Both second-floor screenshots were inspected. The installed formal plugin
remained unchanged. This run covers native connection, floor readiness and
layout, not recovery completion.

The user's 2026-10-11 stop-isolation policy is active. Native runs use the
explicit save-protection waiver and are not described as isolated. No further
isolation research or save-isolation prerequisite applies.

Native terminal callbacks, two successive real journal restores, authentic
disconnect/process restart, host continuation, and broader gameplay still need
their own evidence. Native rollback and persistence failure handling are not
proven by the offline receipt/persistence boundaries.
