# R80 Candidate Review

Status: native diagnostic FAIL; follow-up fixes pending. All 83 GOAL requirements
remain in scope; no additional acceptance closure is claimed.

Product SHA256: `17583CBE4BDEED523BB871886BD70884AC696BAF054B9939E34F56244B648307`.
Protocol 107; host checkpoint/client journal 10/10. Formal plugin remains
`83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.

## Product Delta

Compared with R79 freeze `build/bossrush-batch-20261006-204713-726`:

- New `src/EtgMultiplayerGullOutro.cs` and `src/EtgMultiplayerGullOutroWire.cs`.
  Observe actual native corpse, shadow and 100 crow sprites. Stream full frames,
  including visibility, tk2d sprite scale and transform scale; client uses only
  pure sprite objects and the registered native corpse.
- `src/EtgMultiplayerCorpses.cs` registers the exact corpse and clears on reset.
  Native client Gull outro is disabled before Start; no BossKillCam/AI/reward
  replay. Audio is posted once at the first displayed frame.
- `src/EtgMultiplayerMod.cs` ticks, validates and routes B7 within the existing
  world envelope; `src/EtgMultiplayerProtocol.cs` advances 106 to 107.
- `src/EtgMultiplayerTransportPolicy.cs` adds audited State/UnreliableNoDelay B7,
  and restores B5/B6 ascending order without changing their delivery policy.

Five chunks at most form one atomic frame. Pending owners are bounded to 8 for
10 seconds; started presentation has 45-second maximum, 3-second freshness and
2-second host terminal repetition. Cleanup covers stale/end/world/exception.
Source, native resource and standalone tests cannot prove actual sorting,
material equivalence, timing, packet delivery or pixels.

## Fixture Delta

- [Gull review](r80-gull-review.md): actual-source adapter and wire tests.
- [Meduzi review](r80-meduzi-egress.md): unchanged strict egress conditions;
  one sampled enemy list, bounded actor identity/state and graph diagnostics.
  R79 does not reveal which term failed; no root cause is asserted.
- [Camera review](r80-room-camera.md): completed-frame ownership/geometry
  observations and shared screenshot-request trace. This includes BossRush
  requests, but is not a camera sample at asynchronous capturedUtc.

## Offline Evidence

All paths below are under `multiplayer_mod/build/`; NativeUnityExecution=false.

| Evidence | Result |
| --- | --- |
| `gull-outro-20261006-232548-933/result.json` | 207 checks, 22 mutants, 8 wiring assertions |
| `gull-outro-native-il-20261006-232549-069/result.json` | 19 native IL checks |
| `probe-room-camera-20261006-230725-089` | 45 checks, 17 mutants |
| `meduzi-egress-20261006-232050-905` | 18 checks, 6 mutants |
| `bossrush-floors-20261006-232132-355` | 207 checks, 16 mutants |
| `fullrun-coverage-test-20261006-232132-457` | 51 checks, 5 mutants |
| `next-round/s3-02-managed-20261006-230724` | 62 checks, adapter DTO only |
| `enemy-explosion-20261006-230808-364` | 27 checks; B5 remains visual-only |
| `next-round/r2-contracts-20261006-231631-919` | legacy 11/current 11, fingerprint 0B3FDB32BBA994EF |
| `bossrush-probe-20261006-232848-305` | 153 checks, 29 mutants against compiled current fixture |
| `real-play-20261006-232827-674` | COMPILE_ONLY, zero launches, five formal files unchanged, empty save audit differences |

Compiled fixture SHA256:
`9675F8D23EAC55AAA5326A556561E4719B27A2E858A8DA4192500F3FBB460124`.
The compile-only save audit is not isolation proof. Goal ledger validation:
124 checks, 83 tasks, 16 closed.

`tests/test_opcode_reachability.ps1 -SelfTest` passed 139 reachable opcodes,
138 audited policy rows and specific negative mutations. The stale generic
navigation test still fails its ending-only source anchor because BossRush
native victory was added previously; it is not reported as PASS or relaxed.

## Native Result

Freeze: `build/bossrush-batch-20261007-004012-240` (1279 sources, two saves).
Run: `build/real-play-20261007-004023-376`, Direct, two peers, seed 892748981.
Runtime fixture SHA256:
`63F47B0543540369D0E7105CA10A18BF1B1EA228CC2D9427608FCE3C77DA7344`.
Six boss clears and the first five native exits passed on both peers. Meduzi
exit failed on B; the five-floor route did not finish.

- B `realplay.log:17718-17719`: unsealed, connected, one combat actor;
  `blocker=combat-enemies-remain`. Entity 9, GUID
  `fe51c83b41ce4a46b42f54ab5f31e6d0`, active, 19500 HP, companion=False.
  A `realplay.log:19181` identifies the same entity as native `Pig(Clone)`,
  companion=True. This is companion/enemy replication contamination, not
  evidence of a native door or graph failure. The strict gate is unchanged.
- Gull same-time pairs 071, 075 and 084 show missing client crows and retained
  corpse. Neither peer logged a `GULL OUTRO source`; host corpse binding stayed
  at zero. Offline tests seeded the bound-corpse map, bypassing native binding.
  Native AIActor.ForceDeath registers corpses even without DebrisObject, whereas
  current binding requires DebrisObject.IsCorpse. Exact spawn provenance and
  timing still need verification; do not broaden proximity matching.
- Other inspected pairs retain King throne, Beholster weapon-arm and Meduzi
  corpse differences. Sparse combat pairs do not establish full visual parity.
  R80 sampled Gull combat framing agrees; the R79 camera divergence's cause
  remains unresolved.

All four owned processes were disposed, with no finalization failures; five
formal files stayed unchanged. Save audit: changed=0, missing=4, added=4,
metadataChanged=3, all Analytics paths. Preserve `FORMAL_SAVE_MISSING`,
`SAVE_FILE_SET_CHANGED`, `FORMAL_SAVE_METADATA_CHANGED`; not isolation PASS.
Coverage remains incomplete, 83 requirements with no new closure.

Inspected evidence retained: 12 PNGs (six paired defects). One-shot
`build/cleanup-r80-captures.ps1` deleted 2273 ordinary/duplicate PNGs, 909.34 MiB;
`screenshot-cleanup.json` records hashes. Capture metadata, enemy/bullet samples
and logs remain. Do not rerun cleanup or revise this frozen run.

## Next Gate

Next: fix and negatively test exact corpse provenance and companion admission,
then compile complete fixture, freeze current source/product/tests/save/config,
then existing unified BossRush entry, five floors/two peers, Direct, seed
892748981, explicit full-unlock save copies, PrimaryDisplay, room camera,
glcore/single, window captures, 1800 seconds, authorized payment exception.
Payment, default D3D11, ordinary gameplay and broader visual/performance/network
requirements are not accepted by this diagnostic.

Inspect dense paired captures, then retain a small inspected evidence set.
Read process/formal/save/performance/coverage audits even on failure. SAFE-01
stays stopped and unproven; preserve actual save differences.
