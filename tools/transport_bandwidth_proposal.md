# Transport Bandwidth, Revision 1

Same Goal, under `clock-and-budget`. Player-visible correctness remains first.
This is a proposal, not approval to alter the wire or close inventory items.
Protocol remains 122. Native acceptance remains separate from fake-bridge tests.

## Source And Existing Capabilities

- Reference: https://github.com/USS-Shenzhou/NotEnoughBandwidth (GPL-3.0+).
  Ideas only; no source code or assets copied. Minecraft's 20ms aggregation,
  Identifier interning, reused Zstd context and delayed chunks are not ETG results.
  Its reported 7.6%/39%/18% figures cannot estimate this game's savings.
- `native/steamnet_bridge/src/etgm_steamnet_bridge.cpp`: already calls SDK
  `SendMessages`, supports up to 64 entries and configures lanes. Managed
  `TrySend` currently submits one entry. Creation options carry connection user
  data; no Nagle override was found in the production bridge.
- `native/steamnet_bridge/include/steam/steamnetworkingtypes.h`: Nagle default
  5000us; SDK can coalesce multiple messages into a packet. NoNagle/NoDelay can
  flush queued messages. Lane boundaries, weights and reliability already exist.
  No application-payload compression interface was found in this bridge/header
  surface. SDK internals and effective runtime settings remain unmeasured.
- ETGM already has one-byte opcodes. Do not add Minecraft-style Identifier
  indexing. First measure SDK coalescing before adding an application container.

## Delivered Measurement

Fixed 257 buckets: every opcode plus malformed shape. Valid outer envelopes
attribute all datagram bytes to the inner opcode; envelope bytes are a subset,
not an additional total. Raw unknown opcodes keep separate numeric buckets.
Shape inspection is not authentication, revision validation or payload parsing.

Send counts only SDK `Sent`; receive counts only usable native slots when staged.
Draining the staging queue does not recount. Later owner invalidation does not
erase real traffic. Duplicates, old floors and recovery traffic count as traffic.
Dropped/failed sends, truncated packets and unusable native slots are excluded.
These are application-datagram bytes, not UDP bytes or authenticated deliveries.

The existing Sockets diagnostics include six largest types, malformed and other,
Rx/Tx, cached for one second. No per-packet logging, reflection, packet retention
or unbounded per-peer maps. All buckets are queryable as value snapshots.
Counters use the same transport lifetime and `long` arithmetic as aggregate stats.

Memory: 257 * 6 * 8 = 12,336 counter payload bytes per transport, plus small array
headers and six indexes. Name strings are shared policy metadata. Packet work is
constant-time header inspection, no new packet-path allocation. Summary work is
bounded by 256 * 6 comparisons. Native CPU/GC timings are not yet measured.
Targets: accounting <=0.05ms/frame p95 at the measured peak; summary <=0.2ms p99,
<=8KiB allocation per refresh, maximum 1024 diagnostic characters.

## Deferred Candidates

All below remain frozen design items. Each needs individual type acceptance,
ten-fault probes, bounded queues, explicit protocol revision/incompatibility
rejection for wire changes, and a frozen isolated two-end run.

### BW-02: Cross-Channel Aggregation

First evaluate SDK multi-entry submission without rewriting payloads: retain
each message's lane, reliability, result and ownership; at most 64 entries and
the existing per-message datagram limit. It can reduce P/Invoke overhead but
cannot be credited with wire savings until SDK packet counters show a reduction.

An application container is a separate, versioned candidate only if SDK-only
batching is insufficient. Never merge reliable and unreliable traffic or erase
lane priorities. Preserve per-lane causal order; flush prerequisites before
dependent messages. No blanket 20ms window. State, combat and Control remain
immediate; initial Bulk-only trial window <=2ms, subject to actual coalescing.

Budget target: <=0.1ms/frame p95; queues <=64KiB/peer, no hidden growth or wait
under saturation. Expected benefit is fewer calls/headers; unknown until measured.
Probe SDK messages/packets ratio, physical bytes and visible event age across
idle, dense combat, loss, slow peer and baseline transfer. Accept only with
>=10% physical-byte reduction OR >=20% send-call CPU reduction and no >1ms p99
State/Control regression, no starvation, no acceptance/ownership changes.
Rollback: disable batching, flush only still-valid queued records through the
original policy; never replay already accepted messages.

### BW-03: Session Compression Contexts

Compare reusable Zstd versus platform-compatible Deflate in an offline corpus,
then isolated native tests. Do not add a dependency before the comparison.
Start with immutable, negotiated dictionary IDs/hashes and independently
decodable blocks. A single evolving compression stream over unreliable or
cross-lane traffic is unsafe under loss/reordering.

Expected benefit: repetitive baseline/resource/state payloads; small binary
combat packets may expand. Trial threshold >=256 bytes and >=12% net savings
including envelope/framing; otherwise send explicit raw form. Budget target:
<=0.2ms/frame p95, <=0.5ms p99 total encode/decode, <=2MiB/peer including scratch.
Dictionary lifecycle binds to wire session/content identity; cap compressed and
expanded size, expansion ratio and decompression work before materialization.
No deserialization of unauthenticated payloads beyond bounded framing.

Probe high entropy, wrong dictionary/hash, truncated block, missing/reordered
blocks, zip-bomb shape, context reset, host migration and mixed versions.
Accept only >=15% net physical-byte reduction for eligible traffic without
latency/GC regressions or weakening authority checks. Benchmark numbers must be
reported per MsgXxx, not extrapolated to unrelated mechanisms.
Rollback: explicit negotiated uncompressed mode at a safe boundary; reject
incompatible peers instead of silently decoding old compressed layouts.

### BW-04: Deferred Room State And Baseline Deltas

Retain bounded authoritative semantic records keyed by session, floor, room,
object and lease. Do not synchronize the entire hierarchy. On first relevance
install an acknowledged full baseline, then deltas only against its exact ID.
Keep tombstones until safe baseline replacement; do not defer damage, service
transactions, rewards or active-room VFX. Never reuse native pooled references.

Expected benefit: fewer full retransfers and off-room updates; may add memory or
increase first-entry latency. Target <=8MiB/peer cache, <=0.2ms/frame p95 diff work,
bounded eviction and full-baseline fallback. Expired/missing baseline is not a
zero state. Causal gameplay remains host-owned and immediately authoritative.
Probe revisit, join mid-room, concurrent mutation during transfer, baseline ACK
loss, eviction, lease reuse, floor change, host recovery and a slow second peer.
Accept only >=20% baseline bytes reduction in measured revisit scenarios, exact
installed state/visuals, and no >one-frame p99 active-room readiness regression.
Rollback: discard deltas and request a fresh versioned full baseline; no hidden
partial install or fabricated ACK.

### BW-05: Per-Type Aggregation Allowlist

The generated 145-row `opcode-index.json` is the initial policy index. Every row
starts `default-immediate-unapproved`. Unknown/malformed packets are never
allowlisted. This proposal adds no runtime allowlist and changes no lane/flag.

Candidate investigations only: `MsgCheckpoint`, `MsgTemplateCatalog`,
`MsgCoinBaseline`, `MsgGoopDefinitions`, `MsgGoopChunk`. Each requires independent
producer/consumer, dependency, fault and latency verification. Baseline begin/end
barriers remain immediate even on Bulk. `MsgNpcTradeRequest/Reply` are also Bulk
but involve authoritative transactions; they are excluded from the initial trial.
All State, Control, player shots, shot ends, spawn/end and authored audio/VFX
remain immediate until an individual proven causal model permits otherwise.

Expected benefit: confines batching overhead to suitable types. Budget: 256
constant-time entries, no per-packet reflection; <=4KiB table metadata.
Probe unknown opcode, forbidden type, causal dependency across lanes, partial
batch failure and budget exhaustion. Accept only exact per-type results and
zero head-of-line delay for excluded traffic. Rollback: empty allowlist, with
compatible negotiated drain/reset of already queued future-version batches.

## BW-06: Isolated Native Probe

Authorization exists only for verified isolated copies. Before any launch,
record frozen candidate/hash and rollback point; separate save/config/plugin
paths from production, validate protection manifests, and never restart the
user-stopped research. No game has been launched for this bandwidth stage.

Measure baseline then candidate at equal gameplay workload: 60s idle, 120s dense
combat, 60s room transition/revisit, join/recovery, slow-peer and controlled
loss/reordering. Collect bounded 1Hz type deltas, SDK effective Nagle/lanes and
packet/byte counters, frame-time/GC data and dual-end visual recordings. SDK
rates must not be confused with lifetime application-byte counters. Do not log
packet payloads or pretend fake-bridge elapsed times measure native performance.
Failure: return isolated copy to rollback point and preserve evidence.

## Fault Applicability For Current Accounting

| Fault | Accounting expectation | Product regression |
| --- | --- | --- |
| Reorder | Count each usable receipt, no sequence gate | A72 |
| Loss | No received bytes without receipt; failed send excluded | A67 |
| Conflict/duplicate | Count traffic even if gameplay later rejects it | A68, A72 |
| Wrap | Sequence wrap cannot reset buckets; numeric counter overflow unchanged from existing aggregate semantics | A72 |
| Expiry | Owner-invalidated staging stays lifetime traffic | A68 |
| Budget saturation | SDK refusal/truncation not counted; bounded arrays and summary | A67-A70 |
| Pool reuse | Caller buffer reuse cannot rewrite history; no buffer retained | A67, A71 |
| Owner disappearance | No staged recount after close, invalid native slot excluded | A68, A72 |
| Floor change | Buckets remain lifetime, no authority inference | A72 |
| Recovery | New namespace counts; new transport starts zero | A71, A72 |

This does not close native performance, compression, gameplay coverage, or any
pre-existing FAIL. Full semantic inventory completion remains independent.
