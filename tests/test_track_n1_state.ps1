#requires -Version 7
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in Get-EtgmSourceFile (Join-Path $root 'src')) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$owners=[ordered]@{
    'src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerJetpack.cs' = @('JetpackState', 'jetpackSequence jetpackLastInstance jetpackNextSample jetpackSent jetpackAbsentRepeats jetpackSourceRoot jetpackTemplate jetpackSourceSprites jetpackSourceAnimators jetpackViews')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerPlayerBattleStandard.cs' = @('BattleStandardState', 'battleStandardSequence battleStandardNextSample battleStandardWasPresent battleStandardSent battleStandardAbsentRepeats battleStandardTemplate battleStandardViews')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerDaggerReticles.cs' = @('DaggerState', 'daggerOwners daggerViews daggerReplay daggerSamples daggerUsed daggerKeys daggerIds daggerSequence daggerTimer daggerObservationErrors daggerResourceErrors')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerSpectres.cs' = @('SpectreState', 'spectrePhaseLedger spectreBehaviors spectrePollTimer')
    'src/Presentation/EtgMultiplayerMeduziVisuals.cs' = @('MeduziVisualState', 'meduziVisualSequences meduziGunApplied meduziLastCapturedFlags meduziProbeLogged meduziNormalMaterials meduziTransparentApplied meduziPendingVisuals meduziPendingExpired meduziVisualFrames meduziShadowFrames meduziBodyTraceAt')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGunLight.cs' = @('GunLightState', 'gunLightSources gunLightViews gunLightSequence')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerDropInfoToggle.cs' = @('DropInfoToggleState', 'dropInfoToggleNoticeUntil dropInfoToggleNoticeText dropInfoToggleNoticeStyle')
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGhostInput.cs' = @('GhostInputState', 'ghostBlankUseBlocked ghostItemUseBlocked ghostItemInputBlocked')
    'src/Presentation/EtgMultiplayerInstantSingleVisual.cs' = @('InstantSingleVisualState', 'instantVisualFree instantSingleVisualSequence instantSingleVisualSeen')
}

function Parse($text) {
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$opts)
    if (@($tree.GetDiagnostics()).Count) {throw ($tree.GetDiagnostics() -join ';')}
    ($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' })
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
$before=$after=$moved=0
foreach($file in $owners.Keys){
    $type,$names=$owners[$file]
    $ref=[char]::ToLowerInvariant($type[0])+$type.Substring(1)
    $raw=git --no-optional-locks -C $root show "f505da08:$file"
    if($LASTEXITCODE){throw $file}
    $old=Parse ($raw -join [char]10)
    $currentPath=$byLeaf.get_Item([IO.Path]::GetFileName($file))
    $new=Parse ([IO.File]::ReadAllText($currentPath))
    $state=$new.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $type }
    if($state.Modifiers.ToString() -cne 'private sealed'){throw $type}
    $prior=@(Fields $old);$now=@(Fields $new);$inside=@(Fields $state)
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
    $a=@($old.Members|Where-Object {$_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]}|ForEach-Object ToString)
    $b=@($new.Members|Where-Object {$_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_ -ne $state -and $_ -ne $seqCore -and $_ -ne $seqView}|ForEach-Object ToString)
    $afterSurface=($b -join '|').Replace("$ref.",'')
    if($type -ceq 'MeduziVisualState'){$afterSurface=$afterSurface.Replace('meduziEventSequenceCore.Next()','++meduziSequence')}
    if(($a -join '|') -cne $afterSurface){throw "method mismatch $file"}
    $before+=$prior.Count;$after+=$now.Count;$moved+=$inside.Count
}
if($before -ne 62 -or $after -ne 17 -or $moved -ne 54){throw 'field count'}
"PASS N1 $before -> $after, $moved fields in 9 containers; C#5 method equivalence"
foreach($name in 'test_r14_a_companions','test_dagger_reticles_alloc','test_r11_c_blackholepresentat','test_plan_916_meduzi_audio'){
    & pwsh -NoProfile -File (Join-Path $PSScriptRoot "$name.ps1")
    if($LASTEXITCODE){throw $name}
}
