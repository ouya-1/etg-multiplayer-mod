#requires -Version 7
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists' }
$source = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerBosses.cs'))
function Extract([string]$signature, [string]$text = $source) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source: $signature" }
    $open = $text.IndexOf('{', $start)
    $depth = 0
    for ($i = $open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        if ($text[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) } }
    }
    throw "Unclosed: $signature"
}
$find = Extract 'private static tk2dBaseSprite FindReplicaIntroSprite('
$childrenSource = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerBossChildren.cs'))
$childPath = Extract 'private static string BossChildPath(' $childrenSource
$method = Extract 'private void DrawBossIntroActors('
$start = $method.IndexOf('            tk2dSprite sprite;', [StringComparison]::Ordinal)
$end = $method.IndexOf('            tk2dSprite gun;', $start, [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -lt 0) { throw 'Intro creation block not found' }
$block = $method.Substring($start, $end - $start)
$stubs = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'BossIntroSourceOwnershipFakes.cs.txt'))
$main = @'
    public static int Main() {
        Harness h = new Harness();
        h.Run();
        Console.WriteLine("INTRO_SOURCE_OWNERSHIP PASS checks=" + checks + "; native rendering not executed");
        return 0;
    }
    private static tk2dBaseSprite Sprite(string name, int frames) {
        return new tk2dBaseSprite { name = name, Collection = new tk2dSpriteCollectionData { name = name, spriteDefinitions = new object[frames] } };
    }
    private void Run() {
        AIActor normal = new AIActor { normal = true };
        normal.sprite = Sprite("body", 100);
        tk2dBaseSprite intro = Sprite("IntroDummy", 80);
        normal.children = new[] { normal.sprite, intro };
        normal.hierarchy = normal.children;
        Check(ReferenceEquals(FindReplicaIntroSprite(normal, 79), intro), "normal native intro identity");
        AIActor advanced = new AIActor { advanced = true };
        advanced.sprite = Sprite("body", 100);
        tk2dBaseSprite goldIntro = Sprite("IntroDummy", 135);
        tk2dBaseSprite wrong = Sprite("Neck", 500);
        advanced.children = new[] { wrong, goldIntro, advanced.sprite };
        advanced.hierarchy = advanced.children;
        foreach (tk2dBaseSprite child in advanced.children) child.parent = advanced;
        Check(FindReplicaIntroSprite(advanced, 129).Collection.name == "IntroDummy", "advanced dummy collection not arbitrary capacity");
        Check(FindReplicaIntroSprite(advanced, 140) != null, "unknown source retains legacy fallback");
        BossFrame frame = new BossFrame { id = 7, flags = (byte)(1 | 8 | 16 | 128), introSprite = 10 };
        hasChildren = true;
        mapped.parts[1] = new BossChildView { path = BossChildPath(wrong, advanced), source = wrong };
        ApplyIntroSource(frame, advanced);
        Check(clones == 1 && bossIntroSprites[7].Collection.name == "IntroDummy", "unmirrored intro still draws from correct collection");
        DestroyBossIntroActors(7);
        mapped.parts[2] = new BossChildView { path = BossChildPath(goldIntro, advanced), source = goldIntro };
        Check(mapped.parts[2].path == "IntroDummy[0]/", "actual child path excludes the component key suffix");
        ApplyIntroSource(frame, advanced);
        Check(clones == 1 && !bossIntroSprites.ContainsKey(7), "mirrored intro does not duplicate visible clone");
        ApplyIntroSource(frame, advanced);
        Check(clones == 1, "mirrored branch is idempotent");
        frame.flags = (byte)(1 | 8 | 16);
        ApplyIntroSource(frame, advanced);
        Check(clones == 2 && bossIntroSprites[7].Collection.name == "body", "legacy no-dummy flag retains body replay");
    }
}
'@
$sourceText = $stubs + "`n" + $block + "`n    }`n" + $find + "`n" + $childPath + "`n" + $main
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$cs = Join-Path $OutputDirectory 'IntroSourceOwnership.cs'
$exe = Join-Path $OutputDirectory 'IntroSourceOwnership.exe'
[IO.File]::WriteAllText($cs, $sourceText, [Text.UTF8Encoding]::new($false))
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 "/out:$exe" $cs
if ($LASTEXITCODE -ne 0) { throw 'compile failed' }
& $exe
$code = $LASTEXITCODE
Remove-Item -LiteralPath $cs, $exe
exit $code
