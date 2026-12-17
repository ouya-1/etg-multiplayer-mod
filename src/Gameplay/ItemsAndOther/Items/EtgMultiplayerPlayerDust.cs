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
        private sealed class PlayerDustCapture
        {
            internal GameActor Owner;
            internal tk2dBaseSprite Sprite;
            internal PlayerDustKind Kind;
            internal bool IgnorePools;
        }
        private static GameActor playerDustOwner;
        private static readonly List<PlayerDustCapture> playerDustCaptures = new List<PlayerDustCapture>();
        private uint playerDustSequence;
        private readonly PlayerDustSequenceGateCore playerDustSequenceGate = new PlayerDustSequenceGateCore();

        private sealed class PlayerDustSequenceGateCore
        {
            private bool hasPlayerDustSeen;
            private uint playerDustSeen;

            internal bool TryAccept(uint sequence)
            {
                if (hasPlayerDustSeen && unchecked((int)(sequence - playerDustSeen)) <= 0) return false;
                hasPlayerDustSeen = true;
                playerDustSeen = sequence;
                return true;
            }

            internal void Reset()
            {
                hasPlayerDustSeen = false;
            }
        }

        private void InstallPlayerDustHooks(Harmony harmony)
        {
            HarmonyMethod transpiler = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerDustTranspiler");
            HarmonyMethod postfix = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompletePlayerDust");
            harmony.Patch(AccessTools.Method(typeof(GameActor), "Update"), transpiler: transpiler, postfix: postfix);
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"), transpiler: transpiler);
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "PlayDodgeRollAnimation"), transpiler: transpiler, postfix: postfix);
            harmony.Patch(AccessTools.Method(typeof(DustUpVFX), "InstantiateLandDustup"), transpiler: transpiler);
            harmony.Patch(AccessTools.Method(typeof(DustUpVFX), "InstantiateDodgeDustup"), transpiler: transpiler);
        }

        public static IEnumerable<CodeInstruction> PlayerDustTranspiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                MethodInfo original = instruction.operand as MethodInfo;
                string wrapper = null;
                bool owner = __originalMethod.DeclaringType != typeof(DustUpVFX);
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && original != null)
                {
                    if (original.DeclaringType == typeof(SpawnManager) && original.Name == "SpawnVFX")
                        wrapper = owner ? (original.GetParameters().Length == 3 ? "SpawnPlayerDust" : "SpawnPlayerDustPooled")
                            : "SpawnScopedPlayerDust";
                    else if (original.DeclaringType == typeof(DustUpVFX) && original.Name == "InstantiateLandDustup") wrapper = "LandPlayerDust";
                    else if (original.DeclaringType == typeof(DustUpVFX) && original.Name == "InstantiateDodgeDustup") wrapper = "DodgePlayerDust";
                }
                if (wrapper != null)
                {
                    if (owner)
                    {
                        CodeInstruction loadOwner = new CodeInstruction(OpCodes.Ldarg_0);
                        loadOwner.labels.AddRange(instruction.labels);
                        instruction.labels.Clear();
                        yield return loadOwner;
                    }
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), wrapper);
                }
                yield return instruction;
            }
        }

        public static GameObject SpawnPlayerDust(GameObject prefab, Vector3 position, Quaternion rotation, GameActor owner)
        {
            GameObject spawned = SpawnManager.SpawnVFX(prefab, position, rotation);
            RecordPlayerDust(owner, prefab, spawned, false);
            return spawned;
        }

        public static GameObject SpawnPlayerDustPooled(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools, GameActor owner)
        {
            GameObject spawned = SpawnManager.SpawnVFX(prefab, position, rotation, ignoresPools);
            RecordPlayerDust(owner, prefab, spawned, ignoresPools);
            return spawned;
        }

        public static GameObject SpawnScopedPlayerDust(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            return SpawnPlayerDust(prefab, position, rotation, playerDustOwner);
        }

        public static void LandPlayerDust(DustUpVFX dust, Vector3 position, GameActor owner)
        {
            GameActor previous = playerDustOwner;
            playerDustOwner = owner;
            dust.InstantiateLandDustup(position);
            playerDustOwner = previous;
            CompletePlayerDust(owner);
        }

        public static void DodgePlayerDust(DustUpVFX dust, Vector2 velocity, Vector3 position, GameActor owner)
        {
            GameActor previous = playerDustOwner;
            playerDustOwner = owner;
            dust.InstantiateDodgeDustup(velocity, position);
            playerDustOwner = previous;
            CompletePlayerDust(owner);
        }

        private static void RecordPlayerDust(GameActor owner, GameObject prefab, GameObject spawned, bool ignoresPools)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.LocalVitalsReady() || owner != GameManager.Instance.PrimaryPlayer || spawned == null) return;
            PlayerController player = (PlayerController)owner;
            for (PlayerDustKind kind = PlayerDustKind.Run; kind <= PlayerDustKind.Land; kind++)
            {
                GameObject resource = kind == PlayerDustKind.Custom ? player.CustomDodgeRollEffect
                    : PlayerDustPrefab(kind, (byte)player.characterIdentity);
                if (resource != prefab) continue;
                playerDustCaptures.Add(new PlayerDustCapture { Owner = owner, Sprite = spawned.GetComponent<tk2dBaseSprite>(),
                    Kind = kind, IgnorePools = ignoresPools });
                return;
            }
        }

        public static void CompletePlayerDust(GameActor __instance)
        {
            for (int index = 0; index < playerDustCaptures.Count;)
            {
                PlayerDustCapture capture = playerDustCaptures[index];
                if (capture.Owner != __instance) { index++; continue; }
                playerDustCaptures.RemoveAt(index);
                EtgMultiplayerPlugin plugin = Instance;
                tk2dBaseSprite sprite = capture.Sprite;
                Vector3 position = sprite.transform.position;
                byte flags = (byte)((sprite.FlipX ? PlayerDustWire.FlipX : 0) | (sprite.FlipY ? PlayerDustWire.FlipY : 0)
                    | (capture.IgnorePools ? PlayerDustWire.IgnorePools : 0));
                Color color = Color.clear;
                if (capture.Kind == PlayerDustKind.Water)
                {
                    Material material = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                    if (material != null)
                    {
                        flags |= PlayerDustWire.WaterColor;
                        color = material.GetColor("_OverrideColor");
                    }
                }
                if (++plugin.playerDustSequence == 0) ++plugin.playerDustSequence;
                PlayerDustEvent value = new PlayerDustEvent { Kind = capture.Kind, Slot = plugin.IsClient ? plugin.mySlot : (byte)0,
                    Sequence = plugin.playerDustSequence, Character = (byte)((PlayerController)__instance).characterIdentity,
                    Flags = flags, X = position.x, Y = position.y, Z = position.z, Height = sprite.HeightOffGround,
                    Red = color.r, Green = color.g, Blue = color.b, Alpha = color.a };
                byte[] packet = PlayerDustWire.Build(value, ProtocolRevision);
                if (plugin.IsClient) plugin.SendWorldPacket(packet, plugin.manualPeer);
                else plugin.BroadcastWorldPacket(packet);
            }
        }

        private static GameObject PlayerDustPrefab(PlayerDustKind kind, byte character)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            Dungeonator.Dungeon dungeon = gm != null ? gm.Dungeon : null;
            if (dungeon == null) return null;
            DustUpVFX dust = dungeon.dungeonDustups;
            switch (kind)
            {
                case PlayerDustKind.Run: return dust != null ? dust.runDustup : null;
                case PlayerDustKind.Water: return dust != null ? dust.waterDustup : null;
                case PlayerDustKind.Ripple: return dust != null ? dust.additionalWaterDustup : null;
                case PlayerDustKind.Cheese: return dungeon.sharedSettingsPrefab != null ? dungeon.sharedSettingsPrefab.additionalCheeseDustup : null;
                case PlayerDustKind.Web: return dungeon.sharedSettingsPrefab != null ? dungeon.sharedSettingsPrefab.additionalWebDustup : null;
                case PlayerDustKind.Table: return dungeon.sharedSettingsPrefab != null ? dungeon.sharedSettingsPrefab.additionalTableDustup : null;
                case PlayerDustKind.Ghost: return ResourceCache.Acquire("Global VFX/GhostDustUp") as GameObject;
                case PlayerDustKind.RatDoor: return ResourceCache.Acquire("Global VFX/VFX_RatDoor_DustUp") as GameObject;
                case PlayerDustKind.Custom:
                    {
                        GameObject charObj = BraveResources.Load(CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)character)) as GameObject;
                        PlayerController pc = charObj != null ? charObj.GetComponent<PlayerController>() : null;
                        return pc != null ? pc.CustomDodgeRollEffect : null;
                    }
                case PlayerDustKind.North: return dust != null ? dust.rollNorthDustup : null;
                case PlayerDustKind.NorthEast: return dust != null ? dust.rollNorthEastDustup : null;
                case PlayerDustKind.East: return dust != null ? dust.rollEastDustup : null;
                case PlayerDustKind.SouthEast: return dust != null ? dust.rollSouthEastDustup : null;
                case PlayerDustKind.South: return dust != null ? dust.rollSouthDustup : null;
                case PlayerDustKind.SouthWest: return dust != null ? dust.rollSouthWestDustup : null;
                case PlayerDustKind.West: return dust != null ? dust.rollWestDustup : null;
                case PlayerDustKind.NorthWest: return dust != null ? dust.rollNorthWestDustup : null;
                default: return dust != null ? dust.rollLandDustup : null;
            }
        }

        private void HandlePlayerDustUplink(byte[] packet, Peer connection)
        {
            PlayerDustEvent value = PlayerDustWire.Read(packet);
            if (value.Slot != connection.assignedSlot || (connection.hasPlayerDustSequence
                && unchecked((int)(value.Sequence - connection.playerDustSequence)) <= 0)) return;
            connection.hasPlayerDustSequence = true;
            connection.playerDustSequence = value.Sequence;
            if (++playerDustSequence == 0) ++playerDustSequence;
            value.Sequence = playerDustSequence;
            BroadcastWorldPacket(PlayerDustWire.Build(value, ProtocolRevision));
            ReplayPlayerDust(value);
        }

        private void HandlePlayerDust(byte[] packet)
        {
            PlayerDustEvent value = PlayerDustWire.Read(packet);
            if (!playerDustSequenceGate.TryAccept(value.Sequence)) return;
            if (value.Slot != mySlot) ReplayPlayerDust(value);
        }

        private void ReplayPlayerDust(PlayerDustEvent value)
        {
            GameObject prefab = PlayerDustPrefab(value.Kind, value.Character);
            if (prefab == null) return;
            GameObject spawned = SpawnManager.SpawnVFX(prefab, new Vector3(value.X, value.Y, value.Z), Quaternion.identity,
                (value.Flags & PlayerDustWire.IgnorePools) != 0);
            if (spawned == null) return;
            tk2dBaseSprite sprite = spawned.GetComponent<tk2dBaseSprite>();
            if (sprite == null) return;
            sprite.FlipX = (value.Flags & PlayerDustWire.FlipX) != 0;
            sprite.FlipY = (value.Flags & PlayerDustWire.FlipY) != 0;
            sprite.HeightOffGround = value.Height;
            if ((value.Flags & PlayerDustWire.WaterColor) != 0 && sprite.renderer != null)
            {
                ScopedPresentationTint tint = ScopedPresentationTint.Begin(sprite.renderer, spawned, null);
                if (tint != null) tint.Paint(spawned, new Color(value.Red, value.Green, value.Blue, value.Alpha));
            }
        }
    }
}
