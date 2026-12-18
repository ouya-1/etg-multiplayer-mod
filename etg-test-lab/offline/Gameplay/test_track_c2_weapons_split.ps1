$ErrorActionPreference = 'Stop'
$env:GIT_OPTIONAL_LOCKS = '0'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Join-Path $root 'src'
. (Join-Path $root 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $source) { $byLeaf.Add($item.Name, $item.FullName) }
$basePath = 'src/EtgMultiplayerWeapons.cs'
$names = @('Weapons','WeaponDescriptorWire','WeaponRemoteOperation','WeaponRemoteVisual',
    'WeaponNativeVfx','WeaponReloadScene','WeaponLifeOrb','WeaponRefactorRules')
$anchors = @('WriteWeaponFooter','BuildWeaponDescriptor','IngestRemoteGunOperation',
    'UpdateRemoteGunVisual','ReplayRemoteGunVfx','ReplayRemoteReloadScene','ReplayRemoteLifeOrb')
$nl = [string][char]10
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Read-Class([string]$body, [string]$label, [string]$expected) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $body, $options, $label, [Text.Encoding]::UTF8, [Threading.CancellationToken]::None)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "$label has C#5 syntax errors: $errors" }
    $space = $tree.GetRoot().Members[0]
    $type = $space.Members[0]
    if ($tree.GetRoot().Members.Count -ne 1 -or $space.Name.ToString() -cne 'EtgMultiplayer' -or
        $space.Members.Count -ne 1 -or $type.Identifier.ValueText -cne $expected) {
        throw "$label has wrong namespace/type"
    }
    $type
}

# Project the actual W12 owners. Keep the historical ordered-field and exact-member
# checks below: a later move does not by itself certify any other split-era drift.
$opPath = $byLeaf.get_Item('EtgMultiplayerWeaponRemoteOperation.cs')
$opType = Read-Class ([IO.File]::ReadAllText($opPath)) $opPath 'RemoteGunOperationPlayback'
$leasePath = $byLeaf.get_Item('EtgMultiplayerPlayerShotLease.cs')
$leaseType = Read-Class ([IO.File]::ReadAllText($leasePath)) $leasePath 'EtgMultiplayerPlugin'
if ($opType.Modifiers.ToString() -cne 'internal static') { throw 'Incorrect playback owner modifiers' }
$relocatedRecords = @(foreach ($name in 'RemoteGunOperation','RemoteReloadOrigin') {
    $hits = @($leaseType.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1 -or $hits[0].Modifiers.ToString() -cne 'internal sealed') { throw "Missing original nested record $name" }
    $hits[0]
})
"Current W12 C#5 playback owner: $($opType.Identifier), original plugin record types=$($relocatedRecords.Count)"

$baselineText = @(git -C $root -c core.fsmonitor=false --no-pager show "68f9f7f9:$basePath")
if ($LASTEXITCODE -ne 0 -or $baselineText.Count -ne 6087) { throw 'Baseline 68f9f7f9 not available' }
$baseline = Read-Class ($baselineText -join $nl) $basePath 'EtgMultiplayerPlugin'
$expectedMembers = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
foreach ($m in $baseline.Members) {
    $body = $m.ToString()
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
        switch ($m.Identifier.ValueText) {
            'WeaponFooterValid' {
                $old = 'data.Length >= WeaponFooterOffset + WeaponFooterSize' + $nl +
                    '                && data[WeaponFooterOffset] == ProtocolRevision'
                $new = 'WeaponRefactorRules.FooterMatches(data, WeaponFooterOffset, WeaponFooterSize,' + $nl +
                    '                ProtocolRevision)'
                if (!$body.Contains($old)) { throw 'baseline footer text mismatch' }
                $body = $body.Replace($old, $new)
            }
            'ReloadSceneEventFresh' {
                if (!$body.Contains('lastPoseSequence = poseSequence;')) { throw 'baseline dedup text mismatch' }
                $body = $body.Replace('if (lastPoseSequence == poseSequence)',
                    'if (!WeaponRefactorRules.TryRecordReloadSceneSequence(ref lastPoseSequence, poseSequence))').
                    Replace('            lastPoseSequence = poseSequence;' + $nl, '')
            }
        }
    }
    if (!$expectedMembers.ContainsKey($body)) { $expectedMembers[$body] = 0 }
    $expectedMembers[$body]++
}
$fields = @($baseline.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
} | ForEach-Object { $_.ToString() })
$memberCount = 0
$paths = @()
for ($i = 0; $i -lt $names.Count; $i++) {
    $leaf = 'EtgMultiplayer' + $names[$i] + '.cs'
    $path = $byLeaf.get_Item($leaf)
    $paths += [IO.Path]::GetRelativePath($root, $path).Replace('\', '/')
    $lineCount = [IO.File]::ReadAllLines($path).Length
    if ($lineCount -gt 2000) { throw "$leaf exceeds 2000 lines: $lineCount" }
    $typeName = if ($i -eq 7) { 'WeaponRefactorRules' } elseif ($i -eq 2) { 'RemoteGunOperationPlayback' } else { 'EtgMultiplayerPlugin' }
    $type = Read-Class ([IO.File]::ReadAllText($path).Replace([string][char]13, '')) $leaf $typeName
    "C#5 $leaf lines=$lineCount"
    if ($i -eq 7) { continue }
    $expectedModifiers = if ($i -eq 2) { 'internal static' } else { 'public partial' }
    if ($type.Modifiers.ToString() -cne $expectedModifiers) { throw "$leaf changed owner modifiers" }
    $present = @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } |
        ForEach-Object { $_.Identifier.ValueText })
    if ($present -cnotcontains $anchors[$i]) { throw "$leaf missing native anchor $($anchors[$i])" }
    $currentFields = @($type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
    } | ForEach-Object { $_.ToString() })
    if ($i -eq 0) {
        if (($fields -join $nl) -cne ($currentFields -join $nl)) { throw 'Field declaration/order changed' }
        foreach ($anchor in @('IngestWeaponFooter','WeaponFooterValid','InstallGunPresentationHooks')) {
            if ($present -cnotcontains $anchor) { throw "Root missing $anchor" }
        }
    } elseif ($currentFields.Count) { throw "$leaf moved plugin fields out of root" }
    $members = @($type.Members)
    if ($i -eq 2) { $members += $relocatedRecords }
    foreach ($m in $members) {
        $body = $m.ToString()
        if (!$expectedMembers.ContainsKey($body) -or $expectedMembers[$body] -le 0) {
            throw "Unexpected member in $leaf at $($m.GetLocation().GetLineSpan().StartLinePosition.Line + 1)"
        }
        $expectedMembers[$body]--
        $memberCount++
    }
}
if (@($expectedMembers.Values | Where-Object { $_ -ne 0 }).Count) { throw 'Missing baseline members' }
"C#5 member integrity: $memberCount members, $($fields.Count) ordered fields, 2 expected delegation edits"
git -C $root -c core.fsmonitor=false --no-pager diff --check -- @paths
if ($LASTEXITCODE -ne 0) { throw 'Scoped git diff --check failed' }

$csc = Join-Path ([Environment]::GetFolderPath('Windows')) 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw '.NET Framework csc is required' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('.track-c2-weapon-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $scratch
    $env:TMP = $scratch
    $fixture = Join-Path $scratch 'Fixture.cs'
    @'
using System;
using EtgMultiplayer;
internal static class Fixture
{
    private static int checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        ++checks;
    }
    private static void Main()
    {
        const int offset = 32, size = 42;
        const byte rev = 255;
        byte[] exact = new byte[offset + size];
        Check(!WeaponRefactorRules.FooterMatches(exact, offset, size, rev), "wrong revision");
        exact[offset] = rev;
        Check(WeaponRefactorRules.FooterMatches(exact, offset, size, rev), "exact footer");
        byte[] cut = new byte[offset + size - 1];
        cut[offset] = rev;
        Check(!WeaponRefactorRules.FooterMatches(cut, offset, size, rev), "truncated footer");
        Check(!WeaponRefactorRules.FooterMatches(new byte[0], offset, size, rev), "empty");
        byte[] tail = new byte[offset + size + 30];
        tail[offset] = rev;
        Check(WeaponRefactorRules.FooterMatches(tail, offset, size, rev), "append-only tail");
        Check(!WeaponRefactorRules.FooterMatches(tail, offset + 1, size, rev), "pinned revision offset");
        uint? last = null;
        Check(WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, 0u) && last == 0u, "first zero");
        Check(!WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, 0u) && last == 0u, "same sample");
        Check(WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, uint.MaxValue) && last == uint.MaxValue,
            "distinct");
        Check(WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, 0u) && last == 0u, "wrap");
        last = 9u;
        Check(WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, 4u) && last == 4u, "not a freshness window");
        Check(!WeaponRefactorRules.TryRecordReloadSceneSequence(ref last, 4u), "duplicate after reordering");
        Console.WriteLine("Framework C#5 pure rules: checks={0} failures=0", checks);
    }
}
'@ | Set-Content -LiteralPath $fixture -Encoding utf8
    $exe = Join-Path $scratch 'Fixture.exe'
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $byLeaf.get_Item('EtgMultiplayerWeaponRefactorRules.cs') $fixture
    if ($LASTEXITCODE -ne 0) { throw "Framework csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Fixture failed: $LASTEXITCODE" }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
'Track C2 PASS'
