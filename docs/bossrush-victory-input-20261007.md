# Boss Rush Victory Input Candidate

R84 `build/real-play-20261007-122349-051/A/realplay.log` recorded native
`isDeath=True isVictory=True` at 1218.50, then the damage-enabled assertion at
1218.54 with settlementPending=True, settlementFinalized=False,
victoryRequested=True, overridden=True.

`WalkCombatRoom` ran CombatTick before checking FullRunRushTerminal.
The native victory transition therefore hit the combat-only invulnerability
assertion before its finalized-settlement exception could take effect.

Candidate: only the BossRush final departure, with the player in the actual
Dragun room, observed native victory, zero live room enemies and a pending or
finalized settlement, yields injected inputs instead of ticking combat.
Observers remain active. No state is advanced by this branch. The existing
90-second settlement wait, fight deadline, native-boss observation, zero-enemy
clear assertion, visible finalized victory reason and final coverage checks
remain required. Ordinary gameplay and earlier BossRush rooms are unchanged.

`tests/test_bossrush_victory_input.ps1` passes 13 extracted-method checks plus
source checks for input release, ordering, retained damage assertion/deadline
and continued observation. Pending settlement is explicitly not terminal
success. Complete fixture compilation and native regression remain pending.
No formal deployment, forced victory or acceptance closure.
