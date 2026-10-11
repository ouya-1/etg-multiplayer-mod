# Enumerates the Steamworks surface the game actually ships, so R13 can be planned
# against the real assembly instead of an assumed Steamworks.NET download.
#
# Measured 2026-09-19: `using Steamworks;` in Assembly-CSharp / Assembly-CSharp-firstpass
# resolves inside Assembly-CSharp-firstpass.dll (the Steamworks.NET source is compiled
# straight into it); there is no separate Steamworks.NET.dll in EtG_Data/Managed or
# EtG_Data/Plugins.  EtG_Data/Plugins/CSteamworks.dll is the *native* Steambinding
# (SteamUser018/SteamMatchMaking009/SteamNetworking005 flat C exports), not a managed API.
#
# Read-only: loads Mono.Cecil (ships with BepInEx) and prints the type/member surface.
param(
    [string]$Assembly = '',
    [string]$Namespace = 'Steamworks',
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Assembly) { $Assembly = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp-firstpass.dll' }
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
if (-not (Test-Path -LiteralPath $cecil)) { throw "Mono.Cecil not found: $cecil" }
Add-Type -Path $cecil
$module = [Mono.Cecil.ModuleDefinition]::ReadModule($Assembly)

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("assembly=`t$Assembly")
$lines.Add("module=`t$($module.Assembly.Name.Name) $($module.Assembly.Name.Version)")
$lines.Add("runtime=`t$($module.RuntimeVersion)")

$types = @($module.Types | Where-Object { $_.Namespace -eq $Namespace })
# Nested types (Callback<T> lives beside Steamworks.Callback) are reached explicitly.
$all = New-Object System.Collections.Generic.List[object]
function Add-TypeRecursive($t) {
    $script:all.Add($t)
    foreach ($n in $t.NestedTypes) { Add-TypeRecursive $n }
}
foreach ($t in $types) { Add-TypeRecursive $t }
foreach ($t in $types) { Add-TypeRecursive $t }
$all = @($all | Sort-Object FullName -Unique)

$lines.Add("typeCount=`t$($all.Count)")
$lines.Add('')
foreach ($t in $all) {
    $kind = if ($t.IsEnum) { 'enum' } elseif ($t.IsInterface) { 'interface' } elseif ($t.IsValueType) { 'struct' } else { 'class' }
    $lines.Add("TYPE`t$kind`t$($t.FullName)")
    if ($t.IsEnum) {
        foreach ($f in $t.Fields) { $lines.Add("  FIELD`t$($f.Name)`t$($f.Constant)") }
        continue
    }
    foreach ($m in $t.Methods) {
        $ps = @($m.Parameters | ForEach-Object { $_.ParameterType.Name + ' ' + $_.Name }) -join ', '
        $line = "  METHOD`t$($m.ReturnType.Name)`t$($m.Name)($ps)"
        $lines.Add($line)
    }
    foreach ($f in $t.Fields) { $lines.Add("  FIELD`t$($f.FieldType.Name)`t$($f.Name)") }
    foreach ($p in $t.Properties) { $lines.Add("  PROPERTY`t$($p.PropertyType.Name)`t$($p.Name)") }
}

$text = $lines -join "`r`n"
if ($Out) {
    [IO.File]::WriteAllText($Out, $text, [Text.Encoding]::UTF8)
    Write-Output "WROTE $Out types=$($all.Count)"
} else {
    Write-Output $text
}
