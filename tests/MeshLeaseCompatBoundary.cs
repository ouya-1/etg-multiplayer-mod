using System;

public class Gun { public int PickupObjectId; }
public static class PickupObjectDatabase { public static Gun GetById(int id) { return null; } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int PlayerShotSourceId(Projectile shot) { return shot.PossibleSourceGun == null ? -1 : shot.PossibleSourceGun.PickupObjectId; }
        private static bool ShadowDrawsPlayerShot(PlayerController owner, Projectile shot) { return false; }
        private sealed class UnityGenericBeamRenderSink : ICompatBeamRenderSink
        {
            public UnityGenericBeamRenderSink(EtgMultiplayerPlugin plugin) { }
            public object Apply(object handle, CompatBeamMeshFrame frame) { throw new NotSupportedException("Unexpected generic beam in stock lease fixture"); }
            public void Destroy(object handle) { throw new NotSupportedException("Unexpected generic beam in stock lease fixture"); }
        }
    }
}
