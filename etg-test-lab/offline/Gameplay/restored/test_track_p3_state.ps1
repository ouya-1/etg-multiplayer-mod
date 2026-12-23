#requires -Version 7
# P3: compare every member against the frozen pre-move tree, including reset branches.
param([switch]$BossProjectionOnly)

# P3 and V8 C3 compare complete historical Bosses methods/consumers. Reverse only
# these two verified, later owner moves. Both the live call sites and the bodies
# they dispatch to are checked; a historical file is never used as the live input.
function Get-PrePhase2BossSource([string]$source,[string]$repo,[object]$options) {
    function MembersOf($text,$type) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
        $n = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
        })
        if ($n.Count -ne 1) { throw "Boss projection: expected one $type" }
        $n[0].Members
    }
    $live = @(MembersOf $source 'EtgMultiplayerPlugin' | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    if (@($live.Declaration.Variables).Count -ne 46) { throw 'Bosses: expected 46 live direct fields' }

    $view = [IO.File]::ReadAllText((Join-Path $repo 'src/Gameplay/Combat/EtgMultiplayerBossRoomViewLeaseCore.cs'))
    $replica = [IO.File]::ReadAllText((Join-Path $repo 'src/Presentation/EtgMultiplayerReplicaParts.cs'))
    $viewMembers = @(MembersOf $view BossRoomViewLeaseCore | ForEach-Object { $_.DescendantTokens().Text -join '' })
    foreach ($signature in @(
        'privateboolhostBossPitTilesBlocked;', 'privateIntVector2hostBossPitTilesRoom;', 'privateboolbossCombatViewLeaseApplied;',
        'privateMinimapbossIntroMinimap;', 'privateboolbossSavedPreventMinimap;',
        'internalboolPitTilesBlocked{get{returnhostBossPitTilesBlocked;}}',
        'internalIntVector2PitTilesRoom{get{returnhostBossPitTilesRoom;}}',
        'internalboolCombatViewApplied{get{returnbossCombatViewLeaseApplied;}}',
        'internalvoidUnblockPitTiles(){hostBossPitTilesBlocked=false;}',
        'internalvoidClearBossPitTiles(){UnblockPitTiles();hostBossPitTilesRoom=IntVector2.Zero;}',
        'internalboolTryAcquireCombatView(){if(bossCombatViewLeaseApplied)returnfalse;bossCombatViewLeaseApplied=true;returntrue;}',
        'internalboolTryReleaseCombatView(){if(!bossCombatViewLeaseApplied)returnfalse;ResetCombatView();returntrue;}',
        'internalvoidResetCombatView(){bossCombatViewLeaseApplied=false;}',
        'internalvoidBeginIntroMinimap(Minimapminimap){bossIntroMinimap=minimap;if(bossIntroMinimap==null)return;bossSavedPreventMinimap=bossIntroMinimap.TemporarilyPreventMinimap;bossIntroMinimap.ToggleMinimap(false);bossIntroMinimap.TemporarilyPreventMinimap=true;}',
        'privatevoidRestoreIntroMinimapFlag(){bossIntroMinimap.TemporarilyPreventMinimap=bossSavedPreventMinimap;}',
        'internalvoidEndIntroMinimap(){if(bossIntroMinimap!=null)RestoreIntroMinimapFlag();bossIntroMinimap=null;}'
    )) { if ($signature -cnotin $viewMembers) { throw "Room-view owner changed: $signature" } }
    $cadenceOwner = @(MembersOf $replica EtgMultiplayerPlugin | Where-Object {
        $_.ToString() -ceq 'private readonly BossReplicaPartSendCadenceCore bossReplicaPartCadence = new BossReplicaPartSendCadenceCore();'
    })
    $cadence = @(MembersOf $replica BossReplicaPartSendCadenceCore | ForEach-Object { $_.DescendantTokens().Text -join '' })
    if ($cadenceOwner.Count -ne 1 -or $cadence.Count -ne 3 -or
        'privatefloatbossPartsSendTimer;' -cnotin $cadence -or
        'publicvoidReset(){bossPartsSendTimer=0f;}' -cnotin $cadence -or
        'publicboolAdvanceIfDue(floatdt){bossPartsSendTimer-=dt;if(bossPartsSendTimer<=0f){bossPartsSendTimer=0.05f;returntrue;}returnfalse;}' -cnotin $cadence) {
        throw 'Replica cadence fields or commands changed'
    }

    $source = $source.Replace([string][char]13,'')
    $moves = @(
        @('        private readonly BossRoomViewLeaseCore bossRoomViewLease = new BossRoomViewLeaseCore();
        private bool bossCombatViewLeaseApplied { get { return bossRoomViewLease.CombatViewApplied; } }',
          '        private bool hostBossPitTilesBlocked;
        private IntVector2 hostBossPitTilesRoom;
        private bool bossCombatViewLeaseApplied;'),
        @('        private RoomHandler bossPitTilesAppliedRoom;',
          '        private RoomHandler bossPitTilesAppliedRoom;
        private Minimap bossIntroMinimap;
        private bool bossSavedPreventMinimap;'),
        @('            if (!HasLiveBosses)
            {
                bossSendTimer = 0f;
                bossReplicaPartCadence.Reset();
            }',
          '            if (!HasLiveBosses) bossPartsSendTimer = bossSendTimer = 0f;'),
        @('            bossSendTimer = 0f;
            bossReplicaPartCadence.Reset();',
          '            bossPartsSendTimer = bossSendTimer = 0f;'),
        @('            if (bossRoomViewLease.PitTilesBlocked)',
          '            if (hostBossPitTilesBlocked)'),
        @('                    if (frames[i].room == bossRoomViewLease.PitTilesRoom)',
          '                    if (frames[i].room == hostBossPitTilesRoom)'),
        @('                if (bossReplicaPartCadence.AdvanceIfDue(dt))
                {',
          '                bossPartsSendTimer -= dt;
                if (bossPartsSendTimer <= 0f)
                {
                    bossPartsSendTimer = 0.05f;'),
        @('            bossRoomViewLease.BeginIntroMinimap(Minimap.Instance);',
          '            bossIntroMinimap = Minimap.Instance;
            if (bossIntroMinimap != null)
            {
                bossSavedPreventMinimap = bossIntroMinimap.TemporarilyPreventMinimap;
                bossIntroMinimap.ToggleMinimap(false);
                bossIntroMinimap.TemporarilyPreventMinimap = true;
            }'),
        @('            bossRoomViewLease.EndIntroMinimap();',
          '            if (bossIntroMinimap != null)
                bossIntroMinimap.TemporarilyPreventMinimap = bossSavedPreventMinimap;
            bossIntroMinimap = null;'),
        @('            bossRoomViewLease.ClearBossPitTiles();',
          '            hostBossPitTilesBlocked = false;
            hostBossPitTilesRoom = IntVector2.Zero;'),
        @('                if (bossRoomViewLease.TryAcquireCombatView())
                {',
          '                if (!bossCombatViewLeaseApplied)
                {
                    bossCombatViewLeaseApplied = true;'),
        @('            if (!bossRoomViewLease.TryReleaseCombatView()) return;',
          '            if (!bossCombatViewLeaseApplied) return;
            bossCombatViewLeaseApplied = false;')
    )
    foreach ($pair in $moves) {
        $needle = $pair[0].Replace([string][char]13,'')
        $at = $source.IndexOf($needle,[StringComparison]::Ordinal)
        if ($at -lt 0 -or $source.IndexOf($needle,$at+1,[StringComparison]::Ordinal) -ge 0) { throw "Missing or ambiguous Phase 2 boss anchor: $needle" }
        $source = $source.Replace($needle,$pair[1].Replace([string][char]13,''))
    }
    $source
}
# C3's lease must be a single namespace-level helper, never a nested plugin type.
function Get-MeduziIntroLease([string]$source,[object]$options) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $members = $tree.GetRoot().Members
    $ns = $members[0]
    if ($members.Count -ne 1 -or $ns -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
        $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1) { throw 'C3 namespace' }
    $core = $ns.Members[0]
    if ($core -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
        $core.Identifier.ValueText -cne 'MeduziIntroCore' -or $core.Modifiers.ToString() -cne 'internal sealed') {
        throw 'C3 namespace-level lease'
    }
    $core
}
if ($BossProjectionOnly) { return }
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path "$PSHOME/$dll.dll" }
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Plugin($s) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Fields($type) {
    $map = @{}
    foreach ($m in $type.Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
            foreach ($v in $m.Declaration.Variables) {
                $map.Add($v.Identifier.ValueText, $m.Declaration.Type.ToString() + ' ' + $v.ToString())
            }
        }
    }
    $map
}
# Compare the two removed operations against the live wire, not a copy of its validator.
function Test-P3StatusWire($legacy,$candidate) {
    $movedNames='ValidEnemyStatusPacket','ValidEnemyStatusPacketSlice'
    $removed=@($legacy.Members | Where-Object {$_.Identifier.ValueText -cin $movedNames})
    if($removed.Count -ne 2 -or $removed[0].Identifier.ValueText -cne $movedNames[0] -or
       $removed[1].Identifier.ValueText -cne $movedNames[1] -or
       @($candidate.Members | Where-Object {$_.Identifier.ValueText -cin $movedNames}).Count) { throw 'P3 status validator ownership' }
    $constants=@($legacy.Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -cin 'MsgEnemyStatus','EnemyStatusRecordSize'})
    $units=foreach($name in 'PacketSlice','Protocol','ReliableStream','EnemyStatusWire') {
        $source=[IO.File]::ReadAllText((Join-Path $root "src/Networking/EtgMultiplayer$name.cs"))
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
        if ($tree.GetRoot().ContainsDiagnostics) {throw "P3 wire fixture syntax: $name"}
        $tree.GetRoot().Members[0].ToString()
    }
    $probe=@"
using System; using System.Collections.Generic; using System.Text;
$($units -join [Environment]::NewLine)
namespace EtgMultiplayer {
public static class P3WireProbe {
    const byte ProtocolRevision=WireProtocol.Revision;
    $($constants -join [Environment]::NewLine)
    $($removed -join [Environment]::NewLine)
    static int checks;
    static void Compare(byte[] b) {
        byte[] padded=new byte[b.Length+8]; Array.Copy(b,0,padded,3,b.Length);
        var s=new PacketSlice(padded,3,b.Length);
        bool old=ValidEnemyStatusPacket(b);
        if(old!=ValidEnemyStatusPacketSlice(s) || old!=EnemyStatusWire.Validate(new PacketSlice(b)) ||
            old!=EnemyStatusWire.Validate(s))throw new Exception("P3 status differential "+b.Length);
        checks++;
    }
    public static int Run() {
        for(int n=0;n<8;n++)Compare(new byte[n]);
        foreach(int count in new int[]{0,1,59,60,61,68}){
            byte[] b=new byte[8+count*17]; Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),b,4);
            b[4]=0x8b;b[5]=239;b[6]=(byte)count;b[7]=ProtocolRevision;Compare(b);
            foreach(int k in new int[]{0,4,6,7}){b[k]^=1;Compare(b);b[k]^=1;}
            if(count>0){
                b[b.Length-1]=2;Compare(b);b[b.Length-1]=3;Compare(b);b[b.Length-1]=0;
                Array.Copy(BitConverter.GetBytes(-2),0,b,b.Length-5,4);Compare(b);
                Array.Copy(BitConverter.GetBytes(-1),0,b,b.Length-5,4);Compare(b);
            }
            Array.Resize(ref b,b.Length-1);Compare(b);Array.Resize(ref b,b.Length+2);Compare(b);
        }
        return checks;
    }
}}
"@
    Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5','/warn:0'
    "P3 0x8B frozen whole/slice vs current wire: $([EtgMultiplayer.P3WireProbe]::Run()) differential cases"
}
$members = @()
foreach ($case in @(@('EnemyStatus',19,7,35,'ResetEnemyStatusState'),@('MimicBeam',25,9,49,'ClearMimicBeams'),@('Bosses',79,52,69,'ClearBossState'))) {
    $unit,$before,$after,$size,$reset = $case
    $type = $unit + 'State'
    $field = $type.Substring(0,1).ToLowerInvariant() + $type.Substring(1)
    $path = "src/Gameplay/Combat/EtgMultiplayer$unit.cs"
    $old = git --no-lazy-fetch -C $root show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
    if ($LASTEXITCODE) { throw "Missing P3 baseline $path" }
    $a = Plugin ($old -join "`n")
    $liveSource = (Get-Content -LiteralPath "$root/$path") -join "`n"
    if ($unit -ceq 'Bosses') { $liveSource = Get-PrePhase2BossSource $liveSource $root $opt }
    $b = Plugin $liveSource
    if ($unit -ceq 'EnemyStatus') {Test-P3StatusWire $a $b}
    $left = Fields $a
    $right = Fields $b
    if ($unit -ceq 'Bosses') {
        # Reverse V8 C3 only after checking the physical owner and all three slots.
        $intro = @($b.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'meduziIntroCore' })
        if ($right.Count -ne 50 -or $intro.Count -ne 1 -or
            $intro[0].ToString() -cne 'private readonly MeduziIntroCore meduziIntroCore = new MeduziIntroCore();') { throw 'C3 owner' }
        $c3 = Get-MeduziIntroLease (Get-Content -Raw "$root/src/Gameplay/Combat/EtgMultiplayerMeduziIntroCore.cs") $opt
        $slots = Fields $c3
        if ($slots.Count -ne 3 -or $slots.started -cne 'bool started' -or $slots.actor -cne 'AIActor actor' -or
            $slots.id -cne 'int id') { throw 'C3 slots' }
        $right.Remove('meduziIntroCore')
        $right.Add('clientMeduziIntroStarted','bool clientMeduziIntroStarted')
        $right.Add('clientMeduziIntroActor','AIActor clientMeduziIntroActor')
        $right.Add('clientMeduziIntroId','int clientMeduziIntroId')
    }
    $box = $b.Members | Where-Object { $_.Identifier.ValueText -ceq $type }
    $owner = $b.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $field }
    $nested = Fields $box
    if ($left.Count -ne $before -or $right.Count -ne $after -or $nested.Count -ne $size -or
        $box.Modifiers.ToString() -cne 'private sealed' -or $owner.ToString() -cne "private readonly $type $field = new $type();") { throw "$unit shape" }
    $moved = @($left.Keys | Where-Object { !$right.ContainsKey($_) })
    if ($moved.Count -ne $before - $after) { throw "$unit replacements" }
    foreach ($n in $left.Keys) {
        if ($n -cin $moved) {
            if ($left[$n] -cnotmatch '^(int|uint|long|bool|float|string) ' -or $nested[$n] -cne $left[$n]) { throw "changed $n" }
        } elseif ($right[$n] -cne $left[$n]) { throw "lost $n" }
    }
    $pattern = '\b' + $field + '\.(?=(' + ($moved -join '|') + ')\b)'
    $methods = @($a.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
    $current = @($b.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
    if ($unit -ceq 'EnemyStatus') {
        $methods=@($methods | Where-Object {$_.Identifier.ValueText -cnotin 'ValidEnemyStatusPacket','ValidEnemyStatusPacketSlice'})
    }
    if ($methods.Count -ne $current.Count -or $methods.Identifier.ValueText -cnotcontains $reset) { throw "$unit reset missing" }
    for ($i=0;$i -lt $methods.Count;$i++) {
        $name=$current[$i].Identifier.ValueText
        if ($name -cne $methods[$i].Identifier.ValueText -or
            $current[$i].ParameterList.ToString() -cne $methods[$i].ParameterList.ToString()) {throw "$unit method identity/order $i"}
        $body = $current[$i].ToString()
        if ($unit -ceq 'EnemyStatus' -and $name -cin 'TickEnemyStatus','SendEnemyStatusPacket','HandleEnemyStatus') {
            $body=$body.Replace('EnemyStatusWire.HeaderSize','8').Replace('EnemyStatusWire.FlashColliderOffset','12').Replace('EnemyStatusWire.EliteKindOffset','16')
        }
        if ($unit -ceq 'Bosses' -and $current[$i].Identifier.ValueText -ceq 'TryStartClientMeduziIntro') {
            $body = $body.Replace('meduziIntroCore.Matches(frame.id)','clientMeduziIntroStarted && clientMeduziIntroId == frame.id')
            $body = $body.Replace('meduziIntroCore.Actor != actor','clientMeduziIntroActor != actor')
            $body = $body.Replace('!running || meduziIntroCore.Started ||','!running || clientMeduziIntroStarted ||')
            $body = $body.Replace('meduziIntroCore.Begin(actor, frame.id);',
                "clientMeduziIntroActor = actor;`n                clientMeduziIntroId = frame.id;`n                clientMeduziIntroStarted = true;")
        }
        if (($body -creplace $pattern,'') -cne $methods[$i].ToString()) { throw "Changed $unit method $i" }
    }
    $members += $box.ToString(),$owner.ToString()
    "$unit $before -> $after, reset and $($methods.Count) method bodies preserved"
}
# The holder is compiled intact; supply the real constant declarations it consumes.
$wireSource=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerEnemyStatusWire.cs'))
$wireClass=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wireSource,$opt).GetRoot().Members[0].Members[0]
$wireConstants=@($wireClass.Members | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})
$code = @"
using System.Collections.Generic;
public class P3 {
    static class EnemyStatusWire { $($wireConstants -join [Environment]::NewLine) }
    const int EnemyStatusSendLimit=60, EnemyStatusRecordSize=EnemyStatusWire.RecordSize, MaxPeers=4;
    class EnemyStatusSample {} class Sprite {} class SpriteRenderer {} class GameActorEffect {}
    class MimicBeamTemplate {} struct StatusLogSample {} class ParticleSystem {} class HealthHaver {}
    $($members -join "`n")
    public static void Run() {
        var a=new P3(); var b=new P3();
        a.enemyStatusState.enemyStatusApplied=7;
        a.mimicBeamState.mimicBeamSequence=5;
        a.bossesState.bossSavedZoomCurrent=8f;
        if (b.enemyStatusState.enemyStatusApplied!=0 || b.mimicBeamState.mimicBeamSequence!=0 ||
            b.bossesState.bossSavedZoomCurrent!=1f) throw new System.Exception("instance isolation");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[P3]::Run()
'P3 PASS: 123 -> 68 (-55), C#5, isolated holders; reset equivalence vs ac2ac214'
