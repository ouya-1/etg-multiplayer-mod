#requires -Version 7.0
param([Parameter(Mandatory)][string]$NativeRoot, [string]$Revision)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
function Product([string]$name) {
    if (!$Revision) { return Get-Content -LiteralPath (Join-Path $project "src/$name") -Raw }
    $lines = git -C $project show "${Revision}:src/$name"
    if ($LASTEXITCODE) { throw "Missing $name in $Revision" }
    $lines -join "`n"
}
function Slice([string]$source, [string]$pattern) {
    $match = [regex]::Match($source, $pattern)
    if (!$match.Success) { throw "Missing source: $pattern" }
    $match.Value
}
$child = Product 'EtgMultiplayerEnemyChildAnimator.cs'
$nativeAnimator = Get-Content -LiteralPath (Join-Path $NativeRoot 'tk2dSpriteAnimator.cs') -Raw
$ai = Get-Content -LiteralPath (Join-Path $NativeRoot 'AIAnimator.cs') -Raw
$effect = Get-Content -LiteralPath (Join-Path $NativeRoot 'GameActorFreezeEffect.cs') -Raw
$boundary = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'EnemyChildPlaybackTests.cs') -Raw
$boundary = $boundary.Substring($boundary.IndexOf('namespace UnityEngine'), $boundary.IndexOf('public static class EnemyChildPlaybackTests') - $boundary.IndexOf('namespace UnityEngine'))
$boundary = $boundary.Replace('public int loopStart;', 'public int loopStart; public string name;')
$boundary = $boundary.Replace('public float clipTime;', @"
public float clipTime;
public Library Library; public GameObject gameObject = new GameObject();
private float clipFps = -1f;
private tk2dSpriteAnimationClip currentClip { get { return CurrentClip; } }
$(Slice $nativeAnimator '(?ms)^\s*public float ClipFps\s*\{.*?^\t\}')
"@).Replace('CurrentClip = clip;', 'CurrentClip = clip; ClipFps = overrideFps;')
$boundary = $boundary.Replace('public static int Clamp(', 'public static float Clamp01(float x){return Math.Max(0,Math.Min(x,1));} public static int Min(int x,int y){return Math.Min(x,y);} public static int Clamp(')
$members = foreach ($name in 'ReadEnemyChildSlot','ApplyEnemyChildClip','EnemyChildClipFor') {
    Slice $child "(?ms)^        private (?:static )?\w+ $name\(.*?^        \}"
}
$members += [regex]::Match($child, '(?m)^        private static readonly int EnemyChildEmissivePowerId = [^;]+;').Value
$key = Slice $child '(?s)bool key = !slot\.primed \|\| record.clipHash != slot.clipHash \|\| record.clipIndex.*?;'
$remember = Slice $child '(?s)slot\.sentFrame = frame;.*?slot\.flags = record\.flags;'
$freezeScale = Slice $effect 'actor\.aiAnimator\.FpsScale = \(\(!actor\.IsFalling\)[^;]+;'
$thawScale = Slice ($effect.Substring($effect.IndexOf('public override void OnEffectRemoved('))) 'actor\.aiAnimator\.FpsScale = 1f;'
$source = @"
using System; using UnityEngine; using EtgMultiplayer;
$boundary
public class GameObject { public bool activeInHierarchy=true; }
public struct Vector3 { public float x,y,z; }
public class Transform { public GameObject gameObject=new GameObject(); public Vector3 localPosition,localScale,localEulerAngles; }
public static class Shader { public static int PropertyToID(string name){return 1;} }
public class Material { public bool HasProperty(string name){return false;} public float GetFloat(string name){return 0f;} public bool HasProperty(int id){return false;} public float GetFloat(int id){return 0f;} }
public class Renderer { public bool enabled=true; public Material sharedMaterial; }
public class tk2dBaseSprite { public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX } public bool FlipX,usesOverrideMaterial; public float HeightOffGround; public Renderer renderer=new Renderer(); public GameObject gameObject=new GameObject(); }
public class Library { public tk2dSpriteAnimationClip[] clips; }
public class Time { public static float unscaledTime; }
public class AnimBase { public tk2dSpriteAnimator spriteAnimator; }
public class ActionState { public float WarpClipDuration; }
public class AIAnimator : AnimBase {
    public static implicit operator bool(AIAnimator instance){return instance!=null;}
    public AIAnimator ChildAnimator; private float m_fpsScale=1f; private ActionState m_currentActionState;
    $(Slice $ai '(?ms)^\s*public float FpsScale\s*\{.*?^\t\}')
}
public class Actor { public AIAnimator aiAnimator; public bool IsFrozen, IsFalling; public float FreezeAmount; }
namespace EtgMultiplayer {
public class WireProtocol { public const int MaxInnerPayload=1164; public const uint Magic=0x4D475445; }
public class FreezeRateCases {
    $(Slice $child '(?ms)^        private sealed class EnemyChildSlot\s*\{.*?^        \}')
    private bool enemyChildHooksReady=true; private int enemyChildUnknownClip,enemyChildApplyErrors,enemyChildPlayed,enemyChildNudged;
    $($members -join "`n")
    private static bool Key(EnemyChildSlot slot,EnemyChildAnimatorWire.Record record){bool rewound=false; $key return key;}
    private static void Remember(EnemyChildSlot slot,EnemyChildAnimatorWire.Record record){int frame=1; slot.primed=true; $remember }
    private static void Freeze(Actor actor){ $(Slice $effect 'float num6 = [^;]+;') $freezeScale }
    private static void Thaw(Actor actor){ $thawScale }
    public int Run(){
        var clip=new tk2dSpriteAnimationClip {name="thorax",fps=13.125f,frames=new object[16]};
        var lib=new Library{clips=new[]{clip}};
        var root=new tk2dSpriteAnimator{CurrentClip=clip,Library=lib,Playing=true};
        var author=new tk2dSpriteAnimator{CurrentClip=clip,Library=lib,Playing=true,enabled=true};
        var host=new EnemyChildSlot{animator=author,transform=new Transform(),sprite=new tk2dBaseSprite()};
        var client=new EnemyChildSlot{animator=new tk2dSpriteAnimator{Library=lib}};
        var actor=new Actor{aiAnimator=new AIAnimator{spriteAnimator=root,ChildAnimator=new AIAnimator{spriteAnimator=author}}};
        int failures=0;
        foreach(float amount in new[]{37.25f,100f,0f}){
            actor.FreezeAmount=amount; actor.IsFrozen=amount==100f;
            if(amount==0f) Thaw(actor); else Freeze(actor);
            float expected=amount==100f?0.001f:clip.fps*((100f-amount)/100f);
            var record=new EnemyChildAnimatorWire.Record{pathHash=1,seq=1}; string name;
            ReadEnemyChildSlot(host,false,ref record,out name);
            bool changed=Key(host,record); Remember(host,record);
            byte[] wire=EnemyChildAnimatorWire.Build(new[]{record},0,1,255); EnemyChildAnimatorWire.TryRead(wire,0,out record);
            if(amount==100f) client.animator.clipTime=record.frame+1f;
            string result=ApplyEnemyChildClip(client,record,out name);
            bool ok=root.ClipFps==expected && author.ClipFps==expected && client.animator.ClipFps==expected
                && (amount!=100f || client.animator.CurrentFrame==record.frame && client.animator.shownFrame==record.frame)
                && changed && !Key(host,record) && client.animator.calls==1 && result==(amount==37.25f?"play":"keep");
            Console.WriteLine("freeze={0} author={1:R} replica={2:R} key={3} {4}",amount,author.ClipFps,client.animator.ClipFps,changed,ok?"PASS":"FAIL");
            if(!ok) failures++;
        }
        return failures;
    }
}}
"@
foreach ($file in 'EtgMultiplayerEnemyChildPlayback.cs','EtgMultiplayerEnemyChildAnimatorWire.cs','EtgMultiplayerProjectileWire.cs') {
    $product = Product $file
    $source += "`n" + $product.Substring($product.IndexOf('namespace EtgMultiplayer'))
}
$source = "using System.Globalization; using System.Runtime.InteropServices;`n" + $source
Add-Type -TypeDefinition $source -IgnoreWarnings -WarningAction SilentlyContinue
if ([EtgMultiplayer.FreezeRateCases]::new().Run()) { exit 1 }
