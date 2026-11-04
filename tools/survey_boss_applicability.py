#!/usr/bin/env python3
"""#84/#87/#91/#93/#94/#95 静态适用性普查（只读反编译源码，不跑游戏）。

对每个 Boss 的六类产出点做机械检索，输出 维度 -> 命中行 清单，
供人工判 适用 / 不适用 / 缺量具。
"""
import glob
import io
import os
import re
import sys

sys.stdout.reconfigure(encoding="utf-8")

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

SETS = {
    "87-MineFlayer": sorted(glob.glob(os.path.join(ROOT, "decompiled/MineFlayer*.cs"))),
    "91-Wallmonger": sorted(glob.glob(os.path.join(ROOT, "decompiled/DemonWall*.cs"))),
    "93-AdvancedDragun": sorted(
        glob.glob(os.path.join(ROOT, "decompiled/AdvancedDraGun*.cs"))
        + glob.glob(os.path.join(ROOT, "decompiled/DraGun*.cs"))
        + glob.glob(os.path.join(ROOT, "decompiled/BabyDragun*.cs"))
        + glob.glob(os.path.join(ROOT, "decompiled/DragunCracktonMap.cs"))
    ),
    "94-ResourcefulRat": sorted(glob.glob(os.path.join(ROOT, "decompiled/ResourcefulRat*.cs"))),
    "95-MetalGearRat": sorted(glob.glob(os.path.join(ROOT, "decompiled/MetalGearRat*.cs"))),
}

DIMS = [
    ("LIGHT", r"AdditionalBraveLight|FadeOnActorDeath|pointLightMultiplier|ambientIntensity|BECOME_TERRIFYING_AND_DARK|Pixelator|RenderSettings"),
    ("SHAKE", r"DoScreenShake|shakesCameraOnDamage|DoSustainedScreenShakeVibration|ScreenShake"),
    # 注意 `base.ManualControl` 在 BulletScript 里是给弹丸用的（Bullet.ManualControl），
    # 与镜头接管无关；这里只认 CameraController / BossKillCam 一族。
    ("CAMERA", r"CameraController|BossKillCam|ManualDeathHandling|EndBossState\(|OverrideZoomScale|LockToRoom|AddFocusPoint"),
    ("UI", r"GameUIRoot|BossHealthBar|BossCard|GameUIBossHealthController|DisableBossHealth|Minimap"),
    ("AUDIO", r"AkSoundEngine|PostEvent|Play_MUS|SwitchToBossMusic|EndBossMusic|AkEvent|AudioAnimatorListener"),
    ("VFX", r"PlayVfx|StopVfx|VFXPool|ParticleSystem|TrailRenderer|Particle"),
    ("MAT", r"\.material|\.shader|ShaderCache|requiresTransparency|m_cachedShader"),
    ("OBJ", r"Instantiate|AddComponent|GetOrAddComponent|new GameObject|Spawn\("),
    ("BODY", r"PlayUntilFinished|PlayUntilCancelled|PlayAndForceTime|SampleAnimation|spriteAnimator"),
]


def scan():
    for name, files in SETS.items():
        print("#" * 30 + " " + name + " files=%d" % len(files))
        for path in files:
            print("    FILE " + os.path.basename(path))
        for dim, pat in DIMS:
            rx = re.compile(pat)
            hits = []
            for path in files:
                base = os.path.basename(path)
                for number, line in enumerate(io.open(path, encoding="utf-8", errors="replace"), 1):
                    if rx.search(line):
                        hits.append("%s:%d: %s" % (base, number, line.strip()[:150]))
            print("-- %s : %d" % (dim, len(hits)))
            for hit in hits:
                print("    " + hit)
        print()


if __name__ == "__main__":
    scan()
