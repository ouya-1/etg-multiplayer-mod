# Profiler Sampling Validity

## Scope

This change repairs diagnostic attribution, not the cause of the reported
Old King or dense-projectile stalls. No game was launched and no formal
plugin was deployed. All GOAL acceptance tasks remain open.

The original `PerfCpu` only sampled with both `profileEnabled` and
`perfReportAlways`. `ProfileFrame` nevertheless compared the default CPU
value of zero against elapsed frame time. This could classify an unsampled
stall as descheduling and print `cpu=0.0ms`. CPU baselines also survived
native loading, reset and disabled profiling.

## Repair

- Track baseline validity separately from the current frame's validity.
- Reset validity on loading, profiling reset, disabled profiling and read
  failure. The next observation primes CPU and GC baselines without
  attributing the intervening period to one gameplay frame.
- Reject regressing counters. Only a valid consecutive CPU delta can enter
  the low-CPU descheduling heuristic.
- Preserve the existing opt-in CPU sampling gate and thresholds. This does
  not enable process sampling by default.
- Report absent CPU as `unknown`. The experience analyzer retains these
  burst/stall events with null `cpuMs`.
- `cpuValueReported` only describes whether the log contains a number.
  Legacy numeric zero is not upgraded into proof of valid sampling.

## Evidence

The fixture extracts actual product methods and uses stubbed process, GC
and Unity boundaries. It does not execute native Unity scheduling.
Paths below are relative to the project root.

| Check | Evidence under build | Outcome |
| --- | --- | --- |
| Pre-fix actual-method counterexample | profiler-sampling-20261004-232829-253 | Reproduced unsampled CPU classified as descheduled |
| Current sampling regression | profiler-sampling-20261004-233530-317 | 30 checks passed |
| Remove sample-validity guard | profiler-sampling-20261004-233530-315 | Expected regression detected |
| Keep loading baseline | profiler-sampling-20261004-233530-346 | Expected regression detected |
| Keep reset baseline | profiler-sampling-20261004-233530-374 | Expected regression detected |
| Report absent CPU as zero | profiler-sampling-20261004-233530-436 | Expected regression detected |
| Keep failed-read baseline | profiler-sampling-20261004-233306-208 | Expected regression detected |
| Keep disabled baseline | profiler-sampling-20261004-233306-234 | Expected regression detected |
| Experience analyzer regression | probe-experience-20261004-233306-403 | 146 checks, 16 mutations passed |

`build_and_run.ps1 -BuildOnly` returned `BUILD-OK NOT-DEPLOYED`; existing
compiler warnings remain. The sampling runs preserve source snapshots,
hash manifests, generated harnesses and result files.

## Current Identity

SHA256 after the build and regression changes:

| Input | SHA256 |
| --- | --- |
| src/EtgMultiplayerProfiler.cs | 02BCE48D4347858F1FD26946A434A5641D9FD6706AA54B16208CC6D83965255B |
| build/EtgMultiplayerMod.dll | 621C26AA4E875C87E5C54893DF3F0B09F1946C04A0D808D02C32F5EA7E4FD366 |
| tests/ProfilerSamplingTests.cs | E6D714940DA7BE3A35F01A973322A1810AC7BE2CEEAD3E28C6CB2C049F4E515E |
| tests/test_profiler_sampling.ps1 | 63CCD7A21224E46DC7FB9785FFBFE6BBF9B16360FA76A3FD60E81DDCDB794771 |
| tests/analyze_probe_experience.ps1 | 198299E2B9B968D8D8DA7F1B1937D59747F775360D733A4493A87EFF638673AF |
| tests/test_probe_experience.ps1 | BD574B4FBED6B8A5A76C553FF052C7078BECF24E071D4AAC3C68694D66A038A2 |

This DLL supersedes the earlier environment-only diagnostic build identity;
neither identity is the released pickup hotfix receipt. A later unified live
batch must freeze its complete source, DLL and test configuration again.

## Remaining Verification

Native CPU/GC, rendering, physics and queue costs remain unmeasured for the
reported historical stalls. Process CPU is itself only a heuristic, not a
thread scheduling trace. Current-build matched-load ABBA measurements and
full gameplay acceptance are still required.
