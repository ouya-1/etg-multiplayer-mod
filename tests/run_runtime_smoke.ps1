param(
    [switch]$Baseline,
    [int]$Seed = 0
)

# ============================================================================================
# DEPRECATED (round 12, 2026-09-21) - this runner is kept as a shim on purpose.
#
# Verdict: DEPRECATE (not fix).  Evidence (all read-only):
#   * It compiles: the 31-source assembly builds with `csc -langversion:5` EXIT=0, so the rot is
#     RUNTIME-only - it is invisible to the compiler and can only surface by deploying a plugin and
#     launching the game.
#   * The product's peer table is `Dictionary<PeerHandle, Peer>` (src/Runtime/EtgMultiplayerMod.cs:398,
#     R13.3 "connection identity is a transport-neutral handle").  Eleven sites in ten of the
#     runtime-test files still key that table with `IPEndPoint`:
#       BossAssemblyRuntimeTests.cs:50 (and the peers[1..3] uses that follow),
#       EnemyViewportRuntimeTests.cs:19, FloorRuntimeTests.cs:95,
#       HostCheckpointRuntimeTests.cs:244, IdentityRuntimeTests.cs:45 and :61,
#       LifecycleRuntimeTests.cs:73, PickupRuntimeTests.cs:100,
#       SessionRuntimeTests.cs:118 and :231, WorldRuntimeTests.cs:381.
#     Only EnemyVisualRuntimeTests.cs:182-190 was migrated (it builds a PeerHandle).  Those sites
#     throw at the first peer insert, so the suite cannot pass as it stands.
#   * The suite's contract is "the product's *private* reflection shape stays what these tests
#     reflected on": 198 distinct member names through reflection across 31 sources.  Every product
#     refactor invalidates it silently, and it has no offline gate - exactly the rot that happened.
#
# Replacements (all offline or already in the four-end suite):
#   * four-end behaviour          -> tests/run_four_player.ps1           (30+ real-process scenarios)
#   * fixture table compiles      -> multiplayer_mod/build/compile-fixture-check.ps1
#   * game-free contract suites   -> tests/test_r1_contracts.ps1, test_r1_runner_contracts.ps1,
#                                    test_exit_gate_contracts.ps1, test_aliveset_contracts.ps1,
#                                    test_ui_contracts.ps1, test_opcode_reachability.ps1, test_r*.ps1
#   * the new offline gate suites -> tests/test_shots_class_gate.ps1, tests/test_bosscase_gates.ps1
# Coverage that is lost (stated, not hidden): in-process unit-level coverage of packet/story
# internals that the four-end scenarios do not isolate (host damage arbitration, recovery/checkpoint
# state machines, per-datagram accounting).  Reconstruction recipe and the orphan-source list are in
# tests/runtime-smoke-status.md; reviving it means migrating the eleven peer-key sites to PeerHandle
# AND adding a shape contract that reds when the reflected names drift (otherwise the same rot
# returns).
# ============================================================================================

Write-Output 'RUNTIME-SMOKE-DEPRECATED (round 12): this runner no longer compiles, deploys or launches anything.'
Write-Output 'RUNTIME-SMOKE-DEPRECATED reason=the runtime tests key the product peer table with IPEndPoint while it is Dictionary<PeerHandle,Peer> (see the header for the eleven sites)'
Write-Output 'RUNTIME-SMOKE-DEPRECATED replacement=run_four_player.ps1 + compile-fixture-check.ps1 + the offline contract suites listed in tests/runtime-smoke-status.md'
Write-Output 'RUNTIME-SMOKE-DEPRECATED note=it exits non-zero so a skip can never be mistaken for a pass'
exit 2
