#requires -Version 7.0
# I9: inspect only these partials, independently of other tracks in the worktree.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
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

$total = $direct = $moved = $refs = 0
foreach ($name in $plan.Keys) {
    $path = "src/Presentation/EtgMultiplayer$name.cs"
    $base = git --no-optional-locks -C $repo show "2a2f0359:$path"
    if ($LASTEXITCODE) { throw "Missing I9 baseline $path" }
    $lines = [IO.File]::ReadAllLines((Join-Path $repo $path))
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
"PASS I9: $($plan.Count) holders; direct $total -> $direct (net $($direct-$total)); moved $moved; method references $refs; ReinforcementVfx:42-43 intact"
