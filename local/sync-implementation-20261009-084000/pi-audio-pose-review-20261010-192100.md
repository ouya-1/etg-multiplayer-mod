# Spatial authored-audio pose: read-only implementation review

- **Review:** 2026-10-10, starting from the published-V44/protocol-127 task description; current source declares revision 127 at `src/EtgMultiplayerProtocol.cs:490-495`.
- **Workspace root for every relative file:line below:** `G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`.
- **Owned artifact:** `local/sync-implementation-20261009-084000/pi-audio-pose-review-20261010-192100.md`.
- **Scope:** the five current authored-audio product files, the local decompiled native wrappers, and narrowly related current fixtures. Read the sole-ledger `goal-continuation-v43-20261010-162936.txt` and applicable AGENTS; used CodeGraph before current-source investigation. CodeGraph did not locate the newer audio implementation, so those files were read directly after exploration. No stopped study was opened, no index was rebuilt, and no game, Sandbox, deployment, worker, build, or test run was started.

## Executive assessment

The current pipeline freezes and sends emitter transform position, but native `AkGameObj` can submit a rotated offset and non-default forward/up, so adding orientation only at playback would not repair the capture contract. A safer next patch would transport **an immutable, explicitly known native-command-space pose**, observed from successful native setter calls and bound to the authored event immediately before its native PostEvent boundary, rather than recomputing getters or assuming a query is a queue fence. First-use bootstrap, overlapping native calls, asynchronous engine processing, and late-join/live-playing reconciliation remain explicit uncertainty or unsupported boundaries; this review is not a product-completion or audible-parity finding.

**Evidence labels:** **E** = directly visible in inspected source; **I** = consequence inferred from that source, not executed here; **P** = proposed next-patch policy; **U** = not established by the inspected managed/decompiled evidence.

## 1. Findings that should drive the patch

| Priority | Finding and exact evidence | Consequence |
|---|---|---|
| High | **E:** `src/EtgMultiplayerAuthoredAudioCapture.cs:170-178` reads `emitter.transform.position` before the native call; `src/EtgMultiplayerAuthoredAudioTransport.cs:209-214` repeats that transform sampling for lifecycle updates. | **I:** Neither value necessarily equals the last pose actually submitted to Wwise. Offset, static objects, disabled updates, manual setters, and update ordering invalidate that equivalence. |
| High | **E:** `src/EtgMultiplayerAuthoredAudioDelivery.cs:14-22,32-36,59-63` carries only XYZ; `src/EtgMultiplayerAuthoredAudioPlayback.cs:137-140` submits `(X,Y,Y)` and fixed front `(0,0,1)`, top `(0,1,0)`. | **I:** Offset-adjusted X/Y and all orientation are lost. Replacing only the capture XYZ with `AkGameObj.GetPosition()` still misses lifecycle/orientation, static timing, and subclass behavior. |
| High | **E:** `decompiled/AkSoundEngine.cs:1037-1043` auto-registers through `PreGameObjectAPICall` inside the selected PostEvent overload, before its P/Invoke. | **I:** A pose snapshot at the current wrapper entry is too early for an active emitter whose first post adds `AkGameObj`; a snapshot after the whole PostEvent returns is too late if callbacks changed it. |
| High | **E:** `decompiled/AkSoundEngine.cs:2156-2159` is only `CSharp_GetPosition(GetAkGameObjectID(...), AkTransform.getCPtr(...))`. | **U:** No synchronization/fence or command-visibility semantics are established. A successful query must not silently stand for the newest accepted Set command or the pose used by an already-entered event. |
| Medium | **E:** `src/EtgMultiplayerAuthoredAudioTransport.cs:126-129` scans lifecycle before draining the event journal, and before the `authoredAudioPostsInFlight == 0` gate. | **I:** A newer lifecycle pose can be handed off before an older buffered event pose, including during reentrant native posting. The spatial patch should define an ordering barrier, not merely add six floats. |
| Medium | **E:** `decompiled/AkGameObj.cs:55-56` marks registered before checking native success; `decompiled/AkGameObj.cs:122-125` stores its update cache before calling the native setter. | **I:** Neither `isRegistered` nor `m_posData` is proof of a successful native registration/pose. A new capture cache must not inherit that assumption. |

## 2. Exact native event, registration, and position path

### 2.1 Which authored call is intercepted

**E:** `src/EtgMultiplayerAuthoredAudioCapture.cs:60-61,75-102,104-139` selects the exact static `uint AkSoundEngine.PostEvent(string, GameObject)` method, requires one matching call in each selected method body, and replaces that call with `PostAuthoredAudio`, adding original source and site arguments. The four sites are:

1. `tk2dSpriteAnimator.ProcessEvents`: event call at `decompiled/tk2dSpriteAnimator.cs:1023-1025`.
2. `tk2dSpriteAnimator.WarpClipToLocalTime`: event call at `decompiled/tk2dSpriteAnimator.cs:959-961`.
3. `AIActor.HandleAnimationEvent`: matching tag entries call on `base.gameObject`, gated by `GameManager.AUDIO_ENABLED`, at `decompiled/AIActor.cs:2155-2166`.
4. `AudioAnimatorListener.HandleAnimationEvent`: matching tag entries call on `base.gameObject`, at `decompiled/AudioAnimatorListener.cs:17-26`.

**E:** The animator uses `AudioBaseObject`, not necessarily the source object's transform. Its getter defaults to a PlayerController parent or the animator's own GameObject, and its setter permits an explicit custom/shared emitter: `decompiled/tk2dSpriteAnimator.cs:232-252`. **P:** Resolve native pose for the exact emitter argument, while retaining source/roster authority separately; do not substitute the enemy's root position for custom-emitter pose.

**E:** `src/EtgMultiplayerAuthoredAudioCapture.cs:160-197` captures owner/lease state, reserves invocation ordering, then invokes the original native overload once at line 189, observes the return, and cancels an unfinished reservation in `finally`. The intentional client quarantine early-return at `src/EtgMultiplayerAuthoredAudioCapture.cs:163-164` is an existing exception to “always call native”; this review does not propose changing it.

### 2.2 Selected native overload

The native managed path is exactly:

```text
PostEvent(string, GameObject)                         decompiled/AkSoundEngine.cs:1037
  GetAkGameObjectID(gameObject)                      decompiled/AkSoundEngine.cs:1039
  PreGameObjectAPICall(gameObject, id)                decompiled/AkSoundEngine.cs:1040
    PreGameObjectAPICallUserHook                     decompiled/AkSoundEngine.cs:2700-2703
      if !registered-list.Contains(id) && initialized
        AutoRegister                                decompiled/AkSoundEngine.cs:2717-2723
  CSharp_PostEvent__SWIG_11(eventName, id)            decompiled/AkSoundEngine.cs:1041
  AkCallbackManager.SetLastAddedPlayingID(result)    decompiled/AkSoundEngine.cs:1042
  return result                                     decompiled/AkSoundEngine.cs:1043
```

**E:** `GetAkGameObjectID` delegates to `gameObjectHash`; its default helper maps a live GameObject to `GetInstanceID()` and null to `-1` cast to ulong: `decompiled/AkSoundEngine.cs:2654-2662`. **P:** A pose cache keyed only by a numerical instance/native ID is insufficient for pooling, destroyed references, registration turnover, or a changed hash function; retain exact object/lease and registration-generation identity.

### 2.3 Auto-registration is conditional, not a position refresh on every post

- **E:** Null or inactive emitter: `AutoRegister` creates `AutoObject`; active emitter without an `AkGameObj`: adds that component; active emitter already possessing an `AkGameObj`: no action in this method (`decompiled/AkSoundEngine.cs:2705-2715`).
- **E:** `AutoObject` registers a name, does **not** call `SetObjectPosition`, and unregisters in its finalizer (`decompiled/AkSoundEngine.cs:10-23`). Current product lease capture rejects null/inactive emitters at `src/EtgMultiplayerAuthoredAudioCapture.cs:215`, while leaving the native post path intact.
- **E:** `AkGameObj.Awake` allocates dynamic position data only when non-static, calls `Register`, returns on a non-success result, then invokes `SetObjectPosition(gameObject, GetPosition(), GetForward(), GetUpward())`, initializes environment and listeners (`decompiled/AkGameObj.cs:59-81`). **U:** Actual Unity component-awakening timing is not executed in this review; the managed code identifies the expected active-add initialization path, not runtime proof that every unusual Unity lifecycle state follows it synchronously.
- **E:** `AkGameObj.Register()` sets `isRegistered = true` before calling the named registration overload (`decompiled/AkGameObj.cs:49-57`). In contrast, the wrapper's `RegisteredGameObjects` set is updated only on `AK_Success` (`decompiled/AkSoundEngine.cs:2664-2685,2725-2738`). An existing component whose first registration failed is not automatically repaired by the active-object AutoRegister branch.
- **E:** A successful explicit `AkSoundEngine.RegisterGameObj` updates that registered set but adds no `AkGameObj` or pose (`decompiled/AkSoundEngine.cs:2664-2678`). Consequently, an explicitly registered, component-free emitter also bypasses auto-position initialization on PostEvent.

**P:** Do not “fix” bootstrap by forcing `AddComponent`, `Register`, `Awake`, `Update`, `PreGameObjectAPICall`, `SetObjectPosition`, or `RenderAudio` from capture. That changes host/native side effects and still does not establish the original event's pose.

## 3. Native pose semantics, including static and subclass behavior

### 3.1 Position and orientation are three different vectors

**E:** `decompiled/AkGameObj.cs:130-153` defines:

```text
p0 = transform.position
q  = transform.rotation
p  = m_positionOffsetData != null ? p0 + q * positionOffset : p0
native position = p.WithZ(p.y)
native front    = GetForward()  // virtual; base returns transform.forward
native top      = GetUpward()   // virtual; base returns transform.up
```

Important consequences (**I**, arithmetic examples, not executed tests):

- At `p0=(10,20,99)`, identity rotation, offset `(2,3,4)`, submitted position is `(12,23,23)`, not `(10,20,20)` and not `(12,23,103)`.
- Rotate that emitter +90 degrees about world Z: rotated offset is `(-3,2,4)`, position becomes `(7,22,22)`, base front stays `(0,0,1)`, and base top becomes `(-1,0,0)`. This catches a top-only orientation loss even when front is unchanged.
- Rotation is applied **before** replacing Z. Thus an offset's original Z can contribute to final X/Y under other rotations; dropping offset Z before rotation is wrong.
- The code uses world rotation times offset, **not** `TransformPoint`, local position, or lossyScale. Parent rotation/translation matter through world transform values; nonuniform scale is not applied to the offset by this expression.
- Front/top are **not** run through `WithZ(y)`. Applying the position projection to orientation would change the native basis.
- `m_positionOffsetData.positionOffset` is the used field. The separate serialized `m_posOffsetData` is declared but not read by the shown pose methods (`decompiled/AkGameObj.cs:23-28,130-143`). `KeepMe` is not a pose-enable switch in the shown getter (`decompiled/AkGameObjPositionOffsetData.cs:7-14`).

### 3.2 Static/dynamic state is about submissions, not whether a transform can move

- **E:** Static objects do not allocate `m_posData` in Awake; `OnEnable` sets `enabled = !isStaticObject`; Update submits only under `!isStaticObject`; `CheckStaticStatus` is empty (`decompiled/AkGameObj.cs:61-64,83-90,109-127`). **I:** Moving a static object's transform later does not, on this normal path, move its native audio pose. Sampling current transform/getters would incorrectly move the remote emitter.
- **E:** Dynamic Update reads position/front/top, compares all three with its cache using the native source's Vector3 equality operators (not the transport's exact scalar comparisons), stores all three, then calls the setter (`decompiled/AkGameObj.cs:115-125`). **I:** A rotation-only change can be a legitimate native submission even with unchanged position. Conversely, a transform change before its native Update has not yet become a submitted pose.
- **E:** Awake does not initialize the three cached vectors from the values it submits; `AkGameObjPositionData` has plain vector fields (`decompiled/AkGameObj.cs:63,70`; `decompiled/AkGameObjPositionData.cs:3-9`). **I:** Cache contents must not be used as an authoritative success record or assumed to equal the initial submitted pose.
- **E:** The native component ignores SetObjectPosition's result in Awake/Update (`decompiled/AkGameObj.cs:70,125`). **I:** A failed setter can leave the native engine on an earlier pose while the component's managed cache has already advanced, suppressing an automatic retry until values change again.

### 3.3 Subclasses and other setters

- **E:** `GetPosition()` is nonvirtual; `GetForward()` and `GetUpward()` are virtual (`decompiled/AkGameObj.cs:130,145,150`). A subclass may override orientation with something other than transform axes. Hiding `GetPosition` with `new` is not an override of the base getter invoked by base methods.
- **I:** Calling virtual getters a second time in instrumentation can cause extra side effects, throw, or yield a different result. Observe the values the native path actually passed; do not rerun the getters to manufacture an oracle. A subclass may also implement its own update path; observation at the setter boundary covers submitted values without predicting Unity message dispatch.
- **E:** Bounded source searches found no `: AkGameObj` subclass or `GetForward`/`GetUpward` override in the inspected decompiled tree. **U:** This is not proof about all installed mods, resource configurations, or future subclasses.
- **E:** The scalar, Transform, and Vector3 setters each call `CSharp_SetObjectPosition` directly, with no automatic registration or projection (`decompiled/AkSoundEngine.cs:2529-2532,2688-2698`). Manual scalar setters already appear at `decompiled/MinorBreakable.cs:548,669`; this does not establish that every such emitter is admitted by the authored-audio path.
- **P:** Observe all three setter forms or their shared scalar P/Invoke boundary; do not assume every input has `Z == Y`. `SetMultiplePositions` has separate overloads (`decompiled/AkSoundEngine.cs:1336-1353`) and is outside a single-pose contract. If used for a tracked emitter, mark single-pose evidence unsupported/unknown instead of retaining a misleading single-position cache.

## 4. GetPosition versus observing Set commands

| Candidate source | What it establishes | Why it is insufficient by itself |
|---|---|---|
| `transform.position/forward/up` | Current Unity transform values. | No offset/override; may be ahead of native Update; static native pose can differ permanently. |
| `AkGameObj.GetPosition/GetForward/GetUpward` | Values a fresh getter evaluation would produce. | Not proof of a submission or success; reexecutes virtual methods; static and previous-update timing still wrong. |
| `AkSoundEngine.GetPosition(GameObject, AkTransform)` | **E:** an engine query result, if the native result is success (`decompiled/AkSoundEngine.cs:2156-2159`). | **U:** Which queued commands are visible is not specified here. It performs no AutoRegister, and failure/default output cannot serve as first-use pose. A post-return query can see callback-induced later state. |
| Observed setter arguments with result/order tracking | The exact position/front/top passed on the local managed native-call path and whether that call reported success. | Must track registration generation, pending calls, callback overlap, unobserved pre-hook history, direct bypasses and engine resets. Native processing/audibility still not proved. |

**P — recommended next-patch contract:** replicate the latest **unambiguous successful managed native-position submission**, frozen at an event boundary after that PostEvent's registration hook and immediately before `CSharp_PostEvent__SWIG_11`. Name this a **command-space pose contract**, not “the Wwise rendered pose.” This preserves meaningful evidence while keeping asynchronous engine guarantees out of the claim.

**P — narrow hook placement:** retain the existing authored source wrapper and its authority/sequence reservations. Associate a guarded, nested invocation context with that selected call, then add an observation-only hook at the exact native boundary in `decompiled/AkSoundEngine.cs:1041` (a validated Harmony transpiler is one implementation option). The hook should affect only the active authored-capture context, should preserve the existing stack/labels/exception regions, and should not post, register, update, or query again. Validate the exact overload and single P/Invoke match against local native IL before relying on the hook. Calls outside the selected source path remain native calls, not new authored authority.

### Bootstrap must have an Unknown state

1. **Known history:** if the observer has an unambiguous accepted setter for the current registration generation, copy its nine floats.
2. **First active auto-registration:** allow the original native path to initialize; if it produces a successful observed setter before the event boundary, that is usable. Do not snapshot a fabricated default earlier at wrapper entry.
3. **Preexisting static/component-free registration or missed pre-hook history:** no known setter means **Unknown**, even if Unity getters look plausible. Keep native posting unchanged; withhold strict remote-pose delivery, expose a reason/baseline-needed condition, and wait for trustworthy evidence. Do not claim this conservative choice gives universal event coverage.
4. **Optional query policy:** a query can provide a separately labelled diagnostic/bootstrap snapshot, but it must not silently upgrade to “latest accepted command.” Allowing it for strict delivery requires additional native timing evidence or an explicitly weaker product contract. No such guarantee was proved in this review.
5. **Query ownership if implemented:** `new AkTransform()` allocates native storage and `Dispose()` releases it; `Position/OrientationFront/OrientationTop` return non-owning native vector wrappers (`decompiled/AkTransform.cs:15-18,36-49,53-66`). Read only after success, copy all scalar values before disposal, do not journal pointers, and do not share a mutable query buffer across reentrant calls.

**U:** The native imports declare `CSharp_GetPosition` and `CSharp_SetObjectPosition` (`decompiled/AkSoundEnginePINVOKE.cs:2120,2939`), but their engine implementation/queue rules are not established by those declarations. `AkSoundEngineController.LateUpdate` calls PostCallbacks then RenderAudio (`decompiled/AkSoundEngineController.cs:70-74`); that observation alone is not a readback fence. Do not introduce manual RenderAudio or a guessed frame delay as a proven synchronization fix.

## 5. Submission order, return order, and failure/reentry

### 5.1 A postfix-only last-pose dictionary is unsafe

**Counterexample (P test trace):** Set A enters with pose A; its native call reenters Set B; B succeeds and returns; A then succeeds and returns. A naive setter postfix writes B and then overwrites it with A, even though B is the later **managed call entry**. If A fails, a cache that recorded on entry without undo/uncertainty handling also invents a successful pose.

**P:** Assign a monotonic local ordinal and snapshot exact scalar arguments at the chosen native-call entry, reserve a pending record, and resolve it on success/failure/throw. Never infer ordering from postfix return order and never allow a late outer completion to overwrite a later confirmed ordinal. Use a per-call state/stack, not a single global “current emitter/current pose” scratch value.

**U:** Even entry ordinals prove managed invocation order, not necessarily native enqueue order when the engine itself reenters before it enqueues an outer command. Therefore the conservative strict policy is: **events crossing a same-emitter pending/overlapping Set interval are Unknown; a reentrant interval remains ambiguous until a subsequent unambiguous successful setter re-establishes pose.** Do not fill such an event later with whatever value happens to be latest after return. A future native ordering proof could relax that refusal; this report supplies no such proof.

**P:** Keep observation scoped to the supported main-thread path; off-thread or unsupported setter paths invalidate confidence rather than racing Unity lookups. Track exact emitter reference, emitter lease, native registration generation and session scope. Successful register/unregister, destruction, native reset/termination, and unsupported multi-position transitions must fence stale evidence. Registration callbacks can themselves reenter: generation changes must also be tracked around the native-call boundary, not blindly applied by late return order.

### 5.2 Preserve existing event and playback guarantees

- **E:** Event capture reserves a sequence before the native post and cancels in `finally` (`src/EtgMultiplayerAuthoredAudioCapture.cs:180-197`). Journal entries reserve/complete/cancel without letting a later completion pass an unresolved head (`src/EtgMultiplayerAuthoredAudioJournal.cs:29-80`); capacity is 1024 (`src/EtgMultiplayerAuthoredAudioJournal.cs:10`). **P:** Freeze the event pose into its own value record, and keep old reservations unable to mutate a new scope after reset.
- **E:** Current emitter attachment and transform reads catch exceptions (`src/EtgMultiplayerAuthoredAudioCapture.cs:172-178,210-223`), but the entire origin/owner/journal/observation wrapper is not universally exception-contained (`src/EtgMultiplayerAuthoredAudioCapture.cs:165-197,282-309`). **P:** New pose instrumentation failures must not prevent the original native post or replace its result/exception; unknown pose is preferable. Do not describe existing capture as universally fail-open.
- **E:** Capture records `playingId` without rejecting zero (`src/EtgMultiplayerAuthoredAudioCapture.cs:282-309`). **P:** Do not equate that record, or an ACK, with audibility. A spatial patch should not silently add a new “only nonzero posts” policy without separate agreement.
- **E:** Receiver ACKs certify storage, not execution (`src/EtgMultiplayerAuthoredAudioDelivery.cs:114,210-240`). Sender retries immutable cloned bytes, bounded to 64 outstanding/span entries, at 0.25 seconds (`src/EtgMultiplayerAuthoredAudioDelivery.cs:117-194`). Preserve these meanings when expanding pose bytes.
- **E:** Playback registers, applies position, checks current scope, retires the frame, then enters PostEvent (`src/EtgMultiplayerAuthoredAudioPlayback.cs:105-147`). A failed setter leaves the head for retry; once PostEvent is entered, a throw or zero result must not cause blind replay. **P:** Apply all nine pose floats before retirement/PostEvent; Position remains non-posting and End remains cleanup-only.
- **E:** Playback guards busy/cleaning and checks scope after native work; cleanup stops then unregisters and retains uncertain/failed cleanup (`src/EtgMultiplayerAuthoredAudioPlayback.cs:26-79,81-87,150-169`). Preserve those fences. Do not attach a normal dynamic `AkGameObj` to a playback-only emitter that could later overwrite the explicitly replicated pose.

### 5.3 Lifecycle ordering needs an explicit barrier

**I, source-derived trace:** an emitter already has an accepted event at pose P0; another event is captured at P1 but remains in the journal; it moves to P2 before the host tick. `src/EtgMultiplayerAuthoredAudioTransport.cs:126-176,193-228` can enqueue Position(P2) first, then Event(P1), then Position(P2) on the next scan after the tracked frame was overwritten by Event(P1). This is not fixed by extending the frame with orientation.

**P:** Keep termination handling available to free old identities, but enqueue a sampled/latest Position only after all earlier events for that identity have transferred to every required peer, with no relevant post/set capture in flight. Merely moving the lifecycle loop after the 32-event drain is insufficient when a backlog exceeds that budget. A simple conservative first implementation may use a global pending-event barrier for Position; a more selective implementation needs per-identity pending counts/order tokens. Preserve End-before-new-incarnation behavior and never mutate already-enqueued retry bytes to the newest pose.

**E:** Current lifecycle scans up to 32 per peer and sends up to 8 packets per tick; per-peer emitters are bounded to 128, owner/emitter identities to 2048, and peers to 3 (`src/EtgMultiplayerAuthoredAudioTransport.cs:9,179-180,193-197`; `src/EtgMultiplayerAuthoredAudioPlayback.cs:9`). **P:** New native-pose tracking must also be bounded and must fail explicitly at capacity rather than evicting a still-referenced pose or allocating an unbounded history. End uses its last valid frozen pose/identity and must remain possible even after the current transform/getter/query becomes invalid.

## 6. Proposed data contract and concrete edit surfaces (not implemented)

### 6.1 Contract

**P:** Introduce a by-value `AuthoredAudioPose` with:

```text
float X, Y, Z                 // EXACT native-command position, already projected if the host did so
float FrontX, FrontY, FrontZ  // EXACT submitted front vector; no position projection
float TopX, TopY, TopZ        // EXACT submitted top vector; no position projection
ulong PoseSerial             // nonzero accepted-command ordinal, not time and not an event sequence
```

Keep local-only confidence, pending/ambiguous state, source-kind/reason, native-registration generation, and exact reference/lease ownership alongside this value. **Only Known/unambiguous poses may enter the strict delivery path.** No transform, AkTransform, AkVector, GameObject, or mutable native buffer belongs in immutable wire payload state.

The emitter identity must include registration generation, either by incorporating that generation in local emitter-key allocation or by renewing the logical emitter incarnation. Existing source ownership and `(owner lease, emitter lease)` separation stays intact (`src/EtgMultiplayerAuthoredAudioTransport.cs:24-39,232-256`). A successful native re-registration must not inherit old native-pose confidence just because the Unity object and pool lease happen to be unchanged.

### 6.2 One feasible wire layout

**P, not a published allocation:** use the next coordinated unused protocol revision (128 is the candidate after the inspected 127). Do **not** reinterpret old revision-127 XYZ bytes silently.

| Bytes | Proposed meaning |
|---|---|
| 0..79 | Existing header and identity/text lengths; XYZ at 68/72/76 now explicitly native-command-space, not raw Unity transform coordinates. |
| 80/84/88 | FrontX/FrontY/FrontZ as float32. |
| 92/96/100 | TopX/TopY/TopZ as float32. |
| 104..111 | PoseSerial as uint64. |
| 112 onward | Existing strict UTF-16LE GUID then event name. |

Open/ACK stay 32 bytes. Event/Position/End can share a 112-byte header; End carries the last valid pose and serial rather than querying a dead emitter. Maximum payload is `112 + 2*(256+256) = 1136` bytes, below `WireProtocol.MaxInnerPayload = 1200 - 36 = 1164` (`src/EtgMultiplayerProtocol.cs:492-495`). The current 80-byte header and string checks are at `src/EtgMultiplayerAuthoredAudioDelivery.cs:11,26-36,38-65,69-102`.

**P validation policy:** preserve exact length, reserved-byte, kind, identity, sequence and strict text checks; require nonzero PoseSerial and all nine floats finite. For a deliberately bounded standard-orientation contract, also require unit front/top and orthogonality within an explicitly documented tolerance, for example `abs(lengthSquared-1) <= 0.001` and `abs(dot(front,top)) <= 0.001`, computed in double precision. That tolerance is a proposed product rule, **not** an inferred Wwise native tolerance; subclasses outside it are explicit refusals, not silently normalized. If broader native-vector compatibility is desired, establish and test that rule before broadening it. Never silently replace bad orientation with fixed axes.

### 6.3 Edit surfaces for the implementer

- `src/EtgMultiplayerAuthoredAudioCapture.cs:15-30,48-58,160-197,282-309`: replace the raw-position/known fields with a frozen pose/confidence binding, while preserving source authority, native return/exception behavior and invocation order. Add validated observation hooks only with explicit install/readiness failure behavior.
- `src/EtgMultiplayerAuthoredAudioJournal.cs:29-93`: retain generic reservation order and immutability; do not turn it into a shared mutable “latest pose” slot.
- `src/EtgMultiplayerAuthoredAudioDelivery.cs:11-105`: versioned layout, full-pose validation/encode/decode and exact duplicate equality. Byte conflicts differing only in orientation or serial must still be rejected without ACK.
- `src/EtgMultiplayerAuthoredAudioTransport.cs:18-39,126-176,193-256`: registration-aware identity, ordering barrier, full-pose/serial change detection and last-valid End data. Pose updates should follow actual accepted native setter changes, not Unity changes without submissions.
- `src/EtgMultiplayerAuthoredAudioPlayback.cs:137-146`: submit `(X,Y,Z,FrontX,FrontY,FrontZ,TopX,TopY,TopZ)` verbatim; remove the second Y-to-Z projection and fixed axes. Keep setup retry and irreversible-post retirement boundaries unchanged.

## 7. Twelve actionable actual-product counterexamples

**Not executed here.** The expected outcomes below are proposed acceptance criteria or predictions from source, not PASS results. Use the actual current/modified product `.cs` files in the existing capture → journal → host transport → encode/inbox → playback harness; replace only external Unity/native/transport seams, not the implementation under review. For native method shape, use the local assembly/IL fixture without launching the game. Engine command visibility and real Unity lifecycle behavior still require a separately authorized native/runtime verification before audible/native parity claims.

The existing shared Unity fixture has only `Transform.position`, no rotation/front/up (`tests/AuthoredAudioCaptureTests.cs:40-44`), and its PostEvent fixture merely invokes a callback and returns (`tests/AuthoredAudioCaptureTests.cs:143-156`). It cannot establish native registration/readback timing. The playback-native fixture already records **all nine scalar setter arguments** (`tests/AuthoredAudioPlaybackNativeFixture.cs:24-29`), so assertions should inspect all nine rather than XYZ alone. Existing lifecycle movement tests explicitly expect the current Y-to-Z projection (`tests/AuthoredAudioLifecycleTests.cs:37-49`); changing tests to richer pose evidence must not simply preserve that old assumption.

| # | Concrete setup and product entry | Required observation / failure this exposes |
|---|---|---|
| 1 | Admit an enemy-owned active custom emitter at `(10,20,99)` with offset `(2,3,4)`. Supply native setter evidence from the base formula with identity rotation, then +90° Z rotation; include a parent with nonuniform scale. Invoke the real `PostAuthoredAudio`, pump delivery, inspect playback's nine arguments. | Expect `(12,23,23)` then `(7,22,22)` and the correct top vector, not raw transform or scaled offset. Offset Z must be rotated before projection. Current capture at `src/EtgMultiplayerAuthoredAudioCapture.cs:174` loses the offset. |
| 2 | Start a live emitter with zero offset and fixed position. Submit native orientation changes only: yaw to front `(1,0,0)` with top `(0,1,0)`, then a roll changing top. Pump the actual lifecycle path without another event. | A Position frame updates all basis components, and PostEvent count does not increase. A static transform-only rotation with **no native setter** must produce no pose update. Current XYZ comparison at `src/EtgMultiplayerAuthoredAudioTransport.cs:213` misses orientation-only native changes. |
| 3 | Record a static emitter's Awake setter as P0; then move/rotate its Unity transform and offset without any further native setter. Capture another authored event and run lifecycle. | Event and lifecycle remain at known P0; no recomputed dynamic pose. Run a separate dynamic case where the transform moves **before** native Update, then submits P1: the switch occurs only with the actual submission. Exposes static and execution-order errors at `decompiled/AkGameObj.cs:61-90,115-125`. |
| 4 | First post on an active emitter with no AkGameObj. Model/verify the selected native overload's PreGameObjectAPICall → component initialization → successful Set → event boundary order. Make a pre-registration query fail and an immediate readback remain stale in the external seam. | The event binds the observed initialization setter, not a guessed raw/default/query pose. If initialization produces no confirmed setter, strict delivery is Unknown/refused while native posting remains once. Test also an already explicitly registered component-free emitter: do not force a component/pose to make the test pass. |
| 5 | Begin tracking after a static object's earlier registration/set is no longer observable. Return an apparently valid but old pose from GetPosition; later expose a fresh unambiguous successful setter. | The first event cannot be labelled strict known-command pose by readback alone; surface the unsupported bootstrap. The later event can become Known from actual evidence. No fabricated zero/default axes and no retroactive fill of the first event. This is a counterexample to query-only bootstrap. |
| 6 | Inject native registration failure, failed/throwing Set, failed query, zero PostEvent result, and native PostEvent exception in separate cases. Include the native-style `isRegistered=true`/`m_posData` advance before failure. | Failed setters are not published as successful poses; cache fields are not treated as proof. Instrumentation failure does not swallow, duplicate or prevent the original native call. Unfinished journal reservations cancel, old-scope callbacks cannot fill a new journal, and a zero playing ID is not relabelled audible success. |
| 7 | A custom native setter submits `(1,2,77)` with front `(1,0,0)`, top `(0,0,1)`. A subclass fixture's virtual orientation getters return different values on each invocation/count calls. Exercise scalar, Transform and Vector3 native setter paths separately. | Remote receives Z=77 and the exact submitted basis; no blanket Y projection or second virtual getter evaluation. Invalidate strict single-pose evidence when a tracked source uses SetMultiplePositions rather than claiming its old scalar cache is current. |
| 8 | Capture outer authored Event A at known pose A. During its native call, submit pose B and invoke nested authored Event B on the same emitter; complete B before A. Reenter the host pump while the outer invocation is reserved. | Delivery stays authored invocation order A then B, each with its own frozen pose. No post-return snapshot gives both events B, and no lifecycle Position(B) overtakes the unresolved A. Preserve `src/EtgMultiplayerAuthoredAudioJournal.cs:74-93` head barriers and add the missing lifecycle barrier. |
| 9 | Set A enters; its native seam enters Set B; B returns success; A then returns success, failure, or throws. Optionally post an authored event inside that overlap, then later issue a non-overlapping Set C. | Never let late A's postfix overwrite newer completed-entry evidence. The strict policy marks overlap/event pose Unknown because native enqueue order is unproved; C re-establishes known evidence. Assert invocation ordinals and return trace separately, not just final dictionary contents. |
| 10 | Round-trip max-length UTF-16 strings, full pose and serial through actual encode/read/sender/inbox. Test a NaN/Infinity in each of nine components, zero/collinear/out-of-policy bases, zero serial, truncation, reserved-byte mutation, revision 127 and a retired duplicate changed only in orientation. | 1136-byte maximum remains bounded; malformed/old-revision frames reject. An exact lost-ACK retry is byte-identical even after the source rotates; an orientation-conflicting duplicate gets no ACK. Do not weaken duplicate or text validation just to make the larger frame fit. |
| 11 | Two required peers, one sender full. Buffer older Event(P1), then observe newer P2; run more than 32 pending events, an in-flight callback, and a 128-emitter limit case. Renew native registration or pool/owner lease; include two owners sharing one physical emitter. | No newer Position crosses an earlier required event barrier, including after a partial drain. Old-incarnation End remains deliverable before a new event identity; no stale pose crosses floor/wire/connection/registration scope; shared physical native evidence does not merge owner authority. Retry bytes stay frozen and capacities remain bounded. Extend `tests/AuthoredAudioLifecycleTests.cs:150-205,214-231`. |
| 12 | On the real playback path inject failure/throw/reentry at Register, full-pose Set, PostEvent, StopAll and Unregister; change floor/stream/Instance during those callbacks. | Set failure preserves the inbox head and never posts early; successful full-pose Set precedes the single attempted post. Post throw/zero does not replay. Position never posts; End never queries a dead pose and performs owned cleanup. Unregister failure retains cleanup rather than leaking/destroying prematurely. Existing entry names at `tests/AuthoredAudioPlaybackTests.cs:72-120,189-239` and lifecycle failure cases at `tests/AuthoredAudioLifecycleTests.cs:110-143` are extension points, not evidence that these new cases pass. |

## 8. Bounded decision for the coordinator

1. **Agree the claim first:** accepted managed native-command pose with explicit unsupported/unknown cases, versus the materially stronger rendered/native-effective pose claim. Only the first is justified as an implementable scoped contract from the inspected evidence.
2. **Implement observation/order before serialization:** registration-generation cache, precise PostEvent boundary binding, successful-set versus overlapping-return handling, and first-use Unknown semantics. A getter substitution is not enough.
3. **Then extend the existing end-to-end product path:** one new versioned pose format, lifecycle ordering barrier, and direct full-pose playback, retaining bounds/ownership/ACK/retry/cleanup behavior.
4. **Require the twelve counterexamples on actual product paths and local IL shape checks.** Keep native asynchronous timing as an unresolved runtime acceptance gate; do not infer it from fixture callbacks or readback success.
5. **Do not expand this patch's closure claim:** this does not establish replay of active sounds on late join, audio sample alignment, Wwise bank/event resolution parity, listener/environment/RTPC/switch/obstruction equivalence, multiple-position emitters, or complete multiplayer feature equality. The current `NeedsBaseline` signals are not an implemented live-playing audio baseline.

## 9. Reviewed input identity and cleanup

These are local SHA256 identities of the seven requested source inputs recorded during this review; no copy/source freeze was created.

| File | Bytes | SHA256 |
|---|---:|---|
| `src/EtgMultiplayerAuthoredAudioCapture.cs` | 20393 | `7E8B2680F69DB8BF93E7ECA51357AD4A86D88A1F7B8C13C47453F75DF68FBDD2` |
| `src/EtgMultiplayerAuthoredAudioJournal.cs` | 3893 | `FFA09DD729CFBAE14A552589DCBA234B17C0E41A95799B0F3C1B6EDF3F0CF358` |
| `src/EtgMultiplayerAuthoredAudioDelivery.cs` | 12889 | `680215BBB43C5D3702DE18997DC052E09C3337016EA080BCF12A8E095083BAB0` |
| `src/EtgMultiplayerAuthoredAudioTransport.cs` | 18728 | `B00D7A057231B286CF52D742478B08FAC4CFF72B52730532FE64B91638527BB0` |
| `src/EtgMultiplayerAuthoredAudioPlayback.cs` | 8602 | `964BEC51B719AE66C167DE4DD63E04D2AEE23B646679693CAEF6BC838B1EF80B` |
| `decompiled/AkGameObj.cs` | 3890 | `C2D93C7A04D48CE09128BC3CC52CAF361BA29044DDAD7CDC5264B5539C1BB83A` |
| `decompiled/AkSoundEngine.cs` | 117301 | `A09B8438A09E63FE802F28E5B0DFA37F1A4753778285F301C7EB2F6700DF8D01` |

**Final input-integrity check:** all seven paths were rehashed at 2026-10-10 19:26:59 +08:00 and matched these review-time identities. This is source-identity verification only, not a build, test or native-runtime result.

**Task artifact cleanup:** this new report is the sole intentional file output. No product/test/tool/resource edits, test results, caches, source freezes or scratch copies were created by this review; no deletions are needed. The coordinator's independent launch-safety work was not edited or reviewed here.
