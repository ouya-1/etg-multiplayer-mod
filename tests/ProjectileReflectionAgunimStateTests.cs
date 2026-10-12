using System;

// Explicit scalar/lifecycle fixtures, not the game's bounce algorithm or Unity components.
public partial class AgunimReflectProjectile
{
    public int[] NumBounces = { 1, 2, 3, 4 };
    public float[] SpeedIncreases = { 1f, 2f, 3f, 4f };
    public float[] AnimSpeedMultipliers = { 1.2f, 1.3f, 1.4f, 1.5f };
    public float[] BossReflectSpreads = { 2f, 4f, 6f };
    public float[] PlayerReflectFriction = { 0.1f, 0.2f, 0.3f, 0.4f };
    public float[] BossReflectFriction = { 0.2f, 0.3f, 0.4f };
    private int m_playerReflects;
    public int lifecycleCalls;
    public int TestPlayerReflects { get { return m_playerReflects; } set { m_playerReflects = value; } }
    public void Awake() { lifecycleCalls++; }
    public void OnSpawned() { lifecycleCalls++; }
    private void OnReflected(Projectile projectile) { lifecycleCalls++; }
}
public sealed class DerivedAgunimFixture : AgunimReflectProjectile { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static Projectile AgunimShot(int count, float timeScale)
        {
            Projectile p = Shot();
            p.agunimComponents = new[] { new AgunimReflectProjectile { TestPlayerReflects = count } };
            p.spriteAnimator.OverrideTimeScale = timeScale;
            return p;
        }

        private static ProjectileReflectionAgunimState AgunimState(Projectile p)
        {
            ProjectileReflectionAgunimState state;
            Require(ProjectileReflectionAgunimNative.TryCapture(p, out state) && state != null,
                "Agunim scalar capture failed.");
            return state;
        }

        private static void StopAgunimFixture(Projectile p)
        { p.enabled = false; p.specRigidbody.enabled = false; }

        private static bool UnchangedAgunimTarget(Projectile p)
        {
            return p.agunimComponents[0].TestPlayerReflects == 0
                && p.spriteAnimator.OverrideTimeScale == -1f
                && p.agunimComponents[0].lifecycleCalls == 0 && p.calls == 0 && p.spawned == 0;
        }

        private static void ChangeAgunimConfiguration(AgunimReflectProjectile component, int index,
            bool missing)
        {
            switch (index)
            {
                case 0:
                    if (missing) component.NumBounces = null;
                    else component.NumBounces[0]++;
                    break;
                case 1:
                    if (missing) component.SpeedIncreases = null;
                    else component.SpeedIncreases[0] += 0.5f;
                    break;
                case 2:
                    if (missing) component.AnimSpeedMultipliers = null;
                    else component.AnimSpeedMultipliers[0] += 0.5f;
                    break;
                case 3:
                    if (missing) component.BossReflectSpreads = null;
                    else component.BossReflectSpreads[0] += 0.5f;
                    break;
                case 4:
                    if (missing) component.PlayerReflectFriction = null;
                    else component.PlayerReflectFriction[0] += 0.5f;
                    break;
                case 5:
                    if (missing) component.BossReflectFriction = null;
                    else component.BossReflectFriction[0] += 0.5f;
                    break;
            }
        }

        private static void RunAgunimStateTests()
        {
            ProjectileReflectionLease lease = new ProjectileReflectionLease(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2, 7, 9);
            ProjectileReflectionObservation frame = new ProjectileReflectionObservation {
                SpriteId = -1, ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f
            };
            ProjectileReflectionAgunimState state = AgunimState(AgunimShot(2, 2.25f));
            byte[] data = ProjectileReflectionStateCodec.Encode(lease, frame, state);
            Case("agunim-state-roundtrip-and-legacy-layout", delegate {
                ProjectileReflectionObservation decoded;
                ProjectileReflectionAgunimState component;
                Require(data != null && data.Length == 206
                    && ProjectileReflectionStateCodec.TryRead(data, lease, out decoded, out component)
                    && component.PlayerReflects == 2 && component.AnimationTimeScale == 2.25f
                    && component.ConfigurationHash == state.ConfigurationHash && decoded.SpriteId == -1,
                    "Agunim envelope lost a scalar or common observation.");
                byte[] legacy = ProjectileReflectionObservationCodec.EncodeObservation(lease, frame);
                Require(SameBytes(legacy, ProjectileReflectionStateCodec.Encode(lease, frame, null))
                    && legacy.Length == 190
                    && ProjectileReflectionStateCodec.TryRead(legacy, lease, out decoded, out component)
                    && component == null
                    && !ProjectileReflectionObservationCodec.TryReadObservation(data, lease, out decoded),
                    "The original observation format changed or accepted an unknown envelope.");
            });
            Case("agunim-state-negative-animation-sentinel", delegate {
                Projectile p = AgunimShot(0, -1f);
                ProjectileReflectionAgunimState sentinel = AgunimState(p);
                StopAgunimFixture(p);
                p.spriteAnimator.OverrideTimeScale = 3f;
                Require(ProjectileReflectionAgunimNative.TryRestoreStopped(p, sentinel)
                    && p.spriteAnimator.OverrideTimeScale == -1f, "Native animation sentinel was normalized.");
            });
            Case("agunim-state-stopped-restore-has-no-callback-or-enable", delegate {
                Projectile p = AgunimShot(0, -1f);
                GameActor owner = p.Owner;
                StopAgunimFixture(p);
                int callbacks = 0;
                p.reflected = delegate { callbacks++; };
                Require(ProjectileReflectionAgunimNative.TryRestoreStopped(p, state)
                    && p.agunimComponents[0].TestPlayerReflects == 2
                    && p.spriteAnimator.OverrideTimeScale == 2.25f
                    && !p.enabled && !p.specRigidbody.enabled
                    && p.agunimComponents[0].lifecycleCalls == 0 && callbacks == 0
                    && p.calls == 0 && p.spawned == 0 && p.despawned == 0
                    && ReferenceEquals(p.Owner, owner) && p.Speed == 10f && p.baseData.damage == 1f,
                    "Scalar restoration replayed native behavior or changed unrelated state.");
            });
            for (int mode = 0; mode < 3; mode++)
            {
                int active = mode;
                Case("agunim-state-reject-active-" + active, delegate {
                    Projectile p = AgunimShot(0, -1f);
                    p.enabled = active != 1;
                    p.specRigidbody.enabled = active != 0;
                    Require(!ProjectileReflectionAgunimNative.TryRestoreStopped(p, state)
                        && UnchangedAgunimTarget(p), "An active projectile or body accepted restoration.");
                });
            }
            for (int i = 0; i < 6; i++)
            {
                int index = i;
                Case("agunim-state-reject-configuration-" + index, delegate {
                    Projectile p = AgunimShot(0, -1f);
                    ChangeAgunimConfiguration(p.agunimComponents[0], index, false);
                    StopAgunimFixture(p);
                    Require(!ProjectileReflectionAgunimNative.TryRestoreStopped(p, state)
                        && UnchangedAgunimTarget(p), "Mismatched numeric tuning changed the target.");
                });
                Case("agunim-state-reject-missing-configuration-" + index, delegate {
                    Projectile p = AgunimShot(0, -1f);
                    ChangeAgunimConfiguration(p.agunimComponents[0], index, true);
                    StopAgunimFixture(p);
                    ProjectileReflectionAgunimState captured;
                    Require(!ProjectileReflectionAgunimNative.TryCapture(p, out captured) && captured == null
                        && !ProjectileReflectionAgunimNative.TryRestoreStopped(p, state)
                        && UnchangedAgunimTarget(p), "Missing tuning produced a usable scalar state.");
                });
            }
            Case("agunim-state-reject-counter-outside-player-arrays", delegate {
                Projectile p = AgunimShot(5, -1f);
                ProjectileReflectionAgunimState captured;
                Require(!ProjectileReflectionAgunimNative.TryCapture(p, out captured) && captured == null,
                    "A counter beyond the player arrays was exported.");
                p.agunimComponents[0].TestPlayerReflects = 0;
                StopAgunimFixture(p);
                Require(!ProjectileReflectionAgunimNative.TryRestoreStopped(p,
                    new ProjectileReflectionAgunimState(int.MaxValue, 1f, state.ConfigurationHash))
                    && UnchangedAgunimTarget(p), "An unbounded incoming counter changed the target.");
            });
            Case("agunim-state-final-counter-can-exceed-boss-array-length", delegate {
                Projectile p = AgunimShot(4, 2f);
                ProjectileReflectionAgunimState last = AgunimState(p);
                StopAgunimFixture(p);
                p.agunimComponents[0].TestPlayerReflects = 0;
                Require(ProjectileReflectionAgunimNative.TryRestoreStopped(p, last)
                    && p.agunimComponents[0].TestPlayerReflects == 4,
                    "The final hit was rejected by a shorter boss return array.");
            });
            Case("agunim-state-presence-and-component-shape", delegate {
                Projectile normal = Shot();
                ProjectileReflectionAgunimState absent;
                Require(ProjectileReflectionAgunimNative.TryCapture(normal, out absent) && absent == null,
                    "Ordinary projectiles need a synthetic component.");
                StopAgunimFixture(normal);
                Require(ProjectileReflectionAgunimNative.TryRestoreStopped(normal, null)
                    && !ProjectileReflectionAgunimNative.TryRestoreStopped(normal, state),
                    "Component presence was not matched.");
                Projectile p = AgunimShot(0, -1f);
                StopAgunimFixture(p);
                Require(!ProjectileReflectionAgunimNative.TryRestoreStopped(p, null)
                    && UnchangedAgunimTarget(p), "A component silently accepted missing state.");
                p.agunimComponents = new[] { new AgunimReflectProjectile(), new AgunimReflectProjectile() };
                Require(!ProjectileReflectionAgunimNative.TryCapture(p, out absent)
                    && !ProjectileReflectionAgunimNative.TryRestoreStopped(p, state),
                    "Ambiguous duplicate components were accepted.");
                p.agunimComponents = new AgunimReflectProjectile[] { new DerivedAgunimFixture() };
                Require(!ProjectileReflectionAgunimNative.TryCapture(p, out absent),
                    "Unknown derived component state was declared supported.");
                p.agunimComponents = new[] { new AgunimReflectProjectile() };
                p.spriteAnimator = null;
                Require(!ProjectileReflectionAgunimNative.TryCapture(p, out absent)
                    && !ProjectileReflectionAgunimNative.TryRestoreStopped(p, state),
                    "Missing native animator was accepted.");
            });
            Case("agunim-state-reject-nonfinite-tuning", delegate {
                Projectile p = AgunimShot(0, -1f);
                p.agunimComponents[0].SpeedIncreases[0] = float.NaN;
                ProjectileReflectionAgunimState captured;
                Require(!ProjectileReflectionAgunimNative.TryCapture(p, out captured),
                    "Non-finite tuning produced a fingerprint.");
            });
            ProjectileReflectionAgunimState[] invalid = {
                new ProjectileReflectionAgunimState(-1, 1f, state.ConfigurationHash),
                new ProjectileReflectionAgunimState(0, float.NaN, state.ConfigurationHash),
                new ProjectileReflectionAgunimState(0, float.PositiveInfinity, state.ConfigurationHash),
                new ProjectileReflectionAgunimState(0, float.NegativeInfinity, state.ConfigurationHash),
                new ProjectileReflectionAgunimState(0, 1f, 0u)
            };
            for (int i = 0; i < invalid.Length; i++)
            {
                int index = i;
                Case("agunim-state-reject-invalid-scalar-" + index, delegate {
                    Projectile p = AgunimShot(0, -1f);
                    StopAgunimFixture(p);
                    Require(ProjectileReflectionStateCodec.Encode(lease, frame, invalid[index]) == null
                        && !ProjectileReflectionAgunimNative.TryRestoreStopped(p, invalid[index])
                        && UnchangedAgunimTarget(p), "Invalid scalar state was encoded or restored.");
                });
            }
            for (int i = 0; i < 4; i++)
            {
                int offset = i;
                Case("agunim-state-reject-envelope-header-" + offset, delegate {
                    byte[] corrupt = (byte[])data.Clone();
                    corrupt[offset] ^= 0x80;
                    ProjectileReflectionObservation common;
                    ProjectileReflectionAgunimState extra;
                    Require(!ProjectileReflectionStateCodec.TryRead(corrupt, lease, out common, out extra)
                        && common == null && extra == null, "Unknown envelope header was accepted.");
                });
            }
            foreach (int value in new[] { 8, 24, 40, 56, 58, 62 })
            {
                int offset = value;
                Case("agunim-state-reject-lease-byte-" + offset, delegate {
                    byte[] corrupt = (byte[])data.Clone();
                    corrupt[offset] ^= 1;
                    ProjectileReflectionObservation common;
                    ProjectileReflectionAgunimState extra;
                    Require(!ProjectileReflectionStateCodec.TryRead(corrupt, lease, out common, out extra)
                        && common == null && extra == null, "A different lease namespace was accepted.");
                });
            }
            Case("agunim-state-reject-length-and-invalid-wire-scalars", delegate {
                ProjectileReflectionObservation common;
                ProjectileReflectionAgunimState extra;
                for (int length = 0; length <= data.Length + 1; length++)
                {
                    if (length == data.Length) continue;
                    byte[] corrupt = new byte[length];
                    Buffer.BlockCopy(data, 0, corrupt, 0, Math.Min(data.Length, length));
                    Require(!ProjectileReflectionStateCodec.TryRead(corrupt, lease, out common, out extra)
                        && common == null && extra == null, "Truncated or appended envelope was accepted.");
                }
                foreach (int offset in new[] { 194, 198, 202 })
                {
                    byte[] corrupt = (byte[])data.Clone();
                    byte[] value = offset == 194 ? BitConverter.GetBytes(-1)
                        : offset == 198 ? BitConverter.GetBytes(float.NaN) : BitConverter.GetBytes(0u);
                    Buffer.BlockCopy(value, 0, corrupt, offset, 4);
                    Require(!ProjectileReflectionStateCodec.TryRead(corrupt, lease, out common, out extra)
                        && common == null && extra == null, "Invalid encoded scalar was accepted.");
                }
            });
            Case("agunim-state-fingerprint-covers-all-envelope-bytes", delegate {
                uint hash = ProjectileReflectionObservationCodec.Hash(data);
                for (int i = 0; i < data.Length; i++)
                {
                    byte[] changed = (byte[])data.Clone();
                    changed[i] ^= 1;
                    Require(ProjectileReflectionObservationCodec.Hash(changed) != hash,
                        "A changed envelope byte retained its fingerprint.");
                }
            });
            Case("agunim-state-native-release-and-result-include-private-state", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                Projectile p = AgunimShot(1, 1.5f);
                plugin.enemyStates.Add(17, new EnemyState { actor = (AIActor)p.Owner, floor = 1 });
                p.reflected = delegate {
                    p.agunimComponents[0].TestPlayerReflects = 2;
                    p.spriteAnimator.OverrideTimeScale = 2.25f;
                };
                Reflect(p, GameManager.Instance.PrimaryPlayer);
                HostProjectileReflection entry = Applied(plugin, p);
                ProjectileReflectionObservation common;
                ProjectileReflectionAgunimState before, after;
                Require(entry.stopped.agunimCaptured && entry.applied.agunimCaptured
                    && ProjectileReflectionStateCodec.TryRead(entry.stopped.encoded, WithVersion(entry, 1),
                        out common, out before) && before.PlayerReflects == 1
                    && before.AnimationTimeScale == 1.5f
                    && ProjectileReflectionStateCodec.TryRead(entry.applied.encoded, entry.authority.CurrentLease,
                        out common, out after) && after.PlayerReflects == 2
                    && after.AnimationTimeScale == 2.25f && p.calls == 1
                    && entry.applied.hash == ProjectileReflectionObservationCodec.Hash(entry.applied.encoded),
                    "The actual native hook omitted component state before or after the fixture body.");
            });
            Case("agunim-state-private-only-change-affects-result-hash", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                Projectile p = AgunimShot(0, 1f);
                Reflect(p, GameManager.Instance.PrimaryPlayer);
                HostProjectileReflection entry = Applied(plugin, p);
                NativeReflectionSnapshot before = plugin.CaptureNativeReflection(entry);
                p.agunimComponents[0].TestPlayerReflects = 1;
                NativeReflectionSnapshot after = plugin.CaptureNativeReflection(entry);
                Require(before.encoded != null && after.encoded != null && before.hash != after.hash,
                    "Private state was absent from the canonical result fingerprint.");
                p.Owner = new PlayerController();
                NativeReflectionSnapshot unknownBefore = plugin.CaptureNativeReflection(entry);
                p.agunimComponents[0].TestPlayerReflects = 2;
                NativeReflectionSnapshot unknownAfter = plugin.CaptureNativeReflection(entry);
                Require(unknownBefore.encoded == null && unknownAfter.encoded == null
                    && unknownBefore.hash != unknownAfter.hash,
                    "Private state was absent from a local-only native fingerprint.");
            });
            Case("agunim-state-final-parent-caller-state-is-captured", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                Projectile p = AgunimShot(0, -1f);
                CallWith(5, delegate {
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    p.agunimComponents[0].TestPlayerReflects = 2;
                    p.spriteAnimator.OverrideTimeScale = 3f;
                });
                HostProjectileReflection entry = Applied(plugin, p);
                Require(entry.applied.agunim.PlayerReflects == 2
                    && entry.applied.agunim.AnimationTimeScale == 3f && p.calls == 1,
                    "The scalar result was captured before the parent caller returned.");
            });
            Case("agunim-state-unsupported-capture-is-not-ordinary-export", delegate {
                EtgMultiplayerPlugin plugin = Plugin();
                Projectile p = AgunimShot(0, -1f);
                p.agunimComponents[0].SpeedIncreases = null;
                Reflect(p, GameManager.Instance.PrimaryPlayer);
                HostProjectileReflection entry = Applied(plugin, p);
                Require(!entry.applied.agunimCaptured && entry.applied.encoded == null
                    && p.calls == 1 && p.enabled && p.specRigidbody.enabled,
                    "Unsupported component state was exported as ordinary data or blocked local native behavior.");
            });
        }
    }
}
