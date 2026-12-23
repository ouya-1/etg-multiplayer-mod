#requires -Version 7
# In-memory C# 5; the scanner, gate, holder and both Native forwarding methods are production code.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$rel) {
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $rel)),$options)
    if (@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count) { throw "C#5 parse: $rel" }
    $tree.GetRoot()
}
function Named($scope,$name) {
    $matches=@($scope.Members|Where-Object {$_.Identifier.ValueText -ceq $name})
    if ($matches.Count -ne 1) { throw "Expected a single $name" }
    $matches[0]
}
$combat='src/Gameplay/Combat/EtgMultiplayerProjectileReflection'
$cap=(Parse ($combat+'Capability.cs')).Members[0]
if ($cap.Name.ToString() -cne 'EtgMultiplayer' -or $cap.Members.Count -ne 1 -or
    $cap.Members[0].Identifier.ValueText -cne 'ProjectileReflectionCapability' -or
    ($cap.Members[0].Modifiers.Text -join ' ') -cne 'internal sealed') { throw 'Capability must be standalone' }
$native=Named (Parse ($combat+'Native.cs')).Members[0] EtgMultiplayerPlugin
$owner=@($native.Members|Where-Object { $_.Declaration -and $_.Declaration.Type -and $_.Declaration.Type.ToString() -ceq 'ProjectileReflectionCapability' })
if ($owner.Count -ne 1 -or ($owner[0].Modifiers.Text -join ' ') -cne 'private readonly') { throw 'Per-instance readonly capability holder' }
$mod=[IO.File]::ReadAllText((Join-Path $root 'src/Runtime/EtgMultiplayerMod.cs'))
if ($mod -cnotmatch 'TickProjectileSync\(dt\);\s*UpdateProjectileReflectionLeasePrefetch\(\);\s*TickProjectileReflectionTransport\(\);') { throw 'Tick order' }
$fixture=Parse 'etg-test-lab/offline/Gameplay/ProjectileReflectionLeaseDiscoveryTests.cs'
$engine=Named $fixture.Members[0] Time
$types=@('CustomSynergyType','PassiveItem','PassiveReflectItem','BlankModificationItem','PlayerItem','ReflectShieldPlayerItem','ActiveShieldItem','KnifeShieldItem','KnifeShieldEffect','ProjectileModule','ProjectileVolleyData','Gun','PlayerInventory','PlayerController','GameManager')
$runner=@'
    class Maps { internal readonly List<int> remoteProjectiles = new List<int>(); }
    readonly Maps projectilesState=new Maps();
    bool IsClient=true, result;
    int calls;
    void SetReflectionLeasePrefetch(bool v){calls++;result=v;}
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    void Tick(){UpdateProjectileReflectionLeasePrefetch();}
    void Expect(bool value,string label){int n=calls;UnityEngine.Time.frameCount++;Tick();Check(calls==n+1 && result==value,label);}
    public static string Go(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var p=new PlayerController();var q=new PlayerController();
        a.Tick();Check(a.calls==0,"empty world");a.projectilesState.remoteProjectiles.Add(1);
        a.IsClient=false;a.Tick();Check(a.calls==0,"host");a.IsClient=true;a.Tick();Check(a.calls==1&&!a.result,"same-frame admission/null manager");
        GameManager.Instance=new GameManager();a.Expect(false,"no primary");GameManager.Instance.PrimaryPlayer=p;
        var gm=GameManager.Instance;gm.partner=q;q.synergies.Add(CustomSynergyType.ELDER_BLANK_BULLETS);
        a.Expect(false,"solo ignores partner");gm.CurrentGameType=GameManager.GameType.COOP_2_PLAYER;a.Expect(true,"coop partner");
        int n=a.calls;q.synergies.Clear();a.Tick();Check(a.calls==n&&a.result,"frame latch");a.Expect(false,"rescan next frame");
        var it=new PassiveReflectItem{PickedUp=true,Owner=q};p.passiveItems.Add(null);p.passiveItems.Add(it);
        a.Expect(false,"foreign passive");it.Owner=p;it.PickedUp=false;a.Expect(false,"not picked");it.PickedUp=true;a.Expect(true,"passive");
        p.passiveItems.Clear();var blank=new BlankModificationItem{Owner=p,PickedUp=true};p.passiveItems.Add(blank);
        a.Expect(false,"plain blank");blank.BlankReflectsEnemyBullets=true;a.Expect(true,"reflecting blank");p.passiveItems.Clear();
        var shield=new ReflectShieldPlayerItem{LastOwner=q};p.activeItems.Add(null);p.activeItems.Add(shield);
        a.Expect(false,"foreign shield");shield.LastOwner=p;a.Expect(true,"shield");p.activeItems.Clear();
        p.activeItems.Add(new ActiveShieldItem{LastOwner=p});a.Expect(false,"no mirror");p.synergies.Add(CustomSynergyType.MIRROR_SHIELD);a.Expect(true,"mirror");
        p.activeItems.Clear();p.activeItems.Add(new KnifeShieldItem{LastOwner=p});a.Expect(false,"no lightknives");p.synergies.Add(CustomSynergyType.LIGHTKNIVES);a.Expect(true,"lightknives");p.activeItems.Clear();
        var g=new Gun{IsHeroSword=true};p.CurrentSecondaryGun=g;a.Expect(false,"sword alone");g.HeroSwordDoesntBlank=true;a.Expect(true,"secondary sword");
        p.CurrentSecondaryGun=null;p.inventory=new PlayerInventory();p.inventory.AllGuns.Add(g);a.Expect(true,"holstered");
        g.IsHeroSword=false;g.blankDuringReload=true;a.Expect(false,"reload needs reflect flag");g.reflectDuringReload=true;a.Expect(true,"reflect reload");g.blankDuringReload=false;
        var m=new ProjectileModule{chargeProjectiles=new List<ProjectileModule.ChargeProjectile>{null,new ProjectileModule.ChargeProjectile{ReflectsIncomingBullets=true}}};
        var v=new ProjectileVolleyData{projectiles=new List<ProjectileModule>{null,m}};p.inventory.AllGuns.Clear();p.CurrentGun=g;
        g.singleModule=m;a.Expect(true,"single module");g.singleModule=null;g.DefaultModule=m;a.Expect(true,"default module");
        g.Volley=new ProjectileVolleyData();a.Expect(false,"non-null volley excludes default");g.Volley=v;a.Expect(true,"volley");
        g.Volley=new ProjectileVolleyData();g.RawSourceVolley=v;a.Expect(true,"raw volley");g.RawSourceVolley=g.Volley;a.Expect(false,"aliased empty volley");
        g.OptionalReloadVolley=v;a.Expect(true,"reload volley");p.CurrentGun=null;p.effect=new KnifeShieldEffect();a.Expect(true,"live effect");p.effect=null;a.Expect(false,"removed effect");
        a.NoteRuntimeObservedReflector();n=a.calls;a.Tick();Check(a.calls==n&&!a.result,"observed midframe waits");a.Expect(true,"sticky next frame");
        GameManager.Instance=null;a.Expect(true,"sticky without manager");b.projectilesState.remoteProjectiles.Add(1);b.Tick();Check(b.calls==1&&!b.result,"instance isolation");
        for(int i=0;i<8192;i++){UnityEngine.Time.frameCount++;a.Tick();}
        long bytes=GC.GetAllocatedBytesForCurrentThread();n=a.calls;
        for(int i=0;i<100000;i++){UnityEngine.Time.frameCount++;a.Tick();a.Tick();}
        bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;Check(bytes==0 && a.calls==n+100000,"hot frame gate");
        return "PASS W6-10 C#5 checks="+checks+"; distinct frames=100000 repeated ticks=100000 allocation="+bytes+"B; Unity stubs.";
    }
'@
$parts=@('using System; using System.Collections.Generic;','namespace UnityEngine {',$engine.ToString(),'}',$cap.ToString(),'namespace EtgMultiplayer {')
foreach($name in $types){$parts+=(Named $fixture.Members[1] $name).ToString()}
$parts+=@('public class EtgMultiplayerPlugin {',$owner[0].ToString(),(Named $native NoteRuntimeObservedReflector).ToString(),(Named $native UpdateProjectileReflectionLeasePrefetch).ToString(),$runner,'} }')
Add-Type -TypeDefinition ($parts -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Go()
