"""Small, synthetic audit input; these bytes are not game resources or native code."""
from __future__ import annotations
import hashlib
import json
from pathlib import Path


def jsonl(path, rows):
    path.write_text("".join(json.dumps(row, sort_keys=True) + "\n" for row in rows), encoding="utf-8")


class Fixture:
    def __init__(self, base: Path):
        self.audit = base / "audit"
        self.audit.mkdir()
        self.native = []
        self.files = []
        self.file_ids = []
        for label in ("a", "b", "c"):
            path = base / (label + ".synthetic-resource")
            data = ("SYNTHETIC TYPED RESOURCE IDENTITY " + label).encode("ascii")
            path.write_bytes(data)
            sha = hashlib.sha256(data).hexdigest()
            self.native.append(path)
            self.files.append({"path": str(path), "sha256": sha, "size": len(data), "role": "resource_container"})
            # Deliberately identical serialized-file names in different full container identities.
            self.file_ids.append("resource:" + sha + ":file:shared.assets")
        self.a, self.b, self.c = self.file_ids
        self.a1, self.a7, self.b1, self.b7, self.c7 = (self.a + ":object:1", self.a + ":object:7",
            self.b + ":object:1", self.b + ":object:7", self.c + ":object:7")
        self.inventory = []
        for i, fid in enumerate(self.file_ids):
            self.inventory.append({"id": fid, "kind": "resource_file", "name": "shared.assets",
                                   "evidence": {"version": fid, "container": str(self.native[i])}})
        for oid, unity, script in ((self.a1, "MonoBehaviour", "AIBulletBank"),
                (self.a7, "Material", ""), (self.b1, "MonoBehaviour", "AIBulletBank"),
                (self.b7, "Material", ""), (self.c7, "Mesh", "")):
            self.inventory.append(self.object(oid, unity, script))
        self.inventory.append(dict(self.inventory[4]))  # identical original a7 occurrence survives.
        self.inventory.append({"id": "native:synthetic:type:Neighbor", "kind": "native_type", "name": "Neighbor"})
        self.variant_ids = []
        for owner, index, speed in ((self.a1, 0, 2), (self.a1, 1, 3), (self.b1, 0, 4)):
            field = "$.Bullets[" + str(index) + "]"
            oid = owner + ":dbentry:" + str(index)
            self.variant_ids.append(oid)
            self.inventory.append({"id": oid, "kind": "database_entry", "name": "SameName",
                "owner": owner, "value": {"Name": "SameName", "Speed": speed, "BulletObject": self.ptr(0, 7)},
                "evidence": {**self.evidence(owner), "property": field}})
        self.relations = [self.binding(self.a, 1, self.b, "external-a-b"),
                          self.binding(self.b, 1, self.a, "external-b-a"),
                          self.binding(self.a, 2, self.b, "ambiguous-a-b"),
                          self.binding(self.a, 2, self.c, "ambiguous-a-c"),
                          self.relation(self.a1, self.a7, "$.local", self.ptr(0, 7), "repeat-local"),
                          self.relation(self.a1, self.a7, "$.local", self.ptr(0, 7), "repeat-local")]
        for owner, variant in zip((self.a1, self.a1, self.b1), self.variant_ids):
            self.relations.append({"id": "declared:" + variant, "from": owner, "to": variant,
                                   "kind": "authored_variant", "evidence": {"property": "$.Bullets"}})
        self.details = [self.detail(self.a1, {"Bullets": [
            {"Name": "SameName", "Speed": 2, "BulletObject": self.ptr(0, 7)},
            {"Name": "SameName", "Speed": 3, "BulletObject": self.ptr(0, 7)}],
            "local": self.ptr(0, 7), "cross": self.ptr(1, 7), "next": self.ptr(1, 1),
            "missing": self.ptr(0, 999), "unbound": self.ptr(9, 7), "ambiguous": self.ptr(2, 7),
            "optional": self.ptr(0, 0), "Behaviors": [{"$type": "SameBehavior", "Rate": 1},
                                                     {"$type": "SameBehavior", "Rate": 2}]}),
            self.detail(self.b1, {"Bullets": [{"Name": "SameName", "Speed": 4,
                                               "BulletObject": self.ptr(0, 7)}],
                                 "back": self.ptr(1, 1), "Behaviors": [{"$type": "SameBehavior", "Rate": 3}]}),
            self.detail(self.a7, {"m_Name": "SameName", "Configuration": 1, "cycle": self.ptr(0, 1)}),
            self.detail(self.b7, {"m_Name": "SameName", "Configuration": 2})]
        self.roots = [{"id": "enemy-index:same", "actor": self.a1,
                       "gameObjects": [], "behaviorVariants": [], "isBossCandidate": True},
                      {"id": "enemy-index:same", "actor": self.a1,
                       "gameObjects": [], "behaviorVariants": [], "isBossCandidate": True}]
        self.write()

    @staticmethod
    def ptr(file_id, path_id):
        return {"m_FileID": file_id, "m_PathID": path_id}

    def evidence(self, oid):
        fid, pid = oid.rsplit(":object:", 1)
        index = self.file_ids.index(fid)
        return {"container": str(self.native[index]), "file": "shared.assets", "pathId": int(pid), "version": fid}

    def object(self, oid, unity, script):
        return {"id": oid, "kind": "resource_object", "name": "SameName", "unityType": unity,
                "processed": "parsed", "script": {"status": "resolved", "class": script} if script else None,
                "evidence": self.evidence(oid)}

    def detail(self, oid, tree):
        return {"id": oid, "kind": "resource_detail", "evidence": self.evidence(oid), "tree": tree}

    @staticmethod
    def binding(src, index, dst, rid):
        return {"id": rid, "from": src, "to": dst, "kind": "external_file_reference",
                "evidence": {"externalIndex": index, "path": "shared.assets", "guid": "metadata-guid"}}

    @staticmethod
    def relation(src, dst, field, pointer, rid):
        return {"id": rid, "from": src, "to": dst, "kind": "resource_reference",
                "evidence": {"property": field, "pointer": pointer}}

    def write(self):
        manifest = {"schema": 1, "files": self.files, "resourceFiles": [str(path) for path in self.native],
                    "auditToolIdentities": []}
        (self.audit / "inputs.json").write_text(json.dumps(manifest), encoding="utf-8")
        for name, rows in (("inventory", self.inventory), ("relations", self.relations),
                           ("resource-details", self.details), ("enemy-boss-index", self.roots)):
            jsonl(self.audit / (name + ".jsonl"), rows)
