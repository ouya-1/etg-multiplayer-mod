# R81 Native Corpse Capture

Status: candidate implemented; offline checks pass; native regression pending.
This does not close the Gull visual task or any other GOAL acceptance item.

## Evidence And Change

R80 `build/real-play-20261007-004023-376` reproduced host-only Gull
crows and client corpse persistence in inspected, timestamp-paired captures.
Neither role logged a Gull source capture. The host's corpse binding counters
remained zero. The old binding path required `DebrisObject.IsCorpse` and a nearby,
eight-second claim. Native `AIActor.ForceDeath` registers the spawned object in
`StaticReferenceManager.AllCorpses` even when it has no `DebrisObject`.
The exact rejected condition for the R80 Gull object was not instrumented, so
the old filter is not claimed as the uniquely proven runtime cause.

`src/EtgMultiplayerNativeCorpseCapture.cs` observes the actual
`AIActor.ForceDeath(Vector2, bool)` / three-argument `SpawnManager.SpawnDebris`
call chain. It associates an existing enemy entity with its exact actor,
corpse prefab, and spawned object, then commits only after successful native
return and registration in `AllCorpses`. It never calls native death, spawn,
reward, kill-camera, or outro routines itself.

Manual death sequences can outlive the enemy dictionary entry.
`NoteCorpseClaim` retains the exact owner for at most 45 seconds, with a
256-owner limit. Host/session/floor/generation/readiness and companion guards
apply to observation. Unrelated nested deaths cannot inherit an outer owner;
finalizers restore scope and preserve native exceptions. Bound objects consume
their claims. Resets invalidate in-flight owners.

`src/EtgMultiplayerCorpses.cs` leaves the legacy proximity threshold unchanged
and excludes exact retained owners from that heuristic. The existing Gull
presentation channel now has a native provenance path into its source map.
Capture diagnostics are limited to 32 successes and eight errors.

## Offline Evidence

All entries below have `nativeUnityExecution=false`.

| Evidence | Result |
| --- | --- |
| `build/native-corpse-capture-20261007-010800-306/result.json` | 92 checks, 22 compiled mutants rejected by expected assertions, four wiring checks |
| `build/native-corpse-native-il-20261007-010815-449/result.json` | 22 checks of installed native IL, compiled product hooks, and a rejected native contract mutation |
| `build/gull-outro-20261007-010815-664/result.json` | 207 checks, 22 mutants, eight wiring checks |

`build_and_run.ps1 -BuildOnly` returned `BUILD-OK NOT-DEPLOYED`.
This was an intermediate build before the companion-admission review and does
not identify the next frozen, protocol-108 live candidate.

The capture suite runs unchanged product hook code and extracts the actual
claim and actor-lookup methods. It covers exact non-Debris registration,
delayed state removal, expiry and capacity, wrong prefab or world, reset,
companion exclusion, nested calls, observer/native exceptions, duplicate
binding, and bounded diagnostics. The IL suite checks that the installed
native call chain and compiled hooks match these assumptions.

## Pending Native Gates

Freeze the reviewed combined candidate and fixture before using the unified
runner. Require native capture diagnostics and actual timestamp-paired Gull
crow, corpse, and shadow frames; do not infer visual acceptance from wire
delivery or source-map population alone. Keep the existing strict Meduzi
egress condition and camera diagnostics. Audit formal files, saves including
Analytics, process cleanup, and inspected screenshot retention even on FAIL.
