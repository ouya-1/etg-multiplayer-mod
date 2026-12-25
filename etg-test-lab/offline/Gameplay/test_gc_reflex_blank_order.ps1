#requires -Version 7.0
[CmdletBinding()]
param([ValidateNotNullOrEmpty()][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs'))
$begin = $source.IndexOf('        private static IEnumerable<CodeInstruction> BlankRangeTranspiler(')
$end = $source.IndexOf('        private static void ForgetBlankReflection(', $begin)
if ($begin -lt 0 -or $end -le $begin) { throw 'Product method projection unavailable' }
$product = $source.Substring($begin,$end-$begin)
$fixture = @'
using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using HarmonyLib;
#if HARMONY_X
using HarmonyLib.Public.Patching;
using MonoMod.Cil;
using MonoMod.Utils;
using COp = Mono.Cecil.Cil.OpCodes;
#endif

public static partial class Entry {
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int RunFixture() { return EtgMultiplayerPlugin.Run(); }
}
public class GameActor {}
public class Projectile {
    public bool ImmuneToBlanks { get; set; }
    public GameActor Owner;
    public bool collidesWithPlayer, collidesWithEnemies = true;
}
public class PassiveReflectItem {
    public static void ReflectBullet(Projectile p, bool target, GameActor owner, float speed, float scale, float damage, float spread) {
        if (!Object.ReferenceEquals(p, EtgMultiplayerPlugin.selected) || !target || scale!=1 || damage!=1 || spread!=0) throw new Exception("wrong arguments");
        EtgMultiplayerPlugin.native++;
        EtgMultiplayerPlugin.speed=speed;
        if (EtgMultiplayerPlugin.effect != null) EtgMultiplayerPlugin.effect();
    }
}
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    public bool hosting=true, sessionStarted=true, IsClient;
    class Projectiles { public Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>(); }
    Projectiles projectilesState=new Projectiles();
    static object activeHandleSilenceInstance, blankDamageSilencer;
    static HashSet<object> observingReflectiveBlanks=new HashSet<object>();
    static List<Projectile> remoteBlankReflections = new List<Projectile>();
    public static Projectile selected;
    public static int native, bonus, matches, checks;
    public static float speed;
    public static Action effect;
    // The transpiler, observation and immunity filter come from the product.
__PRODUCT__
    static void Check(bool b,string name) { checks++; if(!b) throw new Exception(name); }
    public static void Target(List<Projectile> list,int index,bool skip,object unused,GameActor owner) {
        if(skip || list[index].ImmuneToBlanks) return;
        PassiveReflectItem.ReflectBullet(list[index],true,owner,10f,1f,1f,0f);
    }
    public static void OldWrapper(Projectile p,bool target,GameActor owner,float v,float s,float d,float a) {
        PassiveReflectItem.ReflectBullet(p,target,owner,v,s,d,a); ObserveBlankReflection(p,owner);
    }
    static IEnumerable<CodeInstruction> Old(IEnumerable<CodeInstruction> code) {
        foreach(CodeInstruction op in code) {
            if(op.Calls(typeof(PassiveReflectItem).GetMethod("ReflectBullet"))) op.operand=typeof(EtgMultiplayerPlugin).GetMethod("OldWrapper");
            yield return op;
        }
    }
    public static float ReflexSpeed(float v, GameActor owner) { bonus++; return owner==null ? v : v+5f; }
#if HARMONY_X
    public static void ReflexAmmoletIL(ILContext il) {
        int owner=-1; var cursor=new ILCursor(il);
        if(!cursor.TryGotoNext(MoveType.After,
            i=>i.MatchLdarg(out owner), i=>i.MatchLdcR4(10f), i=>i.MatchLdcR4(1f),
            i=>i.MatchLdcR4(1f), i=>i.MatchLdcR4(0f), i=>i.MatchCall<PassiveReflectItem>("ReflectBullet"))) return;
        matches++; cursor.Index-=4; cursor.Emit(COp.Ldarg,owner); cursor.Emit(COp.Call,typeof(EtgMultiplayerPlugin).GetMethod("ReflexSpeed"));
    }
    static void AddPatch(PatchInfo info,string registration,string name) {
        var method=typeof(EtgMultiplayerPlugin).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
        typeof(PatchInfo).GetMethod(registration,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(info,new object[]{name,new HarmonyMethod[]{new HarmonyMethod(method)}});
    }
    static MethodInfo Patch(MethodInfo target,bool old,bool reverse) {
        var info=new PatchInfo();
        string transpiler=old?"Old":"BlankRangeTranspiler";
        if(reverse) AddPatch(info,"AddILManipulators","ReflexAmmoletIL");
        AddPatch(info,"AddTranspilers",transpiler);
        if(!reverse) AddPatch(info,"AddILManipulators","ReflexAmmoletIL");
        using(var method=new DynamicMethodDefinition(target)) {
            using(var ctx=new ILContext(method.Definition)) ctx.Invoke(il=>HarmonyManipulator.Manipulate(target,info,il));
            return method.Generate();
        }
    }
#else
    static void ReflexAmmoletIL(List<CodeInstruction> code) {
        var reflect=typeof(PassiveReflectItem).GetMethod("ReflectBullet");
        for(int start=0;start+5<code.Count;start++) {
            if(!code[start].IsLdarg(null) || code[start+5].opcode!=OpCodes.Call || !code[start+5].Calls(reflect)) continue;
            float[] values={10f,1f,1f,0f};
            int offset=0;
            while(offset<values.Length && code[start+1+offset].opcode==OpCodes.Ldc_R4
                && Equals(code[start+1+offset].operand,values[offset])) offset++;
            if(offset!=values.Length)continue;
            matches++;
            code.Insert(start+2,new CodeInstruction(code[start].opcode,code[start].operand));
            code.Insert(start+3,new CodeInstruction(OpCodes.Call,typeof(EtgMultiplayerPlugin).GetMethod("ReflexSpeed")));
            return;
        }
    }
    static MethodInfo Patch(MethodInfo target,bool old,bool reverse) {
        return GungeonCraftPatchBody.Apply(target,(code,generator)=>{
            if(reverse) ReflexAmmoletIL(code);
            var result=new List<CodeInstruction>(old?Old(code):BlankRangeTranspiler(code,generator));
            if(!reverse) ReflexAmmoletIL(result);
            return result;
        });
    }
#endif
    static void Case(bool old,bool reverse) {
            var target=typeof(EtgMultiplayerPlugin).GetMethod("Target");
            matches=0;
            bool hasBonus=!old;
#if !HARMONY_X
            if(reverse && !old) {
                try { Patch(target,false,true); throw new Exception("displaced reflection arguments accepted"); }
                catch(InvalidOperationException error) { Check(matches==1 && error.Message.Contains("reflection call site"),"reject prepatched argument sequence"); }
                Console.WriteLine("Reflex before transpiler: displaced call site rejected");
                return;
            }
            if(reverse) hasBonus=true;
#endif
            var generated=Patch(target,old,reverse);
            Check(matches==(hasBonus?1:0),"reflection anchor");
            var signature=typeof(Action<List<Projectile>,int,bool,object,GameActor>);
            var dynamicBody=generated as DynamicMethod;
            var run=(Action<List<Projectile>,int,bool,object,GameActor>)(dynamicBody!=null ? dynamicBody.CreateDelegate(signature) : Delegate.CreateDelegate(signature,generated));
            foreach(bool withOwner in new[]{false,true}) {
                selected=new Projectile(); var list=new List<Projectile>{selected};
                var owner=withOwner?new GameActor():null;
                native=bonus=0;effect=null;remoteBlankReflections.Clear();
                run(list,0,false,null,owner);
                Check(native==1 && bonus==(hasBonus?1:0) && speed==(hasBonus&&withOwner?15f:10f),"native/speed");
                Check(remoteBlankReflections.Count==(withOwner?0:1) && (withOwner||remoteBlankReflections[0]==selected),"owner gate");
                Check(list.Count==1&&list[0]==selected,"no list mutation");
            }
            Console.WriteLine("Reflex old={0} reverse={1} matches={2} owned speed={3}; delegate executed",old,reverse,matches,speed);
            var items=new List<Projectile>{selected};
            native=0;remoteBlankReflections.Clear(); effect=delegate {throw new InvalidOperationException("native-stop");};
            try {run(items,0,false,null,null);throw new Exception("missing native exception");} catch(InvalidOperationException ex){if(ex.Message!="native-stop")throw;}
            Check(native==1&&remoteBlankReflections.Count==0,"no registration after throw");
            effect=delegate{items[0]=new Projectile();}; run(items,0,false,null,null);
            Check(items[0]!=selected && remoteBlankReflections.Count==1 && remoteBlankReflections[0]==selected,"no list reindex");
            effect=null; selected=items[0]; selected.ImmuneToBlanks=true; native=bonus=0;remoteBlankReflections.Clear();
            run(items,0,false,null,null);Check(native==0&&bonus==0&&remoteBlankReflections.Count==0,"immune");
            if(!old) {
                selected.ImmuneToBlanks=false;
                selected.collidesWithPlayer=true; // Bypass the general client collision gate in both cases.
                Instance.IsClient=true;Instance.hosting=false;
                Instance.projectilesState.remoteProjectileIds.Add(selected,1);
                activeHandleSilenceInstance=new object(); observingReflectiveBlanks.Add(activeHandleSilenceInstance);
                run(items,0,false,null,null);
                Check(native==0&&bonus==0&&remoteBlankReflections.Count==0,"matching observer blank: expected native=0, actual="+native);
                blankDamageSilencer=activeHandleSilenceInstance;activeHandleSilenceInstance=null;
                run(items,0,false,null,null);
                Check(native==0&&bonus==0&&remoteBlankReflections.Count==0,"matching fallback silencer");
                activeHandleSilenceInstance=new object();
                run(items,0,false,null,null);
                Check(native==1&&bonus==1&&remoteBlankReflections.Count==0,"nonmatching observer blank: expected native=1, actual="+native);
                native=bonus=0;selected.collidesWithPlayer=false;
                Instance.projectilesState.remoteProjectileIds.Clear();observingReflectiveBlanks.Clear();activeHandleSilenceInstance=blankDamageSilencer=null;
                Instance.IsClient=false;
                run(items,0,false,null,null);Check(native==1&&remoteBlankReflections.Count==0,"non-host");
                Instance.hosting=true;Instance.sessionStarted=false;
                run(items,0,false,null,null);Check(native==2&&remoteBlankReflections.Count==0,"inactive session");
                Instance.sessionStarted=true;selected.Owner=new GameActor();
                run(items,0,false,null,null);Check(native==3&&remoteBlankReflections.Count==0,"owned projectile");
                selected.Owner=null;selected.collidesWithPlayer=true;
                run(items,0,false,null,null);Check(native==4&&remoteBlankReflections.Count==0,"hostile collision state");
                selected.collidesWithPlayer=false;selected.collidesWithEnemies=false;
                run(items,0,false,null,null);Check(native==5&&remoteBlankReflections.Count==0,"no enemy collision");
            }
    }
    public static int Run() {
        foreach(bool old in new[]{true,false}) foreach(bool reverse in new[]{false,true}) Case(old,reverse);
        Console.WriteLine("PASS reflex old/new, "+checks+" checks");return 0;
    }
}
'@
$tempBase = [IO.Path]::GetTempPath()
$dir = [IO.Directory]::CreateDirectory((Join-Path $tempBase ('etgm-reflex-'+[guid]::NewGuid().ToString('N')))).FullName
$cs = Join-Path $dir 'Fixture.cs'
$exe = Join-Path $dir 'Fixture.exe'
try {
    [IO.File]::WriteAllText($cs,$fixture.Replace('__PRODUCT__',$product))
    $refs=@()
    if ($CoreDir) {
        $CoreDir=(Resolve-Path -LiteralPath $CoreDir).Path
        $refs+='/define:HARMONY_X'
        $refs+=@('0Harmony.dll','MonoMod.Utils.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll') | ForEach-Object { '/r:'+(Join-Path $CoreDir $_) }
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:exe "/out:$exe" @refs $cs (Join-Path $PSScriptRoot 'GungeonCraftPatchFixture.cs')
    if ($LASTEXITCODE -ne 0) { throw "Fixture compilation exit $LASTEXITCODE" }
    & $exe $CoreDir
    if ($LASTEXITCODE -ne 0) { throw "Fixture exit $LASTEXITCODE" }
} finally {
    if([IO.File]::Exists($exe)){[IO.File]::Delete($exe)}
    if([IO.File]::Exists($cs)){[IO.File]::Delete($cs)}
    [IO.Directory]::Delete($dir,$false)
}
