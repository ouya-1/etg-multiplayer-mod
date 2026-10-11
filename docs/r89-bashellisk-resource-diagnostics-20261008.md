# R89 Bashellisk Resource Failure Diagnostics

## Scope And Evidence

R89 `build/real-play-20261008-065232-350/B/player.log:11194` reports
`Bashellisk sprite resource unavailable` from `BashelliskDeathResources.Resolve`
through `BashelliskDeathVisual.Apply`. The record does not identify the failed
part, collection, sprite, override flag or frame. No recorded B9 payload was
located. This remains a native FAIL, not a diagnosed material mismatch.

The current resolver requires the received plain/clipped kind and override
flag to match a declared prefab sprite, then validates definitions, collider,
material and ambiguity rules. The host samples live sprites. Native
`SpriteOutlineManager.HandleBraveOutlineAddition` creates override-material
sprites sharing the parent collection, and `HealthHaver` also changes the
override flag during hit feedback. These are concrete representation risks,
not proof of which part failed in R89. Removing the matching rule would not
establish correct material or outline geometry.

## Candidate Change

`src/EtgMultiplayerBashelliskDeathResources.cs` now augments failed resolution
with the received part ID/kind, collection key, sprite and flags. Sprite
candidate counts distinguish missing live renderers, kind/override mismatches
and unavailable definitions. Up to four candidates include collection/object
names, clipping/override state, layer, sorting and definition count. Names
are limited to 48 characters with control/bracket characters sanitized.
Particle failures report particle candidates separately.

`src/EtgMultiplayerBashelliskDeathVisual.cs` adds enemy ID, sequence, failing
array index and total part count, retaining the original exception chain.
The existing whole-frame prevalidation and failed-view disposal remain.
No admission guard, wire layout, source resource or gameplay authority was
changed. Formatting occurs only on rejection, not on successful frames.
These diagnostics cannot identify an unrecorded historical packet.

## Verification

`tests/test_bashellisk_death_visual.ps1` remains the test entry point.
The new actual-source fixture runs 31 checks. A runtime-only override flag
passes through the actual sampler, B9 encoder and assembler before the
prefab resolver rejects it. A valid first part followed by a failing second
part verifies nonzero index context, no new view allocation, disposal of the
previous view, closed-state preservation and untouched native sources.
This is a stand-in reproduction, not native asset or GPU execution.

Final evidence: `build/bashellisk-death-visual-20261008-074639-856`.
All 15 diagnostic mutants compile, exit 1 normally, complete all 31 checks,
emit their expected failure and have no unexpected exception. Independent
inspection confirms ten source/snapshot pairs plus the runner hash unchanged.
The existing visual suite passes 54 checks and detects 17 legacy mutants;
its fail-fast mutants are not claimed to complete the diagnostic check count.
Compilation against the real game assemblies passes.

Adjacent evidence:

- `build/bashellisk-death-resources-20261008-074640-051`: 29 checks,
  four legacy mutants detected.
- `build/dragun-intro-sampler-visual-20261008-074639-935`: 27 checks,
  14 legacy mutants detected and real-assembly compilation.

The initial diagnostic attempt
`build/bashellisk-death-visual-20261008-074457-630` failed one of 30 checks
because its expected sanitized name had one extra question mark. The
expectation was corrected without removing the length/newline assertions.
The subsequent 30/13 pass was extended to the final 31/15 coverage above.

## Remaining Work

No full product build, review, freeze, deployment or new game run occurred.
R89's failed resource and native tail-first segmented death remain unverified;
the new diagnostic must accompany the next concentrated, reviewed batch.
DemonWall death replay, final-settlement fixture ownership, other Boss
feedback, ordinary/hidden progression, NPCs, performance and real-network
acceptance remain open. All 83 task statuses remain 16 closed / 67 open.
