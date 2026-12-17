#requires -Version 7
# F3: compare the three state extractions against the pre-refactor partials. No build output.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../src'))
$repo = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    foreach ($diag in $tree.GetDiagnostics()) { throw $diag.ToString() }
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}

function InstanceFields($owner) {
    foreach ($member in $owner.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Modifiers.ValueText -notcontains 'static' -and $member.Modifiers.ValueText -notcontains 'const') {
            foreach ($var in $member.Declaration.Variables) {
                [pscustomobject]@{ Name = $var.Identifier.ValueText; Field = $member }
            }
        }
    }
}

# Replay only the reviewed owner-migration hunks backwards, in memory. Compare each
# live postimage before replacing it: neither the working copy nor a moving HEAD
# supplies expected code. All other live lines remain for the original differential.
function Project-PriorOwners([string]$root,[string]$file,[string]$source) {
    $path=[IO.Path]::GetRelativePath($root,$file).Replace('\','/')
    $delta=@(git --no-optional-locks -C $root diff --no-ext-diff --no-textconv --no-color --unified=0 380f8a1a 57ca09e67 -- $path)
    if ($LASTEXITCODE) {throw "Cannot inspect owner migration: $path"}
    $changes=@(); $h=$null
    foreach ($line in $delta) {
        if ($line -cmatch '^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@') {
            $n=if($Matches[2] -eq '0'){[int]$Matches[1]}else{[int]$Matches[1]-1}
            $h=@{At=$n; Before=[Collections.Generic.List[string]]::new(); After=[Collections.Generic.List[string]]::new()}
            $changes+=,$h
        } elseif($h -and $line.StartsWith('+')) {$h.After.Add($line.Substring(1))}
        elseif($h -and $line.StartsWith('-')) {$h.Before.Add($line.Substring(1))}
    }
    $lines=[Collections.Generic.List[string]]::new([string[]]($source.Replace([string][char]13,'').Split([char]10)))
    for($k=$changes.Count-1;$k -ge 0;$k--) {
        $h=$changes[$k]
        for($j=0;$j -lt $h.After.Count;$j++) {
            if($lines[$h.At+$j] -cne $h.After[$j]) {throw "Owner migration changed: ${path}:$($h.At+$j+1)"}
        }
        $lines.RemoveRange($h.At,$h.After.Count); $lines.InsertRange($h.At,$h.Before)
    }
    $lines -join [char]10
}
# Check the bodies of out-of-file owners too, not only the new call sites.
function Confirm-Core([string]$root,$files,[string]$leaf,[string]$type) {
    $f=@($files | Where-Object Name -ceq $leaf); if($f.Count -ne 1){throw "Missing $leaf"}
    $path=[IO.Path]::GetRelativePath($root,$f[0].FullName).Replace('\','/')
    $pin=@(git --no-optional-locks -C $root show "57ca09e67:$path"); if($LASTEXITCODE){throw "Missing pinned $path"}
    $code=@(($pin -join [char]10),([IO.File]::ReadAllText($f[0].FullName).Replace([string][char]13,'')))
    $nodes=@(foreach($s in $code) {
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s)
        $m=@($t.GetRoot().DescendantNodes() | Where-Object {$_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type})
        if($m.Count -ne 1){throw "Missing $type in $path"}; $m[0].ToString()
    })
    if($nodes[0] -cne $nodes[1]) {throw "Core implementation drift: $type"}
}

foreach($pair in @(
    @('EtgMultiplayerBossMusicPlaybackCore.cs','BossMusicPlaybackCore'),
    @('EtgMultiplayerBossFlagProgress.cs','CoopPastRewardExitWaitCore'),
    @('EtgMultiplayerTerminalCoordination.cs','TerminalReplaySettlementCore'),
    @('EtgMultiplayerLifecycle.cs','VictorySettlementRequestGateCore'),
    @('EtgMultiplayerScoreboard.cs','SettlementDisplayStateCore'),
    @('EtgMultiplayerFloorArrivalHandoffCore.cs','FloorArrivalHandoffCore'))) {
    Confirm-Core $repo $sourceFiles $pair[0] $pair[1]
}

function Check-State($name, $refName, $expected, $moved) {
    $path = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $baseline = git --no-optional-locks -C $repo show "38454ccd:$path"
    if ($LASTEXITCODE) { throw "Missing F3 baseline: $path" }
    $old = Plugin ($baseline -join "`n")
    $found = @($sourceFiles | Where-Object Name -ieq "EtgMultiplayer$name.cs")
    if ($found.Count -ne 1) { throw "Expected one EtgMultiplayer$name.cs in src, found $($found.Count)" }
    $live=[IO.File]::ReadAllText($found[0].FullName)
    $new = Plugin (Project-PriorOwners $repo $found[0].FullName $live)
    $type = $name + 'State'
    $state = @($new.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($state.Count -ne 1 -or $state[0].Modifiers.ToString() -cne 'private sealed') { throw $type }
    $before = @(InstanceFields $old)
    $direct = @(InstanceFields $new)
    $nested = @(InstanceFields $state[0])
    $holder = @($direct | Where-Object Name -CEQ $refName)
    if ($holder.Count -ne 1 -or $holder[0].Field.ToString() -cne "private readonly $type $refName = new $type();") {
        throw "Missing readonly field: $refName"
    }
    if ($before.Count -ne $expected -or $nested.Count -ne $moved -or $direct.Count -ne ($expected - $moved + 1)) {
        throw "Wrong field counts: $name"
    }
    foreach ($item in $before) {
        $match = @(($direct + $nested) | Where-Object Name -CEQ $item.Name)
        if ($match.Count -ne 1) { throw "Missing/duplicate $($item.Name)" }
        $want = $item.Field.ToString()
        if ($item.Name -cin $nested.Name) { $want = $want -creplace '^private ', 'public ' }
        if (($match[0].Field.ToString() -replace '\s+', ' ') -cne ($want -replace '\s+', ' ')) {
            throw "Changed declaration/initializer: $($item.Name)"
        }
    }
    # Removing the new receiver must leave all existing methods, including resets, unchanged.
    $oldMethods = @($old.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
    $newMethods = @($new.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
    if ($oldMethods.Count -ne $newMethods.Count) { throw "Method count: $name" }
    $uses = 0
    foreach ($index in 0..($oldMethods.Count - 1)) {
        $method = $newMethods[$index]
        if ($method.ToString().Replace("$refName.", '') -cne $oldMethods[$index].ToString()) {
            throw "Changed logic: $($method.Identifier)"
        }
        foreach ($node in $method.DescendantNodes()) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
                $node.Identifier.ValueText -cin $nested.Name) {
                if (!$node.Parent.ToString().EndsWith("$refName.$($node.Identifier.ValueText)")) {
                    throw "Unqualified reference: $node"
                }
                $uses++
            }
        }
    }
    "PASS $name direct=$($before.Count)->$($direct.Count) moved=$moved uses=$uses net=$($moved - 1)"
}

Check-State PastScene pastState 122 68
Check-State CoopPastDuel duelState 49 38
Check-State SequentialPasts seqPastState 38 32
