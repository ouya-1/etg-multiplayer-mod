#requires -Version 7.0
# K5 / #2545. Pinned source comparison and in-memory C# 5 projections only.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
$base = '2a55d21aa55f4b049a7e81e5c6512f64089b104d'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
# Direct counts followed by the exact ordered single-owner move sets. Shared and
# retained declarations, including mixed declarators, must remain on the plugin.
$plan = [ordered]@{
    MapTeleport = 20, 'mapTeleportHooksInstalled mapTeleportArrivalUntil mapTeleportRequestsSent mapTeleportRequestRetries mapTeleportGranted mapTeleportRejected mapTeleportTimeouts mapTeleportExecuted mapTeleportVisitedRefused mapTeleportStaleVerdicts mapTeleportBlocked mapTeleportCancelled mapTeleportDiagScratch'
    NpcDoctorPresentation = 5, 'doctorTents doctorRemoteShows doctorLocalShow doctorDungeon doctorSequence'
    NpcGunActions = 4, 'npcGunActions npcGunActionPruneScratch retiredNpcGunActions npcGunActionsReady'
    NpcGunslingTaskRecovery = 5, 'npcGunslingRewardLedger npcGunslingLastWakeRoom npcGunslingDeliverDelegate npcGunslingLogDelegate'
    NpcInteraction = 5, 'npcGiverReceipts npcGiving npcInteractionErrors npcTalkDiagLastLogAt npcTalkDiagSuppressed'
    NpcOxSources = 9, 'npcOxOwners npcOxArmDrop npcOxBalloonDrop npcOxCarrierBalloon npcOxShownCarrier npcOxAllocating'
    NpcResponses = 4, 'npcResponses npcResponseId npcResponseTickSnapshot tickingNpcResponses'
    NpcTradeStorage = 12, 'npcTradeHostCandidate npcTradeLoadedBranch npcTradeLoadedEpoch npcTradeLoading npcTradeWriting'
    NpcTutorial = 5, 'npcTutorialBindings npcTutorialPending npcTutorialFinalized npcTutorialSequence npcTutorialScanAt'
    ShrineTransactions = 20, 'shrineConversationStep shrineDeliveryActive shrineReplayRefillCursor shrineDeliveryCursor appliedSpentShrineStates retainedShrineReplayStates'
    WorldLoot = 29, 'clientSecretRoomSweepTimer coinsObservedInDepth coinsObservedOutsideDepth triggeredGroundLootCandidates triggeredGroundLootSeen groundLootSweepDedup groundLootSweepTimer groundLootSweepErrors metaCoinsAdopted'
    ModLoggingShutdown = 13, 'logAccumulator lastLoggedLink lastLoggedPeerCount datagramLossText peerLinkText'
}
function Parse-Plugin([string]$code) {
    $tree = [CSharpSyntaxTree]::ParseText($code, $options)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    $types = @($tree.GetRoot().Members.Members | Where-Object {
        $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($types.Count -ne 1 -or $types[0].Modifiers.ToString() -cne 'public partial') { throw "plugin: $unit" }
    return $types[0]
}
function Instance-Fields($type) {
    foreach ($m in $type.Members) {
        if ($m -isnot [FieldDeclarationSyntax] -or $m.Modifiers.ToString() -match '\b(const|static)\b') { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{
                Name = $v.Identifier.ValueText
                Signature = "$($m.AttributeLists) $($m.Modifiers) $($m.Declaration.Type) $($v.DescendantTokens().Text -join ' ')"
                Init = $v.Initializer
                Field = $m
            }
        }
    }
}
function Other-Code($type) {
    foreach ($m in $type.Members) {
        if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(const|static)\b') { continue }
        if ($m -is [ClassDeclarationSyntax] -and $m.Identifier.ValueText -ceq $holder) { continue }
        $m.ToString().Replace([string][char]13, '')
    }
}

# The legacy census compares entire members, including unrelated P2 call sites.
# Reverse only the *pinned* migration hunks in memory after matching every new
# line and its context exactly. Never derive a delta from the working tree.
# This projection is for historical comparisons only; compile the live members.
function Get-BeforeMove([string]$rootDir, [string]$path, [string]$live, [string]$beforeMove, [string]$afterMove) {
    $patch = @(git --no-optional-locks -C $rootDir -c color.ui=false diff --no-ext-diff --no-textconv --unified=3 $beforeMove $afterMove -- $path)
    if ($LASTEXITCODE -or !$patch.Count) { throw "Missing pinned migration $afterMove for $path" }
    $lines = [Collections.Generic.List[string]]::new([string[]]($live.Replace("`r",'') -split "`n"))
    for ($i = $patch.Count - 1; $i -ge 0; --$i) {
        if ($patch[$i] -cnotmatch '^@@ -[0-9]+(?:,([0-9]+))? \+([0-9]+)(?:,([0-9]+))? @@') { continue }
        $start = [int]$Matches[2] - 1
        $count = if ($Matches[3]) { [int]$Matches[3] } else { 1 }
        $old = [Collections.Generic.List[string]]::new()
        $now = [Collections.Generic.List[string]]::new()
        for ($j = $i + 1; $j -lt $patch.Count -and !$patch[$j].StartsWith('@@'); ++$j) {
            $line = $patch[$j]
            if ($line.StartsWith(' ') -or $line.StartsWith('-')) { $old.Add($line.Substring(1)) }
            if ($line.StartsWith(' ') -or $line.StartsWith('+')) { $now.Add($line.Substring(1)) }
        }
        if ($now.Count -ne $count -or $start -lt 0 -or $start + $count -gt $lines.Count -or
            ($now -join "`n") -cne ($lines.GetRange($start,$count) -join "`n")) { throw "$path differs from reviewed migration $afterMove at line $($start+1)" }
        $lines.RemoveRange($start,$count); $lines.InsertRange($start,$old)
    }
    $lines -join "`n"
}
# Keep K5's historical full-member comparison without treating a moved domain as missing.
function Restore-TutorialHunk($source, $liveHunk, $oldHunk) {
    if ([regex]::Matches($source,[regex]::Escape($liveHunk)).Count -ne 1) { throw 'W11 tutorial adapter/operation drift' }
    return $source.Replace($liveHunk, $oldHunk)
}
$units = @{}
$projection = [Collections.Generic.List[string]]::new()
$isolated = [Collections.Generic.List[string]]::new()
$before = $after = $moved = $physicalAfter = 0
foreach ($unit in $plan.Keys) {
    $domain = if ($unit -eq 'ModLoggingShutdown') { 'Runtime' } else { 'World' }
    $path = "src/$domain/EtgMultiplayer$unit.cs"
    $pinned = git --no-optional-locks -C $repo --no-pager show "$($base):$path"
    if ($LASTEXITCODE -ne 0) { throw "missing K5 baseline: $path" }
    $prior = Parse-Plugin ($pinned -join [char]10)
    $text = [IO.File]::ReadAllText((Join-Path $repo $path))
    if ($unit -ceq 'NpcTutorial') {
        $envText = [IO.File]::ReadAllText((Join-Path $repo 'src/World/EtgMultiplayerEnvironment.cs')).Replace([string][char]13,'')
        $first = $envText.IndexOf('        internal sealed class NpcTutorialBinding')
        $last = $envText.IndexOf('        private const byte MsgTableFlip', $first)
        if ($first -lt 0 -or $last -le $first) { throw 'W11 Environment tutorial adapter range' }
        $bridge = $envText.Substring($first,$last-$first)
        $tree = [CSharpSyntaxTree]::ParseText($text,$options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
        $tu = $tree.GetRoot().Members[0]
        $tutorialCore = $tu.Members[0]
        if ($tu.Name.ToString() -cne 'EtgMultiplayer' -or $tu.Members.Count -ne 1 -or $tutorialCore.Identifier.ValueText -cne 'TutorialKnightKillReplay' -or $tutorialCore.Modifiers.ToString() -cne 'internal static') { throw 'W11 tutorial owner' }
        $text = $text.Replace([string][char]13,'')
        $open = "    internal static class TutorialKnightKillReplay`n    {`n"
        $innerStart = $text.IndexOf($open) + $open.Length
        $members = $text.Substring($innerStart,$text.LastIndexOf("    }`n}")-$innerStart)
        $text = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$bridge$members    }`n}"
        $live = $units[$unit] = Parse-Plugin $text
        $text = Restore-TutorialHunk $text @'
        }

        internal static void Clear(NpcTutorialTailState npcTutorialTail)
        {
            npcTutorialTail.npcTutorialBindings.Clear();
'@ @'
        }

        private void ClearNpcTutorial()
        {
            npcTutorialTail.npcTutorialBindings.Clear();
'@
        $text = Restore-TutorialHunk $text @'
        }

        internal static void Tick(EtgMultiplayerPlugin plugin, NpcTutorialTailState npcTutorialTail)
        {
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs) BindNpcTutorial(plugin, npcTutorialTail, npc);
            if (!plugin.TutorialIsClient) return;
            List<int> completed = null;
            foreach (KeyValuePair<int, NpcTutorialKill> pending in npcTutorialTail.npcTutorialPending)
'@ @'
        }

        private void TickNpcTutorial()
        {
            if (!sessionStarted || Time.unscaledTime < npcTutorialTail.npcTutorialScanAt) return;
            npcTutorialTail.npcTutorialScanAt = Time.unscaledTime + 1f;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs) BindNpcTutorial(npc);
            if (!IsClient) return;
            List<int> completed = null;
            foreach (KeyValuePair<int, NpcTutorialKill> pending in npcTutorialTail.npcTutorialPending)
'@
        $text = Restore-TutorialHunk $text @'
            if (!NpcTutorialWire.TryRead(packet, ProtocolRevision, out value)) return;
            int id = NetworkRoomKey(new IntVector2(value.RoomX, value.RoomY));
            TutorialKnightKillReplay.Handle(npcTutorialTail, id, value);
        }

        private void TickNpcTutorial()
        {
            if (!sessionStarted || Time.unscaledTime < npcTutorialTail.npcTutorialScanAt) return;
            npcTutorialTail.npcTutorialScanAt = Time.unscaledTime + 1f;
            TutorialKnightKillReplay.Tick(this, npcTutorialTail);
        }

        private void ClearNpcTutorial()
        {
            TutorialKnightKillReplay.Clear(npcTutorialTail);
        }

        private static bool IsNpcTutorialKnight(TalkDoerLite npc)
        {
            return npc != null
                && (npc.name == "NPC_Tutorial_Knight_007_boss" || npc.name == "NPC_Tutorial_Knight_007_boss(Clone)");
        }

        private static NpcTutorialBinding BindNpcTutorial(EtgMultiplayerPlugin plugin, NpcTutorialTailState npcTutorialTail, TalkDoerLite npc)
        {
            if (!IsNpcTutorialKnight(npc) || npc.ParentRoom == null) return null;
            int id = EtgMultiplayerPlugin.TutorialRoomKey(npc.ParentRoom.area.basePosition);
            NpcTutorialBinding binding;
            if (npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding) && binding.Npc == npc) return binding;
            PlayMakerFSM machine = Array.Find(npc.GetComponents<PlayMakerFSM>(),
                candidate => candidate.FsmName == "Tutorial Knight 003 pits");
            if (machine == null) return null;
            binding = new NpcTutorialBinding { Id = id, Npc = npc, Machine = machine };
            npcTutorialTail.npcTutorialBindings[id] = binding;
            NpcTutorialKill pending;
            if (plugin.TutorialIsClient && npcTutorialTail.npcTutorialPending.TryGetValue(id, out pending))
            {
                ApplyNpcTutorialKill(binding, pending);
                if (binding.AppliedSequence == pending.Sequence) npcTutorialTail.npcTutorialPending.Remove(id);
            }
            return binding;
        }

        internal static bool Capture(NpcTutorialTailState npcTutorialTail, HealthHaver health, out NpcTutorialKill kill)
        {
            kill = default(NpcTutorialKill);
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null || actor.ParentRoom == null) return false;
            int healthId = 0;
            try { healthId = health.GetInstanceID(); } catch (Exception) { }
            if (healthId == 0 || !npcTutorialTail.npcTutorialFinalized.Add(healthId)) return false;
            RoomHandler room = actor.ParentRoom;
            bool tutorialKnight = false;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
                if (IsNpcTutorialKnight(npc) && npc.ParentRoom == room
                    && ReferenceEquals(npc.HostileObject, actor)) { tutorialKnight = true; break; }
            if (!tutorialKnight) return false;
            kill = new NpcTutorialKill {
                Sequence = ++npcTutorialTail.npcTutorialSequence, RoomX = room.area.basePosition.x,
                RoomY = room.area.basePosition.y };
            return true;
        }

        internal static void Handle(NpcTutorialTailState npcTutorialTail, int id, NpcTutorialKill value)
        {
            NpcTutorialBinding binding;
            if (!npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding)
'@ @'
            if (!NpcTutorialWire.TryRead(packet, ProtocolRevision, out value)) return;
            int id = NetworkRoomKey(new IntVector2(value.RoomX, value.RoomY));
            NpcTutorialBinding binding;
            if (!npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding)
'@
        $text = Restore-TutorialHunk $text @'
            GameManager manager = GameManager.Instance;
            if (manager == null || !manager.InTutorial || !sessionStarted || IsClient) return;
            NpcTutorialKill kill;
            if (TutorialKnightKillReplay.Capture(npcTutorialTail, health, out kill))
                BroadcastWorldPacket(NpcTutorialWire.Write(kill, ProtocolRevision));
        }
'@ @'
            GameManager manager = GameManager.Instance;
            if (manager == null || !manager.InTutorial || !sessionStarted || IsClient) return;
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null || actor.ParentRoom == null) return;
            int healthId = 0;
            try { healthId = health.GetInstanceID(); } catch (Exception) { }
            if (healthId == 0 || !npcTutorialTail.npcTutorialFinalized.Add(healthId)) return;
            RoomHandler room = actor.ParentRoom;
            bool tutorialKnight = false;
            foreach (TalkDoerLite npc in StaticReferenceManager.AllNpcs)
                if (IsNpcTutorialKnight(npc) && npc.ParentRoom == room
                    && ReferenceEquals(npc.HostileObject, actor)) { tutorialKnight = true; break; }
            if (!tutorialKnight) return;
            BroadcastWorldPacket(NpcTutorialWire.Write(new NpcTutorialKill {
                Sequence = ++npcTutorialTail.npcTutorialSequence, RoomX = room.area.basePosition.x,
                RoomY = room.area.basePosition.y }, ProtocolRevision));
        }
'@
        $text = Restore-TutorialHunk $text @'
        private readonly NpcTutorialTailState npcTutorialTail = new NpcTutorialTailState();

        internal static int TutorialRoomKey(IntVector2 origin) { return NetworkRoomKey(origin); }
        internal bool TutorialIsClient { get { return IsClient; } }

        private void CaptureNpcTutorialKill(HealthHaver health)
'@ @'
        private readonly NpcTutorialTailState npcTutorialTail = new NpcTutorialTailState();

        private static bool IsNpcTutorialKnight(TalkDoerLite npc)
        {
            return npc != null
                && (npc.name == "NPC_Tutorial_Knight_007_boss" || npc.name == "NPC_Tutorial_Knight_007_boss(Clone)");
        }

        private NpcTutorialBinding BindNpcTutorial(TalkDoerLite npc)
        {
            if (!IsNpcTutorialKnight(npc) || npc.ParentRoom == null) return null;
            int id = NetworkRoomKey(npc.ParentRoom.area.basePosition);
            NpcTutorialBinding binding;
            if (npcTutorialTail.npcTutorialBindings.TryGetValue(id, out binding) && binding.Npc == npc) return binding;
            PlayMakerFSM machine = Array.Find(npc.GetComponents<PlayMakerFSM>(),
                candidate => candidate.FsmName == "Tutorial Knight 003 pits");
            if (machine == null) return null;
            binding = new NpcTutorialBinding { Id = id, Npc = npc, Machine = machine };
            npcTutorialTail.npcTutorialBindings[id] = binding;
            NpcTutorialKill pending;
            if (IsClient && npcTutorialTail.npcTutorialPending.TryGetValue(id, out pending))
            {
                ApplyNpcTutorialKill(binding, pending);
                if (binding.AppliedSequence == pending.Sequence) npcTutorialTail.npcTutorialPending.Remove(id);
            }
            return binding;
        }

        private void CaptureNpcTutorialKill(HealthHaver health)
'@
        $text = Restore-TutorialHunk $text @'
        }

        internal sealed class NpcTutorialTailState
        {
            internal readonly Dictionary<int, NpcTutorialBinding> npcTutorialBindings =
'@ @'
        }

        private sealed class NpcTutorialTailState
        {
            internal readonly Dictionary<int, NpcTutorialBinding> npcTutorialBindings =
'@
        $text = Restore-TutorialHunk $text @'
        internal sealed class NpcTutorialBinding
        {
            internal int Id;
'@ @'
        private sealed class NpcTutorialBinding
        {
            internal int Id;
'@
        $tutorialHistorical = Parse-Plugin $text
    } else { $live = $units[$unit] = Parse-Plugin $text }
    if ($unit -ceq 'NpcOxSources') {
        # W9 adds only a two-operation view of the private slots and three effect adapters.
        # Match each live declaration in full before removing it from the historical view.
        $tail = @($live.Members.Where({$_.Identifier.ValueText -ceq 'NpcOxSourcesTailState'}))
        if ($tail.Count -ne 1 -or $tail[0].BaseList.ToString() -cne ': NpcOxSnapshotRecoveryCore.IDropSlots') { throw 'W9 Ox slot view' }
        $bridgeTokens = @{
            IsDestroyed = 'boolNpcOxSnapshotRecoveryCore.IDropSlots.IsDestroyed(bytebit){PickupObjectdrop=bit==1?npcOxArmDrop:npcOxBalloonDrop;return!(ReferenceEquals(drop,null)||drop!=null);}'
            Clear = 'voidNpcOxSnapshotRecoveryCore.IDropSlots.Clear(bytebit){if(bit==1)npcOxArmDrop=null;elsenpcOxBalloonDrop=null;}'
            ApplyNpcOxSnapshotProgress = 'internalvoidApplyNpcOxSnapshotProgress(bytestage,byteflags){ApplyNpcOxPersonalProgress(stage,flags);RetireNpcOxTakenSources();}'
            PersistNpcOxSnapshot = 'internalvoidPersistNpcOxSnapshot(){PersistClientRecovery();}'
            PublishNpcOxReport = 'internalboolPublishNpcOxReport(NpcOxProgressprogress){if(IsClient){SendWorldPacket(NpcOxSourceWire.Write(progress,NpcOxSourceWire.Report,ProtocolRevision),manualPeer);returnfalse;}AcceptNpcOxReport(participantId,connectionProcessId,progress);returntrue;}'
            CaptureNpcOxProgress = 'privateNpcOxProgressCaptureNpcOxProgress(){RefreshNpcOxProgress();npcOxRecovery.ObserveSourceLoss(npcOxSourcesTail);returnnpcOxRecovery.Capture();}'
            WriteNpcOxProgress = 'privatestaticvoidWriteNpcOxProgress(System.IO.BinaryWriterwriter,NpcOxProgressprogress){OxRecoveryJournalRules.Write(writer,progress);}'
            ReadNpcOxProgress = 'privatestaticNpcOxProgressReadNpcOxProgress(System.IO.BinaryReaderreader){returnOxRecoveryJournalRules.Read(reader);}'
            PrepareNpcOxRecovery = 'privatevoidPrepareNpcOxRecovery(ClientRecoveryJournaljournal){if(journal.ox==null)return;ApplyNpcOxPersonalProgress(journal.ox.Stage,journal.ox.Flags);if(journal.floor!=myFloor)return;npcOxRecovery.PrepareSameFloor(journal.ox);RefreshNpcOxProgress();}'
            ApplyNpcOxPersonalProgress = 'privatestaticvoidApplyNpcOxPersonalProgress(bytestage,byteflags){OxRecoveryJournalRules.ApplyPersonalProgress(stage,flags);}'
            RestoreNpcOxSources = 'privatevoidRestoreNpcOxSources(ClientJournalRestorerestore){if(restore.snapshot.ox!=null)PrepareNpcOxRecovery(restore.snapshot);elseRefreshNpcOxProgress();npcOxRecovery.RestoreHeldItems(NpcOxHeldItemRecovery.Capture(restore.player));RetireNpcOxTakenSources();npcOxRecovery.ScheduleReport();}'
            RetireNpcOxTakenSources = 'privatevoidRetireNpcOxTakenSources(){FloorScenesscenes=RecoveryScenes.Current();OxRecoveryJournalRules.ConsumeCompletedItems(npcOxRecovery.Flags);OxRecoveryJournalRules.RetireTakenSources(scenes,npcOxRecovery.Taken,NpcGiverPicked,NpcGiverRoom);}'
        }
        foreach ($name in $bridgeTokens.Keys) {
            $owner = if ($name -cin 'IsDestroyed','Clear') { $tail[0] } else { $live }
            $method = @($owner.Members.Where({$_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name}))
            if ($method.Count -ne 1 -or ($method[0].DescendantTokens().Text -join '') -cne $bridgeTokens[$name]) { throw "W9 Ox adapter: $name" }
            $text = $text.Replace($method[0].ToFullString(), '')
        }
        $text = $text.Replace('class NpcOxSourcesTailState : NpcOxSnapshotRecoveryCore.IDropSlots', 'class NpcOxSourcesTailState')
        $withoutOxBridge = Parse-Plugin $text
        # Undo only W8-12's two exact call-site substitutions in the historical view.
        foreach ($pair in @(
            ,@('__state = !NpcOxHeldItemRecovery.IsPickedUp(__instance);', '__state = !(bool)(__instance is RobotArmItem ? NpcOxArmPicked : NpcOxBalloonsPicked).GetValue(__instance);')
            ,@('if ((NpcOxHeldItemRecovery.Capture(GameManager.Instance.PrimaryPlayer) & (bit == 1 ? NpcOxHeldItemRecovery.ArmHeld : NpcOxHeldItemRecovery.BalloonsHeld)) == 0', 'if ((CaptureNpcOxItems(GameManager.Instance.PrimaryPlayer) & (bit == 1 ? NpcOxArmHeld : NpcOxBalloonsHeld)) == 0')
        )) {
            if ([regex]::Matches($text, [regex]::Escape($pair[0])).Count -ne 1) { throw 'W8-12 Ox handoff drift' }
            $text = $text.Replace($pair[0], $pair[1])
        }
    }
    if ($unit -ceq 'WorldLoot') {
        # W5 moved the rainbow registration/selection boundary; undo its two pinned hunks first.
        $text = Get-BeforeMove $repo $path $text 'd6d4b3aa9^' 'd6d4b3aa9'
    }
    $physicalAfter += @(Instance-Fields $live).Count
    $current = if ($unit -cin 'MapTeleport','NpcOxSources','NpcTradeStorage','ShrineTransactions','WorldLoot') {
        Parse-Plugin (Get-BeforeMove $repo $path $text '380f8a1a' '57ca09e67')
    } elseif ($unit -ceq 'NpcTutorial') { $tutorialHistorical } else { $live }
    $count, $names = $plan[$unit]
    $names = $names.Split(' ')
    $holder = $unit + 'TailState'
    $refName = [char]::ToLowerInvariant($unit[0]) + $unit.Substring(1) + 'Tail'
    $nested = @($current.Members | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $holder })
    if ($nested.Count -ne 1 -or $nested[0].Modifiers.ToString() -cne 'private sealed' -or
        $nested[0].BaseList -or $nested[0].AttributeLists.Count -or @(Other-Code $nested[0]).Count) { throw "holder: $unit" }

    $old = @(Instance-Fields $prior)
    $new = @(Instance-Fields $current)
    $inner = @(Instance-Fields $nested[0])
    $state = @($new | Where-Object Name -CEQ $refName)
    if ($state.Count -ne 1 -or $state[0].Field.ToString() -cne "private readonly $holder $refName = new $holder();") {
        throw "instance reference: $unit"
    }
    if ($old.Count -ne $count -or $new.Count -ne ($count + 1 - $names.Count) -or
        ($inner.Name -join ' ') -cne ($names -join ' ')) { throw "field set: $unit" }
    $retained = @($old | Where-Object { $_.Name -cnotin $names })
    $stillDirect = @($new | Where-Object { $_.Name -cne $refName })
    if (($retained.Signature -join ';') -cne ($stillDirect.Signature -join ';')) { throw "retention: $unit" }
    $expected = @($old | Where-Object { $_.Name -cin $names } | ForEach-Object { $_.Signature -creplace '^ private ', ' internal ' })
    if (($expected -join ';') -cne ($inner.Signature -join ';')) { throw "moved type/readonly/initializer: $unit" }

    # Expand the holder at its actual initialization site, not at the first
    # moved declaration: MapTeleport, shrines and loot straddle other allocations.
    $expanded = foreach ($v in $new) { if ($v.Name -ceq $refName) { $inner } else { $v } }
    if ((($old | Where-Object Init).Name -join ' ') -cne (($expanded | Where-Object Init).Name -join ' ')) {
        throw "initialization order: $unit"
    }
    $pattern = '\b(' + ($names -join '|') + ')\b'
    $expectedCode = ((Other-Code $prior) -join [char]10) -creplace $pattern, ($refName + '.$1')
    if ($unit -ceq 'NpcGunslingTaskRecovery') {
        $expectedCode = $expectedCode.Replace('spawningSharedPickup = true;', 'pickupsLocalState.spawn.Enter();').
            Replace('spawningSharedPickup = previousSpawning;', 'pickupsLocalState.spawn.Restore(previousSpawning);')
    }
    if ($unit -cin 'NpcDoctorPresentation','NpcGunslingTaskRecovery') {
        # W2 moved this one exact call in each file to the namespace-level scene owner.
        $oldCall = 'FloorScenes scenes = CurrentRecoveryScenes();'
        if ([regex]::Matches($expectedCode, [regex]::Escape($oldCall)).Count -ne 1) { throw "$unit W2 scene site" }
        $expectedCode = $expectedCode.Replace($oldCall, 'FloorScenes scenes = RecoveryScenes.Current();')
    }
    if ($expectedCode -cne ((Other-Code $current) -join [char]10)) {
        throw "non-field change beyond qualification (including static/const and hook sites): $unit"
    }
    $liveBox = @($live.Members.Where({$_.Identifier.ValueText -ceq $holder}))
    $liveRef = @((Instance-Fields $live) | Where-Object Name -ceq $refName)
    $checkedBox = if ($unit -ceq 'NpcTutorial') {
        # Both types remain nested; internal grants access to the new namespace-level core only.
        $box = $liveBox[0].ToString().Replace('internal sealed class NpcTutorialTailState','private sealed class NpcTutorialTailState')
        (Parse-Plugin ("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { " + $box + ' } }')).Members[0]
    } elseif ($unit -ceq 'NpcOxSources') { $withoutOxBridge.Members.Where({$_.Identifier.ValueText -ceq $holder})[0] } else { $liveBox[0] }
    if ($liveBox.Count -ne 1 -or $liveRef.Count -ne 1 -or
        ($checkedBox.DescendantTokens().Text -join ' ') -cne ($nested[0].DescendantTokens().Text -join ' ') -or
        $liveRef[0].Field.ToString() -cne $state[0].Field.ToString()) { throw "$unit live K5 holder or storage" }
    $projection.Add($liveBox[0].ToString())
    $projection.Add($liveRef[0].Field.ToString())
    $isolated.Add("Check($refName != null && !ReferenceEquals($refName, other.$refName), ""$unit instance"");")
    foreach ($v in $inner) {
        if ($v.Init -and $v.Field.Modifiers.ToString() -match 'readonly') {
            $field = "$refName.$($v.Name)"
            $isolated.Add("Check($field != null && !ReferenceEquals($field, other.$field), ""$field isolation"");")
        }
    }
    $before += $old.Count; $after += $new.Count; $moved += $inner.Count
    Write-Host "$unit $($old.Count) -> $($new.Count); $($inner.Count) moved"
}
if ($before -ne 131 -or $after -ne 72 -or $moved -ne 71 -or $units.Count -ne 12) { throw 'K5 totals' }

$projection.Add((& (Join-Path $PSScriptRoot 'test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly))
# Select complete production members, including all declarators of mixed fields.
function Include-Members($unit, $names, $destination = $projection) {
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $found = @($units[$unit].Members | Where-Object {
            if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if ($found.Count -ne 1) { throw "expected one member: $unit.$name" }
        $destination.Add($found[0].ToString())
    }
}
$namespaceProjection = [Collections.Generic.List[string]]::new()
# Keep only complete live owner members needed by the standalone fixture.
function Include-CoreSlice([string]$file,[string]$class,[string]$members) {
    $code = [IO.File]::ReadAllText((Join-Path $repo "src/World/EtgMultiplayer$file.cs"))
    if ($class -cin 'NpcTradeJournalManager','NpcOxSnapshotRecoveryCore') {
        $tree = [CSharpSyntaxTree]::ParseText($code, $options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
        $parent = $tree.GetRoot().Members[0]
        if ($parent.Kind().ToString() -cne 'NamespaceDeclaration' -or $parent.Name.ToString() -cne 'EtgMultiplayer') { throw "$file namespace" }
        $access = 'internal sealed'; $destination = $namespaceProjection
    } else {
        $parent = Parse-Plugin $code
        $access = 'private sealed'; $destination = $projection
    }
    $core = @($parent.Members.Where({$_.Kind().ToString() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq $class}))
    if ($core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne $access) { throw "$file.$class owner" }
    if ($class -ceq 'NpcOxSnapshotRecoveryCore') {
        # Three methods now access K5's arm/balloon slots outside NpcOxSources.
        # Compare the exact transferred work (including early-outs and revision).
        $raw = git --no-optional-locks -C $repo show '380f8a1a:src/World/EtgMultiplayerNpcOxSources.cs'
        if ($LASTEXITCODE) { throw 'Missing Ox transition baseline' }
        $priorOx = Parse-Plugin ($raw -join [char]10)
        $prev = $priorOx.DescendantTokens().Text -join ''
        foreach ($id in 'RecordPickup','RecordCombination','ObserveSourceLoss') {
            $method = @($core[0].Members.Where({$_.Identifier.ValueText -ceq $id}))
            if ($method.Count -ne 1) { throw "Ox transition: $id" }
            $tokens = ($method[0].Body.DescendantTokens().Text -join '')
            $tokens = $tokens.Substring(1,$tokens.Length-2).Replace('ScheduleReport();','npcOxSendTimer=0f;')
            # Inline only the checked W9 slot operations; keep the original guard, order and writes pinned.
            $tokens = $tokens.Replace('tail.Clear(bit);','if(bit==1)tail.npcOxArmDrop=null;elsetail.npcOxBalloonDrop=null;').
                Replace('tail.Clear(2);tail.Clear(1);','tail.npcOxArmDrop=tail.npcOxBalloonDrop=null;')
            if ($id -ceq 'ObserveSourceLoss') {
                $tokens = $tokens.Replace('if(source.State!=3||(npcOxLocal.Taken&bit)!=0||!tail.IsDestroyed(bit))continue;',
                    'PickupObjectdrop=bit==1?tail.npcOxArmDrop:tail.npcOxBalloonDrop;if(source.State!=3||(npcOxLocal.Taken&bit)!=0||ReferenceEquals(drop,null)||drop!=null)continue;')
                $normalized = $tokens.Replace('tail.','npcOxSourcesTail.')
                if (!$prev.Contains("boolObserveNpcOxSourceLoss(){$normalized}")) { throw 'Ox source-loss guard or retirement changed' }
            } else {
                $normalized = $tokens.Replace('tail.','plugin.npcOxSourcesTail.').Replace('npcOxLocal.','plugin.npcOxLocal.').Replace('npcOxSendTimer=','plugin.npcOxSendTimer=')
                if (!$prev.Contains($normalized)) { throw "Ox transferred tail sites: $id" }
            }
        }
    }
    $destination.Add("$access class $class {")
    $units[$class] = $core[0]; Include-Members $class $members $destination; $destination.Add('}')
    $units.Remove($class)
}
Include-CoreSlice NpcOxSnapshotRecoveryCore NpcOxSnapshotRecoveryCore 'npcOxLocal npcOxSendTimer npcOxAwaitingSnapshot IDropSlots AwaitingSnapshot Clear'
Include-CoreSlice NpcTradeJournalManager NpcTradeJournalManager 'trades generation Generation Count At ValidateSuccessor BeginRestore ClearTransactions RecordChange TryPublish'
Include-CoreSlice Shrines ShrineDispatchManager 'beholsterRecipeSendAt shrineSpentRepeatCursor shrineRelaysSent BeginTick BeginFlush EndFlush RecordRelay ResetScan ResetRecipe ResetSpentRotation'
$units['Shrines'] = Parse-Plugin ([IO.File]::ReadAllText((Join-Path $repo 'src/World/EtgMultiplayerShrines.cs')))
Include-Members Shrines 'shrineDispatch'
$units.Remove('Shrines')
$lootCore = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $repo 'src/World/EtgMultiplayerPersonalLootTemplateCountersCore.cs')),$options).GetRoot().Members[0].Members
if ($lootCore.Count -ne 1 -or $lootCore[0].Identifier.ValueText -cne 'PersonalLootTemplateCountersCore') { throw 'loot sequence owner' }
$projection.Add($lootCore[0].ToString())
Include-Members MapTeleport 'DescribeMapTeleport'
Include-Members NpcDoctorPresentation 'ReleaseDoctorMask RemoveDoctorShow ClearDoctorPresentation'
Include-Members NpcGunActions 'NpcGunAction CloseNpcGunAction ResetNpcGunActions NpcGunActionRetired PruneNpcGunActions'
Include-Members NpcGunslingTaskRecovery 'npcGunslingTasks TickNpcGunslingGroundRecovery'
Include-Members NpcInteraction 'NpcGiverReceipt HandleNpcEquipmentGiver NpcReceiptCurrent NpcRewardIsInInventory ReportNpcInteractionError LogNpcTalkAdmissionRejection'
Include-Members NpcOxSources 'npcOxRecovery ClearNpcOxSources'
Include-Members NpcResponses 'NpcResponse CloseNpcResponse TickNpcResponses'
Include-Members NpcTradeStorage 'npcTradeJournal npcTradeNativePayments npcTradeRecoveredClaims npcTradeGrantActive npcTradeGeneration npcTradePersistedGeneration CommitNpcHostTransactions ResetNpcTransactions'
Include-Members NpcTutorial 'NpcTutorialBinding TutorialRoomKey TutorialIsClient CaptureNpcTutorialKill HandleNpcTutorialKill TickNpcTutorial ClearNpcTutorial'
# The K5 multi-domain fixture models its game dependencies as nested plugin types.
# Compile the complete live replay core here; W11's own entry compiles it at namespace scope.
$projection.Add($tutorialCore.ToString())
Include-Members ShrineTransactions 'shrineLifetime shrineTickActive ShrineDeliverySendsPerTick ShrineDeliveryScanBudget acceptedShrineStates repeatedShrineStates shrineDeliveries shrineDeliveryOrder retiredShrineSettlements'
Include-Members ShrineTransactions 'ShrineLease CaptureShrineLease ShrineNativeContextCurrent ShrineLeaseCurrent ShrineSettlementIdentityCurrent ShrineDeliveryTarget ShrineDelivery CaptureShrineAudience ShrineDeliveryTargetCurrent ShrineDeliveryCurrent FlushShrineDeliveries'
Include-Members ShrineTransactions 'RetireShrineWork RefillShrineReplays QueueShrineReplay ShrineReplayDue'
Include-Members WorldLoot 'bossRewardRooms adoptedSecretRooms SecretRoomSpawnRecord clientSecretRoomSpawns clientSweptSecretRooms convertedBossPedestals personalRewardRolls pendingRatChests ratChestDrops personalLootCounters personalLootTemplates'
Include-Members WorldLoot 'groundLootSweeps groundLootTracePath groundLootTraceLines groundLootTracePickups DebrisTriggerPostfix NoteCoinSource TickGroundLootSweep ClearWorldLootState'
Include-Members ModLoggingShutdown 'TickLog DescribeDatagramLoss DescribePeerLinks'

# Model only the surrounding game types, I/O, clocks and transport. No game references,
# file writes, assembly outputs or production plugin startup.
$fixture = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
namespace UnityEngine {
    public class Object {
        internal static readonly List<object> destroyed = new List<object>();
        public static void Destroy(object o) { destroyed.Add(o); }
        public static T[] FindObjectsOfType<T>() { throw new Exception("unexpected scene scan"); }
        public static TrackK5.GameObject Instantiate(TrackK5.GameObject g, int v, int q) { throw new NotSupportedException(); }
    }
}
namespace TrackK5 {
    class NpcOxProgress {}
    class NpcTrade {}
    static class NpcTradeCodec { public static void ValidateSuccessor(List<NpcTrade> old, List<NpcTrade> next) {} }
$($namespaceProjection -join [char]10)
    public class GameObject {
        public bool activeInHierarchy;
        public int position;
        public T GetComponent<T>() { throw new NotSupportedException(); }
    }
    public partial class EtgMultiplayerPlugin {
$($projection -join [char]10)
        static int checks;
        static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
        void Isolated(EtgMultiplayerPlugin other) {
$($isolated -join [char]10)
        }
"@
$fixture += @'
        static class Time { public static float unscaledTime, unscaledDeltaTime = 1f; }
        class Dungeon : UnityEngine.Object {}
        internal class RoomHandler {
            public RoomHandler area { get { return this; } }
            public IntVector2 basePosition;
            public int deregistrations;
            public void DeregisterInteractable(object giver) { deregistrations++; }
        }
        class GameManager {
            public static GameManager Instance = new GameManager();
            public static bool HasInstance { get { return Instance != null; } }
            public PlayerController PrimaryPlayer = new PlayerController();
            public Dungeon Dungeon = new Dungeon();
            public bool InTutorial, IsFoyer, IsLoadingLevel;
        }
        class PlayerController {
            public RoomHandler CurrentRoom;
            public TalkDoerLite TalkPartner;
            public Inventory inventory = new Inventory();
            public List<PlayerItem> activeItems = new List<PlayerItem>();
            public List<PassiveItem> passiveItems = new List<PassiveItem>();
            public bool IsTalking;
            public int clears;
            public void ClearInputOverride(string key) { clears++; }
        }
        static EtgMultiplayerPlugin Instance;
        bool IsClient, sessionStarted = true, hosting = true, TransportReady = true;
        int myFloor = 2, hostFloorCounter = 2, mySlot = 1;
        Guid participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid();
        uint sessionEpoch = 7;
        readonly List<string> logs = new List<string>();
        void LogBoth(string s) { logs.Add(s); }

        enum LinkState { Offline, Online }
        class Interval { public float Value = 3; }
        Interval cfgLogInterval = new Interval();
        bool verboseLogs, perfReportAlways;
        string tag = "";
        LinkState link;
        struct PeerHandle { public int id; }
        class Peer {
            public int assignedSlot;
            public Guid participantId = Guid.NewGuid();
            public PeerHandle handle;
            public uint originBinding = 2, connectionGeneration = 7;
            public bool hasDatagramBaseline, recoveryRequired, transportRecoveryPending;
        }
        Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        int DatagramLossOf(Peer p) { return 3; }
        void LogDiagnosticSnapshot() { logs.Add("snapshot"); }
        void AppendPeerLink(StringBuilder b, PeerHandle h, Peer p, float now) { b.Append(p.assignedSlot); }
        void Diagnostics() {
            MapTeleportTailState map = mapTeleportTail;
            Check(map.mapTeleportDiagScratch.Capacity == 80 && !map.mapTeleportHooksInstalled, "map defaults");
            map.mapTeleportRequestsSent = 9; map.mapTeleportVisitedRefused = 4; map.mapTeleportGranted = 2;
            string expected = "maptp=0/2/0/0/4/0/9/0 maptpBlocked=0 maptpCancelled=0";
            Check(DescribeMapTeleport() == expected && DescribeMapTeleport() == expected, "map scratch and counter order");
            ModLoggingShutdownTailState log = modLoggingShutdownTail;
            Check(log.lastLoggedPeerCount == -1 && log.logAccumulator == 0, "log sentinel");
            Check(log.datagramLossText.Capacity == 48 && log.peerLinkText.Capacity == 256 &&
                !ReferenceEquals(log.datagramLossText, log.peerLinkText), "log buffers");
            log.logAccumulator = 5;
            TickLog(0); TickLog(1);
            Check(logs.Count == 1 && log.lastLoggedPeerCount == 0 && log.logAccumulator == 29, "first call then throttle");
            Peer p = new Peer { assignedSlot = 1, hasDatagramBaseline = true };
            peers.Add(p.handle, p);
            TickLog(0); link = LinkState.Online; TickLog(0);
            Check(logs.Count == 3 && log.lastLoggedLink == link && log.lastLoggedPeerCount == 1, "link/count changes");
            Check(DescribeDatagramLoss() == "1:3" && DescribePeerLinks() == "1" &&
                log.datagramLossText.ToString() == "1:3", "independent builders");
            verboseLogs = true; TickLog(30); TickLog(1);
            Check(logs.Count == 5 && log.logAccumulator == 2, "detailed interval");
        }

        class Renderer { public bool enabled; }
        class tk2dSprite { public GameObject gameObject = new GameObject(); }
        class DoctorTent {
            public bool Masked;
            public List<Renderer> Renderers = new List<Renderer>();
            public List<bool> Enabled = new List<bool>();
            public int DisplaySlot;
        }
        class DoctorLocalShow {}
        class DoctorRemoteShow {
            public DoctorTent Tent;
            public tk2dSprite[] Sprites;
            public DoctorRemoteShow Frame { get { return this; } }
            public int Slot;
        }
        class NpcOxOwner {}
        class BalloonAttachmentDoer { public GameObject gameObject = new GameObject(); }
        internal class AIActor { public RoomHandler ParentRoom; }
        void Visuals() {
            UnityEngine.Object.destroyed.Clear();
            NpcDoctorPresentationTailState doctor = npcDoctorPresentationTail;
            DoctorTent tent = new DoctorTent { Masked = true, DisplaySlot = 2 };
            tent.Renderers.Add(new Renderer()); tent.Enabled.Add(true);
            doctor.doctorTents.Add(tent);
            doctor.doctorLocalShow = new DoctorLocalShow();
            doctor.doctorRemoteShows.Add(new DoctorRemoteShow { Tent = tent, Slot = 2, Sprites = new tk2dSprite[] { new tk2dSprite(), null } });
            doctor.doctorDungeon = new Dungeon(); doctor.doctorSequence = 5;
            ClearDoctorPresentation(); ClearDoctorPresentation();
            Check(!tent.Masked && tent.Renderers[0].enabled && UnityEngine.Object.destroyed.Count == 1, "restore renderer, remove remote once");
            Check(doctor.doctorTents.Count == 0 && doctor.doctorRemoteShows.Count == 0 && doctor.doctorLocalShow == null &&
                doctor.doctorDungeon == null && doctor.doctorSequence == 0, "doctor cleared");
            NpcOxSourcesTailState ox = npcOxSourcesTail;
            ox.npcOxOwners.Add(participantId, new NpcOxOwner());
            ox.npcOxArmDrop = new PickupObject(); ox.npcOxBalloonDrop = new PickupObject();
            ox.npcOxCarrierBalloon = new BalloonAttachmentDoer(); ox.npcOxShownCarrier = new AIActor();
            GameObject first = ox.npcOxArmDrop.gameObject, last = ox.npcOxCarrierBalloon.gameObject;
            // Seed and observe the private reset slots; never add a writable facade.
            const System.Reflection.BindingFlags stateFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var oxType = npcOxRecovery.GetType();
            var oxLocal = oxType.GetField("npcOxLocal",stateFlags);
            var oxTimer = oxType.GetField("npcOxSendTimer",stateFlags);
            oxLocal.SetValue(npcOxRecovery,new NpcOxProgress()); oxTimer.SetValue(npcOxRecovery,3f);
            oxType.GetField("npcOxAwaitingSnapshot",stateFlags).SetValue(npcOxRecovery,true);
            ClearNpcOxSources(); ClearNpcOxSources();
            Check(UnityEngine.Object.destroyed.Count == 4 && UnityEngine.Object.destroyed[1] == first &&
                UnityEngine.Object.destroyed[3] == last, "ox destroy order, once");
            Check(ox.npcOxOwners.Count == 0 && ox.npcOxArmDrop == null && ox.npcOxBalloonDrop == null &&
                ox.npcOxCarrierBalloon == null && ox.npcOxShownCarrier == null && !npcOxRecovery.AwaitingSnapshot &&
                oxLocal.GetValue(npcOxRecovery) == null && (float)oxTimer.GetValue(npcOxRecovery) == 0, "ox cleared");
        }

        class FsmStateAction {} class NpcGunPayment {} class FsmEvent {}
        internal class FsmState { public string Name; }
        internal class Fsm {
            public bool Started, Active;
            public FsmState ActiveState;
            public int kills;
            public void Event(string name) { if (name == "enemyKilled") kills++; }
        }
        int abandoned;
        void AbandonAuthorizedNpcAction(NpcGunAction action) {
            Check(action.closed && action.player == null && action.payment == null, "closed before prune");
            abandoned++;
        }
        void GunActions() {
            FsmStateAction action = new FsmStateAction();
            NpcGunActionsTailState gun = npcGunActionsTail;
            gun.npcGunActionsReady = true;
            gun.npcGunActions.Add(action, new NpcGunAction { player = new PlayerController(), payment = new NpcGunPayment() });
            gun.retiredNpcGunActions.Add(new WeakReference(null));
            ResetNpcGunActions(); ResetNpcGunActions();
            Check(abandoned == 1 && gun.npcGunActions.Count == 0 && gun.npcGunActionPruneScratch.Count == 0 &&
                gun.npcGunActionsReady, "gun action cleanup keeps hook readiness");
            Check(gun.retiredNpcGunActions.Count == 1 && NpcGunActionRetired(action, false) &&
                NpcGunActionRetired(action, true) && !NpcGunActionRetired(action, false), "weak action retirement");
        }
        enum DeferredRewardDeliveryState { Pending }
        class NpcGunslingTask { public DeferredRewardDeliveryState groundDeliveryState; }
        class DeferredRewardEntry { public object context; }
        class NpcGunslingGroundContext {
            public NpcGunslingGroundContext restore;
            public bool completed, failed;
            public int floor;
            public object dungeon;
        }
        class DeferredRewardLedger {
            public int PendingCount, wakes, ticks;
            public void WakeAll(float now) { wakes++; }
            public void Tick(int floor, float now, Func<DeferredRewardEntry,bool> deliver, Action<string> log) { ticks++; }
        }
        void LogNpcGunslingDeferred(string s) {}
        bool DeliverNpcGunslingEntry(DeferredRewardEntry e) { return false; }
        DeferredRewardEntry FindNpcGunslingPendingEntry(NpcGunslingTask task) { return null; }
        void AbandonNpcGunslingGround(NpcGunslingTask task, string reason) { throw new Exception(reason); }
        void Gunsling() {
            NpcGunslingTaskRecoveryTailState s = npcGunslingTaskRecoveryTail;
            TickNpcGunslingGroundRecovery();
            Check(s.npcGunslingDeliverDelegate == null && s.npcGunslingLogDelegate == null, "empty ledger stays idle");
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            s.npcGunslingRewardLedger.PendingCount = 1; player.CurrentRoom = new RoomHandler();
            TickNpcGunslingGroundRecovery();
            Func<DeferredRewardEntry,bool> f = s.npcGunslingDeliverDelegate;
            Action<string> log = s.npcGunslingLogDelegate;
            TickNpcGunslingGroundRecovery();
            player.CurrentRoom = new RoomHandler(); TickNpcGunslingGroundRecovery();
            Check(f != null && log != null && ReferenceEquals(f, s.npcGunslingDeliverDelegate) &&
                ReferenceEquals(log, s.npcGunslingLogDelegate), "cached recovery delegates");
            Check(s.npcGunslingRewardLedger.ticks == 3 && s.npcGunslingRewardLedger.wakes == 1 &&
                s.npcGunslingLastWakeRoom == player.CurrentRoom, "wake only when room changes");
        }

        class BasicInteractItemGiver {
            public bool picked, destroyThisOnAcquisition;
            public int pickupIdToGive, flagToSetOnAcquisition;
            public object sprite, gameObject;
            public RoomHandler room = new RoomHandler();
        }
        static readonly System.Reflection.FieldInfo NpcGiverPicked = typeof(BasicInteractItemGiver).GetField("picked");
        static readonly System.Reflection.FieldInfo NpcGiverRoom = typeof(BasicInteractItemGiver).GetField("room");
        class Inventory {
            public List<Gun> AllGuns = new List<Gun>();
            public int attempts;
            public Action onGrant;
            public Gun AddGunToInventory(Gun gun, bool equip) {
                if (++attempts == 1) return null;
                onGrant(); AllGuns.Add(gun); return gun;
            }
        }
        static class PickupObjectDatabase { public static PickupObject GetById(int id) { return new Gun(); } }
        class Gun : PickupObject { public T GetComponent<T>() where T:class { return null; } }
        class PassiveItem : PickupObject {}
        class PlayerItem : PickupObject { public bool ForceAsExtant; }
        class EncounterTrackable { public void HandleEncounter() {} }
        static class Vector3 { public const int zero = 0; }
        static class Quaternion { public const int identity = 0; }
        class GameStatsManager {
            public static GameStatsManager Instance = new GameStatsManager();
            public void SetFlag(int id, bool yes) {}
        }
        static class SpriteOutlineManager { public static void RemoveOutlineFromSprite(object sprite) {} }
        bool CanUseLocalNpc(PlayerController player) { return player != null; }
        void PersistClientRecovery() {}
        string DescribeTalkDoerForLog(TalkDoerLite talk) { return "stub"; }
        partial void LogNpcTalkAdmissionRejection(TalkDoerLite npc, PlayerController player, string reason);
        void Interaction() {
            BasicInteractItemGiver giver = new BasicInteractItemGiver();
            PlayerController player = new PlayerController();
            NpcInteractionTailState state = npcInteractionTail;
            player.inventory.onGrant = delegate { HandleNpcEquipmentGiver(giver, player); };
            HandleNpcEquipmentGiver(giver, player);
            NpcGiverReceipt receipt = state.npcGiverReceipts[giver];
            Check(!receipt.attempted && !receipt.confirmed && !receipt.busy && state.npcGiving == null, "rejected before insertion");
            HandleNpcEquipmentGiver(giver, player); HandleNpcEquipmentGiver(giver, player);
            Check(giver.picked && receipt.confirmed && !receipt.busy && state.npcGiving == null, "successful retry");
            Check(player.inventory.attempts == 2 && player.inventory.AllGuns.Count == 1 &&
                giver.room.deregistrations == 1 && state.npcGiverReceipts.Count == 1, "reentry and duplication");
            Time.unscaledTime = 2; LogNpcTalkAdmissionRejection(null,null,"a");
            Time.unscaledTime = 2.5f; LogNpcTalkAdmissionRejection(null,null,"b");
            Time.unscaledTime = 3; LogNpcTalkAdmissionRejection(null,null,"c");
            Check(logs.Count == 2 && logs[1].Contains("+1 suppressed") && state.npcTalkDiagSuppressed == 0, "talk throttle");
            for (int i = 0; i < 10; i++) ReportNpcInteractionError(new Exception());
            Check(logs.Count == 10 && state.npcInteractionErrors == 10, "error log cap");
        }

        class DialogueBox {} class GameUIRoot {}
        long conversationBarGeneration;
        void CrestCleanup(Action a) { a(); }
        bool NpcResponseCurrent(NpcResponse scope) { return true; }
        Action onClose;
        void CloseOwnedConversationBar(GameUIRoot ui, long generation, IEnumerator routine) { onClose(); }
        void Responses() {
            NpcResponsesTailState state = npcResponsesTail;
            NpcResponse first = new NpcResponse { action = new DialogueBox(), input = true, player = new PlayerController() };
            NpcResponse second = new NpcResponse { action = new DialogueBox() };
            state.npcResponses.Add(first.action, first);
            onClose = delegate {
                state.npcResponses.Add(second.action, second);
                TickNpcResponses(true);
            };
            TickNpcResponses(true);
            Check(first.closed && !second.closed && first.player.clears == 1 && state.npcResponses.Count == 1, "snapshot and reentry");
            onClose = delegate { throw new InvalidOperationException("fixture"); };
            bool threw = false;
            try { TickNpcResponses(true); } catch (InvalidOperationException) { threw = true; }
            Check(threw && !state.tickingNpcResponses && state.npcResponseTickSnapshot.Count == 0, "exception releases response guard");
            TickNpcResponses(true); TickNpcResponses(true);
            Check(state.npcResponses.Count == 0, "closed response retired once");
        }

        Guid branch = Guid.NewGuid();
        Guid CurrentBranchId() { return branch; }
        bool EnsureNpcHostTransactions() { return true; }
        bool NpcHostJournalCurrent(PlayerController p, Guid host, Guid b, uint epoch, int floor) { return sessionEpoch == epoch; }
        Func<bool> persist;
        bool PersistNpcContributionState() { return persist(); }
        partial void ResetNpcTransactions();
        void ResetNpcTradeRuntime() {}
        void Trade() {
            NpcTradeStorageTailState state = npcTradeStorageTail;
            List<NpcTrade> candidate = new List<NpcTrade> { new NpcTrade() };
            Check(npcTradePersistedGeneration == -1 && !state.npcTradeLoading && !state.npcTradeWriting, "trade defaults");
            // Commit catches exceptions: assert callback observations outside it.
            bool sawCandidate = false, nestedRejected = false;
            persist = delegate {
                sawCandidate = state.npcTradeHostCandidate == candidate && state.npcTradeWriting;
                persist = delegate { return true; };
                nestedRejected = !CommitNpcHostTransactions(candidate);
                return false;
            };
            Check(!CommitNpcHostTransactions(candidate) && state.npcTradeHostCandidate == null && !state.npcTradeWriting &&
                npcTradeJournal.Count == 0 && npcTradeGeneration == 0, "rejected write is retryable");
            Check(sawCandidate, "candidate only during persistence");
            Check(nestedRejected, "no nested commit");
            persist = delegate { return true; };
            Check(CommitNpcHostTransactions(candidate) && npcTradeJournal.Count == 1 && ReferenceEquals(npcTradeJournal.At(0),candidate[0]) && npcTradeGeneration == 1 &&
                npcTradePersistedGeneration == 1, "commit once");
            NpcTrade committed = candidate[0];
            candidate.Clear();
            Check(npcTradeJournal.Count == 1 && ReferenceEquals(npcTradeJournal.At(0),committed), "owned list preserves native reward identity");
            state.npcTradeLoadedBranch = branch; state.npcTradeLoadedEpoch = sessionEpoch;
            persist = delegate { sessionEpoch++; return true; };
            Check(!CommitNpcHostTransactions(new List<NpcTrade>()) && state.npcTradeLoadedBranch == Guid.Empty &&
                state.npcTradeLoadedEpoch == 0 && npcTradeJournal.Count == 1 && ReferenceEquals(npcTradeJournal.At(0),committed), "epoch race invalidates loaded journal");
            npcTradeRecoveredClaims.Add(branch); ResetNpcTransactions(); ResetNpcTransactions();
            Check(npcTradeGeneration == 3 && npcTradePersistedGeneration == 1 && npcTradeRecoveredClaims.Count == 0 &&
                npcTradeJournal.Count == 0 && !state.npcTradeWriting && state.npcTradeHostCandidate == null, "trade reset generation");
        }

        internal struct IntVector2 {
            public int x, y;
            public IntVector2(int a, int b) { x = a; y = b; }
        }
        internal class PlayMakerFSM { public string FsmName; internal Fsm Fsm = new Fsm(); }
        internal class TalkDoerLite { public T[] GetComponents<T>() { return new T[0]; } public string name; public RoomHandler ParentRoom; public AIActor HostileObject; }
        internal class HealthHaver { public AIActor aiActor; public int GetInstanceID() { return 42; } }
        internal class NpcTutorialKill { public uint Sequence; public int RoomX, RoomY; }
        static class NpcTutorialWire {
            public static NpcTutorialKill value;
            public static byte[] Write(NpcTutorialKill v, int revision) { value = v; return new byte[1]; }
            public static bool TryRead(byte[] bytes, int revision, out NpcTutorialKill v) { v = value; return true; }
        }
        static class StaticReferenceManager {
            public static List<TalkDoerLite> AllNpcs = new List<TalkDoerLite>();
            public static List<DebrisObject> AllDebris = new List<DebrisObject>();
        }
        int ProtocolRevision, broadcasts;
        static int NetworkRoomKey(IntVector2 pos) { return pos.x; }
        void BroadcastWorldPacket(byte[] packet) { broadcasts++; }
        void Tutorial() {
            NpcTutorialTailState s = npcTutorialTail;
            GameManager.Instance.InTutorial = true;
            AIActor actor = new AIActor { ParentRoom = new RoomHandler { basePosition = new IntVector2(7,0) } };
            HealthHaver health = new HealthHaver { aiActor = actor };
            TalkDoerLite npc = new TalkDoerLite { name = "NPC_Tutorial_Knight_007_boss", ParentRoom = actor.ParentRoom, HostileObject = actor };
            StaticReferenceManager.AllNpcs.Add(npc);
            CaptureNpcTutorialKill(health); CaptureNpcTutorialKill(health);
            Check(broadcasts == 1 && s.npcTutorialFinalized.Count == 1 && s.npcTutorialSequence == 1, "one tutorial kill per health");
            IsClient = true;
            HandleNpcTutorialKill(null); HandleNpcTutorialKill(null);
            Check(s.npcTutorialPending.Count == 1, "pending dedup");
            PlayMakerFSM machine = new PlayMakerFSM();
            s.npcTutorialBindings.Add(7, new NpcTutorialBinding { Npc = npc, Machine = machine });
            HandleNpcTutorialKill(null);
            Check(s.npcTutorialPending.Count == 1 && machine.Fsm.kills == 0, "FSM not ready");
            machine.Fsm.Started = machine.Fsm.Active = true;
            machine.Fsm.ActiveState = new FsmState { Name = "Wait For Fight End" };
            HandleNpcTutorialKill(null); HandleNpcTutorialKill(null);
            Check(machine.Fsm.kills == 1 && s.npcTutorialPending.Count == 0, "apply pending once");
            s.npcTutorialScanAt = 9;
            ClearNpcTutorial(); ClearNpcTutorial();
            Check(s.npcTutorialBindings.Count + s.npcTutorialPending.Count + s.npcTutorialFinalized.Count == 0 &&
                s.npcTutorialScanAt == 0 && s.npcTutorialSequence == 0, "tutorial clear");
        }

        class ShrineConversationStep {} class CheckpointNativeContext {}
        class ShrineAcceptedState { public ShrineReplayEntry stateReplay, outcomeReplay; }
        class ShrineReplayEntry {
            public bool queued, attempted, done, failed;
            public float nextAttemptAt, queuedAt;
            public ShrineLease lease;
        }
        class PendingShrineInteraction { public uint txn; public bool effectStarted, effectDone, failed, cancelled; public ShrineLease lease; }
        class ShrineTransactionKey { public int id; }
        static class ShrineRules { public const int MaxSlots = 4; }
        enum SendResult { Failed, Sent }
        class Ledger {
            public int floors, runs;
            public void ClearFloor() { floors++; }
            public void ResetRun() { runs++; }
        }
        readonly Ledger shrineLedger = new Ledger();
        readonly Dictionary<uint,PendingShrineInteraction> pendingShrineUses = new Dictionary<uint,PendingShrineInteraction>();
        readonly List<ShrineReplayEntry> pendingShrineReplays = new List<ShrineReplayEntry>();
        readonly List<object> pendingHostShrineUses = new List<object>(), shrineIndex = new List<object>(),
            spentShrineRepeatAt = new List<object>(), beholsterCompletionMasks = new List<object>(),
            replayedShrineOutcomes = new List<object>(), shrineTransactions = new List<object>();
        int shrineStateBroadcasts, shrineReplaysDeferred, shrineFloorResets;
        const float ShrineRequestRetryInterval = 1, ShrineStateRepeatSeconds = 4, ShrineReplayLifetime = 10;
        const int ShrineReplayCapacity = 12;
        bool ShrineAuthorityEnabled = true, ClientRecoveryBlocked;
        PeerHandle manualPeer;
        CheckpointNativeContext checkpointGenerationContext;
        bool ShrineAuthorityOn() { return ShrineAuthorityEnabled && sessionStarted; }
        uint LocalOriginBinding() { return 1; }
        bool RemoteIdentityAdmitted(int slot, uint binding, Peer p) { return p.assignedSlot == slot && p.originBinding == binding; }
        void RollbackLocalShrine(PendingShrineInteraction p) {}
        ShrineReplayEntry RenewShrineReplay(ShrineReplayEntry entry) { return entry; }
        int sends;
        SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle handle) {
            sends++;
            if (sends == 1) {
                FlushShrineDeliveries();
                return SendResult.Failed;
            }
            return SendResult.Sent;
        }
        void Shrines() {
            Time.unscaledTime = 0;
            ShrineTransactionsTailState s = shrineTransactionsTail;
            Peer peer = new Peer { assignedSlot = 1 };
            peers.Add(peer.handle, peer); remotePlayers.Add(1, peer);
            ShrineLease lease = CaptureShrineLease(null);
            Check(ShrineLeaseCurrent(lease) && ShrineDeliverySendsPerTick == 4 && ShrineDeliveryScanBudget == 128, "lease and budgets");
            for (int i = 0; i < 129; i++) {
                ShrineDelivery d = new ShrineDelivery { key = new ShrineTransactionKey { id = i }, lease = lease,
                    targets = CaptureShrineAudience(), state = new byte[1] };
                shrineDeliveries.Add(d.key, d); shrineDeliveryOrder.Add(d);
            }
            peer.recoveryRequired = true;
            FlushShrineDeliveries();
            Check(sends == 0 && s.shrineDeliveryCursor == 128 && !s.shrineDeliveryActive, "128 scan bound");
            peer.recoveryRequired = false;
            shrineTickActive = true; shrineDispatch.BeginTick();
            FlushShrineDeliveries(); FlushShrineDeliveries();
            Check(sends == 4 && shrineStateBroadcasts == 3 && shrineDispatch.BeginFlush(true) == 0 &&
                !s.shrineDeliveryActive && s.shrineDeliveryCursor == 3, "four attempts incl failure, no nested sends");
            ShrineDeliveryTarget failed = shrineDeliveryOrder[128].targets[0];
            Check(failed.due == ShrineRequestRetryInterval && !failed.stateSent, "failure queued for retry");
            s.shrineDeliveryCursor = 128; shrineDispatch.EndFlush(true,1); Time.unscaledTime = failed.due;
            FlushShrineDeliveries();
            Check(sends == 5 && shrineStateBroadcasts == 4, "delivery retry");
            peer.connectionGeneration++;
            shrineDispatch.BeginTick(); FlushShrineDeliveries();
            Check(sends == 5 && shrineDeliveryOrder[0].targets[0].retired, "old target generation cannot receive");
            ShrineReplayEntry entry = new ShrineReplayEntry { lease = lease };
            ShrineAcceptedState accepted = new ShrineAcceptedState { stateReplay = entry, outcomeReplay = entry };
            s.retainedShrineReplayStates.Add(accepted); s.appliedSpentShrineStates.Add(2, accepted);
            RefillShrineReplays(); RefillShrineReplays();
            Check(entry.queued && pendingShrineReplays.Count == 1 && shrineReplaysDeferred == 1, "replay queued once");
            RetireShrineWork(false, false);
            Check(!ShrineLeaseCurrent(lease) && !entry.queued && pendingShrineReplays.Count == 0 &&
                s.retainedShrineReplayStates.Count == 1 && s.appliedSpentShrineStates.Count == 1, "admission loss retains ledger");
            RetireShrineWork(false); RetireShrineWork(true);
            Check(s.retainedShrineReplayStates.Count == 0 && s.appliedSpentShrineStates.Count == 0 &&
                shrineDeliveryOrder.Count == 0 && shrineDeliveries.Count == 0 && s.shrineDeliveryCursor == 0 &&
                s.shrineReplayRefillCursor == 0 && shrineLedger.floors == 1 && shrineLedger.runs == 1, "floor and run clear");
        }

        struct Vector2 {} class Chest {} class PersonalLootTemplate {}
        class PickupObject {
            public int PickupObjectId;
            public string name;
            public Renderer sprite;
            public GameObject gameObject = new GameObject();
            public GameObject transform { get { return gameObject; } }
            public int GetInstanceID() { return PickupObjectId; }
            public void Pickup(PlayerController p) {}
        }
        class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
        public class DebrisObject {
            public object pickup;
            public bool HasBeenTriggered = true;
            public T GetComponent<T>() where T : class { return pickup as T; }
        }

        int currencySpawnDepth, verdicts, adoptions, clientScans;
        string verdict;
        string EvaluateGroundLootVerdict(PickupObject p, out DebrisObject d) { verdicts++; d = null; return verdict; }
        static void NoteCoinEntry(CurrencyPickup p, int origin) {}
        void ObserveWorldCoin(CurrencyPickup p) { adoptions++; }
        void ObserveLocalDrop(PickupObject p, DebrisObject d) { adoptions++; }
        void SweepTrace(string s) { throw new Exception("unexpected trace"); }
        void SweepOpenedClientSecretRooms(GameManager g) { clientScans++; }
        void BackfillPersonalLootForLateJoins() {}
        void AdoptOpenedSecretRoomPrePlacedPickups(GameManager g) {}
        void Loot() {
            WorldLootTailState s = worldLootTail;
            Instance = this;
            DebrisObject d = new DebrisObject { pickup = new CurrencyPickup { IsMetaCurrency = true, PickupObjectId = 21 } };
            StaticReferenceManager.AllDebris.Add(d); StaticReferenceManager.AllDebris.Add(d);
            DebrisTriggerPostfix(null); DebrisTriggerPostfix(d); DebrisTriggerPostfix(d);
            Check(s.triggeredGroundLootSeen.Count == 1 && s.triggeredGroundLootCandidates.Count == 1, "trigger dedup");
            verdict = "not-ready"; TickGroundLootSweep();
            Check(verdicts == 1 && adoptions == 0 && s.triggeredGroundLootCandidates.Count == 1, "retry candidate held, debris dedup");
            verdict = null; TickGroundLootSweep();
            Check(verdicts == 1 && s.groundLootSweepTimer == 0, "sweep interval");
            TickGroundLootSweep();
            Check(verdicts == 2 && adoptions == 1 && s.metaCoinsAdopted == 1 && groundLootSweepAdopted == 1 &&
                s.triggeredGroundLootCandidates.Count + s.triggeredGroundLootSeen.Count == 0, "adopt once after retry");
            DebrisTriggerPostfix(d); verdict = "already-known"; TickGroundLootSweep(); TickGroundLootSweep();
            Check(verdicts == 3 && adoptions == 1 && s.triggeredGroundLootSeen.Count == 0 && s.groundLootSweepErrors == 0, "known item dropped");
            NoteCoinSource(0,0); NoteCoinSource(1,0); NoteCoinSource(0,1);
            Check(s.coinsObservedInDepth == 2 && s.coinsObservedOutsideDepth == 1, "depth attribution");
            IsClient = true; DebrisTriggerPostfix(d); TickGroundLootSweep();
            Check(clientScans == 1 && s.clientSecretRoomSweepTimer == .5f && s.triggeredGroundLootSeen.Count == 0, "client path");
            adoptedSecretRooms.Add(new RoomHandler()); clientSecretRoomSpawns.Add(new SecretRoomSpawnRecord());
            clientSweptSecretRooms.Add(new RoomHandler()); ClearWorldLootState(); ClearWorldLootState();
            Check(s.clientSecretRoomSweepTimer == 0 && adoptedSecretRooms.Count + clientSecretRoomSpawns.Count +
                clientSweptSecretRooms.Count == 0 && s.metaCoinsAdopted == 1 && s.groundLootSweepTimer == 1, "only floor-scoped state reset");
        }

        public static int Run() {
            EtgMultiplayerPlugin a = new EtgMultiplayerPlugin(), b = new EtgMultiplayerPlugin();
            a.Isolated(b);
            a.Diagnostics(); a.Visuals(); a.GunActions(); a.Gunsling(); a.logs.Clear(); a.Interaction();
            a.Responses(); a.Trade(); a.Tutorial();
            b.Shrines(); b.Loot();
            Check(a.worldLootTail.metaCoinsAdopted == 0 && b.modLoggingShutdownTail.lastLoggedPeerCount == -1 &&
                b.npcInteractionTail.npcGiverReceipts.Count == 0, "other instance unchanged");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/warn:0'
$checks = [TrackK5.EtgMultiplayerPlugin]::Run()
Write-Host "K5 PASS: 12 holders, $moved moved, historical $before -> $after (-59 including P4), physical after P2=$physicalAfter, $checks runtime checks; C# 5 in-memory; native=false"
