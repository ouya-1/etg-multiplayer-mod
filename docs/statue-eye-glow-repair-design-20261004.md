# Four BossStatues intro eye red glow — repair design (read-only review, 2026-10-04)

Scope: `multiplayer_mod` only. No source/session edits made by this review; design + anchors only.
Evidence tier: **current runtime** = full-run `build/real-play-20261004-191628-698` (five floors, `result.json`,
`A-fullrun-victory.ok`, `B-fullrun-victory.ok` present; run already finished, game not running). Older docs are
quoted only where marked.

## 1. Root cause (confirmed by current-runtime dumps)

`BossStatuesIntroDoer.PlayIntro` spawns the eye glow at each statue's two `transformPoints` via the single
room-owned `eyeVfx` VFXPool (`decompiled/BossStatuesIntroDoer.cs:191-194`, `keepReferences: true`), and the
native pool destroys those objects in `EndIntro` / `OnBossCard` (`eyeVfx.DestroyAll()`).

That code never runs on a client: `src/EtgMultiplayerBossAssembly.cs` patches `GenericIntroDoer.TriggerSequence`
with `BossAssemblyIntroPrefix`, which returns `false` immediately when `plugin.IsClient` — so `StartIntro` /
`PlayIntro` never execute client-side and the glow can never exist there today. Nothing else in the product
touches the eye pool: `grep 'StatueEye|EyeGlow|eyeVfx' multiplayer_mod/src` → **no matches** (only the
read-only probe in `tests/RealPlayEnemyVisuals.cs` reads it).

The local resource exists identically on both ends, so the fix is transport, not asset work. Current-runtime
rows (`A|B/enemy-visuals/*.json`, kind `statue-eye-resource`, floors 4-5 intro frames):

```
kind: "statue-eye-resource pool=Single group=0 effect=0 attached=True orphaned=False"
path: "VFX_BossStatue_EyeIntro"  collection: "VFX_Enemy_Collection"
sprite: "statue_eye_intro_vfx_001"  spriteId 48  perpendicicular=true  height=0
material: "lit cutout perp"  shader: "Brave/LitTk2dCustomFalloffTiltedCutout"
```

Both ends print the same row ⇒ the client has the same serialized template ⇒ the client can build pure
`tk2dSprite` replicas from its own resource, exactly like `BeholsterCharge` does. `kind:"statue-eye-retained"`
has **zero** rows in the whole run (it can only ever appear on the host, and the probe only samples at PNG
moments), so there is currently no observation of live instances at all.

## 2. The product pattern to copy (already shipped, same shape)

`src/EtgMultiplayerBeholsterCharge.cs` + `src/EtgMultiplayerBeholsterChargeWire.cs`: host periodically observes
**retained pooled sprites** (`pool.ForEach`, never `GetEffect()`, never spawn), streams world-space sprite
records keyed by enemy id, client rebuilds plain `tk2dSprite` objects from its own local template and destroys
them when frames stop (`StaleAfter`) or the sprite ids disappear. That is exactly the eye situation: same
`VFXPool`-retained objects, same "keepReferences is native: never spawn a VFX or drive its animator" rule
(`src/EtgMultiplayerBeholsterCharge.cs:88-92`).

Rejected alternatives:

- **Body material/tint** — the glow is not a body material; it is a separate pooled VFX object (`VFX_Enemy_Collection`),
  so any tint approach changes the wrong thing (explicitly excluded by the reviewer).
- **`BossChildren` 0xAD** — the map is built **once per actor** (`GetBossChildren`, `src/EtgMultiplayerBossChildren.cs:186`)
  and the client rejects any frame whose record count differs (`bool valid = packet[6] == children.parts.Count`, ~`:390`).
  The eye is spawn-time-only geometry on the room-owned pool, not a serialized reference of the statue, so it can
  never enter that cached map; the known host 2 / client 4 divergence (`docs/OMP五项调查主审_2026-10-03.md:22`)
  must not be papered over here.
- **`BossFrame` 0x70** — statues do receive frames only if `healthHaver.HasHealthBar` (`src/EtgMultiplayerBosses.cs:140`,
  filter `!actor.healthHaver.HasHealthBar`). Native `RegisterBossHealthHaver(statue.healthHaver)` at
  `decompiled/BossStatuesIntroDoer.cs:116` suggests they do, but the frame gate `(frame.flags & 9) != 9 ⇒ DestroyBossIntroActors`
  and the 104-byte record make it more invasive than a dedicated 0xB6, and flags would still need per-statue
  glow bits. Use 0xB6.
- **Client-side re-running of the intro doer** — forbidden (native gameplay/camera lifecycle; BossAssembly already
  guarantees clients never run `TriggerSequence`).

## 3. Chosen design: `StatueEyeWire` 0xB6 + polling capture + render-only client

### 3.1 New file `src/EtgMultiplayerStatueEyeWire.cs`

Modeled 1:1 on `BeholsterChargeWire` (same header/record geometry, same `Replay`).

```csharp
public static class StatueEyeWire
{
    public const byte Message = 0xB6;              // next free byte; 0xB5 = EnemyExplosionWire
    public const int HeaderSize = 16;
    public const int RecordSize = 44;              // identical layout to BeholsterChargeWire.Sprite
    public const int MaxSprites = 8;               // 4 statues x 2 transformPoints per pool sample
    public const int MaxOwners = 8;
    public const float SampleInterval = 0.05f;
    public const float StaleAfter = 0.35f;
    public const float EndReplayFor = 0.75f;

    public struct Sprite { public uint Id, Collection; public ushort Frame; public byte Kind, Flags;
        public float X, Y, Z, Angle, ScaleX, ScaleY, Height; public byte R, G, B, A; }
    public struct Frame { public ushort Enemy; public uint Sequence; public Sprite[] Sprites; }

    public static bool ValidFrame(Frame frame);                        // sequence != 0, <= MaxSprites, unique ids != 0,
                                                                       // Collection != 0, Kind <= 1, (Flags & ~7) == 0,
                                                                       // finite bounds (<=10000 / 360 / 16 / 128)
    public static byte[] Encode(Frame frame, byte revision);           // magic@0, Message@4, count@6, revision@7,
                                                                       // Sequence@8, Enemy@12, records at 16 + i*44
    public static bool TryRead(byte[] data, byte revision, out Frame frame);
    public static bool Valid(byte[] data, byte revision);              // TryRead wrapper, used by the validation switch
    public sealed class Replay { Dictionary<ushort, Entry> Entries;
        public bool Accept(Frame frame, float now, bool tombstoned);   // rejects stale sequences (signed delta),
                                                                       // non-finite now, caps at MaxOwners
        public void Remove(ushort id); public void Clear(); }
    public static bool Fresh(float at, float now);                     // finite && now >= at && now - at <= StaleAfter
}
```

`Kind` = transformPoint slot (0/1) captured on the host; it is advisory only (the client uses the wire world
position for placement and may use `Kind` for an optional local anchor check). `Frame` carries no room
coordinates deliberately — the existing charge wire does not either; staleness + enemy id + floor are the gates.

### 3.2 New file `src/EtgMultiplayerStatueEye.cs` (partial `EtgMultiplayerPlugin`)

```csharp
private sealed class StatueEyeSource { public uint id; public byte kind; public tk2dSprite sprite; }
private sealed class StatueEyeOwner { public AIActor actor; public BossStatueController controller;
    public uint nextId; public float sentAt = -1000f, visibleAt = -1000f, scanAt = -1000f;
    public readonly List<StatueEyeSource> sources = new List<StatueEyeSource>(); }
private sealed class StatueEyeView { public AIActor actor; public uint sequence;
    public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
    public tk2dSprite template; public bool templateValid = true;
    public readonly Dictionary<uint, tk2dSpriteCollectionData> collections = new Dictionary<uint, tk2dSpriteCollectionData>(); }

private readonly Dictionary<int, StatueEyeOwner> statueEyeOwners = new Dictionary<int, StatueEyeOwner>();
private readonly Dictionary<int, StatueEyeView> statueEyeViews = new Dictionary<int, StatueEyeView>();
private readonly StatueEyeWire.Replay statueEyeReplay = new StatueEyeWire.Replay();
private uint statueEyeSequence; private float statueEyeTimer; private int statueEyeErrors, statueEyeResourceErrors;

private void ScanStatueEyeOwners();                                   // host: lazily register statue actors
private static void DiscoverStatueEyeSources(StatueEyeOwner owner, VFXPool pool);   // pool.ForEach, parent-attribute
private void SampleStatueEye(int id, StatueEyeOwner owner, bool edge);
private void HandleStatueEye(byte[] packet);                          // client: TryRead + Replay.Accept
private StatueEyeView GetStatueEyeView(int id, AIActor actor);        // + template resolution
private bool ResolveStatueEyeTemplate(StatueEyeView view);            // strict shape check, fail-closed
private bool DrawStatueEye(int id, AIActor actor, StatueEyeWire.Frame frame);
private static void DestroyStatueEyeSprite(tk2dSprite sprite);
private void HideStatueEyeView(int id); private void DestroyStatueEyeView(int id);
private void TickStatueEyeGlow(float dt); private void DropStatueEye(int id); private void ClearStatueEyeGlow();
```

**Host capture (no Harmony hook needed — pure polling, same as `TickBeholsterCharge`'s host branch):**

1. `ScanStatueEyeOwners()` (host only, at most every 0.25 s): resolve the boss room intro
   `GenericIntroDoer intro = FindRoomBossPresentationIntro(player.CurrentRoom)` —
   `src/EtgMultiplayerBossAssembly.cs:451-464`, documented "Presentation metadata is safe to read even when native
   client behaviour is disabled" — then `BossStatuesIntroDoer statues = intro as BossStatuesIntroDoer;`. For each
   `room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All)` actor with `actor.GetComponent<BossStatueController>() != null`,
   register `statueEyeOwners[id]` with `id = EnemyIdForActor(actor)` (`src/EtgMultiplayerMod.cs:2019-2023`; −1 ⇒ skip).
2. `DiscoverStatueEyeSources(owner, statues.eyeVfx)` — `pool.ForEach(go => …)` (exact read-only pattern of
   `src/EtgMultiplayerBeholsterCharge.cs:88-92`): keep `go.GetComponentsInChildren<tk2dSprite>(true)` sprites with
   `go.activeInHierarchy && sprite.renderer != null && sprite.renderer.enabled && sprite.Collection != null`,
   skip outlines, skip already-known, and **attribute to a statue** via
   `sprite.transform.GetComponentInParent<BossStatueController>(true) == owner.controller` (spawn parent is the
   statue's own `transformPoints[i]`; effect is `orphaned=False`, so the parent chain holds — verified resource row).
   `owner.nextId` per owner; hard cap `StatueEyeWire.MaxSprites` per owner.
3. `SampleStatueEye(id, owner, edge)` — mirror of `SampleBeholsterCharge` (`src/EtgMultiplayerBeholsterCharge.cs:102-136`)
   with **one deliberate change**: the "alive" test must **not** include `!actor.IsGone` and the client must **not**
   gate on `state.visible` — during the intro each statue is `aiActor.IsGone = true` on purpose
   (`decompiled/BossStatuesIntroDoer.cs` `Start`), so the shipped charge gate would suppress the glow exactly when
   it must show. Host alive = `owner.actor != null && owner.actor.healthHaver != null && !owner.actor.healthHaiver.IsDead`
   (i.e. healthHaver only). Then drop stale sources, rebuild the record list (Id/Kind/Collection =
   `BossChildrenWire.Key(sprite.Collection.name)`/Frame/Flags `FlipX|FlipY|IsPerpendicular`/X Y Z/Angle/lossyScale/
   HeightOffGround/color), `visibleAt` update, `EndReplayFor` empty-frame tail, sequence++, `Encode` →
   `BroadcastWorldPacket(packet)` (bool result gates `owner.sentAt`), all inside try/catch with a bounded
   `"Statue eye observation failed: "` log (≤8).

Meanwhile the pool empties itself at `EndIntro`/`OnBossCard`; the next samples produce empty frames for
`EndReplayFor`, then stop — no extra lifecycle hook is required, and the wire dies with the intro.

### 3.3 Client rendering (visual-only)

`HandleStatueEye` (dispatch: client only) → `statueEyeReplay.Accept(frame, Time.unscaledTime, IsEnemyTombstoned(frame.Enemy))`.
`TickStatueEyeGlow` client branch iterates `statueEyeReplay.Entries` and gates on: `!sessionStarted || !CanCreateEnemyDummies()` → hide all;
`!IsEnemyTombstoned(pair.Key) && StatueEyeWire.Fresh(pair.Value.At, Time.unscaledTime) &&
enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor && state.actor != null &&
state.actor.gameObject.activeInHierarchy` → `DrawStatueEye` else `DestroyStatueEyeView`. (`state.visible` / `IsGone`
are intentionally **not** in the gate; the residual is a ≤0.35 s ghost view after the host stops, killed by `Fresh`.)

`ResolveStatueEyeTemplate` (per view, cached): `BossStatuesIntroDoer doer = FindRoomBossPresentationIntro(player.CurrentRoom)
as BossStatuesIntroDoer; VFXPool pool = doer == null ? null : doer.eyeVfx;` then the same strict shape check as
`GetChargeTemplate` (`src/EtgMultiplayerBeholsterCharge.cs:158-185`): `pool.effects != null && Length == 1 &&
effects[0] != null && effects[0].effects != null && Length == 1 && effects[0].effects[0] != null &&
effects[0].effects[0].effect != null`, and the prefab must contain exactly one `tk2dBaseSprite` that `is tk2dSprite`
with a renderer; collect its `Collection` (+ animator library clip frames if any) keyed by `BossChildrenWire.Key`.
Fail ⇒ `templateValid = false`, no draw, bounded `"Statue eye resource rejected enemy="` (≤8). No `GetEffect()`,
no `Instantiate`, no spawn on the client.

`DrawStatueEye` mirrors `DrawBeholsterCharge` (`:186-266`): per record resolve collection, require
`collection.spriteDefinitions != null && part.Frame < spriteDefinitions.Length && definition != null &&
!statueEyeCreatesCollider(definition)` (same `Physics2D + ColliderType.Box` check as
`ChargeCreatesCollider`), else hide + count; lazily create `new GameObject("EtgmStatueEye_" + id + "_" + part.Id)`,
`AddComponent<tk2dSprite>()`, copy `layer`/`usesOverrideMaterial`/`sharedMaterial`/`ignoresTiltworldDepth = true`,
apply `SetSprite`, `position = (X,Y,Z)`, `rotation = Euler(0,0,Angle)`, `localScale = (ScaleX,ScaleY,1)`,
`HeightOffGround`, flips, `IsPerpendicular`, `color = Color32(R,G,B,A)`,
`sprite.UpdateZDepthAttached(Z + Height, Y, IsPerpendicular)`, `renderer.enabled = true`, then destroy ids that
left the frame.

### 3.4 Exact insertion points (7 one-line edits, no other file changed)

| # | File:anchor | Edit |
|---|---|---|
| 1 | `src/EtgMultiplayerMod.cs:1509` (`TickBeholsterCharge(dt);`) | add `TickStatueEyeGlow(dt);` beside it (combat tick, after `TickDaggerReticles`, before `TickEnemyExplosionVisuals`) |
| 2 | `src/EtgMultiplayerMod.cs:3816` (`ClearBeholsterCharge();`) | add `ClearStatueEyeGlow();` (reset/teardown block) |
| 3 | `src/EtgMultiplayerMod.cs:4631` (`IsBudgetExemptDatagram`) | add `\|\| type == StatueEyeWire.Message` |
| 4 | `src/EtgMultiplayerMod.cs:5092` (dispatch chain) | add `else if (type == StatueEyeWire.Message) { if (IsClient) HandleStatueEye(data); }` |
| 5 | `src/EtgMultiplayerMod.cs:5286-5287` (validation switch) | add `case StatueEyeWire.Message: return StatueEyeWire.Valid(data, ProtocolRevision);` |
| 6 | `src/EtgMultiplayerWorld.cs:334` (world allow-list) | add `\|\| type == StatueEyeWire.Message` |
| 7 | `src/EtgMultiplayerTransportPolicy.cs:325` (`Row(0xB5, …)`) | add `Row(0xB6, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited),   // StatueEyeWire.Message` |

No policy row ⇒ the send-boundary rejects the opcode (`src/EtgMultiplayerMod.cs:6026-6032`, `SEND REJECTED type=0x…`),
so row #7 is mandatory, not cosmetic. No new Harmony hook, no changes to `BossChildren`, `Bosses`, `EnemyVisuals`,
`VFXPool` or any decompiled behaviour.

### 3.5 Tests/probe (test-side only, matching repo conventions)

- `tests/StatueEyeWireTests.cs` + `test_statue_eye_wire.ps1`: Encode/TryRead round-trip; rejects (magic, revision,
  `count > MaxSprites`, non-zero trailing bytes, `(Flags & ~7) != 0`, `Kind > 1`, duplicate ids, Sequence == 0,
  non-finite X); `Replay.Accept` stale-sequence and `Fresh` staleness, tombstone rejection; mutation tests in the
  style of `tests/test_boss_child_coverage.ps1`.
- `tests/RealPlayEnemyVisuals.cs` (probe): add client rows `kind = "statue-eye-replica"` for live `EtgmStatueEye_*`
  objects (path, sprite, position, renderer), and keep host `statue-eye-retained` rows (they will finally be
  non-empty during the intro). No product behaviour dependency.

## 4. Acceptance observations (live run, no game manipulation by this review)

1. Host dumps during the intro (`fullrun-presentation-*-intro.png.json`) show `statue-eye-retained` rows:
   4 statues × 2 sprites = 8, sprite `statue_eye_intro_vfx_001`, at each statue's two `transformPoints`.
2. Client dumps at the same moments show 8 `statue-eye-replica` rows whose positions match the host rows within
   ≤1 frame of statue motion (float/slam), sprite id 48.
3. Post-intro frames (`fullrun-boss-4-stage-*` after slam) show **no** replica rows and no host sends (pool empty;
   `EndReplayFor` tail elapsed), i.e. cleanup at `EndIntro`/`OnBossCard`.
4. No `Statue eye resource rejected` beyond the ≤8 bound; no `SEND REJECTED type=0xB6`; no frame-count/stutter
   regression in `stutter-summary.csv` for either role.
5. R1 four-window screenshots at the intro moment show the red eye glow on **both** host and client; R3 stutter
   numbers unchanged.
6. Room/session transitions: leaving the floor or dying clears all views (`ClearStatueEyeGlow`), and a replay of
   the boss on a later floor shows no stale glow.

## 5. Risks

- **Gate trap (highest risk)**: copying the charge client gate verbatim (`state.visible && !isGone`) hides exactly
  the intro window. Documented above; must be removed in the eye path and commented.
- **Ownership attribution**: if a future asset makes the eye effects `orphaned=True`, `GetComponentInParent` cannot
  attribute them to a statue ⇒ sprite skipped (fail-closed, bounded log) rather than mis-attributed. Today's row
  says `orphaned=False`, so the parent chain (`transformPoints[i]` → statue) holds.
- **Pool reuse**: pooled objects can be recycled by `SpawnManager`; `activeInHierarchy`/`renderer.enabled` filters
  drop stale references on both ends (same rule as charge). `VFXComplex` only tracks `keepReferences && !persistsOnDeath`
  objects and `DestroyAll` reparents before despawn, so the sampler stops seeing them after `DestroyAll`.
- **Traffic**: 4 owners × 20 Hz × ~120 B ≈ 8–10 KB/s in the worst intro seconds (State channel, budget-exempt).
  `SampleInterval` can be raised to 0.1 s if the budget is a concern; positions would step at 10 Hz during the slow
  float/slam only.
- **Duplicate representation**: if a `BossChildren` map for a statue is built *after* the eye spawns, the same glow
  sprite may also appear as a `mirrored-boss-child` record. Cosmetic double-draw at identical positions only; the
  eye wire is position-authoritative and the two namespaces never collide (`EtgmStatueEye_*` vs `EtgmBossChild_*`).
- **Not the same bug**: the "statue eyes fire lasers in combat, host sees them" item
  (`docs/session-goal-01a105d3.md:28`) is a separate effect with damage authority and must not be conflated with
  this intro glow.

## 6. Current-runtime vs old evidence

- Current (this design's basis): `build/real-play-20261004-191628-698/{A,B}/enemy-visuals/*.json` resource rows for
  `VFX_BossStatue_EyeIntro` on both ends; B intro dumps showing only `mirrored-boss-child` replicas for statues
  (no native `BossStatues(Clone)` rows on the client); the run's `result.json`/victory markers; the absence of any
  `statue-eye-retained` row anywhere.
- Old (context only, not load-bearing): `docs/OMP五项调查主审_2026-10-03.md` (2/4 boss-children count gate, flash
  sequence compare, root-bank capture), `docs/resume-20261004-ending-walk.md:161-170` (points at this exact gap),
  `docs/4p-sync-and-rulings-master-2026-09-19.md:1644-1647` and `docs/etg-boss-detailed-catalog-2026-09-23.md:352-363`
  (Kill Pillars per-pillar mechanics). None of these were re-measured in this review.
