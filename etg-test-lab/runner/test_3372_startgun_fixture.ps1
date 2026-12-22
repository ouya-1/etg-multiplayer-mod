# Extract and execute the real fixture; no game assemblies, build, or game processes.
param([string]$NativeGunSource)
$ErrorActionPreference = 'Stop'
$s = [IO.File]::ReadAllText((Join-Path $PSScriptRoot DriverPlugin.cs))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $options)
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
'PASS DriverPlugin.cs full C#5 syntax: 0 errors'
$a=$s.IndexOf('    static IEnumerable<CodeInstruction> BindNativeStarterGrant'); $b=$s.IndexOf('    int[] sweepIds;', $a)
if($a -lt 0 -or $b -le $a){throw 'Missing production fixture'}
foreach ($needle in @('h.Patch(AccessTools.Method(typeof(PlayerController), "InitializeInventory")', 'fixture.Acquire(GrantedStarters(p), p, definition, id, slot, liveSlot)',
    'fixture.Watch(SweepProjectile)', 'SweepFixture.Cleanup(', 'delegate { fixture.Unwatch(); }', 'delegate { if (originalFunds.HasValue) p.carriedConsumables.Currency = originalFunds.Value; }', 'delegate { if (gateBegan) PickupProbe("EndGunGate"); }',
    'if (local) fixture.Release(', 'fixture.Restored()', 'bool rootProof = StrictPresentation(witness, last);',
    'if (due <= now) break;', 'strictMuzzle |= rootObserved || PeerFile(tag + ".root-seen");')){
    if(!$s.Contains($needle)){throw "Missing production binding: $needle"}
}
$pre=@'
using System;
using System.Linq;
using System.Collections.Generic;
class CodeInstruction { public System.Reflection.Emit.OpCode opcode; public object operand; }
class AccessTools {
 public static System.Reflection.MethodInfo Method(Type t,string n,Type[] a=null){
 var f=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
 return a==null?t.GetMethod(n,f):t.GetMethod(n,f,null,a,null);
 }
}
class Projectile {}
class ProjectileModule {public int clipCapacity=6;public bool ignoredForReloadPurposes;public int GetModNumberOfShotsInClip(PlayerController owner){return clipCapacity;}}
class ProjectileData {} class GameObject {} class Consumables { public int Currency; }
static class Debug { public static void LogError(string m){} }
class ModuleShootData {public int numberShotsFired; public bool needsReload,onCooldown;}
class ProjectileVolleyData {public bool ModulesAreTiers;public List<ProjectileModule> projectiles=new List<ProjectileModule>();}
class Gun {
 public Action<Projectile> PostProcessProjectile;
 public int PickupObjectId,ammo=42;
 public ProjectileModule singleModule=new ProjectileModule();
 public ProjectileVolleyData Volley, modifiedFinalVolley, OptionalReloadVolley, alternateVolley;
 public bool IsTrickGun;
 public Dictionary<ProjectileModule,ModuleShootData> RuntimeModuleData=new Dictionary<ProjectileModule,ModuleShootData>();
 public ProjectileModule DefaultModule {get{return Volley==null?singleModule:Volley.projectiles[0];}}
 public Gun(){RuntimeModuleData.Add(singleModule,new ModuleShootData());}
 ModuleShootData DefaultData {get{return RuntimeModuleData[DefaultModule];}}
 public int ClipShotsRemaining {get{int n=DefaultModule.clipCapacity>0?DefaultModule.clipCapacity-DefaultData.numberShotsFired:ammo;if(n>ammo)ClipShotsRemaining=ammo;return Math.Min(ammo,n);}
   set{DefaultData.numberShotsFired=DefaultModule.clipCapacity-value;}}
 Dictionary<ProjectileModule,ModuleShootData> m_moduleData {get{return RuntimeModuleData;}}
 object m_owner {get{return CurrentOwner;}}
 bool UsesRechargeLikeActiveItem; float m_remainingActiveCooldownAmount;
 bool HandleSpecificInitialGunShoot(ProjectileModule m,ProjectileData p,GameObject g){return true;} // reached after native ready gates; no renderer/game
 // BEGIN native-gates
 bool CheckHasLoadedModule(ProjectileModule m){return !m.ignoredForReloadPurposes&&!m_moduleData[m].needsReload;}
 bool CheckHasLoadedModule(ProjectileVolleyData v){return v.projectiles.Any(CheckHasLoadedModule);}
 public bool IsEmpty {get{return Volley==null?!CheckHasLoadedModule(singleModule):!CheckHasLoadedModule(Volley);}}
 bool HandleInitialGunShoot(ProjectileModule m){return !m_moduleData[m].needsReload&&!m_moduleData[m].onCooldown&&!(UsesRechargeLikeActiveItem&&m_remainingActiveCooldownAmount>0);}
 // END native-gates
 public bool NativeCanFire {get{return !IsReloading&&ammo>0&&!IsEmpty&&HandleInitialGunShoot(DefaultModule);}}
 public void FireLastRound(){if(!NativeCanFire||ClipShotsRemaining!=1)throw new Exception("not a fireable final round");
   ammo--;DefaultData.numberShotsFired++;if(DefaultData.numberShotsFired>=DefaultModule.clipCapacity)DefaultData.needsReload=true;DefaultData.onCooldown=true;}
 // Fixture-only tick representing completion of native HandleModuleCooldown; never called by the driver.
 public void FinishNativeCooldown(ProjectileModule m){if(!RuntimeModuleData[m].onCooldown)throw new Exception("expected active cooldown");RuntimeModuleData[m].onCooldown=false;}
 public void StartNativeReload(){if(!IsEmpty)throw new Exception("expected empty");IsReloading=true;}
 public bool IsReloading,IsCharging,IsFiring,RequiresFundsToShoot;
 public PlayerController CurrentOwner;
 public int ReloadFinishes; public bool ReloadStuck;
 public void ForceImmediateReload(bool immediate){if(!immediate)throw new Exception("not immediate");
   ReloadFinishes++;if(!ReloadStuck){IsReloading=false;foreach(var pair in RuntimeModuleData){pair.Value.numberShotsFired=Math.Max(pair.Key.clipCapacity-ammo,0);pair.Value.needsReload=false;}}}
 public void CeaseAttack(bool v){IsFiring=false;IsCharging=false;}
}
class PlayerController {
 public Consumables carriedConsumables=new Consumables();
 public bool UsingAlternateStartingGuns; public List<int> startingGunIds=new List<int>(),startingAlternateGunIds=new List<int>();
 public GunInventory inventory; public Gun CurrentGun;
 public PlayerController(){inventory=new GunInventory{Owner=this};}
}
class GunInventory {
 public PlayerController Owner; public bool DualWielding; public int maxGuns=6,Added,Destroyed;
 public int? ReturnedId;
 public List<Gun> AllGuns=new List<Gun>(); public int GunCountModified {get{return AllGuns.Count;}}
 public Gun AddGunToInventory(Gun g,bool active){Added++;var n=new Gun{PickupObjectId=ReturnedId??g.PickupObjectId,CurrentOwner=Owner};AllGuns.Add(n);Owner.CurrentGun=n;return n;}
 public void ChangeGun(int offset){Owner.CurrentGun=AllGuns[AllGuns.IndexOf(Owner.CurrentGun)+offset];}
 public void DestroyGun(Gun g){Destroyed++; var i=AllGuns.FindIndex(x=>x.PickupObjectId==g.PickupObjectId);AllGuns.RemoveAt(i);Owner.CurrentGun=AllGuns.FirstOrDefault();}
}
class EtgLabDriver {
 static void CheckSyn(bool good,string error){if(!good)throw new InvalidOperationException(error);}
'@
# Optional read-only witness: compile actual decompiled loaded/initial-fire predicates into
# the harness. No game DLL or game process; standalone runs use the ordinary no-funds projection.
if($NativeGunSource) {
 $native=[IO.File]::ReadAllText($NativeGunSource)
 function NativeSpan([string]$start,[string]$next) {
  $i=$native.IndexOf($start,[StringComparison]::Ordinal)
  if($i -lt 0){throw "Missing native predicate: $start"}
  $j=$native.IndexOf($next,$i+$start.Length,[StringComparison]::Ordinal)
  if($j -lt 0){throw "Missing native predicate boundary: $next"}
  $native.Substring($i,$j-$i)
 }
 $loaded=NativeSpan 'private bool CheckHasLoadedModule(ProjectileModule module)' 'private void CreateAmp()'
 $fire=NativeSpan 'private bool HandleInitialGunShoot(ProjectileModule module,' 'private void IncrementModuleFireCountAndMarkReload('
 $empty=[regex]::Match($native,'public bool IsEmpty => ([^;]+);')
 if(!$empty.Success){throw 'Missing native IsEmpty predicate'}
 $begin=$pre.IndexOf('// BEGIN native-gates'); $end=$pre.IndexOf('// END native-gates',$begin)
 $pre=$pre.Substring(0,$begin)+$loaded+$fire+'public bool IsEmpty {get{return '+$empty.Groups[1].Value+';}}'+[Environment]::NewLine+$pre.Substring($end)
 'Native predicates: extracted Gun.CheckHasLoadedModule(single/volley), IsEmpty and HandleInitialGunShoot(single)'
}
$post=@'
 static int n;
 static void Assert(bool v,string m){if(!v)throw new Exception(m);}
 static void Pass(string m){Console.WriteLine("PASS "+(++n)+" "+m);}
 class Case {
   public PlayerController p=new PlayerController(); public Gun first, second, prefab=new Gun{PickupObjectId=413}; public StarterLoadout anchor;
   public SweepFixture f=new SweepFixture();
   public Case(bool alternate=false,int? returnedId=null,bool replaceBeforeSample=false){
     p.UsingAlternateStartingGuns=alternate;
     (alternate?p.startingAlternateGunIds:p.startingGunIds).AddRange(new[]{413,584});
     p.inventory.ReturnedId=returnedId;
     first=GrantNativeStarter(p.inventory,prefab,true);p.inventory.ReturnedId=null;
     second=GrantNativeStarter(p.inventory,new Gun{PickupObjectId=584},true);
     if(replaceBeforeSample) first=p.inventory.AllGuns[0]=new Gun{PickupObjectId=413,CurrentOwner=p};
     p.CurrentGun=first;anchor=GrantedStarters(p);p.inventory.Added=0;
   }
   public void Take(int slot=2){f.Acquire(anchor,p,prefab,413,2,slot);}
 }
 static void Reject(string m,string expected,Action<Case> mutate,Case input=null){
   var c=input??new Case();mutate(c);int before=c.p.inventory.AllGuns.Count;Gun original=c.p.CurrentGun;
   try {c.Take();} catch(InvalidOperationException e){
     Assert(e.Message.Contains(expected),m+" unexpected: "+e.Message);
     Assert(!c.f.Borrow&&Object.ReferenceEquals(c.f.Gun,null)&&c.p.inventory.Added==0&&c.p.inventory.Destroyed==0&&c.p.inventory.AllGuns.Count==before&&Object.ReferenceEquals(c.p.CurrentGun,original),m+" changed inventory");Pass(m);return;
   } throw new Exception("accepted "+m);
 }
 public static int Main(){
   var c=new Case();
   c.f.Acquire(c.anchor,c.p,new Gun{PickupObjectId=700},700,2,2);
   Assert(!c.f.Borrow&&c.p.inventory.Added==1&&c.f.Gun.PickupObjectId==700,"clone");
   c.f.Release(2);Assert(c.f.Restored()&&c.p.inventory.Destroyed==1&&Object.ReferenceEquals(c.p.CurrentGun,c.first),"clone restore");Pass("unowned clone + clone-only destruction");
   foreach(var alternate in new[]{false,true}){
     c=new Case(alternate); c.Take();Assert(c.f.Borrow&&Object.ReferenceEquals(c.f.Gun,c.first),"reference");c.first.ammo=1;c.first.ClipShotsRemaining=0;c.first.IsFiring=true;
     c.f.Release(2);Assert(c.f.Restored()&&c.first.ammo==42&&c.first.ClipShotsRemaining==6&&!c.first.IsFiring&&c.p.inventory.Added==0&&c.p.inventory.Destroyed==0,"restore");Pass(alternate?"alternate starter restore":"default starter restore");
   }
   c=new Case();c.Take();c.p.CurrentGun=c.second;c.first.ClipShotsRemaining=1;c.f.Release(2);
   Assert(c.f.Restored()&&Object.ReferenceEquals(c.first,c.p.CurrentGun)&&c.first.ClipShotsRemaining==6&&c.p.inventory.Destroyed==0,"selection restore");Pass("restore changed selection only from verified bag member");
   c=new Case();c.Take();c.p.CurrentGun=new Gun{PickupObjectId=584,CurrentOwner=c.p};try{c.f.Release(2);throw new Exception("foreign active accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("unverified active")&&c.p.inventory.Destroyed==0,"foreign selection");}Pass("untracked active gun fails closed");
   c=new Case();c.Take();int oldCalls=0,newCalls=0;Action<Projectile> old=x=>oldCalls++;Action<Projectile> hand=x=>newCalls++;
   c.first.PostProcessProjectile=old;c.f.Watch(hand);c.first.PostProcessProjectile(null);c.f.Unwatch();c.f.Release(2);c.first.PostProcessProjectile(null);
   Assert(oldCalls==2&&newCalls==1&&c.first.PostProcessProjectile==old&&c.f.Restored(),"callback restore");Pass("detach only fixture observer; preserve original callback");
   c=new Case();c.Take();c.first.PostProcessProjectile=hand;try{c.f.Watch(hand);throw new Exception("duplicate observer accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("already attached"),"duplicate observer");}c.f.Unwatch();c.f.Release(2);Assert(c.first.PostProcessProjectile==hand,"existing observer lost");Pass("duplicate observer rejected without removing preexisting hook");
   Reject("wrong prefab","Invalid gun prefab",x=>x.prefab.PickupObjectId++);
   Reject("null prefab","Invalid gun prefab",x=>x.prefab=null);
   Reject("duplicate reference","Duplicate owned gun",x=>x.p.inventory.AllGuns.Add(x.first));
   Reject("distinct duplicate ID","Duplicate owned gun",x=>x.p.inventory.AllGuns.Add(new Gun{PickupObjectId=413,CurrentOwner=x.p}));
   Reject("foreign owner","Wrong candidate owner",x=>x.first.CurrentOwner=new PlayerController());
   Reject("same ID replacement","unique original starter",x=>{x.p.CurrentGun=x.p.inventory.AllGuns[0]=new Gun{PickupObjectId=413,CurrentOwner=x.p};});
   Reject("wrong bag slot","Starter bag slot drift",x=>x.p.inventory.AllGuns.Reverse());
   Reject("nonstarter","unique original starter",x=>{x.anchor=null;});
   Reject("not equipped","Unrestorable starter state",x=>x.p.CurrentGun=x.second);
   Reject("borrow at capacity","No free gun slot",x=>x.p.inventory.maxGuns=2);
   Reject("new clone at capacity","No free gun slot",x=>{x.first.PickupObjectId=300;x.p.inventory.maxGuns=2;});
   Reject("wrong inventory owner","Wrong inventory owner",x=>x.p.inventory.Owner=new PlayerController());
   c=new Case();try{c.Take(3);throw new Exception("wrong actor slot accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("Wrong actor slot"),"actor slot reason");}Pass("wrong actor slot");
   c=new Case();c.Take();c.p.inventory.AllGuns.Reverse();try{c.f.Release(2);throw new Exception("reordered accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("layout changed")&&c.p.inventory.Destroyed==0,"reorder");}Pass("cleanup rejects changed layout without destroy");
   c=new Case();c.Take();c.p.inventory.AllGuns.Add(c.first);try{c.f.Release(2);throw new Exception("duplicate at release accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("unverified fixture cleanup")&&c.p.inventory.Destroyed==0,"ambiguous");}Pass("cleanup rejects ambiguous reference without destroy");
   var meth=AccessTools.Method(typeof(GunInventory),"AddGunToInventory",new[]{typeof(Gun),typeof(bool)});
   var instruction=new CodeInstruction{opcode=System.Reflection.Emit.OpCodes.Callvirt,operand=meth};
   var bound=BindNativeStarterGrant(new[]{instruction}).Single();
   Assert(bound.opcode==System.Reflection.Emit.OpCodes.Call&&Equals(bound.operand,AccessTools.Method(typeof(EtgLabDriver),"GrantNativeStarter")),"native binding");Pass("exact native callsite bound to grant wrapper");
   try{BindNativeStarterGrant(new CodeInstruction[0]);throw new Exception("missing grant site accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("Unknown native"),"missing site");}Pass("changed native site rejects binding");
   Reject("actual grant ID 999 later becomes declared 413","unique original starter",x=>x.first.PickupObjectId=413,new Case(false,999));
   Reject("same ID impostor planted before first sample","unique original starter",x=>{},new Case(false,null,true));
   Reject("unknown inventory cannot build a late anchor","unique original starter",x=>{var inv=new GunInventory{Owner=x.p};inv.AllGuns.Add(x.first);x.p.inventory=inv;x.anchor=GrantedStarters(x.p);});
   c=new Case();c.Take();int changed=0;Action<Projectile> added=x=>changed++;c.first.PostProcessProjectile=old;c.f.Watch(hand);
   c.first.PostProcessProjectile+=added;c.first.PostProcessProjectile-=old;c.f.Unwatch();c.f.Release(2);
   c.first.PostProcessProjectile(null);Assert(changed==1&&c.first.PostProcessProjectile==added&&c.f.Restored(),"live subscriptions");
   Pass("keep new external subscriber and respect external unsubscribe");
   c=new Case();c.Take();c.first.PostProcessProjectile=old;c.f.Watch(hand);c.first.PostProcessProjectile+=hand;
   c.first.ammo=2;int funds=0,gate=0,released=0;
   try{SweepFixture.Cleanup(c.f.Unwatch,delegate{funds=41;},delegate{gate++;throw new InvalidOperationException("gate teardown");},delegate{c.f.Release(2);released++;});throw new Exception("cleanup errors hidden");}
   catch(InvalidOperationException e){Assert(e.Message.Contains("Fixture observer still attached")&&e.Message.Contains("gate teardown")&&funds==41&&gate==1&&c.first.ammo==42,"independent cleanup "+e.Message);}
   // The inventory cleanup writes ammo before reporting that the duplicated observer is still attached.
   Assert(released==0,"duplicate callback must leave restoration unverified");Pass("cleanup continues after failures and aggregates multiple errors");
   c=new Case();c.Take();c.first.ammo=5;c.first.ClipShotsRemaining=1;c.first.IsReloading=true;c.f.Release(2);
   Assert(c.first.ReloadFinishes==1&&!c.first.IsReloading&&c.first.ammo==42&&c.first.ClipShotsRemaining==6&&c.f.Restored(),"reload exit");Pass("early exit closes native reload before ammo/clip restore");
   c=new Case();c.Take();c.first.ammo=5;c.first.ClipShotsRemaining=1;c.first.IsReloading=true;c.first.ReloadStuck=true;
   try{c.f.Release(2);throw new Exception("stuck reload accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("not idle before ammo")&&c.first.ammo==5&&c.first.ClipShotsRemaining==1,"stuck reload");}Pass("failed native reload settlement cannot overwrite ammo/clip");
   c=new Case();c.p.CurrentGun=c.second;c.f.Acquire(c.anchor,c.p,new Gun{PickupObjectId=700},700,2,2);c.f.Release(2);
   Assert(c.f.Restored()&&c.p.inventory.Destroyed==1&&Object.ReferenceEquals(c.p.CurrentGun,c.second),"clone prior slot");Pass("clone restores original nonfirst selected gun");
   c=new Case();c.f.Acquire(c.anchor,c.p,new Gun{PickupObjectId=700},700,2,2);c.p.inventory.AllGuns[1]=new Gun{PickupObjectId=584,CurrentOwner=c.p};
   try{c.f.Release(2);throw new Exception("contaminated clone cleanup accepted");}catch(InvalidOperationException e){Assert(e.Message.Contains("before destruction")&&c.p.inventory.Destroyed==0,"clone preflight");}Pass("foreign nontarget slot blocks clone destruction");
   c=new Case();c.first.ClipShotsRemaining=1;var d=c.first.RuntimeModuleData[c.first.DefaultModule];
   Assert(!d.needsReload&&!c.first.IsEmpty&&c.first.NativeCanFire,"initial last round");c.Take();c.first.FireLastRound();
   Assert(c.first.ClipShotsRemaining==0&&c.first.IsEmpty&&!c.first.NativeCanFire&&d.needsReload&&!c.first.IsReloading&&d.onCooldown,"last round sets needsReload/cooldown without starting reload");
   c.first.FinishNativeCooldown(c.first.DefaultModule);
   c.f.Release(2);
   Assert(c.f.Restored()&&c.first.ammo==42&&c.first.ClipShotsRemaining==1&&d.numberShotsFired==5&&!d.needsReload&&!c.first.IsEmpty&&c.first.NativeCanFire&&c.first.ReloadFinishes==0&&c.p.inventory.Destroyed==0,"last round recovery");
   Pass("last-round abort: Restored="+c.f.Restored()+" ammo="+c.first.ammo+" clip="+c.first.ClipShotsRemaining+" shots="+d.numberShotsFired+" needsReload="+d.needsReload+" IsEmpty="+c.first.IsEmpty+" nativeCanFire="+c.first.NativeCanFire+" destroyed="+c.p.inventory.Destroyed);
   c=new Case();c.first.ClipShotsRemaining=0;d=c.first.RuntimeModuleData[c.first.DefaultModule];d.needsReload=true;c.Take();c.first.StartNativeReload();
   c.f.Release(2);Assert(c.f.Restored()&&c.first.ReloadFinishes==1&&!c.first.IsReloading&&c.first.ammo==42&&c.first.ClipShotsRemaining==0&&d.numberShotsFired==6&&d.needsReload&&c.first.IsEmpty&&!c.first.NativeCanFire&&c.p.inventory.Destroyed==0,"empty reload abort");
   Pass("empty reload abort: Restored="+c.f.Restored()+" ammo="+c.first.ammo+" clip="+c.first.ClipShotsRemaining+" shots="+d.numberShotsFired+" needsReload="+d.needsReload+" IsEmpty="+c.first.IsEmpty+" nativeCanFire="+c.first.NativeCanFire+" reloadFinishes="+c.first.ReloadFinishes+" destroyed="+c.p.inventory.Destroyed);
   c=new Case();var other=new ProjectileModule();var otherData=new ModuleShootData{numberShotsFired=6,needsReload=true};
   c.first.Volley=new ProjectileVolleyData();c.first.Volley.projectiles.AddRange(new[]{c.first.singleModule,other});c.first.RuntimeModuleData.Add(other,otherData);
   c.Take();otherData.numberShotsFired=1;otherData.needsReload=false;c.f.Release(2);
   Assert(c.f.Restored()&&otherData.numberShotsFired==6&&otherData.needsReload&&c.first.ClipShotsRemaining==6,"distinct module state");
   otherData.needsReload=false;Assert(!c.f.Restored(),"hidden needsReload not verified");otherData.needsReload=true;otherData.numberShotsFired--;
   Assert(!c.f.Restored(),"nondefault shots not verified");Pass("distinct volley module counters/flags restored by reference and both verified");
   Reject("unmapped module rejected before borrowing","Unrestorable starter module layout",x=>x.first.RuntimeModuleData.Clear());
   Reject("extra runtime entry rejected before borrowing","Unrestorable starter module layout",x=>x.first.RuntimeModuleData.Add(new ProjectileModule(),new ModuleShootData()));
   Reject("ambiguous shared runtime data rejected before borrowing","Unrestorable starter module layout",x=>{var o=new ProjectileModule();x.first.Volley=new ProjectileVolleyData();x.first.Volley.projectiles.AddRange(new[]{x.first.singleModule,o});x.first.RuntimeModuleData.Add(o,x.first.RuntimeModuleData[x.first.singleModule]);});
   Reject("conditional reload volley rejected before borrowing","Unrestorable starter module layout",x=>x.first.OptionalReloadVolley=new ProjectileVolleyData());
   c=new Case();c.Take();c.first.ammo=9;var replacement=new ModuleShootData{numberShotsFired=4,needsReload=true};c.first.RuntimeModuleData[c.first.DefaultModule]=replacement;
   try{c.f.Release(2);throw new Exception("accepted replacement");}catch(InvalidOperationException e){Assert(e.Message.Contains("module layout changed")&&c.first.ammo==9&&replacement.numberShotsFired==4&&replacement.needsReload&&!c.f.Restored(),"changed runtime reference");}Pass("changed module data reference is not overwritten");
   c=new Case();c.first.ammo=2;d=c.first.RuntimeModuleData[c.first.DefaultModule];c.Take();Assert(d.numberShotsFired==0,"snapshot read mutated raw counter");
   d.numberShotsFired=5;c.f.Release(2);Assert(c.f.Restored()&&d.numberShotsFired==0&&c.first.ammo==2,"verification read normalized raw count");
   Assert(c.first.ClipShotsRemaining==2&&d.numberShotsFired==4,"native getter side effect control");Pass("snapshot and verification do not invoke mutating native clip getter");
   Reject("tier-changing layout rejected before borrowing","Unrestorable starter module layout",x=>{x.first.Volley=new ProjectileVolleyData{ModulesAreTiers=true};x.first.Volley.projectiles.Add(x.first.singleModule);});
   c=new Case();c.first.ClipShotsRemaining=1;d=c.first.RuntimeModuleData[c.first.DefaultModule];c.Take();c.first.FireLastRound();
   try{c.f.Release(2);throw new Exception("certified active native cooldown");}
   catch(InvalidOperationException e){Assert(e.Message.Contains("cooldown still active"),"wrong cooldown failure: "+e.Message);}
   Assert(!c.f.Restored()&&d.onCooldown&&!c.first.IsEmpty&&!c.first.NativeCanFire&&c.first.ammo==42&&c.first.ClipShotsRemaining==1&&d.numberShotsFired==5&&!d.needsReload&&c.p.inventory.Destroyed==0,"active cooldown falsely restored or cleared");
   Pass("last-round cooldown at release: Restored="+c.f.Restored()+" onCooldown="+d.onCooldown+" nativeCanFire="+c.first.NativeCanFire+" destroyed="+c.p.inventory.Destroyed);
   c.first.FinishNativeCooldown(c.first.DefaultModule);
   Assert(c.f.Restored()&&c.first.NativeCanFire&&!d.onCooldown,"not ready after native cooldown ends");Pass("ready only after native cooldown finishes");
   c=new Case();d=c.first.RuntimeModuleData[c.first.DefaultModule];d.onCooldown=true;
   Reject("pre-existing active cooldown rejected before borrow","already on native cooldown",x=>{},c);Assert(d.onCooldown,"borrow cleared native cooldown");
   Reject("nondefault active cooldown rejected before borrow","already on native cooldown",x=>{var m=new ProjectileModule();x.first.Volley=new ProjectileVolleyData();x.first.Volley.projectiles.AddRange(new[]{x.first.singleModule,m});x.first.RuntimeModuleData.Add(m,new ModuleShootData{onCooldown=true});});
   Reject("trick gun with mapped raw volley and null alternate rejected before borrow","Unrestorable starter module layout",x=>{x.first.Volley=new ProjectileVolleyData();x.first.Volley.projectiles.Add(x.first.singleModule);x.first.alternateVolley=null;x.first.IsTrickGun=true;});
   Console.WriteLine("PASS "+n+" production fixture cases");return 0;
 }
}
'@
$t=Join-Path ([IO.Path]::GetTempPath()) ('etgm-3372-startgun-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($t)
try{
 $cs=Join-Path $t fixture.cs; $exe=Join-Path $t fixture.exe
 [IO.File]::WriteAllText($cs,$pre+[Environment]::NewLine+$s.Substring($a,$b-$a)+$post,[Text.UTF8Encoding]::new($false))
 $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
 & $csc /nologo /warn:0 /langversion:5 "/out:$exe" $cs
 if($LASTEXITCODE){throw "csc exit $LASTEXITCODE"}
 & $exe; if($LASTEXITCODE){throw "fixture exit $LASTEXITCODE"}
}finally{[IO.Directory]::Delete($t,$true)}
