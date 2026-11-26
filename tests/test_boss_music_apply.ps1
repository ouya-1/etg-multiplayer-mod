param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists' }
$text = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerBossMusic.cs'))
$method = [regex]::Match($text, '(?ms)^        private void TickClientBossMusic\(\)\r?\n        \{.*?^        \}').Value
if (!$method) { throw 'TickClientBossMusic missing' }
$template = @'
using System;
using System.Collections.Generic;
class GameObject { public string name = "fixture"; }
class AIActor { public GameObject gameObject = new GameObject(); }
class Music {
    public int calls, direct, normal, victory, calm; public bool fail;
    public GameObject lastEmitter;
    void Apply() { calls++; if(fail){ fail=false; throw new Exception("native fixture failure"); } }
    public void SwitchToDragunTwo() { Apply(); direct++; lastEmitter=GameManager.Instance.gameObject; }
    public void SwitchToBossMusic(string track, GameObject emitter) { Apply(); normal++; lastEmitter=emitter; }
    public void EndBossMusic() { Apply(); victory++; }
    public void EndBossMusicNoVictory() { Apply(); calm++; }
}
class GameManager {
    public static GameManager Instance; public Music DungeonMusicController = new Music(); public bool IsLoadingLevel;
    public GameObject gameObject = new GameObject { name="ManagerFixture" };
}
class Program {
    class EnemyState { public AIActor actor; }
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    bool bossMusicClientPending=true, sessionStarted=true, clientBossMusicPlaying=true;
    bool clientBossMusicAppliedPlaying, clientBossMusicHasApplied, clientBossMusicDragunTwo, bossMusicAppliedDragunTwo;
    bool clientBossMusicVictoryEnding, clientBossMusicAppliedVictoryEnding, bossMusicApplying;
    string clientBossMusicTrack="dragun", clientBossMusicAppliedTrack="";
    int clientBossMusicOwnerId, bossMusicClientApplies;
    GameObject gameObject = new GameObject();
    string lastLog;
    void LogBoth(string text) { lastLog=text; }
    __METHOD__
    static int Main() {
        int checkedCases=0;
        foreach(int mode in new[]{0,1,2,3}) {
            Program p=new Program(); GameManager gm=new GameManager(); GameManager.Instance=gm;
            p.clientBossMusicDragunTwo=mode==0; p.clientBossMusicPlaying=mode<2; p.clientBossMusicVictoryEnding=mode==2;
            if(mode>=2)p.clientBossMusicTrack="";
            gm.DungeonMusicController.fail=true; p.TickClientBossMusic();
            if(p.clientBossMusicHasApplied || p.bossMusicApplying || gm.DungeonMusicController.calls!=1) throw new Exception("failure cached as success "+mode);
            p.bossMusicClientPending=true; p.TickClientBossMusic();
            if(!p.clientBossMusicHasApplied || p.bossMusicApplying || gm.DungeonMusicController.calls!=2)throw new Exception("same-state retry missing "+mode);
            p.bossMusicClientPending=true; p.TickClientBossMusic();
            if(gm.DungeonMusicController.calls!=2)throw new Exception("success not idempotent "+mode);
            checkedCases++;
        }
        Program blocked=new Program(); GameManager.Instance=new GameManager { IsLoadingLevel=true }; blocked.TickClientBossMusic();
        if(!blocked.bossMusicClientPending || GameManager.Instance.DungeonMusicController.calls!=0)throw new Exception("loading drops pending");
        checkedCases++;
        int emitterFailures=0;
        foreach(bool direct in new[]{false,true}) foreach(bool mapped in new[]{false,true}) {
            var p=new Program { clientBossMusicDragunTwo=direct, clientBossMusicOwnerId=7 };
            var gm=new GameManager(); GameManager.Instance=gm;
            var actor=new AIActor(); actor.gameObject.name="BossReplica";
            if(mapped)p.enemyStates.Add(7,new EnemyState { actor=actor });
            p.TickClientBossMusic();
            var expected=direct ? gm.gameObject : mapped ? actor.gameObject : p.gameObject;
            var label=direct ? "GameManager" : mapped ? actor.gameObject.name : "plugin-fallback";
            if(gm.DungeonMusicController.lastEmitter!=expected || gm.DungeonMusicController.calls!=1
                || !p.lastLog.EndsWith(" emitter="+label+" owner=7",StringComparison.Ordinal))
            {
                Console.WriteLine("FAIL emitter direct="+direct+" mapped="+mapped+" log="+p.lastLog);
                emitterFailures++;
            }
            checkedCases++;
        }
        Console.WriteLine("BOSS_MUSIC_APPLY checks="+checkedCases+" failures="+emitterFailures+" nativeExecuted=false");
        return emitterFailures==0 ? 0 : 1;
    }
}
'@
[void](New-Item -ItemType Directory -Path $OutputDirectory)
$cs = Join-Path $OutputDirectory 'BossMusicApplyTests.cs'
$exe = Join-Path $OutputDirectory 'BossMusicApplyTests.exe'
[IO.File]::WriteAllText($cs, $template.Replace('__METHOD__', $method), [Text.UTF8Encoding]::new($false))
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 "/out:$exe" $cs 2>&1 | Tee-Object -FilePath (Join-Path $OutputDirectory 'compile.txt')
if($LASTEXITCODE -ne 0){ throw 'Fixture compile failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $OutputDirectory 'stdout.txt')
if($LASTEXITCODE -ne 0){throw 'Music apply regression failed'}
[ordered]@{passed=$true;checks=9;scope='Actual TickClientBossMusic; native controller stubs and no Wwise sound';sourceRoot=$SourceRoot;nativeExecuted=$false} | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'result.json')
