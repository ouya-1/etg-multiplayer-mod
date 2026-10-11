# R80 Gull Outro Review (2026-10-06)

- Date: 2026-10-06. Reviewer: independent (coordinator-owned product untouched).
- Scope: the two NEW candidate product files
  - `multiplayer_mod/src/EtgMultiplayerGullOutroWire.cs` (131 lines)
  - `multiplayer_mod/src/EtgMultiplayerGullOutro.cs` (285 lines)
- Deliverables authored (this review OWNS these; product is coordinator-owned):
  - `multiplayer_mod/tests/GullOutroTests.cs` — real-source wire + lifecycle + adapter harness (engine stand-ins only).
  - `multiplayer_mod/tests/GullOutroNativeIlTests.cs` — Mono.Cecil native/product IL contract.
  - `multiplayer_mod/tests/test_gull_outro.ps1` — compile + run + 22 negative mutations + wiring checks.
  - `multiplayer_mod/tests/test_gull_outro_native_il.ps1` — IL harness runner.
- Shell: explicit `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile` (PowerShell 7+, `csc.exe` v4.0.30319, `-langversion:5`).
- All results are `nativeUnityExecution=false`: full production source is compiled against engine stand-ins / read via Cecil. This is **not** live Unity execution and does **not** accept the visual result.

## 1. Verdict

Offline candidate review passed. This establishes tested wire and adapter contracts,
not native visual equivalence. The earlier opcode audit mismatch has since been
corrected and is no longer an open gate failure.

| Check | Result |
|---|---|
| Baseline (`Gull outro: 207 checks, 0 failures.`) | PASS |
| Negative mutations rejected | 22 / 22 |
| Wiring (7 cross-file anchors) | 7 / 7 |
| Native IL contract | PASS (19 checks, 3 self-mutations) |
| Transport-policy row for opcode `0xB7` | present (coordinator added); see §4 residual |

## 2. Wire format (`EtgMultiplayerGullOutroWire.cs`)

- `Message = 0xB7`; `HeaderSize=16, RecordSize=48, PerPacket=23, MaxParts=102; SampleInterval=0.05f`.
- `Part{ Id, Flags, R,G,B,A; Sprite(ushort); Collection(u32); X,Y,Z,Angle,ScaleX,ScaleY,SpriteScaleX,SpriteScaleY,Height (9 floats) }`.
- `Encode(Frame revision)` returns `null` for `frame==null || Enemy==0 || Sequence==0 || Parts==null || Parts.Length>MaxParts`; rejects `null` parts and duplicate `Id`; chunks = `max(1,(n+22)/23)`; **every chunk is re-validated with `Valid()`** before it is returned.
- `Valid(byte[] )` rejects: null/short/oversize, bad magic, wrong opcode, `Parts>102`, `count>23`, wrong revision, `len != 16 + count*48`, `Sequence==0`, `Enemy==0`, wrong chunk-count (`!= max(1,(Parts+22)/23)`), `chunkIndex >= chunks`, and per-chunk count (`!= min(23, Parts - chunkIndex*23)`); per record rejects `Id>=102`, duplicate `Id` (incl. cross-chunk), `Flags & ~31`, `Collection==0`, and any non-finite float (`!IsNaN && !IsInfinity && Abs<=10000f`).
- `Assembler.Accept` enforces: valid packet; owner lock (`enemy`); monotonic `Sequence` via `BossChildrenWire.IsNewer` (uint wraparound-safe); consistent `Parts`/`chunks` across the frame; no replayed chunk slot; no cross-chunk duplicate `Id`; only emits a `Frame` once every chunk is present; updates `applied` so an older frame can never be re-applied.

Negative mutations prove each of the above is load-bearing (see §5).

## 3. Lifecycle / adapter (`EtgMultiplayerGullOutro.cs`)

**Host sampling:** rate-bounded (`gullOutroAt = now + SampleInterval`). A source is admitted only once the native driver's private `m_extantCrows` list exists (`GullCrowsField` reflection; `crows==null` → skip). Before streaming it **asserts the native crow count is exactly 100** and throws otherwise. It samples part `0` = native `outro.sprite`, part `1` = the `shadow` child sprite, parts `2..101` = the 100 crows; `visible = any(part.Flags & 1)`; feeds `BossPresentationLifetime.ObserveSource`; clears parts only after `Ended` so a final empty "gone" frame is still emitted once.

**Client replica:** `RegisterGullOutroReplica` refuses for hosts / null corpse / `id<=0` / already finished; resolves the `GatlingGullOutroDoer`; **disables it** (`outro.enabled=false`) and **clears the `BossKillCam.hackGatlingGullOutroDoer` hook** so the native `EndSequence` can never fire locally; builds body/shadow/crow `ChargeTemplate`s; on failure finishes + logs. `HandleGullOutro` caps pending assemblers at 8. `DrawGullOutro` validates the **whole frame first** (exact collection+definition, and rejects any crow resource that would create a collider via `ChargeCreatesCollider`), then applies; crow GOs are created **detached from the frozen corpse tree**, with no `tk2dSpriteAnimator`/native controller minted, `SortingOrder=3`, `usesOverrideMaterial` mirrored, scale divided by parent `lossyScale` (throws on zero parent scale), then re-enables `renderer.enabled` per `Flags & 1` (so body/shadow visibility follows the frame, matching the wire). Unreferenced birds are destroyed; sequence is stored so an identical frame does not rebuild geometry; the native cue `Play_ANM_Gull_Outro_01` fires once per replica when parts first arrive.

**Teardown:** `FinishGullOutro` destroys birds, hides body/shadow, and removes replica/source/pending, adding to `gullOutroFinished`; the client prune keeps a pending entry whose enemy still has a live replica; `ClearGullOutro` resets everything.

**Follow-up hardening (coordinator revisions, re-verified against the current candidate):**
- *Bounded registration without a first frame:* a replica whose corpse is live but that never receives a usable first frame is released once `now - registeredAt >= BossPresentationLifetime.MaximumSeconds` (45s) even with `lifetime == null` — no unbounded ghost replica.
- *Idle early-out:* `TickGullOutro` returns immediately when there are no replicas and no pending frames, so the per-frame path does no allocation/work on a session without a Gull outro.
- *Source-discovery guard:* a host corpse whose native `m_extantCrows` is still `null` (native `BossKillCam.EndSequence` has not fired yet) is skipped, not registered half-built; a populated source with a non-native count is refused and recorded as a failure.
- *One-shot native audio:* `Play_ANM_Gull_Outro_01` fires exactly once, on the first nonempty complete drawn frame (`replica.audioStarted`), and never replays on later frames.
- *Parent lossy-scale compensation:* `DrawGullOutro` divides the wire scale by the parent's `lossyScale` and throws `"Gull parent scale is zero"` for a degenerate parent, so crows stay independent of the frozen corpse tree.

These five behaviors each have a matching negative mutation (§5) and dedicated checks in `LifecycleBoundCases()`.

**Harness fidelity (one shared scale field):** the engine stand-in exposes exactly one inherited `scale` field on `tk2dBaseSprite`; `tk2dSprite` does **not** shadow it (an earlier stand-in declared a hiding `scale` property, which meant `SampleGullPart(tk2dBaseSprite)` on the host read a different value than `DrawGullOutro(tk2dSprite)` applied on the client — a false-positive risk). `ScaleRoundTripCases()` now drives a real host → wire → client round trip: the host body/shadow are set to half scale, the sampled `SpriteScaleX/Y` are asserted on the wire, and the client replica body/shadow must apply that same half scale; a flag-bit0-clear body/shadow frame must disable the renderers. The `drop-part-sprite-scale` mutation (writing `(1,1,1)` instead of the wire scale) is rejected, proving the round trip is load-bearing.

## 4. Native contract (decompiled, read-only)

- `GatlingGullOutroDoer : BraveBehaviour` carries `public GameObject CrowVFX` and `protected List<GatlingGullCrowController> m_extantCrows`; `TriggerSequence()` sets the sprite flags, allocates `m_extantCrows`, and spawns **exactly 100** `GatlingGullCrowController` via `SpawnManager.SpawnVFX(CrowVFX,…)`.
- `BossKillCam.EndSequence()` calls `hackGatlingGullOutroDoer.TriggerSequence()` then nulls it — the **only** native trigger.
- The product observer reads this state reflectively, asserts the 100 count, disables the driver, clears the hook, and **never calls `GatlingGullOutroDoer.TriggerSequence`** (the IL predicate is scoped to the `GatlingGullOutroDoer` receiver; unrelated intro methods in the same plugin legitimately call `TriggerSequence` on `GatlingGullIntroDoer`/`GenericIntroDoer`).

## 5. Negative mutations (all rejected)

`skip-zero-sequence, allow-nonfinite, flags-unmasked, decode-duplicate, chunk-count-ignored, truncation-accepted, stale-assembler, foreign-owner, cross-chunk-duplicate, unchanged-frame-rebuild, crow-count-guard, pending-bound, host-can-register, keep-native-collision, clone-native-animator, clone-native-controller, frozen-parent, unbounded-source-rate, stale-regress, unbounded-first-frame, audio-replay, drop-part-sprite-scale`.

Each mutation is written as an explicit `Before`/`After` on a single-occurrence anchor, the suite is recompiled, and the run must exit non-zero **and** print the exact `FAIL …` label. Several were retargeted during authoring because the obvious anchor was an *equivalent mutant* (masked by a sibling check): an over-capacity `frame.Parts.Length>MaxParts` and an encode-time duplicate-`Id` guard are both unobservable (they are re-caught by `Valid`), so they were removed and replaced by decode-side assertions that the mutated check is the sole rejecter (e.g. cross-chunk duplicate, mid-assembly stale sequence, pending-with-live-replica prune).

The native IL harness additionally self-mutates three instructions (native `100→99`, product guard `100→101`, driver-disable `ldc.i4.0→ldc.i4.1`) and asserts each predicate flips then restores.

## 6. Wiring (cross-file call sites verified)

| Anchor | File:line |
|---|---|
| `TickGullOutro();` | `EtgMultiplayerMod.cs:1527` |
| `else if (type == GullOutroWire.Message) { if (IsClient) HandleGullOutro(data); }` | `EtgMultiplayerMod.cs:5134` |
| `case GullOutroWire.Message: return GullOutroWire.Valid(data, ProtocolRevision);` | `EtgMultiplayerMod.cs:5330` |
| inclusive pre-fire/state list `… \|\| type == GullOutroWire.Message` | `EtgMultiplayerMod.cs:4674` |
| `RegisterGullOutroReplica(entityId, corpse);` | `EtgMultiplayerCorpses.cs:131` |
| `ClearGullOutro();` | `EtgMultiplayerCorpses.cs:151` |

## 7. Transport-policy follow-up

Opcode `0xB7` (`GullOutroWire.Message`) was initially **missing a row** in `EtgMultiplayerTransportPolicy.Table`; since `TryGet` returns `false` for unlisted opcodes and the send boundary (`EtgMultiplayerMod.cs:6079-6084`) rejects unknown opcodes as `SendResult.InvalidPacket`, the stream could not have reached the wire, and `tests/test_opcode_reachability.ps1` failed with `OPCODE_REACHABILITY_POLICY_FAIL policy-coverage … 0xb7`.

The coordinator has since added `Row(0xB7, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)` (`EtgMultiplayerTransportPolicy.cs:327`), which matches this stream's semantics (atomic, replaceable, revision-gated observed frames).

The pinned audit map initially failed with
`OPCODE_REACHABILITY_POLICY_FAIL policy-delta-list 0xb7 moved from Event to State without being added to the audit list`.
The coordinator added the specific `0xB7 = 'State'` expectation and ran
`tests/test_opcode_reachability.ps1 -SelfTest`: 139 declared values reachable,
zero unreachable, 138 audited policies and zero reasons. Negative gate mutations
were rejected. The Gull harness now requires the exact audited policy row instead
of merely warning when it is absent. No gameplay transaction policy was relaxed.

## 8. Evidence

| Artifact | Path |
|---|---|
| Wire/lifecycle/adapter run | `multiplayer_mod/build/gull-outro-20261006-230808-938/result.json` |
| Native IL run | `multiplayer_mod/build/gull-outro-native-il-20261006-230720-156/result.json` |
| Opcode gate | `multiplayer_mod/tests/test_opcode_reachability.ps1 -SelfTest`, coordinator follow-up PASS |

## 9. Honest limits (unverified)

- No live Unity/BepInEx execution: engine stand-ins approximate `tk2dSprite`/`tk2dSpriteAnimator`/`VFXPool`/`Time`; no real frame timing, sorting, VFX spawn, or network transport was exercised.
- The 100-crow count is asserted from decompiled IL; the native `HandleSequence` shadow-scale timing, crow launch, and `Play_ANM_Gull_Outro_01` audio sync are not reproduced by these tests.
- The "atomic observed" claim holds for the encoded frame and its validation; it does not prove in-game visual equivalence to the native outro.
