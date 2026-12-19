param(
    [switch]$EmitFixture,
    # Projection callbacks for the shared authority runner, always against this worktree.
    [string]$Source, [string]$Domain, [switch]$PathsOnly, [string]$Out,
    [hashtable]$Members, [string[]]$Usings, [switch]$PinView
)
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

# W19-11 moved the dispatch and answer policy into ActiveItemAuthorityFlow.
# Compile that unit verbatim, with the original ItemSustainedTxns host ports/forwarders.
# The shared runner also has historical textual pins: give ONLY those pins a view
# of the live flow with its verified receiver/constant/explicit-host spellings unqualified.
function Get-R2Class([string]$path, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $match = @($tree.GetRoot().Members.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($tree.GetRoot().ContainsDiagnostics -or $match.Count -ne 1) { throw "Expected one valid $name in $path" }
    $match[0]
}

if ($Source) {
    $repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
    if ([IO.Path]::GetFullPath($Source) -ine [IO.Path]::GetFullPath((Join-Path $repo 'src'))) { throw 'Unexpected authority source root' }
    $extractor = Join-Path $repo 'tools/extract_product_members.ps1'
    $flowFile = Resolve-EtgmSrc $repo 'EtgMultiplayerActiveEffectAuthority.cs'
    $hostFile = Resolve-EtgmSrc $repo 'EtgMultiplayerItemSustainedTxns.cs'
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $flow = Get-R2Class $flowFile 'ActiveItemAuthorityFlow'
    $ports = Get-R2Class $hostFile 'EtgMultiplayerPlugin'

    if ($PinView) {
        # W20 split the client protocol and world execution out of their plugin wrappers.
        # This view is for the old textual pins only; the compiler gets the actual units.
        $protocolFile = Resolve-EtgmSrc $repo 'EtgMultiplayerActiveEffectProtocol.cs'
        $protocol = Get-R2Class $protocolFile 'ActiveItemProtocolFlow'
        $world = Get-R2Class (Resolve-EtgmSrc $repo 'EtgMultiplayerActiveEffectWorld.cs') 'ActiveItemWorldFlow'
        $feedback = Get-R2Class (Resolve-EtgmSrc $repo 'EtgMultiplayerActiveEffectFeedback.cs') 'EtgMultiplayerPlugin'
        $protocolView = $protocol.ToString()
        if ([IO.File]::ReadAllText($protocolFile) -cnotmatch '(?m)^using V = EtgMultiplayer\.EtgMultiplayerPlugin\.AuthorityValues;\r?$') { throw 'Unexpected protocol constants owner' }
        foreach ($a in @(@($feedback,'ProtocolSlot','mySlot'),@($feedback,'ProtocolHasHost','HasManualPeer'),@($ports,'AuthorityIsClient','IsClient'))) {
            $p = @($a[0].Members | Where-Object { $_.Identifier.ValueText -ceq $a[1] })
            if ($p.Count -ne 1 -or $p[0].AccessorList.ToString() -cne ('{ get { return ' + $a[2] + '; } }')) { throw "Unexpected getter: $($a[1])" }
            $protocolView = $protocolView.Replace(('host.'+$a[1]), $a[2])
        }
        foreach ($m in $protocol.Members) {
            if ($m.Body -and $m.Body.ToString() -cmatch '\bstate\.') {
                if ($m.Body.Statements[0].ToString() -cne 'EtgMultiplayerActiveEffectsState state = host.AuthorityState;') { throw "Unexpected state owner in $($m.Identifier)" }
            }
        }
        $protocolView = $protocolView.Replace('EtgMultiplayerActiveEffectsState state = host.AuthorityState;', '').Replace('state.','activeEffectsState.')
        $heal = @($feedback.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProtocolApplyHeal' })
        if ($heal.Count -ne 1 -or $heal[0].Body.Statements.Count -ne 1 -or $heal[0].Body.Statements[0].ToString() -cne 'return ApplyHealOnThisProcess(item, slot, ordinal);') { throw 'Unexpected heal port' }
        $protocolView = $protocolView.Replace('host.ProtocolApplyHeal(', 'ApplyHealOnThisProcess(')
        $confirm = @($feedback.Members | Where-Object { $_.Identifier.ValueText -ceq 'ProtocolConfirmMovement' })
        if ($confirm.Count -ne 1 -or $confirm[0].ParameterList.ToString() -cne '(PendingActiveItemRequest pending, uint ordinal)') { throw 'Unexpected movement port' }
        $confirmBody = ($confirm[0].Body.Statements | ForEach-Object ToString) -join [Environment]::NewLine
        $protocolView = $protocolView.Replace('host.ProtocolConfirmMovement(ackFrom, ordinal);', ($confirmBody -creplace '\bpending\b','ackFrom'))
        foreach ($m in $protocol.Members) {
            if ($m.ParameterList.Parameters.Count -and $m.ParameterList.Parameters[0].ToString() -ceq 'EtgMultiplayerPlugin host') {
                $protocolView = $protocolView.Replace(($m.Identifier.ValueText+'(host, '), ($m.Identifier.ValueText+'('))
            }
        }
        foreach ($n in 'SendActiveItemReceipt','SendActiveItemConsumerReceipt') {
            $protocolView = $protocolView.Replace("internal static void $n(EtgMultiplayerPlugin host, ", "private void $n(")
        }
        $execWorld = @($world.Members | Where-Object { $_.Identifier.ValueText -ceq 'ExecuteAuthoritativeActiveProfile' })
        if ($execWorld.Count -ne 1) { throw 'Unexpected world execution owner' }
        $view = $flow.ToString() + [Environment]::NewLine + $protocolView + [Environment]::NewLine + $execWorld[0].ToString()
        $state = @($ports.Members | Where-Object { $_.Identifier.ValueText -ceq 'AuthorityState' })
        if ($state.Count -ne 1 -or $state[0].AccessorList.ToString() -cne '{ get { return activeEffectsState; } }') { throw 'AuthorityState no longer aliases activeEffectsState' }
        $view = $view.Replace('host.AuthorityState.', 'activeEffectsState.')
        $values = @($ports.Members | Where-Object { $_.Identifier.ValueText -ceq 'AuthorityValues' })
        if ($values.Count -ne 1 -or [IO.File]::ReadAllText($flowFile) -cnotmatch '(?m)^using V = EtgMultiplayer\.EtgMultiplayerPlugin\.AuthorityValues;\r?$') { throw 'Expected AuthorityValues alias' }
        foreach ($field in $values[0].Members) {
            $v = $field.Declaration.Variables
            $name = $v[0].Identifier.ValueText
            if ('const' -notin $field.Modifiers.ValueText -or $v.Count -ne 1 -or $v[0].Initializer.Value.ToString() -cne "EtgMultiplayerPlugin.$name") { throw "Bad authority constant port: $name" }
            $view = $view.Replace("V.$name", $name)
        }
        foreach ($name in 'TrySendWorldPacketToPeer','ExecuteAuthoritativeActiveProfile') {
            $port = @($ports.Members | Where-Object { $_.Identifier.ValueText -ceq "Authority$name" })
            $argsIn = @($port[0].ParameterList.Parameters | ForEach-Object { (@($_.Modifiers.ValueText | Where-Object { $_ }) + $_.Identifier.ValueText) -join ' ' })
            if ($port.Count -ne 1 -or $port[0].Body.Statements.Count -ne 1 -or
                $port[0].Body.Statements[0].ToString() -cne ("return $name(" + ($argsIn -join ', ') + ');')) { throw "Bad authority call port: $name" }
            $view = $view.Replace("host.Authority$name(", "$name(")
        }
        foreach ($method in $flow.Members) {
            $p = $method.ParameterList.Parameters
            if ($p.Count -and $p[0].ToString() -ceq 'EtgMultiplayerPlugin host') {
                $name = $method.Identifier.ValueText
                $view = $view.Replace("$name(host, ", "$name(")
            }
        }
        return $view
    }
    if ($Domain) {
        if ($Domain -cne 'ActiveEffects') { throw "Unexpected authority domain: $Domain" }
        $paths = @(& $extractor -Source $Source -Domain $Domain -PathsOnly)
        if ($PathsOnly) { return $paths + $hostFile }
        return (($paths | ForEach-Object {
            [IO.File]::ReadAllText($_)
        }) -join [Environment]::NewLine)
    }
    $domainKey = 'EtgMultiplayerActiveEffects.cs'
    $hostKey = [IO.Path]::GetFileName($hostFile)
    $tempPrefix = [regex]::Escape([IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\')
    if (!$Out -or [IO.Path]::GetFullPath($Out) -notmatch ('^' + $tempPrefix + 'etgm-issue6-active-authority-[0-9a-f]{32}\\build\\active-item\.ProductMembers\.cs$') -or
        !$Members.ContainsKey($domainKey) -or $Members.ContainsKey($hostKey)) { throw 'Unexpected authority extraction destination or manifest' }
    $moved = @($flow.Members.Identifier.ValueText | Sort-Object -Unique) + 'ActiveItemAnswer'
    $livePorts = @($ports.Members.Identifier.ValueText | Where-Object { $_ -clike 'Authority*' })
    $toHost = @($Members[$domainKey] | Where-Object { $_.TrimStart('?') -cin $moved })
    $Members[$domainKey] = @($Members[$domainKey] | Where-Object { $_ -cnotin $toHost })
    $Members[$hostKey] = $toHost + $livePorts
    # Extract the live host facade, not an imitation of the protocol or world flow.
    $fb = Get-R2Class (Resolve-EtgmSrc $repo 'EtgMultiplayerActiveEffectFeedback.cs') 'EtgMultiplayerPlugin'
    $wh = Get-R2Class (Resolve-EtgmSrc $repo $domainKey) 'EtgMultiplayerPlugin'
    $extra = @($fb.Members.Identifier.ValueText | Where-Object { $_ -cmatch '^Protocol' }) +
        @($wh.Members.Identifier.ValueText | Where-Object { $_ -cmatch '^ActiveWorld' }) +
        @('ActiveItemProtocolLimits','PutActiveItemFields','PendingCheeseEatGraceSeconds','PendingCheeseEatSlotCapacity',
            'MsgCorpseBlastFx','CorpseBlastFxHeader','CorpseBlastFxPointSize','CorpseBlastFxFlagBullet','CorpseBlastFxFlagShield',
            'CorpseBlastRequestShoot','CorpseBlastRequestShield','CorpseBlastFxMaxPoints','ActiveItemShieldBlockRadius')
    $Members['EtgMultiplayerEnvironment.cs'] = @('EnvironmentTableSpawn')
    $Members['EtgMultiplayerCombat.cs'] += 'StatsBytes'
    $Members['EtgMultiplayerNativeCorpseCapture.cs'] = @('CorpsePositionScale','QuantiseCorpsePosition','QuantiseCorpseDirection')
    $Members[$domainKey] = @($Members[$domainKey]) + $extra
    $loggingKey = 'EtgMultiplayerModLoggingShutdown.cs'
    if ($Members.ContainsKey($loggingKey)) {
        $perfKey = 'EtgMultiplayerPerfSwitches.cs'
        $Members[$perfKey] = @($Members[$perfKey] | Where-Object { $_ }) + @($Members[$loggingKey])
        $Members.Remove($loggingKey)
    }
    & $extractor -Source $Source -Out $Out -Members $Members -Usings $Usings
    # Only the actual scalar validation boundary is used by the complete protocol.
    $valueOwner = @($fb.Members | Where-Object { $_.Identifier.ValueText -ceq 'PacketValidationValues' })
    $finite = @($valueOwner[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'IsFinite' })
    if ($valueOwner.Count -ne 1 -or $finite.Count -ne 1) { throw 'Ambiguous finite-value validation port' }
    $economy = @($fb.Members | Where-Object { $_.Identifier.ValueText -ceq 'EconomyPacketAccess' })
    $economyConstants = @($economy[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -cin @('MsgActiveItemUse','MsgActiveItemUsed') })
    $wire = Get-R2Class (Resolve-EtgmSrc $repo 'EtgMultiplayerProtocol.cs') 'WireProtocol'
    $magic = @($wire.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'Magic' })
    $corpse = Get-R2Class (Resolve-EtgmSrc $repo 'EtgMultiplayerCorpses.cs') 'CorpseReplication'
    $quantise = @($corpse.Members | Where-Object { $_.Identifier.ValueText -cin @('QuantiseCorpsePosition','QuantiseCorpseDirection') })
    if ($economy.Count -ne 1 -or $economyConstants.Count -ne 2 -or $magic.Count -ne 1 -or $quantise.Count -ne 2) { throw 'Unexpected packet or corpse helper owner' }
    [IO.File]::AppendAllText($Out, @"
namespace EtgMultiplayer {
    internal static class WireProtocol { $($magic[0].ToString()) }
    internal sealed class CorpseReplication { $($quantise -join [Environment]::NewLine) }
    public partial class EtgMultiplayerPlugin {
        internal static class PacketValidationValues { $($finite[0].ToString()) }
        internal static class EconomyPacketAccess { $($economyConstants -join [Environment]::NewLine) }
    }
}
"@)
    return
}

function Invoke-R2AuthorityStress {
    $repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
    $authority = Join-Path $PSScriptRoot 'test_active_item_authority.ps1'
    $runner = [IO.File]::ReadAllText($authority)
    function Bind-Once([string]$body, [string]$old, [string]$new) {
        if ($body.IndexOf($old,[StringComparison]::Ordinal) -lt 0 -or $body.IndexOf($old,[StringComparison]::Ordinal) -ne $body.LastIndexOf($old,[StringComparison]::Ordinal)) { throw "Shared fixture binding is absent or ambiguous: $old" }
        $body.Replace($old,$new)
    }
    # These are input bindings only. All existing pins, runner controls, C# checks,
    # compiler flags, failure propagation and protected scratch cleanup stay untouched.
    $runner = Bind-Once $runner '$productText = & (Join-Path $PSScriptRoot ''../tools/extract_product_members.ps1'')' '$productText = & $extractor'
    $runner = Bind-Once $runner '$memberText = [IO.File]::ReadAllText($members)' '$memberText = [IO.File]::ReadAllText($members) + [Environment]::NewLine + (& $extractor -Source $sourceRoot -PinView)'
    $runner = Bind-Once $runner '$arguments += $stateCores' '$arguments += $stateCores; $arguments += $byLeaf.get_Item("EtgMultiplayerActiveEffectAuthority.cs"); $arguments += $byLeaf.get_Item("EtgMultiplayerActiveEffectProtocol.cs"); $arguments += $byLeaf.get_Item("EtgMultiplayerActiveEffectWorld.cs")'
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs'))
    $fixture = Bind-Once $fixture 'private sealed class Peer' 'internal sealed class Peer'
    $fixture = Bind-Once $fixture 'private const string EnvironmentTableSpawn = "env-table";' ''
    $fixture = Bind-Once $fixture 'private string TableId(FlippableCover cover) { return "table-" + cover.name; }' 'private static int TableId(FlippableCover cover) { return 1; }'

    # Update the shared fixture's game/session seams without changing any scenarios.
    $fixture = Bind-Once $fixture 'private void RunWithFriendlyGoopAuthor(' 'internal void RunWithFriendlyGoopAuthor('
    $fixture = Bind-Once $fixture 'private void StartCoroutine(' 'internal void StartCoroutine('
    $fixture = Bind-Once $fixture 'public bool consumable;' 'public PlayerController LastOwner; public bool consumable;'
    $fixture = Bind-Once $fixture 'public bool IsOrange;' 'public bool IsOrange, HealsBothPlayers, HasHealingSynergy, DoesRevive, ProvidesTemporaryDamageBuff;'
    $fixture = Bind-Once $fixture 'public float EffectRadius = 5f' 'public float EffectTime; public float EffectRadius = 5f'
    $fixture = Bind-Once $fixture 'public class SpawnObjectPlayerItem : PlayerItem' 'public class SpawnObjectPlayerItem : FixtureSummon'
    $fixture = Bind-Once $fixture 'public class CorpseExplodeActiveItem : PlayerItem {' 'public class CorpseExplodeActiveItem : PlayerItem { public GameObject ShieldForCrisisStoneSynergy; public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }'
    $fixture = Bind-Once $fixture 'public enum EscapeSealedRoomStyle { TELEPORTER }' 'public enum EscapeSealedRoomStyle { TELEPORTER, ESCAPE_SPIN }'
    $fixture = Bind-Once $fixture 'HELLGEON, CATHEDRALGEON' 'HELLGEON, CATHEDRALGEON, RATGEON'
    $fixture = Bind-Once $fixture 'RoomCategory { NORMAL, REWARD }' 'RoomCategory { NORMAL, REWARD, BOSS }'
    $fixture = Bind-Once $fixture 'public bool IsShop;' 'public bool IsShop, IsWildWestEntrance; public Transform hierarchyParent; public AIActor GetNearestEnemy(Vector2 at, out float distance) { distance = -1f; return null; }'
    $fixture = Bind-Once $fixture 'public class DungeonData' 'public class DungeonData : FixtureDungeonEntrance'
    $fixture = Bind-Once $fixture 'public class PlayerController' 'public class PlayerController : FixturePlayerWorld'
    $fixture = Bind-Once $fixture 'public Transform parent;' 'public Transform parent; public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }'
    $fixture = Bind-Once $fixture 'public static int RoundToInt(float value)' 'public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); } public static int RoundToInt(float value)'
    $fixture = Bind-Once $fixture 'public int assignedSlot;' 'public int assignedSlot; public uint originBinding; public FixtureEnvironmentLedger environmentLedger;'
    $fixture = Bind-Once $fixture 'Vector2 ignore)' 'Vector2 ignore, Action onComplete = null, bool ignoreQueues = false)'
    # The standalone production type can use the same Peer as the transport double.
    # Use an exclusive GUID staging directory, and unlink only the five known files.
    $stage = Join-Path ([IO.Path]::GetTempPath()) ('etgm-r2-authority-view-' + [Guid]::NewGuid().ToString('N'))
    $plain = Get-Item -LiteralPath ([IO.Path]::GetTempPath())
    for ($p=$plain; $p; $p=$p.Parent) { if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked fixture temp path' } }
    $null = New-Item -ItemType Directory -Path $stage
    $testDir = Join-Path $stage 'tests'
    $toolDir = Join-Path $stage 'tools'
    $staged = @((Join-Path $testDir 'test_active_item_authority.ps1'),(Join-Path $testDir 'ActiveItemAuthorityTests.cs'),
        (Join-Path $testDir 'test_r2_active_items_sync_stress.ps1'),(Join-Path $testDir 'CompatConsumableTypes.cs'),(Join-Path $toolDir 'test_input_index.ps1'))
    try {
        $null = New-Item -ItemType Directory -Path $testDir,$toolDir
        [IO.File]::WriteAllText($staged[0],$runner)
        [IO.File]::WriteAllText($staged[1],$fixture)
        [IO.File]::Copy($PSCommandPath,$staged[2])
        [IO.File]::Copy((Join-Path $PSScriptRoot '../../support/CompatConsumableTypes.cs'),$staged[3])
        [IO.File]::Copy((Join-Path $repo 'tools/test_input_index.ps1'),$staged[4])
        & $staged[0] -SyncStress -NoMutation -Label 'sync-stress' -SourceDirectory (Join-Path $repo 'src') -ExtractorPath $PSCommandPath
        if ($LASTEXITCODE -ne 0) { throw "C# stress runner exit $LASTEXITCODE" }
    } finally {
        foreach ($d in $stage,$testDir,$toolDir) {
            if ([IO.Directory]::Exists($d) -and ((Get-Item -LiteralPath $d -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked fixture directory: $d" }
        }
        foreach ($file in $staged) { [IO.File]::Delete($file) }
        foreach ($d in $testDir,$toolDir,$stage) { if ([IO.Directory]::Exists($d)) { [IO.Directory]::Delete($d) } }
    }
}

# Use the same unmodified Roslyn product spans, .NET Framework /langversion:5 compiler,
# Unity stand-ins, in-memory transports and guarded scratch cleanup as the authority suite.
if (-not $EmitFixture) {
    $product = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerActiveEffectWorld.cs')
    $collect = [regex]::Match($product, '(?ms)^        internal static void CollectCorpseBlastTargets\(.*?^        \}')
    $blast = [regex]::Match($product, '(?ms)^        internal static int ExplodeCorpsesInRoom\(.*?^        \}')
    if (!$collect.Success -or !$blast.Success -or !$blast.Value.Contains('CollectCorpseBlastTargets(') -or
        ($collect.Value + $blast.Value) -match '\.(Remove|RemoveAt|IndexOf|Contains)\s*\(' -or
        [regex]::Matches($collect.Value, '\.RemoveRange\(keep, corpses\.Count - keep\)').Count -ne 1) {
        throw 'Corpse registry must compact once and trim the tail, not search or shift per target.'
    }
    Invoke-R2AuthorityStress
    exit 0
}

@'
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static System.Reflection.MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        }
    }
}
public class FixtureSummon : PlayerItem
{
    public bool IsCigarettes, IsKageBunshinItem, SpawnRadialCopies, HasOverrideSynergyItem;
    public GameObject objectToSpawn;
}
public class EmptyBottleItem : PlayerItem {}
public class WandOfWonderItem : PlayerItem {}
public class EscapeRopeItem : PlayerItem {}
public static class FixtureNativePositions
{
    public static IntVector2 IntXY(this Vector3 value) { return new IntVector2((int)value.x, (int)value.y); }
}
public sealed class BaseShopController { public Transform transform = new Transform(); }
public class FixtureDungeonEntrance { public RoomHandler Entrance; }
public class FixturePlayerWorld
{
    public RoomHandler CurrentRoom;
    public string ActorName;
    public EtgMultiplayer.SpeculativeRigidbody specRigidbody;
}
public static class StaticReferenceManager
{
    public static readonly List<GameObject> AllCorpses = new List<GameObject>();
}
public static class EnemyDatabase { public static AIActor GetOrLoadByGuid(string id) { return null; } }
public static class SpawnManager
{
    public static void Despawn(GameObject value) { UnityEngine.Object.Destroy(value); }
    public static void SpawnVFX(GameObject value, Vector3 position, Quaternion rotation) { }
}
namespace EtgMultiplayer
{
    public sealed class tk2dBaseSprite { public Vector2 WorldCenter; }
    public class Projectile
    {
        public bool collidesWithPlayer, collidesWithEnemies;
        public readonly Transform transform = new Transform();
        public SpeculativeRigidbody specRigidbody;
        public void SetOwnerSafe(PlayerController owner, string name) { }
        public void SetNewShooter(SpeculativeRigidbody shooter) { }
        public void DieInAir() { }
    }
    public sealed class SpeculativeRigidbody
    {
        public bool CollideWithTileMap;
        public void AddCollisionLayerIgnoreOverride(int mask) { }
    }
    public enum CollisionLayer { EnemyBulletBlocker }
    public static class CollisionMask { public static int LayerToMask(CollisionLayer layer) { return 1 << (int)layer; } }
    public sealed class AIBulletBank
    {
        public GameObject CreateProjectileFromBank(Vector3 at, float direction, string name) { return null; }
    }
    public static class BraveMathCollege
    {
        public static float Atan2Degrees(Vector2 direction) { return (float)(Math.Atan2(direction.y, direction.x) * 180 / Math.PI); }
    }
    public static class StressRooms
    {
        public static readonly RoomHandler Here = new RoomHandler();
        public static readonly RoomHandler Elsewhere = new RoomHandler();
        public static int Visits;
        public static RoomHandler GetAbsoluteRoom(this Vector3 position)
        {
            Visits++;
            return position.x >= 0 ? Here : Elsewhere;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // Native objects outside this offline scenario; exercised world and protocol decisions still
        // run in the production classes.
        internal sealed class NetworkProjectile { internal Projectile projectile; }
        internal sealed class PendingEnvironmentRequest
        {
            internal uint txn;
            internal bool trapDeferredToExternalQueue;
        }
        private sealed class FixtureProjectileState
        {
            internal readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        }
        internal sealed class FixtureEnvironmentLedger : Dictionary<uint, byte>
        {
            internal void Update(uint txn, byte status) { this[txn] = status; }
        }
        private sealed class FixtureEnvironmentState { internal PendingEnvironmentRequest resolvingEnvironmentTrap; }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer)
        {
            return peer != null && peer.assignedSlot == slot && peer.originBinding == binding;
        }
        private void RetireHostProjectileAfterNativeDeath(uint id) { projectilesState.hostProjectiles.Remove(id); }
        internal static void EscapeWorldReset(RoomHandler room, PlayerController.EscapeSealedRoomStyle style) { room.ResetPredefinedRoomLikeDarkSouls(); }
        internal static System.Collections.ObjectModel.ReadOnlyCollection<Projectile> EscapeWorldProjectiles(RoomHandler room, PlayerController.EscapeSealedRoomStyle style)
        {
            return new List<Projectile>().AsReadOnly();
        }
        private readonly FixtureProjectileState projectilesState = new FixtureProjectileState();
        private readonly FixtureEnvironmentState environmentState = new FixtureEnvironmentState();

        private enum ClientGameplayReadiness { Ready }
        private ClientGameplayReadiness clientGameplayReadiness = ClientGameplayReadiness.Ready;
        private int clientReadinessBlockMask = 0;
        private PlayerController LocalOwnerForActiveItem(PlayerItem item)
        {
            return IsClient ? GameManager.Instance.PrimaryPlayer : null;
        }

        private static readonly HealPlayerItem Heal = new HealPlayerItem { PickupObjectId = 447, healingAmount = 2f };
        private static readonly Vector2 Point = new Vector2(2f, 3f);
        private static readonly string[] Owners = {
            "11000000-0000-0000-0000-000000000001",
            "22000000-0000-0000-0000-000000000002",
            "33000000-0000-0000-0000-000000000003"
        };

        private static void Require(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
        }

        private static EtgMultiplayerPlugin MakeHost(int count)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.TestConfigureHost(1, Owners[0]);
            for (int n = 1; n < count; n++) host.TestAddConsumerPeer(7 + n, n + 1, Owners[n]);
            return host;
        }

        private static void Record(EtgMultiplayerPlugin host, int owner, uint ordinal)
        {
            host.AnswerActiveItemUse(owner, new Guid(Owners[owner - 1]), 447, ordinal, ActiveProfileHeal,
                0, Point, Point, ActiveItemResultExecuted, ActiveItemReasonNone);
        }

        private static void DeferredRetries()
        {
            Time.unscaledTime = 5f;
            EtgMultiplayerPlugin host = MakeHost(3);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.TestConfigureClient(1);
            for (uint n = 101; n <= 132; n++) Record(host, 1, n);
            host.TestClearTransports();
            host.triedPeers.Clear();
            HashSet<float> due = new HashSet<float>();
            for (int n = 0; n < 32; n++)
            {
                uint ordinal = client.TestSubmit(Heal, ActiveProfileHeal, Point, false);
                Require(ordinal == (uint)n + 1, "first ordinal");
                Require(host.TestHostRequest(client.TestLastRequestBytes) == 1, "one deferral");
                byte[] response = host.TestLastAnswer(0);
                Require(host.triedPeers.Count == n + 1 && host.triedPeers[n] == 7
                    && response[6] == ActiveItemReasonDeferred && response[25] == 1, "unicast Deferred");
                client.TestReceive(response);
                PendingActiveItemRequest p = client.activeItemPending[n];
                Require(p.deferred && p.attempts == 1 && p.retryInterval >= 1f && p.nextAttemptAt >= 6f,
                    "Deferred cannot reset attempts or restore fast retries");
                due.Add(p.nextAttemptAt);
            }
            Require(due.Count >= 2 && client.TestSentReceipts == 0, "stagger");
            client.TestTickRequests(.99f, 5.99f);
            Require(client.TestSentRequests == 32, "no fast send");
            // Each clock jump makes already-served entries due again. A fixed head scan starves the tail.
            HashSet<uint> delivered = new HashSet<uint>();
            for (int tick = 0; tick < 4; tick++)
            {
                int before = client.TestSentRequests;
                client.TestTickRequests(2f, 7f + tick * 2f);
                Require(client.TestSentRequests - before == 8, "global client send budget");
                for (int i = before; i < client.TestSentRequests; i++)
                {
                    uint ordinal = BitConverter.ToUInt32(client.TestSentRequestPacket(i), 12);
                    Require(delivered.Add(ordinal), "retry fairness");
                    client.TestReceive(host.TestAnswerAt((int)ordinal - 1));
                    PendingActiveItemRequest p = client.activeItemPending[(int)ordinal - 1];
                    Require(p.attempts == 2 && p.nextAttemptAt >= Time.unscaledTime + 1f, "second deferral");
                }
            }
            Require(delivered.Count == 32 && client.TestPendingCount == 32, "pending retained");
            host.RejectActiveItemUse(host.peers[new PeerHandle(8)], 447, 1, ActiveProfileHeal,
                0, Point, ActiveItemReasonBusy, "fixture");
            Require(host.triedPeers.Count == 33 && host.triedPeers[32] == 8, "unicast rejection");
            Console.WriteLine("PASS deferred: 32 pending, stagger >=1s, 8 retries/tick, fair, unicast");
        }

        private static void HostResends()
        {
            Time.unscaledTime = 20f;
            EtgMultiplayerPlugin host = MakeHost(3);
            for (int owner = 1; owner <= 3; owner++)
                for (uint n = 1; n <= 32; n++)
                {
                    Record(host, owner, n);
                    Require(host.activeItemAnswers[new Guid(Owners[owner - 1])][n].nextResendAt >= 21f,
                        "first dispatch scheduled");
                }
            Require(host.triedPeers.Count == 288, "all shared consumers");
            host.TestHostTick();
            host.TestTickRequests(.99f, 20.99f);
            Require(host.triedPeers.Count == 288 && host.TestResends == 0, "no immediate double send");
            host.TestClearTransports();
            host.triedPeers.Clear();
            HashSet<string> deliveries = new HashSet<string>();
            for (int tick = 0; tick < 36; tick++)
            {
                int before = host.triedPeers.Count;
                host.TestTickRequests(2f, 22f + 2f * tick);
                Require(host.triedPeers.Count - before == 8, "budget counts peer sends, not records");
                for (int i = before; i < host.triedPeers.Count; i++)
                {
                    byte[] answer = host.TestAnswerAt(i);
                    string key = answer[25] + "/" + BitConverter.ToUInt32(answer, 12) + "/" + host.triedPeers[i];
                    Require(deliveries.Add(key), "starved later table or partial recipient: " + key);
                }
            }
            Require(deliveries.Count == 288, "all due recipients served");
            host.TestWouldBlockSlotOnce(1);
            int attempted = host.triedPeers.Count;
            host.TestTickRequests(2f, 94f);
            Require(host.triedPeers.Count - attempted == 8 && host.TestAnswerWouldBlock == 1, "refusal spends quota");
            Console.WriteLine("PASS host: no tick-0 resend, 3x32x3 deliveries, 8 attempts/tick, fair under pressure");
        }

        private static void HostHealAdmissionAndDelivery()
        {
            Time.unscaledTime = 100f;
            EtgMultiplayerPlugin host = MakeHost(1);
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.TestConfigureClient(1);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Instance = host;
            for (uint n = 1; n <= 32; n++)
            {
                Require(ActiveItemUsePrefix(Heal, player) && host.activeItemReservedHeal == Heal,
                    "reserve before native use");
                Require(ActiveItemHealPrefix(Heal, player), "admitted native heal");
                ActiveItemUseFinalizer(Heal, null);
            }
            Guid id = host.EnsureLocalIncarnation();
            Require(!ActiveItemUsePrefix(Heal, player), "full host must not consume");
            Require(!ActiveItemHealPrefix(Heal, player), "direct effect honors capacity");
            Require(host.activeItemUseOrdinal == 32 && host.activeItemAnswers[id].Count == 32
                && host.TestBroadcastAnswers == 32, "no untracked use or extra ordinal");

            HealthHaver health = player.healthHaver;
            for (int n = 0; n < 2; n++)
            {
                byte[] packet = host.TestAnswerAt(n);
                player.IsGhost = n == 1;
                health.IsAlive = n == 1; // A ghost can have a live-looking health component.
                client.TestReceive(packet);
                byte[] receipt = client.TestSentReceiptPacket(n * 2);
                Require(receipt != null && receipt[6] == 1 && receipt[25] == 0
                    && BitConverter.ToUInt32(receipt, 12) == n + 1, "terminal consumer receipt");
                host.TestHostRequest(receipt);
                Require(host.TestConfirmed == n + 1, "host accepted dead recipient receipt");
                player.IsGhost = false;
                health.IsAlive = true;
                if (n == 1) client.TestClearAckRing(); // Exercise finished keys as well as cached ACKs.
                client.TestReceive(packet);
                Require(health.healed == 0 && client.TestHealApplied == 0
                    && client.TestSentReceipts == 2 * (n + 1), "no revival heal");
            }
            player.healthHaver = null;
            client.TestReceive(host.TestAnswerAt(2));
            Require(client.TestSentReceipts == 4, "missing health is retryable");
            player.healthHaver = health;
            client.TestReceive(host.TestAnswerAt(2));
            Require(health.healed == 2f && client.TestHealApplied == 1 && client.TestSentReceipts == 5,
                "ready living recipient applies once");
            Instance = host;
            Require(ActiveItemUsePrefix(Heal, player), "reclaim confirmed answer");
            ActiveItemUseFinalizer(Heal, new Exception("cancelled use"));
            Require(host.activeItemReservedHeal == null && ActiveItemUsePrefix(Heal, player)
                && ActiveItemHealPrefix(Heal, player) && host.activeItemUseOrdinal == 33
                && host.activeItemAnswers[id].Count == 32, "cancel and reuse reserved room");
            Console.WriteLine("PASS heal: host reservation before use, dead/ghost terminal ACK, revival no-op, missing health retry");
        }

        private static void Evictions()
        {
            EtgMultiplayerPlugin host = MakeHost(1);
            Guid id = new Guid(Owners[0]);
            for (uint n = 1; n <= 32; n++) Record(host, 1, n);
            Dictionary<uint, ActiveItemAnswer> table = host.activeItemAnswers[id];
            Queue<uint> order = host.activeItemAnswerOrder[id];
            for (uint n = 33; n <= 532; n++)
            {
                // The head remains unconfirmed throughout. Pruning only stale heads would leak.
                table[n - 31].confirmed = true;
                Require(host.EnsureActiveItemAnswerRoom(id, table), "eviction");
                Record(host, 1, n);
                Require(table.Count == 32 && order.Count == 32 && order.Peek() == 1
                    && new HashSet<uint>(order).SetEquals(table.Keys), "bounded live order");
            }
            Require(host.activeItemAnswerEvicted == 500, "500 evictions");
            host.TestClearAnswerRecord();
            Require(host.activeItemAnswerOrder.Count == 0 && host.activeItemAnswers.Count == 0,
                "generation reset");
            Console.WriteLine("PASS eviction: 500 non-head evictions, 32 live ordinals, clean reset");
        }

        private static void Compaction()
        {
            EtgMultiplayerPlugin host = MakeHost(1);
            List<GameObject> expected = new List<GameObject>();
            List<GameObject> retained = new List<GameObject>();
            List<GameObject> registry = new List<GameObject>();
            for (int n = 0; n < 120; n++)
            {
                GameObject target = new GameObject();
                target.SetComponent(new tk2dBaseSprite());
                target.transform.position = new Vector3(n, 0, 0);
                expected.Add(target);
                registry.Add(target);
                GameObject other = new GameObject();
                other.SetComponent(new tk2dBaseSprite());
                other.transform.position = new Vector3(-1, 0, 0);
                retained.Add(other);
                registry.Add(other);
            }
            retained.Add(null);
            registry.Add(null);
            GameObject noSprite = new GameObject();
            retained.Add(noSprite);
            registry.Add(noSprite);
            int capacity = host.corpseBlastScratch.Capacity;
            host.CollectCorpseBlastTargets(registry, StressRooms.Here);
            Require(StressRooms.Visits == 240 && host.corpseBlastScratch.Count == 120
                && registry.Count == retained.Count && host.corpseBlastScratch.Capacity == capacity,
                "one pass and preallocated targets");
            for (int n = 0; n < expected.Count; n++) Require(host.corpseBlastScratch[n] == expected[n], "target order");
            for (int n = 0; n < retained.Count; n++) Require(registry[n] == retained[n], "survivor order");
            host.CollectCorpseBlastTargets(registry, StressRooms.Here);
            Require(host.corpseBlastScratch.Count == 0 && registry.Count == retained.Count, "scratch reusable");
            Console.WriteLine("PASS compaction: 120 targets, 122 survivors, stable order, single tail trim, zero per-target shifts");
        }

        public static int Main()
        {
            PickupObjectDatabase.Items.Clear();
            PickupObjectDatabase.Items.Add(447, Heal);
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            try
            {
                DeferredRetries();
                HostResends();
                HostHealAdmissionAndDelivery();
                Evictions();
                Compaction();
                Console.WriteLine("SUMMARY groups=5 failures=0 nativeUnityExecution=false failed=");
                return 0;
            }
            catch (Exception failure)
            {
                Console.WriteLine("FAIL " + failure);
                return 1;
            }
        }
    }
}
'@
