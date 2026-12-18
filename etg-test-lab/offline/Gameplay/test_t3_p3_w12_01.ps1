#requires -Version 7.0
# Offline C# 5 fixture. Only the game/physics objects are substitutes.
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = '6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$traversal = 'src/Gameplay/ItemsAndOther/Traversal'
$hostFile = 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostCorpses.cs'
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$lf = [string][char]10

# Ordered by callback direction: 9 moved obstacles, then 3 moved players.
$hooks = [ordered]@{
    OnTeleportedObstacleReinitialized = 'src/World/EtgMultiplayerKickable.cs'
    OnDrillObstacleReinitialized = "$traversal/EtgMultiplayerDrillRooms.cs"
    OnChallengeObstacleReinitialized = 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengePlaceables.cs'
    OnNpcBlocknerObstacleReinitialized = 'src/World/EtgMultiplayerNpcBlockner.cs'
    OnForgeHammerObstacleReinitialized = 'src/World/EtgMultiplayerForgeHammer.cs'
    OnChallengeZoneBoxReinitialized = 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengeConsumers.cs'
    OnGunSoulWorldObstacleReinitialized = 'src/Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs'
    OnPastSceneObstacleReinitialized = 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerPastScene.cs'
    OnNpcShopKeeperReenabled = 'src/World/EtgMultiplayerNpcShopRecovery.cs'
    OnHeroSacrificePlayerRestored = 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHeroSacrifice.cs'
    OnCoopPastDuelPlayerRestored = 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopPastDuel.cs'
    OnTeleportedPlayerReinitialized = 'src/Session/EtgMultiplayerLifecycle.cs'
}
function Unit($path, $revision) {
    if ($revision) {
        $lines = & git -C $root cat-file blob ('{0}:{1}' -f $revision,$path)
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline input: $path" }
        $source = $lines -join $lf
    } else { $source = [IO.File]::ReadAllText((Join-Path $root $path)) }
    $tree = [CSharpSyntaxTree]::ParseText($source,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
    $tree.GetRoot()
}
function Member($owner,$name) {
    $matches = @($owner.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($matches.Count -ne 1) { throw "Expected exactly one $name in $($owner.Identifier.ValueText)" }
    $matches[0]
}
function Plugin($unit) { Member $unit.Members[0] 'EtgMultiplayerPlugin' }

$fixture = @'
internal enum CollisionLayer { Other = 0, LowObstacle = 5, HighObstacle = 6, PlayerBlocker = 10 }
internal static class CollisionMask {
    internal static int LayerToMask(params CollisionLayer[] layers) {
        int mask = 0; foreach (CollisionLayer layer in layers) mask |= 1 << (int)layer; return mask;
    }
}
internal sealed class PixelCollider {
    internal bool Enabled = true, IsTrigger, Compatible = true;
    internal int X, Y; internal CollisionLayer CollisionLayer;
    internal static int OverlapCalls;
    internal bool CanCollideWith(PixelCollider other, bool flag) { return flag && Compatible && other.Compatible; }
    internal bool Overlaps(PixelCollider other) {
        OverlapCalls++;
        return X < other.X+2 && other.X < X+2 && Y < other.Y+2 && other.Y < Y+2;
    }
}
internal sealed class SpeculativeRigidbody {
    internal string Name; internal bool enabled = true;
    internal object aiActor, projectile, gameActor;
    internal List<PixelCollider> PixelColliders = new List<PixelCollider>();
    internal static List<string> Log = new List<string>();
    internal void RegisterGhostCollisionException(SpeculativeRigidbody other) { Log.Add(Name+">"+other.Name); }
}
public class PlayerController { internal SpeculativeRigidbody specRigidbody; }
internal class GameManager {
    internal static bool HasInstance; internal static GameManager Instance; internal PlayerController[] AllPlayers;
}
internal class PhysicsEngine {
    internal static bool HasInstance; internal static PhysicsEngine Instance;
    internal List<SpeculativeRigidbody> Hits; internal SpeculativeRigidbody QueryBody;
    internal int Queries, Mask; internal bool Flag;
    internal List<SpeculativeRigidbody> GetOverlappingRigidbodies(SpeculativeRigidbody body,int mask,bool flag) {
        Queries++; QueryBody=body; Mask=mask; Flag=flag; return Hits;
    }
}
'@
$driver = @'
static EtgMultiplayerPlugin Instance;
bool sessionStarted;
static List<string> observed;
static SpeculativeRigidbody Body(string name, CollisionLayer layer) {
    var b = new SpeculativeRigidbody { Name = name };
    b.PixelColliders.Add(new PixelCollider { CollisionLayer = layer }); return b;
}
static PlayerController Player(SpeculativeRigidbody body) { return new PlayerController { specRigidbody=body }; }
static void Check(string label, string want, string got) {
    if (want != got) throw new InvalidOperationException("W12 ["+label+"] expected '"+want+"' got '"+got+"'");
    observed.Add(label+"="+got);
}
static void Log(string label, string want) {
    Check(label, want, string.Join(",",SpeculativeRigidbody.Log.ToArray())); SpeculativeRigidbody.Log.Clear();
}
public static string[] W12Run() {
    observed = new List<string>(); SpeculativeRigidbody.Log.Clear();
    GameManager.HasInstance = PhysicsEngine.HasInstance = true;
    var gm = GameManager.Instance = new GameManager();
    var engine = PhysicsEngine.Instance = new PhysicsEngine();
    var o = Body("O",CollisionLayer.LowObstacle); var p = Body("P",CollisionLayer.Other);
    var owner = Player(p); gm.AllPlayers = new[]{owner}; engine.Hits = new List<SpeculativeRigidbody>{o};
    for (int i=0; i<12; i++) {
        Call(i, i<9 ? o : p);
        Log("callback "+i, i<9 ? "O>P,P>O" : "P>O,O>P");
    }
    Check("player query", "3/True/1120/False", engine.Queries+"/"+(engine.QueryBody==p)+"/"+engine.Mask+"/"+engine.Flag);

    Instance = new EtgMultiplayerPlugin(); Instance.sessionStarted = true;
    PlayerWarpToPointGhostPostfix(owner); Log("warp postfix","P>O,O>P");
    PlayerReinitializeGhostPostfix(owner); Log("reinitialize postfix","P>O,O>P");
    PlayerWarpToPointGhostPostfix(null); PlayerReinitializeGhostPostfix(null);
    Instance.sessionStarted = false; PlayerWarpToPointGhostPostfix(owner); PlayerReinitializeGhostPostfix(owner);
    Instance = null; PlayerWarpToPointGhostPostfix(owner); PlayerReinitializeGhostPostfix(owner);
    for (int i=0;i<12;i++) { Call(i,null); Call(i,new object()); }
    Log("null, wrong object, no plugin or no session", "");
    Check("gated calls skip broad phase","5",engine.Queries.ToString());

    var a = o.PixelColliders[0]; var b = p.PixelColliders[0];
    for (int axis=0;axis<2;axis++) {
        a.X=axis==0 ? 3 : 0; a.Y=axis==1 ? 3 : 0;
        Call(0,o); Call(11,p); Log("separated "+axis,"");
    }
    a.X=a.Y=0;
    for (int i=0;i<5;i++) {
        a.Enabled=i!=0; a.IsTrigger=i==1; b.Enabled=i!=2; b.IsTrigger=i==3; a.Compatible=i!=4;
        PixelCollider.OverlapCalls=0; Call(0,o); Call(11,p); Log("not a solid pair "+i,"");
        Check("no overlap query "+i,"0",PixelCollider.OverlapCalls.ToString());
    }
    a.Enabled=b.Enabled=a.Compatible=true; a.IsTrigger=b.IsTrigger=false;
    a.CollisionLayer=CollisionLayer.Other;
    Call(0,o); Log("obstacle path does not require blocking layer","O>P,P>O");
    Call(11,p); Log("player path requires blocking layer","");
    foreach (var layer in new[]{CollisionLayer.LowObstacle,CollisionLayer.HighObstacle,CollisionLayer.PlayerBlocker}) {
        a.CollisionLayer=layer; Call(11,p); Log("blocking "+layer,"P>O,O>P");
    }

    var disabled=Body("disabled",CollisionLayer.LowObstacle); disabled.enabled=false;
    var empty=Body("empty",CollisionLayer.LowObstacle); empty.PixelColliders=null;
    var q=Body("Q",CollisionLayer.Other);
    gm.AllPlayers=new[]{null,Player(null),Player(o),Player(disabled),Player(empty),owner,Player(q)};
    o.PixelColliders.Insert(0,null); o.PixelColliders.Insert(1,new PixelCollider { IsTrigger=true });
    p.PixelColliders.Insert(0,null);
    Call(0,o); Log("all overlapping players in order","O>P,P>O,O>Q,Q>O");
    Call(0,disabled); Call(0,empty); Call(11,disabled); Call(11,empty); Log("invalid moved bodies","");

    var enemy=Body("enemy",CollisionLayer.LowObstacle); enemy.aiActor=new object();
    var shot=Body("projectile",CollisionLayer.LowObstacle); shot.projectile=new object();
    var otherPlayer=Body("player",CollisionLayer.LowObstacle); otherPlayer.gameActor=owner;
    var wall=Body("wall",CollisionLayer.HighObstacle);
    engine.Hits=new List<SpeculativeRigidbody>{null,p,disabled,empty,enemy,shot,otherPlayer,o,wall};
    Call(11,p); Log("only real obstacles in order","P>O,O>P,P>wall,wall>P");

    GameManager.HasInstance=PhysicsEngine.HasInstance=false;
    int before=engine.Queries; Call(0,o); Call(11,p);
    Log("missing managers",""); Check("no physics singleton query",before.ToString(),engine.Queries.ToString());
    GameManager.HasInstance=PhysicsEngine.HasInstance=true;
    GameManager.Instance=null; PhysicsEngine.Instance=null; Call(0,o); Call(11,p); Log("null managers","");
    GameManager.Instance=gm; PhysicsEngine.Instance=engine; gm.AllPlayers=null; engine.Hits=null;
    Call(0,o); Call(11,p); Log("null broad phase and roster","");
    return observed.ToArray();
}
'@

function Projection($revision) {
    $ns = (Unit "$traversal/EtgMultiplayerTeleportOverlapGhost.cs" $revision).Members[0]
    $core = $ns.Members[0]
    # The callback adapters and all former GhostCorpses fields now live on GhostForm.
    $hostType = Plugin (Unit 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostForm.cs' $revision)
    $patches = Plugin (Unit "$traversal/EtgMultiplayerTeleportOverlapPatches.cs" $revision)
    $rules = Member (Unit "$traversal/EtgMultiplayerTeleportOverlapRules.cs" $revision).Members[0] 'TeleportOverlapRules'
    $old = [bool]$revision
    if (!$old -and ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
        $core.Identifier.ValueText -cne 'TeleportOverlapGhost' -or $core.Modifiers.ToString() -cne 'internal static')) {
        throw 'Expected a standalone internal static TeleportOverlapGhost, not a plugin partial.'
    }
    $adapters = [Collections.Generic.List[string]]::new()
    $cases = [Collections.Generic.List[string]]::new()
    $signatures = [Collections.Generic.List[string]]::new()
    $owner = if ($old) { $core } else { $hostType }
    foreach ($hook in $hooks.Keys) {
        $def = Member (Plugin (Unit $hooks[$hook] $revision)) $hook
        if ($def.Body -or $def.ParameterList.Parameters.Count -ne 1) { throw "Invalid declaration: $hook" }
        $adapters.Add($def.ToString())
        $impl = Member $owner $hook
        $signatures.Add($impl.Modifiers.ToString()+' '+$impl.ReturnType.ToString()+' '+$hook+$impl.ParameterList.ToString())
        if (!$old) {
            if ($impl.Body.Statements.Count -ne 1) { throw "Not a thin callback: $hook" }
            $adapters.Add($impl.ToString())
        }
        $arg = if ($def.ParameterList.Parameters[0].Type.ToString() -ceq 'object') { 'body' } else { 'body as SpeculativeRigidbody' }
        $cases.Add(('case {0}: {1}({2}); return;' -f $cases.Count,$hook,$arg))
    }
    $abi = Member $owner 'RegisterTeleportedPlayerObstacleGhost'
    $signatures.Add($abi.Modifiers.ToString()+' '+$abi.ReturnType.ToString()+' '+$abi.Identifier.ValueText+$abi.ParameterList.ToString())
    if (!$old) {
        if ($abi.Body.Statements.Count -ne 1) { throw 'Postfix adapter contains domain logic' }
        $adapters.Add($abi.ToString())
    }
    foreach ($name in 'PlayerWarpToPointGhostPostfix','PlayerReinitializeGhostPostfix') {
        $adapters.Add((Member $patches $name).ToString())
    }
    $source = @(
        'using System; using System.Collections.Generic; namespace FIXTURE_NAMESPACE {'
        $fixture; $rules.ToString(); $core.ToString()
        'public partial class EtgMultiplayerPlugin {'
        $adapters -join $lf
        'static void Call(int which, object body) { switch (which) {'
        $cases -join $lf
        'default: throw new ArgumentOutOfRangeException(); } }'
        $driver; '} }'
    ) -join $lf
    # Compare every direct field of both original partials with the merged host, not a name whitelist.
    $fieldOwners = @($hostType)
    $corpse = Unit $hostFile $revision
    if ($old) { $fieldOwners += Plugin $corpse }
    else {
        $presentation = Member $corpse.Members[0] 'GhostCorpsePresentation'
        if ($corpse.Members[0].Members.Count -ne 1 -or $presentation.Modifiers.ToString() -cne 'internal static' -or
            @($presentation.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }).Count) {
            throw 'GhostCorpsePresentation must remain a standalone, field-free service'
        }
    }
    $fields = @($fieldOwners | ForEach-Object { $_.Members } | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] } | ForEach-Object { $_.ToString() })
    [pscustomobject]@{ Source=$source; Signatures=($signatures -join $lf); PluginFields=($fields -join $lf) }
}
function Compile($source,$space) {
    $types = @(Add-Type -TypeDefinition ($source.Replace('FIXTURE_NAMESPACE',$space)) -CompilerOptions '/langversion:5' -PassThru)
    $plugin = $types | Where-Object FullName -ceq "$space.EtgMultiplayerPlugin"
    $plugin.GetMethod('W12Run')
}

$historical = Projection $base
$current = Projection ''
if ($historical.Signatures -cne $current.Signatures -or $historical.PluginFields -cne $current.PluginFields) {
    throw 'Callback ABI or pre-existing GhostCorpses fields changed'
}
$before = (Compile $historical.Source 'W1201Baseline').Invoke($null,$null)
$after = (Compile $current.Source 'EtgMultiplayer').Invoke($null,$null)
if (($before -join $lf) -cne ($after -join $lf)) { throw 'Ordered baseline and current observations differ' }

# Compile in-memory mutations first; only the named behavioral failure counts as rejection.
$controls = @(
    ,@('MissingReciprocal','playerBody.RegisterGhostCollisionException(obstacle);','','callback 0')
    ,@('IgnoresGap','canCollide && a.Overlaps(b)','canCollide','separated 0')
    ,@('IgnoresLayer','requireObstacleLayer && !TeleportOverlapRules.IsPlayerBlockingObstacleLayer','false && !TeleportOverlapRules.IsPlayerBlockingObstacleLayer','player path requires blocking layer')
)
foreach ($m in $controls) {
    if (!$current.Source.Contains($m[1])) { throw "Mutation not applied: $($m[0])" }
    $run = Compile ($current.Source.Replace($m[1],$m[2])) ('W1201'+$m[0])
    $rejected = $false
    try { $null = $run.Invoke($null,$null) }
    catch { if (!$_.Exception.GetBaseException().Message.Contains("W12 [$($m[3])]")) { throw }; $rejected=$true }
    if (!$rejected) { throw "Escaped mutation: $($m[0])" }
}
"W12-01 PASS: baseline=$base; baseline/current=$($before.Length)/$($after.Length) ordered observations; 12 partial callbacks + 2 original postfixes; controls=$($controls.Count)/$($controls.Count); C# 5 in memory, no Unity/Mono run."
