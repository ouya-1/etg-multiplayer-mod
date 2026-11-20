using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using AudioPlugin = EtgMultiplayer.EtgMultiplayerPlugin;
using AudioWire = EtgMultiplayer.AuthoredAudioDeliveryWire;

public partial class DashBehavior
{
    private enum DashState { Idle, Charge, Dash }
    public bool enableShadowTrail;
    public int transitions;
    public void FixtureActor(AIActor actor) { m_aiActor = actor; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BeginState(DashState state)
    {
        transitions++;
        if (state == DashState.Dash && enableShadowTrail)
            AkSoundEngine.PostEvent("Play_ENM_highpriest_dash_01", GameManager.Instance.PrimaryPlayer.gameObject);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void FixtureBegin(int state) { BeginState((DashState)state); }
}

public partial class AIBulletBank
{
    public string AudioSwitch = "EarthwormGun", AudioEvent = "Play_WPN_Gun_Shot_01";
    public bool PlayAudio = true;
    public GameObject SoundChild;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public GameObject CreateProjectileFromBank(Vector2 position, float direction, string bulletName,
        string spawnTransform, bool suppressVfx, bool firstBulletOfAttack, bool forceBlackBullet)
    {
        if (PlayAudio)
        {
            if (!string.IsNullOrEmpty(AudioSwitch))
                AkSoundEngine.SetSwitch("WPN_Guns", AudioSwitch, SoundChild);
            AkSoundEngine.PostEvent(AudioEvent, SoundChild);
        }
        return null;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PostWwiseEvent(string eventName, string switchState)
    {
        if (!string.IsNullOrEmpty(switchState)) AkSoundEngine.SetSwitch("WPN_Guns", switchState, SoundChild);
        AkSoundEngine.PostEvent(eventName, SoundChild);
    }
}

public partial class GenericIntroDoer
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void InvariantUpdate(float delta) { AkSoundEngine.PostEvent("Play_UI_boss_intro_01", gameObject); }
}

public static partial class AudioCaptureTests
{
    private static int diagnosticLookups;
    public static MethodInfo CountDiagnosticLookup(Type target, string name, BindingFlags flags,
        Binder binder, Type[] parameters, ParameterModifier[] modifiers)
    {
        diagnosticLookups++;
        return target.GetMethod(name, flags, binder, parameters, modifiers);
    }
    public static IEnumerable<CodeInstruction> MeasureDiagnosticLookup(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo lookup = typeof(Type).GetMethod("GetMethod", new[] {
            typeof(string), typeof(BindingFlags), typeof(Binder), typeof(Type[]), typeof(ParameterModifier[]) });
        foreach (CodeInstruction instruction in instructions)
        {
            if (Equals(instruction.operand, lookup))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = typeof(AudioCaptureTests).GetMethod("CountDiagnosticLookup");
            }
            yield return instruction;
        }
    }

    private static AIActor R3Actor(AudioPlugin plugin, string guid)
    {
        AIActor actor = new AIActor { EnemyGuid = guid, healthHaver = new HealthHaver() };
        actor.gameObject.FixtureAttach(actor);
        plugin.FixtureEnemy(17, actor, 2);
        Set(plugin, "enemyScriptAudioHookInstalled", true);
        return actor;
    }

    private static AIBulletBank R3Bank(AudioPlugin plugin, string guid)
    {
        AIActor actor = R3Actor(plugin, guid);
        AIBulletBank bank = new AIBulletBank { aiActor = actor, SoundChild = new GameObject("sound child") };
        actor.gameObject.FixtureAttach(bank);
        bank.SoundChild.transform.parent = actor.transform;
        return bank;
    }

    private static void R3Fire(AIBulletBank bank, bool script)
    {
        if (script) bank.PostWwiseEvent(bank.AudioEvent, bank.AudioSwitch);
        else bank.CreateProjectileFromBank(default(Vector2), 0f, "default", null, false, true, false);
    }

    private static AudioWire.Frame R3Read(byte[] packet)
    {
        AudioWire.Frame frame;
        Require(AudioWire.TryRead(packet, EtgMultiplayer.AudioFixtureProtocol.Revision, out frame));
        return frame;
    }

    private static void RunEnemyAudioR3Cases()
    {
        Harmony harmony = new Harmony("etgm.enemy-audio-r3.tests");
        harmony.Patch(typeof(AkSoundEngine).GetMethod("PostEvent"),
            prefix: new HarmonyMethod(Plugin, "EnemyScriptAudioPrefix"));
        MethodInfo dashTranspiler = Plugin.GetMethod("EnemyDashAudioTranspiler");
        if (dashTranspiler != null)
            harmony.Patch(typeof(DashBehavior).GetMethod("BeginState", Private),
                transpiler: new HarmonyMethod(dashTranspiler));
        Invoke(New(), "InstallMeduziBankAudio", harmony);
        harmony.Patch(Plugin.GetMethod("CaptureEnemyScriptAudio", Private),
            transpiler: new HarmonyMethod(typeof(AudioCaptureTests), "MeasureDiagnosticLookup"));

        foreach (bool shadows in new[] { false, true })
            foreach (int phase in new[] { 0, 1, 2 })
            {
                bool enabled = shadows;
                int state = phase;
                Test("enemy-r3-dash-shadow-" + enabled + "-state-" + state, delegate {
                    AudioPlugin host = New();
                    AIActor actor = R3Actor(host, "6c43fddfd401456c916089fdd1c99b1c");
                    GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
                    DashBehavior dash = new DashBehavior { enableShadowTrail = enabled };
                    dash.FixtureActor(actor);
                    dash.FixtureBegin(state);
                    int expected = enabled && state == 2 ? 1 : 0;
                    Require(dash.transitions == 1 && AkSoundEngine.calls == expected);
                    Array records = (Array)Invoke(host, "CopyAuthoredAudioEnemyObservations");
                    Require(records.Length == expected, "dash-capture-count");
                    if (expected == 1)
                    {
                        Require(ReferenceEquals(Value(records, 0, "source"), actor));
                        Require(ReferenceEquals(Value(records, 0, "emitter"), GameManager.Instance.PrimaryPlayer.gameObject));
                        Require((byte)Value(records, 0, "site") == 3 && (uint)Value(records, 0, "playingId") == 42);
                        Require((string)Value(records, 0, "eventName") == "Play_ENM_highpriest_dash_01");
                    }
                });
            }
        foreach (string scope in new[] { "client", "unregistered", "companion" })
        {
            string rejected = scope;
            Test("enemy-r3-dash-preserves-native-" + rejected, delegate {
                AudioPlugin plugin = rejected == "client" ? Client() : New();
                AIActor actor = R3Actor(plugin, "highpriest");
                if (rejected == "unregistered") plugin.FixtureRemoveEnemy(17);
                if (rejected == "companion") actor.CompanionOwner = new object();
                GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
                DashBehavior dash = new DashBehavior { enableShadowTrail = true };
                dash.FixtureActor(actor);
                dash.FixtureBegin(2);
                Require(AkSoundEngine.calls == 1 && (int)Member(Get(plugin, "authoredAudioJournal"), "Count") == 0);
            });
        }

        foreach (bool scriptEntry in new[] { false, true })
            foreach (int peerCount in new[] { 1, 3 })
                foreach (string actorGuid in new[] { "72d2f44431da43b8a3bae7d8a114a46d", "c367f00240a64d5d9f3c26484dc35833" })
                {
                    bool script = scriptEntry;
                    int peers = peerCount;
                    string guid = actorGuid;
                    Test("enemy-r3-bank-script-" + script + "-peers-" + peers + "-guid-" + guid, delegate {
                        AudioPlugin host = New();
                        List<AudioPlugin> clients = new List<AudioPlugin>();
                        Dictionary<ulong, int> streams = new Dictionary<ulong, int>();
                        for (int receiver = 0; receiver < peers; receiver++)
                        {
                            host.FixturePeer(receiver + 1, false);
                            clients.Add(Client());
                        }
                        AIBulletBank bank = R3Bank(host, guid);
                        Pump(host, 0f);
                        for (int receiver = 0; receiver < peers; receiver++)
                        {
                            byte[] open = host.fixtureSent[receiver];
                            streams.Add(R3Read(open).Stream, receiver);
                            Feed(clients[receiver], open);
                            Ack(host, clients[receiver].fixtureSent[0], receiver + 1);
                            clients[receiver].fixtureSent.Clear();
                        }
                        host.fixtureSent.Clear();
                        List<ulong> emitterLeases = new List<ulong>();
                        foreach (string selection in new[] { "EarthwormGun", "TinyPew" })
                        {
                            AudioPlugin.Instance = host;
                            AkSoundEngine.ResetPlaybackFixture();
                            bank.AudioSwitch = selection;
                            R3Fire(bank, script);
                            Require(AkSoundEngine.calls == 1 && AkSoundEngine.switches.Count == 1, "host-native-once");
                            Array captured = (Array)Invoke(host, "CopyAuthoredAudioEnemyObservations");
                            int offset = selection == "EarthwormGun" ? 0 : 2;
                            Require(captured.Length == offset + 2, "switch-and-event-captured");
                            Require((byte)Value(captured, offset, "frameKind") == AudioWire.Switch
                                && (string)Value(captured, offset, "eventName") == selection);
                            Require((byte)Value(captured, offset + 1, "frameKind") == AudioWire.Event);
                            Pump(host, selection == "EarthwormGun" ? 1f : 2f);
                            Require(host.fixtureSent.Count == peers * 2, "two-frames-per-peer");
                            foreach (byte[] packet in host.fixtureSent)
                            {
                                AudioWire.Frame frame = R3Read(packet);
                                Require(frame.Kind != AudioWire.End, "mixed-source-stays-live");
                                if (frame.Kind == AudioWire.Switch) emitterLeases.Add(frame.EmitterLease);
                                else Require(emitterLeases.Contains(frame.EmitterLease), "same-switch-event-lease");
                                Feed(clients[streams[frame.Stream]], packet);
                            }
                            host.fixtureSent.Clear();
                            for (int receiver = 0; receiver < peers; receiver++)
                            {
                                AudioPlugin client = clients[receiver];
                                AkSoundEngine.ResetPlaybackFixture();
                                bool selectedBeforeEvent = false;
                                AkSoundEngine.during = delegate {
                                    selectedBeforeEvent = AkSoundEngine.lastSwitchGroup == "WPN_Guns"
                                        && AkSoundEngine.lastSwitchState == selection
                                        && AkSoundEngine.switches.Count == 1
                                        && ReferenceEquals(AkSoundEngine.switches[0], AkSoundEngine.lastEmitter);
                                };
                                Pump(client, 3f);
                                Require(selectedBeforeEvent && AkSoundEngine.calls == 1, "playback-selection-before-post");
                                Require((int)Member(Get(client, "authoredAudioJournal"), "Count") == 0, "no-playback-echo");
                                foreach (byte[] packet in client.fixtureSent)
                                    if (R3Read(packet).Kind == AudioWire.Ack) Ack(host, packet, receiver + 1);
                                client.fixtureSent.Clear();
                            }
                        }
                        Require(((IDictionary)Get(host, "authoredAudioEmitterIds")).Count == 1);
                        if (guid != "c367f00240a64d5d9f3c26484dc35833")
                            Require(host.fixtureLogs.Count == 2, "ordinary-bank-adds-no-switch-log");
                    });
                }

        foreach (string scope in new[] { "unregistered", "companion", "client", "wrong-group", "disabled-audio" })
        {
            string rejected = scope;
            Test("enemy-r3-bank-excludes-" + rejected, delegate {
                AudioPlugin plugin = rejected == "client" ? Client() : New();
                AIBulletBank bank = R3Bank(plugin, "ordinary");
                if (rejected == "unregistered") plugin.FixtureRemoveEnemy(17);
                if (rejected == "companion") bank.aiActor.CompanionOwner = new object();
                if (rejected == "disabled-audio") bank.PlayAudio = false;
                if (rejected == "wrong-group") AkSoundEngine.SetSwitch("CHR_Enemy", "ordinary", bank.SoundChild);
                else R3Fire(bank, false);
                Require((int)Member(Get(plugin, "authoredAudioJournal"), "Count") == 0);
                Require(AkSoundEngine.calls == (rejected == "disabled-audio" || rejected == "wrong-group" ? 0 : 1));
            });
        }
        Test("enemy-r3-diagnostic-eighth-ninth-capture", delegate {
            AudioPlugin host = New();
            AIActor actor = R3Actor(host, "ordinary");
            diagnosticLookups = 0;
            for (int index = 0; index < 8; index++) AkSoundEngine.PostEvent("Play_ENM_test", actor.gameObject);
            Require(diagnosticLookups == 8 && host.fixtureLogs.Count == 8);
            AkSoundEngine.PostEvent("Play_ENM_test", actor.gameObject);
            Require(diagnosticLookups == 8, "no-reflection-after-budget");
            Require(host.fixtureLogs.Count == 8 && AudioPlugin.EnemyScriptAudioCaptured == 9
                && AudioPlugin.EnemyScriptAudioPerId == "17:9" && AkSoundEngine.calls == 9);
            Require(((Array)Invoke(host, "CopyAuthoredAudioEnemyObservations")).Length == 9);
        });
    }
}
