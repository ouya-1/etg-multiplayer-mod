# R87 / R86 final capture review (compact, corrected)

Date: 2026-10-07
Author: OMP worker `task_d6a7d721e5e3` (dispatch `ctx_aa2e21b58f73`); refines the earlier review by `task_d5055722c330`.
Scope: R86 run `build/real-play-20261007-161135-942` ONLY (completed run, `result.json` status FAIL).
Status: **compact evidence review + ordinary-image retention PROPOSAL**. Does NOT accept the R87 feedback fixes, does NOT change any product/test/GOAL/audit/build/game file, and performs **NO deletion**. Deletion of the listed ordinary PNGs requires the coordinator's explicit approval of the exact manifest in `reconcile/r87-r86-compact-retention.json`.

Companion machine-readable artifact: `build/real-play-20261007-161135-942/reconcile/r87-r86-compact-retention.json`.

## 0. What changed in this refinement

- The earlier keep set (1,146 PNGs = whole boss-room series) was **too large to be an "issue evidence" set**. This version selects a **concise** set: **50 PNGs total** — 32 problem-evidence frames (a tight near-time A/B pair plus a short temporal sequence per issue) and all 21 receipt-missing failure-evidence PNGs (3 of which overlap the 32).
- The seven boss feedback issues PLUS the **Beholster death-explosion gap** are covered.
- **All 21 receipt-missing PNGs are preserved** verbatim. All raw logs / JSON / frozen inputs are unchanged.
- **No stage is upgraded:** body *presence*, HUD frames, and name cards are NOT treated as animation proof. Unverified feedback remains open.

## 1. Method

- The reviewer **actually viewed** every retained image (OMP multimodal PNG read). The coordinator is forbidden from image viewing.
- Each retained image is bound to its on-disk **sha256 + byte size**; A/B alignment is by the **original receipt `capturedUtc`** within the same world/room/entity. Filename/frame-number is never alignment.
- Where a receipt is absent, `capturedUtc = null` with the failure label; **no capturedUtc is invented**.

## 2. Receipt integrity — the 21 receipt-missing PNGs (failure evidence, preserved)

Receipts are named `captures/NNNNNN.json`; the PNG is `NNNNNN-<name>.png`. A: 1352 PNG / 1342 receipts → 10 missing; B: 1328 / 1317 → 11 missing; **21 total** (matches `r87-r86-independent-audit-v2.json`). All 21 sha256 match the archived manifest. They are **failure evidence** and are kept; no receipt is fabricated. (A 1182/1197/1209 are additionally used as the statue problem evidence.)

## 3. Compact retained evidence (32 frames + 21 failures)

Each entry below exists in `reconcile/r87-r86-compact-retention.json` with role, absolute path, sha256, original receipt capturedUtc (or null + label) and reason.

### 3.1 Bashellisk full death — SUPPORTED_CLIENT_DIFF
Room `BashelliskRoom01` (w2r2). A 000462 (f065, 08:20:00.2190527Z) / A **000464 (f067, 08:20:01.1333421Z)** / A 000466 (f069); B 000460 (f067, 08:20:00.2225593Z) / B **000462 (f069, 08:20:01.1416967Z)** / B 000463 (f070).
Viewed: host shows a large orange/red radial **death-explosion** at the death moment; client (same room, Δ8.35 ms) shows the body gone with **NO explosion**. Host log: `Bashellisk non-sprite renderer is not represented` → product-observer gap.

### 3.2 TankTreader arena columns — UNVERIFIED
Room `TankTreaderRoom` (w3r2). A 000800 (f055, 08:25:05.1564604Z) + A 000822 (f073, post-death); B 000793 (f055, 08:25:04.1651689Z, Δ991.3 ms) + B 000814 (f073).
Viewed: all 8 column/TV structures present on BOTH sides mid-fight and after the boss dies. No frame shows host-only destruction with client survivors. **UNVERIFIED** (not disproven).

### 3.3 MineFlayer red floor countdown discs — SUPPORTED_CLIENT_DIFF
Room `MineFlayerRoom01` (w3r4). A `000865-explosion-…-1.png` (08:25:50.4815056Z) vs B `000858-explosion-…-1.png` (08:25:50.4654571Z), Δ16.05 ms.
Viewed: host shows **six large RED pie-wedge countdown discs** on the floor; client (same room, ~16 ms) shows the same floor with the red discs **ABSENT**.

### 3.4 Door Lord body animation + laser — UNVERIFIED
Room `BossDoorMimicRoom01` / DoorLord (w3r6). A `000958-room-view-f3-71-149.png` (08:26:54.3217174Z) vs B `000947-room-view-f3-71-149.png` (08:26:53.2947144Z), Δ973.5 ms.
Viewed: door-head body present and firing radial patterns on BOTH; both progress through the same phases; no sampled frame shows the client body stuck. Pair is ~1 s apart with differing in-image clocks, so beam-intensity comparison is not tightly aligned. **UNVERIFIED**.

### 3.5 High Priest INTRO animation — present/matching; animation NOT provable from stills
Room `HighPriestRoom01` (w4r2). A 001089 (f001, 08:29:00.5088255Z), A 001095 (f005 descend), A 001102 (f012 name card); B 001075 (f001, 08:29:00.5093248Z, Δ0.50 ms), B 001084 (f008 descend), B 001088 (f012 name card).
Viewed: both sides show the descending red-robed intro body + white amulet orb, then the identical `高级祭司` name card. **No differently-animated or missing client body observed.** Because *presence is not animation proof*, this is recorded as **examined-but-not-internally-verified**. The **combat-darkness** issue is SEPARATE and remains open.

### 3.6 Statue COMBAT RED eyes — SUPPORTED_CLIENT_DIFF (host sample has NO receipt)
Room `BossStatuesRoom01` (w4r4). A 001182 (eye-first, **no receipt**), A 001197 / A 001209 (attack events 1 & 4, **no receipt**); B 001169 (eye-first, 08:30:18.5565555Z).
Viewed: host bottom-right DesertEagle statue has two **bright glowing RED eyes**; client shows **dark sockets** with only ambient red tint. Host attack-event frames show the massive RED radial attack; the attack VFX is shared (paired client frames also render it) but the specific red-eye glow is not visible client-side at the eye-first sample. **SUPPORTED_CLIENT_DIFF**; host side lacks a receipt.

### 3.7 Dragun INTRO effects / eyes — UNVERIFIED
Room `DraGunRoom01` (w5r1). A 001269 (`fullrun-presentation--1-0-intro`, 08:31:36.9215297Z), A 001288 (f020 name card), A 001322 (`…-charred`, 08:32:24.3659980Z); B 001245 (`…-intro`, 08:31:37.0327779Z, Δ111 ms), B 001263 (f020 name card), B 001299 (`…-charred`, 08:32:24.4576546Z, Δ91.66 ms).
Viewed: intro corridor essentially identical; the fight-name card `高大的枪龙` and the huge GOLDEN eye are present and matching on BOTH; the charred-pair differences are **HUD-side only** (host `重新装填` reload overlay + heart state). No per-side eye/asset defect established. **UNVERIFIED**.

### 3.8 Beholster death-explosion gap — SUPPORTED_CLIENT_DIFF
Room `BeholsterRoom_AG&D_04` (w2r0). A `000338-explosion-7b0b1b6d-…-1.png` (08:18:25.7373823Z) vs B `000337-explosion-7b0b1b6d-…-1.png` (same capturedUtc, Δ0).
Viewed: host shows the boss with a large RED radial death-explosion (dead); client shows the boss **still alive** firing a purple beam, **NO explosion**. Per-tentacle gun sprites present host-side only in metadata (cause unverified).

## 4. Retention / deletion PROPOSAL (no deletion performed)

Total PNGs: **2680** (all under `A/captures` + `B/captures`; 0 top-level).

- **KEEP — 50 PNGs (15.5 MiB):** the 32 frames in §3.1–§3.8 + all 21 receipt-missing failure PNGs (already overlapping 3). Each listed with role, absolute path, sha256, capturedUtc-or-null+label, reason.
- **DELETE-PROPOSED — 2630 ordinary PNGs (935.5 MiB):** every other ordinary capture (the remaining whole-room-series frames, other boss rooms, `combat-*`, `room-view-*`, `pedestal-*`, `combat-obstacle-*`, `floor*`, cross-side `*-public`, etc.). Each listed by resolved absolute path + sha256 + bytes.
- **NEVER proposed for deletion:** all receipts `*.json`, `capture-requests/`, logs, `enemy-visuals/`, `*.ok`, `result.json`, `source-hashes.json`, `save*`, `reconcile/`, `route-stages.tsv`, `bossrush-bosses.tsv`, `user-visual-feedback.md`, and the frozen inputs.

**No deletion will be performed until the coordinator explicitly approves this exact manifest.**

## 5. Residual limits

- Stills cannot prove an animation progressed or that an entity was the same instance; presence/HUD/namecard is not animation proof.
- Tightest A/B pairs at boss events are ~0–16 ms; other room-view pairs are ~1 s apart with differing in-image clocks.
- The 21 receipt-missing PNGs have no capturedUtc; their old manifest times are unverified and must not be cited as receipts.
- No frozen R86 mod source under version control (no `.git`).
