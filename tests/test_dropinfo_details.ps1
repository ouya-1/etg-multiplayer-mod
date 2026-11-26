param(
    [Parameter(Mandatory=$true)][string]$SourceRoot,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$Compiler = 'C:/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe'
)
$ErrorActionPreference = 'Stop'
$panel = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoPanel.cs') -Raw
$details = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoDetails.cs') -Raw
$text = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoText.cs') -Raw
$sharing = Get-Content -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerSharing.cs') -Raw
function Extract([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing: $signature" }
    $open = $source.IndexOf('{', $start)
    $depth = 0
    for ($i = $open; $i -lt $source.Length; $i++) {
        if ($source[$i] -eq '{') { $depth++ }
        if ($source[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $source.Substring($start, $i - $start + 1) } }
    }
    throw "Unclosed: $signature"
}
if (!$panel.Contains('GUI.BeginScrollView(viewport, dropInfoScroll') -or !$panel.Contains('DropInfoTextGeneration')) { throw 'Full text or live refresh is not connected' }
if (!$panel.Contains('string shareHint = dropInfoRow.pickup != null')) { throw 'Share prompt must be recomputed per draw, not cached in the row' }
if ($panel.IndexOf('EnsureDropInfoStyles(scale);', [StringComparison]::Ordinal) -gt $panel.IndexOf('SyncDropInfoRow(scale);', [StringComparison]::Ordinal)) { throw 'Styles must exist before BuildDropInfoRow measures text' }
if ($panel.Contains('float perChar') -or $panel.Contains('row.sub') -or $panel.Contains('dropInfoIconResolveBudget = DropInfoIconResolvePerDraw')) { throw 'Obsolete panel path remains' }
if (!$sharing.Contains('NetPickup entry = PrivatePickupToShare();')) { throw 'Sharing input does not use selected item' }
$parts = @(
    (Extract $panel 'private DropInfoRow BuildDropInfoRow('),
    (Extract $panel 'private static float MeasureDropInfoWidth('),
    (Extract $panel 'private static string DropInfoName('),
    (Extract $panel 'private static string StripDropInfoCloneSuffix('),
    (Extract $panel 'private string DropInfoQualityText('),
    (Extract $panel 'private static Color DropInfoQualityColor('),
    (Extract $panel 'private string DropInfoShootStyle('),
    (Extract $panel 'private string DropInfoDescription('),
    (Extract $panel 'private static string CleanDropInfoText('),
    (Extract $panel 'private string FitDropInfoText('),
    (Extract $panel 'private static float DropInfoTextHeight('),
    (Extract $panel 'private static float DropInfoLineHeight('),
    (Extract $panel 'private int DropInfoOwnerBucket('),
    (Extract $panel 'private string DropInfoOwnerNote('),
    (Extract $panel 'private string DropInfoItemNote('),
    (Extract $panel 'private string ShareKeyName('),
    (Extract $panel 'private string DropInfoShareHintText('),
    (Extract $sharing 'private NetPickup PrivatePickupToShare()'),
    (Extract $details 'private static string DropInfoNumber('),
    (Extract $details 'private string DropInfoItemType('),
    (Extract $details 'private static float DropInfoProjectileDamage('),
    (Extract $details 'private static float DropInfoProjectileExplosion('),
    (Extract $details 'private static float DropInfoAverageProjectileDamage('),
    (Extract $details 'private static float DropInfoAverageProjectileExplosion('),
    (Extract $details 'private static Projectile DropInfoFullChargeProjectile('),
    (Extract $details 'private static Projectile DropInfoStatsProjectile('),
    (Extract $details 'private string DropInfoGunDamageText('),
    (Extract $details 'private string DropInfoGunDamageValues('),
    (Extract $details 'private static float DropInfoModuleDamagePerShot('),
    (Extract $details 'private void AppendDropInfoGunStats('),
    (Extract $details 'private int DropInfoGunStatsSignature('),
    (Extract $details 'private float DropInfoEstimatedDps('),
    (Extract $details 'private static float DropInfoModuleShotsPerSecond('),
    (Extract $details 'private string DropInfoSynergyText('),
    (Extract $details 'private static bool DropInfoSynergyActive('),
    (Extract $details 'private static bool DropInfoSynergyContains('),
    (Extract $details 'private static bool DropInfoSynergyListContains('),
    (Extract $details 'private static string DropInfoSynergyName('),
    (Extract $details 'private string DropInfoSynergyNeeds('),
    (Extract $details 'private static int DropInfoSynergyAppendNames('),
    (Extract $details 'private static void DropInfoSynergyAddIds('),
    (Extract $details 'private static string DropInfoSynergyPickupName('),
    (Extract $text 'private enum DropInfoLabel'),
    (Extract $text 'private string DropInfoTextLabel('),
    (Extract $text 'internal string DropInfoTextOwnerNote('),
    (Extract $text 'private static string DropInfoTextOwnerRow('),
    (Extract $text 'private static string DropInfoTextOr('),
    (Extract $text 'private static DropInfoTextDocument DropInfoTextBuiltin(')
)
$fixture = Get-Content -LiteralPath (Join-Path $SourceRoot 'tests/DropInfoDetailTests.cs') -Raw
$assertions = Get-Content -LiteralPath (Join-Path $SourceRoot 'tests/DropInfoDetailTests.Assertions.cs') -Raw
$source = $fixture.Replace('    // METHODS', ($parts -join "`n") + "`n" + $assertions)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$cs = Join-Path $OutputDirectory 'DropInfoDetailTests.cs'
$exe = Join-Path $OutputDirectory 'DropInfoDetailTests.exe'
[IO.File]::WriteAllText($cs, $source, [Text.UTF8Encoding]::new($false))
& $Compiler -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" $cs
if ($LASTEXITCODE -ne 0) { throw 'C#5 detail test compilation failed' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'DropInfo detail method checks failed' }
