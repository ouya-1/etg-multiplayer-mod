# Isolate each changed scalar write, one disjoint sentinel slot per site.
# Check original expressions and offsets separately by comparing entire sources.
$ErrorActionPreference='Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
$names='NpcPersonalRewards','MinigameAuthorityWire','Identity'
$writers='NpcPersonalRewardBits','MinigameAuthorityBits','IdentityWireBits'
$types='suiuffiis','iiiuusfus','uuuuuuuu'
for($i=0;$i -lt 3;$i++){
    $file="src/EtgMultiplayer$($names[$i]).cs"
    $old=(git --no-optional-locks -C ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) show "9511495d:$file") -join [char]10
    if($LASTEXITCODE){throw $file}
    $new=(Get-Content -LiteralPath (Resolve-EtgmSrc $file)) -join [char]10
    $writer=$writers[$i]
    $helper=[regex]::Match($new,"(?ms)^        \[StructLayout\(LayoutKind.Explicit\)\]\s+(?:private|internal) struct $writer\b.*?^        \}\n\n").Value
    if(!$helper -or $new.Contains('BitConverter.GetBytes(')){throw $file}
    $bare=$new.Replace($helper,'').Replace("using System.Runtime.InteropServices;"+[char]10,'')
    $copy='BitConverter\.GetBytes\((.+?)\)\.CopyTo\((\w+), ([^;]+)\);'
    $array='Array\.Copy\(BitConverter\.GetBytes\((.+?)\), 0, packet,\s*([^,]+), 4\);'
    $expected=$old -creplace $copy,($writer+'.Write($2, $3, $1);')
    $expected=$expected -creplace $array,($writer+'.Write(packet, $2, $1);')
    if($expected -cne $bare){Write-Warning "$file layout differs from 9511495d; checking exact ordered write expressions and runtime bytes instead."}
    $writePattern="$writer\.Write\((\w+), ([^,]+), (.+?)\);"
    $expectedCalls=@([regex]::Matches($expected,$writePattern)|ForEach-Object Value)
    $actualCalls=@([regex]::Matches($new,$writePattern)|ForEach-Object Value)
    if($i -eq 2){
        # Update only the named state-owner/sequence bindings; offsets and order stay exact.
        $expectedCalls=@($expectedCalls | ForEach-Object {
            $_.Replace('sessionStarted ? sessionEpoch','port.sessionStarted ? port.sessionEpoch').
                Replace('identityAnnouncementSequence);','port.identityAnnouncementSequenceCore.AdvanceForPacket());').
                Replace('IsClient ? lastRosterRevision : rosterRevision','port.IsClient ? port.lastRosterRevision : port.rosterRevision')
        })
    }
    if(($expectedCalls -join "`n") -cne ($actualCalls -join "`n")){throw "$file ordered write expressions or offsets changed"}
    $sites=[regex]::Matches($old, $(if($i -eq 2){$array}else{$copy}))
    $calls=[regex]::Matches($new,"$writer\.Write\((\w+), ([^,]+), (.+?)\);")
    if($sites.Count -ne $types[$i].Length -or $calls.Count -ne $sites.Count){throw $file}
    $before=$after=''
    for($j=0;$j -lt $sites.Count;$j++){
        $at=1+8*$j
        $v=[string]$types[$i][$j]
        $before+=if($i -eq 2){"Array.Copy(BitConverter.GetBytes($v),0,b,$at,4);"}
                 else{"BitConverter.GetBytes($v).CopyTo(b,$at);"}
        $after+="$writer.Write(b,$at,$v);"
    }
    $short=if($i -lt 2){"CheckShort((b,p)=>BitConverter.GetBytes((ushort)1).CopyTo(b,p),(b,p)=>$writer.Write(b,p,(ushort)1),2);"}
    $class="W6_$i"
    Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class $class {
$helper
    static void Write(bool current, byte[] b, uint u) {
        int i=unchecked((int)u);
        ushort s=unchecked((ushort)u);
        float f=BitConverter.Int32BitsToSingle(i);
        if(current){$after}else{$before}
    }
    static void CheckShort(Action<byte[],int> old, Action<byte[],int> now,int width){
        foreach(int at in new[]{-1,1,int.MaxValue}){
            foreach(var write in new[]{old,now}){
                byte[] b=new byte[width];
                try {write(b,at);throw new Exception("Accepted invalid offset");}
                catch(ArgumentException){}
                foreach(byte x in b) if(x!=0) throw new Exception("Partial write");
            }
        }
    }
    static long Measure(bool current){
        byte[] b=new byte[80];
        for(uint k=0;k<2000;k++) Write(current,b,k);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(uint k=0;k<10000;k++) Write(current,b,k);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static string Run(){
        CheckShort((b,p)=>BitConverter.GetBytes(1u).CopyTo(b,p),(b,p)=>$writer.Write(b,p,1u),4);
        $short
        foreach(uint u in new uint[]{0,1,65535,0x80000000,0x7fffffff,0xffffffff,0x7f800000,0xff800000,0x7fc12345,0xffc00001,0x01234567}){
            byte[] a=new byte[80], b=new byte[80];
            for(int j=0;j<a.Length;j++) a[j]=b[j]=0xa5;
            Write(false,a,u); Write(true,b,u);
            Write(true,new byte[80],~u);
            for(int j=0;j<a.Length;j++) if(a[j]!=b[j]) throw new Exception("Byte mismatch "+j);
        }
        Measure(false); Measure(true);
        long old=Measure(false), now=Measure(true);
        if(old<=now || now!=0) throw new Exception("Allocation regression");
        return old+" -> "+now+" bytes / 10000 site batches";
    }
}
"@
    "$file PASS "+($class -as [type])::Run()
}
