#requires -Version 7
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Types($file) {
    $src=[IO.File]::ReadAllText((Join-Path $root $file))
    $tree=[CSharpSyntaxTree]::ParseText($src,[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5))
    if (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count) {throw 'C#5 syntax'}
    $tree.GetRoot().DescendantNodes().Where({$_ -is [ClassDeclarationSyntax]})
}
$types=@(Types 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerStatueEye.cs')
if ($types.Count -ne 1 -or $types[0].Identifier.Text -cne 'StatueEyeVisualReplay' -or $types[0].Modifiers.ToString() -cne 'internal static') {throw 'helper owner'}
$helper=$types[0]
$hosts=@(Types 'src/Presentation/EtgMultiplayerOldKingPresentation.cs').Where({
    $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' -and $_.Parent -is [NamespaceDeclarationSyntax] -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer'
})
if ($hosts.Count -ne 1) {throw 'statue-eye plugin binding owner'}
$plug=$hosts[0]
function Member($type,[string]$name) {
    $hit=@($type.Members.Where({$_.Identifier.Text -ceq $name}));if ($hit.Count -ne 1){throw $name};$hit[0].ToString()
}
if (!(Member $plug TickStatueEyeGlow).Contains('if (statueEyeOwners.Count >= 8) continue;') -or
    !(Member $helper Sample).Contains('if (owner.sources.Count >= 8) throw')) { throw 'owner/source capacity' }
$source=@'
using System;
using System.Collections.Generic;
namespace Dungeonator { internal class RoomHandler {} }
namespace EtgMultiplayer {
internal class AIActor {}
internal struct Vector3 {public Vector3(float x,float y,float z){}}
internal class Quaternion {public static Quaternion Euler(float x,float y,float z){return null;}}
internal struct Color32 {public Color32(byte r,byte g,byte b,byte a){}}
internal class Transform {public Vector3 position,localScale; public Quaternion rotation;}
internal class GameObject {public int layer; public GameObject(string s){} public T AddComponent<T>() where T:new(){return new T();}}
internal class tk2dSpriteDefinition {public bool collider;}
internal class tk2dSpriteCollectionData {public tk2dSpriteDefinition[] spriteDefinitions;}
internal class Renderer {public bool enabled;public object sharedMaterial;}
internal class tk2dSprite {public GameObject gameObject=new GameObject("");public Renderer renderer=new Renderer(); public Transform transform=new Transform();public bool usesOverrideMaterial,ignoresTiltworldDepth,FlipX,FlipY,IsPerpendicular; public float HeightOffGround;public Color32 color;public int writes; public void SetSprite(tk2dSpriteCollectionData c,int frame){writes++;}public void UpdateZDepthAttached(float a,float b,bool c){}}
internal class ReplaySpriteMesh {public static ReplaySpriteMesh For(Dictionary<uint,ReplaySpriteMesh> m,uint id){return m[id]=new ReplaySpriteMesh();}public void Apply(tk2dSprite s,bool p){}}
internal class BeholsterChargeWire {public struct Sprite {public uint Id,Collection;public ushort Frame;public byte R,G,B,A,Flags;public float X,Y,Z,Height,Angle,ScaleX,ScaleY;}public class Frame {public uint Sequence;public Sprite[] Sprites;}}
internal static class StatueEyeVisualReplay {
'@
$source += "`n"+(Member $helper Draw)+"`n"+(Member $helper Retire)+"`n}"
$source+=@'
public class EyeCheck {
private sealed class ChargeTemplate {public bool valid=true;public tk2dSprite source=new tk2dSprite();public Dictionary<uint,tk2dSpriteCollectionData> collections=new Dictionary<uint,tk2dSpriteCollectionData>();}
private class Tail {public Dictionary<int,StatueEyeView> statueEyeViews=new Dictionary<int,StatueEyeView>(); public int statueEyeDrawn;}
private Tail statueEyeTailState=new Tail(); private int retired;
private static ChargeTemplate StatueEyeTemplate(Dungeonator.RoomHandler room){var t=new ChargeTemplate();t.collections[1]=new tk2dSpriteCollectionData{spriteDefinitions=new[]{new tk2dSpriteDefinition(),new tk2dSpriteDefinition{collider=true}}};return t;}
private static bool ChargeCreatesCollider(tk2dSpriteDefinition def){return def.collider;}
private void DestroyChargeSprite(tk2dSprite s){retired++;}private void LogBoth(string s){}
'@
$source+="`n"+(Member $plug StatueEyeView)+"`n"+(Member $plug DrawStatueEye)+"`n"+(Member $plug DestroyStatueEyeView)
$source+=@'
private static BeholsterChargeWire.Sprite P(uint id,ushort f){return new BeholsterChargeWire.Sprite{Id=id,Collection=1,Frame=f};}
private void Send(AIActor a,uint seq,params BeholsterChargeWire.Sprite[] parts){DrawStatueEye(1,a,new BeholsterChargeWire.Frame{Sequence=seq,Sprites=parts},null);}
private static void Check(bool b,string why){if(!b)throw new Exception(why);}
public static void Run(){var t=new EyeCheck();var a=new AIActor();t.Send(a,1,P(1,0),P(2,0));var v=t.statueEyeTailState.statueEyeViews[1];var saved=v.sprites[1];int n=saved.writes;t.Send(a,1,P(3,0));Check(v.sprites.Count==2 && saved.writes==n && !v.sprites.ContainsKey(3),"duplicate");
foreach(ushort bad in new ushort[]{1,2}){bool fail=false;try{t.Send(a,2,P(3,0),P(4,bad));}catch(InvalidOperationException){fail=true;}Check(fail && v.sequence==1 && v.sprites.Count==2 && !v.sprites.ContainsKey(3) && t.retired==0 && saved.writes==n,"invalid before draw");}
t.Send(a,2,P(2,0));Check(t.retired==1 && !v.sprites.ContainsKey(1) && !v.meshes.ContainsKey(1) && v.sequence==2,"stale removal");
t.Send(new AIActor(),2,P(7,0));var w=t.statueEyeTailState.statueEyeViews[1];Check(w!=v && t.retired==2 && w.sprites.ContainsKey(7),"replace actor");t.DestroyStatueEyeView(1);t.DestroyStatueEyeView(1);Check(t.retired==3 && t.statueEyeTailState.statueEyeViews.Count==0,"retire once");}
}}
'@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EyeCheck]::Run()
Write-Output 'PASS W11-08: duplicate; invalid collider and frame before draw; stale retirement; actor replacement; idempotent clear; capacity anchors'
