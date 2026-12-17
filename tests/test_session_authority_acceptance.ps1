#requires -Version 7.3
# #2483: run the production guard, then reuse exactly that guard against in-memory
# changes to the real core and access layer. No mutant is emitted or executed.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_session_state_sites.ps1') -ExpectWrites 0

$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in Get-EtgmSourceFile $src) { $byLeaf.Add($file.Name, $file.FullName) }
$coreFile = $byLeaf['EtgMultiplayerSessionAuthorityCore.cs']
$accessFile = $byLeaf['EtgMultiplayerSessionAuthorityAccess.cs']
$coreText = [IO.File]::ReadAllText($coreFile)
$accessText = [IO.File]::ReadAllText($accessFile)
function Test-SessionControl([string]$Extra, [string]$Core=$coreText, [string]$Access=$accessText) {
    $control = New-TestInputIndex -VirtualSource @(
        @{ Path=$coreFile; Text=$Core }
        @{ Path=$accessFile; Text=$Access }
        @{ Path=(Join-Path $src 'EtgMultiplayerControl.cs'); Text="namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $Extra } }" }
    )
    Assert-SessionSites $control @{}
}

# Same-named state on another object, locals, comments and strings are not writes.
Test-SessionControl -Extra @'
    class Receipt { internal uint sessionEpoch; }
    void Copy(Receipt receipt, uint sessionEpoch) {
        receipt.sessionEpoch = sessionEpoch++; // mySlot++;
        string note = "sessionStarted = true;";
        object other = typeof(Receipt).GetField("unrelated");
    }
'@

$cases = @(
    foreach ($name in $names) {
        @{ Reason='SESSION_WRITE'; Extra="void Change() { this.$name = default($($types[$name])); }" }
    }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { hosting = sessionStarted = true; }' }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { (this.\u006dyFloor) += 1; }' }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { ++mySlot; }' }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { hostFloorCounter--; }' }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { Touch(ref sessionEpoch); } void Touch(ref uint e) {}' }
    @{ Reason='SESSION_WRITE'; Extra='void Change() { Touch(out mySlot); } void Touch(out byte s) { s=0; }' }
    @{ Reason='SESSION_ALIAS'; Extra='private bool hosting;' }
    @{ Reason='SESSION_ALIAS'; Access=$accessText.Replace('return sessionAuthority.MySlot; }','return sessionAuthority.MySlot; } set { sessionAuthority.AssignSlot(value); }') }
    @{ Reason='SESSION_ACCESS'; Access=$accessText.Replace('private uint sessionEpoch','private void Write(byte s) { sessionAuthority.AssignSlot(s); } private uint sessionEpoch') }
    @{ Reason='SESSION_CORE'; Core=$coreText.Replace('private byte mySlot;', 'internal byte mySlot;') }
    @{ Reason='SESSION_CORE'; Core=$coreText.Replace('return mySlot; }','return mySlot; } set { mySlot = value; }') }
    @{ Reason='SESSION_CORE'; Core=$coreText.Replace('private byte mySlot;', 'private byte mySlot; internal void MigrationSetMySlot(byte s) { mySlot = s; }') }
    @{ Reason='SESSION_CORE'; Core=$coreText.Replace('private byte mySlot;', 'private byte mySlot; private void Stage(byte s) { mySlot = s; }') }
    @{ Reason='SESSION_COMMAND'; Extra='void Stage(byte s) { sessionAuthority.AssignSlot(s); }' }
    @{ Reason='SESSION_ESCAPE'; Extra='void Change() { sessionAuthority.mySlot = 1; }' }
    @{ Reason='SESSION_ESCAPE'; Extra='void Change() { var copy = sessionAuthority; copy.ReleaseSlot(); }' }
    @{ Reason='SESSION_ESCAPE'; Extra='void Change() { sessionAuthority = null; }' }
    @{ Reason='SESSION_ESCAPE'; Extra='void Change() { typeof(SessionAuthorityCore).GetField("mySlot").SetValue(sessionAuthority, (byte)3); }' }
    @{ Reason='SESSION_REFLECTION'; Extra='void Change() { GetType().GetField("session" + "Authority").SetValue(this, null); }' }
    @{ Reason='SESSION_REFLECTION'; Extra='void Change(object target) { const string key = "\u006dySlot"; target.GetType().GetField(key).SetValue(target, (byte)3); }' }
    @{ Reason='SESSION_REFLECTION'; Extra='void Change() { GetType().GetProperty("hosting").SetValue(this, true, null); }' }
)
$rejected = 0
foreach ($case in $cases) {
    $reason = $case.Reason
    $case.Remove('Reason')
    try { Test-SessionControl @case }
    catch {
        if ($_.Exception.Message -notlike "$reason *") { throw }
        $rejected++
        continue
    }
    throw "Negative control $($rejected + 1) escaped $reason"
}
"PASS A6 controls: positive=1 rejected=$rejected/$($cases.Count)"

# The three C# 5 fixtures own their individual temporary directories; discovery
# inspects build inputs without executing the product build.
$suites = 'session_authority_core','session_authority_run','session_authority_connection','stage6_16_build_source_discovery'
foreach ($suite in $suites) {
    $script = Join-Path $PSScriptRoot "test_$suite.ps1"
    if ($suite -eq 'session_authority_run') {
        # A4 still expects flat inputs. Adapt only its two selectors and the equivalent
        # reset command in memory, preserving the real sources, order checks and fixture.
        $a4 = [IO.File]::ReadAllText($script)
        $adapters = [ordered]@{
            'Get-SessionAuthorityProjection $src' = 'Get-SessionAuthorityProjection (Split-Path -Parent $coreFile)'
            'Join-Path $src "EtgMultiplayer$unit.cs"' = '$byLeaf["EtgMultiplayer$unit.cs"]'
            "'sinceLastRx=999f;'" = "'connectionState.SetSinceLastRx(999f);'"
        }
        foreach ($key in $adapters.Keys) {
            if ([regex]::Matches($a4, [regex]::Escape($key)).Count -ne 1) { throw "Unexpected A4 selector or anchor: $key" }
            $a4 = $a4.Replace($key, $adapters[$key])
        }
        $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseInput($a4, $script, [ref]$null, [ref]$errors)
        if ($errors.Count) { throw $errors[0] }
        & $ast.GetScriptBlock()
        $code = $LASTEXITCODE
        "test_$suite.ps1 (in-memory adapter: nested inputs + ConnectionStateCore) fixture exit=$code"
    } else {
        & pwsh -NoProfile -File $script
        $code = $LASTEXITCODE
        "test_$suite.ps1 exit=$code"
    }
    if ($code -ne 0) { throw "A6 offline suite failed: $suite exit=$code" }
}
"SESSION_AUTHORITY_ACCEPTANCE PASS guard=1 suites=$($suites.Count) negative=$rejected build=NOT_RUN game=NOT_RUN"
