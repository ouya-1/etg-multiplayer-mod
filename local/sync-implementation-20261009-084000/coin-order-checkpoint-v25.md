# v25 Incremental Coin Order

## Product Repair And Evidence

The actual remove handler discarded the wire terminal revision and allocated a
local revision. Compaction could erase that terminal too early; incremental
spawns also ignored the installed cut. Both handlers now reject zero IDs/revisions
and cut-stale increments. Remove preserves the authoritative terminal revision,
rejects older/equal grounded transitions and refuses to destroy a replica before
successful terminal admission. Refusal revokes income/live installation, cancels
Ready when necessary and requests throttled repair. Protocol 122 is unchanged.

All paths below are in this existing implementation ledger:

- Original 273-source freeze: `coin-order-before-src-20261009-234148-099`.
- Final matched runs: `recovery-coin-order-before-v25-final-20261009-235800`
  and `recovery-coin-order-after-v25-final-20261009-235800`: 51 checks,
  38 failures before and zero after; compile exit 0, test exits 1/0.
- `coin-order-review-v25-final-20261009-235900/result.json` binds raw commands,
  result/log/executable/compiler/reference hashes, equal fixtures and runner,
  actual Roslyn UTF-16 extraction spans and all current API source identities.
  Thirteen compiled product mutants fail their expected assertions.
- `coin-order-review-v25-20261009-235200/result.json` retains the failed initial
  39-check verification: removing the explicit income reset survived because
  every capacity case was already Ready and cancellation also reset providers.
  The final fixture additionally exercises actual installed-before-Ready states,
  without replacing cancellation or dropping assertions.
- Current controls: admission 55, terminal 52, identity 68, plugin 114, live coins
  38, income 38 and core 30, all passing. Exact runs are matrix evidence.
- `build-coin-order-v25-20261009-235100/result.json`: all 273 current sources
  compile against actual game APIs. No deployment or Unity execution.
- `audit-tests-coin-order-v25-final-20261009-235900/result.json`: 157 tests pass.
  F27 is source evidence only. The v22 full audit remains valid for its older
  freeze and must not be reported as current after v23-v25.

## Ten Faults And Exceptions

- Reorder: remove 100, cut 50, late spawn 99; grounded 2 with remove 1/2;
  explicit survivor 2 below cut 100 versus removes 99/101 are exercised.
  Full baseline ordering and grants/adoption remain open.
- Loss: refusal requests repair and supports retry without double credit.
  Actual transport loss and delivered retry timing are not tested here.
- Conflicting duplicate: duplicate terminal identity is retained, differing
  imported revisions refuse admission, and first terminal state wins.
- Wrap: zero revision and wrapped old removal are rejected; uint.MaxValue
  terminal remains exact. Host counter rollover and ID reuse remain open.
- Expiry: Expired terminal revision is retained through compaction boundaries.
  Packet TTL and native disappearance timing remain unverified.
- Saturation: full 4096 ledger, installed-pending/Ready and absent/visible
  replica states exercise refusal, readiness and throttling. Explicit fixture
  Clear enables retry; this is not production capacity relief.
- Pool reuse: stale visible-copy destruction and no destruction on refusal are
  fixture assertions. Actual Unity pooling and instance/lease reuse remain open.
- Owner disappearance: absent replicas are covered; native owner disappearance
  and recovery prerequisites remain separate work.
- Floor change: current namespace/core controls pass, but these post-envelope
  handlers do not prove old-floor packet rejection or native floor lifecycle.
- Recovery: both installed-before-Ready and already-Ready states remain pending
  on refusal; valid retry completes without recredit or duplicate destruction.

Exceptions are explicit: baseline survivor rows may predate a cut; first terminal
decision wins; duplicate remove is idempotent; host-role receipt is ignored.
Native allocation/lifetime, envelope authentication, delivery and journal I/O
remain fixture boundaries. No aggregate item or mechanism closure is inferred.

## Native Plan And Next Work

Authorized dual-end acceptance still requires fresh disjoint isolation paths,
save/config separation, source/DLL/assets/protocol freeze, rollback point and
proof of nonoverlap with stopped research. Do not restart old terminals or
modify official saves/plugins.

On the new pair, probe delayed spawn after expiry/remove and baseline compaction,
duplicate/conflicting removes, surviving old grounded coins, and saturation on
both pending join and Ready recovery. Capture paired packet identities, terminal
revisions/cuts, visible counts, wallet and input readiness. Expect no resurrection
or destruction before terminal admission; verify real repair delivery. On failure
stop only the new candidate, restore only its recorded rollback point and retain
raw paired evidence.

Continue production capacity relief and host refusal handling, baseline/grant/
adopt ordering, current full audit, audio and the remaining exact full inventory.
Four of nineteen scoped closeouts remain verified offline; full terminal count
is zero and the semantic denominator is unresolved. The full goal is not complete.
