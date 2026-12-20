$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$codec = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCompatBeamRelay.cs')
$mesh = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPlayerMeshes.cs')
$start = $mesh.IndexOf('private static readonly FieldInfo StraightReflection')
$gate = $mesh.Substring($start,$mesh.IndexOf('private byte[] BuildPlayerMeshPacket', $start)-$start)
$charge = @([regex]::Matches($mesh,'(?ms)^            public static Func<BasicBeamController, bool> ChargeGetter\(\).*?^            \}'))
if ($charge.Count -ne 1) { throw 'Expected one production beam charge getter' }
$gate = $gate.Replace('TrackedLocalBeam.ChargeGetter()','ChargeGetter()') + [Environment]::NewLine + $charge[0].Value
$fixture = @'
namespace EtgMultiplayer {
using System.Reflection;
class CompatPickupWireMap {
 public int ToWirePickupId(int n,bool g){return -1;}
 public int FromWirePickupId(int n,bool g){return -1;}
 public object ShadowGun(int n){return null;}
}
public static class StraightFixture {
 class AccessTools { public static FieldInfo Field(Type t,string n){return t.GetField(n);} }
 public class BasicBeamController {
  public enum BeamBoneType { Straight, Curved }
  public BeamBoneType boneType;
  public bool usesChargeDelay;
  public object m_reflectedBeam;
 }
 class TrackedLocalBeam {
  public object beam, bodySprite=new object();
  public bool isSubBeam, reflected=false;
 }
 class LocalPlayerMesh {
  public TrackedLocalBeam trackedBeam;
  public object sprite;
  public bool isSubSprite=false;
  public int vertexCount=4;
  public LocalPlayerMesh frame {get{return this;}}
 }
 GATE_HERE
 static void Check(bool ok,string name){if(!ok) throw new Exception(name);}
 static CompatBeamVertex[] scratch=new CompatBeamVertex[4];
 static bool Decode(byte[] b){
  CompatBeamMeshHeader h;
  return CompatBeamMeshCodec.TryDecodeStraightBeam(b,123,9,8,0,null,scratch,out h)
   && h.Id==1 && h.PosX==10 && h.PosY==20 && h.Layer==3 && h.SortingOrder==-7;
 }
 public static string Run(){
  BasicBeamController beam=new BasicBeamController();
  TrackedLocalBeam t=new TrackedLocalBeam{beam=beam};
  LocalPlayerMesh m=new LocalPlayerMesh{trackedBeam=t,sprite=t.bodySprite};
  Check(IsEligibleStraightBeamModel(m),"straight");
  beam.boneType=BasicBeamController.BeamBoneType.Curved;
  Check(!IsEligibleStraightBeamModel(m),"curve");
  beam.boneType=BasicBeamController.BeamBoneType.Straight;
  beam.m_reflectedBeam=beam;
  Check(!IsEligibleStraightBeamModel(m),"reflection");
  beam.m_reflectedBeam=null; beam.usesChargeDelay=true;
  Check(!IsEligibleStraightBeamModel(m),"charge");
  beam.usesChargeDelay=false;t.isSubBeam=true;
  Check(!IsEligibleStraightBeamModel(m),"sub");
  CompatBeamMeshHeader h=new CompatBeamMeshHeader{Id=1,Sequence=2,Slot=1,Kind=3,WireGunId=65535,
    Pattern=0 | 4 | 32 | 128 | 256 | 3072, PosX=10,PosY=20,Layer=3,SortingOrder=-7};
  CompatBeamVertex[] v=new CompatBeamVertex[4];
  for(int i=0;i<4;i++){
   v[i].X=(i&1)*5; v[i].Y=i<2?-1:1; v[i].U=i&1; v[i].V=i>>1; v[i].A=255;
  }
  byte[] b=new byte[80];
  Check(CompatBeamMeshCodec.TryEncodeStraightBeam(123,9,h,v,8,b) && Decode(b),"roundtrip");
  for(int i=0;i<4;i++) Check(scratch[i].X==v[i].X && scratch[i].Y==v[i].Y
   && scratch[i].U==v[i].U && scratch[i].V==v[i].V && scratch[i].A==255,"geometry");
  v[3].Y+=.1f;
  Check(!CompatBeamMeshCodec.TryEncodeStraightBeam(123,9,h,v,8,b),"bent");
  foreach(int offset in new int[]{28,32,36,40,44,48,52,56}){
   byte[] bad=(byte[])b.Clone(); BitConverter.GetBytes(float.NaN).CopyTo(bad,offset);
   Check(!Decode(bad),"nan");
  }
  foreach(int offset in new int[]{40,48,52,79,6,20}){
   byte[] bad=(byte[])b.Clone(); Array.Clear(bad,offset,offset>=40 && offset<79?4:1);
   Check(!Decode(bad),"zero");
  }
  byte[] extra=new byte[81]; b.CopyTo(extra,0);
  Check(!Decode(extra) && !Decode(new byte[79]),"length");
  for(int i=0;i<1000;i++) Decode(b);
  long start=GC.GetAllocatedBytesForCurrentThread();
  for(int i=0;i<10000;i++) Check(Decode(b),"decode");
  long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
  Check(bytes==0,"allocation");
  return "PASS gate, roundtrip, geometry, malformed; quad bytes "+CompatBeamMeshCodec.PacketLength(4)
    +" -> "+b.Length+" (-33.3%); 10000 decodes allocated "+bytes+" B";
 }
}
}
'@
$slice = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPacketSlice.cs')
Add-Type -TypeDefinition ($codec + [Environment]::NewLine + $slice.Substring($slice.IndexOf('namespace EtgMultiplayer')) + [Environment]::NewLine + $fixture.Replace('GATE_HERE',$gate)) -CompilerOptions '/langversion:5'
[EtgMultiplayer.StraightFixture]::Run()
