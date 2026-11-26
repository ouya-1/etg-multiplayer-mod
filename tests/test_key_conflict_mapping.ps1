#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'),
    [string]$GameDirectory = (Join-Path $PSScriptRoot '../..')
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDirectory 'EtG_Data/Managed'
$game = [Reflection.Assembly]::LoadFrom((Join-Path $managed 'Assembly-CSharp.dll'))
$unity = [Reflection.Assembly]::LoadFrom((Join-Path $managed 'UnityEngine.CoreModule.dll'))
$type = Add-Type -Path (Join-Path $SourceDirectory 'EtgMultiplayerKeyConflict.cs') -PassThru -ReferencedAssemblies @(
    $game.Location, $unity.Location, "$PSHOME/ref/mscorlib.dll", "$PSHOME/ref/System.Runtime.dll", "$PSHOME/ref/System.Collections.dll"
)
$matches = $type.GetMethod('Matches', [Reflection.BindingFlags]'NonPublic,Static')
$overlaps = $type.GetMethod('Overlaps', [Reflection.BindingFlags]'NonPublic,Static')
$codes = [InControl.KeyInfo].GetField('keyCodes', [Reflection.BindingFlags]'NonPublic,Instance')
$failures = 0
$pairs = 0
# Use InControl's actual table, not a second list of aliases. No Unity input, UI or settings calls.
foreach ($row in [InControl.KeyInfo]::KeyList) {
    if ($row.Key -eq [InControl.Key]::None) { continue }
    foreach ($code in $codes.GetValue($row)) {
        $pairs++
        if (!$matches.Invoke($null, @($row.Key, $code))) { "FAIL native mapping $($row.Key) -> $code"; $failures++ }
    }
}
$grave = [InControl.KeyCombo]::With([InControl.Key]::Backquote)
$chord = [InControl.KeyCombo]::With([InControl.Key]::Control, [InControl.Key]::Backquote).AndNot([InControl.Key]::RightControl)
$cases = @(
    @($grave, [UnityEngine.KeyCode]::BackQuote, $true), @($grave, [UnityEngine.KeyCode]::Quote, $false),
    @($chord, [UnityEngine.KeyCode]::BackQuote, $true), @($chord, [UnityEngine.KeyCode]::LeftControl, $true),
    @($chord, [UnityEngine.KeyCode]::RightControl, $false), @($chord, [UnityEngine.KeyCode]::None, $false)
)
foreach ($case in $cases) {
    if ($overlaps.Invoke($null, @($case[0], $case[1])) -ne $case[2]) { "FAIL combo key=$($case[1]) expected=$($case[2])"; $failures++ }
}
"KEY_CONFLICT nativePairs=$pairs comboChecks=$($cases.Count) failures=$failures"
if ($failures) { exit 1 }
