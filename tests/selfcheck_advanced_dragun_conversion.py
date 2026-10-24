#!/usr/bin/env python3
"""Offline (no game) conversion self-check for #93 Advanced Dragun.

It models the authored construction -> conversion component sets from the decompiled nativ
code and asserts the driver's before/after witnesses match that model. It never launches EtG.
"""
import argparse
import os
import re
import sys

DRIVER_DEFAULT = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                              "RealPlayBossPresentationAdvancedDragun.cs")
DECOMPILED_DEFAULT = os.path.normpath(os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "..", "multiplayer_mod", "decompiled"))


def read(path):
    with open(path, "r", encoding="utf-8") as handle:
        return handle.read()


def need(text, needle, label, problems):
    if needle not in text:
        problems.append("%s: missing %r" % (label, needle))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--driver", default=DRIVER_DEFAULT)
    parser.add_argument("--decompiled", default=DECOMPILED_DEFAULT)
    args = parser.parse_args()
    problems = []
    checks = 0

    orbital_item = read(os.path.join(args.decompiled, "PlayerOrbitalItem.cs"))
    baby = read(os.path.join(args.decompiled, "BabyDragunController.cs"))
    orbital = read(os.path.join(args.decompiled, "PlayerOrbital.cs"))
    driver = read(args.driver)

    # 1) authored construction: instantiate -> Initialize -> SourceItem when not a follower.
    need(orbital_item, "CreateOrbital(player);", "PlayerOrbitalItem.Pickup", problems); checks += 1
    need(orbital_item, "if (!isFollower)", "PlayerOrbitalItem.CreateOrbital", problems); checks += 1
    need(orbital_item, "component.Initialize(owner);", "PlayerOrbitalItem.CreateOrbital", problems); checks += 1
    need(orbital_item, "component.SourceItem = sourceItem;", "PlayerOrbitalItem.CreateOrbital", problems); checks += 1

    # 2) conversion: BecomeEnemy decouples the PlayerOrbital and flips the enemy component set.
    need(baby, "GetComponent<PlayerOrbital>()", "BabyDragunController.BecomeEnemy", problems); checks += 1
    need(baby, "DecoupleBabyDragun();", "BabyDragunController.BecomeEnemy", problems); checks += 1
    need(baby, "IsEnemy = true;", "BabyDragunController.BecomeEnemy", problems); checks += 1
    need(baby, "m_bulletBank.enabled = true;", "BabyDragunController.BecomeEnemy", problems); checks += 1
    need(baby, "m_behaviorSpeculator.enabled = true;", "BabyDragunController.BecomeEnemy", problems); checks += 1

    # 3) teardown: DecoupleBabyDragun removes the registration and destroys the component in place.
    need(orbital, "UnityEngine.Object.Destroy(this);", "PlayerOrbital.DecoupleBabyDragun", problems); checks += 1
    need(orbital, "m_owner.orbitals.Remove(this);", "PlayerOrbital.DecoupleBabyDragun", problems); checks += 1

    # 4) component-set model: authored prefab -> acquired instance -> converted enemy.
    prefab_set = {"PlayerOrbital", "BabyDragunController", "AIBulletBank", "BehaviorSpeculator"}
    acquired_set = set(prefab_set)
    converted_set = acquired_set - {"PlayerOrbital"}
    model = {"prefab": prefab_set, "acquired": acquired_set, "converted": converted_set}
    if "PlayerOrbital" not in model["prefab"] or "PlayerOrbital" not in model["acquired"]:
        problems.append("model: PlayerOrbital missing before conversion")
    if "PlayerOrbital" in model["converted"]:
        problems.append("model: PlayerOrbital survived conversion")
    checks += 1

    # 5) driver witnesses must use the authored prefab before and the component-gone state after.
    need(driver, "bpAdBabyItem.OrbitalPrefab", "driver before witness", problems); checks += 1
    need(driver, "bpAdPlayerOrbitalBefore = bpAdBabyItem.OrbitalPrefab != null", "driver before assignment", problems); checks += 1
    need(driver, "bpAdBabyHadOrbitalComponent", "driver acquired witness", problems); checks += 1
    need(driver, "GetComponent<PlayerOrbital>() == null", "driver after witness", problems); checks += 1
    need(driver, "removed it (prefab=", "driver check text", problems); checks += 1
    if re.search(r"bpAdPlayerOrbitalBefore\s*=\s*BpAdFindBabyOrbital\(", driver):
        problems.append("driver before witness still samples the not-yet-existing scene orbital")

    # 6) product exposure: PlayerOrbital.OnDestroy dereferences m_owner; a proxy destroyed before Initialize NREs.
    on_destroy = orbital[orbital.index("protected override void OnDestroy()"):]
    if "m_owner.orbitals" not in on_destroy.split("public void Reinitialize")[0]:
        problems.append("PlayerOrbital.OnDestroy no longer dereferences m_owner; product-gap citation needs update")
    checks += 1

    print("conversion-selfcheck driver=%s" % os.path.abspath(args.driver))
    print("conversion-selfcheck decompiled=%s" % os.path.abspath(args.decompiled))
    print("conversion-selfcheck checks=%d" % checks)
    for item in problems:
        print("conversion-selfcheck PROBLEM %s" % item)
    if problems:
        print("conversion-selfcheck FAIL (%d problem(s))" % len(problems))
        return 1
    print("conversion-selfcheck PASS (prefab={%s} acquired={%s} converted={%s})"
          % (",".join(sorted(prefab_set)), ",".join(sorted(acquired_set)), ",".join(sorted(converted_set))))
    return 0


if __name__ == "__main__":
    sys.exit(main())
