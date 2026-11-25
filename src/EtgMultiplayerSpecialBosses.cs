using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private AdditionalBraveLight clientDragunSpotlight;
        private GameObject clientDragunSpotlightSprite;
        private float clientDragunSpotlightElapsed;

        internal static bool ShouldMeduziStoneWaveHit(Vector2 playerCenter, float facingDegrees,
            Vector2 waveCenter, float prevWaveDist, float currentRadius)
        {
            float dist = Vector2.Distance(playerCenter, waveCenter);
            if (dist < prevWaveDist - 0.25f || dist > currentRadius + 0.25f) return false;
            Vector2 delta = playerCenter - waveCenter;
            float angleToPlayer = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            float diff = ((facingDegrees - angleToPlayer) % 360f + 540f) % 360f - 180f;
            return Mathf.Abs(diff) >= 45f;
        }

        private void TickClientMeduziStoneWaves()
        {
            if (clientMeduziStoneWaves.Count == 0) return;
            if (!IsClient || !sessionStarted || !GameManager.HasInstance)
            {
                clientMeduziStoneWaves.Clear();
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.IsPaused) return;
            PlayerController player = gm.PrimaryPlayer;
            float dt = BraveTime.DeltaTime;
            bool canHit = player != null && player.healthHaver != null && !player.healthHaver.IsDead
                && player.healthHaver.IsVulnerable && !IsNetworkGhost(player)
                && player.spriteAnimator != null && !player.spriteAnimator.QueryInvulnerabilityFrame()
                && player.specRigidbody != null;
            Vector2 playerCenter = canHit ? player.specRigidbody.GetUnitCenter(ColliderType.HitBox) : Vector2.zero;

            for (int i = clientMeduziStoneWaves.Count - 1; i >= 0; i--)
            {
                ClientMeduziStoneWave wave = clientMeduziStoneWaves[i];
                wave.remaining -= dt;
                float progress = 1f - Mathf.Clamp01(wave.remaining / wave.duration);
                float currentRadius = BraveMathCollege.LinearToSmoothStepInterpolate(0f, wave.maxRadius, progress);
                if (canHit && ShouldMeduziStoneWaveHit(playerCenter, player.FacingDirection,
                    wave.center, wave.prevWaveDist, currentRadius))
                    player.CurrentStoneGunTimer = wave.stoneDuration;
                wave.prevWaveDist = currentRadius;
                if (wave.remaining <= 0f) clientMeduziStoneWaves.RemoveAt(i);
            }
        }

        private void TickClientDragunSpotlight(GameManager gm)
        {
            bool active = IsClient && sessionStarted && bossHostSpotlight
                && Time.unscaledTime - bossReceivedAt <= 3f
                && gm != null && !gm.IsLoadingLevel && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null;
            if (active)
            {
                RoomHandler room = gm.PrimaryPlayer.CurrentRoom;
                DraGunController dragun = null;
                BossFrame matched = null;
                foreach (BossFrame candidate in bossFrames.Values)
                {
                    if (room.area == null || candidate.room != room.area.basePosition) continue;
                    EnemyState state;
                    if (!enemyStates.TryGetValue(candidate.id, out state) || state.actor == null) continue;
                    DraGunController d = state.actor.GetComponent<DraGunController>();
                    if (d != null && d.SpotlightMaterial != null)
                    {
                        dragun = d;
                        matched = candidate;
                        break;
                    }
                }
                if (dragun != null && matched != null)
                {
                    if (!gm.IsPaused) clientDragunSpotlightElapsed += BraveTime.DeltaTime;
                    if (clientDragunSpotlight == null)
                    {
                        GameObject go = new GameObject("etgmDragunSpotlight");
                        clientDragunSpotlight = go.AddComponent<AdditionalBraveLight>();
                        clientDragunSpotlight.CustomLightMaterial = dragun.SpotlightMaterial;
                        clientDragunSpotlight.UsesCustomMaterial = true;
                        clientDragunSpotlight.LightColor = new Color(1f, 0.28627452f, 0.41960785f);
                        if (dragun.SpotlightSprite != null)
                        {
                            clientDragunSpotlightSprite = UnityEngine.Object.Instantiate(dragun.SpotlightSprite);
                            clientDragunSpotlightSprite.transform.parent = go.transform;
                            clientDragunSpotlightSprite.transform.localPosition = Vector3.zero;
                        }
                    }
                    else if (!clientDragunSpotlight.gameObject.activeSelf)
                        clientDragunSpotlight.gameObject.SetActive(true);

                    float targetIntensity = GameManager.Options.LightingQuality != 0 ? 92f : 50f;
                    clientDragunSpotlight.LightIntensity = Mathf.Lerp(0f, targetIntensity,
                        Mathf.Clamp01(clientDragunSpotlightElapsed / 5f));
                    clientDragunSpotlight.LightRadius = dragun.SpotlightRadius * 2f + 1.25f;
                    Vector2 origin = dragun.headShootPoint != null
                        ? (Vector2)dragun.headShootPoint.transform.position
                        : (Vector2)dragun.transform.position;
                    if (clientDragunSpotlight.CustomLightMaterial != null)
                        clientDragunSpotlight.CustomLightMaterial.SetVector("_LightOrigin",
                            new Vector4(origin.x, origin.y, 0f, 0f));
                    Vector2 pos = new Vector2(matched.introPosition.x, matched.introPosition.y);
                    clientDragunSpotlight.transform.position = pos.ToVector3ZisY();
                    if (clientDragunSpotlightSprite != null)
                    {
                        float shrink = Mathf.Clamp(matched.introPosition.z, 0f, 2f);
                        clientDragunSpotlightSprite.transform.localScale = new Vector3(shrink, shrink, 1f);
                    }
                    return;
                }
            }
            clientDragunSpotlightElapsed = 0f;
            if (clientDragunSpotlight != null && clientDragunSpotlight.gameObject.activeSelf)
                clientDragunSpotlight.gameObject.SetActive(false);
        }

        private void ClearClientDragunSpotlight()
        {
            clientDragunSpotlightElapsed = 0f;
            if (clientDragunSpotlight != null)
            {
                UnityEngine.Object.Destroy(clientDragunSpotlight.gameObject);
                clientDragunSpotlight = null;
            }
            clientDragunSpotlightSprite = null;
        }
    }
}
