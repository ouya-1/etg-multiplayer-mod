# floor-progression-failure fixtures

Frozen reference lines for the #245 lane-245-a1 offline replay. These are small verbatim excerpts
of native wrapper evidence; they are inputs for tests only, never a claim that the failure was fixed.

| file | source (main tree) | content |
| --- | --- | --- |
| room-walk-1010.log.txt | build/flowrun-20261019-1010-wrapper.log:28-30 | PROBE_FAILED walk-room-deadline line + 2 stack lines |
| room-walk-1310.log.txt | build/flowrun-20261019-1310-wrapper.log:28-30 | same room/stack for the 13:10 run |
| fallback-1230.log.txt | build/flowrun-20261019-1230-wrapper.log:28-34,39-44 | full COMBAT-WALK-FALLBACK level=3 detail line + stack lines |

Sanitisation: only the failure/stack lines were copied; the original wrapper logs' compile warnings,
RUN/OWNED PID lines, EXPERIENCE_REPORT paths and wrapper absolute paths are not included, so no local
account names, PIDs or machine paths are frozen here. The 1230 continuation block (:39-44) is the
same message re-wrapped by the wrapper's console formatting and is kept only as a reference copy.

Candidate context: all three runs are pre-fix adjacent evidence (old candidates/HEAD on 2026-10-19),
not a same-candidate before/after pair. The offline harness copies these files into a synthetic
native directory under the -Out root; no test reads build/ existing products at runtime.
