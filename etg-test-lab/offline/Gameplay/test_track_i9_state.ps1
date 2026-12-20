#requires -Version 7.0
# I9: inspect only these partials, independently of other tracks in the worktree.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$plan = [ordered]@{
    TreadnaughtPresentation = 21,21
    ReinforcementVfx = 20,13
    BlobulordPresentation = 12,12
    BulletKingPresentation = 12,10
    EnemyChildAnimation = 24,14
    EnemyChildPose = 23,12
    CameraZoom = 11,10
    MeduziProjectileVisuals = 10,9
    EnemyViews = 10,8
    Hud = 14,9
    PlayerPresentation = 25,10
    CompatExploderVfx = 8,7
}
function Fields($type) {
    foreach ($m in $type.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $m.Modifiers.Text -contains 'static' -or $m.Modifiers.Text -contains 'const') { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{
                Name = $v.Identifier.ValueText
                Mods = $m.Modifiers.ToString()
                Type = $m.Declaration.Type.ToString()
                Tokens = $v.DescendantTokens().Text -join ' '
                Source = $m.ToString()
            }
        }
    }
}

# For later service extractions, check the actual candidate slots against the
# last I9-shaped owner, then run the real service/host contract in a fresh
# process (the fixtures define different EtgMultiplayerPlugin types).
$extractions = @{
    CameraZoom = '83eccf3c3','CameraZoom','test_t3_p3_w13_12.ps1'
    Hud = '0dc1003d6','TeamHudPresentation','../Presentation/test_t3_p3_w17_08.ps1'
    PlayerPresentation = 'ab4eec5e3','PlayerPresentationRuntime','test_t3_p3_w21_01.ps1'
}
function Find-I9Class($node,$id) {
    $hits = @($node.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $id}))
    if ($hits.Count -ne 1) { throw "Missing or duplicate I9 owner: $id" }
    $hits[0]
}
function Check-ServiceSlots($name,$prior,$live) {
    $previous = @(Fields $prior)
    $box = @(Fields (Find-I9Class $prior ($name + 'State')))
    $boxId = if ($name -ceq 'CameraZoom') { 'Service' } else { $name + 'State' }
    $liveBox = Find-I9Class $live $boxId
    $visibility = if ($name -ceq 'PlayerPresentation') { 'private sealed' } else { 'internal sealed' }
    if ($liveBox.Modifiers.ToString() -cne $visibility) { throw "$name live holder" }
    switch ($name) {
        CameraZoom {
            $want = @($previous.Where({$_.Name -ceq 'activeZoomLeases'})) + $box
            $got = @(Fields $liveBox)
        }
        Hud {
            $want = @(foreach ($n in 'hudScale','teamNameStyle','teamValueStyle') { $previous.Where({$_.Name -ceq $n}) }) + $box
            $got = @(Fields $liveBox)
        }
        PlayerPresentation {
            if (@(Fields $live).Count -ne $previous.Count) { throw "$name live slot owner" }
            $want = $previous + $box
            $got = @(Fields $live) + @(Fields $liveBox)
        }
    }
    if ($got.Count -ne $want.Count) { throw "$name live slot count $($got.Count) != $($want.Count)" }
    for ($i=0; $i -lt $want.Count; $i++) {
        $f=$want[$i]; $g=$got[$i]; $mods=$f.Mods; $tokens=$f.Tokens
        if ($name -ceq 'CameraZoom') { $mods='private' }
        if ($name -ceq 'Hud') {
            $mods=$mods.Replace('private','internal')
            if ($f.Name -ceq 'teamRowText') { $tokens=$tokens.Replace('MaxPeers','EtgMultiplayerPlugin . MaxPeers') }
        }
        if ($name -ceq 'PlayerPresentation' -and $f.Name -cin 'remotePresentations','playerOutlineColdFrameMarker','lastFlashDamage','metalSkinOriginalShader','metalSkinLast','ghostBodies') {
            $mods='internal readonly'
        }
        if ($g.Type -cne $f.Type -or $g.Tokens -cne $tokens -or $g.Mods -cne $mods) { throw "$name live slot: $($f.Name)" }
    }
    if ($name -cne 'CameraZoom') {
        $id = if ($name -ceq 'Hud') {'TeamVitalsLayoutCore'} else {'PlayerOutlineColdFrameMarkerCore'}
        $oldCore = Find-I9Class $prior $id; $newCore = Find-I9Class $live $id
        if ($newCore.Modifiers.ToString() -cne 'internal sealed' -or
            ($newCore.Members.DescendantTokens().Text -join ' ') -cne ($oldCore.Members.DescendantTokens().Text -join ' ')) { throw "$name live $id storage/commands" }
    }
}
$total = $direct = $moved = $refs = $physicalAfter = 0
foreach ($name in $plan.Keys) {
    $path = "src/Presentation/EtgMultiplayer$name.cs"
    $base = git --no-optional-locks -C $repo show "2a2f0359:$path"
    if ($LASTEXITCODE) { throw "Missing I9 baseline $path" }
    $lines = [IO.File]::ReadAllLines((Join-Path $repo $path))
    # W7-11 first checks every current member against the pre-split units (including
    # call order, qualified writes, cache fields and owner identity). Feed the
    # proven pre-split units to I9's earlier two-tree comparison, preserving its checks.
    if ($name -ceq 'EnemyChildAnimation') { & (Join-Path $PSScriptRoot '../Presentation/test_t3_p3_w7_11.ps1') }
    if ($name -cin 'EnemyChildAnimation','EnemyChildPose') {
        $lines = git --no-optional-locks -C $repo show "6ff46b50b82e:$path"
        if ($LASTEXITCODE) { throw "Missing pre-split I9 input $path" }
    }
    if ($extractions.ContainsKey($name)) {
        $rev,$id,$gate = $extractions[$name]
        $prior = @(git --no-optional-locks -C $repo show ("${rev}:$path"))
        if ($LASTEXITCODE) { throw "Missing pre-service I9 input $path at $rev" }
        $pair = (New-TestInputIndex -VirtualSource @(
            @{Path='prior.cs';Text=($prior -join [char]10)}
            @{Path='live.cs';Text=($lines -join [char]10)}
        )).Compilation.SyntaxTrees
        Check-ServiceSlots $name (Find-I9Class $pair[0].GetRoot().Members[0] 'EtgMultiplayerPlugin') (Find-I9Class $pair[1].GetRoot().Members[0] $id)
        & (Get-Process -Id $PID).Path -NoLogo -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot $gate)
        if ($LASTEXITCODE -ne 0) { throw "$name live service gate exit $LASTEXITCODE" }
        # The comparison below is historical for this split. Never claim its
        # direct-field or reference counts describe the extracted service today.
        $lines = $prior
    }
    $idx = New-TestInputIndex -VirtualSource @(
        @{Path='before.cs'; Text=($base -join [char]10)}
        @{Path='after.cs'; Text=($lines -join [char]10)}
    )
    $old, $new = foreach ($tree in $idx.Compilation.SyntaxTrees) {
        $tree.GetRoot().DescendantNodes().Where({
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
    }
    $kind = $name + 'State'
    $h = @($new.Members.Where({$_.Identifier.ValueText -ceq $kind}))
    if ($h.Count -ne 1 -or $h[0].Modifiers.ToString() -cne 'private sealed') { throw "$name holder" }
    $before = @(Fields $old)
    $after = @(Fields $new)
    $physicalAfter += $after.Count
    # P2 split retained storage only. Reconstitute its declared slots for the
    # historical I9 comparison; the nine HUD fields inside HudState remain live.
    if ($name -cin 'Hud','PlayerPresentation') {
        $spec = if ($name -ceq 'Hud') { 'TeamVitalsLayoutCore','teamVitalsLayout','teamVitalsBottom pingVisibleMask' }
                else { 'PlayerOutlineColdFrameMarkerCore','playerOutlineColdFrameMarker','outlineCreatedThisFrame' }
        $core,$ref,$slots = $spec
        $ownerRef = @($after | Where-Object Name -ceq $ref)
        $node = @($new.Members.Where({$_.Identifier.ValueText -ceq $core}))
        if ($ownerRef.Count -ne 1 -or $ownerRef[0].Source -cne "private readonly $core $ref = new $core();" -or
            $node.Count -ne 1 -or $node[0].Modifiers.ToString() -cne 'private sealed') { throw "$name P2 owner" }
        $backing = @(Fields $node[0])
        if (($backing.Name -join ' ') -cne $slots) { throw "$core slots" }
        $logic = $node[0].DescendantTokens().Text -join ''
        $required = if ($name -ceq 'Hud') {
            'floatBottom{get{returnteamVitalsBottom;}}','intVisiblePingMask{get{returnpingVisibleMask;}}',
            'voidClearPanel(){teamVitalsBottom=0f;pingVisibleMask=0;}','voidMarkPingRowVisible(intslot){pingVisibleMask|=1<<slot;}',
            'voidPublishPanelBottom(booloccupiesLeftTopColumn,floatheightInViewport){teamVitalsBottom=occupiesLeftTopColumn?Mathf.Max(0f,heightInViewport):0f;}'
        } else { 'boolIsMarked{get{returnoutlineCreatedThisFrame;}}','voidMark(){outlineCreatedThisFrame=true;}','voidClear(){outlineCreatedThisFrame=false;}' }
        foreach ($code in $required) { if (!$logic.Contains($code)) { throw "$core command: $code" } }
        if ($name -ceq 'Hud') {
            $after = @($after | Where-Object Name -cne $ref) + $backing
        } else { $after = @(foreach ($f in $after) { if ($f.Name -ceq $ref) { $backing } else { $f } }) }
    }
    $inside = @(Fields $h[0])
    $owner = @($after.Where({$_.Type -ceq $kind}))
    if ($owner.Count -ne 1 -or $owner[0].Source -cne "private readonly $kind $($owner[0].Name) = new $kind();") {
        throw "$name owner"
    }
    if ($before.Count -ne $plan[$name][0] -or $inside.Count -ne $plan[$name][1] -or
        $after.Count -ne $before.Count - $inside.Count + 1) { throw "$name count" }
    $kept = @($after.Where({$_.Type -cne $kind}))
    foreach ($set in @($inside, $kept)) {
        $orig = @($before.Where({$set.Name -ccontains $_.Name}))
        if ($orig.Count -ne $set.Count) { throw "$name duplicate or unknown field" }
        for ($i=0; $i -lt $orig.Count; $i++) {
            $a=$orig[$i]; $b=$set[$i]; $mods=$a.Mods
            if ($inside.Name -ccontains $a.Name) {
                if ($mods -cnotmatch '^private\b' -or $kept.Name -ccontains $a.Name) { throw "$name ownership" }
                $mods=$mods.Replace('private','internal')
            }
            if ($a.Type -cne $b.Type -or $a.Tokens -cne $b.Tokens -or $mods -cne $b.Mods) {
                throw "$name changed type, order or initializer: $($a.Name)"
            }
        }
    }
    $prefix = $owner[0].Name + '.'
    $methods = foreach ($c in $old,$new) {
        ($c.Members.Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]}).ForEach({$_.ToString()})) -join [char]10
    }
    # Normalize only reviewed forwarded reads/writes. Other methods, their
    # order, and all I9-qualified uses are still compared to the pinned source.
    switch ($name) {
        'CameraZoom' {
            $leases = @('src/Gameplay/Combat/EtgMultiplayerBossRoomViewLeaseCore.cs','src/Gameplay/Combat/EtgMultiplayerRatBossRooms.cs') | ForEach-Object {
                ((New-TestInputIndex -SourceFiles @((Join-Path $repo $_))).Compilation.SyntaxTrees[0].GetRoot().DescendantTokens().Text -join '')
            }
            if (!$leases[0].Contains('voidResetCombatView(){bossCombatViewLeaseApplied=false;}') -or
                !$leases[1].Contains('voidReset(){clientMechCameraApplied=false;}')) { throw 'camera lease resets' }
            $methods[0] = $methods[0].Replace('bossCombatViewLeaseApplied = false;', 'bossRoomViewLease.ResetCombatView();').Replace(
                'clientMechCameraApplied = false;', 'ratMechCameraLease.Reset();')
        }
        'EnemyViews' {
            # Compare the live forwarded body, not a stand-in or the old body.
            $shape = New-TestInputIndex -SourceFiles @((Join-Path $repo 'src/Networking/EtgMultiplayerPlayerPacketRules.cs'),
                (Join-Path $repo 'src/Networking/EtgMultiplayerPacketSlice.cs'))
            $rule = Get-TestMember -Index $shape -TypeName EtgMultiplayer.PlayerPacketRules -Kind Method -Name IsCompletePlayerViewportSlice
            $adapter = @($new.Members.Where({$_.Identifier.ValueText -ceq 'IsCompletePlayerViewportSlice'}))
            if ($adapter.Count -ne 1 -or ($adapter[0].Body.Statements.ToString() -cne
                'return PlayerPacketRules.IsCompletePlayerViewportSlice(packet, MaxPeers);')) { throw 'Viewport shape adapter' }
            $body = $rule.Node.Body.ToString().Replace([string][char]13,'').Replace('ViewportPacketSize','PlayerViewportSize').Replace(
                'maxPeers','MaxPeers').Replace('WireProtocol.Revision','ProtocolRevision')
            $method = $adapter[0].ToString()
            $methods[1] = $methods[1].Replace($method,$method.Replace($adapter[0].Body.ToString(),$body))
        }
        'MeduziProjectileVisuals' {
            $seq = (New-TestInputIndex -SourceFiles @((Join-Path $repo 'src/Presentation/EtgMultiplayerMeduziVisuals.cs'))).Compilation.SyntaxTrees[0].GetRoot().DescendantTokens().Text -join ''
            if (!$seq.Contains('uintNext(){returnunchecked(++lastMeduziEventSequence);}') -or
                !$seq.Contains('uintCurrent{get{returnlastMeduziEventSequence;}}')) { throw 'Meduzi wrapping sequence' }
            $methods[0] = $methods[0].Replace('++meduziSequence','meduziEventSequenceCore.Next()')
        }
        'PlayerPresentation' {
            $methods[0] = $methods[0].Replace('!outlineCreatedThisFrame','!playerOutlineColdFrameMarker.IsMarked').Replace(
                'outlineCreatedThisFrame = false;','playerOutlineColdFrameMarker.Clear();')
        }
        'Hud' {
            $methods[0] = $methods[0].Replace('return teamVitalsBottom;', 'return teamVitalsLayout.Bottom;').Replace(
                "teamVitalsBottom = 0f;`n            pingVisibleMask = 0;",'teamVitalsLayout.ClearPanel();').Replace(
                'pingVisibleMask |= 1 << slot;', 'teamVitalsLayout.MarkPingRowVisible(slot);').Replace(
                'teamVitalsBottom = occupiesLeftTopColumn ? Mathf.Max(0f, y - viewport.y) : 0f;',
                'teamVitalsLayout.PublishPanelBottom(occupiesLeftTopColumn, y - viewport.y);').Replace(
                'pingVisibleMask','visibleMask').Replace('LogBoth("HUD-PING role="',
                "int visibleMask = teamVitalsLayout.VisiblePingMask;`n            " + 'LogBoth("HUD-PING role="')
        }
    }
    if ($methods[1].Replace($prefix,'') -cne $methods[0]) { throw "$name method changes" }
    foreach ($hit in [regex]::Matches($methods[1], '\b(' + ($inside.Name -join '|') + ')\b')) {
        if ($methods[1].Substring($hit.Index - $prefix.Length,$prefix.Length) -cne $prefix) { throw "$name $hit" }
        $refs++
    }
    if ($name -eq 'ReinforcementVfx' -and ($lines[41] -cne '        private int reinforcementPublishedCount;' -or
        $lines[42] -cne '        private float reinforcementNextActive;' -or
        ($lines[36..77] -join [char]10) -cne ($base[36..77] -join [char]10))) { throw 'W1/G1 anchor drift' }
    $total += $before.Count; $direct += $after.Count; $moved += $inside.Count
}
"PASS I9: $($plan.Count) holders; historical direct $total -> $direct (net $($direct-$total)); physical after P2 (pre-service)=$physicalAfter; moved $moved; historical method references $refs; 3 live service projections; ReinforcementVfx:42-43 intact"
