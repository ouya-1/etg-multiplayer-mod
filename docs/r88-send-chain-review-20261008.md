# R88 Send-Chain Review — Cannonbalrog Smoke (0xBD) + MineFlayer Trail (0xBC)

Date: 2026-10-08
Author: dispatched review worker (task_eace263b02e7 / ctx_4058c6c91a93)
Scope: READ-ONLY review of the integrated post-R87 visual send chain before a
single unified native run. No product or test file was modified.

This report is deliberately **not** a blanket PASS. It ranks concrete,
reproducible defects and separately states what is only suspected.

---

## 1. Method / evidence

- Read `AGENTS.md` (root) and `multiplayer_mod/AGENTS.md`; used `codegraph
  explore` before reading the current sources (new R87 files are not in the
  index), then read the current on-disk files listed in §2.
- Read `multiplayer_mod/docs/r87-boss-visual-batch-20261007.md` and the two
  per-lane R87 docs (`r87-cannonbalrog-visuals-20261007.md`,
  `r87-mine-flayer-trails-20261007.md`).
- Inspected the current tests and compared the tested path against the real
  `Update()` ordering and the real `FrameWorkGovernor`.
- All arithmetic below is closed-form and reproducible without the editor (see
  §5 repro).

## 2. Inputs (SHA256, current on-disk files)

| SHA256 | File | lines |
|---|---|---|
| 10DB45BDB9DB3ABBCE969AB941E2E860C226FF57501F11F71DF9285DBAF03296 | src/EtgMultiplayerCannonbalrogSmokeHost.cs | 146 |
| 1F128B08F73E3899EA924B50C18D2B902E618AAB8D373BC79E4050712C7179B9 | src/EtgMultiplayerCannonbalrogSmokeSender.cs | 274 |
| 3EDF2FDF12E6727428E8AC9B2714AB2BEEA3DBE28D7BF58CC303DCA7458545BA | src/EtgMultiplayerCannonbalrogSmokeReplay.cs | 198 |
| DD49EC81A4D1F773DECD1D20B9BD902563BE15A42D77E1F4D1336F9DEF99DB72 | src/EtgMultiplayerCannonbalrogSmokeWire.cs | 115 |
| 06A4C497AA0BCE6B8C0C8393688DC16D930FFEB670AD065EFBACC8F5FDE167C5 | src/EtgMultiplayerCannonbalrogSmokeCapture.cs | 163 |
| FB275929877009484EF2E8D106624573BA1B363D463A005A1576D25E37B3AE24 | src/EtgMultiplayerCannonbalrogSmokeSampler.cs | 102 |
| ECE4F8BAE10A4B66CA2BF1EBEE0355AFD7CC524EA18CBB429E0943B4FAEF1140 | src/EtgMultiplayerCannonbalrogSmokeTransport.cs | 169 |
| B79B8545D16D6812733A484CD2970A3E913FB085477DAFEC34C96DA6B89DB317 | src/EtgMultiplayerCannonbalrogSmokeCodec.cs | 272 |
| 67D7A1188907A5DF1D5F7E339C2DEF98E7BE48C60354EE62BCC4B64CE62718DB | src/EtgMultiplayerMineFlayerTrailHost.cs | 162 |
| 0C36FEA3CFEF64CF6E1C78C864C53F21E0DEEE6C43DAB810A64186D173C08CFC | src/EtgMultiplayerMineFlayerTrailSender.cs | 225 |
| 1BC9146000D270D381BE933069BE4ACDE0395A98982A72FF1B72A884B6F47AB3 | src/EtgMultiplayerMineFlayerTrailReplay.cs | 178 |
| 32FE1307C7BB8DFDEAE596A11B732C13BA30E6F96FE3022D3B0CC3440B07584D | src/EtgMultiplayerMineFlayerTrailWire.cs | 162 |
| C6034EA2E2EED43ACD7B3C0C30F73ABEBDDC151123A9E30354366FE4EAA637CC | src/EtgMultiplayerMineFlayerTrailCapture.cs | 225 |
| E0F46EF09F5D6A90F39EF65E72B696C98B6AD2FB690072BD00434D9E0F825685 | src/EtgMultiplayerMineFlayerTrailTransport.cs | 195 |
| 73BB39037CFC1CB93B07E3B8999CA15A4194181414655BD4F6EB6AD71230DCA3 | src/EtgMultiplayerWorkScheduler.cs | 1180 |
| 97B399232101BA6641CF122F60193C054E6A4E4500A65F3D2F8960457BB18501 | src/EtgMultiplayerMod.cs | 7272 |
| 679ECC8C20E506687D21CDDCE5A4E00AD19C078E366363F678C2CBBF7D1303A4 | src/EtgMultiplayerProtocol.cs | 1306 |
| 6A30C508FD553528F74FA5D2DF9B991DBE905897650F7EC0010ADEE7A5676C5C | tests/CannonbalrogSmokeSenderTests.cs | 306 |
| D70A9D1141692E87D42A89ACF30C51C6997AF5FA5065E36D3670C1576B79C60A | tests/CannonbalrogSmokeHostTests.cs | 266 |
| FD162D5B93497012AF02B49BF087396EB9CE2B117D452992D2325937D0267B80 | tests/MineFlayerTrailHostTests.cs | 245 |
| CC481693851193EB1CD6F8D5532FAEB7AC08052C750D25BDC6DD572279ED7939 | tests/MineFlayerTrailSenderTests.cs | 215 |
| 9AE48428CCE5469952E8511E3B75BAC491D94339A28DEEA358421EC7F0C0D048 | tests/CannonbalrogSmokeTests.cs | 508 |

## 3. Wire/constant facts used below

- `src/EtgMultiplayerProtocol.cs:475-478` — `Revision=112`, `EnvelopeSize=36`,
  `DatagramBudget=1200`, `MaxInnerPayload=1164`.
- Smoke: `src/EtgMultiplayerCannonbalrogSmokeWire.cs` `HeaderSize=56`,
  `ChunkBytes=1164-56=1108`. Max encoded body `16 + (8+3*40+11000*36) = 396144`,
  so `MaxChunks = ceil(396144/1108) = 358` (matches R87 doc "358 fragments").
- MineFlayer: `src/EtgMultiplayerMineFlayerTrailWire.cs:12-13` `HeaderSize=32`,
  `VertexSize=36`, `ChunkVertices=31`, `MaxChunks=67`.
- Sender deadlines: both `SendSeconds = 0.20f`
  (`CannonbalrogSmokeSender.cs:12`, `MineFlayerTrailSender.cs`).
- Governor: `WorkClassBulk` share `BulkSoftShareMs=0.05 ms`,
  `WorkClassShareMs={0.45,0.05,0.10}`, `WorkEstimateFloorMs=0.01`,
  `BulkServiceWindowFrames=20` (`EtgMultiplayerWorkScheduler.cs:130-168`).

## 4. Findings (ranked)

### F1 — BLOCKER (correctness): the 0.20 s freshness deadline is arithmetically unreachable for any max-size frame, and this is invisible to the existing tests.

Both frames carry a hard `SendSeconds=0.20f` deadline. A capture is dropped if
`now - capturedAt >= SendSeconds`
(`CannonbalrogSmokeSender.cs:135,150`, same shape in the trail sender). The
producer re-samples every `0.05 s` and replaces `Latest` with a **new sequence**
(`CannonbalrogSmokeCapture.cs:81-…`, `MineFlayerTrailCapture.cs`), so a frame
must be fully transmitted inside its own 0.20 s window or it is a complete loss.

Closed-form requirement at 60 Hz (12 frames inside 0.20 s):

- Smoke high-entropy frame = **342–358 datagrams/peer**.
  To finish in 12 frames the pipeline must sustain **≥ 28.5–29.8 datagrams per
  frame per peer** — essentially the entire 32-datagram pump budget applied to
  **one** peer for the whole window. With 3 peers the pump shares the same 32
  budget across peers, so per-peer throughput is ≤ ~10.7 datagrams/frame and the
  transfer needs ≥ 32 frames ≈ **0.53 s** ≫ 0.20 s → **guaranteed zero
  completion**, even with perfect delivery and zero governor cost.
- MineFlayer max frame = **67 packets**, needs **≥ 5.58 datagrams/frame** to fit
  0.20 s. The governor admits roughly 1–5 per frame (§F2) → a max trail also
  cannot finish inside one deadline.

This is a *distinct* defect from the documented "384 accepted" capacity result:
it is not about aggregate byte budget, it is that the deadline is smaller than
the minimum transmission time. It reproduces with a single max-size frame and a
single peer, no loss, no governor.

**Why the tests don't catch it.**
`tests/CannonbalrogSmokeSenderTests.cs:286-304` (the "342 fragments / 384
accepted / completed=0" case) drives `sender.Pump(...)` **directly with budget
32**, bypassing the governor and the host entirely, and then **asserts
non-completion** (`total < chunks*3 && AbortedFlights==3 && all 3 replicas NOT
complete`). The test therefore encodes the failure as acceptable and never
checks the deadline arithmetic. No host test queues a multi-chunk frame either:
all host fixtures use 1-particle frames = 1 chunk
(`tests/CannonbalrogSmokeTests.cs` Fixture; `SmokeHost`/`TrailHost`), so
`SendSeconds` is never the limiting factor inside the suite.

### F2 — BLOCKER (performance/correctness): the real per-frame datagram rate is bounded by the Bulk share (~0.05 ms), not by the 32-datagram pump budget, and the host reports budget denial as peer backpressure.

`PumpCannonbalrogSmokeSender` requests `MaxDatagramsPerPump=32` datagrams and a
`32 * 1164`-byte budget (`EtgMultiplayerCannonbalrogSmokeHost.cs:102-106`,
identical for the trail host). But **every** datagram passes through
`SendCannonbalrogSmokePacket` → `ReserveCannonbalrogSmokeWork`
(`…SmokeHost.cs:127`) → `TryReserveWork(WorkClassBulk, est)`.

`TryReserveWork` for Bulk (`EtgMultiplayerWorkScheduler.cs:962-983`) refuses
when `workUsedMs[Bulk] + est > 0.05 ms` (fresh-share case) and only relaxes when
`frameId - bulkLastServedFrame >= 20` (a 0.33 s window). With `est` floored at
0.01 ms and `SettleWork` charging up to the clamped actual
(`…WorkScheduler.cs:1002-1018`), the number of admitted datagrams per frame is
`≈ 0.05 / max(est, measured)` — on the order of a few, and exactly **1** in the
host's own measurement path (see F4). The 32-datagram request is never
approached.

When the reservation fails, `SendCannonbalrogSmokePacket` returns
`WouldBlock` (`…SmokeHost.cs:127`), and `Pump` treats `WouldBlock` as peer
backpressure by setting `blocked[peer]=true`
(`CannonbalrogSmokeSender.cs:247-248`), skipping that peer for the rest of the
pump. So a **budget** denial is indistinguishable from a **transport** denial,
and the remaining datagrams for that peer/frame are simply not attempted.

Net effect: real throughput is a fraction of what the pump advertises, and
combined with F1 the deadline is missed by a wide margin.

### F3 — HIGH (performance/correctness): the two lanes share one `WorkClassBulk` share and run sequentially in one `PhaseBusiness` interval, so the first lane can starve the second ("invisible lane consumes budget").

`src/EtgMultiplayerMod.cs:1528-1559` opens `PhaseBusiness`, then runs, in order,
`TickCannonbalrogSmokeSender()` (**line 1546**) and `TickMineFlayerTrailSender()`
(**line 1549**) inside the same interval. Each sender tick internally does
`workGovernor.Enter(PhaseMesh,…)/Exit` (a nested *different-phase* interval) and
each datagram reserves the **same** `WorkClassBulk` share.

Because they run back-to-back against one 0.05 ms share with no round-robin
between classes, a frame in which the smoke lane is actively sending will
consume the Bulk headroom first; the trail lane's
`SendMineFlayerTrailPacket` → `TryReserveWork(Bulk)` then fails, its peers are
marked `blocked`, and the trail lane emits ~0 datagrams for that frame. The
reverse ordering also exists on frames where trail is the heavier producer. The
lane that loses is silently throttled; nothing in the metrics attributes the
loss to the *other* lane (`NoteWorkDeferred(Bulk)` only bumps a class-wide
counter, `…WorkScheduler.cs:508-513,1134-1135`).

This is the concrete "invisible lanes consuming budget" defect: the starvation
is real and cross-lane, and there is **no test** that runs both senders under
one governor (`grep` for cross-lane in `tests/*.cs` finds nothing; each host
suite builds exactly one sender).

### F4 — HIGH (test fidelity): the host tests do not reproduce the production governor nesting or the per-frame cost, so they validate the throttle as if it were correct.

`tests/CannonbalrogSmokeHostTests.cs:36-47` (`HostFrame`) opens **`PhaseControl`**
as the "already spent this frame" interval, not `PhaseBusiness`, and calls only
`TickCannonbalrogSmokeSender()`. Production opens `PhaseBusiness`
(`EtgMultiplayerMod.cs:1528`) with a full body of other work ahead of the
senders. Consequently:

- The "budget defers encoding (spent=true)" assertion is exercising *PhaseControl*
  spend, which is not the production blocker path.
- The test `"host each datagram obeys measured budget"` asserts
  `sentSmoke.Count == 1` after one frame with 3 peers when the adapter advances
  `realtimeSinceStartup += 0.01 s` per packet — i.e. the suite **encodes
  ~1 datagram/frame as the expected, correct behaviour**. That is F2 stated as
  an invariant rather than flagged as a limit.

So the suite cannot distinguish "governor is working" from "governor is the
throughput ceiling"; both look the same at 1 datagram/frame.

### F5 — MEDIUM (correctness, latent): MineFlayer `Pump` marks a peer `Used[sequence]` before validating the revision, permanently consuming the peer's turn without sending.

`src/EtgMultiplayerMineFlayerTrailSender.cs` Pump: when a flight is created it
sets `candidate.Used[peer] = candidate.Sequence` and only **afterwards** checks
`if (candidate.Latest.Revision != revision) continue;`. The smoke sender instead
aborts the flight (`DropFlight + AbortedFlights++`,
`CannonbalrogSmokeSender.cs:239-240`). In the trail sender, a
revision mismatch therefore advances the peer's `Used` marker with no flight and
no abort, so that peer will not retry this sequence even after the revision
returns. The R87 suite covers "revision change aborts old flight / rejects
unstarted encoding" for the sender
(`tests/MineFlayerTrailSenderTests.cs`), but the specific
"marks-used-then-continue" path is not asserted and is inconsistent with the
smoke sender's behaviour. Impact is limited to a protocol-revision transition
(rare), so MEDIUM, but it is a real divergence between the two lanes.

### F6 — MEDIUM (observability gap): starvation accounting cannot see the F1/F3 failure.

`EndFrame` increments `bulkStarvedFrames` only when
`bulkDeferredThisFrame > 0 && frameId - bulkLastServedFrame >= 20`
(`EtgMultiplayerWorkScheduler.cs:446-448`). Because the overdue rule admits at
least one datagram every ≤20 frames, `bulkLastServedFrame` keeps advancing and
the starvation counter can stay at 0 **while a transfer is effectively dead**
(because each admitted datagram lands in a *new* sequence's `Latest`, and the
old frame expires at 0.20 s). The metric that would show F1 (frames expired
before completion, per lane) does not exist. `AcceptedDatagrams` counts adapter
acceptance, which the tests themselves note is **not** remote completion
(`tests/CannonbalrogSmokeSenderTests.cs:273-277`,
`tests/MineFlayerTrailSenderTests.cs` "sent receipts do not prove lossless
delivery").

### F7 — LOW (performance): hidden smoke systems still produce frames that consume budget.

`CannonbalrogSmokeSampler.Sample()` sets `frame.Count = 0` for a *hidden* system
(renderer disabled / inactive) but this is **not** terminal, and the capture is
still queued as a normal, non-`Ended` frame (small, ~1 chunk). An enrolled but
invisible Cannonbalrog smoke actor therefore emits ~20 small frames/second that
each cost a Bulk reservation and a datagram, competing with the visible lane
under the same share (F3). Low bytes, but it is exactly the "invisible lane
consuming budget" pattern at the per-actor level. No test covers an
enrolled-but-hidden actor feeding the sender.

### F8 — LOW (GC / pool reuse): every completed replay frame allocates fresh arrays; there is no object pool on the receive side.

`CannonbalrogSmokeReplay` completes by `Copy(...)` allocating three new snapshot
arrays (`src/EtgMultiplayerCannonbalrogSmokeReplay.cs`), and the sampler
`Buffers()` on the sender side double-buffers to avoid per-sample allocation
(`CannonbalrogSmokeSampler.cs:45-…`). The sender avoids per-sample allocation,
but the **receiver** allocates on every completed frame. At the frame rate
implied by F1/F2 this is bounded (few completes), so it is LOW; however if F1 is
fixed by raising budgets, the receive-side allocation rate becomes a real GC
concern and should be pooled before doing so.

## 5. Reproduction of F1 (no editor required)

The arithmetic is closed-form; it needs only the constants:

```
ChunkBytes      = 1164 - 56 = 1108
Body            = 8 + 3*40 + 11000*36 = 396128
Encoded         = 16 + Body          = 396144
Chunks          = ceil(396144/1108)  = 358     (doc reports 342 for the fixture)
Deadline frames = 0.20 * 60          = 12
Required datagrams/frame/peer = Chunks / 12 = 29.8   (> 32/3 with 3 peers)
```

To make it a *code* reproduction instead of arithmetic, the missing test is:

> Run the existing high-entropy `SmokeNoiseFrame()` through
> `TickCannonbalrogSmokeSender` under a real `FrameWorkGovernor` (host harness)
> with 3 admitted peers at 60 Hz, and assert that **at least one replica reaches
> a complete non-ended frame before `SendSeconds`** — i.e. invert the current
> `!SmokeHas(replica,…)` assertion.

That test does not exist. The only equivalent test
(`CannonbalrogSmokeSenderTests.cs:286-304`) bypasses the governor and asserts the
opposite.

## 6. Explicit uncertainty / limits of this review

- No native run was performed (forbidden); no game, build, or image was touched.
  All claims are source + closed-form. The per-frame datagram count in F2 is a
  range ("on the order of a few, exactly 1 in the host's measured path") because
  the real per-datagram cost is environment-dependent; `SettleWork` clamps it to
  `0.05 ms`, which bounds it above, and `WorkEstimateFloorMs=0.01` bounds it
  below, so it is provably `∈ [1, ~5]` per frame per class.
- F1 depends only on the constants and `SendSeconds`; it does **not** depend on
  loss, governor cost, or peer count (it is worse with more peers). Confidence:
  high.
- F3's cross-lane starvation is argued from the shared `WorkClassBulk` share and
  sequential tick order; I did not run both senders together (no such harness
  exists). Confidence: high on the mechanism, medium on the exact per-frame
  ratio.
- F5 is a source-level ordering defect; its user-visible impact requires a
  protocol-revision transition, which does not occur mid-session, so it is
  latent. Confidence: high on the divergence, low on observed impact.
- The R87 integrated BuildOnly product
  `56B6E72532D0CFF84DF29D97F5DE774D3C2AB5BA21CE4C1500F15B76635AB14C`, protocol
  112, 262 inputs, was **not** rebuilt or re-hashed (build forbidden); the SHAs
  in §2 are the current on-disk sources and may differ from that build's inputs
  if the tree changed after 034526-716.

## 7. What is NOT claimed

- Not claimed: the smoke/trail *wire formats*, digest verification, replay
  bound checks, or stream/room validation are wrong — those were read and look
  internally consistent (ended-path digest offset, `Same`/`Seen` checks,
  `ReplicaInRoom` bounds via `CheckInBoundsAndValid` +
  `GetAbsoluteRoomFromPosition`,
  `EtgMultiplayerCannonbalrogSmokeTransport.cs:131-139`).
- Not claimed: policy is wrong. F1/F2/F3 are throughput/ordering defects inside
  the current policy; fixing them does not require enabling client AI/damage/
  rewards or changing budgets/deadlines as a *side effect* — but any fix that
  raises the per-frame rate collides with the existing 32-datagram and
  `BurstBudgetMs=4.0` limits and must be decided by the owner, not this review.

## 8a. Units question raised by coordinator (resolved: no mismatch)

The coordinator asked whether the outer `Mod.Update` governor calls use seconds
while the new Smoke/MineFlayer hosts use `* 1000.0`. **They do not differ; both
are milliseconds.** Evidence:

- `FrameWorkGovernor` takes a generic `double now` and only ever computes
  `duration = now - interval.start` (`EtgMultiplayerWorkScheduler.cs:357,376,388,414`).
  There is no internal unit, so the only requirement is that the caller be
  self-consistent.
- Every `Mod.Update` governor call uses `Time.realtimeSinceStartup * 1000.0`
  (`EtgMultiplayerMod.cs:1427,1438,1440,1460,1465,1482,1484,1519,1524,1528,1559,
  1642,1644,2311,2336`).
- The new hosts use the same convention:
  `EtgMultiplayerCannonbalrogSmokeHost.cs:60,99,111,113,120` and
  `EtgMultiplayerMineFlayerTrailHost.cs:67,114,127,129,136` all pass
  `Time.realtimeSinceStartup * 1000.0`.
- A full scan of every `workGovernor.Enter/Exit/BeginFrame/EndFrame/
  TryReserveWork/SettleWork/NoteWorkDeferred/TryReserveWorkFor` caller in `src/`
  found **no** call passing `Time.realtimeSinceStartup` or `Time.unscaledTime`
  without `* 1000.0`. The only second-valued parameters are the explicitly-named
  `nowSeconds` of the peer-pending-byte APIs
  (`EtgMultiplayerWorkScheduler.cs:846,902`), which convert internally
  (`* 1000.0`, line 906).

So the units are consistent millisecond per-frame durations; the send-path
blockers F1–F3 stand independently of this question.

## 8. Recommended next step (owner decision, not performed here)

Add ONE host-level integration test that drives a multi-chunk frame for **each**
lane through the real governor with 3 peers at 60 Hz, and **assert completion
inside `SendSeconds`**. If it fails (it will, by §5), that single test becomes
the shared reproduction for F1+F2+F3 and prevents "384 accepted / zero complete"
from being re-read as acceptance.
