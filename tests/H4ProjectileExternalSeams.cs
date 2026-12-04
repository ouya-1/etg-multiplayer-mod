namespace EtgMultiplayer
{
    public sealed class ProjectileReflectionObservation { }
    public sealed class ProjectileReflectionAgunimState { }
    public static class DrawSmoothing
    {
        public static void Clear(Projectile projectile) { }
        public static void Corrected(Projectile projectile, UnityEngine.Vector2 expected, UnityEngine.Vector2 target) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ReflectionEndpoint { public void Close() { } }
        private sealed class ClientReflectionPending { public ReflectionEndpoint endpoint; }
        private readonly System.Collections.Generic.List<ClientReflectionPending> clientReflectionPending =
            new System.Collections.Generic.List<ClientReflectionPending>();
        private void RetireClientReflectionExecution(Projectile projectile) { }
        private NetworkProjectile RentClientNetworkProjectile() { return new NetworkProjectile(); }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { }
        private void ReturnHostNetworkProjectile(NetworkProjectile state) { }
    }
}
