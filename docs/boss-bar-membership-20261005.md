# Boss Bar Membership: Candidate Repair

Status: offline verified candidate for part of LOG1005-02. No game launched,
formal plugin deployed, or task closed. The user's first-target bar freeze and
LOG1005-01 intro standstill are not explained by this repair.

## Counterexample

`TickBossSync` rebuilt all bars whenever the visible member signature changed.
When the first twin disappeared, this replaced two native bar segments with
one. The surviving twin then occupied the whole bar instead of its original
half. The same fraction rescaling affected any shared multi-member boss bar.

The extracted pre-fix methods failed:

`FAIL: first death retains native two-segment denominator`

Evidence: `build/boss-bars-20261005-031811-526/result.log`.

Native `GameUIBossHealthController.LateUpdate` divides each member's current
health by maximum health and then by `barSprites.Count`.
`DeregisterBossHealthHaver` zeros the departed member's segment and leaves a
null slot while another member is alive. It clears extra segments only when
no live member remains. `DisableBossHealth` instead resets the whole encounter.

The repair uses native deregistration for removal-only membership changes in
the same room with unchanged controller ownership. New members, replacements,
controller changes and room changes still rebuild the bars. Native UI absence
does not consume a pending membership update. World reset clears the ledger.
Per-actor authoritative current/maximum health updates remain unchanged.

## Verification

- `build/boss-bars-20261005-032126-845`: 41 checks, 10 targeted mutations
  rejected at their expected assertions. Actual product methods and four
  native decompiled membership methods execute with stubbed engine/UI objects.
  Fraction calculation models the native LateUpdate expression.
- Both first-target orders, first death, survivor healing, changed maximum
  health, four-member bars, actor/controller replacement, UI recreation,
  expiry, room change and reset are covered.
- `build/boss-intro-selection-20261005-031945-653`: 65 checks and 18 mutations
  passed after updating the helper call-site contract.
- `build/boss-bars-native-il-20261005-032734-178`: 14 checks including two
  in-memory removed-instruction checks against the actual game and product
  DLLs. Confirms native division/slot/cleanup methods and product dispatch,
  health updates and ownership reset. This is structural IL evidence, not
  native execution or a complete control-flow proof.
- All five manifest entries in each boss-bar source/IL batch were rehashed.
  Frozen files match their manifests; current input files match the snapshots.
- Product `build_and_run.ps1 -BuildOnly`: passed, not deployed.
- Existing ordinary entry point with `-FullRun -FullRunRoute Abbey
  -FloorCount 5 -PrimaryDisplay`:
  `build/real-play-20261005-032734-239/result.json`, `COMPILE_ONLY`,
  `launched=0`, `expectedWorldCount=7`.

Every offline test has `nativeUnityExecution=false`. Compile-only experience
reports contain no runtime measurements.

## Frozen Identity

| Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerBosses.cs | A058163A2B148CDF350956DF7E16D042B5CCC25F29BCBA34349A055BE46E4475 |
| tests/BossBarTests.cs | DB6A759C2DA5D879C17D799AECC16C77C1D091184CCABC6F3D417B85F1A6B726 |
| tests/test_boss_bars.ps1 | B5208B29C5ECAF8BFF9752A681AAF43D460F4C61DE7BBE681D4E9255E3CE753F |
| tests/BossBarNativeIlTests.cs | A1768F95ED567FC602A0241968251EEFEB183451F38950059094050AD1A3C2BA |
| tests/test_boss_bars_native_il.ps1 | 6051EE0C56C04B6AED384DD2D663924FEB76DF4D19C094916A06DFE643A6D399 |
| build/EtgMultiplayerMod.dll (p100) | D983B4E2A4B42FC810BA5D5462CBC947A191AAF184DEAA9E7E30AE4E621B9511 |

The ordinary compile receipt still reports formal installed DLL
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
The new build is not the earlier pedestal-only p100 snapshot. Neither snapshot
has live acceptance evidence for these candidate repairs.

## Remaining Evidence

The supplied logs do not prove that this code revision was deployed or that
both twins' authority health records and rendered segments existed when the
user observed the initial freeze. Native `BroController.EnrageCR` may heal the
survivor up to its configured fraction, so healing must not be mistaken for a
sync regression.

The frozen batch still needs both damage orders, both native health values,
both visible segments, first death, native enrage/healing, final death and
actual post-combat departure observed on every peer. The ordinary route remains
the primary gameplay acceptance path; optional Boss Rush visual coverage cannot
close normal-flow intro, door or loading failures.
