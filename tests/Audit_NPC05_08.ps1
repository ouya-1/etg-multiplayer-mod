# Offline, read-only audit for GOAL.md NPC-05..NPC-08.
# Run from multiplayer_mod/:  powershell -File tests/Audit_NPC05_08.ps1
# Does NOT launch the game. Asserts native anchors and mod non-implementation.
$ErrorActionPreference = 'Stop'
$fail = 0
function Assert-Grep([string]$file,[int]$line,[string]$pattern){
  $text = (Get-Content -LiteralPath $file -TotalCount $line)[-1]
  if ($text -notmatch $pattern){ Write-Host "FAIL $file`:$line expected /$pattern/ got: $text"; $script:fail++ }
  else { Write-Host "ok   $file`:$line" }
}
function Assert-NoRef([string]$pattern){
  $hits = Select-String -Path 'src/*.cs' -Pattern $pattern -SimpleMatch
  if ($hits){ Write-Host "FAIL src still contains '$pattern': $($hits.Count)"; $script:fail++ }
  else { Write-Host "ok   src has no '$pattern'" }
}

# --- native anchors (decompiled, read-only) ---
Assert-Grep 'decompiled/SellCellController.cs' 120 'IsBeingSold = true'
Assert-Grep 'decompiled/SellCellController.cs' 186 'SpawnCurrency'
Assert-Grep 'decompiled/SellCellController.cs' 200 'm_thingsSold >= 3 && m_masteryRoundsSold > 0'
Assert-Grep 'decompiled/SellCellController.cs' 66  'CATACOMBGEON'
Assert-Grep 'decompiled/MonsterHuntProgress.cs' 108 'ProcessKill\(AIActor target\)'
Assert-Grep 'decompiled/AIActor.cs' 2974 'huntProgress\.ProcessKill'
Assert-Grep 'decompiled/BossStatueDeathController.cs' 139 'ProcessStatuesKill'
Assert-Grep 'decompiled/ArtfulDodgerRoomController.cs' 95  'WINCHESTER_GAMES_PLAYED'
Assert-Grep 'decompiled/ArtfulDodgerRoomController.cs' 99  'WINCHESTER_ACED_ONCE'
Assert-Grep 'decompiled/HutongGames.PlayMaker.Actions/CheckGunslingChallengeComplete.cs' 143 'GUNSLING_KING_CHALLENGES_FAILED'
Assert-Grep 'decompiled/Dungeonator/LoopFlowBuilder.cs' 564 'LostAdventurerGetFlagFromFloor'
Assert-Grep 'decompiled/LedgeGoblinHelmetController.cs' 26 'LEDGEGOBLIN_ACTIVE_IN_FOYER'
Assert-Grep 'decompiled/HutongGames.PlayMaker.Actions/TakeBlacksmithPickup.cs' 70 'SetFlag\(currentDesire.flagToSet'
Assert-Grep 'decompiled/RobotArmQuestController.cs' 107 'CurrentRobotArmFloor - 1'

# --- mod-unimplemented assertions (NPC-05..08 must have no dedicated refs) ---
foreach($t in 'SellCell','SellPit','MonsterHunt','huntProgress','Frifle','WINCHESTER','GUNSLING_KING',
              'LEDGEGOBLIN','LOST_ADVENTURER','ArtfulDodger','TakeBlacksmithPickup',
              'BlacksmithDetectItem','ManfredsRival','IsGunslingKingChallengeRoom','IsWinchesterArcadeRoom'){
  Assert-NoRef $t
}
# RobotArm allowed exactly once (EtgMultiplayerLayoutBarrier.cs:379 generation diagnostic)
$ra = Select-String -Path 'src/*.cs' -Pattern 'RobotArm' -SimpleMatch
if ($ra.Count -eq 1 -and $ra.Path -match 'EtgMultiplayerLayoutBarrier.cs'){ Write-Host 'ok   RobotArm only in generation diagnostic' }
else { Write-Host "FAIL RobotArm refs abnormal: $($ra.Count)"; $fail++ }

if ($fail -eq 0){ Write-Host "`nAUDIT-NPC05-08: ALL EXPECTED (all four unimplemented/uncovered)" } else { throw "AUDIT-NPC05-08: $fail assertion(s) failed" }
