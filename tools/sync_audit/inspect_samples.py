"""Bounded structured review view over the audit's own database."""
import argparse
from collections import defaultdict
import json
from pathlib import Path

from audit import canonical, write_json
from graph import connect


def run(out):
    db = connect(out)
    wanted = {"PlayerController", "Gun", "PassiveItem", "PlayerItem", "AdvancedSynergyDatabase",
              "GoopDefinition", "GameManager", "GunberMuncherController", "TalkDoerLite",
              "BossStatuesController", "MeduziDeathController", "BeholsterController",
              "BossDoorMimicDeathController", "BashelliskDeathController", "DemonWallController"}
    samples = defaultdict(list)
    for identity, text in db.execute("SELECT id,data FROM nodes WHERE kind='resource_object' ORDER BY id"):
        node = json.loads(text)
        cls = (node.get("script") or {}).get("class")
        if cls not in wanted or len(samples[cls]) >= 2:
            continue
        found = db.execute("SELECT data FROM details WHERE id=?", (identity,)).fetchone()
        detail = json.loads(found[0]) if found else {}
        tree = detail.get("tree", {})
        samples[cls].append({"node": node, "fields": {k: v for k, v in tree.items()
            if k in ("m_Name", "EnemyGuid", "damagesPlayers", "damageToPlayers", "damagesEnemies",
                     "goopDamageTypeInteractions", "dungeonFloors", "customFloors", "StartingGunIds",
                     "DefaultSpriteName", "PlayerIDX", "OverrideDisplayName", "objectID", "synergies")
            or "anim" in k.lower() or "effect" in k.lower() or "vfx" in k.lower()}})
    variants = []
    for (text,) in db.execute("SELECT data FROM nodes WHERE kind='behavior_variant' AND name LIKE '%MimicAwaken%' ORDER BY id LIMIT 3"):
        r = json.loads(text)
        variants.append(r)
        owner = r.get("owner")
        for dst, etext in db.execute("SELECT dst,data FROM edges WHERE src=? AND kind='component_owner'", (owner,)):
            for component, ctext in db.execute("SELECT dst,data FROM edges WHERE src=? AND kind='component_mount'", (dst,)):
                ntext = db.execute("SELECT data FROM nodes WHERE id=?", (component,)).fetchone()
                if ntext:
                    node = json.loads(ntext[0])
                    if (node.get("script") or {}).get("class") in ("tk2dSpriteAnimator", "AIAnimator", "AIActor"):
                        dtext = db.execute("SELECT data FROM details WHERE id=?", (component,)).fetchone()
                        variants.append({"mount": json.loads(ctext), "node": node,
                                         "detail": json.loads(dtext[0]) if dtext else None})
    write_json(out / "sample-selection.json", {"byClass": dict(samples), "mimic": variants})
    print(canonical({"classes": {k: [{"id": r["node"]["id"], "fields": r["fields"]} for r in v]
                                 for k, v in samples.items()}, "mimic": variants})[:22000])
    db.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    run(parser.parse_args().out.resolve())
