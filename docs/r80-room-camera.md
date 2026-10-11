# R80 Room Camera Evidence

## Status

R79 has a real paired-image discrepancy whose cause remains **UNRESOLVED**.
Neither the product camera nor the fixture nor asynchronous window capture has
been exonerated. No product camera change is justified by the existing evidence.
This supersedes the worker's initial, unsupported "capture-timing artifact"
conclusion and its claim of equal camera poses at these screenshot requests.

## Observations

Source run: `build/real-play-20261006-204734-046`.

- A041/A063/A075 show approximately 535/536/536-pixel room widths; B043/B065
  show 723/741 pixels, while B077 returns to approximately 535 pixels.
- A041/B043 actual capture timestamps differ by approximately 7.5 ms.
  Request timestamps are not capture timestamps.
- Sampled `room-camera.tsv` rows report room 110,38, dimensions 50x47,
  center 135,61.5, zoom 0.330882341, view 90.6666641x51 on both peers.
- The separate `room-view-f1-110-38.png.json` observations report camera
  position 135.03125,61.53125 on both peers. These are different requests and
  frames, not pose evidence for A041/B043.
- Asynchronous WGC capture and sparse camera samples prevent a same-frame
  attribution. A 136-159 ms helper duration is not proof of "dozens of game
  frames", nor proof that the native controller produced the differing image.
- A later return to whole-room framing proves only that the discrepancy is
  not continuously present across these retained images.

## Instrumentation

Changes are diagnostic fixture code, not a fix for the unresolved discrepancy:

- `tests/RealPlayRoomCamera.cs` retains the original camera eligibility,
  geometry, temporary ownership and restoration behavior.
- `room-camera.tsv` retains its existing 13-column contract.
- `room-camera-gate.tsv` records prefix eligibility and finalizer observations,
  including denied native-owned frames, actual camera position, view size and
  phase. Buffered output is flushed every 60 frames and at capture requests;
  this avoids a synchronous file flush on every camera update.
- `tests/RealPlayCapture.cs` invokes the shared camera capture observer for
  **every** screenshot, including BossRush. The observer records the request
  frame, last completed camera-update frame, actual position, dimensions and
  last fixture ownership marker in `room-camera-capture.tsv`.
- A request observation is still not an as-captured camera state. Correlate
  finalizer timestamps with actual WGC `capturedUtc`, inspect pixels, and keep
  uncertainty explicit if a later rendering stage may have changed geometry.
- The extra diagnostic traces have a runtime cost; they do not establish the
  performance of an uninstrumented/default-renderer game.

## Verification

`tests/test_probe_room_camera.ps1` compiles the actual room-camera fixture
against controlled stubs. It covers native ownership gates, zoom/position
restoration, exception propagation, synchronized world identity, denied-frame
observation, finalizer observation and BossRush request identity. Mutation
tests must reject lost ownership restoration and missing evidence.

The shared capture call is also checked as wiring. The test does not execute
Unity, Harmony installation, WGC, Pixelator rendering, or native gameplay.
Fresh test results and eventual paired runtime evidence remain required.

## Acceptance Boundary

No native run has yet verified these new observations. BossRush diagnostic
success cannot replace ordinary native-play camera acceptance. No old water
or accepted loading case is reopened by this work.
