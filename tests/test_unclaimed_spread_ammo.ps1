param(
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-personal-ammo-' + [guid]::NewGuid().ToString('N'))
}
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
$null = New-Item -ItemType Directory -Path $out
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
$native = [Text.StringBuilder]::new('using System; using UnityEngine; using Object = UnityEngine.Object;')
foreach ($entry in @(@('AmmoPickup', 'Pickup'), @('GameManager', 'GetOtherPlayer'))) {
    $path = Join-Path $GameDirectory ('multiplayer_mod/decompiled/' + $entry[0] + '.cs')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $method = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $entry[1]
    })
    if ($method.Count -ne 1) { throw "NATIVE_METHOD_NOT_UNIQUE $($entry[0]).$($entry[1])" }
    $null = $native.AppendLine('public partial class ' + $entry[0] + ' {')
    $null = $native.AppendLine('[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]')
    $null = $native.AppendLine($method[0].ToFullString())
    $null = $native.AppendLine('}')
}
$generated = Join-Path $out 'NativeAmmo.cs'
[IO.File]::WriteAllText($generated, $native.ToString())
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'UnclaimedSpreadAmmoTests.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -optimize- -r:System.dll -r:System.Core.dll "-out:$exe" `
    $generated (Join-Path $PSScriptRoot 'UnclaimedSpreadAmmoTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE
$runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log')
    $runExit = $LASTEXITCODE
}
[ordered]@{ passed = $compileExit -eq 0 -and $runExit -eq 0; compileExit = $compileExit; runExit = $runExit;
    nativeSourceDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled'; nativeUnityExecution = $false;
    scope = 'Unmodified extracted native AmmoPickup.Pickup and GameManager.GetOtherPlayer. Current network topology is SINGLE_PLAYER; native offline coop stays unchanged. Guns, player and Unity presentation are stubs; no packet or native game execution.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $runExit -ne 0) { exit 1 }
