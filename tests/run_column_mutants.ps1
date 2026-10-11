$script=Join-Path $PSScriptRoot 'test_breakable_column.ps1'
$ms=@('ClientNative','ClientPublish','ReplayExploder','ReplayPassable','ReplayCollision','ReplayChunk','ReplaySprite','CrackedSprite','CrackedCollision','GuardStatus','GuardKind','FindRange','FindIdentity','PostfixGate','ProjectilePrefix','PublishDup','PublishTerminal','IngressColumnStatus','ReplayStatus','ReplayTerminal','ReadFailOpen','ReplayCrackedVisual','NestedRestore','ReplayUnknown','ColumnTerminalLatch','ColumnRegressionGate','ColumnRegressionCounter','ColumnRegressionClear','DeferBounded','ReceiverRole','ReceiverProtocol','ReceiverKind','ReceiverStatus','ReceiverId','ReceiverFinite','ReceiverStaleTerminal','ReceiverNewerTerminal','ReceiverRegression','ReceiverBacklog','ReceiverEpochStale','ReceiverFloorStale','ReceiverReset','AdjacentKind')
$ok=0
$ms += 'ColumnKindCollision'
foreach($m in $ms){
  $text = (& $script -Mutation $m 2>&1 | Out-String)
  if($text -match ('PASS ' + $m)) { Write-Host ('OK   ' + $m); $ok++ }
  else { Write-Host ('BAD  ' + $m) }
}
Write-Host ("mutants ok=$ok of " + $ms.Count)
if ($ok -ne $ms.Count) { throw 'Column mutation regression failed' }
