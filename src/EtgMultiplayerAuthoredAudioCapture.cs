using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Observation only: this ring is not a reliable outbox or a playback baseline.
        private const int AuthoredAudioObservationCapacity = 256;
        private const int AuthoredAudioNameLimit = 256;
        // SourceKind distinguishes the legacy enemy sites (0) from the gun channel added for
        // #220: one local-player gun tenure (1) and its duck (global GameManager) events (2).
        private const byte AuthoredAudioSourceEnemy = 0, AuthoredAudioSourceGun = 1, AuthoredAudioSourceDuck = 2;
        // Frame kinds are transport-local constants; Capture never references the wire codec so
        // the journal/capture fixtures keep compiling without the delivery files.
        private const byte AuthoredAudioObservationEvent = 1, AuthoredAudioObservationSwitch = 5;
        private const string AuthoredAudioSwitchGroup = "WPN_Guns";
        private const string AuthoredAudioDuckLower = "play_state_volume_lower_01";
        private const string AuthoredAudioDuckStop = "stop_state_volume_lower_01";
        private struct AuthoredAudioObservation
        {
            public ulong sequence;
            public byte site;
            public uint playingId, epoch;
            public uint createdMs;
            public float x, y, z;
            public bool positionKnown;
            public bool terminalAtCapture;
            public int floor;
            public Guid wire;
            public string eventName;
            public UnityEngine.Object source;
            public GameObject emitter;
            public AuthoredAudioEnemyOwner owner;
            public AuthoredAudioEmitterOwner emitterOwner;
            // #220: a Site 5/6 record carries the local gun tenure identity instead of an
            // enemy roster entry, and its frame kind (Event or Switch) so switch ordering is
            // reproduced from the same single journal.
            public byte sourceKind, frameKind;
            public AuthoredAudioGunSource gunSource;
        }

        private struct AuthoredAudioEmitterOwner
        {
            public GameObject emitter;
            public AuthoredAudioEmitterLease tracker;
            public object lease;
        }

        private struct AuthoredAudioEnemyOwner
        {
            public UnityEngine.Object source;
            public int site;
            public Transform sourceParent;
            public string childSlot;
            public int id, floor;
            public string guid;
            public AIActor actor;
            public EnemyState state;
            public object lease;
        }

        private struct AuthoredAudioGunSource
        {
            public int slot;
            public ushort gunId;
            public long tenureToken;
            public UnityEngine.Object player, gun;
            public object ownerLease, emitterLease;
            public string guid;
        }

        // One local-player gun holding tenure. A change of gun/owner/floor/session retires the
        // lease keys, which is what makes the transport emit End for the old tenure.
        private sealed class AuthoredAudioGunTenure
        {
            internal int slot;
            internal ushort gunId;
            internal long token;
            internal UnityEngine.Object player, gun;
            internal object ownerLeaseKey = new object();
            internal object emitterLeaseKey = new object();
            internal string guid, lastSwitch;
        }

        private struct AuthoredAudioOrigin
        {
            public uint createdMs;
            public float x, y, z;
            public bool positionKnown;
            public EtgMultiplayerPlugin plugin;
            public object lease;
            public uint epoch;
            public int floor;
            public Guid wire;
        }

        private static readonly MethodInfo AuthoredAudioNativePost = AccessTools.Method(
            typeof(AkSoundEngine), "PostEvent", new Type[] { typeof(string), typeof(GameObject) });
        private AuthoredAudioObservation[] authoredAudioObservations;
        private AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal
            = new AuthoredAudioJournal<AuthoredAudioObservation>();
        private int authoredAudioObservationHead, authoredAudioObservationCount;
        private int authoredAudioPostsInFlight;
        private ulong authoredAudioSequence;
        private long authoredAudioObserved, authoredAudioReplaced, authoredAudioRefused;
        private object authoredAudioCaptureLease = new object();
        private uint authoredAudioCaptureEpoch;
        private int authoredAudioCaptureFloor;
        private Guid authoredAudioCaptureWire;
        private bool authoredAudioCaptureReady;
        // #220 gun/duck capture: hooks are installed separately so the enemy-site fixture keeps
        // its historic entry point, and every game type is resolved through reflection because
        // that fixture does not stub Gun/PlayerController/GameManager.
        private readonly Dictionary<UnityEngine.Object, AuthoredAudioGunTenure> authoredAudioGunTenures
            = new Dictionary<UnityEngine.Object, AuthoredAudioGunTenure>();
        private long authoredAudioGunTenureCounter;
        private AuthoredAudioGunTenure authoredAudioDuckLowerTenure;
        private static bool authoredAudioGunHooksReady, authoredAudioGunEventReady;
        private static bool authoredAudioGunSwitchReady, authoredAudioDuckReady;
        private static Type authoredAudioGunType, authoredAudioPlayerType, authoredAudioGameManagerType;
        private static PropertyInfo authoredAudioGunOwnerProperty, authoredAudioGunIdProperty;
        private static FieldInfo authoredAudioGunIdField;
        private static PropertyInfo authoredAudioManagerPrimaryProperty;
        private static FieldInfo authoredAudioManagerPrimaryField;
        private static MethodInfo authoredAudioGameObjectGetComponentType;
        private static MethodInfo authoredAudioNativeSetSwitch;
        private static FieldInfo authoredAudioLocalSlotField, authoredAudioLocalFloorField;
        private static PropertyInfo authoredAudioPlayerCurrentGunProperty;
        private static FieldInfo authoredAudioPlayerCurrentGunField;
        [ThreadStatic] private static int authoredAudioNativePlaybackDepth;

        private static MethodInfo AuthoredAudioSite(byte site)
        {
            if (site == 1) return AccessTools.Method(typeof(tk2dSpriteAnimator), "ProcessEvents",
                new Type[] { typeof(int), typeof(int), typeof(int) });
            if (site == 2) return AccessTools.Method(typeof(tk2dSpriteAnimator), "WarpClipToLocalTime",
                new Type[] { typeof(tk2dSpriteAnimationClip), typeof(float), typeof(bool) });
            if (site == 3) return AccessTools.Method(typeof(AIActor), "HandleAnimationEvent",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });
            if (site == 4) return AccessTools.Method(typeof(AudioAnimatorListener), "HandleAnimationEvent",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) });
            return null;
        }

        private void InstallAuthoredAudioCaptureHooks(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null || !AuthoredAudioNativePost.IsStatic
                || AuthoredAudioNativePost.ReturnType != typeof(uint))
                throw new MissingMemberException("Authored audio PostEvent signature");
            for (byte site = 1; site <= 4; site++)
            {
                MethodInfo method = AuthoredAudioSite(site);
                if (method == null || method.IsStatic || method.ReturnType != typeof(void))
                    throw new MissingMemberException("Authored audio site " + site);
            }
            for (byte site = 1; site <= 4; site++)
                harmony.Patch(AuthoredAudioSite(site), transpiler:
                    new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioSiteTranspiler"));
            authoredAudioCaptureReady = true;
        }

        // #220 native: the gun/duck capture hooks are installed against the real game assembly, but
        // every shape probe is diagnostic and degrades only the affected capture path instead of
        // aborting Awake. A missing shape must never stop the game from starting.
        private void InstallAuthoredAudioGunCaptureHooks(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null || !AuthoredAudioNativePost.IsStatic
                || AuthoredAudioNativePost.ReturnType != typeof(uint))
            {
                AuthoredAudioGunDiagnostic("gun-capture disabled: PostEvent(string,GameObject)->uint missing");
                AuthoredAudioEmitGunCapabilities(false, false, false);
                return;
            }
            MethodInfo setSwitch = AccessTools.Method(typeof(AkSoundEngine), "SetSwitch",
                new Type[] { typeof(string), typeof(string), typeof(GameObject) });
            Type gunType = AuthoredAudioFindType("Gun");
            Type playerType = AuthoredAudioFindType("PlayerController");
            Type managerType = AuthoredAudioFindType("GameManager");
            PropertyInfo gunOwner = gunType == null ? null : AuthoredAudioFindProperty(gunType, "CurrentOwner");
            PropertyInfo gunIdProperty = gunType == null ? null : AuthoredAudioFindProperty(gunType, "PickupObjectId");
            FieldInfo gunIdField = gunType == null ? null : AuthoredAudioFindField(gunType, "PickupObjectId");
            PropertyInfo managerPrimary = managerType == null ? null : AuthoredAudioFindProperty(managerType, "PrimaryPlayer");
            FieldInfo managerPrimaryField = managerType == null ? null : AuthoredAudioFindField(managerType, "PrimaryPlayer");
            PropertyInfo managerInstance = managerType == null ? null : AuthoredAudioFindProperty(managerType, "Instance");
            FieldInfo managerInstanceField = managerType == null ? null : AuthoredAudioFindField(managerType, "Instance");
            PropertyInfo playerGun = playerType == null ? null : AuthoredAudioFindProperty(playerType, "CurrentGun");
            FieldInfo playerGunField = playerType == null ? null : AuthoredAudioFindField(playerType, "CurrentGun");
            MethodInfo getComponent = typeof(GameObject).GetMethod("GetComponent", new Type[] { typeof(Type) });
            // The duck IL probe stays a diagnostic: the duck channel is identified by the event name
            // contract, so Gun.Attack/CeaseAttack are never patched and the duck stack stays empty.
            MethodInfo duckAttack = gunType == null ? null : AuthoredAudioFindDuckMethod(gunType, "Attack", AuthoredAudioDuckLower);
            MethodInfo duckCease = gunType == null ? null : AuthoredAudioFindDuckMethod(gunType, "CeaseAttack", AuthoredAudioDuckStop);
            AuthoredAudioGunDiagnostic("duck-il Attack=" + (duckAttack == null ? "missing" : "found")
                + " CeaseAttack=" + (duckCease == null ? "missing" : "found")
                + " (probe only; Attack/CeaseAttack are not patched)");
            bool gunIdentity = gunType != null && gunOwner != null
                && (gunIdProperty != null || gunIdField != null);
            bool managerIdentity = managerType != null
                && (managerPrimary != null || managerPrimaryField != null)
                && (managerInstance != null || managerInstanceField != null);
            bool playerGunIdentity = playerGun != null || playerGunField != null;
            bool gunEventReady = gunIdentity && getComponent != null;
            bool switchReady = gunEventReady && setSwitch != null && setSwitch.IsStatic;
            bool duckReady = gunIdentity && managerIdentity && playerGunIdentity;
            authoredAudioGunType = gunType;
            authoredAudioPlayerType = playerType;
            authoredAudioGameManagerType = managerType;
            authoredAudioGunOwnerProperty = gunOwner;
            authoredAudioGunIdProperty = gunIdProperty;
            authoredAudioGunIdField = gunIdField;
            authoredAudioManagerPrimaryProperty = managerPrimary;
            authoredAudioManagerPrimaryField = managerPrimaryField;
            authoredAudioManagerInstanceProperty = managerInstance;
            authoredAudioManagerInstanceField = managerInstanceField;
            authoredAudioPlayerCurrentGunProperty = playerGun;
            authoredAudioPlayerCurrentGunField = playerGunField;
            authoredAudioGameObjectGetComponentType = getComponent;
            authoredAudioNativeSetSwitch = setSwitch;
            authoredAudioLocalSlotField = typeof(EtgMultiplayerPlugin).GetField("mySlot",
                BindingFlags.Instance | BindingFlags.NonPublic);
            authoredAudioLocalFloorField = typeof(EtgMultiplayerPlugin).GetField("myFloor",
                BindingFlags.Instance | BindingFlags.NonPublic);
            authoredAudioGunEventReady = gunEventReady;
            authoredAudioGunSwitchReady = switchReady;
            authoredAudioDuckReady = duckReady;
            if (!gunEventReady)
                AuthoredAudioGunDiagnostic("gun-site-5 capture disabled: "
                    + (gunIdentity ? "GameObject.GetComponent(Type) missing" : "Gun identity shape missing"));
            if (!switchReady)
                AuthoredAudioGunDiagnostic("gun-switch capture disabled: "
                    + (gunEventReady ? "SetSwitch(string,string,GameObject) missing" : "gun event capture disabled"));
            if (!duckReady)
                AuthoredAudioGunDiagnostic("duck capture disabled: "
                    + (gunIdentity ? "" : "gun identity missing; ")
                    + (managerIdentity ? "" : "GameManager identity missing; ")
                    + (playerGunIdentity ? "" : "PlayerController.CurrentGun missing"));
            if (!gunEventReady && !duckReady)
            {
                AuthoredAudioGunDiagnostic("gun capture hooks: nothing to patch");
                AuthoredAudioEmitGunCapabilities(false, false, false);
                return;
            }
            harmony.Patch(AuthoredAudioNativePost,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioGunPostPrefix"));
            if (switchReady)
                harmony.Patch(setSwitch,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "AuthoredAudioGunSwitchPrefix"));
            authoredAudioGunHooksReady = true;
            AuthoredAudioGunDiagnostic("gun capture hooks: postEvent=1 gun=" + (gunEventReady ? 1 : 0)
                + " switch=" + (switchReady ? 1 : 0) + " duck=" + (duckReady ? 1 : 0));
            AuthoredAudioEmitGunCapabilities(gunEventReady, switchReady, duckReady);
        }

        private static PropertyInfo authoredAudioManagerInstanceProperty;
        private static FieldInfo authoredAudioManagerInstanceField;

        private static Type AuthoredAudioFindType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly == null) continue;
                Type type = null;
                try { type = assembly.GetType(name, false); }
                catch (Exception) { type = null; }
                if (type != null) return type;
            }
            return null;
        }

        private static PropertyInfo AuthoredAudioFindProperty(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                PropertyInfo property = current.GetProperty(name, BindingFlags.Static | BindingFlags.Instance
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null && property.CanRead && property.GetIndexParameters().Length == 0) return property;
            }
            return null;
        }

        private static FieldInfo AuthoredAudioFindField(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name, BindingFlags.Static | BindingFlags.Instance
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        private static MethodInfo AuthoredAudioFindDuckMethod(Type type, string name, string literal)
        {
            if (type == null || string.IsNullOrEmpty(name)) return null;
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (method.Name == name && !method.IsAbstract && AuthoredAudioMethodContainsString(method, literal))
                    return method;
            return null;
        }

        // Install-time diagnostics only: resolves the method (if any) that ldstrs the given duck
        // event, so the log can say whether this build's Gun.Attack/CeaseAttack really post it.
        // The result is diagnostic; the duck channel is driven by the event name contract instead.
        private static readonly Dictionary<short, OpCode> AuthoredAudioOpcodes = AuthoredAudioBuildOpcodes();
        private static Dictionary<short, OpCode> AuthoredAudioBuildOpcodes()
        {
            Dictionary<short, OpCode> map = new Dictionary<short, OpCode>();
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                map[opcode.Value] = opcode;
            }
            return map;
        }
        private static bool AuthoredAudioMethodContainsString(MethodInfo method, string literal)
        {
            try
            {
                MethodBody body = method.GetMethodBody();
                if (body == null) return false;
                byte[] il = body.GetILAsByteArray();
                if (il == null) return false;
                int index = 0;
                while (index < il.Length)
                {
                    short value = il[index];
                    if (value == 0xFE && index + 1 < il.Length)
                    {
                        value = (short)(0xFE00 | il[index + 1]);
                        index += 2;
                    }
                    else index++;
                    OpCode opcode;
                    if (!AuthoredAudioOpcodes.TryGetValue(value, out opcode)) return false;
                    int operand = AuthoredAudioOperandSize(opcode, il, index);
                    if (opcode == OpCodes.Ldstr && operand == 4)
                    {
                        int token = BitConverter.ToInt32(il, index);
                        string text = null;
                        try { text = method.Module.ResolveString(token); }
                        catch (Exception) { text = null; }
                        if (text == literal) return true;
                    }
                    if (operand < 0) return false;
                    index += operand;
                }
                return false;
            }
            catch (Exception) { return false; }
        }
        private static int AuthoredAudioOperandSize(OpCode opcode, byte[] il, int index)
        {
            switch (opcode.OperandType)
            {
                case OperandType.InlineNone: return 0;
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineVar: return 1;
                // ldc.r4: a 4-byte float operand. The native220 probe bailed here because this case
                // was missing, so Gun.Attack/CeaseAttack looked "missing" though the real IL posts
                // the duck events (IL offsets 858/147). Diagnostic accuracy only; not a gate.
                case OperandType.ShortInlineR: return 4;
                case OperandType.InlineVar: return 2;
                case OperandType.InlineBrTarget:
                case OperandType.InlineField:
                case OperandType.InlineI:
                case OperandType.InlineMethod:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType: return 4;
                case OperandType.InlineI8:
                case OperandType.InlineR: return 8;
                case OperandType.InlineSwitch:
                    if (index + 4 > il.Length) return -1;
                    return 4 + 4 * BitConverter.ToInt32(il, index);
                default: return -1;
            }
        }

        // --- native observation prefixes -------------------------------------------------------
        private static void AuthoredAudioGunPostPrefix(object[] __args)
        {
            if (authoredAudioNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !authoredAudioGunHooksReady || plugin.authoredAudioPostsInFlight != 0) return;
            if (__args == null || __args.Length < 2) return;
            string eventName = __args[0] as string;
            GameObject emitter = __args[1] as GameObject;
            if (string.IsNullOrEmpty(eventName) || emitter == null || eventName.Length > AuthoredAudioNameLimit) return;
            plugin.AuthoredAudioObserveGunPost(eventName, emitter);
        }

        private static void AuthoredAudioGunSwitchPrefix(object[] __args)
        {
            if (authoredAudioNativePlaybackDepth != 0) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !authoredAudioGunHooksReady || plugin.authoredAudioPostsInFlight != 0) return;
            if (__args == null || __args.Length < 3) return;
            string group = __args[0] as string;
            string state = __args[1] as string;
            GameObject emitter = __args[2] as GameObject;
            if (group != AuthoredAudioSwitchGroup || string.IsNullOrEmpty(state) || state.Length > AuthoredAudioNameLimit
                || emitter == null) return;
            plugin.AuthoredAudioObserveGunSwitch(state, emitter);
        }

        // --- gun observations ------------------------------------------------------------------
        private void AuthoredAudioObserveGunPost(string eventName, GameObject emitter)
        {
            AuthoredAudioOrigin origin;
            if (eventName.StartsWith("Play_WPN_", StringComparison.Ordinal)
                || eventName.StartsWith("Stop_WPN_", StringComparison.Ordinal))
            {
                if (!authoredAudioGunEventReady) return;
                AuthoredAudioGunTenure tenure = AuthoredAudioTenureForEmitter(emitter, out origin);
                if (tenure == null) return;
                AuthoredAudioPublishGunEvent(tenure, origin, eventName, emitter, 5, AuthoredAudioObservationEvent, false);
                return;
            }
            if (eventName != AuthoredAudioDuckLower && eventName != AuthoredAudioDuckStop) return;
            if (!authoredAudioDuckReady) return;
            GameObject manager = AuthoredAudioGameManagerObject();
            if (manager == null || !object.ReferenceEquals(emitter, manager)) return;
            AuthoredAudioGunTenure duckTenure = AuthoredAudioDuckTenure(eventName, out origin);
            if (duckTenure == null) return;
            AuthoredAudioPublishGunEvent(duckTenure, origin, eventName, manager, 6, AuthoredAudioObservationEvent, false);
        }

        private void AuthoredAudioObserveGunSwitch(string state, GameObject emitter)
        {
            AuthoredAudioOrigin origin;
            AuthoredAudioGunTenure tenure = AuthoredAudioTenureForEmitter(emitter, out origin);
            if (tenure == null || tenure.lastSwitch == state) return;
            tenure.lastSwitch = state;
            AuthoredAudioPublishGunEvent(tenure, origin, state, emitter, 5, AuthoredAudioObservationSwitch, true);
        }

        private void AuthoredAudioPublishGunEvent(AuthoredAudioGunTenure tenure, AuthoredAudioOrigin origin,
            string eventName, GameObject emitter, int site, byte frameKind, bool usesStateAsName)
        {
            if (origin.plugin == null) return;
            GameObject gunObject = AuthoredAudioGunObject(tenure.gun);
            if (gunObject == null) return;
            float x = 0f, y = 0f, z = 0f;
            bool positionKnown = false;
            try
            {
                Vector3 position = gunObject.transform.position;
                x = position.x; y = position.y; z = position.z;
                positionKnown = true;
            }
            catch (Exception) { positionKnown = false; }
            if (!positionKnown) return;
            ulong sequence = authoredAudioSequence == ulong.MaxValue ? 0UL : ++authoredAudioSequence;
            AuthoredAudioGunSource source = AuthoredAudioGunSourceOf(tenure);
            bool admitted = source.gun != null && source.emitterLease != null && sequence != 0;
            if (admitted) authoredAudioJournal.Reserve(sequence);
            AuthoredAudioObservation observation = new AuthoredAudioObservation {
                sequence = sequence, site = (byte)site, playingId = 0u, epoch = origin.epoch,
                floor = origin.floor, wire = origin.wire, eventName = eventName, source = null,
                emitter = emitter, owner = default(AuthoredAudioEnemyOwner),
                emitterOwner = new AuthoredAudioEmitterOwner {
                    emitter = emitter, tracker = null, lease = tenure.emitterLeaseKey },
                createdMs = unchecked((uint)Environment.TickCount), x = x, y = y, z = z,
                positionKnown = positionKnown, sourceKind = site == 6 ? AuthoredAudioSourceDuck : AuthoredAudioSourceGun,
                frameKind = frameKind, gunSource = source };
            if (!AuthoredAudioGunObservationValid(observation, emitter, eventName, sequence, usesStateAsName))
            {
                // A reserved-but-never-completed slot would pin the journal head forever.
                if (admitted) authoredAudioJournal.Cancel(sequence);
                authoredAudioRefused++;
                return;
            }
            if (admitted) authoredAudioJournal.Complete(sequence, observation);
            PublishAuthoredAudioObservation(observation);
        }

        private static AuthoredAudioGunSource AuthoredAudioGunSourceOf(AuthoredAudioGunTenure tenure)
        {
            return new AuthoredAudioGunSource {
                slot = tenure.slot, gunId = tenure.gunId, tenureToken = tenure.token,
                player = tenure.player, gun = tenure.gun,
                ownerLease = tenure.ownerLeaseKey, emitterLease = tenure.emitterLeaseKey,
                guid = tenure.guid };
        }

        // #220 native: the duck channel is identified by the event name and the GameManager emitter
        // instead of patching Gun.Attack/CeaseAttack. The lower event binds the local primary
        // player's current gun; the stop event prefers that recorded tenure while it is current.
        private static object AuthoredAudioLocalPlayerGun()
        {
            object player = AuthoredAudioPrimaryPlayer();
            if (player == null) return null;
            try
            {
                if (authoredAudioPlayerCurrentGunProperty != null)
                    return authoredAudioPlayerCurrentGunProperty.GetValue(player, null);
                return authoredAudioPlayerCurrentGunField == null
                    ? null : authoredAudioPlayerCurrentGunField.GetValue(player);
            }
            catch (Exception) { return null; }
        }

        private AuthoredAudioGunTenure AuthoredAudioDuckTenure(string eventName, out AuthoredAudioOrigin origin)
        {
            origin = default(AuthoredAudioOrigin);
            if (eventName == AuthoredAudioDuckLower)
            {
                object gun = AuthoredAudioLocalPlayerGun();
                AuthoredAudioGunTenure lower = gun == null ? null : AuthoredAudioTenureForGun(gun, out origin);
                authoredAudioDuckLowerTenure = lower;
                return lower;
            }
            AuthoredAudioGunTenure recorded = authoredAudioDuckLowerTenure;
            authoredAudioDuckLowerTenure = null;
            if (recorded != null && AuthoredAudioGunSourceCurrent(AuthoredAudioGunSourceOf(recorded)))
            {
                origin = CaptureAuthoredAudioOrigin();
                if (origin.plugin == null) return null;
                // A scope refresh retires the saved tenure; only a still-current one owns this stop.
                if (AuthoredAudioGunSourceCurrent(AuthoredAudioGunSourceOf(recorded))) return recorded;
            }
            object fallback = AuthoredAudioLocalPlayerGun();
            return fallback == null ? null : AuthoredAudioTenureForGun(fallback, out origin);
        }

        // Install/probe diagnostics must be present in the native log. LogBoth is resolved through
        // reflection so the capture fixture can compile this partial without the plugin's logging
        // members; a missing logger degrades to silence, never to an exception.
        private static void AuthoredAudioGunDiagnostic(string message)
        {
            AuthoredAudioGunLog("AUDIO-HOOK " + message);
        }

        // Machine-readable capability line for native evidence: one line per install, host/client
        // role plus the three capture ability bits. The raw diagnostic lines above stay as they are.
        private static void AuthoredAudioEmitGunCapabilities(bool gun, bool switchReady, bool duck)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AuthoredAudioGunLog("AUDIO-CAPS role=" + (plugin != null && plugin.IsClient ? "client" : "host")
                + " gun=" + (gun ? 1 : 0) + " switch=" + (switchReady ? 1 : 0)
                + " duck=" + (duck ? 1 : 0));
        }

        private static void AuthoredAudioGunLog(string message)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null) return;
                MethodInfo log = typeof(EtgMultiplayerPlugin).GetMethod("LogBoth",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (log != null) log.Invoke(plugin, new object[] { message });
            }
            catch (Exception) { }
        }

        private bool AuthoredAudioGunObservationValid(AuthoredAudioObservation observation, GameObject emitter,
            string eventName, ulong sequence, bool usesStateAsName)
        {
            return object.ReferenceEquals(Instance, this) && sessionStarted && sequence != 0
                && emitter != null && !string.IsNullOrEmpty(eventName) && eventName.Length <= AuthoredAudioNameLimit
                && (observation.site == 5 || observation.site == 6)
                && (observation.epoch == sessionEpoch) && (observation.floor == AuthoredAudioOriginFloor())
                && (observation.wire == wireSessionId)
                && AuthoredAudioGunSourceCurrent(observation.gunSource)
                && (usesStateAsName || observation.site != 6
                    || observation.eventName == AuthoredAudioDuckLower || observation.eventName == AuthoredAudioDuckStop);
        }

        private void PublishAuthoredAudioObservation(AuthoredAudioObservation observation)
        {
            if (authoredAudioObservations == null)
                authoredAudioObservations = new AuthoredAudioObservation[AuthoredAudioObservationCapacity];
            authoredAudioObserved++;
            ulong sequence = observation.sequence;
            if (authoredAudioObservationCount == AuthoredAudioObservationCapacity)
            {
                authoredAudioReplaced++;
                // A late outer completion must not displace newer invocations.
                if (sequence < authoredAudioObservations[authoredAudioObservationHead].sequence) return;
                authoredAudioObservationHead = (authoredAudioObservationHead + 1) % AuthoredAudioObservationCapacity;
                authoredAudioObservationCount--;
            }
            int position = authoredAudioObservationCount;
            while (position > 0)
            {
                int previous = (authoredAudioObservationHead + position - 1) % AuthoredAudioObservationCapacity;
                if (authoredAudioObservations[previous].sequence < sequence) break;
                authoredAudioObservations[(authoredAudioObservationHead + position) % AuthoredAudioObservationCapacity]
                    = authoredAudioObservations[previous];
                position--;
            }
            int index = (authoredAudioObservationHead + position) % AuthoredAudioObservationCapacity;
            authoredAudioObservations[index] = observation;
            authoredAudioObservationCount++;
        }

        // --- gun tenure identity (reflection only; the capture fixture stubs no game types) ------
        private static GameObject AuthoredAudioGameObjectOf(UnityEngine.Object value)
        {
            Component component = value as Component;
            return component == null ? null : component.gameObject;
        }

        private static GameObject AuthoredAudioGunObject(UnityEngine.Object gun)
        {
            return AuthoredAudioGameObjectOf(gun);
        }

        private AuthoredAudioGunTenure AuthoredAudioTenureForEmitter(GameObject emitter, out AuthoredAudioOrigin origin)
        {
            origin = default(AuthoredAudioOrigin);
            if (emitter == null || authoredAudioGameObjectGetComponentType == null || authoredAudioGunType == null)
                return null;
            object gun = null;
            try { gun = authoredAudioGameObjectGetComponentType.Invoke(emitter, new object[] { authoredAudioGunType }); }
            catch (Exception) { gun = null; }
            return gun == null ? null : AuthoredAudioTenureForGun(gun, out origin);
        }

        private AuthoredAudioGunTenure AuthoredAudioTenureForGun(object gun, out AuthoredAudioOrigin origin)
        {
            origin = default(AuthoredAudioOrigin);
            if (gun == null || authoredAudioGunOwnerProperty == null) return null;
            object owner = null;
            try { owner = authoredAudioGunOwnerProperty.GetValue(gun, null); }
            catch (Exception) { return null; }
            if (owner == null || !object.ReferenceEquals(owner, AuthoredAudioPrimaryPlayer())) return null;
            int slot = IsClient ? AuthoredAudioPluginLocalSlot() : 0;
            if (IsClient && (slot <= 0 || slot > 3)) return null;
            int gunId = AuthoredAudioGunId(gun);
            if (gunId < 0 || gunId > ushort.MaxValue) return null;
            UnityEngine.Object gunObject = gun as UnityEngine.Object;
            if (gunObject == null) return null;
            // Refresh only an eligible source, before looking up a tenure or its switch state.
            origin = CaptureAuthoredAudioOrigin();
            if (origin.plugin == null) return null;
            AuthoredAudioGunTenure current;
            if (authoredAudioGunTenures.TryGetValue(gunObject, out current)
                && current.slot == slot && object.ReferenceEquals(current.gun, gun)
                && object.ReferenceEquals(current.player, owner)
                && current.gunId == (ushort)gunId) return current;
            long token = ++authoredAudioGunTenureCounter;
            current = new AuthoredAudioGunTenure {
                slot = slot, gunId = (ushort)gunId, token = token,
                player = owner as UnityEngine.Object, gun = gun as UnityEngine.Object,
                guid = "s" + slot.ToString() + ":g" + gunId.ToString() + ":t" + token.ToString() };
            authoredAudioGunTenures[gunObject] = current;
            return current;
        }

        private static int AuthoredAudioGunId(object gun)
        {
            try
            {
                object value = authoredAudioGunIdProperty != null
                    ? authoredAudioGunIdProperty.GetValue(gun, null)
                    : authoredAudioGunIdField.GetValue(gun);
                return value is int ? (int)value : -1;
            }
            catch (Exception) { return -1; }
        }

        private static object AuthoredAudioPrimaryPlayer()
        {
            object manager = AuthoredAudioGameManagerInstance();
            if (manager == null) return null;
            try
            {
                if (authoredAudioManagerPrimaryProperty != null)
                    return authoredAudioManagerPrimaryProperty.GetValue(manager, null);
                return authoredAudioManagerPrimaryField == null
                    ? null : authoredAudioManagerPrimaryField.GetValue(manager);
            }
            catch (Exception) { return null; }
        }

        private static object AuthoredAudioGameManagerInstance()
        {
            if (authoredAudioGameManagerType == null) return null;
            try
            {
                return authoredAudioManagerInstanceProperty != null
                    ? authoredAudioManagerInstanceProperty.GetValue(null, null)
                    : authoredAudioManagerInstanceField.GetValue(null);
            }
            catch (Exception) { return null; }
        }

        private static GameObject AuthoredAudioGameManagerObject()
        {
            return AuthoredAudioGameObjectOf((UnityEngine.Object)AuthoredAudioGameManagerInstance());
        }

        private static int AuthoredAudioPluginLocalSlot()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || authoredAudioLocalSlotField == null) return 0;
            try { return Convert.ToInt32(authoredAudioLocalSlotField.GetValue(plugin)); }
            catch (Exception) { return 0; }
        }

        private static int AuthoredAudioPluginLocalFloor()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || authoredAudioLocalFloorField == null) return 0;
            try { return Convert.ToInt32(authoredAudioLocalFloorField.GetValue(plugin)); }
            catch (Exception) { return 0; }
        }

        private int AuthoredAudioOriginFloor()
        {
            return IsClient ? AuthoredAudioPluginLocalFloor() : hostFloorCounter;
        }

        private bool AuthoredAudioGunSourceCurrent(AuthoredAudioGunSource source)
        {
            if (source.gun == null || source.player == null) return false;
            AuthoredAudioGunTenure tenure;
            if (!authoredAudioGunTenures.TryGetValue(source.gun, out tenure)) return false;
            return tenure.slot == source.slot && tenure.token == source.tenureToken && tenure.gunId == source.gunId
                && object.ReferenceEquals(tenure.gun, source.gun)
                && object.ReferenceEquals(tenure.player, source.player);
        }

        // A gun tenure retires when the local player no longer owns that gun (switch, confiscation,
        // death, floor/session change). The transport sees the retired tenure on its next tick and
        // emits End, so retirement does not wait for the next capture event.
        private void AuthoredAudioValidateGunTenures()
        {
            if (authoredAudioGunTenures.Count == 0 || authoredAudioGunOwnerProperty == null) return;
            object primary = AuthoredAudioPrimaryPlayer();
            List<UnityEngine.Object> expired = null;
            foreach (KeyValuePair<UnityEngine.Object, AuthoredAudioGunTenure> pair in authoredAudioGunTenures)
            {
                object owner = null;
                try { owner = authoredAudioGunOwnerProperty.GetValue(pair.Value.gun, null); }
                catch (Exception) { owner = null; }
                if (primary != null && owner != null && object.ReferenceEquals(owner, primary)
                    && object.ReferenceEquals(owner, pair.Value.player)) continue;
                if (expired == null) expired = new List<UnityEngine.Object>();
                expired.Add(pair.Key);
            }
            if (expired == null) return;
            foreach (UnityEngine.Object gun in expired) authoredAudioGunTenures.Remove(gun);
            if (authoredAudioDuckLowerTenure != null
                && !authoredAudioGunTenures.ContainsValue(authoredAudioDuckLowerTenure))
                authoredAudioDuckLowerTenure = null;
        }

        private bool AuthoredAudioObservationAdmitted(AuthoredAudioObservation observation)
        {
            if (observation.sourceKind == AuthoredAudioSourceEnemy)
                return observation.owner.state != null && observation.emitterOwner.lease != null;
            return observation.gunSource.gun != null && observation.gunSource.emitterLease != null;
        }

        private bool AuthoredAudioObservationCurrent(AuthoredAudioObservation observation)
        {
            if (observation.sourceKind == AuthoredAudioSourceEnemy)
                return (observation.terminalAtCapture
                    ? observation.owner.floor == hostFloorCounter
                        && object.ReferenceEquals(observation.owner.state.authoredAudioLease, observation.owner.lease)
                    : AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site))
                    && AuthoredAudioEmitterOwnerCurrent(observation.emitterOwner, observation.emitter);
            if (observation.sourceKind != AuthoredAudioSourceGun && observation.sourceKind != AuthoredAudioSourceDuck)
                return false;
            return AuthoredAudioGunSourceCurrent(observation.gunSource)
                && (observation.site == 5 || observation.site == 6);
        }

        // #220 native playback helpers (also used by the playback lane): the real AkSoundEngine
        // SetSwitch is resolved at install time, and posting playback sounds must not be captured
        // back into the journal (that would echo remote events as local ones).
        private static bool AuthoredAudioNativeSetSwitch(string group, string state, GameObject emitter)
        {
            if (authoredAudioNativeSetSwitch == null || emitter == null) return false;
            int depth = authoredAudioNativePlaybackDepth;
            authoredAudioNativePlaybackDepth = depth + 1;
            try
            {
                object result = authoredAudioNativeSetSwitch.Invoke(null, new object[] { group, state, emitter });
                return result != null && result.ToString() == "AK_Success";
            }
            catch (Exception) { return false; }
            finally { authoredAudioNativePlaybackDepth = depth; }
        }

        private static void AuthoredAudioBeginNativePlayback()
        {
            authoredAudioNativePlaybackDepth++;
        }

        private static void AuthoredAudioEndNativePlayback()
        {
            if (authoredAudioNativePlaybackDepth > 0) authoredAudioNativePlaybackDepth--;
        }

        public static IEnumerable<CodeInstruction> AuthoredAudioSiteTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            byte site = 0;
            for (byte candidate = 1; candidate <= 4; candidate++)
                if (Equals(__originalMethod, AuthoredAudioSite(candidate))) site = candidate;
            if (site == 0) throw new InvalidOperationException("Unrecognized authored audio callsite");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                body.Add(new CodeInstruction(instruction));
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, AuthoredAudioNativePost))
                    calls++;
            }
            if (calls != 1) throw new InvalidOperationException("Authored audio requires exactly one native PostEvent call");
            for (int i = 0; i < body.Count; i++)
            {
                CodeInstruction call = body[i];
                if (call.opcode != OpCodes.Call || !Equals(call.operand, AuthoredAudioNativePost)) continue;
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(call.labels);
                call.labels.Clear();
                for (int b = call.blocks.Count - 1; b >= 0; b--)
                    if (call.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                    {
                        owner.blocks.Insert(0, call.blocks[b]);
                        call.blocks.RemoveAt(b);
                    }
                call.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostAuthoredAudio");
                body.Insert(i, owner);
                body.Insert(i + 1, new CodeInstruction(OpCodes.Ldc_I4, (int)site));
                break;
            }
            return body;
        }

        private AuthoredAudioOrigin CaptureAuthoredAudioOrigin()
        {
            if (!authoredAudioCaptureReady || !sessionStarted
                || !object.ReferenceEquals(Instance, this) || sessionEpoch == 0 || wireSessionId == Guid.Empty)
                return default(AuthoredAudioOrigin);
            if (!IsClient && !hosting) return default(AuthoredAudioOrigin);
            int floor = AuthoredAudioOriginFloor();
            if (floor <= 0) return default(AuthoredAudioOrigin);
            if (IsClient && AuthoredAudioPluginLocalSlot() <= 0) return default(AuthoredAudioOrigin);
            if (authoredAudioCaptureEpoch != sessionEpoch || authoredAudioCaptureFloor != floor
                || authoredAudioCaptureWire != wireSessionId)
            {
                ClearAuthoredAudioCapture();
                authoredAudioCaptureEpoch = sessionEpoch;
                authoredAudioCaptureFloor = floor;
                authoredAudioCaptureWire = wireSessionId;
            }
            return new AuthoredAudioOrigin { plugin = this, lease = authoredAudioCaptureLease,
                epoch = sessionEpoch, floor = floor, wire = wireSessionId };
        }

        public static uint PostAuthoredAudio(string eventName, GameObject emitter, UnityEngine.Object source, int site)
        {
            // 用户 2026-10-19 观察：怪物砸可破坏物、近距离多弹幕命中角色时会"突然卡一下"。
            // 这两个事件都是**同帧大量 PostEvent**。这里的计时就是判定"音效捕获钩子本身占多少"。
            long audioHookStart = System.Diagnostics.Stopwatch.GetTimestamp();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && IsQuarantinedAuthoredAudioSource(source))
                return 0;
            // 客机不产生 authored audio，CaptureAuthoredAudioOrigin() 在客机上恒为 default。
            // 原实现仍继续跑 CaptureAuthoredAudioEnemyOwner（遍历全部 enemyStates）、
            // CaptureAuthoredAudioEmitterOwner（必要时 AddComponent）和 journal Reserve——
            // 每个 PostEvent 都付一次；受击/密集弹幕时同帧几十次 PostEvent，正好对应用户
            // "客机受击明显掉帧"。客机只需要原生播放（隔离源仍返回 0）。
            if (plugin != null && plugin.IsClient
                && Environment.GetEnvironmentVariable("ETGM_AUDIO_FAST") != "0")
            {
                uint clientPlayingId = AkSoundEngine.PostEvent(eventName, emitter);
                plugin.aaHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart;
                plugin.aaHookCalls++;
                return clientPlayingId;
            }
            AuthoredAudioOrigin origin = plugin == null ? default(AuthoredAudioOrigin) : plugin.CaptureAuthoredAudioOrigin();
            AuthoredAudioEnemyOwner owner = origin.plugin == null ? default(AuthoredAudioEnemyOwner)
                : plugin.CaptureAuthoredAudioEnemyOwner(source, site);
            AuthoredAudioEmitterOwner emitterOwner = owner.state == null ? default(AuthoredAudioEmitterOwner)
                : CaptureAuthoredAudioEmitterOwner(emitter);
            origin.createdMs = unchecked((uint)Environment.TickCount);
            if (emitterOwner.lease != null)
                try
                {
                    Vector3 position = emitter.transform.position;
                    origin.x = position.x; origin.y = position.y; origin.z = position.z;
                    origin.positionKnown = true;
                }
                catch (Exception) { origin.positionKnown = false; }
            // Native callbacks can post another event before this call returns.
            ulong sequence = origin.plugin == null || plugin.authoredAudioSequence == ulong.MaxValue
                ? 0UL : ++plugin.authoredAudioSequence;
            AuthoredAudioJournal<AuthoredAudioObservation> journal = origin.plugin == null
                ? null : plugin.authoredAudioJournal;
            if (journal != null && owner.state != null && emitterOwner.lease != null)
                journal.Reserve(sequence);
            if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight++;
            try
            {
                // #372：站点 1..4 的 transpiler 把原生 `PostEvent` **替换**成这里，而这里最后仍要
                // 调真的 `PostEvent`。全局 enemies-script 捕获（`EnemyScriptAudioPrefix`）看的正是
                // 那个真调用，所以这里必须标成"已经在站点路径里处理过"，否则同一次事件会被记两条。
                // 复用的是既有的 `authoredAudioNativePlaybackDepth`（客机重放也用它挡住回环）。
                uint playingId;
                AuthoredAudioBeginNativePlayback();
                try { playingId = AkSoundEngine.PostEvent(eventName, emitter); }
                finally { AuthoredAudioEndNativePlayback(); }
                if (origin.plugin != null) origin.plugin.ObserveAuthoredAudio(origin, eventName, emitter, source, site, playingId, owner, emitterOwner, sequence);
                return playingId;
            }
            finally
            {
                if (origin.plugin != null) origin.plugin.authoredAudioPostsInFlight--;
                if (journal != null) journal.Cancel(sequence);
                if (plugin != null)
                {
                    plugin.aaHookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - audioHookStart;
                    plugin.aaHookCalls++;
                }
            }
        }

        private static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object source)
        {
            Component component = source as Component;
            if (component == null) return false;
            // The source owns the event. A custom/shared audio emitter is not its authority.
            for (Transform owner = component.transform; owner != null; owner = owner.parent)
                if (owner.GetComponent<NativeEnemyQuarantine>() != null) return true;
            return false;
        }

        private static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject emitter)
        {
            // Instrumentation failure must not prevent the original native PostEvent.
            try
            {
                if (emitter == null || !emitter.activeInHierarchy) return default(AuthoredAudioEmitterOwner);
                AuthoredAudioEmitterLease tracker = emitter.GetComponent<AuthoredAudioEmitterLease>();
                if (tracker == null) tracker = emitter.AddComponent<AuthoredAudioEmitterLease>();
                object lease = tracker == null ? null : tracker.CurrentLease;
                if (lease == null) return default(AuthoredAudioEmitterOwner);
                return new AuthoredAudioEmitterOwner { emitter = emitter, tracker = tracker, lease = lease };
            }
            catch (Exception) { return default(AuthoredAudioEmitterOwner); }
        }

        private static bool AuthoredAudioEmitterOwnerCurrent(AuthoredAudioEmitterOwner owner, GameObject emitter)
        {
            return emitter != null && owner.tracker != null && owner.lease != null
                && object.ReferenceEquals(owner.emitter, emitter)
                && object.ReferenceEquals(owner.tracker.gameObject, emitter)
                && object.ReferenceEquals(owner.tracker.CurrentLease, owner.lease);
        }

        private static AIActor AuthoredAudioSourceActor(UnityEngine.Object source, int site,
            out Transform sourceParent, out string childSlot)
        {
            sourceParent = null;
            childSlot = null;
            if (source == null) return null;
            if (site == 3) return source as AIActor;
            if (site == 4)
            {
                AudioAnimatorListener listener = source as AudioAnimatorListener;
                if (listener != null) return listener.aiActor;
                AIBulletBank bank = source as AIBulletBank;
                if (bank != null) return bank.aiActor;
                GenericIntroDoer intro = source as GenericIntroDoer;
                return intro != null ? intro.aiActor : null;
            }
            tk2dSpriteAnimator animator = source as tk2dSpriteAnimator;
            if (site < 1 || site > 2 || animator == null) return null;
            AIActor assigned = animator.aiActor;
            if (assigned != null && assigned.gameObject == animator.gameObject) return assigned;
            sourceParent = animator.transform.parent;
            AIActor actor = animator.GetComponentInParent<AIActor>();
            if (assigned != null && actor != null && assigned != actor) return null;
            if (actor == null || (actor.healthHaver != null && actor.healthHaver.HasHealthBar)
                || animator.GetComponentInParent<Gun>() != null) return assigned;
            EnemyChildSlotTable table = Instance.EnemyChildTableFor(actor.EnemyGuid);
            if (table != null && table.paths.Length != 0)
            {
                string path = EnemyChildPath(actor.transform, animator.transform);
                if (Array.IndexOf(table.paths, path) >= 0 && animator.GetComponent<tk2dSpriteAnimator>() == animator)
                {
                    childSlot = path;
                    return actor;
                }
            }
            return assigned;
        }

        private AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object source, int site)
        {
            Transform sourceParent;
            string childSlot;
            AIActor actor = AuthoredAudioSourceActor(source, site, out sourceParent, out childSlot);
            if (actor == null || actor.CompanionOwner != null) return default(AuthoredAudioEnemyOwner);
            AuthoredAudioEnemyOwner owner = default(AuthoredAudioEnemyOwner);
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (!object.ReferenceEquals(state.actor, actor) || state.floor != hostFloorCounter) continue;
                // A duplicate roster association is ambiguous, not permission to choose one.
                if (owner.state != null || pair.Key < 0 || pair.Key > ushort.MaxValue
                    || string.IsNullOrEmpty(state.guid)) return default(AuthoredAudioEnemyOwner);
                owner = new AuthoredAudioEnemyOwner { id = pair.Key, floor = state.floor,
                    guid = state.guid, actor = actor, state = state, lease = state.authoredAudioLease,
                    source = source, site = site, sourceParent = sourceParent, childSlot = childSlot };
            }
            return owner;
        }

        private bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner owner, UnityEngine.Object source, int site)
        {
            Transform sourceParent;
            string childSlot;
            if (owner.state == null || owner.actor == null || owner.actor.CompanionOwner != null
                || !object.ReferenceEquals(AuthoredAudioSourceActor(source, site, out sourceParent, out childSlot), owner.actor)
                || !object.ReferenceEquals(owner.sourceParent, sourceParent) || childSlot != owner.childSlot) return false;
            AuthoredAudioEnemyOwner current = CaptureAuthoredAudioEnemyOwner(source, site);
            if (current.state != null)
                return current.id == owner.id && current.floor == owner.floor && current.guid == owner.guid
                    && object.ReferenceEquals(current.state, owner.state)
                    && object.ReferenceEquals(current.lease, owner.lease);
            // 死亡当帧：`TickEnemySync` 先于 `TickAuthoredAudioTransport` 跑，并在同一帧把死者移出
            // `enemyStates`。与死亡同帧发出的两条音效（`decompiled/HealthHaver.cs:817-818` 的
            // `Play_ENM_death` / `Play_CHR_general_death_01`）于是在这里查不到 owner，被判陈旧丢掉。
            // 窗口 `native91phase1`/`audiofix1`/`phase2` 客机各少这 2 条，`vfx3` 因为音效比移除早一帧才齐。
            //
            // 接受条件是「这具身体确实死了」而不是「它不在表里」：`IsDead` 把死亡移除与换层/主动
            // 退役区分开，后者仍按原判据丢弃。
            return owner.floor == hostFloorCounter && owner.actor.healthHaver != null
                && owner.actor.healthHaver.IsDead
                && object.ReferenceEquals(owner.state.actor, owner.actor);
        }

        private void RenewAuthoredAudioEnemyLease(AIActor actor)
        {
            if (actor == null) return;
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (object.ReferenceEquals(pair.Value.actor, actor))
                    pair.Value.authoredAudioLease = new object();
        }

        private void ObserveAuthoredAudio(AuthoredAudioOrigin origin, string eventName, GameObject emitter,
            UnityEngine.Object source, int site, uint playingId, AuthoredAudioEnemyOwner owner,
            AuthoredAudioEmitterOwner emitterOwner, ulong sequence, byte frameKind = AuthoredAudioObservationEvent)
        {
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || IsClient || !hosting
                || !object.ReferenceEquals(origin.lease, authoredAudioCaptureLease)
                || sessionEpoch != origin.epoch || hostFloorCounter != origin.floor || wireSessionId != origin.wire
                || emitter == null || source == null || string.IsNullOrEmpty(eventName)
                || eventName.Length > AuthoredAudioNameLimit || site < 1 || site > 4
                || (site < 3 ? !(source is tk2dSpriteAnimator)
                    : site == 3 ? !(source is AIActor)
                    : !(source is AudioAnimatorListener || source is AIBulletBank || source is GenericIntroDoer))
                || (owner.state != null && !AuthoredAudioEnemyOwnerCurrent(owner, source, site))
                || (emitterOwner.lease != null && !AuthoredAudioEmitterOwnerCurrent(emitterOwner, emitter))
                || sequence == 0)
            {
                authoredAudioRefused++;
                return;
            }
            AuthoredAudioObservation observation = new AuthoredAudioObservation { sequence = sequence,
                site = (byte)site, playingId = playingId, epoch = origin.epoch, floor = origin.floor,
                wire = origin.wire, eventName = eventName, source = source, emitter = emitter, owner = owner,
                emitterOwner = emitterOwner, frameKind = frameKind, createdMs = origin.createdMs,
                x = origin.x, y = origin.y, z = origin.z, positionKnown = origin.positionKnown,
                terminalAtCapture = site == 3 && eventName == "Play_OBJ_crystal_shatter_01"
                    && owner.actor != null && owner.actor.healthHaver.IsDead };
            if (AuthoredAudioObservationAdmitted(observation))
                authoredAudioJournal.Complete(sequence, observation);
            PublishAuthoredAudioObservation(observation);
        }

        private AuthoredAudioObservation[] CopyAuthoredAudioObservations()
        {
            if (CaptureAuthoredAudioOrigin().plugin == null)
            {
                ClearAuthoredAudioCapture();
                return new AuthoredAudioObservation[0];
            }
            if (authoredAudioPostsInFlight != 0) return new AuthoredAudioObservation[0];
            AuthoredAudioObservation[] copy = new AuthoredAudioObservation[authoredAudioObservationCount];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = authoredAudioObservations[(authoredAudioObservationHead + i) % AuthoredAudioObservationCapacity];
            return copy;
        }

        // Roster and emitter leases are admission prerequisites, not a reliable
        // stream, a live-playing baseline, or a remote emitter mapping.
        private AuthoredAudioObservation[] CopyAuthoredAudioEnemyObservations()
        {
            AuthoredAudioObservation[] copy = CopyAuthoredAudioObservations();
            int count = 0;
            for (int i = 0; i < copy.Length; i++)
                if (copy[i].sourceKind == AuthoredAudioSourceEnemy && copy[i].owner.state != null
                    && AuthoredAudioObservationCurrent(copy[i]))
                    copy[count++] = copy[i];
            Array.Resize(ref copy, count);
            return copy;
        }

        private void ClearAuthoredAudioCapture()
        {
            authoredAudioJournal.Invalidate();
            authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();
            if (authoredAudioObservations != null)
                Array.Clear(authoredAudioObservations, 0, authoredAudioObservations.Length);
            authoredAudioObservationHead = authoredAudioObservationCount = 0;
            authoredAudioCaptureEpoch = 0;
            authoredAudioCaptureFloor = 0;
            authoredAudioCaptureWire = Guid.Empty;
            authoredAudioCaptureLease = new object();
            authoredAudioGunTenures.Clear();
            authoredAudioDuckLowerTenure = null;
        }

        private string AuthoredAudioCaptureDiagnostics()
        {
            return ":authAudioCapture=" + (authoredAudioCaptureReady ? "ready" : "unready")
                + "/" + authoredAudioObservationCount + "/" + authoredAudioObserved
                + "/" + authoredAudioReplaced + "/" + authoredAudioRefused
                + ":authAudioJournal=" + authoredAudioJournal.Count
                + "/" + authoredAudioJournal.CapacityRefusals
                + "/" + authoredAudioJournal.NeedsBaseline
                + "/" + authoredAudioJournal.FirstMissingSequence
                + "/" + authoredAudioJournal.SequenceExhausted
                + ":audioCaps=gun" + (authoredAudioGunEventReady ? 1 : 0)
                + "switch" + (authoredAudioGunSwitchReady ? 1 : 0)
                + "duck" + (authoredAudioDuckReady ? 1 : 0);
        }
    }
}
