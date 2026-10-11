param([switch]$ExpectRegression)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required'}
$project=Split-Path -Parent $PSScriptRoot
$run=Join-Path $project ('build\settlement-styles-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null=New-Item -ItemType Directory $run
foreach($file in @('src\EtgMultiplayerScoreboard.cs','src\EtgMultiplayerTeamSettlement.cs','tests\SettlementStyleTests.cs')){Copy-Item (Join-Path $project $file) $run}
Copy-Item $PSCommandPath $run
$source=[IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerScoreboard.cs'))
$team=[IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerTeamSettlement.cs'))
function Extract([string]$text,[string]$name){
 $value=[regex]::Match($text,'(?ms)^        private [^\r\n]+ '+$name+'\([^)]*\).*?^        \}').Value
 if(!$value){throw "Extraction failed: $name"};return $value
}
$entry=Extract $source 'DrawSettlement'
$end=$entry.IndexOf('            // 【已停用绘制】')
if($end -lt 0){throw 'Styles entry boundary missing'}
$entry=$entry.Substring(0,$end).Replace('DrawSettlement()', 'DrawSettlementStyles()')+"`n        }"
$methods=$entry+"`n"+(Extract $source 'SettlementPanelScale')+"`n"+(Extract $source 'PickupNameStyle')
$flags=@()
if($team.Contains('bool TeamSettlementParticipant(')){
 $methods+="`n"+(Extract $team 'TeamSettlementParticipant');$flags=@('-define:PARTICIPANTS')
 if($team -notmatch 'if \(!TeamSettlementParticipant\(row\)\) continue;' -or $team -notmatch 'displayIndex\+\+' -or $team -notmatch '"cards=" \+ displayIndex') {throw 'Participant filtering not connected to team drawing'}
}
$generated=Join-Path $run 'Extracted.cs'
[IO.File]::WriteAllText($generated,"public partial class EtgMultiplayerPlugin {`n$methods`n}")
$exe=Join-Path $run 'SettlementStyles.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 @flags "-out:$exe" $generated (Join-Path $run 'SettlementStyleTests.cs')
if($LASTEXITCODE -ne 0){throw 'Test compilation failed'}
$output=(& $exe 2>&1|Out-String);$result=$LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $run 'result.log'),$output)
Write-Output $output
Get-ChildItem $run -File|Get-FileHash|ConvertTo-Json|Set-Content (Join-Path $run 'manifest.json')
Write-Output "SETTLEMENT-STYLE-EVIDENCE $run"
if($ExpectRegression){if($result -ne 1 -or !$output.Contains('FAIL first settlement style initialization')){throw 'Expected original NRE not reproduced'}}
elseif($result -ne 0){throw 'Settlement style regression failed'}
