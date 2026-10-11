"""Structured Unity serialized-object graph; ambiguity is never resolved by name guessing."""
from __future__ import annotations

from collections import Counter, defaultdict
import math
from pathlib import Path

import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator
from UnityPy.helpers.TypeTreeNode import TypeTreeNode

from audit import canonical, stable_id, write_json


def has_authored_frame_event(frame):
    # ProcessEvents gates callbacks/audio, but not VFX or emissive transitions.
    # Keep dormant/unknown payloads for review; lerp parameters alone are defaults.
    return bool(frame.get("triggerEvent") or any(
        value for key, value in frame.items()
        if key.startswith("event") and key not in ("eventLerpEmissiveTime", "eventLerpEmissivePower")))


def basename(value):
    return value.replace("\\", "/").rsplit("/", 1)[-1].lower()


def pointers(value, path="$"):
    if isinstance(value, dict):
        if "m_FileID" in value and "m_PathID" in value:
            yield path, value
        else:
            for key, child in sorted(value.items()):
                yield from pointers(child, path + "." + str(key))
    elif isinstance(value, (list, tuple)):
        for index, child in enumerate(value):
            if isinstance(child, (dict, list, tuple)):
                yield from pointers(child, path + "[" + str(index) + "]")


def clean(value):
    if isinstance(value, dict):
        return {str(k): clean(v) for k, v in value.items()}
    if isinstance(value, (tuple, list)):
        return [clean(x) for x in value]
    if isinstance(value, bytes):
        return {"binaryLength": len(value), "notDecoded": True}
    if isinstance(value, float) and not math.isfinite(value):
        return {"nonfinite": str(value)}
    return value


def repair_generated_containers(node):
    repairs = 0
    # TypeTreeGeneratorAPI 0.0.10 labels List<string> as "string", although its
    # child is Array<int size, string data>, not a scalar string's char array.
    if node.m_Type == "string" and len(node.m_Children) == 1:
        array = node.m_Children[0]
        if array.m_Type == "Array" and len(array.m_Children) == 2 and array.m_Children[1].m_Type == "string":
            node.m_Type = "vector"
            repairs += 1
    for child in node.m_Children:
        repairs += repair_generated_containers(child)
    return repairs


class ReferenceGraph:
    def __init__(self):
        self.files = {}
        self.names = defaultdict(list)

    def add(self, identity, name, container, externals, object_ids):
        self.files[identity] = {"name": name, "container": container, "externals": externals,
                                "objects": set(object_ids)}
        self.names[basename(name)].append(identity)

    def resolve(self, source, pointer):
        path_id, file_id = pointer["m_PathID"], pointer["m_FileID"]
        if path_id == 0:
            return {"status": "null", "target": None}
        file = self.files[source]
        if file_id == 0:
            candidates = [source]
        elif not 0 < file_id <= len(file["externals"]):
            return {"status": "invalid_file_id", "target": None}
        else:
            name = file["externals"][file_id - 1]["path"]
            candidates = self.names.get(basename(name), [])
            local = [x for x in candidates if self.files[x]["container"] == file["container"]]
            if local:
                candidates = local
        if len(candidates) != 1:
            return {"status": "ambiguous_file" if candidates else "missing_file", "target": None,
                    "candidates": sorted(candidates)}
        target = candidates[0]
        if path_id not in self.files[target]["objects"]:
            return {"status": "missing_object", "target": None, "file": target}
        return {"status": "resolved", "target": target + ":object:" + str(path_id), "file": target}


def scan(inputs, out, limit=0):
    suffix = "-pilot" if limit else ""
    files = {x["path"]: x for x in inputs["files"]}
    streams = {name: (out / ("resource-" + name + suffix + ".jsonl")).open("w", encoding="utf-8", newline="\n")
               for name in ("inventory", "relations", "unresolved", "details")}
    counts = Counter()
    graph = ReferenceGraph()
    readers, owners, environments = {}, {}, []
    reports = []

    def emit(name, row):
        streams[name].write(canonical(clean(row)) + "\n")
        counts[name] += 1

    def unresolved(kind, subject, evidence, impact):
        emit("unresolved", {"kind": kind, "subject": subject, "evidence": evidence, "impact": impact})

    def relation(source, target, kind, evidence, confidence="resolved"):
        emit("relations", {"from": source, "to": target, "kind": kind, "evidence": evidence,
                           "confidence": confidence})

    try:
        for path in inputs["resourceFiles"]:
            record = files[path]
            report = {"path": path, "sha256": record["sha256"], "serializedFiles": [], "status": "parsed"}
            reports.append(report)
            try:
                env = UnityPy.load(path)
                environments.append(env)
                for asset in sorted(env.assets, key=lambda x: x.name):
                    fid = "resource:" + record["sha256"] + ":file:" + asset.name
                    if fid in readers:
                        raise ValueError("Duplicate serialized-file identity " + fid)
                    readers[fid], owners[id(asset)] = asset, fid
                    externals = [{"path": x.path, "guid": bytes(x.guid).hex(), "type": x.type} for x in asset.externals]
                    graph.add(fid, asset.name, path, externals, asset.objects)
                    report["serializedFiles"].append({"id": fid, "name": asset.name,
                        "unityVersion": asset.unity_version, "objects": len(asset.objects), "externals": externals})
                if not report["serializedFiles"]:
                    report["status"] = "no_serialized_files"
                    unresolved("unsupported_resource_container", path, record,
                               "No object container returned; file is not silently omitted.")
            except Exception as error:
                report["status"] = "failed"
                unresolved("resource_load_failure", path, {**record, "error": repr(error)}, "Resource scope incomplete.")
            print(canonical({"resourceLoaded": Path(path).name, "files": len(report["serializedFiles"]),
                             "status": report["status"]}), flush=True)

        script_cache = {}
        generators = {}

        def script_name(fid, tree):
            ptr = tree.get("m_Script")
            if not isinstance(ptr, dict):
                return {"status": "missing_script_field"}
            resolution = graph.resolve(fid, ptr)
            if resolution["status"] != "resolved":
                return resolution
            target = resolution["target"]
            if target not in script_cache:
                reader = readers[resolution["file"]].objects[ptr["m_PathID"]]
                try:
                    st = reader.read_typetree()
                    script_cache[target] = {"status": "resolved", "target": target,
                        "class": st.get("m_ClassName"), "namespace": st.get("m_Namespace"),
                        "assembly": st.get("m_AssemblyName"), "readerType": reader.type.name}
                except Exception as error:
                    script_cache[target] = {"status": "script_parse_failure", "target": target, "error": repr(error)}
            return script_cache[target]

        def read_tree(fid, reader):
            try:
                return reader.read_typetree(), "embedded_or_engine"
            except ValueError:
                if reader.type.name != "MonoBehaviour" or reader.serialized_type.node is not None:
                    raise
                header = reader.read_typetree(check_read=False)
                script = script_name(fid, header)
                if script.get("status") != "resolved" or not script.get("class"):
                    raise
                version = reader.assets_file.unity_version
                if version not in generators:
                    gen = TypeTreeGenerator(version)
                    gen.load_local_dll_folder(str(Path(inputs["project"]).parent / "EtG_Data/Managed"))
                    generators[version] = gen
                fullname = ".".join(x for x in (script.get("namespace"), script["class"]) if x)
                generated = generators[version].get_nodes_up(script["assembly"], fullname)
                native_header = reader._get_typetree_node()
                n = len(native_header.m_Children)
                if [x.m_Name for x in generated.m_Children[:n]] != [x.m_Name for x in native_header.m_Children]:
                    raise ValueError("Generated MonoBehaviour header schema disagrees with engine header")
                # The generator aligns m_Script after reading, while this engine aligns m_Enabled.
                generated.m_Children = native_header.m_Children + generated.m_Children[n:]
                counts["generatedContainerRepairs"] += repair_generated_containers(generated)
                generated = TypeTreeNode.from_list([
                    {k: v for k, v in entry.items() if k != "m_Children"}
                    for entry in generated.to_dict_list()
                ])
                result = reader.read_typetree(nodes=generated)
                if any(result.get(k) != v for k, v in header.items()):
                    raise ValueError("Generated component layout disagrees with authoritative engine header")
                return result, "generated_from_matching_managed_input_engine_header_checked"

        processed = 0
        for fid, asset in sorted(readers.items()):
            file = graph.files[fid]
            emit("inventory", {"id": fid, "kind": "resource_file", "name": asset.name, "processed": "parsed",
                "evidence": {"container": file["container"], "version": fid}, "objectCount": len(asset.objects)})
            for index, external in enumerate(file["externals"], 1):
                candidates = graph.names.get(basename(external["path"]), [])
                local = [x for x in candidates if graph.files[x]["container"] == file["container"]]
                candidates = local or candidates
                evidence = {"file": fid, "container": file["container"], "externalIndex": index, **external}
                if len(candidates) != 1:
                    unresolved("external_file_closure", fid, {**evidence, "candidates": sorted(candidates)},
                               "Reference closure incomplete or ambiguous, even if no scanned object dereferences it.")
                else:
                    relation(fid, candidates[0], "external_file_reference", evidence)
            for path_id, reader in sorted(asset.objects.items()):
                if limit and processed >= limit:
                    break
                processed += 1
                oid = fid + ":object:" + str(path_id)
                evidence = {"container": file["container"], "file": asset.name, "pathId": path_id,
                            "version": fid, "byteStart": reader.byte_start, "byteSize": reader.byte_size}
                node = {"id": oid, "kind": "resource_object", "unityType": reader.type.name,
                        "evidence": evidence, "processed": "parsed", "stateNature": "static_configuration"}
                counts["type:" + reader.type.name] += 1
                try:
                    tree, node["typeTreeOrigin"] = read_tree(fid, reader)
                    counts["typeTree:" + node["typeTreeOrigin"]] += 1
                    node["name"] = tree.get("m_Name")
                    script = script_name(fid, tree) if reader.type.name == "MonoBehaviour" else None
                    node["script"] = script
                    if script is not None and script["status"] != "resolved":
                        unresolved("script_" + script["status"], oid, {**evidence, "script": script},
                                   "Cannot associate component behavior; null pointers are not automatically corrupt.")
                    if script is not None and script["status"] == "resolved":
                        counts["script:" + str(script["class"])] += 1
                    for location, pointer in pointers(tree):
                        resolution = graph.resolve(fid, pointer)
                        counts["pointer:" + resolution["status"]] += 1
                        pev = {**evidence, "property": location, "pointer": pointer}
                        if resolution["status"] == "resolved":
                            kind = ("component_mount" if location.startswith("$.m_Component") else
                                    "hierarchy_child" if location.startswith("$.m_Children") else
                                    "hierarchy_parent" if location == "$.m_Father" else
                                    "component_owner" if location == "$.m_GameObject" else
                                    "script_binding" if location == "$.m_Script" else "resource_reference")
                            relation(oid, resolution["target"], kind, pev)
                        elif resolution["status"] != "null":
                            unresolved("pptr_" + resolution["status"], oid, {**pev, "resolution": resolution},
                                       "Referenced behavior/configuration may be omitted; no guessed edge.")
                        elif location == "$.m_Script":
                            counts["nullScriptPointers"] += 1
                    if reader.type.name in ("MonoBehaviour", "Transform", "RectTransform", "GameObject",
                        "Material", "Shader", "ParticleSystem", "ParticleSystemRenderer", "TrailRenderer",
                        "LineRenderer", "MeshRenderer", "AudioSource", "Animator", "Animation", "MonoScript", "AssetBundle"):
                        emit("details", {"id": oid, "tree": tree, "evidence": evidence})
                    if script and script.get("class") == "tk2dSpriteAnimation":
                        clips = tree.get("clips", [])
                        node["animation"] = {"clips": len(clips), "frames": sum(len(c.get("frames", [])) for c in clips)}
                        for ci, clip in enumerate(clips):
                            cid = oid + ":clip:" + str(ci)
                            emit("inventory", {"id": cid, "kind": "animation_clip", "owner": oid,
                                "name": clip.get("name"), "fps": clip.get("fps"), "wrapMode": clip.get("wrapMode"),
                                "frameCount": len(clip.get("frames", [])), "evidence": {**evidence, "property": f"$.clips[{ci}]"},
                                "processed": "parsed", "stateNature": "static_configuration"})
                            for fi, frame in enumerate(clip.get("frames", [])):
                                if has_authored_frame_event(frame):
                                    eid = cid + ":event:" + str(fi)
                                    event = {k: v for k, v in frame.items() if k.startswith("event") or k == "triggerEvent"}
                                    emit("inventory", {"id": eid, "kind": "animation_event", "owner": cid,
                                        "frame": fi, "event": event, "processed": "parsed",
                                        "evidence": {**evidence, "property": f"$.clips[{ci}].frames[{fi}]"},
                                        "stateNature": "authored_event_not_runtime_execution"})
                                    relation(cid, eid, "authored_animation_event", evidence)
                                    counts["animationEvents"] += 1
                    if script and script.get("class") == "PlayMakerFSM":
                        fsm = tree.get("fsm", {})
                        node["fsm"] = {"name": fsm.get("name"), "startState": fsm.get("startState"),
                                       "states": len(fsm.get("states", []))}
                        state_names = defaultdict(list)
                        for si, state in enumerate(fsm.get("states", [])):
                            state_names[state.get("name")].append(oid + ":state:" + str(si))
                        for si, state in enumerate(fsm.get("states", [])):
                            sid = oid + ":state:" + str(si)
                            sev = {**evidence, "property": f"$.fsm.states[{si}]"}
                            data = state.get("actionData", {})
                            emit("inventory", {"id": sid, "kind": "fsm_state", "owner": oid,
                                "name": state.get("name"), "processed": "parsed", "evidence": sev})
                            relation(oid, sid, "authored_fsm_state", sev)
                            for ai, name in enumerate(data.get("actionNames", [])):
                                aid = sid + ":action:" + str(ai)
                                aev = {**sev, "property": f"$.fsm.states[{si}].actionData.actionNames[{ai}]"}
                                emit("inventory", {"id": aid, "kind": "fsm_action", "name": name,
                                    "owner": sid, "processed": "parsed", "evidence": aev,
                                    "enabled": data.get("actionEnabled", [])[ai] if ai < len(data.get("actionEnabled", [])) else None})
                                relation(sid, aid, "authored_fsm_action", aev)
                                relation(aid, "native-type-name:" + name, "fsm_action_class", aev, "symbolic")
                            for ti, transition in enumerate(state.get("transitions", [])):
                                candidates = state_names.get(transition.get("toState"), [])
                                tev = {**sev, "property": f"$.fsm.states[{si}].transitions[{ti}]", "transition": transition}
                                if len(candidates) == 1:
                                    relation(sid, candidates[0], "authored_fsm_transition", tev)
                                else:
                                    unresolved("fsm_transition_target", sid, tev, "No unique local FSM target state.")
                        for field, values in sorted(fsm.get("variables", {}).items()):
                            if isinstance(values, list):
                                for vi, variable in enumerate(values):
                                    emit("inventory", {"id": oid + ":variable:" + field + ":" + str(vi),
                                        "kind": "fsm_variable", "owner": oid, "name": variable.get("name") if isinstance(variable, dict) else None,
                                        "value": variable, "evidence": {**evidence, "property": f"$.fsm.variables.{field}[{vi}]"},
                                        "processed": "parsed", "stateNature": "authored_initial_state"})
                        unresolved("fsm_runtime_dispatch", oid, evidence,
                                   "States/actions/transitions/variables parsed; encoded parameter byte layout and runtime side effects require action-specific review.")
                except Exception as error:
                    node["processed"] = "failed"
                    node["error"] = repr(error)
                    unresolved("object_parse_failure", oid, {**evidence, "error": repr(error)},
                               "Object retained as failed; its outgoing references/configuration are unavailable.")
                emit("inventory", node)
            print(canonical({"serializedFile": asset.name, "processedTotal": processed}), flush=True)
            if limit and processed >= limit:
                break
        write_json(out / ("resource-scan" + suffix + ".json"), {"schema": 1, "counts": dict(counts),
            "files": reports, "objectDenominator": sum(len(x["objects"]) for x in graph.files.values()),
            "processedObjects": processed, "pilot": bool(limit), "unityPy": UnityPy.__version__,
            "limits": ["Authored objects are not live instances.", "Names are labels, never identities.",
                       "Binary geometry/texture/audio payloads are not rendered or semantically interpreted."]})
    finally:
        for stream in streams.values():
            stream.close()
