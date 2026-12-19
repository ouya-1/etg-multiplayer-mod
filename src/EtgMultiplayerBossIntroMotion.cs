using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // 主机每 0.1 秒发一次 Boss 帧。只平滑客机入场画面，不改收到的帧、阶段事件或敌人根节点。
        private readonly Dictionary<int, BossIntroMotion> bossIntroMotions = new Dictionary<int, BossIntroMotion>();

        private sealed class BossIntroMotion
        {
            private const float BlendSeconds = 0.1f;
            private const float MaxGap = 0.25f;
            private const float MaxStepSquared = 4f * 4f;
            private BossFrame target;
            private float started;
            private Vector2 cameraStart, offsetStart;
            private Vector3 spriteStart;
            private float zoomStart, heightStart;
            public Vector2 camera, offset;
            public Vector3 sprite;
            public float zoom, height;

            public void Sample(BossFrame frame, float now)
            {
                if (!ReferenceEquals(target, frame))
                {
                    // 从上次画出的姿态接续。切镜、跨房间、丢包过久时直接对齐。
                    bool blend = target != null && target.id == frame.id && target.room == frame.room
                        && target.phase == frame.phase && target.hostManualCamera == frame.hostManualCamera
                        && now >= started && now - started <= MaxGap;
                    // 两次收包之间可能没有渲染帧，先把上一段推进到当前时刻。
                    if (blend) Evaluate(now);
                    bool pan = blend && (frame.camera - camera).sqrMagnitude <= MaxStepSquared;
                    cameraStart = pan ? camera : frame.camera;
                    zoomStart = pan ? zoom : frame.zoomCurrent;
                    offsetStart = blend && (frame.spriteOffset - offset).sqrMagnitude <= MaxStepSquared
                        ? offset : frame.spriteOffset;
                    bool move = blend && ((target.flags ^ frame.flags) & (8 | 16 | BossIntroFlagDummySource)) == 0
                        && (frame.introPosition - sprite).sqrMagnitude <= MaxStepSquared;
                    spriteStart = move ? sprite : frame.introPosition;
                    heightStart = move ? height : frame.introHeight;
                    started = now;
                    target = frame;
                }
                Evaluate(now);
            }

            private void Evaluate(float now)
            {
                BossFrame frame = target;
                float t = Mathf.Clamp01((now - started) / BlendSeconds);
                camera = Vector2.Lerp(cameraStart, frame.camera, t);
                zoom = Mathf.Lerp(zoomStart, frame.zoomCurrent, t);
                offset = Vector2.Lerp(offsetStart, frame.spriteOffset, t);
                sprite = Vector3.Lerp(spriteStart, frame.introPosition, t);
                height = Mathf.Lerp(heightStart, frame.introHeight, t);
            }
        }

        private BossIntroMotion SampleBossIntroMotion(BossFrame frame)
        {
            if ((frame.flags & 1) == 0)
            {
                if (bossIntroMotions.Count != 0) bossIntroMotions.Remove(frame.id);
                return null;
            }
            BossIntroMotion motion;
            if (!bossIntroMotions.TryGetValue(frame.id, out motion))
                bossIntroMotions.Add(frame.id, motion = new BossIntroMotion());
            motion.Sample(frame, Time.unscaledTime);
            return motion;
        }
    }
}
