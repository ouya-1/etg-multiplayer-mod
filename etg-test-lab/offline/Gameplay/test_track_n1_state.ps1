#requires -Version 7
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in Get-EtgmSourceFile (Join-Path $root 'src')) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$owners=[ordered]@{
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGhostInput.cs' = @('GhostInputState', 'ghostBlankUseBlocked ghostItemUseBlocked ghostItemInputBlocked')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerJetpack.cs' = @('JetpackState', 'jetpackSequence jetpackLastInstance jetpackNextSample jetpackSent jetpackAbsentRepeats jetpackSourceRoot jetpackTemplate jetpackSourceSprites jetpackSourceAnimators jetpackViews')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerBattleStandard.cs' = @('BattleStandardState', 'battleStandardSequence battleStandardNextSample battleStandardWasPresent battleStandardSent battleStandardAbsentRepeats battleStandardTemplate battleStandardViews')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerDaggerReticles.cs' = @('DaggerState', 'daggerOwners daggerViews daggerReplay daggerSamples daggerUsed daggerKeys daggerIds daggerSequence daggerTimer daggerObservationErrors daggerResourceErrors')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerSpectres.cs' = @('SpectreState', 'spectrePhaseLedger spectreBehaviors spectrePollTimer')
    'src/Presentation/EtgMultiplayerMeduziVisuals.cs' = @('MeduziVisualState', 'meduziVisualSequences meduziGunApplied meduziLastCapturedFlags meduziProbeLogged meduziNormalMaterials meduziTransparentApplied meduziPendingVisuals meduziPendingExpired meduziVisualFrames meduziShadowFrames meduziBodyTraceAt')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGunLight.cs' = @('GunLightState', 'gunLightSources gunLightViews gunLightSequence')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerDropInfoToggle.cs' = @('DropInfoToggleState', 'dropInfoToggleNoticeUntil dropInfoToggleNoticeText dropInfoToggleNoticeStyle')
    'src/Presentation/EtgMultiplayerInstantSingleVisual.cs' = @('InstantSingleVisualState', 'instantVisualFree instantSingleVisualSequence instantSingleVisualSeen')
}

function Parse($text,$class='EtgMultiplayerPlugin') {
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$opts)
    if (@($tree.GetDiagnostics()).Count) {throw ($tree.GetDiagnostics() -join ';')}
    ($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $class })
}
function Fields($node) {
    foreach ($member in $node.Members) {
        if($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $member.Modifiers.ToString() -notmatch 'static|const') {
            foreach ($v in $member.Declaration.Variables) {
                [pscustomobject]@{Name=$v.Identifier.Text;Shape=$member.Modifiers.ToString().Replace('internal','private')+' '+$member.Declaration.Type.ToString()+' '+([regex]::Replace($v.ToString(),'\s+',' '))}
            }
        }
    }
}
# Compare both halves of each physical ghost patch against the pinned pre-extraction source.
# A wrapper check binds every argument/ref position; normalized helper tokens check the original guards,
# writes, ref results and short-circuit ordering without treating a nonempty helper as equivalent.
function Tokens($node) { $node.DescendantTokens().Text -join '' }
function Assert-GhostExtraction($old,$new,$state) {
    $contracts=[ordered]@{
        GhostBlankPrefix      = @('AllowBlank','boolsessionStarted,PlayerControllerplayer','plugin.sessionStarted,__instance')
        GhostActiveItemPrefix = @('AllowActiveItem','boolsessionStarted,PlayerControlleruser,refboolresult,reffloatdestroyTime','plugin.sessionStarted,user,ref__result,refdestroyTime')
        GhostItemActionPrefix = @('AllowItemAction','boolsessionStarted,PlayerControllerplayer','plugin.sessionStarted,__instance')
        GhostItemInputPrefix  = @('ObserveItemInput','boolsessionStarted,PlayerControllerplayer,GungeonActionsactions','plugin.sessionStarted,__instance,___m_activeActions')
    }
    $methods=@($new.Members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]})
    if ($new.Members.Count -ne 5 -or ($methods.Identifier.Text -join ',') -cne ($contracts.Keys -join ',') -or
        $state.Members.Count -ne 7) {throw 'ghost owner or prefix inventory'}
    foreach($field in $state.Members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]}) {
        if($field.Modifiers.ToString() -cne 'private' -or $field.Declaration.Type.ToString() -cne 'long'){throw 'ghost counter visibility/type'}
    }
    foreach($m in $methods) {
        $name=$m.Identifier.Text
        $helperName,$parameters,$arguments=$contracts[$name]
        $original=@($old.Members | Where-Object {$_.Identifier.Text -ceq $name})
        $helper=@($state.Members | Where-Object {$_.Identifier.Text -ceq $helperName})
        if($original.Count -ne 1 -or $helper.Count -ne 1){throw "ghost missing/duplicate $name"}
        $original=$original[0];$helper=$helper[0]
        $ret=$original.ReturnType.ToString()
        $pass=if($ret -ceq 'void'){'return;'}else{'returntrue;'}
        $call=if($ret -ceq 'void'){''}else{'return'}
        $body='{EtgMultiplayerPluginplugin=Instance;if(plugin==null)'+$pass+$call+'plugin.ghostInputState.'+$helperName+'('+$arguments+');}'
        if((Tokens $m) -cne ((Tokens $original).Split('{')[0]+$body)) {throw "ghost Harmony signature/forwarding: $name"}
        if((Tokens $helper).Split('{')[0] -cne ('internal'+$ret+$helperName+'('+$parameters+')')){throw "ghost helper signature: $name"}
        $expected=(Tokens $original.Body).Replace('EtgMultiplayerPluginplugin=Instance;','').Replace('plugin==null||','').Replace('plugin.','')
        $normalized=($helper.Body.DescendantTokens()|ForEach-Object {
            $text=$_.Text
            switch -CaseSensitive ($text) {player{'__instance'} result{'__result'} actions{'___m_activeActions'} default{$text}}
        }) -join ''
        if($normalized -cne $expected){throw "ghost historical behavior: $name"}
    }
}
function Test-GhostRuntime([string]$source) {
    $stub=@'
public class PlayerController { public bool IsGhost; }
public class GungeonActions { public Button UseItemAction; }
public class Button { public bool WasPressed; }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private static void CheckGhost(bool ok, string label) {
            if (!ok) throw new System.InvalidOperationException(label);
        }
        private long Counter(string name) {
            return (long)typeof(GhostInputState).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(ghostInputState);
        }
        private bool Counts(long blanks, long items, long inputs) {
            return Counter("ghostBlankUseBlocked") == blanks && Counter("ghostItemUseBlocked") == items &&
                Counter("ghostItemInputBlocked") == inputs;
        }
        public static void CheckGhostInput() {
            var first = new EtgMultiplayerPlugin(); var second = new EtgMultiplayerPlugin();
            var live = new PlayerController(); var ghost = new PlayerController { IsGhost = true };
            var input = new GungeonActions { UseItemAction = new Button() };
            bool result = true; float time = 3f;
            for (int i = 0; i < 3; ++i) {
                Instance = i == 0 ? null : first;
                first.sessionStarted = i == 2;
                var player = i == 2 ? live : null;
                CheckGhost(GhostBlankPrefix(player) && GhostItemActionPrefix(player) &&
                    GhostActiveItemPrefix(player, ref result, ref time) && result && time == 3f, "pass-through/refs");
                GhostItemInputPrefix(player, new GungeonActions());
                CheckGhost(first.Counts(0, 0, 0), "pass-through increment");
            }
            CheckGhost(!GhostBlankPrefix(ghost) && first.Counts(1, 0, 0), "blank");
            CheckGhost(!GhostActiveItemPrefix(ghost, ref result, ref time) && !result && time == -1f &&
                first.Counts(1, 1, 0), "active item/refs");
            CheckGhost(!GhostItemActionPrefix(ghost) && first.Counts(1, 2, 0), "item action");
            GhostItemInputPrefix(ghost, null); GhostItemInputPrefix(ghost, input);
            CheckGhost(first.Counts(1, 2, 0), "unpressed");
            input.UseItemAction.WasPressed = true; GhostItemInputPrefix(ghost, input);
            Instance = second; second.sessionStarted = true;
            CheckGhost(!GhostItemActionPrefix(ghost) && second.Counts(0, 1, 0) && first.Counts(1, 2, 1),
                "pressed/independent owners");
            Instance = null;
        }
    }
}
'@
    Add-Type -TypeDefinition ($source+[char]10+$stub) -CompilerOptions '/langversion:5'
    [EtgMultiplayer.EtgMultiplayerPlugin]::CheckGhostInput()
}
$before=$after=$moved=0
foreach($file in $owners.Keys){
    $type,$names=$owners[$file]
    $ref=[char]::ToLowerInvariant($type[0])+$type.Substring(1)
    $raw=git --no-optional-locks -C $root show "f505da08:$file"
    if($LASTEXITCODE){throw $file}
    $old=Parse ($raw -join [char]10)
    $currentPath=$byLeaf.get_Item([IO.Path]::GetFileName($file))
    $new=Parse ([IO.File]::ReadAllText($currentPath))
    # These extractions have live before/after execution fixtures. Bind their actual state
    # and retain the N1 method comparison against the input to each differential.
    $split = switch ($type) {
        'SpectreState' { @{Host='EtgMultiplayerNativeEnemyPlacement.cs'; Scope='EtgMultiplayerPlugin'; Domain='SpectrePhaseFlow'; Pin='214feb739b29827f3142f7563c1ae54fa8b07e12'; Gates=@('test_t3_p3_w18_04')} }
        'GunLightState' { @{Host='EtgMultiplayerPersonalGunSelect.cs'; Scope='GunLightReplication'; Domain='GunLightReplication'; Pin='214feb739b29827f3142f7563c1ae54fa8b07e12'; Gates=@('test_t3_p3_w4_07','test_t3_p3_w18_01')} }
        'DropInfoToggleState' { @{Scope='DropInfoToggleBinding'; Domain='DropInfoToggleBinding'; Pin='6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'; Gates=@('test_t3_p3_w7_05')} }
    }
    $stateScope=$new
    if ($split) {
        $domain=Parse ([IO.File]::ReadAllText($currentPath)) $split.Domain
        if (@($domain).Count -ne 1) { throw "Missing actual $($split.Domain)" }
        $new=if ($split.Host) {Parse ([IO.File]::ReadAllText($byLeaf[$split.Host]))} else {$domain}
        $stateScope=if ($split.Scope -ceq 'EtgMultiplayerPlugin') {$new} else {$domain}
    }
    $state=$stateScope.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $type }
    if($type -ceq 'GhostInputState') {
        if($state -or $new.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
            $new.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $new.Parent.Members.Count -ne 2){throw 'ghost namespace ownership'}
        $state=$new.Parent.Members | Where-Object {$_.Identifier.Text -ceq $type}
        if(!$state -or $state.Modifiers.ToString() -cne 'internal sealed'){throw $type}
        Assert-GhostExtraction $old $new $state
        Test-GhostRuntime ([IO.File]::ReadAllText($currentPath))
    } else {
        $visibility=if ($type -ceq 'GunLightState') {'internal sealed'} else {'private sealed'}
        if (@($state).Count -ne 1 -or $state.Modifiers.ToString() -cne $visibility) {throw "state ownership: $type"}
    }
    $prior=@(Fields $old);$now=@(Fields $new);$inside=@(Fields $state)
    if ($split) {
        if ($type -ceq 'GunLightState') {$now=@($now|Where-Object Name -cne 'personalGunSelectSources')}
        if ($type -ceq 'DropInfoToggleState') {
            # The binding also owns the separate text-document domain and the host reference.
            $now=@($now|Where-Object {$_.Name -notin 'owner','dropInfoTextActive','dropInfoTextLocalState','dropInfoTextStamp','dropInfoTextLoads','dropInfoTextFailures','dropInfoTextReloads'})
        }
        foreach ($v in @($now)+@($inside)) {
            $v.Shape=$v.Shape.Replace('System.Collections.Generic.','').Replace('SpectrePhaseFlow.','').Replace('GunLightReplication.','').Replace('EtgMultiplayerPlugin.MaxPeers','MaxPeers')
        }
    }
    if(($inside.Name -join ' ') -cne $names -or $now.Shape -cnotcontains "private readonly $type $ref = new $type()"){throw $file}
    $retained=@($now | Where-Object Name -cne $ref)
    $seqCore=$seqView=$null
    if($type -ceq 'MeduziVisualState') {
        $seqCore=$new.Members | Where-Object { $_.Identifier.ValueText -ceq 'MeduziEventSequenceCore' }
        $seqView=$new.Members | Where-Object { $_.Identifier.ValueText -ceq 'meduziSequence' }
        if (($seqCore.DescendantTokens().Text -join '') -cne 'privatesealedclassMeduziEventSequenceCore{privateuintlastMeduziEventSequence;internaluintCurrent{get{returnlastMeduziEventSequence;}}internaluintNext(){returnunchecked(++lastMeduziEventSequence);}}' -or
            ($seqView.DescendantTokens().Text -join '') -cne 'privateuintmeduziSequence{get{returnmeduziEventSequenceCore.Current;}}' -or
            $retained.Shape -cnotcontains 'private readonly MeduziEventSequenceCore meduziEventSequenceCore = new MeduziEventSequenceCore()') {throw 'Meduzi sequence owner'}
        $retained=@($retained | Where-Object Name -cne 'meduziEventSequenceCore')+@([pscustomobject]@{Shape='private uint meduziSequence'})
    }
    if(Compare-Object $prior.Shape ($inside.Shape+@($retained | ForEach-Object Shape)) -CaseSensitive){throw "field mismatch $file"}
    $equipmentTicks = 'TickPlayerJetpack','TickPlayerBattleStandard'
    $a=@($old.Members|Where-Object {$_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Identifier.Text -cnotin $equipmentTicks}|ForEach-Object ToString)
    $methodOwner=$new
    if ($split) {
        $rel=[IO.Path]::GetRelativePath($root,$currentPath).Replace('\','/')
        $baseline=git --no-optional-locks -C $root show ($split.Pin+':'+$rel)
        if ($LASTEXITCODE) {throw "Missing differential baseline $rel"}
        $methodOwner=Parse ($baseline -join [char]10)
        $state=$methodOwner.Members | Where-Object { $_.Identifier.Text -ceq $type }
        foreach ($gate in $split.Gates) {
            & pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot "$gate.ps1")
            if ($LASTEXITCODE) {throw "Current $type differential: $gate"}
        }
    }
    $b=@($methodOwner.Members|Where-Object {$_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_ -ne $state -and $_ -ne $seqCore -and $_ -ne $seqView -and $_.Identifier.Text -cnotin $equipmentTicks}|ForEach-Object ToString)
    if ($type -ceq 'GunLightState') {
        # The W18 adapter check preserves the complete shared anchor method, and W4
        # executes both real consumers and its rejection/visibility mutants.
        $extra=@($methodOwner.Members | Where-Object {$_.Identifier.Text -ceq 'TryResolveRemoteGunEffectAnchor'})
        if ($extra.Count -ne 1) {throw 'Missing shared gun effect adapter'}
        $b=@($b|Where-Object {$_ -cne $extra[0].ToString()}|ForEach-Object {$_.Replace('TryResolveRemoteGunEffectAnchor(', 'TryGetRemoteGunEffectAnchor(')})
    }
    $afterSurface=($b -join '|').Replace("$ref.",'')
    if($type -ceq 'MeduziVisualState'){$afterSurface=$afterSurface.Replace('meduziEventSequenceCore.Next()','++meduziSequence')}
    # The ghost case compares signatures, forwarding and historical helper bodies above.
    if($type -cne 'GhostInputState' -and ($a -join '|') -cne $afterSurface){throw "method mismatch $file"}
    if($type -ceq 'GhostInputState'){'PASS N1 ghost: 4 signatures and historical bodies, 3 private counters, isolated two-instance C#5 fixture'}
    $before+=$prior.Count;$after+=$now.Count;$moved+=$inside.Count
}
if($before -ne 62 -or $after -ne 17 -or $moved -ne 54){throw 'field count'}
"PASS N1 $before -> $after, $moved fields in 9 containers; equipment ticks covered separately by R14A"
foreach($name in 'test_r14_a_companions','test_dagger_reticles_alloc','test_r11_c_blackholepresentat','test_plan_916_meduzi_audio'){
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot $(switch -Exact ($name) { 'test_dagger_reticles_alloc' {'../Diagnostics/test_dagger_reticles_alloc.ps1';break} 'test_plan_916_meduzi_audio' {'../Presentation/test_plan_916_meduzi_audio.ps1';break} 'test_r11_c_blackholepresentat' {'../Networking/test_r11_c_blackholepresentat.ps1';break} 'test_r14_a_companions' {'../Networking/test_r14_a_companions.ps1';break} default {"$name.ps1"} }))
    if($LASTEXITCODE){throw $name}
}
