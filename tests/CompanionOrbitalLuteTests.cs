using System;
using System.Reflection;
using UnityEngine;

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public float PixelsPerUnit = 16f;
}
public partial class NativeRigidbodyGeometry
{
    public PixelCollider PrimaryPixelCollider;
}
public class NativeOrbitalBase
{
    public NativeRigidbodyGeometry specRigidbody;
}
public partial class NativeOrbital : NativeOrbitalBase
{
    private bool m_hasLuteBuff;
    private GameObject m_luteOverheadVfx;
    public void Bind(GameObject effect) { m_luteOverheadVfx = effect; m_hasLuteBuff = true; }
    public void Move() { UpdateVFXOnMovement(null, Vector2.zero, new IntVector2()); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool LegacyLuteShape(byte[] packet)
        {
            var projected = new byte[LegacyCompanionsWire.StateHeader + packet.Length - CompanionsWire.StateHeader
                - packet[6] * (CompanionsWire.RecordHeaderSize - LegacyCompanionsWire.RecordHeaderSize)];
            Array.Copy(packet, projected, LegacyCompanionsWire.StateHeader);
            int sourceAt = CompanionsWire.StateHeader;
            int targetAt = LegacyCompanionsWire.StateHeader;
            for (int index = 0; index < packet[6]; index++)
            {
                int length = packet[sourceAt + 9];
                Array.Copy(packet, sourceAt, projected, targetAt, LegacyCompanionsWire.RecordHeaderSize);
                Array.Copy(packet, sourceAt + CompanionsWire.RecordHeaderSize, projected,
                    targetAt + LegacyCompanionsWire.RecordHeaderSize, length);
                sourceAt += CompanionsWire.RecordHeaderSize + length;
                targetAt += LegacyCompanionsWire.RecordHeaderSize + length;
            }
            return LegacyCompanionsWire.IsStateShape(projected, ProtocolRevision);
        }

        private static Vector2 ResourceCenter(int offsetX, int offsetY, int width, int height)
        {
            var native = new NativeRigidbodyGeometry {
                PrimaryPixelCollider = new PixelCollider {
                    Position = new Vector2(offsetX, offsetY), Width = width, Height = height
                }
            };
            return native.UnitCenter;
        }

        private LocalCompanion OrbitalSource(byte kind, int itemId, GameObject effect)
        {
            var orbital = new PlayerOrbital {
                sprite = new tk2dBaseSprite { Collection = collection },
                spriteAnimator = new tk2dSpriteAnimator {
                    Library = new tk2dSpriteAnimation { clips = resourceClips }, CurrentClip = resourceClips[0]
                }
            };
            orbital.Bind(effect);
            var local = new LocalCompanion {
                key = 1, kind = kind, target = orbital, itemId = itemId,
                definition = BitConverter.GetBytes(itemId), definitionLength = 4,
                spawnedAt = Time.unscaledTime
            };
            companionLocalLive.Add(local);
            return local;
        }

        private static void OrbitalCase(byte kind, int offsetX, int offsetY, int width, int height, string label)
        {
            Vector2 resourceCenter = ResourceCenter(offsetX, offsetY, width, height);
            SpawnManager.created.Clear();
            var plugin = new EtgMultiplayerPlugin();
            var nativeEffect = new GameObject();
            LocalCompanion local = plugin.OrbitalSource(kind, 263, nativeEffect);
            plugin.companionStateTimer = 0.1f;
            plugin.ReadLocalCompanionState(local, kind);
            Check((local.flags & CompanionsWire.FlagLuteBuff) != 0, label + " actual effect sampled");
            Check(Near(plugin.companionStateTimer, 0f), label + " appearance advances send");
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 1, label + " appearance emits real state");
            if (plugin.sent.Count != 0)
            {
                Check(CompanionsWire.IsStateShape(plugin.sent[0], ProtocolRevision), label + " current packet accepted");
                Check(!LegacyLuteShape(plugin.sent[0]),
                    label + " old flag schema rejects orbital buff after envelope projection");
            }
            CompanionProxy proxy = plugin.Deliver(local, true);
            GameObject root = proxy.go;
            var collider = new PixelCollider {
                ManualOffsetX = offsetX, ManualOffsetY = offsetY, ManualWidth = width, ManualHeight = height
            };
            var body = new SpeculativeRigidbody { PrimaryPixelCollider = collider, transform = root.transform };
            root.orbital = new PlayerOrbital {
                specRigidbody = body, shootProjectile = new GameObject(), orbitRadius = 2.5f, orbitDegreesPerSecond = 120f
            };
            plugin.ReadCompanionProxySettings(proxy, root);
            FieldInfo offset = typeof(CompanionProxy).GetField("orbitalCenterOffset");
            Check(collider.regenerateCalls == 1, label + " generates collider geometry before strip without registering body");
            Check(offset != null && Near(((Vector2)offset.GetValue(proxy)).x, resourceCenter.x)
                && Near(((Vector2)offset.GetValue(proxy)).y, resourceCenter.y), label + " actual body center cached");
            root.orbital.specRigidbody = null;
            root.orbital = null;
            proxy.shouldRotate = true;
            proxy.orbitSpeed = 0f;
            proxy.orbitPhaseSet = true;
            proxy.orbitSamplePending = false;
            proxy.orbitPhase = 90f;
            proxy.sprite.centerOffset = new Vector2(5f, 7f);
            proxy.sprite.depthShift = 3f;
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0.001f);
            var oracle = new NativeOrbital { specRigidbody = new NativeRigidbodyGeometry {
                PrimaryPixelCollider = new PixelCollider { Width = width, Height = height }
            } };
            var oracleEffect = new GameObject();
            oracle.Bind(oracleEffect);
            foreach (Vector2 position in new[] {
                new Vector2(1.0625f, 2.125f), new Vector2(-1.0625f, -2.1875f), new Vector2(0f, 0f)
            })
            {
                proxy.pos = position;
                if (proxy.luteVfx != null) proxy.luteVfx.transform.rotation = Quaternion.Euler(0f, 0f, 75f);
                plugin.DriveCompanionProxy(proxy, position, 0f);
                Check(proxy.luteVfx != null, label + " visible buff built");
                if (proxy.luteVfx == null) continue;
                oracle.specRigidbody.PrimaryPixelCollider.Position = new Vector2(
                    position.x * 16f + offsetX, position.y * 16f + offsetY);
                oracle.Move();
                Vector3 actual = proxy.luteVfx.transform.position;
                Vector3 expected = oracleEffect.transform.position;
                Check(Near(actual.x, expected.x) && Near(actual.y, expected.y) && Near(actual.z, expected.z),
                    label + " XYZ matches full native movement method");
                Check(Near(proxy.go.transform.localRotation.z, 90f)
                    && Near(proxy.luteVfx.transform.rotation.z, 0f), label + " rotating root keeps icon upright");
                Check(Near(proxy.luteVfx.sprite.HeightOffGround, 0f), label + " native prefab height retained");
                Check(proxy.sprite.attachments.Count == 0, label + " no Actor renderer attachment");
            }
            GameObject first = proxy.luteVfx;
            plugin.SetCompanionProxyVisible(proxy, false);
            Check(first != null && !first.sprite.renderer.enabled, label + " owner hide hides buff");
            plugin.SetCompanionProxyVisible(proxy, true);
            Check(first != null && first.sprite.renderer.enabled, label + " owner show restores buff");
            UnityEngine.Object.Destroy(nativeEffect);
            plugin.ReadLocalCompanionState(local, kind);
            Check((local.flags & CompanionsWire.FlagLuteBuff) == 0, label + " Unity destroyed effect clears sampled bit");
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 2 && CompanionsWire.IsStateShape(plugin.sent[1], ProtocolRevision)
                && LegacyLuteShape(plugin.sent[1]), label + " disappearance retains legacy clear flags");
            plugin.Deliver(local, false);
            plugin.DriveCompanionProxy(proxy, proxy.pos, 0f);
            Check(!ReferenceEquals(first, null) && first.destroyed, label + " native end destroys displayed buff");
            ((PlayerOrbital)local.target).Bind(new GameObject());
            plugin.ReadLocalCompanionState(local, kind);
            proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, proxy.pos, 0f);
            GameObject second = proxy.luteVfx;
            plugin.DestroyCompanionProxy(null, 1, proxy, "presentation suspended");
            Check(!ReferenceEquals(second, null) && second.destroyed && root.destroyed,
                label + " suspension owns attached icon destruction");
            proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            GameObject rebuilt = proxy.luteVfx;
            Check(rebuilt != null && !ReferenceEquals(rebuilt, second), label + " rebuild creates one current icon");
            plugin.DestroyCompanionProxy(plugin.companionProxies[0], 1, proxy, "ends");
            Check(!plugin.companionProxies[0].ContainsKey(1) && !ReferenceEquals(rebuilt, null) && rebuilt.destroyed,
                label + " ends removes identity and icon");
        }

        private static void NoEffectCases()
        {
            foreach (byte kind in new[] { CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            foreach (int itemId in new[] { 260, 263 })
            {
                SpawnManager.created.Clear();
                var plugin = new EtgMultiplayerPlugin();
                LocalCompanion local = plugin.OrbitalSource(kind, itemId, null);
                plugin.companionStateTimer = 0.1f;
                plugin.ReadLocalCompanionState(local, kind);
                Check((local.flags & CompanionsWire.FlagLuteBuff) == 0,
                    "no actual effect cannot invent icon item=" + itemId + " kind=" + kind);
                Check(Near(plugin.companionStateTimer, 0.1f), "absent buff does not force extra state");
                CompanionProxy proxy = plugin.Deliver(local, false);
                plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
                Check(proxy.luteVfx == null && SpawnManager.created.Count == 0, "no-effect state never spawns icon");
                plugin.SendCompanionState();
                Check(plugin.sent.Count == 1 && CompanionsWire.IsStateShape(plugin.sent[0], ProtocolRevision)
                    && LegacyLuteShape(plugin.sent[0]), "no-effect orbital retains legal old flags");
            }
        }

        private static void CapabilityCases()
        {
            foreach (bool projectile in new[] { false, true })
            {
                var plugin = new EtgMultiplayerPlugin();
                var collider = new PixelCollider { ManualOffsetX = 8, ManualWidth = 8, ManualHeight = 8 };
                var root = new GameObject();
                root.orbital = new PlayerOrbital {
                    shootProjectile = projectile ? new GameObject() : null,
                    specRigidbody = projectile ? null : new SpeculativeRigidbody {
                        PrimaryPixelCollider = collider, transform = root.transform
                    }
                };
                var proxy = new CompanionProxy { kind = CompanionKindOrbital, go = root };
                plugin.ReadCompanionProxySettings(proxy, root);
                Check(collider.regenerateCalls == 0, "native capability gate skips geometry projectile=" + projectile);
                FieldInfo offset = typeof(CompanionProxy).GetField("orbitalCenterOffset");
                Vector2 centerOffset = offset == null ? Vector2.zero : (Vector2)offset.GetValue(proxy);
                Check(Near(centerOffset.x, 0f) && Near(centerOffset.y, 0f),
                    "unsupported capability does not invent center projectile=" + projectile);
            }
        }

        public static int RunOrbitalLute()
        {
            Main();
            NoEffectCases();
            CapabilityCases();
            OrbitalCase(CompanionKindOrbital, -4, -4, 8, 8, "orange263");
            OrbitalCase(CompanionKindOrbitalUpgrade, -6, -6, 12, 12, "orange263-upgrade");
            OrbitalCase(CompanionKindOrbital, -5, -5, 10, 13, "nonzero-geometry-control");
            Console.WriteLine("COMPANION_ORBITAL_LUTE checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class CompanionOrbitalLuteEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunOrbitalLute(); }
}
