$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$flow=Get-Content -LiteralPath (Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerSpecialBosses.cs') -Raw
$wall=Get-Content -LiteralPath (Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerBossWall.cs') -Raw
if ($flow -match 'partial class EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class SpecialBossReplicaFlow') { throw 'Policy ownership' }
function Check-Order($method,$sequence) {
    $start=$wall.IndexOf($method,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing method: $method" }
    $end=$wall.IndexOf("`n        }",$start)
    $body=$wall.Substring($start,$end-$start)
    $last=-1
    foreach($item in $sequence) {
        $at=$body.IndexOf($item,$last+1,[StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing/out-of-order in ${method}: $item" }
        $last=$at
    }
}
Check-Order 'private void TickClientEnemyBeamDamage()' @('if (!CanClientBeHitByBeam(player) || IsNetworkGhost(player)','HitboxPixelCollider == null) return;','TryDamageClientFromBeamMesh(')
Check-Order 'private bool TryDamageClientFromBeamMesh(' @('if (!BeamMeshOverlapsWorldBox','return false;','ApplyClientBeamDamage(','return true;')
Check-Order 'private void TickClientBossArenaPlay(' @('ClearClientBossArenaPlay();','return;','!SpecialBossReplicaFlow.IsActiveActor','if (actor.ParentRoom != room && !hasBossFrame) continue;','if (agunim != null && hasBossFrame)','gm.MainCameraController.AddFocusPoint','SpecialBossReplicaFlow.BindRestrictor')
Check-Order 'private void ClearClientBossArenaPlay()' @('SpecialBossReplicaFlow.BindRestrictor','ReleaseClientAgunimCameraFocus();')
Check-Order 'private void TrackClientBossPlayCandidate(' @('actor.GetComponent<DemonWallController>()','SpecialBossReplicaFlow.Track(clientBossPlayCandidates','TrackClientGunjurerSpin(')
$stubs=@'
namespace Dungeonator { }
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static float Distance(Vector2 a,Vector2 b){Vector2 d=a-b;return (float)System.Math.Sqrt(d.x*d.x+d.y*d.y);}
    }
    public static class Mathf {
        public const float Rad2Deg=57.2957795f;
        public static float Atan2(float y,float x){return (float)System.Math.Atan2(y,x);}
        public static float Abs(float v){return System.Math.Abs(v);}
    }
}
public class BodyGO { public bool activeInHierarchy=true; }
public class AIActor {public bool IsBlackPhantom,IsGone; public Health healthHaver=new Health(); public BodyGO gameObject=new BodyGO();}
public enum DamageCategory { Normal, BlackBullet }
public enum CoreDamageTypes {None}
public class PixelCollider {}
public class Health {
    public bool IsAlive=true,IsDead=false,IsVulnerable=true; public int hits; public DamageCategory category;
    public void ApplyDamage(float n,UnityEngine.Vector2 d,string s,CoreDamageTypes t,DamageCategory c,bool a,PixelCollider p,bool b){hits++;category=c;}
}
public class Anim { public bool inv; public bool QueryInvulnerabilityFrame(){return inv;}}
public class PlayerController {public Health healthHaver=new Health(); public Anim spriteAnimator=new Anim(); public bool IsEthereal;}
public class SpeculativeRigidbody {public delegate void MovementRestrictorDelegate(); public MovementRestrictorDelegate MovementRestrictor;}
namespace EtgMultiplayer {
    public static class Verification {
        static int checks, callbacks, other;
        static void Assert(bool value){checks++;if(!value)throw new System.Exception("check "+checks);}
        static void Callback(){callbacks++;}
        static void Other(){other++;}
        static void Beam(PlayerController p, AIActor a){ if(SpecialBossReplicaFlow.CanClientBeHitByBeam(p))SpecialBossReplicaFlow.ApplyClientBeamDamage(p,null,new UnityEngine.Vector2(),"beam",a); }
        public static int Run(){
            UnityEngine.Vector2 p=new UnityEngine.Vector2(2,0),o=new UnityEngine.Vector2();
            Assert(!SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(p,0,o,1,2));
            Assert(SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(p,45,o,1,2));
            Assert(SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(p,-315,o,2.25f,1.75f));
            Assert(!SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(p,180,o,2.26f,3));
            Assert(!SpecialBossReplicaFlow.ShouldMeduziStoneWaveHit(p,180,o,0,1.74f));
            var player=new PlayerController();var boss=new AIActor();boss.IsBlackPhantom=true;
            player.IsEthereal=true;Beam(player,boss);player.IsEthereal=false;player.spriteAnimator.inv=true;Beam(player,boss);
            player.spriteAnimator.inv=false;player.healthHaver.IsVulnerable=false;Beam(player,boss);Assert(player.healthHaver.hits==0);
            player.healthHaver.IsVulnerable=true;Beam(player,boss);Assert(player.healthHaver.hits==1&&player.healthHaver.category==DamageCategory.BlackBullet);
            var map=new System.Collections.Generic.Dictionary<int,AIActor>();var fresh=new AIActor();
            SpecialBossReplicaFlow.Track(map,8,boss,true);SpecialBossReplicaFlow.Track(map,8,fresh,true);
            Assert(map.Count==1&&object.ReferenceEquals(fresh,map[8]));SpecialBossReplicaFlow.Track(map,8,boss,false);Assert(!map.ContainsKey(8));
            var a=new SpeculativeRigidbody();var b=new SpeculativeRigidbody();a.MovementRestrictor=Other;SpeculativeRigidbody current=null;
            SpecialBossReplicaFlow.BindRestrictor(ref current,a,Callback);SpecialBossReplicaFlow.BindRestrictor(ref current,a,Callback);
            a.MovementRestrictor();Assert(other==1&&callbacks==1);
            SpecialBossReplicaFlow.BindRestrictor(ref current,b,Callback);a.MovementRestrictor();b.MovementRestrictor();Assert(other==2&&callbacks==2);
            SpecialBossReplicaFlow.BindRestrictor(ref current,null,Callback);Assert(current==null&&b.MovementRestrictor==null);
            Assert(!SpecialBossReplicaFlow.IsActiveActor(fresh,false));Assert(SpecialBossReplicaFlow.IsActiveActor(fresh,true));
            fresh.IsGone=true;Assert(!SpecialBossReplicaFlow.IsActiveActor(fresh,true));
            Assert(SpecialBossReplicaFlow.IsBossArenaMoveBlocked(0,-1,32,48,true,32,false,0));
            Assert(!SpecialBossReplicaFlow.IsBossArenaMoveBlocked(0,-1,31,47,false,32,false,0));
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ($flow+"`n"+$stubs) -CompilerOptions '/langversion:5'
$count=[EtgMultiplayer.Verification]::Run()
Write-Output "PASS W18-08: $count runtime policy checks; 5 native adapter order checks (C#5 projection)."
