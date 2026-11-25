using System;
using System.Collections.Generic;

public sealed class GunIdleVFX { }
public sealed class GunderfuryController { }
public sealed class GunParticleSystemController { }
public sealed class GameObject { }
public sealed class tk2dSpriteAnimator { }
public sealed class tk2dBaseSprite { }
public sealed class ParticleSystem { }
public sealed class ParticleSystemRenderer { }

namespace UnityEngine
{
    public static class Object
    {
        public static void Destroy(object value) { }
    }
}

public sealed class Gun
{
    public int componentQueries;
    public bool idleVfx;
    public bool throwNextQuery;

    public T GetComponent<T>() where T : class
    {
        componentQueries++;
        if (throwNextQuery)
        {
            throwNextQuery = false;
            throw new InvalidOperationException("component query failed");
        }
        if (typeof(T) == typeof(GunIdleVFX) && idleVfx) return new GunIdleVFX() as T;
        return null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte RemoteGunChildKindNone = 0;
        private const byte RemoteGunChildKindIdleVfx = 1;
        private const byte RemoteGunChildKindGunderfury = 2;
        private const byte RemoteGunChildKindParticles = 3;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private const byte PhaseThrownOut = 4;

        private sealed class Peer
        {
            internal ushort remoteGunId;
            internal byte remoteGunState;
            internal byte remotePhase;
            internal Gun template;
        }

        private sealed class RemoteGunVisual
        {
            internal GameObject go = new GameObject();
            internal GameObject body = new GameObject();
        }

        private sealed class RemoteGunChildPresentation
        {
            internal int slot;
            internal GameObject anchor;
            internal ushort gunId;
            internal byte kind;
            internal ushort templateGunId;
            internal bool templateKnown;
            internal Gun template;
            internal GameObject root;
            internal bool stageActivated;
            internal int ticks;
            internal tk2dSpriteAnimator idleAnimator;
            internal tk2dBaseSprite idleSprite;
            internal ParticleSystem particles;
            internal ParticleSystemRenderer particleRenderer;
            internal Dictionary<int, int> tierSpriteMap;
        }

        // PRODUCT_METHODS

        private bool sessionStarted = true;
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals =
            new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteGunChildPresentation> remoteGunChildPresentations =
            new Dictionary<int, RemoteGunChildPresentation>();
        private Peer peer;
        private int templateLookups;
        private int attachments;
        private int idleTicks;
        private int failureLogs;
        private long remoteGunChildIneligible;
        private long remoteGunChildTicks;

        private Peer WeaponOwnerForSlot(int slot) { return peer; }
        private Gun GunTemplateFor(Peer owner) { templateLookups++; return owner.template; }

        private RemoteGunChildPresentation RemoteGunChildRecord(int slot)
        {
            RemoteGunChildPresentation record;
            if (remoteGunChildPresentations.TryGetValue(slot, out record)) return record;
            record = new RemoteGunChildPresentation { slot = slot };
            remoteGunChildPresentations.Add(slot, record);
            return record;
        }

        private void AttachRemoteGunChild(Peer owner, RemoteGunVisual visual, Gun template,
            RemoteGunChildPresentation record)
        {
            attachments++;
            record.root = new GameObject();
        }

        private void EnsureRemoteGunChildActivated(RemoteGunChildPresentation record, RemoteGunVisual visual)
        {
            record.stageActivated = true;
        }

        private void TickRemoteGunChildIdleVfx(RemoteGunChildPresentation record) { idleTicks++; }
        private void TickRemoteGunChildGunderfury(RemoteGunChildPresentation record, Gun template,
            RemoteGunVisual visual) { }
        private void TickRemoteGunChildParticles(RemoteGunChildPresentation record, Peer owner) { }
        private void LogGunVfxFailure(string stage, Exception error) { failureLogs++; }
        private long remoteGunChildRetired;
        private void LogRemoteGunChild(RemoteGunChildPresentation record, string reason) { }
        private void RetireAllRemoteGunChildPresentations(string reason) { }

        private static int checks;
        private static int failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static EtgMultiplayerPlugin NewPlugin(ushort gunId, Gun template)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.peer = new Peer { remoteGunId = gunId, template = template };
            plugin.remoteGunVisuals.Add(1, new RemoteGunVisual());
            return plugin;
        }

        private static void OrdinaryGunIsClassifiedOnce()
        {
            Gun gun = new Gun();
            EtgMultiplayerPlugin plugin = NewPlugin(10, gun);
            plugin.TickRemoteGunChildPresentation(1);
            plugin.TickRemoteGunChildPresentation(1);
            plugin.TickRemoteGunChildPresentation(1);
            RemoteGunChildPresentation record = plugin.remoteGunChildPresentations[1];
            Check(gun.componentQueries == 3 && plugin.templateLookups == 1,
                "ordinary-gun-negative-classification-is-cached");
            Check(record.templateKnown && record.kind == RemoteGunChildKindNone,
                "ordinary-gun-caches-no-child-kind");
        }

        private static void GunSwitchCanAttachSupportedChild()
        {
            Gun ordinary = new Gun();
            EtgMultiplayerPlugin plugin = NewPlugin(10, ordinary);
            plugin.TickRemoteGunChildPresentation(1);
            Gun supported = new Gun { idleVfx = true };
            plugin.peer.remoteGunId = 11;
            plugin.peer.template = supported;
            plugin.TickRemoteGunChildPresentation(1);
            RemoteGunChildPresentation record = plugin.remoteGunChildPresentations[1];
            Check(plugin.templateLookups == 2 && supported.componentQueries == 1,
                "gun-switch-resolves-new-template-kind");
            Check(plugin.attachments == 1 && record.kind == RemoteGunChildKindIdleVfx && plugin.idleTicks == 1,
                "gun-switch-attaches-supported-child");
        }

        private static void MissingTemplateCanRecover()
        {
            EtgMultiplayerPlugin plugin = NewPlugin(12, null);
            plugin.TickRemoteGunChildPresentation(1);
            Check(plugin.remoteGunChildPresentations.Count == 0, "missing-template-is-not-cached");
            Gun restored = new Gun { idleVfx = true };
            plugin.peer.template = restored;
            plugin.TickRemoteGunChildPresentation(1);
            Check(plugin.templateLookups == 2 && restored.componentQueries == 1 && plugin.attachments == 1,
                "missing-template-is-retried-and-recovers");
        }

        private static void FailedComponentQueryCanRecover()
        {
            Gun gun = new Gun { idleVfx = true, throwNextQuery = true };
            EtgMultiplayerPlugin plugin = NewPlugin(13, gun);
            plugin.TickRemoteGunChildPresentation(1);
            Check(plugin.remoteGunChildPresentations.Count == 0 && gun.componentQueries == 1,
                "component-query-exception-is-not-cached");
            plugin.TickRemoteGunChildPresentation(1);
            Check(gun.componentQueries == 2 && plugin.attachments == 1,
                "component-query-exception-retries-and-recovers");
        }

        private static void RetireInvalidatesCachedKind()
        {
            Gun gun = new Gun();
            EtgMultiplayerPlugin plugin = NewPlugin(14, gun);
            plugin.TickRemoteGunChildPresentation(1);
            plugin.peer.remoteGunId = NoRemoteGun;
            plugin.TickRemoteGunChildPresentation(1);
            Check(plugin.remoteGunChildPresentations.Count == 0 && plugin.remoteGunChildRetired == 1,
                "empty-gun-tick-retires-cached-kind");
            plugin.peer.remoteGunId = 14;
            plugin.TickRemoteGunChildPresentation(1);
            Check(plugin.templateLookups == 2 && gun.componentQueries == 6,
                "retire-invalidates-negative-kind-cache");
        }

        public static void Run()
        {
            OrdinaryGunIsClassifiedOnce();
            GunSwitchCanAttachSupportedChild();
            MissingTemplateCanRecover();
            FailedComponentQueryCanRecover();
            RetireInvalidatesCachedKind();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            if (failures != 0) throw new InvalidOperationException("Gun-child negative-cache assertions failed.");
        }
    }
}
