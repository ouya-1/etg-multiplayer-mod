#requires -Version 7.0
# In-memory C#5 probe; the native methods and Harmony patch bodies below come from production source.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Method([string]$source, [string]$name) {
    $m = [regex]::Matches($source, "(?ms)^        (?:private|public) static (?:bool|void) $name\([^\{]*\)\s*\{.*?^        \}")
    if ($m.Count -ne 1) { throw "Expected exactly one method: $name" }
    $m[0].Value
}
$hooks = Source 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerItemTimeSlowHooks.cs'
$mine = Source 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerItemSustainedTxns.cs'
$goop = Source 'src/Gameplay/ItemsAndOther/Goop/EtgMultiplayerTrailsGoopCollisionFx.cs'
$rule = Method (Source 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs') ShouldSuppressUnsyncedItemTimeSlow
$registrar = (Source 'src/World/EtgMultiplayerMasteryTrapAndReplayHooks.cs') -replace '\s+', ''
$install = (Source 'src/Runtime/EtgMultiplayerMasteryHiddenFloor.cs') -replace '\s+', ''
if (!$install.Contains('Typehooks=typeof(EtgMultiplayerPlugin);') -or !$install.Contains('InstallMasteryTrapAndReplayHooks(harmony,hooks,')) { throw 'Registrar owner or install edge changed.' }
$sites = @(
  'MethodInfosunglassesUpdate=AccessTools.Method(typeof(SunglassesItem),"Update",Type.EmptyTypes);if(sunglassesUpdate!=null){harmony.Patch(sunglassesUpdate,postfix:newHarmonyMethod(hooks,"SunglassesClearOnlineTimeSlowPostfix"));}',
  'MethodInfotableTimeSlow=AccessTools.Method(typeof(TableFlipItem),"HandleTimeSlowDuration",Type.EmptyTypes);if(tableTimeSlow!=null){harmony.Patch(tableTimeSlow,prefix:newHarmonyMethod(hooks,"TableFlipSuppressOnlineTimeSlowPrefix"));}'
)
if (!$registrar.Contains(($sites -join ''))) { throw 'Patch roles, targets, guards or relative installation order changed.' }
foreach ($s in $sites) { if ([regex]::Matches($registrar, [regex]::Escape($s)).Count -ne 1) { throw 'Duplicate registration.' } }
if ($hooks -notmatch '(?ms)^    internal static class OnlineItemTimeSlow\b' -or $hooks -match 'private static System.Collections.IEnumerator EmptyItemRoutine') { throw 'Expected an independent empty iterator, not a Plugin alias.' }
$callers = (Method $mine ClientMineOrDecoyAuthorityPrefix) + [Environment]::NewLine + (Method $mine ClientMineOrDecoyStartPrefix) + [Environment]::NewLine + (Method $goop ClientSpawnOnReloadPrefix)
if ([regex]::Matches($callers, 'OnlineItemTimeSlow\.EmptyItemRoutine\(\)').Count -ne 2) { throw 'Both native replacement routines must use the same empty-iterator factory.' }
$fixture = @'
namespace Dungeonator { }
namespace UnityEngine {
    public sealed class GameObject {
        public object Component;
        public T GetComponent<T>() where T:class { return Component as T; }
    }
}
public sealed class SunglassesItem { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public static class BraveTime {
    public static int Clears; public static UnityEngine.GameObject Last;
    public static void ClearMultiplier(UnityEngine.GameObject o) { Clears++; Last = o; }
}
public sealed class Gun { public int PickupObjectId; }
public sealed class Projectile { }
public sealed class GoopDoer { }
public sealed class DeadlyDeadlyGoopManager { }
public sealed class GoopPlaceable { }
public sealed class TemporaryRadialIgniter { }
public sealed class SpawnObjectOnReloadPressed {
    public UnityEngine.GameObject Holder = new UnityEngine.GameObject();
    public UnityEngine.GameObject SpawnObject;
    public T GetComponent<T>() where T:class { return Holder.GetComponent<T>(); }
}
namespace EtgMultiplayer {
    public static class MasteryHiddenFloorRules { __RULE__ }
    public partial class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance;
        bool active, IsClient; int reads;
        bool sessionStarted { get { reads++; return active; } }
        static bool ClientItemAuthorityPrefix() { return Instance == null || !Instance.IsClient || !Instance.sessionStarted; }
        __CALLERS__
        static int checks;
        static void Check(bool v, string label) { if (!v) throw new System.Exception(label); checks++; }
        static bool Empty(System.Collections.IEnumerator r) { return r != null && !r.MoveNext() && !r.MoveNext(); }
        public static int Run() {
            checks = 0; Instance = null; BraveTime.Clears = 0; BraveTime.Last = null;
            SunglassesItem item = new SunglassesItem();
            System.Collections.IEnumerator saved = new int[]{42}.GetEnumerator(), r = saved;
            SunglassesClearOnlineTimeSlowPostfix(item);
            Check(BraveTime.Clears == 0 && TableFlipSuppressOnlineTimeSlowPrefix(ref r) && r == saved, "absent plugin");
            EtgMultiplayerPlugin a = Instance = new EtgMultiplayerPlugin();
            SunglassesClearOnlineTimeSlowPostfix(null);
            Check(a.reads == 0 && BraveTime.Clears == 0, "missing item short circuit");
            SunglassesClearOnlineTimeSlowPostfix(item);
            Check(BraveTime.Clears == 0 && a.reads == 1, "offline multiplier");
            Check(TableFlipSuppressOnlineTimeSlowPrefix(ref r) && r == saved && a.reads == 2, "offline native result");
            a.active = true;
            SunglassesClearOnlineTimeSlowPostfix(item);
            Check(BraveTime.Clears == 1 && BraveTime.Last == item.gameObject, "online multiplier");
            Check(!TableFlipSuppressOnlineTimeSlowPrefix(ref r) && r != saved && Empty(r), "online empty");
            System.Collections.IEnumerator first = r;
            Check(!TableFlipSuppressOnlineTimeSlowPrefix(ref r) && r != first && Empty(r), "fresh iterator");
            r = saved; Check(ClientMineOrDecoyStartPrefix(ref r) && r == saved, "host mine");
            a.IsClient = true;
            Check(!ClientMineOrDecoyStartPrefix(ref r) && r != first && Empty(r), "client mine");
            var obj = new SpawnObjectOnReloadPressed(); r = saved;
            Check(ClientSpawnOnReloadPrefix(obj, ref r) && r == saved, "unmanaged reload");
            obj.SpawnObject = new UnityEngine.GameObject(); obj.SpawnObject.Component = new Projectile();
            Check(ClientSpawnOnReloadPrefix(obj, ref r) && r == saved, "projectile reload");
            obj.SpawnObject.Component = new GoopDoer(); obj.Holder.Component = new Gun { PickupObjectId = 196 };
            Check(ClientSpawnOnReloadPrefix(obj, ref r) && r == saved, "native delayed reload");
            obj.Holder.Component = null;
            Check(!ClientSpawnOnReloadPrefix(obj, ref r) && Empty(r), "managed reload");
            Instance = new EtgMultiplayerPlugin(); r = saved;
            Check(TableFlipSuppressOnlineTimeSlowPrefix(ref r) && r == saved, "independent session");
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__RULE__', $rule).Replace('__CALLERS__', $callers)
$variants = @(
  @{Name='Original'},
  @{Name='Yield'; Old='yield break;'; New='yield return null;'; Why='online empty'},
  @{Name='Clear'; Old='if (MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive))'; New='if (!MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive))'; Why='offline multiplier'},
  @{Name='Ref'; Old='result = EmptyItemRoutine();'; New='EmptyItemRoutine();'; Why='online empty'},
  @{Name='Gate'; Old='if (!MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive)) return true;'; New='if (MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive)) return true;'; Why='offline native result'}
)
$units = foreach ($v in $variants) {
    $s = $hooks
    if ($v.Old) {
        if ([regex]::Matches($s,[regex]::Escape($v.Old)).Count -ne 1) { throw "Ambiguous or stale negative: $($v.Name)" }
        $s = $s.Replace($v.Old,$v.New)
    }
    "namespace W605$($v.Name) {" + [Environment]::NewLine + $s + $fixture + [Environment]::NewLine + '}'
}
$types = Add-Type -TypeDefinition ($units -join [Environment]::NewLine) -CompilerOptions '/langversion:5' -PassThru
foreach ($v in $variants) {
    $type = $types | Where-Object FullName -ceq "W605$($v.Name).EtgMultiplayer.EtgMultiplayerPlugin"
    if (!$type) { throw "Missing physical Plugin owner for $($v.Name)" }
    $flags = [Reflection.BindingFlags]'NonPublic,Static,DeclaredOnly'
    $post = $type.GetMethod('SunglassesClearOnlineTimeSlowPostfix',$flags)
    $pre = $type.GetMethod('TableFlipSuppressOnlineTimeSlowPrefix',$flags)
    if (!$post.IsPrivate -or $post.ReturnType -ne [void] -or $post.GetParameters().Count -ne 1 -or $post.GetParameters()[0].Name -cne '__instance' -or $post.GetParameters()[0].ParameterType.FullName -cne "W605$($v.Name).SunglassesItem" -or !$pre.IsPrivate -or $pre.ReturnType -ne [bool] -or $pre.GetParameters().Count -ne 1 -or $pre.GetParameters()[0].Name -cne '__result' -or $pre.GetParameters()[0].ParameterType -ne [System.Collections.IEnumerator].MakeByRefType() -or $pre.GetParameters()[0].IsOut) { throw 'Physical hook ABI changed.' }
    $why = $null
    try { $count = $type.GetMethod('Run').Invoke($null,@()) } catch { $why = $_.Exception.GetBaseException().Message }
    if ($why -cne $v.Why) { throw "Unexpected $($v.Name) outcome: $why" }
    if ($v.Name -eq 'Original') { $passed = $count }
}
Write-Output "W6-05 PASS: C#5; 2 physical hooks and ordered registrations; 3 empty-iterator consumers; $passed behavior checks; 4 negative controls."
