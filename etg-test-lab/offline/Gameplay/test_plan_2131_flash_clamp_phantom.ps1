# Exercise the actual C# 5 methods in memory, without loading Unity or the mod.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$sourceDir = Join-Path $root 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
function Source([string]$name) {
    [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs"))
}
function Member([string]$source, [string]$signature) {
    $at = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing member: $signature" }
    $indent = $source.Substring($source.LastIndexOf([char]10, $at) + 1, $at - $source.LastIndexOf([char]10, $at) - 1)
    $end = $source.IndexOf("`n$indent}", $at, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Unterminated member: $signature" }
    $source.Substring($at, $end + $indent.Length + 2 - $at)
}
$status = Source 'EnemyStatus'
$rocket = Source 'RocketSync'
$boss = Source 'BossChildren'
$stubs = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine {
    public class Object { public static void Destroy(Material m) { m.destroyed = true; } }
    public class MonoBehaviour {}
    public class Shader {}
    public struct Color {
        public float v;
        public static Color white = new Color { v=1 };
        public static Color Lerp(Color a, Color b, float t) { return new Color { v=a.v+(b.v-a.v)*t }; }
    }
    public class Material {
        public Shader shader;
        public bool destroyed, on=true, off, tintable=true;
        public Color color;
        public Material() {}
        public Material(Material m) { on=m.on; off=m.off; color=m.color; shader=m.shader; }
        public bool HasProperty(string p) { return p=="_OverrideColor" && tintable; }
        public Color GetColor(string p) { return color; }
        public void SetColor(string p,Color c) { color=c; }
        public object GetTexture(string p) { return null; }
        public void SetTexture(string p,object t) {}
        public float GetFloat(string p) { return 0; }
        public void SetFloat(string p,float v) {}
        public bool IsKeywordEnabled(string k) { return k=="BRIGHTNESS_CLAMP_ON" ? on : off; }
        public void DisableKeyword(string k) { if (k=="BRIGHTNESS_CLAMP_ON") on=false; }
        public void EnableKeyword(string k) { if (k=="BRIGHTNESS_CLAMP_OFF") off=true; }
    }
    public class MaterialPropertyBlock {
        public bool isEmpty=true;
        public Color color;
        public void SetColor(string s,Color c) { isEmpty=false; color=c; }
        public void Clear() { isEmpty=true; }
        public void Copy(MaterialPropertyBlock b) { Clear(); if(b!=null && !b.isEmpty) SetColor("",b.color); }
    }
    public class Renderer {
        public int sortingOrder,sortingLayerID;
        public Material sharedMaterial;
        public Renderer gameObject { get { return this; } }
        readonly Dictionary<Type, object> parts=new Dictionary<Type, object>();
        public T GetComponent<T>() where T:class { object v; return parts.TryGetValue(typeof(T),out v) ? (T)v : null; }
        public T AddComponent<T>() where T:new() { T v=new T(); parts[typeof(T)]=v; return v; }
        public MaterialPropertyBlock block=new MaterialPropertyBlock();
        public void GetPropertyBlock(MaterialPropertyBlock b) { b.Copy(block); }
        public void SetPropertyBlock(MaterialPropertyBlock b) { block.Copy(b); }
    }
}
public class tk2dSpriteDefinition { public Material materialInst; }
public class tk2dBaseSprite {
    public Renderer renderer=new Renderer();
    public tk2dSpriteDefinition CurrentSprite=new tk2dSpriteDefinition();
    public bool IsPerpendicular,independentOrientation,ignoresTiltworldDepth,depthUsesTrimmedBounds;
    public float AdditionalFlatForwardPercentage,AdditionalPerpForwardPercentage,HeightOffGround;
    public Color color;
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool usesOverrideMaterial {
        get { return OverrideMaterialMode!=SpriteMaterialOverrideMode.NONE; }
        set { OverrideMaterialMode=value ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; }
    }
    private void UpdateMaterial() {}
}
public class tk2dSprite : tk2dBaseSprite {}
public class BlackPhantomProperties { public float GradientScale, ContrastPower; }
public class AIActor {
    public bool IsBlackPhantom, OverrideColorOverridden;
    public Shader OverrideBlackPhantomShader;
    public BlackPhantomProperties BlackPhantomProperties;
    public Color CurrentOverrideColor;
}
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader(); } }
'@
$methods = @(
    (Member $status 'internal sealed class OwnedPresentationMaterial')
    (Member $status 'internal sealed class ScopedPresentationTint')
    'public static class Flash2131 {'
    'private const float EnemyFlashSeconds=0.04f;'
    'private sealed class BossChildView { public tk2dBaseSprite source; public tk2dSprite sprite; public Material material=null, phantomMaterial=null, statusMaterial=null; }'
    'private static bool BossChildIsNativeBodySprite(AIActor a,BossChildView p) { return true; }'
    (Member $status 'private sealed class EnemyFlashState')
    (Member $status 'private struct EnemyFlashSurface')
    (Member $status 'private static bool AddEnemyFlashSurface(')
    (Member $status 'private static void RestoreEnemyFlash(')
    (Member $rocket 'private static void ConfigureRocketSprite(')
    (Member $boss 'private static void ApplyBossChildJammedMaterial(')
) -join "`n"
$checks = @'
    static void Check(bool good,string msg) { if (!good) throw new Exception(msg); }
    public static void Run() {
        foreach(bool hadOverride in new bool[] {false,true}) {
            AIActor actor=new AIActor();
            tk2dSprite source=new tk2dSprite();
            Material normal=new Material();
            normal.color=new Color {v=.25f};
            source.usesOverrideMaterial=hadOverride;
            source.CurrentSprite.materialInst=source.renderer.sharedMaterial=normal;
            EnemyFlashState flash=new EnemyFlashState {elapsed=0, independent=true, targetSprite=source,
                seq=1, firstFrame=false, statusBefore=actor.CurrentOverrideColor};
            Check(AddEnemyFlashSurface(actor,flash,source,false,true),"source registration");
            Material temp=source.renderer.sharedMaterial;
            Check(temp!=normal && !temp.on && temp.off && normal.on,"isolated source flash");
            temp.color=new Color {v=.9f};
            tk2dSprite late=new tk2dSprite();
            ConfigureRocketSprite(late,source);
            Check(late.renderer.sharedMaterial==normal && normal.on && !normal.off && normal.color.v==.25f,
                "late copy inherited transient material or parameters");
            Check(late.usesOverrideMaterial==hadOverride,"leaked temporary override mode");
            Renderer view=late.renderer;
            view.block.SetColor("_OverrideColor",new Color {v=.125f});
            Check(AddEnemyFlashSurface(actor,flash,late,false,true),"late registration");
            Material first=view.sharedMaterial;
            Check(first!=temp && first!=normal && !first.on && first.off,"late flash copy");
            Check(!AddEnemyFlashSurface(actor,flash,late,false,true) && first==view.sharedMaterial,"duplicate registration");
            BossChildView child=new BossChildView {source=source,sprite=late};
            actor.IsBlackPhantom=true;
            actor.OverrideBlackPhantomShader=new Shader();
            ApplyBossChildJammedMaterial(actor,child);
            Material phantom=child.phantomMaterial;
            Check(phantom==view.sharedMaterial && phantom.on && !phantom.off && phantom.color.v==.25f,
                "phantom sampled source flash");
            Check(ScopedPresentationTint.BaselineForCopy(view)==phantom,"stale lease masked swap");
            Check(AddEnemyFlashSurface(actor,flash,late,false,true),"renderer skipped new material");
            Material second=view.sharedMaterial;
            Check(first.destroyed && flash.surfaces.Count==2 && second!=phantom && !second.on && second.off &&
                second.shader==actor.OverrideBlackPhantomShader && view.block.color.v==1,"phantom flash not rebuilt");
            RestoreEnemyFlash(actor,flash);
            Check(view.sharedMaterial==phantom && phantom.on && !phantom.off && !phantom.destroyed &&
                second.destroyed && view.block.color.v==.125f && late.usesOverrideMaterial,"phantom restoration");
            Check(source.renderer.sharedMaterial==normal && source.usesOverrideMaterial==hadOverride &&
                temp.destroyed && !normal.destroyed && flash.surfaces.Count==0,"source restoration");

            // A repaint can arrive before the child registration pass. Start with
            // an already-unclamped base so Begin must remember the sprite anyway.
            Material initial=new Material {on=false,off=true};
            view.sharedMaterial=initial;
            Check(AddEnemyFlashSurface(actor,flash,late,false,true),"already unclamped registration");
            Check(view.sharedMaterial==initial,"unnecessary clone");
            view.sharedMaterial=phantom;
            flash.surfaces[0].tint.Paint(flash,Color.white);
            Material repaint=view.sharedMaterial;
            Check(repaint!=phantom && !repaint.on && repaint.off &&
                ScopedPresentationTint.BaselineForCopy(view)==phantom,"paint-first swap");
            Check(!AddEnemyFlashSurface(actor,flash,late,false,true) && flash.surfaces.Count==1,
                "duplicate after paint-first rebind");
            RestoreEnemyFlash(actor,flash);
            Check(view.sharedMaterial==phantom && repaint.destroyed && !initial.destroyed,
                "paint-first restoration");
        }
    }
}
'@
$code = $stubs + "`n" + $methods + "`n" + $checks
if ($PSVersionTable.PSEdition -eq 'Core') {
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
} else {
    $options = New-Object System.CodeDom.Compiler.CompilerParameters
    $options.GenerateInMemory = $true
    $options.CompilerOptions = '/langversion:5'
    Add-Type -TypeDefinition $code -CompilerParameters $options
}
[Flash2131]::Run()
'PASS #2131: late copy, clamp, same-renderer phantom rebind and restoration (C# 5)'
