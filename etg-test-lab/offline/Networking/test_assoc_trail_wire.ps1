#requires -Version 7.0
# Offline checks against the actual built assembly. No game process, sockets or native API calls.
param([string]$Product=(Join-Path $PSScriptRoot '../../../build/EtgMultiplayerMod.dll'),
      [string]$GameRoot=(Join-Path ${env:ProgramFiles(x86)} 'Steam/steamapps/common/Enter the Gungeon'))
$ErrorActionPreference='Stop'
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
$t=$a.GetType('EtgMultiplayer.TeamEntryWire',$true)
$m=$a.GetType('EtgMultiplayer.CompatBeamMeshCodec',$true)
$wrap=$m.GetMethod('TryWrapTrail',[Reflection.BindingFlags]'Static,NonPublic');$read=$m.GetMethod('TryNormalizeTrail',[Reflection.BindingFlags]'Static,NonPublic')
$n=0
function Check($ok,$name){if(!$ok){throw "FAIL $name"};$script:n++}
foreach($len in 67,68,69,70){
  $p=[byte[]]::new($len);$p[52]=0x20;$want=if($len -eq 68){52}elseif($len -eq 69){53}else{-1}
  Check ($t::CatalogOffset($p) -eq $want) "offset $len"
}
$p=[byte[]]::new(69);foreach($bad in 0,1,16,32,33,255){$p[52]=$bad;Check (($t::CatalogOffset($p) -eq 53) -eq ($bad -eq 32)) "marker $bad"}
$lease=[uint64]0x0102030405060708
$validate=[Func[byte[],bool]]{param([byte[]]$b) $b[0] -eq 171}
foreach($kind in 1,2,3,4){
  $l=if($kind -eq 4){80}else{120};$p=[byte[]]::new($l)
  $p[0]=171;$p[4]=0x79;$p[6]=if($kind -eq 4){1}else{4};$p[26]=4;$p[20]=$kind
  $args1=[object[]]@($true,$p,[uint32]7,$lease,$null);Check ($wrap.Invoke($null,$args1)) "wrap $kind";$wire=$args1[4]
  Check ($wire.Length -eq $l+24 -and $wire[20] -eq 5 -and $wire[$l] -eq $kind -and $wire[$l+1] -eq 1 -and $wire[$l+2] -eq 255 -and $wire[$l+3] -eq 255 -and $wire[$l+8] -eq 8 -and $wire[$l+15] -eq 1) "wire $kind"
  $args2=[object[]]@($true,$wire,$validate,$null,[uint32]0,[uint64]0)
  Check ($read.Invoke($null,$args2) -and [Convert]::ToBase64String($args2[3]) -ceq [Convert]::ToBase64String($p) -and $args2[4] -eq 7 -and $args2[5] -eq $lease) "roundtrip $kind"
  $args2[0]=$false;Check (!$read.Invoke($null,$args2)) 'unnegotiated';$args2[0]=$true
  foreach($i in 0,22,$l,($l+1),($l+2),($l+3),($l+16),($l+20)){
    $bad=$wire.Clone();$bad[$i]=if($i -eq $l+2 -or $i -eq $l+3){0}else{250};$args2[1]=$bad
    Check (!$read.Invoke($null,$args2) -and $null -eq $args2[3] -and $args2[4] -eq 0 -and $args2[5] -eq 0) "mutation $kind/$i"
  }
  foreach($off in 4,8){$bad=$wire.Clone();$width=if($off -eq 4){4}else{8};[Array]::Clear($bad,$l+$off,$width);$args2[1]=$bad;Check (!$read.Invoke($null,$args2)) "zero $off"}
  foreach($role in 2,3){$bad=$wire.Clone();$bad[$l+1]=$role;$args2[1]=$bad;Check (!$read.Invoke($null,$args2)) "disabled role $role"}
  $args2[1]=[byte[]]($wire+0);Check (!$read.Invoke($null,$args2)) 'trailing'
}
# Exercise the same normalized pair and per-recipient selector used by Host relay.
$routeRead=$m.GetMethod('TryReadRoute',[Reflection.BindingFlags]'Static,NonPublic')
$policy=$m.GetNestedType('TrailPacket',[Reflection.BindingFlags]'NonPublic')
$select=$policy.GetMethod('ForRecipient',[Reflection.BindingFlags]'Instance,NonPublic')
foreach($length in 120,1072){
 $plain=[byte[]]::new($length);$plain[0]=171;$plain[4]=121;$plain[6]=[byte](($length-64)/14);$plain[20]=1
 $plain[26]=$plain[6]
 foreach($src in $false,$true){
   $wa=[object[]]@($true,$plain,[uint32]19,$lease,$null);Check ($wrap.Invoke($null,$wa)) 'source make'
   foreach($carries in $false,$true){
     $inputPacket=if($carries){,$wa[4]}else{,$plain}
     $ra=[object[]]@($src,$inputPacket,$validate,$null)
     $ok=$routeRead.Invoke($null,$ra);Check ($ok -eq (!$carries -or $src)) 'source negotiation'
     if(!$ok){continue}
     foreach($dst in $false,$true){
       $actual=$select.Invoke($ra[3],[object[]]@($dst))
       $expect=if($carries -and $dst){,$wa[4]}else{,$plain}
       Check ([Convert]::ToBase64String($actual) -ceq [Convert]::ToBase64String($expect)) "recipient src=$src associated=$carries dst=$dst"
     }
   }
 }
}
# Real envelope shape, including a socket range with a nonzero offset. This is not a renderer test.
foreach($f in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll'){
 [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $f))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
 Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
 ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$envType=$a.GetType('EtgMultiplayer.EnvelopeCodec',$true)
$envRead=$a.GetType('EtgMultiplayer.WorldEnvelopeReceiver',$true).GetMethod('Read',[Reflection.BindingFlags]'Static,NonPublic')
$envWrite=$envType.GetMethod('Write',[Reflection.BindingFlags]'Static,NonPublic,Public')
$wp=$a.GetType('EtgMultiplayer.WireProtocol',$true)
$bf=[Reflection.BindingFlags]'Static,NonPublic,Public'
$rev=[byte]$wp.GetField('Revision',$bf).GetRawConstantValue()
$floor=[byte]$wp.GetField('ScopeFloor',$bf).GetRawConstantValue()
$magic=[uint32]$wp.GetField('Magic',$bf).GetRawConstantValue()
function Test-WorldShape([byte[]]$inner,[bool]$negotiated){
 $e=$envWrite.Invoke($null,[object[]]@($inner,$floor,[ushort]9,[uint32]14,[guid]'994ed39c-7f0b-4ea0-9cac-990410b72801',[uint32]42))
 $pad=[byte[]]::new($e.Length+13);[Array]::Copy($e,0,$pad,7,$e.Length)
 $v=[object[]]@($pad,7,$e.Length,$null,$null,0,$negotiated)
 $envRead.Invoke($null,$v).ToString() -eq 'Complete'
}
$p=[byte[]]::new(120);[BitConverter]::GetBytes($magic).CopyTo($p,0);$p[4]=121;$p[6]=4;$p[7]=$rev;$p[20]=1;$p[26]=4
$wr=[object[]]@($true,$p,[uint32]19,$lease,$null);Check ($wrap.Invoke($null,$wr)) 'shape source'
Check (Test-WorldShape $p $false) 'legacy envelope'
Check (Test-WorldShape $wr[4] $true) 'negotiated full envelope'
Check (!(Test-WorldShape $wr[4] $false)) 'no peer negotiation'
$fake=$p.Clone();$fake[20]=5;Check (!(Test-WorldShape $fake $false)) 'kind 5 in canonical-length packet'
foreach($idx in 0,7,22,120,121,122,123,136,143){
 $bad=$wr[4].Clone();$bad[$idx]=$bad[$idx] -bxor 128;Check (!(Test-WorldShape $bad $true)) "bad routed shape byte $idx"
}
foreach($role in 2,3){$bad=$wr[4].Clone();$bad[121]=$role;Check (!(Test-WorldShape $bad $true)) "reserved routed role $role"}
Check (!(Test-WorldShape ([byte[]]($wr[4]+0)) $true)) 'routed extra trailer byte'
"PASS association codec/layout/route and envelope shape checks=$n (not renderer handoff tests)"
