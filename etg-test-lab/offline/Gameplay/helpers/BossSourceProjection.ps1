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
