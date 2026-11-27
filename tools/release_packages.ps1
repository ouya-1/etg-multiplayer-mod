#requires -Version 7.0
<#
.SYNOPSIS
Build or inspect release ZIPs without installing, launching, or fetching anything.
.DESCRIPTION
Build requires ProductDll, NotesDirectory, NativeBridgeDll and NativeBridgeStamp.
Verify requires PluginZip and FullZip. Both packages must supply this source tree's
x64 bridge and build stamp. The full ZIP replaces the previous bridge; extract the
plugin ZIP (including etgm_native/) into BepInEx/plugins, overwriting older files.
RequireBridgeBuildId is optional: it asserts the source build ID, not an override.
Use the script at the historical release tag to reproduce its packaging rules.
PE/stamp checks inspect package data without loading or executing the bridge.
Both modes require the actual previous full ZIP, Version, Compat, CecilAssembly,
and a new OutputDirectory. Build creates EtG-Multiplayer-v<Version>.zip and
EtG-Multiplayer-v<Version>-full-<ReleaseDate>.zip; ReleaseDate defaults to today (yyyyMMdd);
both modes write result.json. Existing outputs are never replaced or cleaned.
NotesDirectory contains README.txt, KNOWN-ISSUES.txt, BUILD-INFO.txt, CHANGELOG.md.
Additional root .txt/.md documents are supported. The four required documents must
be UTF-8 Chinese text with real newlines. BUILD-INFO requires one line per field:
产品版本：<Version>, 兼容代：<Compat>, 玩法内包wire byte：255 (values are trimmed).
Files are copied as streams, preserving their original text encoding/newlines.
Previous core/native runtime files and licenses are retained; previous release notes,
personal configuration, game files, debug symbols and build receipts are not copied.
The prior ZIP is supplied by the caller; this tool cannot certify its remote provenance.
Checks cover ZIP streams/layout, managed metadata, resources, PE exports and notes.
They do not establish native execution, installation, Steam, or product acceptance.
#>
param(
    [Parameter(Mandatory)][ValidateSet('Build', 'Verify')][string]$Mode,
    [string]$ProductDll,
    [string]$NativeBridgeDll,
    [string]$NativeBridgeStamp,
    [ValidatePattern('^\d+$')][string]$RequireBridgeBuildId,
    [Parameter(Mandatory)][string]$PreviousFullZip,
    [string]$NotesDirectory,
    [string]$PluginZip,
    [string]$FullZip,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$Compat,
    [ValidatePattern('^\d{8}$')][string]$ReleaseDate = (Get-Date -Format 'yyyyMMdd'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$CecilAssembly
)

$ErrorActionPreference = 'Stop'
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $outputRoot
$checks = 0
$packages = [Collections.Generic.List[object]]::new()
$report = [ordered]@{
    mode = $Mode; version = $Version; compat = $Compat; wire = 255
    previousFullZip = [IO.Path]::GetFullPath($PreviousFullZip)
    requiredBridgeBuildId = $null
    ok = $false; checks = 0; packages = $packages; failure = $null
    boundary = 'Package inspection only; no native execution, installation, network or byte-identity certification'
}
$requiredNotes = @('README.txt', 'KNOWN-ISSUES.txt', 'BUILD-INFO.txt', 'CHANGELOG.md')
$coreNames = @('0Harmony', '0Harmony20', 'BepInEx', 'BepInEx.Harmony', 'BepInEx.Preloader',
    'HarmonyXInterop', 'Mono.Cecil', 'Mono.Cecil.Mdb', 'Mono.Cecil.Pdb', 'Mono.Cecil.Rocks',
    'MonoMod.RuntimeDetour', 'MonoMod.Utils')
$bridgeNames = @('EgmNet_GetAbiLayout', 'EgmNet_ProbeCapabilities', 'EgmNet_GetDtoLayout',
    'EgmNet_OpenContext', 'EgmNet_CloseContext', 'EgmNet_DrainEvents', 'EgmNet_GetContextStatus',
    'EgmNet_InitRelay', 'EgmNet_CreateSocketPair', 'EgmNet_GetConnectionState', 'EgmNet_CloseConnection',
    'EgmNet_SendMessages', 'EgmNet_ReceiveMessages', 'EgmNet_CreatePollGroup', 'EgmNet_DestroyPollGroup',
    'EgmNet_SetConnectionPollGroup', 'EgmNet_GetConnectionStats', 'EgmNet_GetMessageCounters',
    'EgmNet_CreateListenSocketP2P', 'EgmNet_CloseListenSocket', 'EgmNet_ConnectP2P',
    'EgmNet_AcceptConnection', 'EgmNet_GetConnectionInfo', 'EgmNet_AllocateConnectionToken',
    'EgmNet_ClaimIncomingConnection', 'EgmNet_CloseConnectionChecked', 'EgmNet_GetLocalTimestamp',
    'EgmNet_FlushMessagesOnConnection', 'EgmNet_WarmRelayAccess', 'EgmNet_GetLocalPingMarker', 'EgmNet_EstimateDirectoryPing')
$bridgePath = 'BepInEx/plugins/etgm_native/etgm_steamnet_bridge.dll'
$pluginBridgePath = 'etgm_native/etgm_steamnet_bridge.dll'
$fullProductPath = 'BepInEx/plugins/EtgMultiplayerMod.dll'
$utf8 = [Text.UTF8Encoding]::new($false, $true)

function Require([bool]$Condition, [string]$Description) {
    if (-not $Condition) { throw $Description }
    $script:checks++
}

function Is-License([string]$Name) {
    return $Name -match '(?i)(^|/)(LICENSE[^/]*|COPYING[^/]*|NOTICE[^/]*|THIRD-PARTY[^/]*)$'
}

function Is-Runtime([string]$Name) {
    return $Name -cin @('winhttp.dll', 'doorstop_config.ini') -or
        ($Name -cmatch '^BepInEx/(core|plugins/etgm_native)/' -and
            $Name -match '(?i)(\.(dll|exe|xml)$|\.dll\.build\.txt$|\.(deps|runtimeconfig)\.json$)')
}

function Read-ZipIndex([IO.Compression.ZipArchive]$Archive) {
    $index = [Collections.Generic.Dictionary[string, IO.Compression.ZipArchiveEntry]]::new([StringComparer]::OrdinalIgnoreCase)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $Archive.Entries) {
        $name = $entry.FullName
        $parts = $name.TrimEnd('/').Split('/')
        Require ($name -ne '' -and $name -notmatch '[\\:\x00-\x1f]' -and -not $name.StartsWith('/') -and
            -not ($parts | Where-Object { $_ -in @('', '.', '..') })) "Unsafe ZIP path: $name"
        Require ($seen.Add($name.TrimEnd('/'))) "Duplicate ZIP path: $name"
        Require ((($entry.ExternalAttributes -shr 16) -band 0xF000) -ne 0xA000) "ZIP symbolic link: $name"
        $stream = $entry.Open()
        try {
            $buffer = [byte[]]::new(65536)
            $length = 0L
            while (($read = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) { $length += $read }
            Require ($length -eq $entry.Length) "Incomplete ZIP stream: $name"
        } finally { $stream.Dispose() }
        if (-not $name.EndsWith('/')) {
            Require ($entry.Length -gt 0) "Empty ZIP file: $name"
            $index.Add($name, $entry)
        }
    }
    return ,$index
}

function Read-Entry([IO.Compression.ZipArchiveEntry]$Entry) {
    $stream = $Entry.Open()
    $memory = [IO.MemoryStream]::new()
    try { $stream.CopyTo($memory); return ,$memory.ToArray() }
    finally { $stream.Dispose(); $memory.Dispose() }
}

function Read-Managed([byte[]]$Data) {
    $memory = [IO.MemoryStream]::new($Data, $false)
    $assembly = $null
    try {
        $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($memory)
        $references = @{}
        foreach ($reference in $assembly.MainModule.AssemblyReferences) { $references[$reference.Name] = $reference.Version.ToString() }
        $plugin = $assembly.MainModule.Types | Where-Object { $_.FullName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin' }
        $registration = @($plugin.CustomAttributes | Where-Object { $_.AttributeType.FullName -ceq 'BepInEx.BepInPlugin' })
        $pluginVersion = $null
        $pluginId = $null
        if ($registration.Count -eq 1) {
            $pluginVersion = $registration[0].ConstructorArguments[2].Value
            $pluginId = $registration[0].ConstructorArguments[0].Value
        }
        $wireType = $assembly.MainModule.Types | Where-Object { $_.FullName -ceq 'EtgMultiplayer.WireProtocol' }
        $constants = @{}
        foreach ($field in $wireType.Fields) { if ($field.HasConstant) { $constants[$field.Name] = $field.Constant } }
        $bridgeType = $assembly.MainModule.GetType('EtgMultiplayer.SteamGameBridge')
        $buildField = $bridgeType.Fields | Where-Object { $_.Name -ceq 'RequiredBuild' -and $_.IsLiteral }
        $sprites = @($assembly.MainModule.Resources | Where-Object {
            $_ -is [Mono.Cecil.EmbeddedResource] -and $_.Name -cmatch '^EtgmSprites\.(sprites|browser-sprites)\..+\.png$'
        })
        return [pscustomobject]@{
            name = $assembly.Name.Name; assemblyVersion = $assembly.Name.Version.ToString()
            pluginVersion = $pluginVersion; pluginId = $pluginId; constants = $constants
            requiredBuild = $buildField.Constant; spriteCount = $sprites.Count; references = $references
        }
    } finally {
        if ($null -ne $assembly) { $assembly.Dispose() }
        $memory.Dispose()
    }
}

function Check-Notes($Index) {
    foreach ($name in $requiredNotes) {
        Require ($Index.ContainsKey($name)) "Missing release document: $name"
        $text = $utf8.GetString((Read-Entry $Index[$name])).TrimStart([char]0xFEFF)
        Require ($text -match '[\u3400-\u9fff]' -and $text.Contains("`n") -and
            $text -notmatch '\r(?!\n)|\x00|\uFFFD') "Expected Chinese UTF-8 with real newlines: $name"
        if ($name -eq 'BUILD-INFO.txt') {
            $expectedFields = [ordered]@{ '产品版本' = $Version; '兼容代' = "$Compat"; '玩法内包wire byte' = '255' }
            foreach ($field in $expectedFields.GetEnumerator()) {
                $fieldMatches = [regex]::Matches($text, "(?m)^$($field.Key)：([^\r\n]*)\r?$")
                Require ($fieldMatches.Count -eq 1 -and $fieldMatches[0].Groups[1].Value.Trim() -ceq $field.Value) `
                    "BUILD-INFO field '$($field.Key)' must occur once and match '$($field.Value)'"
            }
        }
    }
}

function Copy-ZipEntry([IO.Compression.ZipArchive]$Destination, [string]$Name, [IO.Stream]$Source) {
    $entry = $Destination.CreateEntry($Name, [IO.Compression.CompressionLevel]::Optimal)
    $stream = $entry.Open()
    try { $Source.CopyTo($stream) } finally { $stream.Dispose() }
}

function Check-Package([string]$Path, [string]$Kind, [string[]]$Inherited) {
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $index = Read-ZipIndex $archive
        $productName = if ($Kind -eq 'plugin') { 'EtgMultiplayerMod.dll' } else { $fullProductPath }
        $packageBridgePath = if ($Kind -eq 'plugin') { $pluginBridgePath } else { $bridgePath }
        Require ($index.ContainsKey($productName)) "$Kind missing plugin DLL"
        foreach ($name in $index.Keys) {
            $document = $name -notmatch '/' -and $name -match '(?i)\.(txt|md)$'
            $allowed = $name -ceq $productName -or $document -or (Is-License $name)
            if ($Kind -eq 'full') { $allowed = $allowed -or (Is-Runtime $name) }
            else { $allowed = $allowed -or $name -cin @($packageBridgePath, "$packageBridgePath.build.txt") }
            Require $allowed "$Kind unexpected installation entry: $name"
        }
        Check-Notes $index
        $product = Read-Managed (Read-Entry $index[$productName])
        Require ($product.pluginId -ceq 'com.local.etg.multiplayer' -and $product.pluginVersion -ceq $Version) "$Kind BepInPlugin metadata mismatch"
        Require ($product.constants['Revision'] -eq 255 -and $product.constants['CompatibilityRevision'] -eq $Compat) "$Kind wire/compat constants mismatch"
        Require ($product.requiredBuild -is [uint32] -and $product.requiredBuild -eq [uint32]$sourceBuildId) `
            "$Kind plugin SteamGameBridge.RequiredBuild must be the current native build ID $sourceBuildId"
        Require ($product.spriteCount -eq 63) "$Kind expected 63 embedded sprite resources"
        $coreCount = 0
        if ($Kind -eq 'full') {
            foreach ($name in $Inherited) { Require ($index.ContainsKey($name)) "Missing inherited dependency/license: $name" }
            foreach ($name in $coreNames) { Require ($index.ContainsKey("BepInEx/core/$name.dll")) "Missing core dependency: $name" }
            foreach ($name in @($index.Keys | Where-Object { $_ -cmatch '^BepInEx/core/[^/]+\.dll$' })) {
                $metadata = Read-Managed (Read-Entry $index[$name])
                Require ($metadata.name -ceq [IO.Path]::GetFileNameWithoutExtension($name)) "Core assembly name mismatch: $name"
                if ($product.references.ContainsKey($metadata.name)) {
                    Require ($metadata.assemblyVersion -ceq $product.references[$metadata.name]) "Core reference version mismatch: $name"
                }
                $coreCount++
            }
            foreach ($name in @('winhttp.dll', 'doorstop_config.ini', 'THIRD-PARTY-LICENSES.txt')) {
                Require ($index.ContainsKey($name)) "Missing runtime/license: $name"
            }
            $doorstop = $utf8.GetString((Read-Entry $index['doorstop_config.ini']))
            Require ($doorstop -match '(?im)^\s*enabled\s*=\s*true\s*$' -and
                $doorstop -match '(?im)^\s*targetAssembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll\s*$') 'Doorstop preloader configuration mismatch'
            $loader = [EtgmReleasePe]::new((Read-Entry $index['winhttp.dll']))
            foreach ($name in @('WinHttpOpen', 'WinHttpOpenRequest', 'WinHttpConnect', 'WinHttpSendRequest', 'WinHttpReceiveResponse', 'WinHttpCloseHandle')) {
                Require ($loader.Exports.Contains($name)) "Missing loader export: $name"
            }
            $licenses = $utf8.GetString((Read-Entry $index['THIRD-PARTY-LICENSES.txt']))
            foreach ($name in @('Bepis', 'Andreas Pardeike', 'Jb Evain', '0x0ade', 'CC0')) {
                Require ($licenses.Contains($name)) "Missing third-party license notice: $name"
            }
        }
        Require ($index.ContainsKey($packageBridgePath) -and $index.ContainsKey("$packageBridgePath.build.txt")) `
            "$Kind requires bridge DLL and build stamp together"
        $stamp = $utf8.GetString((Read-Entry $index["$packageBridgePath.build.txt"]))
        $stampFields = @{}
        foreach ($field in @('abiVersion', 'buildId', 'sdkHeaderId', 'moduleBytes', 'moduleSha256')) {
            $fieldMatches = [regex]::Matches($stamp, "(?m)^${field}=([^\r\n]*)\r?$")
            Require ($fieldMatches.Count -eq 1) "$Kind bridge stamp requires one $field field"
            $stampFields[$field] = $fieldMatches[0].Groups[1].Value.Trim()
        }
        Require ($stampFields.abiVersion -ceq '5' -and $stampFields.sdkHeaderId -match '^\S+$') "$Kind bridge build stamp metadata missing or wrong ABI"
        [uint32]$parsedBuildId = 0
        [long]$parsedModuleBytes = 0
        Require ([uint32]::TryParse($stampFields.buildId, [ref]$parsedBuildId) -and $parsedBuildId -gt 0 -and
            [long]::TryParse($stampFields.moduleBytes, [ref]$parsedModuleBytes) -and $parsedModuleBytes -gt 0 -and
            $stampFields.moduleSha256.Length -gt 0) "$Kind bridge stamp runtime metadata is invalid"
        $bridgeBuildId = $stampFields.buildId
        Require ($bridgeBuildId -ceq $sourceBuildId) "$Kind bridge build ID mismatch: expected $sourceBuildId, got $bridgeBuildId"
        $bridgeEntry = $index[$packageBridgePath]
        Require ($bridgeEntry.Length -eq $parsedModuleBytes) "$Kind bridge DLL size differs from its stamp"
        $bridge = [EtgmReleasePe]::new((Read-Entry $bridgeEntry))
        Require ($bridge.ImageVersion -eq $parsedBuildId) "$Kind bridge PE ImageVersion $($bridge.ImageVersion) differs from stamp build ID $bridgeBuildId"
        foreach ($name in $bridgeNames) { Require ($bridge.Exports.Contains($name)) "$Kind missing callable bridge export: $name" }
        $packages.Add([ordered]@{ kind = $Kind; path = $Path; pluginVersion = $product.pluginVersion
            wire = $product.constants['Revision']; compat = $product.constants['CompatibilityRevision']
            spriteResources = $product.spriteCount; coreAssemblies = $coreCount; bridgeBuildId = $bridgeBuildId })
    } finally { $archive.Dispose() }
}

$previous = $null
try {
    $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../native/steamnet_bridge/src/etgm_steamnet_bridge.cpp') -Raw
    $buildIdMatch = [regex]::Match($source, '(?m)^#define[ \t]+EGMT_BUILD_ID[ \t]+(\d+)u?\s*$')
    Require $buildIdMatch.Success 'Native source is missing EGMT_BUILD_ID'
    $sourceBuildId = $buildIdMatch.Groups[1].Value
    $report.requiredBridgeBuildId = $sourceBuildId
    Require (-not $RequireBridgeBuildId -or $RequireBridgeBuildId -ceq $sourceBuildId) `
        "RequireBridgeBuildId cannot override the native source build ID $sourceBuildId"
    if ($Mode -eq 'Build') {
        Require ([bool]$NativeBridgeDll -and [bool]$NativeBridgeStamp) 'Build requires NativeBridgeDll and NativeBridgeStamp'
    } else {
        Require (-not $NativeBridgeDll -and -not $NativeBridgeStamp) 'NativeBridgeDll and NativeBridgeStamp are Build inputs; Verify inspects packaged bridges'
    }
    Add-Type -Path (Resolve-Path -LiteralPath $CecilAssembly).Path
    if (-not ('EtgmReleasePe' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
public sealed class EtgmReleasePe
{
    public readonly HashSet<string> Exports = new HashSet<string>(StringComparer.Ordinal);
    public readonly uint ImageVersion;
    public EtgmReleasePe(byte[] data)
    {
        if (data[0] != 77 || data[1] != 90) throw new InvalidDataException("Missing DOS header");
        int header = BitConverter.ToInt32(data, 60);
        if (BitConverter.ToUInt32(data, header) != 0x4550 || BitConverter.ToUInt16(data, header + 4) != 0x8664)
            throw new InvalidDataException("Expected Windows x64 PE");
        int count = BitConverter.ToUInt16(data, header + 6);
        int optional = header + 24;
        if (BitConverter.ToUInt16(data, optional) != 0x20b) throw new InvalidDataException("Expected PE32+");
        if ((BitConverter.ToUInt16(data, header + 22) & 0x2000) == 0) throw new InvalidDataException("Expected PE DLL");
        // build_bridge.ps1 links /VERSION:<buildId high 16>.<low 16>.
        ImageVersion = ((uint)BitConverter.ToUInt16(data, optional + 44) << 16) | BitConverter.ToUInt16(data, optional + 46);
        int sections = optional + BitConverter.ToUInt16(data, header + 20);
        Func<uint, int> locate = address => {
            for (int index = 0; index < count; index++) {
                int section = sections + index * 40;
                uint start = BitConverter.ToUInt32(data, section + 12);
                uint size = Math.Max(BitConverter.ToUInt32(data, section + 8), BitConverter.ToUInt32(data, section + 16));
                if (address >= start && address - start < size)
                    return checked((int)(BitConverter.ToUInt32(data, section + 20) + address - start));
            }
            throw new InvalidDataException("PE address outside sections");
        };
        uint exportAddress = BitConverter.ToUInt32(data, optional + 112);
        uint exportSize = BitConverter.ToUInt32(data, optional + 116);
        if (exportAddress == 0) return;
        int table = locate(exportAddress);
        uint functionCount = BitConverter.ToUInt32(data, table + 20);
        uint nameCount = BitConverter.ToUInt32(data, table + 24);
        int functions = locate(BitConverter.ToUInt32(data, table + 28));
        int names = locate(BitConverter.ToUInt32(data, table + 32));
        int ordinals = locate(BitConverter.ToUInt32(data, table + 36));
        for (int index = 0; index < nameCount; index++) {
            int nameStart = locate(BitConverter.ToUInt32(data, names + index * 4));
            int nameEnd = Array.IndexOf(data, (byte)0, nameStart);
            string name = Encoding.ASCII.GetString(data, nameStart, nameEnd - nameStart);
            int ordinal = BitConverter.ToUInt16(data, ordinals + index * 2);
            if (ordinal >= functionCount) throw new InvalidDataException("Invalid PE export ordinal");
            uint target = BitConverter.ToUInt32(data, functions + ordinal * 4);
            bool callable = target >= exportAddress && target - exportAddress < exportSize;
            for (int sectionIndex = 0; !callable && sectionIndex < count; sectionIndex++) {
                int section = sections + sectionIndex * 40;
                uint start = BitConverter.ToUInt32(data, section + 12);
                uint size = Math.Max(BitConverter.ToUInt32(data, section + 8), BitConverter.ToUInt32(data, section + 16));
                callable = target >= start && target - start < size && (BitConverter.ToUInt32(data, section + 36) & 0x20000000) != 0;
            }
            if (callable) Exports.Add(name);
        }
    }
}
'@
    }
    $previous = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $PreviousFullZip).Path)
    $priorIndex = Read-ZipIndex $previous
    # These two entries always come from the new build, never the previous full ZIP.
    $inherited = @($priorIndex.Keys | Where-Object {
        $_ -notin @($bridgePath, "$bridgePath.build.txt") -and ((Is-Runtime $_) -or (Is-License $_))
    })
    if ($Mode -eq 'Build') {
        Require ([bool]$ProductDll -and [bool]$NotesDirectory) 'Build requires ProductDll and NotesDirectory'
        $productPath = (Resolve-Path -LiteralPath $ProductDll).Path
        $notesRoot = (Resolve-Path -LiteralPath $NotesDirectory).Path
        $nativeDllPath = (Resolve-Path -LiteralPath $NativeBridgeDll).Path
        $nativeStampPath = (Resolve-Path -LiteralPath $NativeBridgeStamp).Path
        $notes = @(Get-ChildItem -LiteralPath $notesRoot -File | Where-Object { $_.Extension -in @('.txt', '.md') })
        foreach ($name in $requiredNotes) { Require ($name -cin $notes.Name) "Missing note input: $name" }
        $PluginZip = Join-Path $outputRoot "EtG-Multiplayer-v$Version.zip"
        $FullZip = Join-Path $outputRoot "EtG-Multiplayer-v$Version-full-$ReleaseDate.zip"
        foreach ($kind in @('plugin', 'full')) {
            $path = if ($kind -eq 'plugin') { $PluginZip } else { $FullZip }
            $destination = [IO.Compression.ZipFile]::Open($path, [IO.Compression.ZipArchiveMode]::Create)
            try {
                if ($kind -eq 'full') {
                    foreach ($name in $inherited) {
                        $stream = $priorIndex[$name].Open()
                        try { Copy-ZipEntry $destination $name $stream } finally { $stream.Dispose() }
                    }
                }
                $productName = if ($kind -eq 'plugin') { 'EtgMultiplayerMod.dll' } else { $fullProductPath }
                $stream = [IO.File]::OpenRead($productPath)
                try { Copy-ZipEntry $destination $productName $stream } finally { $stream.Dispose() }
                $packageBridgePath = if ($kind -eq 'plugin') { $pluginBridgePath } else { $bridgePath }
                $stream = [IO.File]::OpenRead($nativeDllPath)
                try { Copy-ZipEntry $destination $packageBridgePath $stream } finally { $stream.Dispose() }
                $stream = [IO.File]::OpenRead($nativeStampPath)
                try { Copy-ZipEntry $destination "$packageBridgePath.build.txt" $stream } finally { $stream.Dispose() }
                foreach ($note in $notes) {
                    if ($kind -eq 'full') { Require ($note.Name -notin $inherited) "New notes collide with inherited license: $($note.Name)" }
                    $stream = [IO.File]::OpenRead($note.FullName)
                    try { Copy-ZipEntry $destination $note.Name $stream } finally { $stream.Dispose() }
                }
            } finally { $destination.Dispose() }
        }
    } else {
        Require ([bool]$PluginZip -and [bool]$FullZip) 'Verify requires PluginZip and FullZip'
        $PluginZip = (Resolve-Path -LiteralPath $PluginZip).Path
        $FullZip = (Resolve-Path -LiteralPath $FullZip).Path
    }
    Check-Package $PluginZip 'plugin' @()
    Check-Package $FullZip 'full' $inherited
    $report.ok = $true
} catch {
    $report.failure = $_.Exception.Message
} finally {
    if ($null -ne $previous) { $previous.Dispose() }
    $report.checks = $checks
    [IO.File]::WriteAllText((Join-Path $outputRoot 'result.json'), ($report | ConvertTo-Json -Depth 6).Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
}
if (-not $report.ok) { Write-Output "RELEASE_PACKAGES FAIL $($report.failure) result=$outputRoot\result.json"; exit 1 }
Write-Output "RELEASE_PACKAGES PASS mode=$Mode checks=$checks result=$outputRoot\result.json"
