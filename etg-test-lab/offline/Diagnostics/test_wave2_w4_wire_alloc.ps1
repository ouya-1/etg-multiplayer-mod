# Offline C# 5 differential test. Only packet construction is extracted; Unity inputs are scalars.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '../../..')
function Grab($source,$pattern) {
    $m=[regex]::Match($source,$pattern,'Singleline')
    if (!$m.Success) { throw "Missing fragment: $pattern" }
    $m.Value
}
$code=@'
using System;
using System.Runtime.InteropServices;
public static class WireProtocol { public const uint Magic=0x89abcdef; public const byte Revision=255; }
'@
$checks=''
foreach($name in 'GunSoulReset','BossFlagProgress','BigShotgun','BabyDragunWire'){
    $path="src/EtgMultiplayer$name.cs"
    $base=(git show "dd062deb:$path") -join [Environment]::NewLine
    if($LASTEXITCODE){throw $path}
    $now=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
    $count=[regex]::Matches($base,'BitConverter\.GetBytes\(').Count
    if($now.Contains('BitConverter.GetBytes(')){throw $path}
    Write-Host "$name $count -> 0"
    $cases=1
    foreach($version in 'Old','New'){
        $s=if($version -eq 'Old'){$base}else{$now}
        $type="$version$name"
        $helper=''
        if($version -eq 'New'){
            $helper=Grab $s '\[StructLayout\(LayoutKind.Explicit\)\].*?\n        }'
        }
        if($name -eq 'BabyDragunWire'){
            $cases=8
            $birth=Grab $s 'public const byte Message.*?public static byte\[\] BuildTerminal.*?\n        }'
            $header=Grab $s 'private static void WriteHeader.*?\n        }'
            $code+=@"
public static class $type {
$birth
$header
$helper
public static byte[] Encode(int k,uint x,float f){
    if(k==1) return BuildTerminal(x,2,3,3,255);
    return BuildBirth(x,~x,3,k==2?0:int.MaxValue,k==3?0:k==4?21:k==5?1:20,
        (int)x,~(int)x,(byte)(k==6?4:3),255);
}
}
"@
            continue
        }
        # Retain actual packet allocation, byte assignments, offsets and side effects.
        $blocks=[regex]::Matches($s,'byte\[\] (?:packet|ack) = new byte\[(?:12|16|20|EnvironmentPacketSize)\];\s*(?=(?:Array.Copy|BitConverter.GetBytes|new \w+Bytes)).*?(?=\s+(?:SendWorldPacket\(|(?:plugin\.)?pendingGunSoulBonfire\s*=|bool personal = UsesCurrentBossProgressCharacter\(|recipients.Add\(|Dictionary<PeerHandle|DispatchEnvironmentRequest\())','Singleline')
        $cases=$blocks.Count
        if($cases -ne @{'GunSoulReset'=3;'BossFlagProgress'=2;'BigShotgun'=1}[$name]){throw "Blocks $name $cases"}
        if ($name -eq 'GunSoulReset' -and $version -eq 'New') {
            # Pair by the real case identity, not by declaration/file order.
            $clientAck = @($blocks | Where-Object {$_.Value.StartsWith('byte[] packet = new byte[12]') -and $_.Value.Contains('GunSoulResetWire.AckMessage')})
            $bonfire = @($blocks | Where-Object {$_.Value.Contains('GunSoulResetWire.BonfireMessage')})
            $hostAck = @($blocks | Where-Object {$_.Value.StartsWith('byte[] ack = new byte[12]') -and $_.Value.Contains('GunSoulResetWire.AckMessage')})
            if ($clientAck.Count -ne 1 -or $bonfire.Count -ne 1 -or $hostAck.Count -ne 1) { throw 'Ambiguous GunSoul packet writer roles' }
            $blocks = @($clientAck[0],$bonfire[0],$hostAck[0])
            $inc = [regex]::Matches($s,'\+\+localBonfireSequence;(?=\s*QueueNotification\()')
            if ($inc.Count -ne 1) { throw 'Bonfire sequence must advance before queueing' }
        }
        $body=''
        for($k=0;$k -lt $cases;$k++){
            $block=$blocks[$k].Value.Replace('GunSoulResetWire.','').Replace('plugin.','')
            $block=$block -creplace '(peer|targetPeer)\.originBinding','binding' -creplace '(?:room\.x|(?:room|owner\.CurrentRoom)\.area\.basePosition\.x)','coordX' -creplace '(?:room\.y|(?:room|owner\.CurrentRoom)\.area\.basePosition\.y)','coordY'
            $block=$block.Replace('owner.CenterPosition.x','f').Replace('owner.CenterPosition.y','f').Replace('controller.SuckRadius','f')
            $result=if($block.StartsWith('byte[] ack')){'ack'}else{'packet'}
            $advance = if ($name -eq 'GunSoulReset' -and $version -eq 'New' -and $k -eq 1) { $inc[0].Value } else { '' }
            $body+="if(k==$k){$advance $block return $result;}"
        }
        $code+=@"
public static class $type {
$helper
// Stand-ins for constants outside these four files. 40 covers the last field.
const int EnvironmentPacketSize=40;
const uint Magic=WireProtocol.Magic;
const byte AckMessage=1,BonfireMessage=2,ProtocolRevision=255,MsgBossFlagProgress=3,
    CoopPastCultistRewardProgress=4,MsgEnvironmentState=5,EnvironmentTrapRequest=6,BigShotgunEnvironmentKind=7;
public static byte[] Encode(int k,uint x,float f){
    uint sequence=x,localBonfireSequence=x,eventId=x,binding=~x,transaction=x;
    int id=(int)x,flag=(int)x,coordX=(int)x,coordY=~(int)x;
    byte phase=(byte)x,kind=(byte)x,mySlot=(byte)x;
    bool grantAltCostume=(x&1)!=0;
    $body
    throw new ArgumentException();
}
}
"@
    }
    $checks+="Check(""$name"",Old$name.Encode,New$name.Encode,$cases);"
}
$code+=@'
public static class W4 {
    delegate byte[] Encoder(int k,uint x,float f);
    static long Measure(Encoder encode,int cases){
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) for(int k=0;k<cases;k++)
            GC.KeepAlive(encode(k,1234567,-2.5f));
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    static void Check(string name,Encoder old,Encoder now,int cases){
        uint[] values={0,1,2,32767,32768,65535,0x7fffffff,0x80000000,0xffffffff,
            0x7f800000,0xff800000,0x7fc12345,0xffc12345,0xc0200000};
        foreach(uint x in values) for(int k=0;k<cases;k++){
            float f=BitConverter.ToSingle(BitConverter.GetBytes(x),0);
            byte[] a=old(k,x,f),b=now(k,x,f),c=now(k,x,f);
            if(a==null && b==null && c==null) continue;
            if(a==null || b==null || c==null || b==c || a.Length!=b.Length || a.Length!=c.Length)
                throw new Exception(name+" ownership or length");
            c[0]^=255;
            for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception(name+" mismatch "+k+" @"+i);
        }
        Measure(old,cases); Measure(now,cases);
        long a0=Measure(old,cases),a1=Measure(now,cases);
        Console.WriteLine("{0}: PASS {1} -> {2} bytes / 10000 sets",name,a0,a1);
        if(a1>=a0) throw new Exception("No savings: "+name);
    }
    public static void Run(){
'@
$code+=$checks+'}}'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0219'
[W4]::Run()
