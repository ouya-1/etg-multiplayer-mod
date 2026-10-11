# Host explosion VFX capture — hook design review (read-only, 2026-10-04)

Reviewer: dispatched worker (read-only; no source edits, no game run, no session changes).
Scope: `src/EtgMultiplayerNativeExplosionCapture.cs`, `src/EtgMultiplayerScopedNativeIterator.cs`,
`src/EtgMultiplayerEnemyExplosionWire.cs`, `src/EtgMultiplayerEnemyExplosionVisuals.cs` against the
decompiled native code in `decompiled/` and the compiled `../EtG_Data/Managed/Assembly-CSharp.dll`.
Prior A/B/C Wiki investigations are not repeated here; only host-capture semantics are reviewed.

Verdict: the design is correct in shape (post-resolution, post-render-state capture; no client-side
`Exploder`; no AI restore). Two changes are required before it can be trusted end-to-end
(**P0-1** never throw from the observer; **P0-2** explicit chain-scope flag). Everything else is
hardening or in-game verification.

## A. Hook set (each verified twice: decompiled body + real assembly)

| # | Target | Patch | Native anchor |
|---|---|---|---|
| 1 | `ExplodeOnDeath.OnTrigger(Vector2 dirVec)` (`protected override`) | prefix `NativeExplosionTriggerPrefix` + finalizer `NativeExplosionTriggerFinalizer` | `decompiled/ExplodeOnDeath.cs:31-41` |
| 2 | `ExplodeOnDeath.HandleChainExplosion()` (`public IEnumerator`) | postfix wraps `__result` | `decompiled/ExplodeOnDeath.cs:43` |
| 3 | `Exploder.HandleExplosion(Vector3, ExplosionData, Vector2, Action, bool, CoreDamageTypes, bool)` (`private IEnumerator`) | postfix wraps `__result` | `decompiled/Exploder.cs:445` |
| 4 | `SpawnManager.SpawnVFX(GameObject, Vector3, Quaternion)` | postfix capture (this is the overload both `Exploder` and the chain markers call) | `decompiled/Exploder.cs:507`, `decompiled/ExplodeOnDeath.cs:78` |
| 5 | `SpawnManager.Despawn(GameObject)` | prefix → emit `End` for tracked warning markers | `decompiled/ExplodeOnDeath.cs:106,116` |

Install site: `src/EtgMultiplayerMod.cs:1154` (`try { InstallNativeExplosionHooks(h); }`).

Compiled iterator type names (read-only byte scan of `Assembly-CSharp.dll`; exactly 1 occurrence each):
`<HandleExplosion>c__Iterator4` (declared by `Exploder`),
`<HandleChainExplosion>c__Iterator0` (declared by `ExplodeOnDeath`),
`<HandleCurrentExplosionNotification>c__Iterator1` (method at `decompiled/Exploder.cs:366`; the coroutine
is *hosted* by `ExplosionManager.Instance.StartCoroutine`, `decompiled/Exploder.cs:481`, but the state
machine is declared by `Exploder`, the only type defining that method).
`<OnTrigger>` and `<DoExplode>` are not iterators (0 hits); `c__Iterator` appears 778× overall.

⇒ Do **not** patch `MoveNext` on those compiler-generated types: the ordinals are compiler-layout
dependent and would silently change across game builds. The factory postfix + `ScopedNativeIterator`
wrapper gives the same "every resume runs under the scope" guarantee in a version-stable way, and it
also removes the need to touch `StartCoroutine` semantics (`DoExplode` at `decompiled/Exploder.cs:37`
passes the wrapped enumerator through unchanged; `HandleChainExplosion` at `decompiled/ExplodeOnDeath.cs:38`
likewise).

## B. Why one `OnTrigger` prefix covers PreDeath, Death and DeathAnimTrigger

All three `OnDeathBehavior.DeathType` paths funnel into `OnTrigger`:
PreDeath → immediate `OnTrigger(m_deathDir)` or `DelayedOnTriggerCR(preDeathDelay)`;
Death → `OnDeath` → `OnTrigger(m_deathDir)`;
DeathAnimTrigger → `AnimationEventTriggered` (guarded by `healthHaver.IsDead` + `eventInfo == triggerName`)
→ `OnTrigger(m_deathDir)`. No separate HealthHaver event hook is needed.

Client safety (verified in the replica spawn path, `src/EtgMultiplayerMod.cs:2225-2400`): replicas instantiate
real prefabs but disable every `MonoBehaviour` except `tk2dBaseSprite` / `PlayParticleSystemDuringBossIntro` /
`AdditionalBraveLight`, and disable all colliders. `ExplodeOnDeath.OnTrigger`'s body is guarded by
`if (base.enabled)` (`decompiled/ExplodeOnDeath.cs:33`) ⇒ the client body no-ops, no local health events fire,
so clients never enter `Exploder`. The wire is observation-only and `QueueEnemyExplosionVisual` is host-gated.

## C. Attachment / scope strategy (what makes the capture land on the *real* render state)

- `[ThreadStatic] NativeExplosionScope nativeExplosionScope`; the trigger prefix saves the previous scope into
  `__state`, installs a fresh one (identity = enemy guid `N`-format, component index, floor = `hostFloorCounter`,
  generation = `explosionGeneration`, room = `aiActor.ParentRoom.area.basePosition`), and the finalizer restores.
- `ScopeNativeExplosion` wraps the iterator in `ScopedNativeIterator<T>`; `MoveNext` does
  `previous = get(); set(scope); try { inner.MoveNext(); after(scope); } finally { set(previous); }` — i.e. every
  Unity-driven resume re-establishes the scope *outside* the original Harmony prefix (which only sees the factory
  call). `Dispose` also runs under scope; `Reset` throws `NotSupportedException` (never called by Unity).
- Child scopes are created *inside* the `HandleExplosion` postfix, i.e. **after** `Exploder.Explode`'s
  `useDefaultExplosion` redirect (`decompiled/Exploder.cs:19-28`) and **after** `DoDefaultExplosion` dropped
  `ignoreDamageCaps`. The frame therefore carries the data the host actually uses — this is why patching
  `Exploder.Explode` at its call sites would be wrong (pre-resolution, pre-queue).
- Render timing: the `ExplosionManager` queue wait (`decompiled/Exploder.cs:473-483`, stagger
  `c_explosionStaggerDelay = 0.125f` in `decompiled/ExplosionManager.cs:6`) and `usesComprehensiveDelay`
  (`:447-450`) both happen *inside* `HandleExplosion`, so the first `MoveNext` may yield before the effect exists.
  The wrapper's `after` runs only on the MoveNext that spawned the effect, i.e. the frame is emitted in the same
  frame in which the native effect became visible, and only then.
- Captured values that matter: position, `lossyScale`, `transform.eulerAngles.z` (after native
  `rotateEffectToNormal` rotation), `tk2dBaseSprite.HeightOffGround` (after the native ±0.1 randomisation and
  `UpdateZDepth`), and animation fps = `tk2dSpriteAnimator.ClipFps`. The native chain marker calls
  `Play(DefaultClip, 0f, DefaultClip.frames.Length / explosionTimes[j])` (`decompiled/ExplodeOnDeath.cs:78-84`);
  `Play` stores `clipFps = overrideFps > 0f ? overrideFps : clip.fps` (`decompiled/tk2dSpriteAnimator.cs:608-625`),
  so the captured fps **is** the per-marker speed. The presenter replays with `Play(DefaultClip, age, fps, true)`:
  same clip, same speed, correct mid-flight offset, `skipEvents` prevents client-side animation events.
- Warning lifetime: markers are captured on the chain's first `MoveNext`; the host observes their end via the
  `Despawn` prefix (chain consumes one marker per blast at `decompiled/ExplodeOnDeath.cs:104-108` and the
  remainder at `:114-117`) and emits `End { Target = warning sequence }`.
- Transport (verified, not assumed): `0xB5` is floor-scoped by default (`WireProtocol.ScopeOf` fallthrough,
  `src/EtgMultiplayerProtocol.cs:558-567`), the envelope's floor is checked on receive
  (`src/EtgMultiplayerWorld.cs:572-586` ⇒ cross-floor strays are dropped), it is in the world-payload whitelist
  (`src/EtgMultiplayerWorld.cs:334`), in `IsCompletePacket` (`src/EtgMultiplayerMod.cs:5284-5285`), in the urgent
  classifier (`:4632`) and in the dispatch chain (`:5091`). `tests/test_r2_contracts.ps1` invariants
  (run ⇒ whitelist, whitelist ⇒ floor|run) hold for `0xB5`. No `ProtocolRevision` bump is needed — adding types
  inside the same revision is the established `同版追加` pattern in `src/EtgMultiplayerProtocol.cs`.

## D. Traps and required fixes (prioritized)

**P0-1 — the observer must never throw / never alter host gameplay.**
`FlushNativeExplosionSpawns` throws `InvalidOperationException("native explosion frame invalid")` when
`ValidFrame` fails, from inside `ScopedNativeIterator.after`, i.e. inside `MoveNext`. For the first (synchronous)
`MoveNext` the exception unwinds through `StartCoroutine → ExplodeOnDeath.OnTrigger → HealthHaver` death
processing; for later resumes Unity logs it and stops the coroutine. Either way a *capture-side* validation
failure truncates native chain explosions on the host. Fix: `explosionObservationErrors++`, log the first 8,
drop the offending frame (and only it), never throw. Reachability is real, not theoretical: e.g. a tiny
`ChainDuration` makes the marker fps `frames.Length / explosionTimes[j]` exceed `ValidFrame`'s `Fps <= 10000`.

**P0-2 — chain classification must not depend on the enemy component surviving, nor on the marker prefab.**
Current logic in `NativeExplosionIteratorPostfix`:
`bool chain = parent.kind == EnemyExplosionWire.Warning;`
`if (parent.source != null && ReferenceEquals(data, parent.source.LinearChainExplosionData)) chain = true;`
Two failure modes: (a) the enemy is destroyed mid-chain ⇒ `parent.source` is Unity-fake-null, so the reference
test silently stops applying; (b) `ChainTargetSprite == null` ⇒ no markers spawn ⇒ `parent.kind` never becomes
`Warning`. Then chain blasts are sent as `Blast`, and the client resolves `source.explosionData` instead of
`source.LinearChainExplosionData` (`src/EtgMultiplayerEnemyExplosionVisuals.cs` presenter) ⇒ wrong effect and
wrong explosion data for enemies where the two differ (DynaM80's 10 chains / 15 distance case). Fix: add an
explicit `bool chainScope` to `NativeExplosionScope`, set it only in `NativeExplosionChainPostfix` and inherit it
into every child scope; classify with `parent.chainScope || parent.kind == Warning`, keeping the reference test
as a harmless tertiary check. This also makes the marker-dependent path unnecessary.

**P1-3 — `explosionSequence` reset on clear.** `ClearEnemyExplosionVisuals` sets `explosionSequence = 0` while
`Replay.Clear()` resets the receiver's `high`. Symmetric clears are the norm (`ClearEnemies` is called from
`src/EtgMultiplayerFloors.cs:190,304`, `src/EtgMultiplayerHostContinuation.cs:153`,
`src/EtgMultiplayerMenu.cs:1054,1120,1160`, `src/EtgMultiplayerMod.cs:5875,6561,6626`) and a desynced receiver is
additionally protected by the floor envelope gate — but the safety rests on that coincidence. Cheaper invariant:
keep `explosionSequence` monotonic across clears; `Replay.Clear()` alone is sufficient (`Window = 2048` pruning
and `MaxAgeMs = 800` bound memory and time). If the reset is kept, put an explicit epoch/floor token in the frame.

**P1-4 — `source.aiActor` / `ParentRoom` gate can silently skip capture.** `BraveBehaviour.aiActor`
(`decompiled/BraveBehaviour.cs:88-103`) is `cache.aiActor = GetComponent<AIActor>()` with **no parent search**;
`MakeNativeExplosionScope` returns null when it (or `ParentRoom`) is missing. Affected: an `ExplodeOnDeath`
placed on a child part, and a `PreDeath` with `preDeathDelay > 0` whose actor was destroyed before the delayed
`OnTrigger` runs. Vanilla itself always addresses the actor root
(`decompiled/Projectile.cs:2419`, `decompiled/KillOnRoomClear.cs:55`, `decompiled/MineFlayerMineCircle1.cs:96`,
`decompiled/ExplodeInRadius.cs:88`, `decompiled/BombCompanionAppItem.cs:34`, `decompiled/BillsiardStickItem.cs:42`),
so the common case is safe; harden anyway with
`AIActor actor = source.aiActor != null ? source.aiActor : source.GetComponentInParent<AIActor>();`
and fall back to `Dungeon.GetRoomFromPosition(source.transform.position)` for the room.

**P2-5 — component index portability.** Host uses `Array.IndexOf(actor.GetComponentsInChildren<ExplodeOnDeath>(true), source)`
at trigger time; the client re-indexes the *database template* obtained from `EnemyDatabase.GetOrLoadByGuid`.
`Instantiate` preserves hierarchy order, so single-component enemies (the norm) are safe; verify one
multi-component enemy in-game, since the frame carries only the index. (If in doubt, switch the wire to carry
the component's path-free index but validate by comparing the resolved prefab's `explosionData` effect name —
or send the guid of the effect asset; index is cheaper.)

**P2-6 — same-thread unrelated `Exploder.Explode` calls are attributed to the active scope** (children copy the
parent's identity). Window is bounded to `OnTrigger` / chain `MoveNext` stacks, and nested enemy deaths are
already correct because each trigger prefix saves/restores the previous scope. No action unless in-game logs
show bogus kinds. (Do not "fix" this by requiring `parent.source != null` — that would re-break P0-2.)

**P2-7 — presenter copies host `lossyScale` of a pooled instance.** Correct only if the VFX pool root has unit
scale; otherwise the fresh instance gets a distorted scale. If the pool root is not unit, drop the scale
transfer entirely (fresh instance already carries the authored prefab scale).

**P2-8 — no exclusion for host-local-only actors** (Lord of the Jammed / `SuperReaperController`): if such a
prefab ever carries `ExplodeOnDeath`, its blast is broadcast with host-room coordinates and can produce a
spurious VFX on a client whose player happens to be in that room. Add an exclusion there if a run shows it.

**P2-9 — resource whitelist unknowns.** `ExplosionVisualPrefabSafe` is fail-closed (only tk2d* types plus
`SpriteAnimatorKiller` / `ParticleKiller` / `DebrisObject` / `TimedObjectKiller`, and `ExplosionDebrisLauncher`
only when not event-driven; any `SpeculativeRigidbody` rejects). Whether Nitra's `ChainTargetSprite` and
`VFX_Ring_Explosion_001` pass is a data question: the first in-game chain prints
`native explosion visual failed: unreviewed explosion resource … components=<list>` with the exact component
list — extend the whitelist deliberately from that evidence, never by guess. Also note: clients intentionally
receive no explosion SFX (visual-only replay, consistent with the DeathFx comment block).

**P2-10 — room scope for cross-room chains.** Every frame carries the *enemy's* room; a 10–15 unit chain that
crosses a door lets the client room gate drop the far blasts. Cosmetic and rare; mention only.

## E. Verification checklist (host + one client, in-game)

1. Nitra (group A): marker count, positions, per-marker speed, and per-marker `End` on both ends agree.
2. DynaM80_Guy (`c0260c286c8d4538a697c5bf24976ccf`, chains 10 / distance 15): the P0-2 regression case — chain
   blasts must use `LinearChainExplosionData` visuals even though the actor is destroyed mid-chain.
3. A `useDefaultExplosion` enemy (base effect `VFX_Ring_Explosion_001`): frames must carry `DefaultEffect=true`,
   including the chain case when the chain data itself redirects.
4. IceCubeGuy (PreDeath) and LeadMaiden / LeadMaiden_Fridge (DeathAnimTrigger): capture fires for both.
5. A status-frozen death that native still explodes: capture must fire (do not assume suppression).
6. Counters must stay: `explosionObservationErrors == 0` (after P0-1), `explosionSendOverflow == 0`,
   `explosionResourceMissing == 0` (after whitelist completion), no `envelopeFloorRejects` for `0xB5`.

## F. Bottom line

Hook selection, scope plumbing and wire/presenter semantics all match vanilla behavior: capture happens
post-`useDefaultExplosion` resolution and at true render state (post rotation / height / z-depth), the payload
carries effect identity (enemy guid + component index + kind + `DefaultEffect`), never a raw prefab, and clients
never run `Exploder` or restore AI. Required before flight: P0-1 (non-throwing observation) and P0-2 (explicit
chain-scope flag). Recommended: P1-3 (monotonic sequence) and P1-4 (`GetComponentInParent` fallback).
