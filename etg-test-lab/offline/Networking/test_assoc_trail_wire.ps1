#requires -Version 7.0
param([string]$Product, [string]$GameRoot)
$ErrorActionPreference = 'Stop'
$assembly = if ($Product) {
    if ($GameRoot) {
        foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll') {
            [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
        }
        Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
            Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
            ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
    }
    [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
} else {
    [Reflection.Assembly]::Load((& "$PSScriptRoot/AssocTrailProjection.ps1"))
}
$team = $assembly.GetType('EtgMultiplayer.TeamEntryWire',$true)
$codec = $assembly.GetType('EtgMultiplayer.CompatBeamMeshCodec',$true)
$internal = [Reflection.BindingFlags]'Static,NonPublic'
$wrap = $codec.GetMethod('TryWrapTrail',$internal)
$read = $codec.GetMethod('TryNormalizeTrail',$internal)
$checks = 0
function Check($ok,$name) {
    if (!$ok) { throw "FAIL $name" }
    $script:checks++
}
foreach ($length in 67,68,69,70) {
    $packet = [byte[]]::new($length)
    $packet[52] = 0x20
    $want = if ($length -eq 68) { 52 } elseif ($length -eq 69) { 53 } else { -1 }
    Check ($team::CatalogOffset($packet) -eq $want) "offset $length"
}
$packet = [byte[]]::new(69)
foreach ($marker in 0,1,16,32,33,255) {
    $packet[52] = $marker
    Check (($team::CatalogOffset($packet) -eq 53) -eq ($marker -eq 32)) "marker $marker"
}
$lease = [uint64]0x0102030405060708
$validate = [Func[byte[],bool]]{param([byte[]]$bytes) $bytes[0] -eq 171}
foreach ($kind in 1,2,3,4) {
    $length = if ($kind -eq 4) { 80 } else { 120 }
    $packet = [byte[]]::new($length)
    $packet[0]=171; $packet[4]=0x79; $packet[6]=if ($kind -eq 4) { 1 } else { 4 }
    $packet[26]=4; $packet[20]=$kind
    $source = [object[]]@($true,$packet,[uint32]7,$lease,$null)
    Check ($wrap.Invoke($null,$source)) "wrap $kind"
    $wire = $source[4]
    Check ($wire.Length -eq $length+24 -and $wire[20] -eq 5 -and $wire[$length] -eq $kind -and
        $wire[$length+1] -eq 1 -and $wire[$length+2] -eq 255 -and $wire[$length+3] -eq 255 -and
        $wire[$length+8] -eq 8 -and $wire[$length+15] -eq 1) "wire $kind"
    $decode = [object[]]@($true,$wire,$validate,$null,[uint32]0,[uint64]0)
    Check ($read.Invoke($null,$decode) -and [Convert]::ToBase64String($decode[3]) -ceq [Convert]::ToBase64String($packet) -and
        $decode[4] -eq 7 -and $decode[5] -eq $lease) "roundtrip $kind"
    $decode[0] = $false
    Check (!$read.Invoke($null,$decode)) 'unnegotiated'
    $decode[0] = $true
    foreach ($index in 0,22,$length,($length+1),($length+2),($length+3),($length+16),($length+20)) {
        $bad = $wire.Clone()
        $bad[$index] = if ($index -eq $length+2 -or $index -eq $length+3) { 0 } else { 250 }
        $decode[1] = $bad
        Check (!$read.Invoke($null,$decode) -and $null -eq $decode[3] -and $decode[4] -eq 0 -and $decode[5] -eq 0) "mutation $kind/$index"
    }
    foreach ($offset in 4,8) {
        $decode[1] = $wire.Clone()
        [Array]::Clear($decode[1],$length+$offset,$offset)
        Check (!$read.Invoke($null,$decode)) "zero $offset"
    }
    foreach ($role in 2,3) {
        $decode[1] = $wire.Clone()
        $decode[1][$length+1] = $role
        Check (!$read.Invoke($null,$decode)) "disabled role $role"
    }
    $decode[1] = [byte[]]($wire+0)
    Check (!$read.Invoke($null,$decode)) 'trailing'
}

$routeRead = $codec.GetMethod('TryReadRoute',$internal)
$policy = $codec.GetNestedType('TrailPacket',[Reflection.BindingFlags]'NonPublic')
$select = $policy.GetMethod('ForRecipient',[Reflection.BindingFlags]'Instance,NonPublic')
foreach ($length in 120,1072) {
    $plain = [byte[]]::new($length)
    $plain[0]=171; $plain[4]=121; $plain[6]=[byte](($length-64)/14); $plain[20]=1; $plain[26]=$plain[6]
    foreach ($sender in $false,$true) {
        $source = [object[]]@($true,$plain,[uint32]19,$lease,$null)
        Check ($wrap.Invoke($null,$source)) 'source make'
        foreach ($carries in $false,$true) {
            $inputPacket = if ($carries) { ,$source[4] } else { ,$plain }
            $route = [object[]]@($sender,$inputPacket,$validate,$null)
            $ok = $routeRead.Invoke($null,$route)
            Check ($ok -eq (!$carries -or $sender)) 'source negotiation'
            if (!$ok) { continue }
            foreach ($recipient in $false,$true) {
                $actual = $select.Invoke($route[3],[object[]]@($recipient))
                $expect = if ($carries -and $recipient) { ,$source[4] } else { ,$plain }
                Check ([Convert]::ToBase64String($actual) -ceq [Convert]::ToBase64String($expect)) "recipient src=$sender associated=$carries dst=$recipient"
            }
        }
    }
}

$envRead = $assembly.GetType('EtgMultiplayer.WorldEnvelopeReceiver',$true).GetMethod('Read',$internal)
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$envWrite = $assembly.GetType('EtgMultiplayer.EnvelopeCodec',$true).GetMethod('Write',$static)
$protocol = $assembly.GetType('EtgMultiplayer.WireProtocol',$true)
$revision = [byte]$protocol.GetField('Revision',$static).GetRawConstantValue()
$floor = [byte]$protocol.GetField('ScopeFloor',$static).GetRawConstantValue()
$run = [byte]$protocol.GetField('ScopeRun',$static).GetRawConstantValue()
$magic = [uint32]$protocol.GetField('Magic',$static).GetRawConstantValue()
function Test-WorldShape([byte[]]$inner,[bool]$negotiated,[byte]$scope=$floor) {
    $envelope = $envWrite.Invoke($null,[object[]]@($inner,$scope,[ushort]9,[uint32]14,[guid]'994ed39c-7f0b-4ea0-9cac-990410b72801',[uint32]42))
    $pad = [byte[]]::new($envelope.Length+13)
    [Array]::Copy($envelope,0,$pad,7,$envelope.Length)
    $range = [object[]]@($pad,7,$envelope.Length,$null,$null,0,$negotiated)
    $envRead.Invoke($null,$range).ToString() -eq 'Complete'
}
$packet = [byte[]]::new(120)
[BitConverter]::GetBytes($magic).CopyTo($packet,0)
$packet[4]=121; $packet[6]=4; $packet[7]=$revision; $packet[20]=1; $packet[26]=4
$source = [object[]]@($true,$packet,[uint32]19,$lease,$null)
Check ($wrap.Invoke($null,$source)) 'shape source'
$wire = $source[4]
Check (Test-WorldShape $packet $false) 'legacy envelope'
Check (Test-WorldShape $wire $true) 'negotiated full envelope'
Check (!(Test-WorldShape $wire $false)) 'no peer negotiation'
Check (!(Test-WorldShape $wire $true $run)) 'associated trail cannot use run scope'
$fake = $packet.Clone()
$fake[20] = 5
Check (!(Test-WorldShape $fake $false)) 'kind 5 in canonical-length packet'
foreach ($index in 0,7,22,120,121,122,123,136,143) {
    $bad = $wire.Clone()
    $bad[$index] = $bad[$index] -bxor 128
    Check (!(Test-WorldShape $bad $true)) "bad routed shape byte $index"
}
foreach ($role in 2,3) {
    $bad = $wire.Clone()
    $bad[121] = $role
    Check (!(Test-WorldShape $bad $true)) "reserved routed role $role"
}
Check (!(Test-WorldShape ([byte[]]($wire+0)) $true)) 'routed extra trailer byte'
"PASS association codec/layout/route and envelope shape checks=$checks (not renderer handoff tests)"
