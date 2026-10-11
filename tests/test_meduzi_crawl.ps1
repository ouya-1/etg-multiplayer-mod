$ErrorActionPreference='Stop'
if($PSVersionTable.PSVersion.Major -lt 7){throw 'PowerShell 7 required'}
$root=Split-Path $PSScriptRoot -Parent
$out=Join-Path $root ('build/meduzi-crawl-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$source=Join-Path $root 'src/EtgMultiplayerMeduziCrawl.cs'
$boss=Join-Path $root 'src/EtgMultiplayerBossChildren.cs'
$fixture=Join-Path $PSScriptRoot 'MeduziCrawlTests.cs'
$body=[IO.File]::ReadAllText($boss)
$pieces=@('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach($name in @('BossChildSources','BossChildSourcePath','BossChildPath')){
 $match=[regex]::Matches($body,'(?ms)^        private [^\r\n]*\b'+$name+'\([^)]*\).*?^        \}')
 if($match.Count -ne 1){throw "Extraction failed: $name"}
 $pieces+=$match[0].Value
}
$pieces+='} }'
$methods=Join-Path $out 'BossMethods.cs'
[IO.File]::WriteAllText($methods,($pieces -join "`n"))
$apply=$body.IndexOf('ApplyMeduziCrawlMaterial(part);',[StringComparison]::Ordinal)
$set=$body.IndexOf('sprite.SetSprite(children.collections[',[StringComparison]::Ordinal)
if($set -lt 0 -or $apply -lt $set -or -not $body.Contains('UnityEngine.Object.Destroy(part.material)')){
 throw 'Meduzi material apply/dispose wiring missing'
}
$csc="$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$text=[IO.File]::ReadAllText($source)
$cases=@(@{name='baseline';text=$text;pass=$true})
foreach($mutation in @(
 @{name='shared-material';old='new Material(source)';new='source'},
 @{name='reflection-offset-lost';old='1000f';new='0f'},
 @{name='nested-behaviors-skipped';old='pending.Push(group.GetAttackBehavior(i));';new=';'},
 @{name='ambiguous-reference-accepted';old='if (result != null && result != source) return null;';new=';'},
 @{name='actor-gate-lost';old='actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833"';new='false'},
 @{name='traversal-budget-lost';old='if (visited.Count > 256) return null;';new=';'}
)){
 if(([regex]::Matches($text,[regex]::Escape($mutation.old))).Count -ne 1){throw "Mutation target not unique: $($mutation.name)"}
 $cases+=@{name=$mutation.name;text=$text.Replace($mutation.old,$mutation.new);pass=$false}
}
$results=@(foreach($case in $cases){
 $cs=Join-Path $out ($case.name+'.cs'); $exe=Join-Path $out ($case.name+'.exe')
 [IO.File]::WriteAllText($cs,$case.text)
 & $csc /nologo /langversion:5 "/out:$exe" $cs $methods $fixture 2>&1 |
  Tee-Object -FilePath (Join-Path $out ($case.name+'-compile.log')) | Out-Host
 if($LASTEXITCODE -ne 0){throw "Case compile failed: $($case.name)"}
 & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out ($case.name+'.log')) | Write-Host
 $exit=$LASTEXITCODE
 if(($exit -eq 0) -ne $case.pass){throw "Unexpected case result: $($case.name)"}
 [ordered]@{case=$case.name;exit=$exit;expectedPass=$case.pass}
})
@($source,$boss,$fixture,$PSCommandPath)|ForEach-Object {Get-FileHash -Algorithm SHA256 -LiteralPath $_}|
 ConvertTo-Json -Depth 4|Set-Content (Join-Path $out 'inputs.json') -Encoding utf8
[ordered]@{status='PASS';nativeUnityExecution=$false;scope='Real resolver/material source and extracted source identity; rendering/AI lifecycle remain live checks';cases=$results}|
 ConvertTo-Json -Depth 6|Set-Content (Join-Path $out 'result.json') -Encoding utf8
Write-Output "MEDUZI_CRAWL_EVIDENCE $out"
exit 0
