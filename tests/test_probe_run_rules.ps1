param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$script:checks = 0
$script:failures = 0
function Check-Equal($Name, $Actual, $Expected) {
    $script:checks++
    if ($Actual -cne $Expected) {
        $script:failures++
        Write-Output "FAIL $Name expected=[$Expected] actual=[$Actual]"
    } else { Write-Output "PASS $Name" }
}
$errors = $null
$runner = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'run_real_play_probe.ps1'), [ref]$null, [ref]$errors)
Check-Equal 'runner syntax' $errors.Count 0
$paymentGuards = @($runner.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Extent.Text.Contains("throw 'BossRushSkipPayment requires FullRun BossRush diagnostic mode.'")
}, $true))
Check-Equal 'one payment diagnostic guard' $paymentGuards.Count 1
$paymentGuard = [scriptblock]::Create($paymentGuards[0].Extent.Text)
foreach ($FullRun in @($false,$true)) {
    foreach ($FullRunRoute in @('Mainline','Abbey','BossRush')) {
        foreach ($BossRushSkipPayment in @($false,$true)) {
            $rejected=$false
            try { & $paymentGuard } catch { $rejected=$true }
            Check-Equal "payment mode $FullRun/$FullRunRoute/$BossRushSkipPayment" $rejected (
                $BossRushSkipPayment -and (-not $FullRun -or $FullRunRoute -ne 'BossRush'))
        }
    }
}
$assignments = @{}
foreach ($name in @('participantSaveDirectory','useProgression')) {
    $matches = @($runner.FindAll({
        param($node)
        $node -is [Management.Automation.Language.AssignmentStatementAst] -and
            $node.Left.Extent.Text -ceq ('$' + $name)
    }, $true))
    Check-Equal "one actual $name assignment" $matches.Count 1
    $assignments[$name] = [scriptblock]::Create($matches[0].Extent.Text)
}
foreach ($role in @('A','B','C','D')) {
    foreach ($FreshHost in @($false,$true)) {
        foreach ($HostSaveDirectory in @('', 'host-input')) {
            foreach ($ClientSaveDirectory in @('', 'client-input')) {
                . $assignments.participantSaveDirectory
                . $assignments.useProgression
                $expectedDirectory = if ($role -eq 'A') { $HostSaveDirectory } else { $ClientSaveDirectory }
                $expectedProgression = -not $expectedDirectory -and (($role -eq 'A') -ne $FreshHost)
                Check-Equal "save source $role/$FreshHost/$HostSaveDirectory/$ClientSaveDirectory" $participantSaveDirectory $expectedDirectory
                Check-Equal "default progression $role/$FreshHost/$HostSaveDirectory/$ClientSaveDirectory" $useProgression $expectedProgression
            }
        }
    }
}
$done = 'PASS generation probe completed'
$result = "860829715/native`tRESULT`t75D44E4B`trooms=22`treads=52`tyields=2"
$baseline = @{
    ExitCode=0; DoneText=$done; PlayerLog='Initialize engine version: 2017.4.27f1'
    GenerationLog="$result`n$done"; ExpectedLabels=@('860829715/native')
    ReportedIssues=$false; ProcessExited=$true; FaultCheckCompleted=$true
    TimedOut=$false; Unresponsive=$false; OperatingSystemFault=$false
}
function Check-Run($Name, [hashtable]$Changes, $Expected) {
    $values = $baseline.Clone()
    foreach ($key in $Changes.Keys) { $values[$key] = $Changes[$key] }
    Check-Equal $Name (Get-ProbeRunFailure @values) $Expected
}
Check-Run 'complete healthy generation' @{} ''
Check-Run 'trailing newline from done file' @{DoneText="$done`r`n";GenerationLog="$result`r`n$done`r`n"} ''
Check-Run 'PASS plus timeout' @{TimedOut=$true} 'TIMEOUT'
Check-Run 'PASS plus unresponsive window' @{Unresponsive=$true} 'UNRESPONSIVE'
Check-Run 'PASS plus Windows fault' @{OperatingSystemFault=$true} 'WINDOWS_APPLICATION_FAULT'
Check-Run 'PASS before process exit' @{ProcessExited=$false} 'PROCESS_EXIT_NOT_OBSERVED'
Check-Run 'PASS plus nonzero exit' @{ExitCode=-1073741819} 'EXIT_CODE_-1073741819'
Check-Run 'event log unavailable' @{FaultCheckCompleted=$false} 'WINDOWS_FAULT_CHECK_INCOMPLETE'
Check-Run 'player log missing' @{PlayerLog=$null} 'PLAYER_LOG_MISSING_OR_EMPTY'
Check-Run 'player log whitespace' @{PlayerLog="`r`n  "} 'PLAYER_LOG_MISSING_OR_EMPTY'
foreach ($log in @('NullReferenceException: Object reference not set',
    'System.InvalidOperationException: test', 'NullReferenceException',
    '[Error : Unity Log] NullReferenceException: test', 'Crash!!!',
    'Native Crash Reporting', 'Fatal error in GC')) {
    Check-Run "reject runtime log [$log]" @{PlayerLog=$log} 'RUNTIME_EXCEPTION_OR_CRASH'
}
Check-Run 'ordinary text mentioning exception' @{PlayerLog='No NullReferenceException was observed.'} ''
Check-Run 'done file missing' @{DoneText=$null} 'PROBE_INCOMPLETE_OR_FAILED'
Check-Run 'explicit probe failure' @{DoneText='FAIL startup timeout'} 'PROBE_INCOMPLETE_OR_FAILED'
Check-Run 'PASS prefix is not success' @{DoneText='PASSIVE'} 'PROBE_INCOMPLETE_OR_FAILED'
Check-Run 'PASS followed by contradictory failure' @{DoneText="$done`nFAIL after pass"} 'PROBE_INCOMPLETE_OR_FAILED'
Check-Run 'trace file missing' @{GenerationLog=$null} 'GENERATION_EVIDENCE_MISSING'
Check-Run 'trace completion missing' @{GenerationLog=$result} 'PROBE_COMPLETION_MISMATCH'
Check-Run 'earlier failed check' @{GenerationLog="CHECK False something`n$result`n$done"} 'PROBE_CHECK_FAILED'
Check-Run 'earlier probe failure' @{GenerationLog="FAIL something`n$result`n$done"} 'PROBE_CHECK_FAILED'
Check-Run 'no results despite PASS' @{GenerationLog=$done} 'GENERATION_RESULTS_INCOMPLETE'
Check-Run 'no requested labels' @{ExpectedLabels=@()} 'GENERATION_RESULTS_INCOMPLETE'
Check-Run 'wrong seed' @{ExpectedLabels=@('861003981/native')} 'GENERATION_RESULTS_INCOMPLETE'
Check-Run 'missing second seed' @{ExpectedLabels=@('860829715/native','861003981/native')} 'GENERATION_RESULTS_INCOMPLETE'
Check-Run 'duplicate result' @{GenerationLog="$result`n$result`n$done"} 'GENERATION_RESULTS_INCOMPLETE'
Check-Run 'zero rooms' @{GenerationLog=($result.Replace('rooms=22','rooms=0')+"`n$done")} 'GENERATION_RESULTS_INCOMPLETE'
$issueDone = 'PASS 2 reported-issue runtime checks'
$issueTrace = "CHECK True input`nCHECK True button`n$issueDone"
Check-Run 'complete reported issue checks' @{ReportedIssues=$true;DoneText=$issueDone;GenerationLog=$issueTrace} ''
Check-Run 'missing reported check' @{ReportedIssues=$true;DoneText=$issueDone;GenerationLog="CHECK True input`n$issueDone"} 'PROBE_CHECK_COUNT_MISMATCH'
Check-Run 'reported check failed before PASS' @{ReportedIssues=$true;DoneText=$issueDone;GenerationLog=$issueTrace.Replace('CHECK True input','CHECK False input')} 'PROBE_CHECK_FAILED'
$startupDone = 'PASS startup probe completed'
Check-Run 'complete isolated startup' @{StartupOnly=$true;DoneText=$startupDone;GenerationLog="CHECK True isolated native main menu ready`n$startupDone"} ''
Check-Run 'startup marker without ready evidence' @{StartupOnly=$true;DoneText=$startupDone;GenerationLog=$startupDone} 'STARTUP_EVIDENCE_INCOMPLETE'
$runtime = 'G:\test\runtime'
$isolation = "pid`t123`nexecutable`tG:\Games\EtG.exe`nbepinex`t$runtime\BepInEx`nplugins`t$runtime\BepInEx\plugins`nconfig`t$runtime\BepInEx\config`nsave`t$runtime\save`nlegacy`t$runtime\save-legacy`npreloaderSaveRedirect`tTrue"
Check-Equal 'matching isolated paths' (Get-ProbeIsolationFailure $isolation $runtime 'G:\Games\EtG.exe' 123) ''
Check-Equal 'missing isolation evidence' (Get-ProbeIsolationFailure '' $runtime 'G:\Games\EtG.exe' 123) 'ISOLATION_EVIDENCE_INVALID'
Check-Equal 'isolation foreign PID' (Get-ProbeIsolationFailure $isolation $runtime 'G:\Games\EtG.exe' 124) 'ISOLATION_MISMATCH_pid'
Check-Equal 'formal save path rejected' (Get-ProbeIsolationFailure $isolation.Replace("save`t$runtime\save","save`tC:\PlayerSave") $runtime 'G:\Games\EtG.exe' 123) 'ISOLATION_MISMATCH_save'
Check-Equal 'formal plugin path rejected' (Get-ProbeIsolationFailure $isolation.Replace("plugins`t$runtime\BepInEx\plugins","plugins`tG:\Games\BepInEx\plugins") $runtime 'G:\Games\EtG.exe' 123) 'ISOLATION_MISMATCH_plugins'
Check-Equal 'duplicate isolation row rejected' (Get-ProbeIsolationFailure "$isolation`npid`t123" $runtime 'G:\Games\EtG.exe' 123) 'ISOLATION_EVIDENCE_INVALID'

$started = [datetime]'2026-09-26T19:09:07'
$exe = 'G:\Games\EtG.exe'
function New-FaultXml($EventId, $PidText, $Path, $Time, $StartTime = '') {
    $safePath = [Security.SecurityElement]::Escape($Path)
    return [xml]("<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'>" +
        "<System><EventID>$EventId</EventID><TimeCreated SystemTime='$Time'/></System>" +
        "<EventData><Data Name='ProcessId'>$PidText</Data><Data Name='ExeFileName'>$safePath</Data>" +
        "<Data Name='StartTime'>$StartTime</Data></EventData></Event>")
}
$eventAt = $started.ToUniversalTime().AddSeconds(20).ToString('o')
$fault = New-FaultXml 1002 '0xeacc' $exe $eventAt
Check-Equal 'hex hang PID' (Test-ProbeApplicationFault $fault 60108 $exe $started) $true
Check-Equal 'decimal fault PID' (Test-ProbeApplicationFault (New-FaultXml 1000 '60108' $exe $eventAt) 60108 $exe $started) $true
Check-Equal 'foreign PID' (Test-ProbeApplicationFault $fault 60109 $exe $started) $false
Check-Equal 'foreign executable' (Test-ProbeApplicationFault $fault 60108 'G:\Games\Other.exe' $started) $false
Check-Equal 'path casing' (Test-ProbeApplicationFault $fault 60108 $exe.ToUpperInvariant() $started) $true
Check-Equal 'old event' (Test-ProbeApplicationFault $fault 60108 $exe $started.AddMinutes(1)) $false
Check-Equal 'malformed PID' (Test-ProbeApplicationFault (New-FaultXml 1002 'invalid' $exe $eventAt) 60108 $exe $started) $false
Check-Equal 'unrelated event ID' (Test-ProbeApplicationFault (New-FaultXml 1001 '60108' $exe $eventAt) 60108 $exe $started) $false
$startHex = '0x' + $started.ToUniversalTime().ToFileTimeUtc().ToString('x')
Check-Equal 'matching process creation time' (Test-ProbeApplicationFault (New-FaultXml 1002 '0xeacc' $exe $eventAt $startHex) 60108 $exe $started) $true
Check-Equal 'reused PID from prior process' (Test-ProbeApplicationFault (New-FaultXml 1002 '0xeacc' $exe $eventAt $startHex) 60108 $exe $started.AddSeconds(1)) $false
$appError = [xml]$fault.OuterXml.Replace('1002','1000').Replace('ExeFileName','AppPath')
Check-Equal 'application error path field' (Test-ProbeApplicationFault $appError 60108 $exe $started) $true
$qualified = [xml]$appError.OuterXml.Replace('<EventID>', '<EventID Qualifiers="0">')
Check-Equal 'qualified Windows EventID matches owned crash' (Test-ProbeApplicationFault $qualified 60108 $exe $started) $true
Check-Equal 'qualified Windows EventID still rejects foreign PID' (Test-ProbeApplicationFault $qualified 60109 $exe $started) $false
$qualifiedInfo = [xml]$qualified.OuterXml.Replace('1000', '1001')
Check-Equal 'qualified reporting event is not a process crash' (Test-ProbeApplicationFault $qualifiedInfo 60108 $exe $started) $false
$noId = [xml]$fault.OuterXml.Replace('<EventID>1002</EventID>', '')
Check-Equal 'missing event ID does not match' (Test-ProbeApplicationFault $noId 60108 $exe $started) $false
Write-Output "PROBE_RULES checks=$script:checks failures=$script:failures launched=False"
if ($script:failures -ne 0) { exit 1 }
