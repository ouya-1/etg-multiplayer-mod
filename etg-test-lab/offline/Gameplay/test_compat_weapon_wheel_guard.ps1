# Only self-authored fixtures execute. Optionally exercise a standalone copy of the frameworks.
[CmdletBinding()] param([string]$CoreDir)
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerPersonalGunSelect.cs'))
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$menu = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'))
$startup = [IO.File]::ReadAllText((Join-Path $root 'src/Runtime/EtgMultiplayerMod.cs'))
$wire = [regex]::Match($menu,'(?s)InstallPersonalGunSelectHooks\(harmony\);\s*InstallPersonalPauseHooks\(harmony\);\s*harmony\.Patch\(AccessTools\.Method\(typeof\(SteamManager\), "Awake"\),\s*postfix: new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "SteamManagerAwakePostfix"\)\);')
$boundary = [regex]::Match($startup,'(?ms)^        private bool TryInstallStartupHook\(string name, Action install\).*?^        }')
if (!$wire.Success -or !$boundary.Success) { throw 'Production menu wiring / install boundary missing' }
$from = $source.IndexOf('        private void InstallPersonalGunSelectHooks(')
$to = $source.IndexOf('        public static IEnumerable<CodeInstruction> PersonalGunSelectTranspiler(')
$end = $source.LastIndexOf('    }')
if ($from -lt 0 -or $to -le $from -or $end -le $to) { throw 'Production guard / stock hooks missing' }
$guard = $source.Substring($from,$end-$from)
$guard += [Environment]::NewLine + $boundary.Value + [Environment]::NewLine + 'public void InstallMenu(Harmony harmony) {' + $wire.Value + '}'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('wheel-guard-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($tmp)
try {
$head = @'
using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
public class GameUIRoot { public IEnumerator HandleMetalGearGunSelect(PlayerController p,int n){return null;} }
public class SteamManager { public void Awake(){} }
public class PlayerController {}
public class GameObject {}
public static class BraveTime {
    public static int Set, Clear;
    public static void RegisterTimeScaleMultiplier(float value, GameObject source) { Set++; }
    public static void ClearMultiplier(GameObject source) { Clear++; }
}
namespace BepInEx {
 public sealed class PluginInfo { public object Instance; public Metadata Metadata; }
 public sealed class Metadata { public string GUID; public Version Version; }
 namespace Bootstrap { public static class Chainloader { public static readonly Dictionary<string,PluginInfo> PluginInfos = new Dictionary<string,PluginInfo>(); } }
}
namespace HarmonyLib {
 public class HarmonyMethod {
   public MethodInfo Method;
   public HarmonyMethod(Type owner,string name){Method=AccessTools.Method(owner,name);}
 }
 public class Harmony {
   public MethodInfo Target, Prefix;
   public bool Fail; public int Steam,Stock;
   public void Patch(MethodInfo target,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod transpiler=null){
      if(target==null)throw new Exception("null target");
      if(transpiler!=null){Stock++;return;} if(postfix!=null){if(target.DeclaringType==typeof(SteamManager))Steam++;return;}
      if(Fail)throw new InvalidOperationException("fixture optional install failed");
      if(Target!=null)throw new Exception("duplicate patch");Target=target;Prefix=prefix.Method;}
 }
 public class CodeInstruction {public object operand; public bool Calls(MethodInfo m){return object.Equals(operand,m);} }
 public static class AccessTools {
   public static MethodInfo Method(Type type,string name,Type[] args=null) {
     var f=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
     return args==null?type.GetMethod(name,f):type.GetMethod(name,f,null,args,null);
   }
   public static MethodInfo EnumeratorMoveNext(MethodInfo m){return m;}
 }
}
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted;
    readonly HashSet<GameObject> personalGunSelectSources=new HashSet<GameObject>();
    static string MenuText(string a,string b){return a;}
    void SetSteamNotice(string s,float f){}
'@
$tail = @'
    public static void Install(Harmony h){TryInstallWeaponWheelGuard(h);}
    public static IEnumerator Later(Harmony h){return new EtgMultiplayerPlugin().RetryWeaponWheelAfterStartup(h);}
    public static int Pause, Errors;
    public static IEnumerator Deferred;
    void StartCoroutine(IEnumerator x){Deferred=x;}
    void InstallPersonalPauseHooks(Harmony h){Pause++;}
    static void PersonalPauseInputTranspiler(){}
    static void SteamManagerAwakePostfix(){}
    void LogCritical(string s){if(s.IndexOf("fixture optional install failed")<0)throw new Exception(s);Errors++;}
    public static MethodInfo Unique(MethodInfo[] a){return UniqueWeaponWheelFactory(a);}
    public static void State(int x){Instance=x<0?null:new EtgMultiplayerPlugin{sessionStarted=x>0};}
}
public sealed class Token : IEnumerator {
    public int Moves;
    public object Current{get{return null;}} public bool MoveNext(){Moves++;return false;} public void Reset(){throw new NotSupportedException();}
}
public static class WheelTest {
 static readonly string Guid="morphious86.etg.radialgunselect";
 static int checks,wheel;
 static Token wheelToken=new Token();
 static void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
 public static IEnumerator ThirdParty(){wheel++;return wheelToken;}
 static object Make(string name, string version, string shape) {
   var id=new AssemblyName(name);id.Version=new Version(version);
   var mod=AppDomain.CurrentDomain.DefineDynamicAssembly(id,AssemblyBuilderAccess.Run).DefineDynamicModule("fixture");
   var owner=mod.DefineType(shape=="namespace"?"Synthetic.HooksManager":"RadialGunSelect.HooksManager",TypeAttributes.Public);
   var p=new Type[]{typeof(Func<GameUIRoot,PlayerController,int,IEnumerator>),typeof(GameUIRoot),typeof(PlayerController),typeof(int)};
   if(shape=="parameter")p[2]=typeof(object);
   if(shape=="orig")p[0]=typeof(Delegate);
   var ret=shape=="return"?typeof(object):typeof(IEnumerator);
   var attr=(shape=="public"?MethodAttributes.Public:MethodAttributes.Private)|(shape=="instance"?(MethodAttributes)0:MethodAttributes.Static);
   var modifier=new[]{typeof(System.Runtime.CompilerServices.IsVolatile)};
   var modifiers=new Type[][]{null,null,null,modifier};
   var method=owner.DefineMethod("HandleMetalGearGunSelect",attr,
       shape=="vararg"?CallingConventions.VarArgs:CallingConventions.Standard,ret,
       shape=="modret"?modifier:null,null,p,null,shape=="modparam"?modifiers:null);
   if(shape=="generic")method.DefineGenericParameters("T");
   var il=method.GetILGenerator();il.Emit(OpCodes.Call,typeof(WheelTest).GetMethod("ThirdParty"));il.Emit(OpCodes.Ret);
   var decoy=owner.DefineMethod("HandleMetalGearGunSelect",MethodAttributes.Public|MethodAttributes.Static,typeof(IEnumerator),new Type[]{p[1],p[2],p[3]});
   il=decoy.GetILGenerator();il.Emit(OpCodes.Ldnull);il.Emit(OpCodes.Ret);
   if(shape=="multiple"){
      var second=owner.DefineMethod("HandleMetalGearGunSelect",attr,ret,p);
      il=second.GetILGenerator();il.Emit(OpCodes.Ldnull);il.Emit(OpCodes.Ret);
   }
   owner.CreateType();
   if(shape=="decoy")mod.DefineType("Decoy.HooksManager",TypeAttributes.Public).CreateType();
   return Activator.CreateInstance(mod.DefineType("Synthetic.Module",TypeAttributes.Public).CreateType());
 }
 static void Set(object plugin,string guid,string version){
   BepInEx.Bootstrap.Chainloader.PluginInfos[Guid]=new BepInEx.PluginInfo{Instance=plugin,Metadata=new BepInEx.Metadata{GUID=guid,Version=new Version(version)}};
 }
 static Harmony Probe(){var h=new Harmony();EtgMultiplayerPlugin.Install(h);return h;}
 static IEnumerator Call(Harmony h,Func<GameUIRoot,PlayerController,int,IEnumerator> orig,GameUIRoot root,PlayerController player,int count){
   var args=new object[]{orig,root,player,count,null};
   bool run=(bool)h.Prefix.Invoke(null,args);
   return run?(IEnumerator)h.Target.Invoke(null,new object[]{orig,root,player,count}):(IEnumerator)args[4];
 }
 public static void Main() {
   const string name="RadialGunSelect", av="1.0.0.0", pv="1.1.0";
   var retryHost=Probe();Check(retryHost.Target==null,"not installed when absent");
   var retry=EtgMultiplayerPlugin.Later(retryHost);Check(retry.MoveNext()&&retryHost.Target==null,"one-frame load-order retry");
   var good=Make(name,av,"good");Set(good,Guid,pv);Check(!retry.MoveNext()&&retryHost.Target!=null,"late plugin hooked");
   Set(null,Guid,pv);Check(Probe().Target==null,"null instance");
   Set(good,"wrong.guid",pv);Check(Probe().Target==null,"wrong GUID");
   Set(good,Guid,"1.1.1");Check(Probe().Target==null,"wrong plugin version");
   Set(Make("RadialGunSelectClone",av,"good"),Guid,pv);Check(Probe().Target==null,"wrong assembly name");
   Set(Make(name,"1.0.0.1","good"),Guid,pv);Check(Probe().Target==null,"wrong assembly version");
   foreach(var shape in new[]{"parameter","orig","return","public","instance","generic","namespace","vararg","modret","modparam","multiple"}){
      Set(Make(name,av,shape),Guid,pv);Check(Probe().Target==null,"wrong shape: "+shape);
   }
   Set(good,Guid,pv);var h=Probe();Check(h.Target!=null&&h.Target.IsPrivate&&h.Target.IsStatic&&h.Prefix!=null,"exact factory");
   Check(h.Target.DeclaringType.FullName=="RadialGunSelect.HooksManager","full type identity");
   Check(EtgMultiplayerPlugin.Unique(new[]{h.Target,h.Target})==null,"multiple exact candidates must fail closed");
   Set(Make(name,av,"decoy"),Guid,pv);Check(Probe().Target!=null,"unrelated short name does not mask exact owner");
   Set(good,Guid,pv);var fail=new Harmony{Fail=true};var menu=new EtgMultiplayerPlugin();
   menu.InstallMenu(fail);Check(fail.Stock==2&&EtgMultiplayerPlugin.Pause==1&&fail.Steam==1&&EtgMultiplayerPlugin.Errors==1,"optional patch throw cannot prevent actual menu tail");
   Set(null,Guid,pv);var delayed=new Harmony{Fail=true};menu.InstallMenu(delayed);
   var d=EtgMultiplayerPlugin.Deferred;Check(d!=null&&d.MoveNext()&&delayed.Steam==1,"absent plugin schedules once and completes menu wiring");
   Set(good,Guid,pv);Check(!d.MoveNext()&&!d.MoveNext()&&EtgMultiplayerPlugin.Errors==2,"delayed exception isolated without polling");
   var bound=h.Prefix.GetParameters();var target=h.Target.GetParameters();
   Check(h.Prefix.ReturnType==typeof(bool)&&bound.Length==5,"prefix ABI");
   for(int i=0;i<4;i++)Check(bound[i].Name=="__"+i && bound[i].ParameterType==target[i].ParameterType,"Harmony positional binding");
   Check(bound[4].Name=="__result"&&bound[4].ParameterType==typeof(IEnumerator).MakeByRefType(),"ref result binding");
   var root=new GameUIRoot();var players=new[]{new PlayerController(),new PlayerController()};var tok=new Token();int origCalls=0;
   foreach(int state in new[]{-1,0}){
      EtgMultiplayerPlugin.State(state);int before=wheel;
      var got=Call(h,delegate {origCalls++;return tok;},root,players[0],2);
      Check(got==wheelToken&&wheel==before+1&&origCalls==0&&wheelToken.Moves==0,"offline factory");
   }
   int offlineWheel=wheel;EtgMultiplayerPlugin.State(1);
   for(int i=0;i<players.Length;i++){
      var expected=players[i];int count=i==0?3:-7;
      var got=Call(h,delegate(GameUIRoot g,PlayerController p,int n){origCalls++;
         Check(g==root&&p==expected&&n==count,"identity and numToL");return tok;},root,expected,count);
      Check(got==tok&&origCalls==i+1&&wheel==offlineWheel&&tok.Moves==0,"online result/orig once/no advance");
   }
   var originalError=new InvalidOperationException("orig sentinel");bool escaped=false;
   try {Call(h,delegate{throw originalError;},root,players[0],5);}catch(TargetInvocationException ex){escaped=Object.ReferenceEquals(ex.InnerException,originalError);}
   Check(escaped,"orig runtime error not swallowed");
   var source=new GameObject();
   var instructions=new[]{new CodeInstruction{operand=typeof(BraveTime).GetMethod("RegisterTimeScaleMultiplier")},new CodeInstruction{operand=typeof(BraveTime).GetMethod("ClearMultiplier")}};
   var rewritten=new List<CodeInstruction>(EtgMultiplayerPlugin.PersonalGunSelectTranspiler(instructions));
   ((MethodInfo)rewritten[0].operand).Invoke(null,new object[]{0.05f,source});
   ((MethodInfo)rewritten[1].operand).Invoke(null,new object[]{source});
   Check(BraveTime.Set==0&&BraveTime.Clear==0,"online stock selection no global slow motion");
   EtgMultiplayerPlugin.State(0);((MethodInfo)rewritten[0].operand).Invoke(null,new object[]{0.05f,source});
   ((MethodInfo)rewritten[1].operand).Invoke(null,new object[]{source});
   Check(BraveTime.Set==1&&BraveTime.Clear==1,"offline stock time calls unchanged");
   Console.WriteLine("PASS: {0} checks; CLR {1}; C#5 projection, synthetic factory, no actual Harmony detour",checks,Environment.Version);
 }
}
'@
$inputFile = Join-Path $tmp 'wheel.cs'
$exe = Join-Path $tmp 'wheel.exe'
[IO.File]::WriteAllText($inputFile,($head + [Environment]::NewLine + $guard + [Environment]::NewLine + $tail),[Text.UTF8Encoding]::new($true))
& $csc /nologo /langversion:5 /target:exe "/out:$exe" $inputFile
if ($LASTEXITCODE -ne 0) { throw "C#5 compilation failed: $LASTEXITCODE" }
& $exe
if ($LASTEXITCODE -ne 0) { throw "Wheel fixture failed: $LASTEXITCODE" }
if ($CoreDir) {
    # A physical Temp staging directory only: never probe a game installation or a private ZIP.
    $tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    $core = [IO.Path]::GetFullPath($CoreDir).TrimEnd('\')
    if (!$core.StartsWith($tempBase,[StringComparison]::OrdinalIgnoreCase)) { throw 'Use a standalone framework copy under Temp' }
    $dir = [IO.Path]::GetPathRoot($core)
    foreach($part in $core.Substring($dir.Length).Split('\')) {
        $dir = Join-Path $dir $part
        $attrs = [IO.File]::GetAttributes($dir)
        if (!($attrs -band [IO.FileAttributes]::Directory) -or ($attrs -band [IO.FileAttributes]::ReparsePoint)) { throw "Unsafe framework directory: $dir" }
    }
    $required = @{'0Harmony'='2.9.0.0';'MonoMod.RuntimeDetour'='22.1.29.1';'MonoMod.Utils'='22.1.29.1';'Mono.Cecil'='0.10.4.0'}
    foreach($name in $required.Keys) {
        $file = Join-Path $core ($name + '.dll')
        $attrs = [IO.File]::GetAttributes($file)
        if ($attrs -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) { throw "Unsafe framework file: $name" }
        $links = @(& "$env:SystemRoot\System32\fsutil.exe" hardlink list $file)
        if ($LASTEXITCODE -ne 0 -or $links.Count -ne 1 -or $links[0].Trim() -ine $file.Substring(2)) { throw "Framework file is not standalone: $name" }
        $id = [Reflection.AssemblyName]::GetAssemblyName($file)
        if($id.Name -cne $name -or $id.Version.ToString() -ne $required[$name]) { throw "Wrong framework identity: $id" }
        [IO.File]::Copy($file,(Join-Path $tmp ($name + '.dll')))
    }
    $model = @'
using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
[assembly:AssemblyVersion("1.0.0.0")]
public class PlayerController {}
public sealed class Mark:IEnumerator {
 public int Moves;public bool MoveNext(){Moves++;return false;}public object Current{get{return null;}}public void Reset(){}
}
public class GameUIRoot {
 public static int Vanilla;public static GameUIRoot SeenRoot;public static PlayerController SeenPlayer;public static int SeenCount;
 public static Exception Error;public static readonly Mark VanillaResult=new Mark();
 [MethodImpl(MethodImplOptions.NoInlining)] public IEnumerator HandleMetalGearGunSelect(PlayerController p,int n){
   Vanilla++;SeenRoot=this;SeenPlayer=p;SeenCount=n;if(Error!=null)throw Error;return VanillaResult;
 }
}
namespace RadialGunSelect {
 public class Plugin {}
 public static class HooksManager {
   public static int Wheels;public static readonly Mark WheelResult=new Mark();
   [MethodImpl(MethodImplOptions.NoInlining)] private static IEnumerator HandleMetalGearGunSelect(Func<GameUIRoot,PlayerController,int,IEnumerator> orig,GameUIRoot self,PlayerController p,int n){
     Wheels++;return WheelResult;
   }
   public static MethodInfo Factory{get{return typeof(HooksManager).GetMethod("HandleMetalGearGunSelect",BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Static);}}
 }
}
'@
    $modelSrc = Join-Path $tmp model.cs
    $modelDll = Join-Path $tmp RadialGunSelect.dll
    [IO.File]::WriteAllText($modelSrc,$model)
    & $csc /nologo /langversion:5 /target:library "/out:$modelDll" $modelSrc
    if($LASTEXITCODE -ne 0){throw "Self-authored model C#5 compiler: $LASTEXITCODE"}
    $realHead = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MonoMod.RuntimeDetour;
namespace BepInEx {
 public sealed class PluginInfo {public object Instance;public Metadata Metadata;}
 public sealed class Metadata {public string GUID;public Version Version;}
 namespace Bootstrap {public static class Chainloader{public static readonly Dictionary<string,PluginInfo> PluginInfos=new Dictionary<string,PluginInfo>();}}
}
public class EtgMultiplayerPlugin {
 static EtgMultiplayerPlugin Instance=new EtgMultiplayerPlugin();
 bool sessionStarted;
'@
    $realTail = @'
 static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
 static void VerifyDeps(params Assembly[] frameworks){
   var allowed=new Dictionary<string,Assembly>(StringComparer.Ordinal);
   foreach(var a in frameworks){allowed[a.GetName().Name]=a;Check(String.Equals(System.IO.Path.GetDirectoryName(a.Location),AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase),"framework location "+a.FullName);}
   foreach(var a in frameworks)foreach(var r in a.GetReferencedAssemblies()){
     if(allowed.ContainsKey(r.Name)){Check(r.Version==allowed[r.Name].GetName().Version,"framework dependency "+r.FullName);continue;}
     Check(r.Name=="mscorlib"||r.Name=="netstandard"||r.Name=="System"||r.Name.StartsWith("System.",StringComparison.Ordinal)||r.Name=="Microsoft.CSharp","unexpected dependency "+r.FullName);
   }
 }
 public static int Main(string[] argv){
   VerifyDeps(typeof(Harmony).Assembly,typeof(Hook).Assembly,typeof(MonoMod.Utils.DynamicMethodDefinition).Assembly,typeof(Mono.Cecil.AssemblyDefinition).Assembly);
   var h=new Harmony("fixture.net.etg.weaponwheel.r2");
   BepInEx.Bootstrap.Chainloader.PluginInfos[WeaponWheelGuid]=new BepInEx.PluginInfo{Instance=new RadialGunSelect.Plugin(),Metadata=new BepInEx.Metadata{GUID=WeaponWheelGuid,Version=new Version("1.1.0")}};
   var from=typeof(GameUIRoot).GetMethod("HandleMetalGearGunSelect");var to=RadialGunSelect.HooksManager.Factory;
   bool guardFirst=argv[0]=="guard-first";if(guardFirst)TryInstallWeaponWheelGuard(h);
   using(var hook=new Hook(from,to)){
     if(!guardFirst)TryInstallWeaponWheelGuard(h);
     var info=Harmony.GetPatchInfo(to);Check(info!=null&&info.Owners.Contains(h.Id),"missing real prefix");
     var root=new GameUIRoot();var p=new PlayerController();Instance.sessionStarted=false;
     Check(Object.ReferenceEquals(root.HandleMetalGearGunSelect(p,3),RadialGunSelect.HooksManager.WheelResult)&&RadialGunSelect.HooksManager.Wheels==1&&GameUIRoot.Vanilla==0,"offline must take synthetic wheel detour");
     Instance.sessionStarted=true;
     Check(Object.ReferenceEquals(root.HandleMetalGearGunSelect(p,-7),GameUIRoot.VanillaResult)&&RadialGunSelect.HooksManager.Wheels==1&&GameUIRoot.Vanilla==1,"online must take orig exactly once");
     Check(GameUIRoot.SeenRoot==root&&GameUIRoot.SeenPlayer==p&&GameUIRoot.SeenCount==-7&&GameUIRoot.VanillaResult.Moves==0&&RadialGunSelect.HooksManager.WheelResult.Moves==0,"untouched iterator and arguments");
     var sentinel=new InvalidOperationException("orig error");GameUIRoot.Error=sentinel;
     bool escaped=false;try{root.HandleMetalGearGunSelect(p,1);}catch(Exception ex){escaped=Object.ReferenceEquals(sentinel,ex);}
     Check(escaped&&GameUIRoot.Vanilla==2&&RadialGunSelect.HooksManager.Wheels==1,"orig exception must escape");
   }
   Console.WriteLine("PASS real {0}: {1}; {2}; offline wheel=1, online orig=1, zero moves, orig exception propagated",argv[0],typeof(Harmony).Assembly.GetName(),typeof(Hook).Assembly.GetName());return 0;
 }
}
'@
    $start = $source.IndexOf('        private const string WeaponWheelGuid')
    $realSource = $realHead + [Environment]::NewLine + $source.Substring($start,$to-$start) + [Environment]::NewLine + $realTail
    $realCs=Join-Path $tmp real.cs
    $realExe=Join-Path $tmp real.exe
    [IO.File]::WriteAllText($realCs,$realSource)
    $refs=@($required.Keys | ForEach-Object { '/reference:'+(Join-Path $tmp ($_+'.dll')) })
    & $csc /nologo /langversion:5 /target:exe "/out:$realExe" "/reference:$modelDll" @refs $realCs
    if($LASTEXITCODE -ne 0){throw "Real C#5 guard compiler: $LASTEXITCODE"}
    foreach($order in 'guard-first','detour-first'){
        & $realExe $order
        if($LASTEXITCODE -ne 0){throw "Real framework $order failed: $LASTEXITCODE"}
    }
}
} finally {
    if ([IO.Directory]::Exists($tmp)) { [IO.Directory]::Delete($tmp,$true) }
}
