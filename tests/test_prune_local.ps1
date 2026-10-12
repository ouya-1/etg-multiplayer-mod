param([Parameter(Mandatory)][string]$Output)
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$tool=Join-Path $project 'tools/prune_local.ps1'
if(Test-Path -LiteralPath $Output){throw '测试必须使用新输出目录。'}
$null=New-Item -ItemType Directory -Path $Output
$Output=(Resolve-Path -LiteralPath $Output).Path
$checks=[Collections.Generic.List[object]]::new()
function Check([bool]$Ok,[string]$Name){$checks.Add(@{name=$Name;passed=$Ok});if(-not $Ok){throw "FAIL $Name"}}
function Invoke-Probe([hashtable]$Arguments){
 $messages=[Collections.Generic.List[string]]::new();$failed=$false
 try{& $tool @Arguments | ForEach-Object{$messages.Add([string]$_)}}catch{$failed=$true}
 $data=($messages -join "`n")|ConvertFrom-Json
 return @{failed=$failed;data=$data}
}
$failure=$null
try{
 $tokens=$null;$errors=$null
 $ast=[Management.Automation.Language.Parser]::ParseFile($tool,[ref]$tokens,[ref]$errors)
 Check ($errors.Count -eq 0) 'PowerShell AST 解析'
 $commands=@($ast.FindAll({param($n)$n -is [Management.Automation.Language.CommandAst]},$true)|ForEach-Object{$_.GetCommandName()})
 Check (-not @($commands|Where-Object{$_ -match '^(Remove-Item|del|erase|rm|rmdir|Move-Item|Start-Process|Invoke-Expression)$'}).Count) '当前入口无删除或外部执行命令'
 Check (-not ($ast.Extent.Text -match '\]::(Delete|Move)\(')) '无静态删除/移动 API'
 $functions=$ast.FindAll({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst]},$false)
 foreach($f in $functions){. ([scriptblock]::Create($f.Extent.Text))}
 foreach($name in @('x-20261012-01','x-20261012-r1','x-20261012-1629','x-20261012-before','x-20261012-183000-012','x-20261012')){
  Check ((Get-PruneBatchDate $name) -eq [datetime]'2026-10-12') "批次日期 $name"
 }
 foreach($name in @('x-20260230-01','x-20261301','plugin-backups','x-2026101201')){
  Check ($null -eq (Get-PruneBatchDate $name)) "拒绝无效日期 $name"
 }
 $root=Join-Path $Output 'fixture-project'
 $local=Join-Path $root 'local'
 $old=Join-Path $local 'handwritten-20261011-01'
 $today=Join-Path $local 'active-20261012-01'
 $null=New-Item -ItemType Directory -Path (Join-Path $old 'nested'),$today
 # 极小手写夹具，测试后继续保留供执行准入回归；不是产品快照或生成程序集。
 [IO.File]::WriteAllText((Join-Path $old 'Handwritten.cs'),'// authored fixture, not a generated copy')
 [IO.File]::WriteAllText((Join-Path $old 'test.log'),'minimal evidence fixture')
 [IO.File]::WriteAllText((Join-Path $old 'result.json'),'{}')
 [IO.File]::WriteAllText((Join-Path $old 'nested/Input.cs'),'// required nested input')
 [IO.File]::WriteAllText((Join-Path $today 'Active.cs'),'// active input')
 $inputs=@(Get-ChildItem -LiteralPath $old,$today -File -Recurse|ForEach-Object{@{path=$_.FullName;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash;bytes=$_.Length}})
 $r=Invoke-Probe @{ProjectRoot=$root;Before='2026-10-12'}
 Check (-not $r.failed -and $r.data.status -eq 'PLAN_ONLY') '真实脚本 PLAN_ONLY 成功'
 $plan=Get-Content -LiteralPath $r.data.plan -Raw|ConvertFrom-Json
 Check ($plan.reviewCount -eq 2 -and $plan.count -eq 0 -and -not $plan.applyEnabled) '扩展名命中不是删除候选'
 $expectedBytes=(Get-Item -LiteralPath (Join-Path $old 'Handwritten.cs')).Length+(Get-Item -LiteralPath (Join-Path $old 'test.log')).Length
 Check ($plan.reviewLogicalBytes -eq $expectedBytes -and $plan.reviewLogicalBytes -gt 0) '计划逻辑字节与夹具独立计量相等'
 Check ($r.data.reviewLogicalBytes -eq $expectedBytes) '结果逻辑字节与计划相等'
 Check (@($plan.reviewRequired|Where-Object deletable).Count -eq 0) '手写源码与日志均不授权删除'
 Check (@($plan.retained|Where-Object path -like '*result.json').Count -eq 1) '保留结果证据'
 Check ($plan.batches.Count -eq 1 -and $plan.batches[0].uninspectedSubdirectories -eq 1) '当日排除和子目录未审边界'
 Check ((Get-ChildItem -LiteralPath (Split-Path $r.data.plan) -Filter '*.ps1').Count -eq 0) '计划不复制错误根脚本'
 foreach($before in @($null,'2026-02-30','2026-1-2')){
  $args=@{ProjectRoot=$root};if($before){$args.Before=$before}
  $r=Invoke-Probe $args
  Check ($r.failed -and $r.data.status -eq 'BLOCKED' -and (Test-Path -LiteralPath $r.data.result)) "截止预检失败留回执：$before"
 }
 $applyCases=@(($plan.localRoot+'/not-existing.json'),'../outside/plan.json','')
 Check ($applyCases.Count -eq 3) '三项 Apply 负控互相独立'
 foreach($requested in $applyCases){
  $r=Invoke-Probe @{ProjectRoot=$root;ApplyPlan=$requested}
  Check ($r.failed -and $r.data.error -like 'APPLY_DISABLED*' -and $r.data.deletedCount -eq 0) "Apply 无条件拒绝：$requested"
  Check (Test-Path -LiteralPath $r.data.result) 'Apply 拒绝有独立 BLOCKED 回执'
 }
 $r=Invoke-Probe @{ProjectRoot=(Join-Path $Output 'missing-root');Before='2026-10-12'}
 Check ($r.failed -and $r.data.status -eq 'BLOCKED' -and -not $r.data.result) '不安全根仅 stdout BLOCKED，不另择输出路径'
 function Get-CimInstance {
  [pscustomobject]@{ProcessId=123;Name='pwsh.exe';ExecutablePath='C:\\Windows\\pwsh.exe';CommandLine='pwsh -File local\active\run.ps1'}
  [pscustomobject]@{ProcessId=124;Name='unknown.exe';ExecutablePath=$null;CommandLine=$null}
 }
 $observation=Get-PruneProcessObservation $local
 Check ($observation.status -eq 'OBSERVATION_ONLY' -and $observation.matches.Count -eq 1 -and $observation.unreadable -eq 1) '命令行发现 local 调用且未知进程单列'
 Check ($observation.matches[0].pid -eq 123) '正则自动变量不覆盖进程列表'
 function Get-CimInstance { throw '模拟进程查询不可读' }
 $r=Invoke-Probe @{ProjectRoot=$root;Before='2026-10-12'}
 $unknownPlan=Get-Content -LiteralPath $r.data.plan -Raw|ConvertFrom-Json
 Check ($unknownPlan.processes.status -eq 'UNKNOWN' -and -not $unknownPlan.applyEnabled) '进程未知不能授权 Apply'
 function Get-Date { param([string]$Format); return '20000101-000000-000' }
 $r=Invoke-Probe @{ProjectRoot=$root;Before='2026-10-12'}
 $priorResult=$r.data.result;$priorHash=(Get-FileHash -LiteralPath $priorResult).Hash
 $r=Invoke-Probe @{ProjectRoot=$root;Before='2026-10-12'}
 Check ($r.failed -and $r.data.status -eq 'BLOCKED' -and -not $r.data.result) '回执目录冲突不覆盖旧回执'
 Check ((Get-FileHash -LiteralPath $priorResult).Hash -eq $priorHash) '旧回执哈希未变'
 $escaped=$false;try{$null=Assert-PrunePath $tool $local $false}catch{$escaped=$true}
 Check $escaped '拒绝 local 根外路径'
 foreach($input in $inputs){Check ((Get-FileHash -LiteralPath $input.path).Hash -eq $input.sha256) "输入未变：$([IO.Path]::GetFileName($input.path))"}
}catch{$failure=$_.Exception.Message}
$files=@(Get-ChildItem -LiteralPath $Output -File -Recurse -Force)
$result=[ordered]@{status=$(if($failure){'FAIL'}else{'PASS'});error=$failure;checks=$checks.ToArray();toolSha256=(Get-FileHash -LiteralPath $tool).Hash
 scope='只读规划与禁用 Apply 的安全边界；未测试或接受任何实际删除、进程无占用或原生功能。'
 cleanup=@{status='RETAINED_TEST_INPUTS';deletedCount=0;deletedLogicalBytes=0;beforeCount=$files.Count;afterCount=$files.Count
 beforeLogicalBytes=[long](($files|Measure-Object Length -Sum).Sum);afterLogicalBytes=[long](($files|Measure-Object Length -Sum).Sum)
 reason='仅极小手写准入夹具和 PLAN/BLOCKED 回执，保留供 #20 后续回归；无 EXE/产品副本/缓存。计量不含本结果。'}}
$result|ConvertTo-Json -Depth 10|Set-Content (Join-Path $Output 'result.json') -Encoding utf8NoBOM
[ordered]@{status=$result.status;checks=$checks.Count;output=$Output;cleanup=$result.cleanup}|ConvertTo-Json -Depth 5
if($failure){throw $failure}
