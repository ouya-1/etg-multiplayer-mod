param([string]$SourceDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$mod = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $mod
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $mod 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$out = Join-Path $mod ('build/npc-transaction-api-compile-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'src')
# Compile ONLY. References are compiler metadata inputs: none is loaded into the test process.
# The output DLL is never installed, loaded, launched or copied into a live game/config path.
$managed = Join-Path $root 'EtG_Data/Managed'
$refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll',
    'PlayMaker.dll','UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.ImageConversionModule.dll',
    'UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll','UnityEngine.IMGUIModule.dll',
    'UnityEngine.ParticleSystemModule.dll','UnityEngine.TextRenderingModule.dll','UnityEngine.JSONSerializeModule.dll') |
    ForEach-Object { Join-Path $managed $_ }
$refs += @((Join-Path $root 'BepInEx/core/BepInEx.dll'),(Join-Path $root 'BepInEx/core/0Harmony.dll'))
$inputs = [System.Collections.Generic.List[object]]::new()
foreach ($source in @(Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File | Sort-Object Name)) {
    $copy = Join-Path $out ('src/' + $source.Name)
    Copy-Item -LiteralPath $source.FullName -Destination $copy
    $inputs.Add([pscustomobject]@{kind='source';path=$source.FullName;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash})
}
foreach ($reference in $refs) {
    $inputs.Add([pscustomobject]@{kind='genuine-game-or-framework-api';path=$reference;snapshot=$null;sha256=(Get-FileHash -LiteralPath $reference).Hash})
}
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'runner.ps1')
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$inputs.Add([pscustomobject]@{kind='compiler';path=$csc;snapshot=$null;sha256=(Get-FileHash -LiteralPath $csc).Hash})
$inputs.Add([pscustomobject]@{kind='runner';path=$PSCommandPath;snapshot=(Join-Path $out 'runner.ps1');sha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash})
$inputs.ToArray() | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8NoBOM
$revisions = [regex]::Matches((Get-Content -LiteralPath (Join-Path $out 'src/EtgMultiplayerProtocol.cs') -Raw),
    'public\s+const\s+byte\s+Revision\s*=\s*(\d+)\s*;')
if ($revisions.Count -ne 1) { throw 'COMPILED_PROTOCOL_REVISION_NOT_UNIQUE' }
$sourceProtocol = [int]$revisions[0].Groups[1].Value
$artifact = Join-Path $out 'EtgMultiplayer.transaction-api.dll'
$args = @('-nologo','-utf8output','-codepage:65001','-nostdlib+','-target:library','-langversion:5','-optimize+',('-out:'+$artifact))
$args += @($inputs.ToArray() | Where-Object kind -eq 'source' | ForEach-Object { $_.snapshot })
$args += @($refs | ForEach-Object { '-r:' + $_ })
$response = Join-Path $out 'compile.rsp'
[IO.File]::WriteAllLines($response,@($args | ForEach-Object { '"' + $_ + '"' }),[Text.UTF8Encoding]::new($false))
& $csc -noconfig ('@'+$response) *> (Join-Path $out 'compile.log')
$code = $LASTEXITCODE
$changedRefs = @($inputs.ToArray() | Where-Object kind -eq 'genuine-game-or-framework-api' |
    Where-Object { (Get-FileHash -LiteralPath $_.path).Hash -ne $_.sha256 })
$result = [pscustomobject]@{
    status=$(if($code -eq 0 -and $changedRefs.Count -eq 0){'PASS'}else{'FAIL'});
    compileExit=$code;sourceCount=@($inputs.ToArray() | Where-Object kind -eq 'source').Count;
    command=@($csc,'-noconfig',('@'+$response));referencesUnchanged=($changedRefs.Count -eq 0);
    compiledProtocol=$sourceProtocol;nativeExecution=$false;fixtureTypes=$false;deployment=$false;
    artifact=$artifact;artifactSha256=$(if(Test-Path -LiteralPath $artifact){(Get-FileHash -LiteralPath $artifact).Hash}else{$null});
    compileLogSha256=(Get-FileHash -LiteralPath (Join-Path $out 'compile.log')).Hash;inputs=$inputs.ToArray()
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
Write-Output "NPC_TRANSACTION_API_COMPILE exit=$code referencesUnchanged=$($result.referencesUnchanged) path=$out/result.json"
if($result.status -ne 'PASS'){exit 1}
