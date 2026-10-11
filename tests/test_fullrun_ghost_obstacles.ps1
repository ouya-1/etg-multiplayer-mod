param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayFullRun.cs'))
$methods = foreach ($name in @('FullRunObstacleAllows','FullRunCellAllowed')) {
    $match = [regex]::Match($source, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if (-not $match.Success) { throw "Missing method: $name" }
    $match.Value
}
$name = 'GhostObstacle' + [Guid]::NewGuid().ToString('N')
$code = @'
using System;
using System.Collections.Generic;
public class CLASS {
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    }
    public struct IntVector2 {
        public int x,y;
        public IntVector2(int x,int y) { this.x=x; this.y=y; }
        public Vector2 ToVector2() { return new Vector2(x,y); }
    }
    public class GameObject { public bool activeInHierarchy=true; }
    public class Health { public bool IsDead=true; }
    public class SpeculativeRigidbody {
        public bool enabled=true, CollideWithOthers=true;
        public GameObject gameObject=new GameObject();
        public object aiActor;
        public Health healthHaver;
        public List<SpeculativeRigidbody> ghosts=new List<SpeculativeRigidbody>();
        public bool IsGhostCollisionException(SpeculativeRigidbody other) { return other!=null && ghosts.Contains(other); }
    }
    public class Player { public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(); }
    public class PixelCollider {
        public bool Enabled=true,IsTrigger;
        public Vector2 UnitBottomLeft=new Vector2(0,0),UnitTopRight=new Vector2(1,1);
        public bool ContainsPixel(IntVector2 p) { return p.x>=0 && p.x<=16 && p.y>=0 && p.y<=16; }
    }
    public class FullRunObstacle {
        public SpeculativeRigidbody body=new SpeculativeRigidbody();
        public PixelCollider collider=new PixelCollider();
        public Vector2 playerMin=new Vector2(-.25f,-.25f),playerMax=new Vector2(.25f,.25f);
    }
    private Player combatPlayer=new Player();
    private IntVector2 combatPathStart=new IntVector2(-10,-10);
    private Dictionary<int,FullRunObstacle> fullRunObstacles=new Dictionary<int,FullRunObstacle>();
    private bool hazard;
    private bool FullRunEndingCellAllowed(IntVector2 cell) { return !hazard; }
    METHODS
    private int checks;
    private void Check(bool expected,string message) {
        checks++;
        if(FullRunCellAllowed(new IntVector2(0,0))!=expected) throw new Exception(message);
    }
    public static int Run() {
        var p=new CLASS(); var obstacle=new FullRunObstacle();
        p.fullRunObstacles.Add(1,obstacle);
        var body=obstacle.body; var player=p.combatPlayer.specRigidbody;
        p.Check(false,"ordinary solid blocks");
        player.ghosts.Add(body); p.Check(true,"mover exception permits planning");
        player.ghosts.Clear(); p.Check(false,"revoked mover exception blocks again");
        body.ghosts.Add(player); p.Check(true,"obstacle exception permits planning");
        p.hazard=true; p.Check(false,"ending hazard still blocks"); p.hazard=false;
        body.ghosts.Clear(); body.ghosts.Add(new SpeculativeRigidbody());
        p.Check(false,"another participant exception does not apply");
        player.ghosts.Add(new SpeculativeRigidbody());
        p.Check(false,"another obstacle exception does not apply");
        p.combatPlayer.specRigidbody=null; p.Check(false,"missing player body fails closed");
        p.combatPlayer=null; p.Check(false,"missing player fails closed");
        obstacle.collider.Enabled=false; p.Check(true,"disabled collider remains nonblocking");
        if(body.ghosts.Count!=1 || player.ghosts.Count!=1) throw new Exception("read-only contract");
        return p.checks+1;
    }
}
'@
$code = $code.Replace('CLASS', $name).Replace('METHODS', ($methods -join "`n"))
$type = Add-Type -TypeDefinition $code -PassThru | Where-Object Name -EQ $name
$checks = $type::Run()
$oldName = $name + 'Old'
$old = $code.Replace($name, $oldName).Replace(
    'if (playerBody != null && (body.IsGhostCollisionException(playerBody)',
    'if (false && (body.IsGhostCollisionException(playerBody)')
$oldType = Add-Type -TypeDefinition $old -PassThru | Where-Object Name -EQ $oldName
$detected = $false
try { $null = $oldType::Run() } catch {
    if ($_.Exception.ToString().Contains('mover exception permits planning')) { $detected = $true }
    else { throw }
}
if (-not $detected) { throw 'Missing ghost guard counterexample not detected' }
[pscustomobject]@{ status='PASS'; checks=$checks; counterexamples=1; nativeUnityExecution=$false }
