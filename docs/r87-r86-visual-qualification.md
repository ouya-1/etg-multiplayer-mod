# R87 / R86 Visual Evidence Qualification (round 3 — conservative, corrected)

Status: **reconciliation of already-captured R86 imagery. Not acceptance. No product, test, or game-binary change.**
Date: 2026-10-07
Owner: dispatched R86-visual-reconciliation worker (task_74ae39737adb / dispatch ctx_22f3db87aafb;
supersedes task_7cb1bcb969b7 round 2, which superseded task_3695bd7567fb round 1).
Scope: qualify the **seven** open R86 user-feedback items against the raw pixels that actually exist.
Pairing is by **`capturedUtc` proximity** within the same world/room/enemy and interpreted as a
**temporal series** — never by shared capture *name*. **No `NO_DEFECT` conclusion is asserted unless a
temporally-ordered A/B series actually demonstrates behaviour.**

This document **does not overwrite** any frozen R86 output. It adds/updates, under
`build/real-play-20261007-161135-942/`:

- `reconcile/r87-r86-capture-manifest.json` — stable manifest keyed on `capturedUtc` identity (round 1; unchanged integrity result).
- `reconcile/r87-r86-proximity-manifest.json` — A↔B pairing by nearest `capturedUtc` (≤250 ms).
- `reconcile/r87-r86-retain-set.json` — the conservative retained problem/observation set.
- `reconcile/r87-r86-round3-evidence.json` — **new**: frozen-R86 source identity + HighPriest/DoorLord/Dragun temporal-series evidence.
- `reconcile/r87-r86-toplevel-duplicates.json` + `reconcile/r87-r86-toplevel-delete-report.json` — duplicate cleanup evidence (round 2; **no new deletions in round 3**).

## Round-2 → Round-3 corrections (explicitly retracted)

1. **The round-2 claim that "frozen R86 source already admitted the HighPriest head" is RETRACTED.** It
   quoted lines 148–153/193–195 of `src/EtgMultiplayerBossChildren.cs`, which are **post-run edits** — that
   file's mtime is `2026-10-07T17:48:26`, i.e. **after** the R86 run (08:13–08:33Z). The **actual frozen
   R86 source** (see §0) contains **no** `priest`/`HighPriestIntroDoer`/`etgm-high-priest`/`amulet`
   handling at all. The head admission was added **after** R86 — the current goal's statement stands.
2. **The round-2 "HighPriest NO_DEFECT_CORRECTED" conclusion is REMOVED.** It rested on head/body
   *presence* (metadata rows + contact sheets), not on a demonstrated *temporal* body animation. §3.7 now
   reports a proper temporally-ordered A/B series (reported here) and does **not** assert a defect-free
   verdict.
3. Retained from round 2: statue RED eyes (§3.1), Beholster (§3.2), MineFlayer (§3.3), Bashellisk
   product-observer gap (§3.4). Round-1's overbroad negatives remain retracted.

---

## 0. Frozen R86 source identity (required by dispatch; exact path + hash)

The authoritative R86 source is **not** the editable `src/` tree. It is the source that produced the DLL
the run actually deployed.

- **R86-frozen source:** `multiplayer_mod/build/bossrush-batch-20261007-160705-389/src/EtgMultiplayerBossChildren.cs`
  - sha256 `C2062F7E28533206FA80D7B61009B5B3F705C05F826547C90F349909CFF82D18`, length 30020, 543 lines.
  - Byte-identical (same sha) to the latest pre-run snapshot `bossrush-batch-20261007-021520-395/src/…`
    (02:15) — the source was unchanged from 02:15 through the 16:07 batch.
  - **Contains NO HighPriest head handling** (`priest` = false, `HighPriestIntroDoer` = false,
    `etgm-high-priest` = false, `amulet` = false).
- **R86 deployed DLL:** `multiplayer_mod/build/bossrush-batch-20261007-160705-389/build/EtgMultiplayerMod.dll`
  sha256 `61798F8855A4359414E283CC26973DB5B361A72311E1690C143FC6A8DB5A39A5` (mtime `2026-10-07T15:46:07`).
  The same hash is pinned in the run's `source-hashes.json` and matches the DLLs placed at
  `A/BepInEx/plugins/EtgMultiplayerMod.dll` and `B/BepInEx/plugins/EtgMultiplayerMod.dll`. So the R86 run
  **did** execute this frozen source.
- **Post-run edits (NOT R86):** `boss-statue-identity-20261007-171535-294/…` (17:15, sha `5C9A2B5E…`, head
  code present) and the current `src/EtgMultiplayerBossChildren.cs` (17:48, sha `36D17752…`, 31396 B, head
  code present at lines 65/149–153/194–196). These are **after** the run and cannot be cited as R86.

**Consequence:** any statement of the form "R86 already handled the HighPriest head" is **false**; it is
**RETRACTED**. Whether the *client* should have shown the head during R86's intro cannot be settled from
this run's pixels alone, so it is left **UNVERIFIED**, not disproven.

---

## 1. Run boundary (unchanged, restated for context)

- Run dir: `build/real-play-20261007-161135-942`
- `result.json`: status **FAIL**; failure `PROBE_FAILED` — B "Combat bot downed; survival not passed"
  (`InvalidOperationException: Combat bot downed` at `RealPlayProbe.CombatTick` / `WalkCombatRoom` / `Start`).
- roles A (host) and B (client); `fullRun=BossRush`; seed 892748981; client window 960x540 @ dpi144.
- installedHash `83F034C141E4577B52A075656AFC01F93EA2C7440F3868F4181434F4E935EEF4`.
- The FAIL is a **survival/progression** failure, not a visual assertion. Therefore **no R86 image can be
  read as a passing visual acceptance**; images can only confirm/deny specific local feedback claims.
- Timeline: A first `2026-10-07T08:13:05Z`, last `08:32:54Z`; B first `08:13:24Z`, last `08:32:53Z`.

---

## 2. Stable capture manifest and the pairing rule

File: `reconcile/r87-r86-capture-manifest.json` (generator `build/r87-r86-reconcile-tmp/manifest2.py`).

- Each entry keyed by **`captureKey = "<role>:<capturedUtc>"`**, `capturedUtc` from `captures/NNNNNN.json`
  (the receipt time written by `ProbeDesktopCapture`). `requestedUtc` is a secondary field only.

Integrity result (both roles): A 1352 / B 1328 entries; `missingImage` 0, `hashMismatch` 0,
`requestInconsistent` 0. Every receipt is internally consistent and every PNG matches its own receipt sha.

**Pairing rule.** Round 1 paired by *shared capture name*, which is unreliable in this run: the w2r2
Bashellisk receipts show a **systematic ~2-frame offset** between A and B frame *names* (host `w2-r2-060`
= 08:19:56.218 vs client `w2-r2-060` = 08:19:54.207; host `w2-r2-062` = 08:19:57.535 ≈ client `w2-r2-064`
= 08:19:57.554, Δ19 ms). Rounds 2–3 therefore pair A↔B by **nearest `capturedUtc`** (one-to-one, ≤250 ms)
within the **same room/enemy**, and read a **temporal series** around each event rather than a single
same-name frame.

- `reconcile/r87-r86-proximity-manifest.json`: A with receipt 1342 / B 1317; **tight pairs (≤250 ms) 1221**.
  Captures with a PNG but **no receipt** (so no `capturedUtc` → not pairable): A 10, B 11.

---

## 3. The seven user issues, qualified

Host = A = left; client = B = right. All pairs below were **viewed as images**. Full paths/hashes/UTC/entity
IDs live in `reconcile/r87-r86-retain-set.json` and `reconcile/r87-r86-round3-evidence.json`.

| # | User issue (from `user-visual-feedback.md`) | Verdict |
|---|--------------------------------------------|---------|
| 1 | Dragun host/client **introduction effects** differ | **PARTLY SUPPORTED / partly UNVERIFIED** (§3.6) |
| 2 | Dragun host/client **eye effects** differ (tracked separately) | **UNVERIFIED** (§3.6) |
| 3 | TankTreader boss destroys arena **columns** on host, client columns intact | **UNVERIFIED** (§3.5) |
| 4 | MineFlayer ground revolver **red countdown** effects host-only | **SUPPORTED** (§3.3) |
| 5 | Door Lord client boss **body animation stuck** in initial state | **UNVERIFIED** (§3.7) |
| 6 | High Priest **darkness** (earlier open feedback) | **UNVERIFIED** (§3.8) |
| 7 | Bashellisk **death** (earlier open feedback; sampler log) | **SUPPORTED (product-observer gap)** (§3.4) |

Additional retained (extend the earlier set; do not replace the full GOAL scope): statue combat red eyes
(§3.1), Beholster death-explosion/tentacle guns (§3.2), and the Door Lord **laser/beam** observation (§3.7).

### 3.1 Statue combat RED eyes — **SUPPORTED (corroborates the user)**

- Pair: host `A/captures/001182-statue-eye-first-visible.png`
  (sha `03496646184f810c83eb94b6d7da584941ce4c059e324a530d7a1375fd5a801a`; **no receipt**) vs client
  `B/captures/001169-statue-eye-first-visible.png`
  (sha `74dc1c2601016e5ebd8864eb0405318370a821464c931f5b5379e60b40b57ad5`; `capturedUtc`
  `2026-10-07T08:30:18.5565555Z`), room `BossStatuesRoom01` (w4r4), 4 statues AK47/Shotgun/Uzi/DesertEagle.
- Pixels: zooming the bottom-right (DesertEagle) statue, the **host shows two bright glowing RED eyes**;
  the **client shows dark eye sockets** with only ambient red body tint. Red-dominant px in the crop:
  host 2558 vs client 1652.
- Combat context / temporal series: host `statue-attack-event-1..8` (A seqs 1197, 1202, 1205, 1209, 1212,
  1215, 1219, 1220; **no receipts**) all show a massive **RED radial attack** (red dot rings + red X beams
  + red core). Pairing those to the nearest client frames (`bossrush-frame-w4-r4-026/027` at
  08:30:34.244/35.196, `-031/-032`, …) shows the client **also renders the same RED radial attack** at the
  matching wall-clock. So the attack VFX **is** transmitted; the specific **red eye glow** on the charging
  statue was not visible client-side at the eye-first-visible sample.
- Product code: `src/EtgMultiplayerStatueEye.cs` reads the native sprite colour (`Color32 color =
  sprite.color`, lines 128–134) and transmits R,G,B,A; `DrawStatueEye` writes it back
  (`sprite.color = new Color32(...)`, line 220). Logs: host `STATUE EYE emit enemy=5/2/3 seq=1.. sprites=2`;
  client `STATUE EYE rx enemy=5 seq=1 sprites=2 accepted=True` + `STATUE EYE draw enemy=5 seq=1 sprites=2`.
- Limits: the combat-eye series is anchored on one eye-first frame plus the paired client attack frames;
  a client render-phase/timing offset cannot be excluded. Recorded as **SUPPORTED_CLIENT_DIFF**.

### 3.2 Beholster death-explosion / tentacle guns — **SUPPORTED**

- Pair: host `A/captures/000338-explosion-7b0b1b6d-9ce7-405b-86b7-5ce648025dd6-1.png`
  (sha `c733d8a3096368367649a72571396b886af81e3c58048506c5d629b53c3c38d9`) vs client
  `B/captures/000337-explosion-7b0b1b6d-9ce7-405b-86b7-5ce648025dd6-1.png`
  (sha `d9b0ea0bd92011e9273dc1dee38c9a27e9723d133f6575a0437273d83b753f7d`); **both `capturedUtc`
  `2026-10-07T08:18:25.7373823Z` (Δ 0 ms)**, room `BeholsterRoom_AG&D_04` (w2r0).
- Pixels: host shows the Beholster body with a large **RED radial death-explosion**; client shows the boss
  **still alive firing a purple beam and NO red explosion**.
- Metadata (`enemy-visuals/…json`): host `totalSprites=30` incl. `Beholster(Clone)` actor + 6 tentacle guns
  (`Uzi`, `dl45`, `Beholster_Gun`, `Box_Rocket`, `M1911`, `Baretta`) + eye/pupil/beam; client
  `totalSprites=11` = `EtgmEnemy_0` + 6 tentacles + eye/pupil/beam + shadow → the client side is **missing
  the per-tentacle GUN sprites and the BraveOutline sprites**.
- Limits: cause of the missing explosion (render-miss vs boss state/phase lag) is **UNVERIFIED**; single
  sample; the two roles legitimately use different enemy id spaces. Recorded as **SUPPORTED_CLIENT_DIFF**.

### 3.3 MineFlayer red floor countdown discs — **SUPPORTED** (user issue #4)

- Pair: host `A/captures/000865-explosion-566ecca5-f3b0-4945-ac6c-e1f26dedbf4f-1.png`
  (sha `b977aac2ad034755cd0f70ec15d6dcb7150ef96cd4f1c97021fc66e127237d89`, `08:25:50.4815`) vs client
  `B/captures/000858-explosion-566ecca5-f3b0-4945-ac6c-e1f26dedbf4f-1.png`
  (sha `73345c8fdb82aed5d0bf1c83e660ce6da36748a69dc366ffa406e0634935b474`, `08:25:50.4654`), **Δ 16 ms**,
  room `MineFlayerRoom01` (w3r4).
- Pixels: host renders **6 large RED pie-wedge claymore/countdown discs** on the floor; the client shows
  **NO red discs** (only small white projectile dots and tiny white ring indicators).
- Metadata: both sides report `totalSprites=39` incl. `MineFlayer_Claymore(Clone)` / `EtgmEnemy_N` with
  `vfx ring` children → the sprites are nominally present client-side, yet the red disc VFX is visually
  absent. This sprite-presence-vs-pixel-absence discrepancy is recorded. (Warning/countdown identity vs
  cylinder/detonation: the absent element is the red **countdown/warning** disc overlay, not the cylinder
  body sprite.)
- Limits: single sample; root cause (colour/alpha tint not applied, draw-order, or culling) **UNVERIFIED**.

### 3.4 Bashellisk (枪蟒) death-explosion — **SUPPORTED (product-observer gap)** (user issue #7)

- Temporal series (paired by `capturedUtc`, room `BashelliskRoom01` w2r2):
  - body present on BOTH: host `A/captures/000462-bossrush-frame-w2-r2-065.png`
    (sha `e685a8346060a3e1f37854d8a9c36f8e96dda1654eecb2445742aa91c4ebebdd`, `08:20:00.219`) vs client
    `B/captures/000460-bossrush-frame-w2-r2-067.png`
    (sha `71d321619df5edf7a4cdf254cb8cd74ed0725772737ea9e1aea1dee6de550bef`, `08:20:00.222`), Δ 3.5 ms.
  - **death moment: host `A/captures/000464-bossrush-frame-w2-r2-067.png`
    (sha `b7eb5c2e56ce45adbd0ec75314866f128720c9f17215da2b415a96279d4d6044`, `08:20:01.1333421`) vs client
    `B/captures/000462-bossrush-frame-w2-r2-069.png`
    (sha `662f38049e2a75120b950c572189eb713480ccb4583fcfb820ccdaf92e77f7cc`, `08:20:01.1416967`), Δ 8.4 ms.**
    The host shows a large **orange/red radial death-explosion + golden snake body chunk**; the client shows
    the **same room with NO explosion** (body gone).
  - post: host `…w2-r2-069` vs client `…w2-r2-071` — both comparable (body gone).
- Log (host `BepInEx/LogOutput.log` 3341/3346): `Bashellisk death observation failed:
  System.InvalidOperationException: Bashellisk non-sprite renderer is not represented`; plus
  `enemy target dropped: Bashellisk(Clone)`, `Bashellisk Body Pickup(Clone)`. The exact unsupported native
  renderer is **not yet identified** in this run.
- The sampler is a **PRODUCT observer**: `src/EtgMultiplayerBashelliskDeathSampler.cs` references the head
  VFX prefab `VFX_Ring_Explosion_001`; `BashelliskDeathCapture.cs:73-85` gathers `BashelliskHeadController`
  `head.Body` segments + `HeadVfx` + `segmentPrefabs`; `BashelliskDeathTransport.cs:103` requires
  `BashelliskHeadController` + `ParentRoom`; `BashelliskDeathWire.cs` HeaderSize=20 RecordSize=52
  PerPacket=21 MaxParts=255. It failed to represent the non-sprite renderer → **product-observer gap, not
  "mere tooling"**. The death explosion was never captured as an `explosion-*` named capture, consistent
  with this failure.
- Limits: single death moment; recorded as **SUPPORTED_CLIENT_DIFF**.

### 3.5 TankTreader arena columns — **UNVERIFIED** (user issue #3)

- Pair series (room `TankTreaderRoom` w3r2): host `A/captures/000800-bossrush-frame-w3-r2-055.png` vs
  client `B/captures/000793-bossrush-frame-w3-r2-055.png` (Δ **991 ms**); plus the standing-column frames
  `…w3-r2-001/030/074` reviewed in round 1.
- Pixels: the **4 column/TV structures are present on BOTH** across the sampled series; the only obvious
  difference is the f055 magenta debris burst (host larger). No sampled frame shows client columns
  *surviving* while host columns are *destroyed*.
- Limits: per the user note, **pixels alone cannot prove a surviving collision**; the column
  identity/location/destruction-state must be correlated against actor metadata, which this run's frame
  captures do not carry. Recorded as **UNVERIFIED** — the user observation is **not disproven**.

### 3.6 Dragun introduction effects + eyes — **PARTLY SUPPORTED / UNVERIFIED** (user issues #1, #2)

Room `DraGunRoom01` (w5r1). Temporal series `captures/*-bossrush-frame-w5-r1-001..081/082` plus the named
intro/charred captures. The two issues are treated **separately** here, as the user requested.

**Introduction effects (#1):**
- Named: host `A/captures/001269-fullrun-presentation--1-0-intro.png` (`08:31:36.921`) vs client
  `B/captures/001245-fullrun-presentation--1-0-intro.png` (`08:31:37.032`, Δ 111 ms) — the corridor
  entrance, no boss yet, effectively identical on both.
- The **fight-name card `高大的枪龙`** (host w5-r1-020 `08:31:54` vs client w5-r1-020 `08:31:53`) is
  **identical on both sides**.
- Charred frame: host `A/captures/001322-fullrun-presentation--1-0-charred.png` (`08:32:24.365`) vs client
  `B/captures/001299-fullrun-presentation--1-0-charred.png` (`08:32:24.457`, Δ 92 ms) — host shows the
  white **`重新装填` (reload) overlay text** over the room; the client does **not**. Host also renders a
  **red hazard-banner row lit at f001**, which the client leaves dark.
- Verdict: **PARTLY SUPPORTED** — the *host-vs-client overlay/hazard differences are real*, but the
  authored **intro cinematic card is present and equal** on both; the intro is **not** a client omission.

**Eye effects (#2), seeded by #1 but tracked separately:**
- Phase-matched head/eye crops: **f016** host `08:31:50` vs client `08:31:49` — both show the Dragun boss
  head with the two round eye rings; red-dominant px in the head crop **host 8520 vs client 8958**
  (comparable). **f041** host `08:32:14` vs client `08:32:12` — red **4112 vs 4752** (comparable).
- Phase offset is real: **f023** host red 112 vs client red 11419 (host dark, client lit) and **f024** host
  red 3041 vs client red 0 (host lit, client dark) — the same wall-clock moment shows the boss appearing
  on one side and not the other, i.e. a ~1-frame **render phase offset**, not a per-side eye-colour defect.
- Verdict: **UNVERIFIED** as a colour/asset *eye* defect. The observable is a **phase/render-timing +
  overlay** difference. The user's eye report is **not disproven** by these samples (they may simply miss
  the authored eye effect); recorded as a real **render-timing/overlay** observation with the eye-colour
  defect left open.

### 3.7 Door Lord body animation + laser — **UNVERIFIED** (user issue #5 + earlier laser feedback)

Room `BossDoorMimicRoom01` (w3r6, DoorLord). Temporal series `captures/*-bossrush-frame-w3-r6-001..072`,
sampled A/B pairs including `w3-r6-019..040` (centre-boss zoom) and the round-1 `room-view-f3-71-149`.
The two concerns are tracked **separately**: (a) client **body animation stuck in initial state**; (b)
earlier **missing/weak laser-beam** effects.

- Body animation (a): across the sampled series the **golden door-head body is present on BOTH** and the
  boss fires radial bullet patterns on both; the intro **name card appears on both** (with the ~2-frame
  phase offset), and both progress through the same phases into the fight. **No sampled frame shows the
  client door-head stuck in the initial state.** Verdict: **UNVERIFIED** — the body-animation-stuck claim
  is **not corroborated but also not disproven** by these frame samples (frame captures carry no anim/frame
  metadata to confirm a frozen animation state).
- Laser (b): the host shows **sustained magenta/green light beams** while the client beams are
  **sparser/fainter** (round-1 `room-view-f3-71-149`, Δ 1027 ms; in-image overlay clocks differ ~5 s, so
  name-pairing is unreliable). Verdict: **UNVERIFIED** — retained as an observed beam-intensity difference.

### 3.8 High Priest intro body animation / darkness — **UNVERIFIED** (user issue #6; round-2 NO_DEFECT removed)

Room `HighPriestRoom01` (w4r2). **Temporally-ordered A/B series** `captures/*-bossrush-frame-w4-r2-001..073`
(A f001 `08:29:00.5088255Z` vs B f001 `08:29:00.5093248Z`, ~0.5 ms; ~1 s per frame).

- Series read (host=A, client=B, same frame token): **f001** both show the intro body entering; **f002–f010**
  both show the **descending glowing red intro body** progressively; **f012** both show the identical
  **`高级祭司` (High Priest) intro name card**; **f016/f020** both transition to the boss fight in lockstep.
  The intro **body animation evolves in lockstep A↔B** across f001→f020.
- Metadata: client `enemy-visuals` includes `EtgmEnemy_1/head` `collection=Boss_High_Priest_Collection`
  `spriteId=18` in every HighPriest frame (285 matched rows); host rows `HighPriest(Clone)/head`, `…/amulet`,
  `…/HighPriestShadow(Clone)`, `…/BraveOutlineSprite`.
- Verdict: **UNVERIFIED** — the round-2 `NO_DEFECT` verdict is **REMOVED**. The series shows the client
  intro **does animate** (so a "body stuck" claim is not supported for this run), but this run cannot settle
  the **darkness** claim, and per §0 the R86 source did **not** carry the head admission, so a client
  head/body behaviour difference cannot be ruled out. The user's darkness report is **not disproven**.

---

## 4. Conservative retained set (preserve; do not delete)

Machine-readable: `reconcile/r87-r86-retain-set.json` (round-2 7 items) — **extended** by
`reconcile/r87-r86-round3-evidence.json` with HighPriest series, DoorLord series, Dragun intro/eyes, and the
frozen-R86 source identity. Summary:

| id | area | status | host (A) | client (B) | Δ ms |
|----|------|--------|----------|-----------|-----:|
| R87-01 | statue combat red eyes | SUPPORTED_CLIENT_DIFF | `A/captures/001182-statue-eye-first-visible.png` | `B/captures/001169-statue-eye-first-visible.png` | n/a |
| R87-02 | Beholster death-explosion/tentacle guns | SUPPORTED_CLIENT_DIFF | `A/captures/000338-explosion-7b0b1b6d-…-1.png` | `B/captures/000337-explosion-7b0b1b6d-…-1.png` | 0 |
| R87-03 | MineFlayer red floor discs | SUPPORTED_CLIENT_DIFF | `A/captures/000865-explosion-566ecca5-…-1.png` | `B/captures/000858-explosion-566ecca5-…-1.png` | 16 |
| R87-04 | Bashellisk death-explosion | SUPPORTED_CLIENT_DIFF | `A/captures/000464-bossrush-frame-w2-r2-067.png` | `B/captures/000462-bossrush-frame-w2-r2-069.png` | 8.4 |
| R87-05 | TankTreader arena columns | UNVERIFIED | `A/captures/000800-bossrush-frame-w3-r2-055.png` | `B/captures/000793-bossrush-frame-w3-r2-055.png` | 991 |
| R87-06 | HighPriest intro body/darkness | UNVERIFIED | `A/captures/001089-bossrush-frame-w4-r2-001.png` | `B/captures/001075-bossrush-frame-w4-r2-001.png` | 0.5 |
| R87-07 | Dragun intro effects + eyes | PARTLY_SUPPORTED / UNVERIFIED | `A/captures/001322-fullrun-presentation--1-0-charred.png` | `B/captures/001299-fullrun-presentation--1-0-charred.png` | 92 |
| R87-08 | Door Lord body animation + laser | UNVERIFIED | `A/captures/000958-room-view-f3-71-149.png` | `B/captures/000947-room-view-f3-71-149.png` | 1027 |

Keep **both A and B** of every row, plus all `captures/`, `enemy-visuals/`, logs, metadata, `result.json`,
`*.ok`, `user-visual-feedback.md`, `route-stages.tsv`, `bossrush-bosses.tsv`, `save*/`, and `reconcile/`.

---

## 5. Missing stages / what is NOT provable from this run

- We do not have **frame-exact** A/B pairs. The tightest pairs are ~0–16 ms at the boss events above; most
  name-matched frames are hundreds of ms to seconds apart, so most combat comparisons remain *qualitative*.
- No video, so time-evolving claims ("stuck in initial animation", beam ramps, eye-effect evolution) remain
  **UNVERIFIED**; frame captures carry no animator/frame metadata.
- There is **no frozen R86 source under version control** (no `.git`); the frozen identity is recovered from
  the batch snapshot/DLL hash (§0). `source-hashes.json` hashes the probe scripts + `EtgMultiplayerMod.dll`
  only — **not** the mod `src/`.
- Host-only named captures without a client counterpart (`statue-attack-event-1..8`) limit pairing; they are
  anchored to the nearest client frames by `capturedUtc`.
- `enemy-visuals/*.png.json` carries **metadata only** (no PNG in that dir); rasters live under `captures/`.
  Path leaf names differ by role (host native `Boss(Clone)`, client `EtgmEnemy_N`), so raw path-string diffs
  are **not** evidence of missing parts — compare by `(kind, collection)`.
- The Bashellisk death explosion was never taken as an `explosion-*` capture, so the retained Bashellisk
  pair is the raw `bossrush-frame-w2-r2-*` series, not a dedicated event image.
- The exact unsupported **native renderer** behind the Bashellisk sampler failure is **not yet identified**.

---

## 6. Duplicate PNG cleanup — **PERFORMED in round 2; NO NEW deletions in round 3**

Round-2 cleanup (coordinator-authorized narrow rule) deleted **only top-level** `A/*.png` / `B/*.png` whose
byte sha256 matched a retained `captures/*.png` in the same run (pwsh7 `Remove-Item -LiteralPath`; no
recursion, no mixed shell).

- Result: **A 1318 deleted / 485,637,462 bytes; B 1301 deleted / 490,005,667 bytes → 2619 files,
  975,643,129 bytes (930.4 MiB)**; unmatched top-level PNGs: 0.
- Post-check: `A/captures` PNG 1352, receipts 1342, top-level PNG 0; `B/captures` PNG 1328, receipts 1317,
  top-level PNG 0. Captures, receipts, metadata, logs, and the retained set are intact.
- **Round 3 performs no further deletion** (dispatch: "No further deletion until final retained proposal
  approved").
- Evidence: `reconcile/r87-r86-toplevel-duplicates.json`, `reconcile/r87-r86-toplevel-delete-report.json`.

---

## 7. Bottom line

- Prior R86 **PASS wording for these visuals is not supported**. The run is a FAIL; images qualify local
  feedback only.
- **Corroborated (SUPPORTED) client differences:** statue combat **RED eyes** (§3.1), Beholster
  **death-explosion + missing tentacle-gun sprites** (§3.2), MineFlayer **red floor countdown discs** (§3.3,
  user #4), Bashellisk **death-explosion** as a **product-observer gap** (§3.4, user #7).
- **Partly supported / real render differences, defect open:** Dragun intro overlay/hazard and eye
  phase-offset (§3.6, user #1/#2).
- **UNVERIFIED (retained, not disproven):** TankTreader arena columns (§3.5, user #3), Door Lord body
  animation + laser (§3.7, user #5), High Priest intro/darkness (§3.8, user #6).
- **Retracted this round:** the round-2 "R86 already admitted the HighPriest head" claim (§0) and the
  round-2 HighPriest `NO_DEFECT` verdict (§3.8). No unsupported `NO_DEFECT` remains.
- Cleanup: 2619 duplicate top-level PNGs (930.4 MiB) were removed in round 2; **no deletions in round 3**.
