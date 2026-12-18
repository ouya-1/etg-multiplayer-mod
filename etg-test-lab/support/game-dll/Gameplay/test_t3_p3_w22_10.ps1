#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$flowPath=Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerProjectileReplicaLifecycle.cs'
$hostPath=Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs'
$flow=[IO.File]::ReadAllText($flowPath)
$hostText=[IO.File]::ReadAllText($hostPath)
if($flow -match '\bpartial class EtgMultiplayerPlugin\b' -or $flow -notmatch '\binternal sealed class ProjectileReplicaLifecycle\b'){throw 'Invalid projectile lifecycle owner'}
if($hostText -notmatch 'partial class EtgMultiplayerPlugin : IBeholsterProjectilePort' -or $hostText -notmatch 'return owner\.CreateRemoteProjectileCore\(state, staged\)'){throw 'The original native interface and Harmony target must stay on the host'}
function Ordered([string]$method,[string[]]$parts) {
    $hdr=[regex]::Match($flow,'(?m)^        internal (?:static )?[^(\r\n]+ '+[regex]::Escape($method)+'\(')
    if(!$hdr.Success){throw "Missing $method"}
    $end=$flow.IndexOf(([string][char]10+'        }'),$hdr.Index,[StringComparison]::Ordinal)
    $cursor=$hdr.Index
    foreach($part in $parts) {
        $cursor=$flow.IndexOf($part,$cursor,[StringComparison]::Ordinal)
        if($cursor -lt 0 -or $cursor -gt $end){throw "$method missing or misordered: $part"}
        $cursor+=$part.Length
    }
}
Ordered 'ReplicaBorrowCurrent' @('replicaGeneration != generation','ReferenceEquals(current, state)','if (paired && projectile != null','states.Remove(id)','if (paired) ids.Remove(projectile)','state.projectile = null')
Ordered 'CreateRemoteProjectileCore' @('removedProjectileIds.Contains(state.id)','RecordCreateTombstoneSkip','TryConsumeCreate','GameObject go')
Ordered 'DestroyRemoteProjectile' @('bool known','removedProjectileIds.Add(id)','ReplayPreparedRemoteProjectileTerminal','AbandonPreparedProjectile','if (!known || !port.State.remoteProjectiles.TryGetValue','StopRemoteProjectilePresentation','RestoreReusedComponentState','TryReturnProjectileToPool','remoteProjectiles.Remove(id)','ReturnClientNetworkProjectile(port, state)')
Ordered 'ReturnClientNetworkProjectile' @('remoteProjectiles.ContainsKey(id)','pendingProjectiles.ContainsKey(id)','preparedProjectiles.ContainsKey(id)','hostProjectiles.ContainsKey(id)','state.ResetForPool','clientProjectileStatePool.Push(state)')
Ordered 'AcceptLoopSnapshot' @('MatchesCorpseSprite','loopAnimElapsed = 0f','clientLoopClip = null','state.spriteId = spriteId')

$ErrorActionPreference='Stop'
$rows=[IO.File]::ReadAllLines((Join-Path $root 'build/product-compile.rsp'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$par=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$ts=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$rs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($row in $rows){
 $v=$row.Trim('"')
 if($v.EndsWith('.cs') -and [IO.File]::Exists($v)){
  $ts.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($v),$par,$v))
 } elseif($v.StartsWith('-r:')){
  $rs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($v.Substring(3)))
 }
}
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PitSweepVerification',$ts,$rs,$opt)
$errs=@(foreach($t in $ts){if($t.FilePath -match 'EtgMultiplayer(ProjectileReplicaLifecycle|BeholsterCharge)\.cs$'){ $c.GetSemanticModel($t).GetDiagnostics() | Where-Object Severity -eq Error }})
if($errs.Count){$errs | ForEach-Object { $_.ToString() };exit 1}
'PASS: modified files compile semantically against the C#5 product sources and references'

'PASS W22-10: borrow integrity, retirement and deferred creation ordering.'

function Product-Method([string]$name) {
    $m=[regex]::Match($flow,'(?m)^        internal (?:static )?[^(\r\n]+ '+[regex]::Escape($name)+'\(')
    if(!$m.Success){throw "Missing product method $name"}
    $end=$flow.IndexOf(([string][char]10+'        }'),$m.Index,[StringComparison]::Ordinal)
    return $flow.Substring($m.Index,$end+10-$m.Index)
}
$borrow=(Product-Method 'ReplicaBorrowCurrent').Replace('internal bool','internal static bool')
$return=(Product-Method 'ReturnClientNetworkProjectile').Replace('internal void','internal static void')
$mark=(Product-Method 'RememberLateCreateProjectile').Replace('internal void','internal static void')
$prune=(Product-Method 'PruneLateCreateProjectiles').Replace('internal void','internal static void')
$anchor=Product-Method 'AcceptLoopSnapshot'
$cases=@"
using System;
using System.Collections.Generic;
public static class W2210ProjectileCases {
    internal sealed class Collection { public object[] spriteDefinitions = new object[30]; }
    internal sealed class Sprite { public Collection Collection = new Collection(); public ushort spriteId; }
    internal sealed class Projectile { public Sprite sprite = new Sprite(); }
    internal sealed class NetworkProjectile {
        public float loopAnimElapsed;
        public object clientLoopClip;
        public ushort spriteId;
        public int kind, resetCount;
        public uint id, replicaGeneration;
        public Projectile projectile;
        public void ResetForPool(){ ++resetCount; }
    }
    internal sealed class Store {
        public readonly Dictionary<uint,NetworkProjectile> preparedProjectiles=new Dictionary<uint,NetworkProjectile>(),
            remoteProjectiles=new Dictionary<uint,NetworkProjectile>(),
            pendingProjectiles=new Dictionary<uint,NetworkProjectile>(),hostProjectiles=new Dictionary<uint,NetworkProjectile>();
        public readonly Dictionary<Projectile,uint> preparedProjectileIds=new Dictionary<Projectile,uint>(),
            remoteProjectileIds=new Dictionary<Projectile,uint>();
        public readonly HashSet<Projectile> watchedProjectiles=new HashSet<Projectile>();
        public readonly Dictionary<Projectile,int> replicaRangeOverrides=new Dictionary<Projectile,int>();
        public readonly Stack<NetworkProjectile> clientProjectileStatePool=new Stack<NetworkProjectile>();
        public readonly Dictionary<uint,float> lateCreateProjectileIds=new Dictionary<uint,float>();
        public readonly Queue<uint> lateCreateProjectileOrder=new Queue<uint>();
        public void RecordUnknownRemoval() {}
        public void RecordLateCreateExpiry() {}
    }
    internal sealed class Port {
        public readonly Store State=new Store();
        public bool IsClient=true;
        public const int CorpseProjectileKind=5, MaxPooledNetworkProjectiles=512, LateCreateProjectileCapacity=256;
        public const float LateCreateProjectileSeconds=2f;
        public static uint TrapBulletHash(NetworkProjectile s){ return 77u; }
        public static bool MatchesCorpseSprite(Collection c,uint h,ushort i){ return c!=null && h==77u && i==9; }
    }
    internal static class Time { public static float unscaledTime; }
    $borrow
    $return
    $mark
    $prune
    $anchor
    private static void Check(bool ok,string scenario){ if(!ok)throw new Exception(scenario); }
    public static void Run(){
        var p=new Port();
        var shot=new Projectile();
        var record=new NetworkProjectile { id=3,replicaGeneration=1,projectile=shot };
        p.State.remoteProjectiles.Add(3,record);p.State.remoteProjectileIds.Add(shot,3);
        p.State.watchedProjectiles.Add(shot);p.State.replicaRangeOverrides.Add(shot,1);
        Check(ReplicaBorrowCurrent(p,record,3,1,shot,false),"initial borrow valid");
        ReturnClientNetworkProjectile(p,record);
        Check(record.resetCount==0 && p.State.clientProjectileStatePool.Count==0,"live record must not return");
        p.State.remoteProjectiles.Clear();p.State.remoteProjectileIds.Clear();
        var newer=new NetworkProjectile { id=3,replicaGeneration=2,projectile=shot };
        p.State.remoteProjectiles.Add(3,newer);p.State.remoteProjectileIds.Add(shot,3);
        Check(!ReplicaBorrowCurrent(p,record,3,1,shot,false)
            && ReferenceEquals(p.State.remoteProjectiles[3],newer)
            && ReferenceEquals(newer.projectile,shot),"stale borrow after floor change leaves newer borrow alone");
        Check(!ReplicaBorrowCurrent(p,newer,3,1,shot,false),"reborrowed generation rejects stale continuation");
        // The remove path drops the mapping before the one real return. Duplicate remove has no record to return.
        p.State.remoteProjectiles.Remove(3);
        ReturnClientNetworkProjectile(p,newer);
        NetworkProjectile duplicate;
        p.State.remoteProjectiles.TryGetValue(3,out duplicate);
        ReturnClientNetworkProjectile(p,duplicate);
        Check(newer.resetCount==1 && p.State.clientProjectileStatePool.Count==1,"duplicate release cannot return a second record");
        Time.unscaledTime=0; RememberLateCreateProjectile(p,5);
        Time.unscaledTime=1; RememberLateCreateProjectile(p,5);
        Check(p.State.lateCreateProjectileIds[5]==3f && p.State.lateCreateProjectileOrder.Count==1,"remove-before-create gets one refreshed marker");
        Time.unscaledTime=2.5f; PruneLateCreateProjectiles(p);
        Check(p.State.lateCreateProjectileIds.ContainsKey(5),"just-refreshed marker still suppresses create");
        Time.unscaledTime=3f; PruneLateCreateProjectiles(p);
        Check(!p.State.lateCreateProjectileIds.ContainsKey(5),"deadline prunes the marker");
        record.kind=Port.CorpseProjectileKind;record.spriteId=4;shot.sprite.spriteId=4;record.loopAnimElapsed=0.5f;
        var clip=new object();record.clientLoopClip=clip;
        AcceptLoopSnapshot(record,8);
        Check(record.spriteId==4 && shot.sprite.spriteId==4 && record.loopAnimElapsed==0.5f
            && ReferenceEquals(record.clientLoopClip,clip),"mismatched sprite preserves anchor and native frame");
        AcceptLoopSnapshot(record,9);
        Check(record.spriteId==9 && shot.sprite.spriteId==9 && record.loopAnimElapsed==0f
            && record.clientLoopClip==null,"matched sprite advances anchor and native frame together");
    }
}
"@
Add-Type -TypeDefinition $cases -CompilerOptions '/langversion:5','/warn:0'
[W2210ProjectileCases]::Run()
'PASS W22-10 executable cases: stale floor borrow, duplicate return and unknown remove, late-create expiry, and sprite match/reject.'
