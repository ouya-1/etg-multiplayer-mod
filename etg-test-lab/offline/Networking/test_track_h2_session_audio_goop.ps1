#requires -Version 7.0
# Offline Track H2. The four suites dot-source only the shared input/compiler helpers.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')

function Get-H2UnitIndex([string]$SourceDirectory) {
    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in Get-EtgmSourceFile $SourceDirectory) {
        $files.Add($file.Name, $file.FullName) # Reject ambiguous leaf names; get_Item rejects missing ones.
    }
    $files
}

# The historical Goop fixtures inline the plugin/state and project the actual owner members.
# Pull only called commands/views and their transitive, same-owner declarations;
# unrelated native hooks have no implementation in these memory-only fixtures.
function Get-H2GoopUnitMembers($Index, [string]$Unit, [switch]$NamespaceTypes) {
    $path = $Index.get_Item("EtgMultiplayer$Unit.cs")
    $opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opt).GetRoot()
    if ($root.ContainsDiagnostics -or $root.Members[0].Members.Count -ne 1) { throw "Invalid fixture input: $path" }
    if ($NamespaceTypes) { return $root.Members[0].Members }
    $root.Members[0].Members[0].Members
}
function Get-H2GoopCoreMembers($Index, [string]$Name, [string]$Receiver, [string]$Uses) {
    $owner = @(Get-H2GoopUnitMembers $Index $Name -NamespaceTypes:($Name -ceq 'GoopRepairWatermarkCore') |
        Where-Object { $_.Identifier.ValueText -ceq $Name })
    if ($owner.Count -ne 1) { throw "Missing or ambiguous $Name" }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches($Uses, "\b$Receiver\s*\.\s*(\w+)")) {
        [void]$names.Add($hit.Groups[1].Value)
    }
    $keep = [Collections.Generic.HashSet[int]]::new()
    do {
        $before = $keep.Count
        foreach ($member in $owner[0].Members) {
            $ids = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $member.Declaration.Variables.Identifier.ValueText
            } else { $member.Identifier.ValueText }
            foreach ($id in $ids) {
                if ($names.Contains($id) -and $keep.Add($member.SpanStart)) {
                    foreach ($token in $member.DescendantTokens()) { [void]$names.Add($token.ValueText) }
                }
            }
        }
    } while ($keep.Count -ne $before)
    if (!$keep.Count) { throw "No uses of $Name" }
    foreach ($member in $owner[0].Members) {
        # Caller-side aliases can also depend on the owner's shared timing constants.
        if ($keep.Contains($member.SpanStart) -or
            ($member.Modifiers.Text -ccontains 'const' -and $member.Modifiers.Text -ccontains 'internal')) { $member.ToString() }
    }
}
function Get-H2GoopCores($Index, [string]$Uses) {
    $receivers = [ordered]@{ GoopCaptureReplayCore='Capture'; GoopRepairWatermarkCore='(?:Repair|repair)' }
    foreach ($entry in $receivers.GetEnumerator()) {
        "private sealed class $($entry.Key) {"
        Get-H2GoopCoreMembers $Index $entry.Key $entry.Value $Uses
        '}'
    }
}

# Keep separate source units, /langversion:5, /optimize+ and Framework 4.x references.
# Emit only to memory and execute in this suite's isolated PowerShell 7 process.
function Invoke-H2Fixture([string]$Name, [string]$Fixture, [string[]]$Units, [switch]$Library) {
    foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
        Add-Type -Path (Join-Path $PSHOME "$dll.dll")
    }
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Fixture, $parse, "$Name.cs")
        foreach ($unit in $Units) {
            $path = (Get-TestInputPlainItem $unit).FullName
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parse, $path)
        }
    )
    $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath $fw)) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($file in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $fw $file))
    })
    $kind = if ($Library) { 'DynamicallyLinkedLibrary' } else { 'ConsoleApplication' }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithOptimizationLevel('Release')
    $program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Name, $trees, $refs, $options)
    $image = [IO.MemoryStream]::new()
    try {
        $result = $program.Emit($image)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($image.ToArray())
    } finally { $image.Dispose() }

    # Finish compiler cleanup before starting the fixture. Never collect or
    # subtract anything inside the original warmups or measured loops.
    [GC]::Collect()
    [GC]::WaitForPendingFinalizers()
    [GC]::Collect()
    if ($Library) {
        $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Run()
    } else {
        $status = $assembly.EntryPoint.Invoke($null,$null)
        if ($status -ne 0) { throw "$Name test exit $status" }
    }
}

if ($MyInvocation.InvocationName -eq '.') { return }

function Invoke-H2Suite([string]$File, [string]$Summary, [switch]$BeforeR28B) {
    $relative = @{
        'test_r23_a_session.ps1' = 'offline/Session/test_r23_a_session.ps1'
        'test_r23_b_authoredaudiocaptu.ps1' = 'offline/Presentation/test_r23_b_authoredaudiocaptu.ps1'
        'test_r24_a_pickups.ps1' = 'offline/World/test_r24_a_pickups.ps1'
        'test_r28_b_goop.ps1' = 'offline/World/test_r28_b_goop.ps1'
    }[$File]
    if (!$relative) { throw "Unknown H2 suite: $File" }
    # Canonical Networking and pending both have two directory levels below the lab.
    $lab = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
    $inputFile = Get-TestInputPlainItem (Join-Path $lab $relative)
    if ($inputFile -isnot [IO.FileInfo]) { throw "Expected a test script: $($inputFile.FullName)" }
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($arg in '-NoProfile','-NonInteractive','-File',$inputFile.FullName) { $start.ArgumentList.Add($arg) }
    if ($BeforeR28B) { $start.ArgumentList.Add('-BeforeR28B') }
    # Existing historical controls must use local blobs or fail; never fetch a missing pin.
    $start.Environment['GIT_NO_LAZY_FETCH'] = '1'
    $start.Environment['GIT_ALLOW_PROTOCOL'] = ''
    $start.Environment['GIT_OPTIONAL_LOCKS'] = '0'
    $process = [Diagnostics.Process]::Start($start)
    try {
        $out = $process.StandardOutput.ReadToEndAsync()
        $err = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $status = $process.ExitCode
        $lines = @(($out.GetAwaiter().GetResult() + [Environment]::NewLine +
                    $err.GetAwaiter().GetResult()) -split '\r?\n' | Where-Object { $_ -ne '' })
    } finally { $process.Dispose() }
    $valid = @($lines -cmatch $Summary).Count -eq 1
    if ($BeforeR28B) {
        # The old code must reach Main and fail an actual replay/settlement invariant.
        $valid = $valid -and $status -eq 1 -and !($lines -cmatch '^FAIL protocol$') -and
            ($lines -ccontains 'FAIL wrong floor polluted work') -and ($lines -ccontains 'FAIL active replay consumed lower cut')
    } else {
        $valid = $valid -and $status -eq 0 -and !($lines -cmatch '^FAIL ')
        if ($File -eq 'test_r23_b_authoredaudiocaptu.ps1') {
            $valid = $valid -and ($lines -cmatch '^warm=8192 roster=256 scans=0 enemyBytes=0 gunBytes=0 retireBytes=0$') -and
                ($lines -cmatch '^warm=8192 clientBytes=0$')
        }
    }
    if (!$valid) {
        $lines
        throw "Unexpected $File (BeforeR28B=$BeforeR28B) exit=$status or summary"
    }
    if ($BeforeR28B) {
        "EXPECTED 169d3f88 exit=$status " + ($lines -cmatch $Summary)[0]
        "EXPECTED replay failures: wrong floor polluted work; active replay consumed lower cut"
    } else { $lines }
}

$wire = 'wire=255 compat=410 nativeUnityExecution=false'
$goop = 'test_r28_b_goop.ps1'
$suites = @(
    @{ File = 'test_r23_a_session.ps1'; Summary = "^R23A PASS checks=[1-9]\d* failures=0 warm=8192 allocatedBytes=0 $wire$" }
    @{ File = 'test_r23_b_authoredaudiocaptu.ps1'; Summary = "^R23B checks=[1-9]\d* failures=0 allocatedBytes=0 $wire$" }
    @{ File = 'test_r24_a_pickups.ps1'; Summary = "^R24A checks=[1-9]\d* failures=0 warmIterations=8192 allocatedBytes=0 $wire$" }
    @{ File = $goop; Summary = "^R28B checks=[1-9]\d* failures=0 warm=8192 allocatedBytes=0 $wire network=false$" }
    @{ File = $goop; Summary = "^R28B checks=[1-9]\d* failures=[1-9]\d* warm=8192 allocatedBytes=\d+ $wire network=false$"; BeforeR28B = $true }
)
# Keep independent evidence, but never print PASS if any suite or control failed.
$failures = [Collections.Generic.List[string]]::new()
foreach ($suite in $suites) {
    try { Invoke-H2Suite @suite } catch { $failures.Add($_.Exception.Message) }
}
if ($failures.Count -gt 0) { throw "Track H2 failed: $($failures -join '; ')" }
'Track H2 PASS suites=4 negativeControls=1 warm=8192 allocatedBytes=0 wire=255 compat=410 C#5/CoreCLR'
