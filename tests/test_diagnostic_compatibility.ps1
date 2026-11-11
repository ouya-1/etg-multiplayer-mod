param([Parameter(Mandatory)][string]$SourceRoot, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $SourceRoot).Path
$output=[IO.Path]::GetFullPath($Out).TrimEnd('\')
if(-not [IO.Path]::IsPathFullyQualified($Out) -or [IO.Path]::GetDirectoryName($output) -ine [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -or (Test-Path -LiteralPath $output)){throw 'FRESH_TEMP_CHILD_REQUIRED'}
for($a=$output;$a;$a=Split-Path -Parent $a){if((Test-Path -LiteralPath $a) -and ((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'REPARSE_ANCESTOR'}}
$null=New-Item -ItemType Directory -Path $output
$owner=(Get-Acl -LiteralPath $output).Owner
$sourcePath=Join-Path $output 'DiagnosticProduct.cs'
$exe=Join-Path $output 'DiagnosticCompatibilityTests.exe'
$jsonPath=Join-Path $output 'package.json'
$result=[ordered]@{candidate=$root;compileExit=$null;testExit=$null;checks=0;status='blocked';cleanup='pending';network=$false}
try{
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
. (Join-Path $root 'tools/diagnostic_log_core.ps1')
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerDiagnosticLog.cs')))
$names=@('DiagnosticIdPrefix','BuildDiagnosticPackageJson','AppendJsonString')
$methods=@($tree.GetRoot().DescendantNodes()|Where-Object{$_.GetType().Name -ceq 'MethodDeclarationSyntax' -and $names -ccontains $_.Identifier.ValueText})
if($methods.Count -ne 3){throw 'PRODUCT_MEMBER_SHAPE'}
$fixture=@'
using System; using System.Text; using System.Globalization; using System.IO;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
const string DiagnosticSchema="etgm-diagnostic/1", DiagnosticScope="current-session", DiagnosticRangeBasis="explicit-boundary";
private char DiagnosticRoleLetter(){return 'H';} private string DiagnosticSessionTag(){return "12345678";}
public static int Main(string[] args){var p=new EtgMultiplayerPlugin(); string log="hello\n";
byte[] bytes=p.BuildDiagnosticPackageJson(log,6,args[1],0,6,6,false);File.WriteAllBytes(args[0],bytes);
Console.WriteLine(p.DiagnosticIdPrefix()+"-12345678-om_sample");return 0;}
'@
$text=$fixture+"`n"+(($methods|ForEach-Object{$_.ToFullString()}) -join "`n")+"`n}}"
[IO.File]::WriteAllText($sourcePath,$text,[Text.UTF8Encoding]::new($false))
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$lines=@(& $csc -nologo -noconfig -langversion:5 -r:System.dll -r:System.Core.dll ('-out:'+$exe) $sourcePath (Join-Path $root 'src/EtgMultiplayerProtocol.cs') (Join-Path $root 'src/EtgMultiplayerReliableStream.cs') 2>&1)
$result.compileExit=$LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $output 'compile.log'),($lines -join "`n"))
if($result.compileExit -ne 0){throw 'COMPILE_FAILED'}
$log=[Text.Encoding]::UTF8.GetBytes("hello`n")
$lines=@(& $exe $jsonPath (Get-DiagnosticHash $log));$result.testExit=$LASTEXITCODE
if($result.testExit -ne 0){throw 'PRODUCT_PROJECTION_FAILED'}
$parsed=ConvertFrom-DiagnosticId $lines[0]
$bytes=[IO.File]::ReadAllBytes($jsonPath)
$stream=[IO.MemoryStream]::new()
$gzip=[IO.Compression.GZipStream]::new($stream,[IO.Compression.CompressionMode]::Compress,$true)
$gzip.Write($bytes,0,$bytes.Length);$gzip.Dispose()
$package=ConvertFrom-DiagnosticPackage $stream.ToArray() 1048576 ([Threading.CancellationToken]::None)
$stream.Dispose()
function Check([bool]$ok,[string]$name){$script:result.checks++;if(-not $ok){throw ('CHECK_FAILED_'+$name)};Write-Output ('PASS '+$name)}
Check ($parsed.Protocol -eq $package.Metadata.protocol -and $parsed.Protocol -eq 256) 'product ID and payload compatibility match'
Check ($package.Metadata.schema -ceq 'etgm-diagnostic/1' -and $package.Metadata.log -ceq "hello`n") 'current schema and log decode'
foreach($value in @(0,255,256,1000,[int]::MaxValue)){Check ((ConvertFrom-DiagnosticId ('H'+$value+'-12345678-om_sample')).Protocol -eq $value) ('ID range '+$value)}
foreach($value in @('-1','01','2147483648','99999999999')){
$rejected=$false;try{$null=ConvertFrom-DiagnosticId ('H'+$value+'-12345678-om_sample')}catch{if($_.Exception.Message -ceq 'DIAG_INVALID_ID'){$rejected=$true}else{throw}}
Check $rejected ('invalid ID '+$value)
}
Check ((ConvertFrom-DiagnosticId 'om_sample').MessageId -ceq 'om_sample') 'bare ID preserved'
$result.status='passed'
}finally{
for($a=$output;$a;$a=Split-Path -Parent $a){if((Get-Item -LiteralPath $a -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'REPARSE_ANCESTOR'}}
if((Get-Acl -LiteralPath $output).Owner -ne $owner){throw 'OWNER_CHANGED'}
$scratch=@($sourcePath,$exe,$jsonPath)
foreach($p in $scratch){if((Test-Path -LiteralPath $p) -and (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or (Get-Acl -LiteralPath $p).Owner -ne $owner)){throw 'SCRATCH_CHANGED'}}
$consumers=@(Get-CimInstance Win32_Process -ErrorAction Stop|Where-Object{$_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0))})
if($consumers.Count){throw 'OUTPUT_HAS_LIVE_CONSUMER'}
foreach($p in $scratch){if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p -Force -Confirm:$false}}
$result.cleanup='completed'
[IO.File]::WriteAllText((Join-Path $output 'result.json'),($result|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
}
Write-Output ('DIAGNOSTIC_COMPATIBILITY '+$result.status+' checks='+$result.checks)
if($result.status -ne 'passed'){exit 1}
