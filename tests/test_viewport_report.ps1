#requires -Version 7.0
param([string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'))
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$wanted = [ordered]@{
    'EtgMultiplayerEnemyViews.cs' = @('MsgPlayerViewport','PlayerViewportSize','BuildPlayerViewport','IsCompletePlayerViewport')
    'EtgMultiplayerIdentity.cs' = @('ReadParticipantId','ProtocolRevision')
    'EtgMultiplayerMod.cs' = @('Magic','MaxPeers')
}
$parts = foreach ($file in $wanted.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory $file)))
    $members = ($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
    $names = $wanted[$file]
    if ($file -eq 'EtgMultiplayerEnemyViews.cs' -and $members.Identifier.ValueText -ccontains 'IsCompletePlayerViewportSlice') {
        $names += 'IsCompletePlayerViewportSlice'
    }
    foreach ($name in $names) {
        $member = @($members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($member.Count -ne 1) { throw "Expected one $file / $name" }
        $member[0].ToString()
    }
}
$protocol = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'))
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocol).GetRoot()
$revision = ($root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }).Members |
    Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'Revision' }
$parts += 'private static class WireProtocol {' + $revision.ToString() + '}'
$parts += & "$PSScriptRoot/extract_envelope_guid.ps1" $protocol
$wire = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'))
if ($parts -match 'IsCompletePlayerViewportSlice\(') {
    $slice = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs')))
    $wire += "`n" + ($slice.GetRoot().Members.ToFullString() -join "`n")
}
$fixture = @'
namespace EtgMultiplayer {
public static class ViewportReportChecks {
    struct Rect { public float xMin,yMin,xMax,yMax; }
    /*PRODUCT*/
    static void Check(bool condition,string name) { if(!condition) throw new Exception(name); }
    static readonly Guid process=new Guid("d79c5103-12ff-89aa-83ab-541029ef06d4");
    static byte[] packetSink;
    static void Shape(float x0,float y0,float x1,float y1,bool valid) {
        var rect=new Rect {xMin=x0,yMin=y0,xMax=x1,yMax=y1};
        byte[] packet=BuildPlayerViewport(2,process,0xf123abcd,rect);
        Check(packet.Length==44 && BitConverter.ToUInt32(packet,0)==0x4d475445 && packet[4]==0x7b && packet[5]==2 && packet[6]==0 && packet[7]==ProtocolRevision,"fixed header");
        Check(ReadParticipantId(packet,8)==process && BitConverter.ToUInt32(packet,24)==0xf123abcd,"id and sequence");
        float[] expected={x0,y0,x1,y1};
        for(int i=0;i<4;i++) Check(BitConverter.ToInt32(packet,28+4*i)==BitConverter.SingleToInt32Bits(expected[i]),"coordinate field "+i);
        Check(IsCompletePlayerViewport(packet)==valid,"rectangle "+x0+","+y0+","+x1+","+y1);
    }
    public static void Run() {
        Shape(-11.125f,-6.5f,12.875f,5.5f,true);
        Shape(-1000000,-1000000,-999999,-999744,true); Shape(999744,999999,1000000,1000000,true);
        Shape(-1000001,0,-1000000,1,false); Shape(0,-1000001,1,-1000000,false);
        Shape(1000000,0,1000001,1,false); Shape(0,1000000,1,1000001,false);
        Shape(0,0,0.99f,1,false); Shape(0,0,1,0.99f,false); Shape(0,0,256.125f,1,false); Shape(0,0,1,256.125f,false);
        Shape(5,0,2,12,false); Shape(0,5,12,2,false);
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity}) {
            Shape(bad,0,10,10,false); Shape(0,bad,10,10,false); Shape(0,0,bad,10,false); Shape(0,0,10,bad,false);
        }
        var bounds=new Rect{xMin=1,yMin=2,xMax=20,yMax=30};
        Check(!IsCompletePlayerViewport(BuildPlayerViewport(0,process,1,bounds)) && !IsCompletePlayerViewport(BuildPlayerViewport(4,process,1,bounds)),"non-player slot");
        Check(!IsCompletePlayerViewport(BuildPlayerViewport(1,Guid.Empty,1,bounds)),"empty process");
        byte[] packet=BuildPlayerViewport(3,process,uint.MaxValue,bounds);
        byte[] next=BuildPlayerViewport(1,process,1,bounds);
        Check(!Object.ReferenceEquals(packet,next) && packet[5]==3 && BitConverter.ToUInt32(packet,24)==uint.MaxValue,"each report owns its packet");
        Check(IsCompletePlayerViewport(packet),"last client slot");
        packet[6]=1; Check(!IsCompletePlayerViewport(packet),"reserved field");packet[6]=0;
        packet[7]^=1; Check(!IsCompletePlayerViewport(packet),"revision");packet[7]^=1;
        byte[] truncated=new byte[43], extended=new byte[45];
        Array.Copy(packet,truncated,truncated.Length); Array.Copy(packet,extended,packet.Length);
        Check(!IsCompletePlayerViewport(truncated) && !IsCompletePlayerViewport(extended),"exact size");
        const int n=2048;
        for(int i=0;i<512;i++) {packetSink=BuildPlayerViewport(1,process,(uint)i,bounds);IsCompletePlayerViewport(packet);}
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<n;i++) {packetSink=new byte[44]; Array.Copy(process.ToByteArray(),0,packetSink,8,16);}
        long owned=GC.GetAllocatedBytesForCurrentThread()-start;
        start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<n;i++) packetSink=BuildPlayerViewport(1,process,(uint)i,bounds);
        long built=GC.GetAllocatedBytesForCurrentThread()-start;
        int accepted=0; start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<n;i++) if(IsCompletePlayerViewport(packet)) accepted++;
        long validated=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("reports="+n+" ownedPacketAndGuidBytes="+owned+" buildBytes="+built+" shapeBytes="+validated+" accepted="+accepted);
        Check(built<=owned && validated==0 && accepted==n,"writer should not exceed packet and GUID allocations; shape should allocate nothing");
    }
}}
'@
Add-Type -TypeDefinition ($wire + "`n" + $fixture.Replace('/*PRODUCT*/',($parts -join "`n")))
[EtgMultiplayer.ViewportReportChecks]::Run()
'VIEWPORT_REPORT PASS (wire only; no Unity camera, network, or frame-time measurement)'
