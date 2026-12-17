#requires -Version 7
# P3: compare every member against the frozen pre-move tree, including reset branches.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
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
$members = @()
foreach ($case in @(@('EnemyStatus',19,7,35,'ResetEnemyStatusState'),@('MimicBeam',25,9,49,'ClearMimicBeams'),@('Bosses',79,52,69,'ClearBossState'))) {
    $unit,$before,$after,$size,$reset = $case
    $type = $unit + 'State'
    $field = $type.Substring(0,1).ToLowerInvariant() + $type.Substring(1)
    $path = "src/Gameplay/Combat/EtgMultiplayer$unit.cs"
    $old = git --no-lazy-fetch -C $root show "ac2ac2143113a650751ae152c129841ad94aa7e5:$path"
    if ($LASTEXITCODE) { throw "Missing P3 baseline $path" }
    $a = Plugin ($old -join "`n")
    $b = Plugin ((Get-Content -LiteralPath "$root/$path") -join "`n")
    $left = Fields $a
    $right = Fields $b
    if ($unit -ceq 'Bosses') {
        # Reverse V8 C3 only after checking the physical owner and all three slots.
        $intro = @($b.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'meduziIntroCore' })
        if ($right.Count -ne 50 -or $intro.Count -ne 1 -or
            $intro[0].ToString() -cne 'private readonly MeduziIntroCore meduziIntroCore = new MeduziIntroCore();') { throw 'C3 owner' }
        $c3 = Plugin (Get-Content -Raw "$root/src/Gameplay/Combat/EtgMultiplayerMeduziIntroCore.cs")
        $slots = Fields ($c3.Members | Where-Object { $_.Identifier.ValueText -ceq 'MeduziIntroCore' })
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
    if ($methods.Count -ne $current.Count -or $methods.Identifier.ValueText -cnotcontains $reset) { throw "$unit reset missing" }
    for ($i=0;$i -lt $methods.Count;$i++) {
        $body = $current[$i].ToString()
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
$code = @"
using System.Collections.Generic;
public class P3 {
    const int EnemyStatusSendLimit=60, EnemyStatusRecordSize=17, MaxPeers=4;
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
