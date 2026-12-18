$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$wire = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPlayerDownwellAfterImageWire.cs')
$legacy = Get-Content -Raw "$PSScriptRoot/../../support/PlayerDownwellAfterImageWireTests.cs"
$harness = @'
namespace UnityEngine {
 public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
 public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} }
 public struct Color { public float r,g,b,a; public Color(float x,float y,float z,float w){r=x;g=y;b=z;a=w;} }
}
namespace EtgMultiplayer {
 using W=EtgMultiplayer.PlayerDownwellAfterImageWire;
 using F=EtgMultiplayer.PlayerDownwellAfterImageWire.Frame;
 // Offline substitutes for Unity and the existing little-endian protocol primitives.
 static class WireProtocol { public const int MaxInnerPayload=1200-36; public const uint Magic=0x4D475445; }
 static class ProjectileWire {
  public static void WriteUInt32(byte[] b,int p,uint v){BitConverter.GetBytes(v).CopyTo(b,p);}
  public static void WriteUInt16(byte[] b,int p,ushort v){BitConverter.GetBytes(v).CopyTo(b,p);}
  public static void WriteSingle(byte[] b,int p,float v){BitConverter.GetBytes(v).CopyTo(b,p);}
 }
 public static class DownwellCheck {
  static void Check(bool ok,string label){if(!ok) throw new Exception(label);}
  static void Reject(byte[] data,int pos,byte v){
   byte[] b=(byte[])data.Clone(); b[pos]=v; Check(!W.Valid(b,255),"bad byte "+pos);
  }
  public static void Run(){
   Check(Legacy.PlayerDownwellAfterImageWireTests.Main()==0,"legacy");
   var input=new List<F>(); var output=new List<F>();
   int n,bytes=0;
   for(int i=1;i<=8;i++){
    F f=new F{Slot=2,Source=4,Generation=7,Instance=(uint)i,Sequence=(uint)(i+10),SourceTick=(uint)(i+20),
     Flags=(ushort)(i%2==0?3:1),Sprite=(ushort)i,CollectionGuid=new string('g',32),Shader="Brave/AfterImage",
     Position=new Vector3(i,2,3),Euler=new Vector3(3,i,4),TransformScale=new Vector3(1,2,i),
     SpriteScale=new Vector3(i,1,1),Height=i,Remaining=i/10f,Lifetime=i+2,SortingOrder=-3};
    input.Add(f);
    bytes+=W.Encode(f,255,false).Length;
    byte[] b=W.EncodeBatch(input,0,255,out n);
    Check(n==i && W.Valid(b,255),"count");
    W.ReadValidated(b,output);
    Check(output.Count==i,"scratch");
    for(int j=0;j<i;j++)
     foreach(var field in typeof(F).GetFields(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic))
      Check(object.Equals(field.GetValue(input[j]),field.GetValue(output[j])),field.Name);
   }
   byte[] batch=W.EncodeBatch(input,0,255,out n);
   Check(batch.Length<bytes && n==8,"reduction");
   Console.WriteLine("8 packets {0} B -> 1 packet {1} B (inner)",bytes,batch.Length);
   Reject(batch,0,0);Reject(batch,4,0);Reject(batch,6,0);Reject(batch,38,0);Reject(batch,38,7);
   Reject(batch,192,128);Reject(batch,224,1);Reject(batch,20,32);Reject(batch,batch.Length-64,0);
   var bad=(byte[])batch.Clone();BitConverter.GetBytes(float.NaN).CopyTo(bad,bad.Length-4);
   Check(!W.Valid(bad,255),"NaN");
   var padded=new byte[batch.Length+2];batch.CopyTo(padded,1);
   Check(W.ValidRange(padded,1,batch.Length,255) && !W.ValidRange(padded,1,batch.Length+1,255)
    && !W.ValidRange(batch,-1,batch.Length,255) && !W.ValidRange(batch,0,batch.Length-1,255),"range");
   input[3].Color=new Color(1e-9f,0,0,0);
   W.EncodeBatch(input,0,255,out n); Check(n==3,"color split");
   input[3].Color=new Color();
   input[1].SortingOrder++; W.EncodeBatch(input,0,255,out n);Check(n==1,"sort split");input[1].SortingOrder--;
   for(int i=0;i<20;i++)input.Add(input[0].Copy());
   int packets=0;
   for(int start=0;start<input.Count;){
    var p=W.EncodeBatch(input,start,255,out n);
    Check(n>0 && W.Valid(p,255) && (start+n==input.Count || p.Length+76>WireProtocol.MaxInnerPayload),"payload");
    start+=n;packets++;
   }
   Check(packets==3,"payload split");
   input[0].Flags=W.NativeDestroyed;
   byte[] terminal=W.Encode(input[0],255,true);
   Check(terminal[4]==0x24 && terminal.Length==240 && terminal[38]==0 && W.Valid(terminal,255),"terminal");
   Console.WriteLine("PASS round trips, splits, malformed ranges, lifecycle");
  }
 }
}
'@
Add-Type -TypeDefinition ($wire + "`nnamespace Legacy {`n" + $legacy + "`n}`n" + $harness) -CompilerOptions '/langversion:5'
[EtgMultiplayer.DownwellCheck]::Run()
