#requires -Version 7
# Replay 10 Hz snapshots on an unscaled render clock without starting the game.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$boss = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBosses.cs'))
$motion = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBossIntroMotion.cs'))
$frame = [regex]::Match($boss, '(?ms)^        private sealed class BossFrame\s*\{.*?^        \}').Value
$dummy = [regex]::Match($boss, 'private const byte BossIntroFlagDummySource = \d+;').Value
if (!$frame -or !$dummy) { throw 'Missing BossFrame or dummy source flag' }
$code = @"
$motion
namespace UnityEngine
{
    static class Time { public static float unscaledTime; }
    static class Mathf
    {
        public static float Clamp01(float v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        public static float Lerp(float a, float b, float t) { return a + (b-a)*t; }
    }
    struct Color {}
    struct Vector2
    {
        public float x, y;
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x=a.x-b.x, y=a.y-b.y }; }
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
        { return new Vector2 { x=Mathf.Lerp(a.x,b.x,t), y=Mathf.Lerp(a.y,b.y,t) }; }
    }
    struct Vector3
    {
        public float x, y, z;
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3 { x=a.x-b.x, y=a.y-b.y, z=a.z-b.z }; }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { return new Vector3 { x=Mathf.Lerp(a.x,b.x,t), y=Mathf.Lerp(a.y,b.y,t), z=Mathf.Lerp(a.z,b.z,t) }; }
    }
}
namespace EtgMultiplayer
{
    using IntVector2 = System.Int32;
    public partial class EtgMultiplayerPlugin
    {
        $dummy
        $frame
        static void Check(bool ok, string label) { if (!ok) throw new System.Exception(label); }
        static bool Near(float x, float y) { return System.Math.Abs(x-y) < .001f; }
        static BossFrame Frame(float x)
        {
            return new BossFrame { id=1, room=1, flags=25, camera=new Vector2 { x=x },
                spriteOffset=new Vector2 { y=x }, introPosition=new Vector3 { y=x },
                introHeight=x, zoomCurrent=1+x*.1f };
        }
        BossIntroMotion At(BossFrame frame, float now)
        {
            Time.unscaledTime = now;
            return SampleBossIntroMotion(frame);
        }
        public void Run()
        {
            var a = Frame(1);
            var b = Frame(2);
            Check(At(a,0).camera.x == 1 && At(b,.1f).camera.x == 1, "first frame and packet boundary");
            var m = At(b,.15f);
            Check(Near(m.camera.x,1.5f) && Near(m.zoom,1.15f) && Near(m.offset.y,1.5f)
                && Near(m.sprite.y,1.5f) && Near(m.height,1.5f), "halfway");
            Check(b.camera.x == 2 && b.introPosition.y == 2, "wire values changed");
            Check(Near(At(b,.25f).camera.x,2), "hold without extrapolation");
            var c = Frame(3);
            Check(At(c,.5f).camera.x == 3, "long gap");
            var cut = Frame(4); cut.phase = 1;
            Check(At(cut,.6f).camera.x == 4, "phase cut");
            var room = Frame(5); room.phase = 1; room.room = 2;
            Check(At(room,.7f).camera.x == 5, "room cut");
            var jump = Frame(20); jump.phase = 1; jump.room = 2;
            Check(At(jump,.8f).camera.x == 20, "teleport");
            var swap = Frame(21); swap.phase = 1; swap.room = 2; swap.flags |= BossIntroFlagDummySource;
            m = At(swap,.9f);
            Check(m.sprite.y == 21 && m.camera.x == 20, "dummy swap does not interrupt camera");
            var other = Frame(22); other.id = 2;
            Check(At(other,.9f).camera.x == 22 && Near(At(swap,.95f).camera.x,20.5f), "independent bosses");
            var combat = Frame(22); combat.flags = 2;
            Check(At(combat,.96f) == null && At(swap,.97f).camera.x == 21, "combat and re-entry");
            bossIntroMotions.Clear();
            for (int i=0; i<=10; ++i)
                Check(Near(At(Frame(i),i*.1f).camera.x,System.Math.Max(0,i-1)), "one render per packet");
            bossIntroMotions.Clear();
            int moves=0, packets=0;
            float last=0;
            BossFrame current=Frame(0);
            for (int i=0; i<=144; ++i)
            {
                int n=i*10/144;
                if (n>packets) { current=Frame(n); packets=n; }
                float x=At(current,i/144f).camera.x;
                Check(x>=last && x-last<.09f,"render step");
                if (x>last) moves++;
                last=x;
            }
            Check(moves>=125 && Near(At(current,1.11f).camera.x,10),"smooth pan and settle");
            System.Console.WriteLine("PASS intro motion: 10 target changes, {0} moving frames at 144 Hz",moves);
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::new().Run()
