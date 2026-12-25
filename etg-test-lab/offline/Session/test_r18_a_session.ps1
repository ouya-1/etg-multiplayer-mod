#requires -Version 7
# Offline .NET Framework, C# 5. No installed game, live transport or plugin build.
param([switch]$OwnerMatrix)
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($f = Get-Item -LiteralPath $path -Force; $f; ) {
        if ($f.LinkType -or $f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
function ReadText($p) {
    Plain $p
    [IO.File]::ReadAllText($p)
}
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $repo 'src')
$cache = @{}
function Source($name) {
    if (!$cache.ContainsKey($name)) { $cache[$name] = ReadText ($byLeaf.get_Item("EtgMultiplayer$name.cs")) }
    $cache[$name]
}
function Slice($s,$from,$until) {
    $i = $s.IndexOf($from,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $from" }
    $j = $s.IndexOf($until,$i+$from.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $until" }
    $s.Substring($i,$j-$i)
}
function Method($name,$sig) {
    $m = [regex]::Matches((Source $name),'(?ms)^        '+[regex]::Escape($sig)+'.*?^        \}\r?$')
    if ($m.Count -ne 1) { throw "Missing or ambiguous $name $sig" }
    $m[0].Value
}
function Probe($name,$code,$units=@()) {
    $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('.r18a-'+[guid]::NewGuid().ToString('N'))
    $cs = Join-Path $dir "$name.cs"
    $exe = Join-Path $dir "$name.exe"
    $temp,$tmp = $env:TEMP,$env:TMP
    $null = New-Item -ItemType Directory -Path $dir
    try {
        Plain $dir
        $env:TEMP=$env:TMP=$dir
        [IO.File]::WriteAllText($cs,$code)
        foreach ($file in $units) { Plain $file }
        & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169,0162,0660,0661 "/define:$($defines -join ';')" "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs @units
        if ($LASTEXITCODE) { throw "$name C# 5 compile failed: $LASTEXITCODE" }
        Plain $exe
        & $exe
        if ($LASTEXITCODE) { throw "$name probe failed: $LASTEXITCODE" }
    } finally {
        $env:TEMP,$env:TMP=$temp,$tmp
        Plain $dir
        foreach ($file in $cs,$exe) {
            if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
        }
        [IO.Directory]::Delete($dir,$false)
    }
}

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$defines = [string[]]@('ACTIVE_ITEM_AUTHORITY_BOUNDARY','ACTIVE_ITEM_RETIREMENT_WINDOW','RADIAL_SLOW_COMPOSITION_HELPER','INSTALLED_PICKUP_FIXTURE')

# A whole product unit, exactly once. Checking the declaration explicitly matters:
# C# would happily prefer a nested type if both layouts were present.
function Get-R18Core($name,[string]$source) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$cs5).GetRoot()
    if ($root.ContainsDiagnostics) { throw "R18 $name syntax" }
    $found = @($root.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.DelegateDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name
    })
    if ($found.Count -ne 1) { throw "R18 $name count=$($found.Count)" }
    $node = $found[0]
    $owner = $node.Parent
    $access = 'internal'
    if ($owner -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) {
        if ($owner.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $owner.Arity -ne 0) { throw "R18 $name owner" }
        $access = 'private'
        $owner = $owner.Parent
    }
    if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or $node.Arity -ne 0 -or
        $owner -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
        $owner.Name.ToString() -cne 'EtgMultiplayer' -or $owner.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or
        $node.Modifiers.Count -ne 2 -or $node.Modifiers.ValueText -cnotcontains 'sealed' -or
        $node.Modifiers.ValueText -cnotcontains $access) { throw "R18 $name owner" }
    $node
}
function Get-R18CoreUnit($name) {
    $path = $byLeaf.get_Item("EtgMultiplayer$name.cs")
    $null = Get-R18Core $name (ReadText $path)
    $path
}

function R18Member($unit,$owner,$name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $unit),$cs5).GetRoot()
    $nodes = @($root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $owner } | ForEach-Object Members |
        Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous R18 production member $unit/$owner/$name" }
    $nodes[0].ToString()
}

# The old scripts are data only. Reuse the R13 engine doubles and measurement
# helper, but run the actual roster + identity admission instead of setting the binding.
$a = ReadText "$PSScriptRoot/../Networking/test_r13_a_blackholepresentat.ps1"
$meter = Slice $a 'static int checks;' 'byte[] Wrap('
$world = @(
    Slice $a 'using System;' '__PEER__'
    Slice (Source Protocol) 'public static class WireProtocol' 'public sealed class RemotePoseGate'
    Slice (Source Transport) 'public struct PeerHandle : IEquatable<PeerHandle>' '// 计划 §5.4'
    'internal sealed class ParticipantIdentityFlow {'
    R18Member Identity ParticipantIdentityFlow ReadParticipantId
    '}'
    'public partial class EtgMultiplayerPlugin {'
    (Slice $a 'const int PacketSize=' 'class AdrenalineRoomState').Replace('class Peer {','internal class Peer { public byte claimedSlot,charIdentity; public bool hasIdentity,transportRecoveryPending,contentVerified;').Replace('class SuperhotSample {}','internal class SuperhotSample {}').Replace('const int PacketSize=24,MaxPeers=3;','const int PacketSize=24; internal const int MaxPeers=3;').Replace('applyingEffectAttributionSlot,','').Replace('sessionEpoch=4,currentEnvelopeBinding;', 'sessionEpoch=4; uint currentEnvelopeBinding { get { return worldReplayOrigin.EnvelopeBinding; } }')
    Slice (Source Combat) 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope('
    R18Member Projectiles EtgMultiplayerPlugin projectilesState
    'internal sealed class EtgMultiplayerProjectilesState {'
    Slice (Source ProjectilesState) 'internal readonly Dictionary<Projectile, uint> remoteProjectileIds' 'internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> pendingProjectiles'
    '}'
    Slice $a 'Dictionary<PeerHandle,Peer> peers=' 'void ClearSlotVitalsEquipment('
    Slice (Source Combat) 'private const byte MsgEnemyHitAck =' 'private const byte MsgRunStats ='
    Method Combat 'private sealed class HitHistory'
    'readonly Dictionary<Peer,HitHistory> hitHistories=new Dictionary<Peer,HitHistory>();'
    (Slice $a 'class Ready {' 'readonly string[] hitSourceBySlot').Replace('Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>();','')
    Slice $a 'static int checks;' 'void Receive(byte[] data,PeerHandle source)'
    Slice $a 'static byte[] Hole(' 'void Holes(bool client)'
    Slice (Source Blanks) 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    foreach ($member in 'IdentityAnnouncementSize','identityAdmission','identityAnnouncements','identityRosterCore',
        'retiredIdentityBindings','retiredProjectileOrigins','retiredProjectileOrder','retiredProjectileWire','retiredProjectileEpoch',
        'EnsureIdentityAnnouncementNamespace','RemoteIdentityAdmitted','RetireRemoteIdentity','HandleIdentityAnnouncement','IdentityAnnouncementAccess') {
        R18Member SessionAuthorityAccess EtgMultiplayerPlugin $member
    }
    'internal static class AuthoredAudioDeliverySender {'
    R18Member AuthoredAudioDelivery AuthoredAudioDeliverySender Capacity
    '}'
    R18Member SessionAuthorityAccess EtgMultiplayerPlugin ReadParticipantId
    Method Session 'private void ApplyRoster('
    Method BigShotgun 'private Peer PlayerShotPeer('
    Method BigShotgun 'private bool PlayerShotPeerOnFloor('
    Method PlayerShots 'private static ulong PlayerShotKey('
    Method Blanks 'private Peer FindPeerBySlot('
    'internal static class PacketInput {'
    Method PacketInput 'internal static byte[] CopyOwned('
    '}'
    Method World 'private bool IsWorldSessionEnvelopeReady('
    Method World 'private ushort CurrentWorldFloor('
    Method World 'private bool TryWrapWorldPacketInto('
    Slice (Source BossFlagProgress) 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
    Slice (Source World) 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
    Method World 'private bool AdmitWorldEnvelope('
    Method World 'private void DeliverWorldInner('
    Method World 'private void DispatchWorldEnvelope('
    ReadText "$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc"
@'
    const byte MsgIdentity=6,MsgRoster=7,MaxLobbyCharacterIdentity=254;
    const float PeerTimeout=8;
    byte[] BuildIdentityPacket(int slot,byte character,Guid id){throw new InvalidOperationException("Client identity path must not relay");}
    void SendTo(byte[] data,PeerHandle h){throw new InvalidOperationException("Client identity path must not send");}
    class FlippableCover {}
    readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
    bool hasRosterRevision {get{return rosterAnnouncements.HasReceivedRoster;}}
    uint lastRosterEpoch,lastRosterRevision,localOriginBinding=9;
'@
    Slice (Source ModNetworkHeartbeat) 'private readonly EtgMultiplayerConnectionStateCore connectionState' 'private bool IsClient'
@'
    class Wait {public void Accept(Mod m,byte[] packet){}}
    Wait reconnectWait=new Wait();
    void LogBoth(string s){} void ResetLobbyReadiness(){throw new Exception();}
    void ClearActiveItemSlotReceipts(int slot){} void RetireActiveItemAnswersForRebind(int slot,Guid g){throw new Exception();}
    void RemoveRemotePlayer(int slot){
        Peer old; remotePlayers.TryGetValue(slot,out old);
        ClearBlackHolePresentationSlot(slot); remotePlayers.Remove(slot); RetireRemoteIdentity(slot,old);
    }
    bool TryGetClientWorldSender(PeerHandle p,byte t,out Peer peer){throw new Exception();}
    void HandleClientWorldPacket(byte[] p,PeerHandle h){throw new Exception();}
    static bool IsCompletePacket(byte[] data){return data.Length==40 && data[7]==ProtocolRevision;}
    void Deliver(byte[] data,uint binding,bool foreign=false){
        byte[] packet=Wrap(data,binding); WireEnvelope e;string error;
        if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out error)
            || !B.ValidRange(packet,e.InnerOffset,e.InnerLength,ProtocolRevision))throw new Exception("bad packet");
        DispatchWorldEnvelope(packet,foreign?new PeerHandle{id=13}:manualPeer,e,null,0);
    }
    void Roster(){
        byte[] r=new byte[40]; ProjectileWire.WriteUInt32(r,0,Magic);r[4]=MsgRoster;r[6]=11;r[7]=ProtocolRevision;
        ProjectileWire.WriteUInt32(r,8,7);ProjectileWire.WriteUInt32(r,12,sessionEpoch);wireSessionId.ToByteArray().CopyTo(r,24);
        ApplyRoster(r);
    }
    Peer Admit(uint binding){
        byte[] p=new byte[56]; ProjectileWire.WriteUInt32(p,0,Magic);p[4]=MsgIdentity;p[5]=1;p[7]=ProtocolRevision;
        Guid.NewGuid().ToByteArray().CopyTo(p,8);ProjectileWire.WriteUInt32(p,24,binding);
        wireSessionId.ToByteArray().CopyTo(p,28);ProjectileWire.WriteUInt32(p,44,sessionEpoch);
        ProjectileWire.WriteUInt32(p,48,1);ProjectileWire.WriteUInt32(p,52,7);
        HandleIdentityAnnouncement(p,manualPeer);
        var cursor=identityAnnouncements[1];
        Check(cursor!=null && RemoteIdentityAdmitted(1,binding,cursor.player),"real identity accepted");
        cursor.player.floor=myFloor; // pose arrival
        return cursor.player;
    }
    void Run(){
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==415 && IdentityAnnouncementSize==56,"protocol");
        Instance=this; IsClient=true; hosting=false; peers.Add(manualPeer,new Peer{handle=manualPeer});
        InstallBlackHoleAuthorityHooks(new Harmony()); PhysicsEngine.Instance.AllRigidbodies.Add(new GameObject().AddComponent<SpeculativeRigidbody>());
        var end=Hole(42,2,true); var start=Hole(42,1);
        Roster();var p=remotePlayers[1];Check(!p.hasIdentity && p.originBinding==0,"roster placeholder");
        Check(identityRosterCore.Contains(1) && !new Mod().identityRosterCore.Contains(1),"roster belongs to this session");
        Deliver(end,71,true);Deliver(end,0);Deliver(start,71);
        Check(pendingBlackHoleEnds.Count==0 && blackHoleActive.Count==0,"wrong source, zero binding or non-End");
        Deliver(end,71);Deliver(end,71);TickBlackHolePresentation();
        Check(pendingBlackHoleEnds.Count==1,"distinct pending End");
        Check(ReferenceEquals(p,Admit(71)),"same placeholder");
        Deliver(start,71);TickBlackHoleAuthority();
        Check(pendingBlackHoleEnds.Count==0 && blackHoleTerminals[1].Closed(71,42) && blackHoleActive.Count==0
            && BlackHoleDoer.calls==0 && Pixelator.Instance.passes==0,"late CoreActive before first tick");
        Deliver(Hole(43,2,true),72);Admit(72);Deliver(Hole(43,1),72);TickBlackHoleAuthority();
        Check(blackHoleActive.Count==0 && BlackHoleDoer.calls==0,"new binding before replacement");
        Deliver(end,71);Deliver(start,72);TickBlackHoleAuthority();
        Check(blackHoleActive.Count==1 && BlackHoleDoer.calls==1,"new owner reuses instance");
        Deliver(end,72);
        for(int k=0;k<3;k++){
            RemoveRemotePlayer(1); uint b=(uint)(73+k);Deliver(end,b);
            if(k==0)myFloor++;else if(k==1)sessionEpoch++;else wireSessionId=Guid.NewGuid();
            Roster();Admit(b);Deliver(start,b);
            Check(blackHoleActive.Count==1 && pendingBlackHoleEnds.Count==0,"floor/epoch/wire isolation");Deliver(end,b);
        }
        RemoveRemotePlayer(1);
        for(uint i=1;i<=100;i++)Deliver(Hole(i,2,true),76);
        Check(pendingBlackHoleEnds.Count==64,"bounded no-roster backlog");
        Roster();p=Admit(76);Deliver(Hole(100,1),76);
        Check(blackHoleActive.Count==0 && pendingBlackHoleEnds.Count==0,"newest deferred End retained");
        Measure("black-hole deferred End + state + ticks",delegate(int i){
            ProjectileWire.WriteUInt32(end,8,(uint)(1000+i));ProjectileWire.WriteUInt32(start,8,(uint)(1000+i));
            p.originBinding=0;ReceiveBlackHole(end);p.originBinding=76;ReceiveBlackHole(start);
            TickBlackHolePresentation();TickBlackHoleAuthority();
        });
        Check(blackHoleActive.Count==0 && BlackHoleDoer.calls==1 && blackHoleNativeFields.Count==0
            && blackHoleTerminals[1].Closed(76,1000+N+255),"no visuals or physics");
        Console.WriteLine("R18A identity checks={0} failures=0 wire={1} compat={2}",checks,ProtocolRevision,WireProtocol.CompatibilityRevision);
    }
    public static int Main(){
        try{new Mod().Run();return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}}
'@
) -join [Environment]::NewLine
$units = foreach ($n in 'EtgMultiplayerBlackHolePresentation','EtgMultiplayerBlackHoleAuthority','BlackHolePresentationWire',
    'BlackHolePresentationVisual','EtgMultiplayerProjectileWire','EtgMultiplayerPacketSlice','PoseBufferSlot',
    'EtgMultiplayerConnectionStateCore','EtgMultiplayerEffectAttributionState','EtgMultiplayerIdentityAnnouncements',
    'IdentityAnnouncementWire') { $byLeaf.get_Item("$n.cs") }
$units += $byLeaf.get_Item('EtgMultiplayerRosterAnnouncementLedgerCore.cs')
$units += Get-R18CoreUnit IdentityRosterCore
if (!$OwnerMatrix) { Probe Identity $world $units }

# Select product members from the authority suite's literal manifest, never execute it.
$tokens = $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseInput((ReadText "$PSScriptRoot/../Gameplay/test_active_item_authority.ps1"),[ref]$tokens,[ref]$errors)
$manifest = @($ast.FindAll({param($x) $x -is [Management.Automation.Language.HashtableAst] -and
    $x.KeyValuePairs.Item1.Value -contains 'EtgMultiplayerActiveEffects.cs'},$true))
if ($errors -or $manifest.Count -ne 1) { throw 'Invalid authority manifest' }
$members = @{}
foreach ($pair in $manifest[0].KeyValuePairs) {
    if ($pair.Item1.Value -notmatch '^EtgMultiplayer(\w+)\.cs$') { throw 'Unexpected source' }
    $members[$Matches[1]] = @($pair.Item2.FindAll({param($v) $v -is [Management.Automation.Language.StringConstantExpressionAst]},$true) |
        ForEach-Object { $_.Value })
}
$members.ActiveEffects += 'damageCreditDirtySlots','ClearLocalActiveItemBinding','activeItemLocalBoundSlot','IsManagedActiveProfile',
    'LocalOwnerForActiveItem','ActiveItemEscapePrefix','ActiveItemHealPrefix','HostHealHasRoom'
$members.TeleporterPrototype += 'TeleporterPrototypeResultLatchCore','teleporterResultLatch'
$members.FriendshipCookie += 'FindCookieTarget','ExecuteCookieRevival','FriendshipCookieCanBeUsed'
$members.Lifecycle = 'CoopSlotConnected','TryCoopPosition','GetCoopLife','IsCoopDown','SetLifePhase','LifeIsDown','CommitCoopRevival'
# Follow the same checkout as the literal manifest, including pre-holder trees.
$activeUnits = @()
if ($byLeaf.ContainsKey('EtgMultiplayerActiveEffectRetirementRules.cs')) {
    $activeUnits += $byLeaf.get_Item('EtgMultiplayerActiveEffectRetirementRules.cs')
}
foreach ($name in 'CombatHitScopeCore','CombatReplicationProgressCore','CoopRecoveryInteractionCore','SessionAdmissionTransitionsCore') {
    $activeUnits += $byLeaf.get_Item("EtgMultiplayer$name.cs")
}
$activeUnits += $byLeaf.get_Item('EtgMultiplayerActiveUseLedgerCore.cs')
$activeUnits += $byLeaf.get_Item('EtgMultiplayerActiveItemResendTraceCore.cs')
$stateFields = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($byLeaf.ContainsKey('EtgMultiplayerActiveEffectsState.cs')) {
    $activeUnits += $byLeaf.get_Item('EtgMultiplayerActiveEffectsState.cs')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source ActiveEffectsState),$cs5)
    $holder = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerActiveEffectsState'
    })
    if ($tree.GetRoot().ContainsDiagnostics -or $holder.Count -ne 1) { throw 'Invalid ActiveEffectsState' }
    foreach ($field in $holder[0].Members) {
        if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            foreach ($v in $field.Declaration.Variables) { [void]$stateFields.Add($v.Identifier.ValueText) }
        } elseif ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
            [void]$stateFields.Add($field.Identifier.ValueText)
        }
    }
    # These three private members no longer have plugin or holder facades.
    # Verify their exact new owners before treating the manifest entries as covered.
    $covered = [Collections.Generic.HashSet[string]]::new($stateFields,[StringComparer]::Ordinal)
    $ownerIndex = New-TestInputIndex -SourceFiles @($byLeaf.get_Item('EtgMultiplayerActiveEffectsState.cs'),$byLeaf.get_Item('EtgMultiplayerActiveUseLedgerCore.cs'))
    foreach ($id in 'ActiveUseLedgerCore.lastActiveItemRequestPacket',
        'EtgMultiplayerActiveEffectsState.DamageCreditLedgerCore.damageCreditNextSendAt',
        'EtgMultiplayerActiveEffectsState.DamageCreditLedgerCore.damageCreditSkipLogAt') {
        $null=Get-TestMember -Index $ownerIndex -Id "F:EtgMultiplayer.$id"
        [void]$covered.Add($id.Split('.')[-1])
    }
    $members.ActiveEffects = @($members.ActiveEffects | Where-Object { !$covered.Contains($_.TrimStart('?')) }) +
        @('activeEffectsState','DamageCreditDiagnostic','SummonedEntity')
}
# The file is a required, standalone compile input, not a selected plugin member.
$members.Remove('DrillRequestCore')
$activeUnits += Get-R18CoreUnit DrillRequestCore
$members.DrillParticipants = 'drillRequest'
if ($byLeaf.ContainsKey('EtgMultiplayerModLoggingShutdown.cs')) {
    $members.Mod = 'Magic','MaxPeers'
    $members.ModLoggingShutdown = 'verboseLogs'
}
$members.Remove('RadialSlowComposition')
$members.Combat += 'combatHitScope','HitTicket','PendingEnemyHit'
foreach ($name in 'RadialSlowComposition','ActiveEffectAuthority','ActiveEffectProtocol','ActiveEffectWorld',
    'CompatWireMap','CompatCatalogHello','CompatPickups') {
    $activeUnits += $byLeaf.get_Item("EtgMultiplayer$name.cs")
}
$activeUnits += Join-Path $PSScriptRoot '../../support/CompatConsumableTypes.cs'
$projection = Join-Path $PSScriptRoot '../Gameplay/test_r2_active_items_sync_stress.ps1'
$selection = @{}
foreach ($name in $members.Keys) { $selection["EtgMultiplayer$name.cs"] = $members[$name] }
$scratch = Join-Path $env:TEMP ('etgm-issue6-active-authority-'+[guid]::NewGuid().ToString('N'))
$build = Join-Path $scratch 'build'
$product = Join-Path $build 'active-item.ProductMembers.cs'
$null = New-Item -ItemType Directory -Path $build
try {
    Plain $build
    $null = & $projection -Source (Join-Path $repo 'src') -Out $product -Members $selection
    $spans = ReadText $product
} finally {
    Plain $build
    foreach ($file in $product,"$product.identity.json") {
        if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($build,$false)
    [IO.Directory]::Delete($scratch,$false)
}
# Replace only stub boundaries. Real life, host answer ledger, owner settlement,
# movement coroutine, profile table and both packet handlers are compiled above.
$stub = ReadText "$PSScriptRoot/../Gameplay/ActiveItemAuthorityTests.cs"
$stub = $stub.Substring(0,$stub.IndexOf('public static class ActiveItemAuthorityTest'))
# Inspect the same private captured bytes as before through a fixture-only observer.
$stub = $stub.Replace('return lastActiveItemRequestPacket;', 'return (byte[])typeof(ActiveUseLedgerCore).GetField("lastActiveItemRequestPacket", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(activeEffectsState.activeUseLedger);')
$stub = $stub -creplace 'pendingEscapeFrom = null;\s*pendingEscapeTo = null;', 'activeEffectsState.activeUseLedger.ClearEscape();'
$stub = $stub.Replace((Slice $stub 'private bool IsManagedActiveProfile(' 'private string RopeRefusalReason('),'')
$stub = $stub.Replace((Slice $stub 'private bool TryCoopPosition(' '// The world half of an escape'),'')
$stub = $stub.Replace('/*REVISION*/137','255').Replace('SendActiveItemUsed(slot, itemId','SendActiveItemUsed(new Peer{assignedSlot=slot}, itemId')
$stub = $stub.Replace('private sealed class Peer','internal sealed class Peer').Replace('private const string EnvironmentTableSpawn = "env-table";','')
$stub = $stub.Replace('private string TableId(FlippableCover cover) { return "table-" + cover.name; }','private static int TableId(FlippableCover cover) { return 1; }')
$stub = $stub.Replace('private void RunWithFriendlyGoopAuthor(', 'internal void RunWithFriendlyGoopAuthor(').Replace('private void StartCoroutine(', 'internal void StartCoroutine(')
$stub = $stub.Replace('public class SpawnObjectPlayerItem : PlayerItem','public class SpawnObjectPlayerItem : FixtureSummon')
$stub = $stub.Replace('public class CorpseExplodeActiveItem : PlayerItem {','public class CorpseExplodeActiveItem : PlayerItem { public GameObject ShieldForCrisisStoneSynergy; public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }')
$stub = $stub.Replace('EscapeSealedRoomStyle { TELEPORTER }','EscapeSealedRoomStyle { TELEPORTER, ESCAPE_SPIN }').Replace('HELLGEON, CATHEDRALGEON','HELLGEON, CATHEDRALGEON, RATGEON')
$stub = $stub.Replace('RoomCategory { NORMAL, REWARD }','RoomCategory { NORMAL, REWARD, BOSS }').Replace('public bool IsShop;', 'public bool IsShop, IsWildWestEntrance; public Transform hierarchyParent; public AIActor GetNearestEnemy(Vector2 at, out float distance) { distance = -1f; return null; }')
$stub = $stub.Replace('public class DungeonData','public class DungeonData : FixtureDungeonEntrance').Replace('public class PlayerController','public class PlayerController : FixturePlayerWorld')
$stub = $stub.Replace('public Transform parent;', 'public Transform parent; public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }')
$stub = $stub.Replace('public static int RoundToInt(float value)', 'public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); } public static int RoundToInt(float value)')
$stub = $stub.Replace('public int assignedSlot;', 'public int assignedSlot; public uint originBinding; public FixtureEnvironmentLedger environmentLedger;').Replace('Vector2 ignore)', 'Vector2 ignore, Action onComplete = null, bool ignoreQueues = false)')
$stub = $stub.Replace('private int applyingEffectSlot;', '').Replace('private string applyingEffectCause = "none";', '')
$stub = $stub.Replace('public bool consumable;', 'public bool consumable; public PlayerController LastOwner;')
$stub = $stub.Replace('public bool IsOrange;', 'public bool IsOrange,HealsBothPlayers,HasHealingSynergy,DoesRevive,ProvidesTemporaryDamageBuff;')
$stub = $stub.Replace('public float EffectRadius = 5f', 'public float EffectTime, EffectRadius = 5f')
$stub = $stub.Replace('public RoomHandler Room;', 'public RoomHandler Room; public bool hasPos,recoveryRequired; public float lastRx,lastPacketTime; public int floor; public Vector2 netPos;')
$stub = $stub.Replace('public enum EscapeSealedRoomStyle', 'public bool IsGhost,IsInCombat; public bool HasActiveBonusSynergy(CustomSynergyType t){return false;} public enum EscapeSealedRoomStyle')
$stub = $stub.Replace('public void FadeToColor(float duration, Color color, bool reverse) { }','public int flashes; public void FadeToColor(float duration, Color color, bool reverse) { flashes++; }')
$support = Slice (& $projection -EmitFixture) 'namespace HarmonyLib' '        private PlayerController LocalOwnerForActiveItem('
$support = $support.Replace('public EtgMultiplayer.SpeculativeRigidbody specRigidbody;', 'public EtgMultiplayer.SpeculativeRigidbody specRigidbody = new EtgMultiplayer.SpeculativeRigidbody();')
$support = $support.Replace('public bool CollideWithTileMap;', 'public bool CollideWithTileMap,fail; public Vector2 GetUnitCenter(ColliderType t){if(fail)throw new InvalidOperationException("read");return Vector2.zero;}')
$active = @(
    'using System.Runtime.InteropServices; using Mod=EtgMultiplayer.EtgMultiplayerPlugin;'
    $stub
    $support
    '} }'
@'
public enum CustomSynergyType { DOUBLE_TELEPORTERS }
public enum ColliderType { HitBox }
public sealed class PunchoutGunController {}
internal sealed class KillSynergyCollision {}
namespace EtgMultiplayer {
'@
    Slice (Source HeroSacrifice) 'internal enum CoopRevivalKind' 'public partial class EtgMultiplayerPlugin'
    'public partial class EtgMultiplayerPlugin {'
    R18Member RecoveryCompletion EtgMultiplayerPlugin coopRecoveryInteraction
    Slice (Source Lifecycle) 'private const byte LifePhaseAlive' 'private sealed class RescueChannel'
    & (Join-Path $PSScriptRoot 'test_v8_r3_client_recovery_gate.ps1') -ProjectionOnly
    # Keep the product members outside the fixture-only qualification pass.
    $meter
@'
    const int PacketSize=24,PeerTimeout=10;
    int myFloor=1;bool localDowned,settlementPending,settlementFinalized;
    PlayerController cookieRevivingPlayer,heroSacrificePlayer,bossRevivingPlayer;
    class PlayerVitals {public int flags; public Vector2 hitboxOffset;}
    readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    class PlayerRunStats {public int revives,revision;}
    readonly PlayerRunStats[] stats={new PlayerRunStats(),new PlayerRunStats(),new PlayerRunStats(),new PlayerRunStats()};
    readonly CombatReplicationProgressCore combatProgress=new CombatReplicationProgressCore();
    int broadcasts;
    PlayerRunStats GetRunStats(int slot){return stats[slot];}
    Guid ParticipantForSlot(int slot){return Guid.Empty;}
    bool LocalVitalsReady(){return true;}
    void ApplyLocalCoopRevival(){throw new Exception("not local");}
    Action onBroadcast;
    void BroadcastCoopLife(){broadcasts++; if(onBroadcast!=null)onBroadcast();}
    uint localOriginBinding=9,clientHostResumeCompletedEpoch,clientRecoveryCompletedEpoch;
    readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();
    bool clientTeamEntryGranted {get{return sessionAdmission.ClientTeamEntryGranted;}}
    bool clientHostResumeRequired {get{return coopRecoveryInteraction.HostResumeRequired;}}
    class ClientRecoveryJournal {} class ClientRecoveryHandshake {}
    Guid wire=Guid.NewGuid();
    Guid ReadParticipantId(byte[] p,int offset){var b=new byte[16];Buffer.BlockCopy(p,offset,b,0,16);return new Guid(b);}
    bool AcceptWireSession(Guid id){bool changed=id!=wire;wire=id;return changed;}
    void ResetRatMazeRecoveryBaseline(){} void EnsureBlankRequestNamespace(){} void RotateLocalIncarnation(string s){}
    void ClearStatusCrystals(){} void ResetRemotePoseState(string s){} void BeginRecoveryBarrier(string s,int n){}
    void Assign(uint binding,byte recovery){
        var data=new byte[48]; data[5]=mySlot;data[6]=recovery;
        wire.ToByteArray().CopyTo(data,24); BitConverter.GetBytes(binding).CopyTo(data,40);
'@
    Slice (Source Session) 'bool firstSlotAssignment = mySlot == 0;' 'if (mySlot != data[5])'
@'
    }
    static Mod Client(byte slot){
        var c=new Mod(); c.TestConfigureClient(slot); Instance=c;
        return c;
    }
    static Mod Host(){
        var h=new Mod();h.TestConfigureHost(1,"10000001-1111-1111-1111-111111111111");h.hostFloorCounter=1;
        for(int s=1;s<=3;s++){
            var peer=new Peer{assignedSlot=s,incarnationId=Guid.NewGuid(),hasPos=true,floor=1,netPos=new Vector2(s,0)};
            h.peers[new PeerHandle(s+6)]=peer;h.remotePlayers[s]=peer;
        }
        return h;
    }
    CoopLife Down(int slot){
        var life=GetCoopLife(slot);life.deaths++;SetLifePhase(life,LifePhaseDowned,LifeReasonLethal);return life;
    }
    byte[] Spend(HealPlayerItem item,bool destroyed){
        Instance=this;var p=GameManager.Instance.PrimaryPlayer;p.activeItems.Add(item);
        Check(!ActiveItemHealPrefix(item,p),"cookie submitted");
        item.numberOfUses--;item.CurrentRoomCooldown=3;item.CurrentDamageCooldown=50;
        if(destroyed)p.activeItems.Remove(item);
        ActiveItemUsePostfix(item,destroyed);
        byte[] captured=TestLastRequestBytes, sent=TestSentRequestPacket(TestSentRequests-1);
        Check(captured.Length==28 && captured[24]==ActiveProfileRevive,"profile and wire length");
        Check(sent!=null && sent.Length==captured.Length,"request reached transport");
        for(int i=0;i<sent.Length;i++)Check(sent[i]==captured[i],"capture disagrees with transmitted request");
        // The ledger reuses its diagnostic buffer for the next receipt. Replay the original datagram.
        return sent;
    }
    static void Race(){
        GameManager.Instance=new GameManager{PrimaryPlayer=new PlayerController()};
        var p=GameManager.Instance.PrimaryPlayer;var h=Host();var target=h.Down(3);
        var a=Client(1);var b=Client(2);var one=new HealPlayerItem{PickupObjectId=412};var two=new HealPlayerItem{PickupObjectId=412};
        PickupObjectDatabase.Items[412]=new HealPlayerItem{PickupObjectId=412};
        foreach(var c in new Mod[]{a,b}){
            Instance=c;c.remotePlayers[3]=new Peer{assignedSlot=3,floor=1,hasPos=true};c.Down(3);
            bool can=false;
            Check(!FriendshipCookieCanBeUsed(c==a?one:two,p,ref can) && can,"both clients see a valid target");
        }
        var reqA=a.Spend(one,false);var reqB=b.Spend(two,true);
        h.onBroadcast=delegate {
            Check(!target.downed && target.revivedDeaths==1,"commit before publish");
            h.onBroadcast=null;h.TestHostRequestFrom(8,reqB);
        };
        h.TestHostRequestFrom(7,reqA);
        var lost=h.TestAnswerAt(0);var won=h.TestAnswerAt(1);
        Console.WriteLine("race accepted={0} executed={1} loserReason={2} unknown={3}",h.activeItemUseAccepted,h.activeItemUseExecuted,lost[6],h.TestUnknown);
        Check(won[25]==1 && won[5]==1 && lost[25]==2 && lost[5]==0 && lost[6]==ActiveItemReasonProfile,"second cookie explicitly refused");
        Check(h.activeItemUseAccepted==1 && h.activeItemUseRejected==1 && h.TestUnknown==0 && h.activeItemNextAllowed.Count==1,"no acceptance/rate charge");
        Check(h.stats[1].revives==1 && h.stats[2].revives==0 && h.broadcasts==1,"only one revival");
        h.Down(3);h.TestHostRequestFrom(8,reqB);
        Check(target.downed && ReferenceEquals(h.TestAnswerAt(2),lost),"duplicate replays rejection despite new death");
        a.TestReceiveWithoutAdvancing(won);b.TestReceiveWithoutAdvancing(lost);
        Check(a.sentReceipts[0][6]==1 && b.sentReceipts[0][6]==3 && a.TestPendingCount+b.TestPendingCount==0,"owner receipts");
        Check(one.numberOfUses==0 && p.activeItems.Count==2 && p.activeItems[1].numberOfUses==1,"loser re-equipped");
        p.activeItems[1].numberOfUses=0;b.TestReceiveWithoutAdvancing(lost);
        Check(p.activeItems.Count==2 && p.activeItems[1].numberOfUses==0 && b.sentReceipts.Count==2,"re-ACK without duplicate refund");
        h.TestHostRequestFrom(8,b.sentReceipts[1]); h.TestHostRequestFrom(7,a.sentReceipts[0]);
        Check(h.TestConfirmed==2,"host settles winner and loser");
        Instance=b;var next=(byte[])reqB.Clone();BitConverter.GetBytes(2u).CopyTo(next,12);
        h.TestHostRequestFrom(8,next);
        Check(!target.downed && target.revivedDeaths==2 && h.stats[2].revives==1 && h.broadcasts==2,"fresh request can use refund immediately");
    }
    static void Refusals(){
        for(int k=0;k<=7;k++){
            GameManager.Instance=new GameManager{PrimaryPlayer=new PlayerController()};
            var h=Host();var c=Client(1);var item=new HealPlayerItem{PickupObjectId=412};
            var life=h.Down(3);var req=c.Spend(item,false);
            if(k==0)h.Down(1);
            if(k==1)h.remotePlayers[3].floor++;
            if(k==2)life.reason=LifeReasonMidRunWait;
            if(k==3)h.settlementPending=true;
            if(k==4)h.settlementFinalized=true;
            if(k==5){h.Down(0);GameManager.Instance.PrimaryPlayer.specRigidbody.fail=true;}
            if(k==6)h.remotePlayers[1].floor++;
            if(k==7)h.onBroadcast=delegate {throw new Exception("failed after commit");};
            h.TestHostRequest(req);var answer=h.TestAnswerAt(0);c.TestReceiveWithoutAdvancing(answer);
            if(k<7){
                byte expected=k==6?ActiveItemReasonAbsentUser:ActiveItemReasonProfile;
                Check(life.downed && answer[6]==expected && h.activeItemUseAccepted==0 && h.broadcasts==0,"provably pre-effect "+k);
                Check(item.numberOfUses==1 && item.CurrentRoomCooldown==0 && item.CurrentDamageCooldown==0 && c.sentReceipts[0][6]==3,"restored cooldown and charge");
            }else{
                Check(!life.downed && h.activeItemUseAccepted==1 && answer[6]==ActiveItemReasonIndeterminate && h.TestUnknown==1 && c.sentReceipts[0][6]==2 && item.numberOfUses==0,"post-commit throw stays spent");
                h.TestHostRequest(req);Check(h.broadcasts==1 && ReferenceEquals(h.TestAnswerAt(1),answer),"unknown replay");
            }
        }
    }
    void Movement(){
        Instance=this;var p=new PlayerController();GameManager.Instance=new GameManager{PrimaryPlayer=p};
        GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler());
        var item=new TeleporterPrototypeItem{PickupObjectId=45,LastOwner=p};PickupObjectDatabase.Items[45]=item;
        PickupObjectDatabase.Items[46]=new EscapeRopeItem{PickupObjectId=46};
        Check(TestBuildAnswer(1,46,2,ActiveProfileEscapeRope,Vector2.zero,1,0)==null,"unmapped pickup cannot produce an answer");
        var rope=new EscapeRopeItem{PickupObjectId=453};PickupObjectDatabase.Items[rope.PickupObjectId]=rope;
        byte[] room=null,flash=null;
        for(int n=0;n<2;n++){
            uint move=(uint)(2*n+1);
            if(n!=0){
                Assign(10,0);
                TestReceiveWithoutAdvancing(room); TestReceiveWithoutAdvancing(flash);
                Check(activeItemRestoredOrdinal==2 && p.teleports==2 && Pixelator.Instance.flashes==1
                    && sentReceipts.Count==4 && BitConverter.ToUInt32(sentReceipts[3],12)==1,"rebind re-ACKs without replaying movement");
            }
            int receipts=sentReceipts.Count;
            room=TestBuildAnswer(1,45,move,ActiveProfileEscape,Vector2.zero,1,0);
            flash=(byte[])room.Clone();flash[27]=TeleporterFlash;
            var pull=TestBuildAnswer(1,rope.PickupObjectId,move+1,ActiveProfileEscapeRope,Vector2.zero,1,0);
            Check(pull!=null && BitConverter.ToInt32(pull,8)==rope.PickupObjectId,"mapped rope answer");
            Check(activeItemUseOrdinal==move-1 && teleporterUses.Count==0,"same-wire rebind preserves ordinal");
            Check(!ActiveItemEscapePrefix(item,p) && activeItemUseOrdinal==move,"teleporter request ordinal");
            ActiveItemUsePostfix(item,false);
            p.PauseMovement=true; TestReceiveWithoutAdvancing(flash); TestReceiveWithoutAdvancing(room);
            Assign(localOriginBinding,0); TestReceiveWithoutAdvancing(room); TestReceiveWithoutAdvancing(flash);
            TestAdvanceCoroutines(1.6f);
            Console.WriteLine("binding={0} movement={1} flashes={2}",localOriginBinding,teleporterUses[move].Movement!=null,Pixelator.Instance.flashes);
            Check(teleporterUses[move].Movement!=null && !teleporterUses[move].Moved && sentReceipts.Count==receipts,"no premature movement receipt");
            Check(Pixelator.Instance.flashes==n+1,"one flash per binding");
            p.PauseMovement=false;TestAdvanceCoroutines(.1f);
            Check(teleporterUses.Count==0 && p.teleports==2*n+1 && sentReceipts.Count==receipts+1 && sentReceipts[receipts][6]==1,"one move then receipt");
            Check(TestSubmit(rope,ActiveProfileEscapeRope,Vector2.zero)==move+1,"rope ordinal");
            ActiveItemUsePostfix(rope,false);TestReceiveWithoutAdvancing(pull);TestReceiveWithoutAdvancing(pull);
            Check(p.teleports==2*n+2 && sentReceipts.Count==receipts+3,"rope once plus re-ACK");
        }
        Assign(11,1);Check(clientRecoveryRequired && activeItemUseOrdinal==4 && activeItemRestoredOrdinal==4,"recovery keeps ordinal");
        RestoreActiveItemOrdinal(8);TestReceiveWithoutAdvancing(room);TestReceiveWithoutAdvancing(flash);
        Check(p.teleports==4 && Pixelator.Instance.flashes==2 && activeItemRestoredOrdinal==8,"restored answers stay inert");
        ClearActiveItemState();
        Check(activeItemEscapeAppliedKeys.Count+activeItemRopeAppliedKeys.Count+teleporterFlashApplied.Count==0,"world reset");
        ClearLocalActiveItemBinding(1,1,true);
        Check(activeItemUseOrdinal==8 && activeItemRestoredOrdinal==8,"recovery preserves reservation across wire change");
        clientRecoveryGate.ClearRequirement();
        ClearLocalActiveItemBinding(1,1,true);
        Check(activeItemUseOrdinal==0 && activeItemRestoredOrdinal==0,"new wire starts ordinal namespace");
    }
    static void SlotChange(){
        var c=Client(1);ulong first=ActiveItemHealKey(1,1);ulong other=ActiveItemHealKey(3,1);
        var chest=new Chest();var drill=new PaydayDrillItem();var second=new Mod();
        c.drillRequest.SelectChest(chest);c.drillRequest.BeginRemoteInvoke(drill);
        second.drillRequest.Clear();
        Check(c.drillRequest.RequestChest==chest && c.drillRequest.MatchesRemote(drill)
            && second.drillRequest.RequestChest==null && !second.drillRequest.MatchesRemote(drill),"drill request belongs to this session");
        c.drillRequest.Clear();
        Check(c.drillRequest.RequestChest==null && !c.drillRequest.MatchesRemote(drill),"drill request retired");
        c.activeItemHealAppliedKeys.Add(other);c.activeItemEscapeAppliedKeys.Add(first);
        c.activeItemRopeAppliedKeys.Add(first);c.teleporterFlashApplied.Add(first);
        c.ClearActiveItemSlotReceipts(3);
        Check(c.activeItemHealAppliedKeys.Count==0 && c.activeItemEscapeAppliedKeys.Count==1
            && c.activeItemRopeAppliedKeys.Count==1 && c.teleporterFlashApplied.Count==1,"remote retirement preserves owner keys");
        c.activeItemHealAppliedKeys.Add(other);
        c.ClearLocalActiveItemBinding(1,2,false,true);
        Check(c.activeItemHealAppliedKeys.Contains(other) && c.activeItemEscapeAppliedKeys.Count==0
            && c.activeItemRopeAppliedKeys.Count==0 && c.teleporterFlashApplied.Count==0,"seat change preserves foreign heals");
    }
    static void Warm(){
        var c=Client(1);var h=Host();var life=h.Down(3);
        Measure("cookie target selection + declined duplicate",delegate(int i){
            life.downed=true;
            if(h.FindCookieTarget(Vector2.zero,1)!=3)throw new Exception("target");
            life.downed=false;
            if(h.ExecuteCookieRevival(Vector2.zero,2))throw new Exception("no target");
        });
        Measure("local rebind + populated movement dedupe",delegate(int i){
            ulong key=ActiveItemHealKey(1,1);c.activeEffectsState.activeUseLedger.RestoreOrdinal(1);
            c.activeItemEscapeAppliedKeys.Add(key);c.activeItemRopeAppliedKeys.Add(key);c.teleporterFlashApplied.Add(key);
            if(!c.ApplyEscapeOnThisProcess(null,Vector2.zero,1,1,TeleporterRoom)
                || !c.ApplyEscapeRopeOnThisProcess(Vector2.zero,1,1))throw new Exception("dedupe");
            c.ClearLocalActiveItemBinding(1,1,true,true);
            if(c.activeItemUseOrdinal!=0 || c.activeItemEscapeAppliedKeys.Count+c.activeItemRopeAppliedKeys.Count+c.teleporterFlashApplied.Count!=0)
                throw new Exception("rebind");
        });
    }
    public static int Main(){
        int failures=0;
        foreach(var action in new Action[]{Race,Refusals,Client(1).Movement,SlotChange,Warm}){
            try{action();}catch(Exception e){failures++;Console.Error.WriteLine(e);}
        }
        Console.WriteLine("R18A active checks={0} failures={1}",checks,failures);
        return failures==0?0:1;
    }
}}
'@
) -join [Environment]::NewLine
if ($stateFields.Count) {
    $opts = $cs5.WithPreprocessorSymbols($defines)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($active,$opts)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "R18A fixture syntax: $($tree.GetDiagnostics())" }
    $copy = [Text.StringBuilder]::new($active)
    $positions = [Collections.Generic.List[int]]::new()
    foreach ($type in $tree.GetRoot().Members.Members) {
        if ($type -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $type.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { continue }
        foreach ($id in $type.DescendantNodes()) {
            if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
                !$stateFields.Contains($id.Identifier.ValueText)) { continue }
            if ($id.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $id.Parent.Name -eq $id -and $id.Parent.Expression.ToString() -cmatch '(^|\.)activeEffectsState$') { continue }
            $positions.Add($id.SpanStart)
        }
    }
    for ($i=$positions.Count-1; $i -ge 0; $i--) { [void]$copy.Insert($positions[$i],'activeEffectsState.') }
    $active = $copy.ToString()
}
$active += [Environment]::NewLine + $spans.Substring($spans.IndexOf('namespace EtgMultiplayer'))
if (!$OwnerMatrix) {
    Probe Active $active $activeUnits
} else {
    # Reuse the full fixtures, with their normal defines and Framework references.
    # Only the enclosing declaration and accessibility change in the alternate tree.
    $opts = $cs5.WithPreprocessorSymbols($defines)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\$dll")
    })
    $release = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('ConsoleApplication').WithOptimizationLevel('Release')
    function Get-R18Images($name,$fixture,$files) {
        $corePath = $byLeaf.get_Item("EtgMultiplayer$name.cs")
        if (@($files | Where-Object { $_ -eq $corePath }).Count -ne 1) { throw "R18 $name input multiplicity" }
        $src = ReadText $corePath
        $node = Get-R18Core $name $src
        $nested = $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]
        $outer = if ($nested) { $node.Parent } else { $node }
        $token = @($node.Modifiers | Where-Object { $_.ValueText -in 'private','internal' })[0]
        $to = if ($nested) { 'internal' } else { 'private' }
        $decl = $node.ToString().Remove($token.SpanStart-$node.SpanStart,$token.Span.Length).Insert($token.SpanStart-$node.SpanStart,$to)
        if (!$nested) { $decl = "public partial class EtgMultiplayerPlugin { $decl }" }
        $alt = $src.Remove($outer.SpanStart,$outer.Span.Length).Insert($outer.SpanStart,$decl)
        $layouts = if ($nested) { $src,$alt } else { $alt,$src }

        # Each control must fail at precisely the intended gate, before compilation.
        foreach ($case in @(
            @{text='namespace EtgMultiplayer {}'; reason='count=0'}
            @{text=$layouts[0]+$layouts[1]; reason='count=2'}
            @{text="namespace EtgMultiplayer { class Other { private sealed class $name {} } }"; reason='owner'}
            @{text="namespace Wrong { namespace EtgMultiplayer { internal sealed class $name {} } }"; reason='owner'}
            @{text="namespace EtgMultiplayer { public sealed class $name {} }"; reason='owner'}
        )) {
            try { $null = Get-R18Core $name $case.text } catch {
                if ($_.Exception.Message -cne "R18 $name $($case.reason)") { throw }; continue
            }
            throw "R18 $name accepted invalid layout: $($case.reason)"
        }

        $common = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture,$opts)
            foreach ($file in $files) { if ($file -ne $corePath) {
                [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadText $file),$opts,$file)
            } })
        $images = @{}
        for ($i=0;$i -lt 2;$i++) {
            $null = Get-R18Core $name $layouts[$i]
            $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]($common + [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($layouts[$i],$opts,$corePath))
            $assembly = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("$name$i",$trees,$refs,$release)
            $stream = [IO.MemoryStream]::new()
            try {
                $result = $assembly.Emit($stream)
                if ($name -ceq 'IdentityRosterCore' -and !$nested -and $i -eq 0) {
                    $errors = @($result.Diagnostics | Where-Object Severity -eq 'Error')
                    if (!$errors) { throw 'Private plugin roster unexpectedly visible to identity admission' }
                    foreach ($errorItem in $errors) {
                        $location = $errorItem.Location
                        if ($errorItem.Id -cne 'CS0246' -or $location.SourceTree.FilePath -ne $byLeaf.get_Item('EtgMultiplayerIdentityAnnouncements.cs') -or
                            $location.SourceTree.GetText([Threading.CancellationToken]::None).ToString($location.SourceSpan) -cne $name) { throw $errorItem.ToString() }
                    }
                    Write-Host 'R18A negative: private plugin roster unavailable to identity admission (CS0246)'
                    continue
                }
                if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
                $images[$i] = $stream.ToArray()
            } finally { $stream.Dispose() }
        }
        $images
    }
    $identity = Get-R18Images IdentityRosterCore $world $units
    $drill = Get-R18Images DrillRequestCore $active $activeUnits
    $label = 'nested','namespace'
    foreach ($i in $identity.Keys) { foreach ($d in $drill.Keys) {
        # Fresh assemblies isolate static fixture state for every pair.
        if ([Reflection.Assembly]::Load($identity[$i]).EntryPoint.Invoke($null,$null) -ne 0 -or
            [Reflection.Assembly]::Load($drill[$d]).EntryPoint.Invoke($null,$null) -ne 0) { throw "R18 pair $i/$d failed" }
        "R18A owner pair PASS identity=$($label[$i]) drill=$($label[$d])"
    } }
    "R18A owner matrix PASS pairs=$($identity.Count*$drill.Count) declarationNegatives=10"
}
Write-Output 'R18A PASS failures=0 iterations=8192 allocatedBytes=0 nativeUnityExecution=false network=false'
