# ETG Modding Guide Reuse Review

Read-only Pi task `task_247f2170728e`, dispatch `ctx_dbae498767e0`, delivered
six cited reports and valid completion; its terminal was released. No package
was installed and no product, test or runtime state was changed.

## Answer

It is unnecessary to recreate every ordinary enemy animation individually.
This mod already synchronizes ordinary body animation generically:
`src/EtgMultiplayerMod.cs:3307` sends native clip/frame and body state;
`src/EtgMultiplayerMod.cs:3869` resolves the authored frame and applies
collection/sprite ID on a disabled animator without running native callbacks.

The remaining complexity includes secondary objects, attachments, pooled
lifetimes, shader changes, beam geometry and motion-dependent particles.
The useful reuse is common resource admission, scoped host observation,
effect leases and typed pure renderers. Sending `Play(animationName)` is
not an equivalent replacement.

## Guide Evidence And Limits

- [Creating an Enemy](https://mtgmodders.gitbook.io/etg-modding-guide/misc/making-an-enemy.md):
  `AddAnimation` constructs named clips from an existing collection, with
  FPS/wrap mode; `AIAnimator.OtherAnimations` chooses directional animations.
- [Assetbundles: How-To](https://mtgmodders.gitbook.io/etg-modding-guide/misc/assetbundles-how-to.md):
  animation libraries and named clips are reusable authoring resources.
- [Guide index](https://mtgmodders.gitbook.io/etg-modding-guide/llms.txt):
  the worker fetched the canonical master and selected pages, and searched
  the 1,169,336-character `llms-full.txt` export. This was a bounded relevant
  review, not a claim to have read every page or executed linked examples.

The mistaken top-level `etg-modding-guide.md` returned a Page Not Found body
with HTTP 200; the worker corrected to the canonical master/indexed pages.
Images, videos and executable attachments were not used.

These are authoring/API mechanisms, not a supplied multiplayer layer.
The reports cross-check shipped native code: tk2d playback can still emit
events, `AIAnimator.PlayVfx` can shake the camera, and animation callbacks can
change collision/AI state. VFX selection consumes native randomness, final
pose can be assigned after `SpawnVFX`, and retained pool references do not
cover every lifetime. A generic hook at the wrong point can capture the wrong
instance or pose.

## Incremental Implementation Proposal

1. Preserve existing base-body synchronization and the current codecs. Map
   admitted sprite, clipped-sprite, material, particle and beam families onto
   shared validation/application/cleanup helpers. Keep authored ownership
   descriptors and explicit unsupported-resource rejection.
2. Share scoped post-spawn observation and real pool borrow/return generation
   tracking. Preserve host-native selection and final pose; never rerun random
   selection or duplicate original callbacks. Native tail effects may outlive
   their actor and need their own admitted lifetime.
3. Define a common owner/session/floor/effect-lease/sequence/sample-time
   contract with explicit local/world attachment space. Distinguish persistent
   state, one-shot events, hidden, retired and terminated states. Bound pending
   state and retain stale/end watermarks for reorder, loss, reuse and late join.
4. Retain exact specialized data where necessary: moving beam meshes, admitted
   shader state and full particle snapshots when seed+age is not equivalent.
   A shared adapter reduces duplicate plumbing; it cannot remove native
   domain differences by approximating them.

No new Alexandria/MTGAPI/SaveAPI dependency is necessary for these extractions.
Preserve the shipped BepInEx/Harmony/Unity/API compatibility and current
client restrictions on AI, damage, rewards and eventful controllers.

## Proposed Validation

A future small experiment could compare a descriptor-backed Meduzi muzzle
adapter with the existing path in non-rendering shadow mode over one complete
spawn/return/immediate-reuse cycle, then replay the captured authoritative
trace offline. Include reordered/missing packets, old-lease late ends, owner
removal, late join and floor reset. A second admitted VFX resource is needed
to show actual reuse rather than renaming one implementation.

Required comparisons: exact resource/frame/material and pose within codec
precision, one visual start, no stale resurrection, correct current phase,
owned-resource/listener cleanup, zero client gameplay callbacks, unchanged
host original execution, and measured capture/apply/allocation/wire costs.
This experiment has not been implemented or run and would not alone establish
full-route, native visual, performance or four-player acceptance.

## Evidence

All reports, citations, native code references and source hashes are preserved
under `build/real-play-20261008-191941-864/review/pi-postrun-wave/ctx_dbae498767e0.messages.json`.
The latest native run remains B-down FAIL, and the full 83-item goal is not
closed or replaced by this proposal.
