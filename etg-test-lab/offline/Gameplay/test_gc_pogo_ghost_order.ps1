#requires -Version 7.0
[CmdletBinding()] param([ValidateNotNullOrEmpty()][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostForm.cs'))
$start = $source.IndexOf('        public static bool GhostAnimationIsGhost(')
$end = $source.IndexOf('        public static bool GhostCameraManualControl(', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Missing product projection' }
$fixture = @'
using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
#if HARMONY_X
using HarmonyLib.Public.Patching;
using MonoMod.Cil;
using MonoMod.Utils;
using COp=Mono.Cecil.Cil.OpCodes;
#endif
public static partial class Entry {
 [MethodImpl(MethodImplOptions.NoInlining)] static int RunFixture(){return EtgMultiplayerPlugin.Run();}
}
public class GameActor {
 public int reads; public bool flying, raise;
 public virtual bool IsFlying {get {reads++; if(raise)throw new InvalidOperationException("getter");return flying;}}
}
public struct Vector2 {
 public int x;
 public static Vector2 zero {get {return default(Vector2);}}
 public static Vector2 SomeDirection(){return new Vector2{x=1};}
 public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x;}
 public static bool operator !=(Vector2 a,Vector2 b){return a.x!=b.x;}
 public override bool Equals(object a){return a is Vector2&&this==(Vector2)a;}
 public override int GetHashCode(){return x;}
}
public class PlayerController:GameActor {
 public bool IsGhost, network, pogo, armorless, lookUp;
 public bool UseArmorlessAnim {get {return armorless;}}
 public bool RenderBodyHand {get {return lookUp;}}
 public string GetBaseAnimationName(Vector2 movement) {
    string animation;
    if(IsGhost) animation="ghost";
    else if(IsFlying) {
        if(RenderBodyHand) animation="jetpack_up";
        else animation="jetpack_right";
    }
    else animation=movement==Vector2.zero?"idle_forward":"run_right";
    if(UseArmorlessAnim&&!IsGhost) animation+="_armorless";
    return animation;
 }
}
public class EtgMultiplayerPlugin {
 static bool IsNetworkGhost(PlayerController p){return p.IsGhost && p.network;}
__PRODUCT__
 static int hits, calls, checks;
 public static bool CheckIsOnPogoStick(bool old,PlayerController p){calls++;return old||p.pogo;}
#if HARMONY_X
 public static void Pogo(ILContext il) {
    var c=new ILCursor(il);
    if(!c.TryGotoNext(MoveType.After,i=>i.MatchCallvirt<GameActor>("get_IsFlying"))) return;
    hits++; c.Emit(COp.Ldarg_0); c.Emit(COp.Call,typeof(EtgMultiplayerPlugin).GetMethod("CheckIsOnPogoStick"));
 }
#else
 static void Pogo(List<CodeInstruction> code) {
    var getter=typeof(GameActor).GetProperty("IsFlying").GetGetMethod();
    int anchor=code.FindIndex(op=>op.opcode==OpCodes.Callvirt && Equals(op.operand,getter));
    if(anchor<0)return;
    hits++;
    code.Insert(anchor+1,new CodeInstruction(OpCodes.Ldarg_0));
    code.Insert(anchor+2,new CodeInstruction(OpCodes.Call,typeof(EtgMultiplayerPlugin).GetMethod("CheckIsOnPogoStick")));
 }
#endif
 public static bool OldGet(GameActor actor){return actor.IsFlying&&!IsNetworkGhost((PlayerController)actor);}
 static IEnumerable<CodeInstruction> Legacy(IEnumerable<CodeInstruction> original) {
    foreach(var i in original) {
      if(i.Calls(typeof(GameActor).GetProperty("IsFlying").GetGetMethod())){i.opcode=OpCodes.Call;i.operand=typeof(EtgMultiplayerPlugin).GetMethod("OldGet");}
      if(i.opcode==OpCodes.Ldfld && Equals(i.operand,typeof(PlayerController).GetField("IsGhost"))){i.opcode=OpCodes.Call;i.operand=typeof(EtgMultiplayerPlugin).GetMethod("GhostAnimationIsGhost");}
      yield return i;
    }
 }
 static void Check(bool b,string title){checks++;if(!b)throw new Exception(title);}
#if HARMONY_X
 static void Add(PatchInfo info,string which,string name){
   var m=typeof(EtgMultiplayerPlugin).GetMethod(name,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
   typeof(PatchInfo).GetMethod(which,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(info,new object[]{name,new[]{new HarmonyMethod(m)}});
 }
 static MethodInfo Patch(MethodInfo target,bool legacy,bool reverse) {
    var patches=new PatchInfo();
    if(reverse) Add(patches,"AddILManipulators","Pogo");
    Add(patches,"AddTranspilers",legacy?"Legacy":"GhostAnimationTranspiler");
    if(!reverse) Add(patches,"AddILManipulators","Pogo");
    using(var d=new DynamicMethodDefinition(target)){
      using(var c=new ILContext(d.Definition))c.Invoke(il=>HarmonyManipulator.Manipulate(target,patches,il));
      return d.Generate();
    }
 }
#else
 static MethodInfo Patch(MethodInfo target,bool legacy,bool reverse) {
    return GungeonCraftPatchBody.Apply(target,(code,generator)=>{
      if(reverse) Pogo(code);
      var result=(legacy?Legacy(code):GhostAnimationTranspiler(code,target)).ToList();
      if(!reverse) Pogo(result);
      return result;
    });
 }
#endif
 static void Case(bool legacy,bool reverse) {
      var target=typeof(PlayerController).GetMethod("GetBaseAnimationName");
      hits=0;
      bool pogoHook=!legacy;
#if !HARMONY_X
      if(reverse && !legacy) {
        try { Patch(target,false,true); throw new Exception("unrecognized branch accepted"); }
        catch(InvalidOperationException error) { Check(hits==1 && error.Message.Contains("branch"),"prepatched getter must not mask an unrelated branch"); }
        Console.WriteLine("Pogo before transpiler: displaced branch rejected");
        return;
      }
      if(reverse) pogoHook=true;
#endif
      var body=Patch(target,legacy,reverse);
      Check(hits==(pogoHook?1:0),"getter anchor");
      var dm=body as DynamicMethod;var type=typeof(Func<PlayerController,Vector2,string>);
      var run=(Func<PlayerController,Vector2,string>)(dm==null?Delegate.CreateDelegate(type,body):dm.CreateDelegate(type));
      foreach(bool network in new[]{false,true})foreach(bool ghost in new[]{false,true})
      foreach(bool pogo in new[]{false,true})foreach(bool fly in new[]{false,true}){
        var p=new PlayerController{IsGhost=ghost,network=network,pogo=pogo,flying=fly};calls=0;
        bool airborne=ghost&&network ? legacy&&pogoHook&&pogo : fly||(pogoHook&&pogo);
        string expected=ghost&&!network?"ghost":airborne?"jetpack_right":"idle_forward";
        Check(run(p,Vector2.zero)==expected,"ghost/flying/pogo truth table");
        int reads=ghost&&!network?0:1;
        Check(p.reads==reads&&calls==(pogoHook?reads:0),"evaluation count or order");
      }
      var throws=new PlayerController{raise=true};calls=0;
      try{run(throws,Vector2.zero);throw new Exception("getter was skipped");}catch(InvalidOperationException e){Check(e.Message=="getter"&&throws.reads==1&&calls==0,"exception path");}
      var running=new PlayerController{armorless=true};
      Check(run(running,new Vector2{x=1})=="run_right_armorless","ground result joins common suffix");
      var up=new PlayerController{flying=true,lookUp=true};
      Check(run(up,Vector2.zero)=="jetpack_up","alternate native facing reaches animation local");
      Console.WriteLine("Pogo legacy={0} reverse={1} getter hits={2}; delegate executed",legacy,reverse,hits);
 }
 static void Boundaries() {
   var method=typeof(PlayerController).GetMethod("GetBaseAnimationName");
   var getter=typeof(GameActor).GetProperty("IsFlying").GetGetMethod();
   var gen=new DynamicMethod("labels",typeof(void),Type.EmptyTypes).GetILGenerator();
   var receiverLabel=gen.DefineLabel();var groundLabel=gen.DefineLabel();var joinLabel=gen.DefineLabel();
   var movingLabel=gen.DefineLabel();var storeLabel=gen.DefineLabel();
   var receiver=new CodeInstruction(OpCodes.Ldarg_0);receiver.labels.Add(receiverLabel);
   var ground=new CodeInstruction(OpCodes.Ldarg_1);ground.labels.Add(groundLabel);
   var moving=new CodeInstruction(OpCodes.Ldstr,"run_right");moving.labels.Add(movingLabel);
   var store=new CodeInstruction(OpCodes.Stloc_0);store.labels.Add(storeLabel);
   var join=new CodeInstruction(OpCodes.Ldarg_0);join.labels.Add(joinLabel);
   var raw=new[]{receiver,new CodeInstruction(OpCodes.Callvirt,getter),
       new CodeInstruction(OpCodes.Brfalse_S,groundLabel),new CodeInstruction(OpCodes.Ldstr,"jetpack_right"),
       new CodeInstruction(OpCodes.Stloc_0),new CodeInstruction(OpCodes.Br_S,joinLabel),
       ground,new CodeInstruction(OpCodes.Call,typeof(Vector2).GetProperty("zero").GetGetMethod()),
       new CodeInstruction(OpCodes.Call,typeof(Vector2).GetMethod("op_Equality")),
       new CodeInstruction(OpCodes.Brfalse_S,movingLabel),new CodeInstruction(OpCodes.Ldstr,"idle_forward"),
       new CodeInstruction(OpCodes.Br_S,storeLabel),moving,store,join,
       new CodeInstruction(OpCodes.Call,typeof(PlayerController).GetProperty("UseArmorlessAnim").GetGetMethod()),
       new CodeInstruction(OpCodes.Pop),new CodeInstruction(OpCodes.Ldloc_0),new CodeInstruction(OpCodes.Ret)};
   var result=GhostAnimationTranspiler(raw,method).ToList();
   Check(result.Count==raw.Length+2&&result[0].labels.Single().Equals(receiverLabel)
       &&Equals(result[4].operand,groundLabel)&&result[8].labels.Single().Equals(groundLabel)
       &&Equals(result[7].operand,joinLabel)&&result[16].labels.Single().Equals(joinLabel),"forward animation arms and labels preserved");
   for(int k=0;k<15;k++){
     var ops=raw.Select(i=>new CodeInstruction(i)).ToList();
     switch(k){
       case 0: ops[2].labels.Add(gen.DefineLabel());break;
       case 1: ops[2].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginFinallyBlock));break;
       case 2: ops.AddRange(raw);break;
       case 3: ops[0].opcode=OpCodes.Ldarg_1;break;
       case 4:
         // The immediate predecessor is still ldarg.0, but this edge enters with a different actor.
         var getterLabel=gen.DefineLabel();ops[1].labels.Add(getterLabel);
         var other=new[]{new CodeInstruction(OpCodes.Ldarg_0),
             new CodeInstruction(OpCodes.Ldfld,typeof(PlayerController).GetField("network")),
             new CodeInstruction(OpCodes.Brfalse,receiverLabel),
             new CodeInstruction(OpCodes.Newobj,typeof(GameActor).GetConstructor(Type.EmptyTypes)),
             new CodeInstruction(OpCodes.Br,getterLabel)};
         ops.InsertRange(0,other); break;
       case 5: ops[2].operand=receiverLabel;break;
       case 6: ops[3].operand="pretend_jetpack";break;
       case 7: ops[7].operand=typeof(Vector2).GetMethod("SomeDirection");break;
       case 8: ops[1].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginCatchBlock,typeof(Exception)));break;
       case 9:
         ops.InsertRange(3,new[]{new CodeInstruction(OpCodes.Ldstr,"unrelated_action"),new CodeInstruction(OpCodes.Ret)});
         break;
       case 10:
         ops.InsertRange(9,new[]{new CodeInstruction(OpCodes.Pop),new CodeInstruction(OpCodes.Ldc_I4_1)});
         break;
       case 11: ops.Insert(3,new CodeInstruction(OpCodes.Br,joinLabel));break;
       case 12: ops.Insert(3,new CodeInstruction(OpCodes.Ldnull));ops.Insert(4,new CodeInstruction(OpCodes.Throw));break;
       case 13:
         var tailLabel=gen.DefineLabel();ops[5].labels.Add(tailLabel);
         ops.Insert(3,new CodeInstruction(OpCodes.Br_S,tailLabel));break;
       case 14:
         ops.InsertRange(3,new[]{new CodeInstruction(OpCodes.Ldstr,"jetpack_up"),new CodeInstruction(OpCodes.Ret)});
         break;
     }
     var before=ops.Select(i=>new CodeInstruction(i)).ToList();
     using(var it=GhostAnimationTranspiler(ops,method).GetEnumerator()){
       try{it.MoveNext();throw new Exception("ambiguous shape yielded partial IL: "+k);}
       catch(InvalidOperationException e){Check(e.Message.Contains("branch"),"reject before first yield: "+k);}
     }
     Check(ops.Count==before.Count && ops.Zip(before,(a,b)=>a.opcode==b.opcode && Equals(a.operand,b.operand)
         && a.labels.SequenceEqual(b.labels) && a.blocks.SequenceEqual(b.blocks)).All(equal=>equal),"no input mutation: "+k);
   }
 }
 public static int Run(){Boundaries();foreach(bool legacy in new[]{true,false})foreach(bool reverse in new[]{false,true})Case(legacy,reverse);
   Console.WriteLine("PASS pogo old/new, "+checks+" checks");return 0;}
}
'@
$dir=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('etgm-pogo-'+[guid]::NewGuid().ToString('N')))).FullName
$cs=Join-Path $dir 'Pogo.cs'
$exe=Join-Path $dir 'Pogo.exe'
try {
    [IO.File]::WriteAllText($cs,$fixture.Replace('__PRODUCT__',$source.Substring($start,$end-$start)))
    $refs=@()
    if ($CoreDir) {
        $CoreDir=(Resolve-Path -LiteralPath $CoreDir).Path
        $refs+='/define:HARMONY_X'
        $refs+=@('0Harmony.dll','MonoMod.Utils.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll') | ForEach-Object { '/r:'+(Join-Path $CoreDir $_) }
    }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:exe "/out:$exe" @refs $cs (Join-Path $PSScriptRoot 'GungeonCraftPatchFixture.cs')
    if($LASTEXITCODE -ne 0){throw "Compile exit $LASTEXITCODE"}
    & $exe $CoreDir
    if($LASTEXITCODE -ne 0){throw "Fixture exit $LASTEXITCODE"}
} finally {
    if([IO.File]::Exists($exe)){[IO.File]::Delete($exe)}
    if([IO.File]::Exists($cs)){[IO.File]::Delete($cs)}
    [IO.Directory]::Delete($dir,$false)
}
