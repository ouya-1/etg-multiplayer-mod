"""Configured record extraction and bounded, deterministic reference traversal."""
from __future__ import annotations
import json
from common import decode, identity, value_hash
from policy import (DETAIL_TYPES, RENDER_TYPES, ROOT_CLASSES, STRUCTURAL_TYPES,
                    json_pointer, legacy_field, pptr, record_kind)


class Expansion:
    def configure(self, oid, path, precise, value, kind, nature, source, unity, script, *, decoded_pointer=None):
        # Legacy dotted paths are lossy and do not attest to equal payloads.
        # Keep each exact detail observation as its own dependency context.
        observation = self.add_item(kind, nature, oid, oid, path, source, original=oid, unity=unity,
                                    script=script, config=value,
                                    extra={"jsonPointer": precise, "decodedJsonPointer": decoded_pointer},
                                    key=(source, oid, precise, decoded_pointer, kind))
        self.detail_config_count += 1
        variants = self.db.execute("SELECT item,original,prop FROM configs WHERE owner=? AND (prop=? OR prop=?) ORDER BY item",
                                   (oid, path, path + ":script" if kind == "bullet_script_selector" else path))
        matched = False
        for item, original, original_field in variants:
            matched = True
            self.dependency(item, oid, "configuration_evidence_alias", source, path, original=original,
                            resolution="same_owner_legacy_field_observation_not_runtime_proof",
                            extra={"jsonPointer": precise, "decodedJsonPointer": decoded_pointer,
                                   "originalFieldPath": original_field, "configurationSha256": value_hash(value),
                                   "detailObservationItemId": observation,
                                   "configurationIdentityProven": False})
        if matched:
            self.out.counts["detailObservationsAliasedToOriginalVariants"] += 1
        return observation

    @staticmethod
    def children(value, path, precise, depth, context):
        if isinstance(value, dict):
            for key in sorted(value):
                yield value[key], legacy_field(path, key), json_pointer(precise, key), False, depth + 1, context
        elif isinstance(value, list):
            for i, child in enumerate(value):
                yield child, path + "[" + str(i) + "]", json_pointer(precise, i), True, depth + 1, context

    def binding_item(self, oid, target, status, path, source, pointer, dep, precise, context, origin, *, source_original=None):
        # Structure and script declarations are dependencies, not visible configuration variants.
        if status == "null_reference" or path in ("$.m_Script", "$.m_GameObject", "$.m_Father") or path.startswith("$.m_Children["):
            return
        target_row = self.db.execute("SELECT unity,script FROM inv WHERE id=? ORDER BY seq LIMIT 1", (target,)).fetchone() if target else None
        unity, script = target_row if target_row else ("", "")
        if unity in ("Transform", "RectTransform", "MonoScript"):
            return
        self.add_item("configured_owner_binding" if status == "resolved" else "unresolved_owner_binding",
                      "concrete_configured_variant" if status == "resolved" else "declared_configuration",
                      target, oid, path, source, original=source_original if source_original is not None else oid, unity=unity, script=script,
                      config={"source": oid, "field": precise, "pointer": pointer, "target": target},
                      extra={"jsonPointer": precise, "dependencyId": dep, "configurationContextItemId": context,
                             "bindingResolution": status, "observationOrigin": origin},
                      key=(source, oid, precise, path, "owner_binding", origin))

    def walk_detail(self, value, oid, source, script, unity, *, base="$", precise="", context=None, decoded=False):
        stack = [iter([(value, base, precise, False, 0, context)])]
        visited = 0
        while stack:
            try:
                node, path, jp, parent_list, depth, current_context = next(stack[-1])
            except StopIteration:
                stack.pop()
                continue
            visited += 1
            if visited > self.args.max_tree_nodes or depth > self.args.max_tree_depth:
                self.out.gap("detail_traversal_limit", source, oid, fatal=True,
                             action="Increase the explicit bound in a new output after reviewing this exact boundary; this detail closure is incomplete.",
                             fieldPath=path, jsonPointer=jp, visitedNodes=visited,
                             maxNodes=self.args.max_tree_nodes, maxDepth=self.args.max_tree_depth)
                break
            pointer = pptr(node)
            if pointer is not None:
                dep, target, status = self.pointer_dependency(oid, node, source, path,
                        origin="decoded_typed_resource_field" if decoded else "typed_resource_field",
                        extra={"jsonPointer": jp, "configurationContextItemId": current_context,
                               "embeddedJsonDecoded": decoded})
                self.binding_item(oid, target, status, path, source, node, dep, jp, current_context,
                                  "decoded_detail" if decoded else "detail")
                for rid, line, relation_source in self.db.execute("SELECT id,seq,source FROM audit_rel WHERE src=? AND field=? ORDER BY seq", (oid, path)):
                    self.dependency(dep, rid, "source_relation_observation", source, path, original=rid,
                                    resolution="provenance_link_not_configuration_edge",
                                    extra={"relationSourceLine": line, "relationSource": json.loads(relation_source),
                                           "jsonPointer": jp})
                continue
            selected = record_kind(node, path, parent_list, script)
            if selected and path != base:
                kind, nature = selected
                current_context = self.configure(oid, path, jp, node, kind, nature, source,
                                                  unity, node.get("scriptTypeName") or node.get("$type") or script,
                                                  decoded_pointer=jp if decoded else None)
            if isinstance(node, (dict, list)):
                stack.append(iter(self.children(node, path, jp, depth, current_context)))
        self.out.counts["detailTreeNodesVisited"] += visited

    def ingest_details(self):
        for source, row in self.rows("resource-details.jsonl"):
            if row is None:
                continue
            oid, tree = row.get("id"), row.get("tree")
            if not isinstance(oid, str) or not isinstance(tree, dict):
                self.out.gap("malformed_resource_detail", source, oid, fatal=True,
                             action="Provide an object tree with a full original resource object ID; preserve this malformed row.")
                self.add_item("unresolved_detail", "declared_configuration", oid, oid, "$", source,
                              original=oid, extra={"inputError": "malformed_resource_detail"})
                if isinstance(oid, str):
                    self.db.execute("INSERT INTO details VALUES(?,?,?,0)", (oid, source["rowSha256"], json.dumps(source)))
                continue
            fingerprint = value_hash(tree)
            meta = self.db.execute("SELECT unity,script,valid FROM inv WHERE id=? AND kind='resource_object' ORDER BY seq LIMIT 1", (oid,)).fetchone()
            valid, _, _ = self.check_identity({"id": oid, "kind": "resource_object", "evidence": row.get("evidence")}, source)
            if not meta or not meta[2] or not valid:
                self.out.gap("detail_owner_missing_or_invalid", source, oid, fatal=True,
                             action="Reconcile the detail against the exact original resource object identity; no neighboring object substitutes for it.")
                self.add_item("orphan_detail", "declared_configuration", oid, oid, "$", source,
                              original=oid, config=tree)
                self.db.execute("INSERT INTO details VALUES(?,?,?,0)", (oid, fingerprint, json.dumps(source)))
                continue
            unity, script, _ = meta
            self.db.execute("INSERT INTO details VALUES(?,?,?,1)", (oid, fingerprint, json.dumps(source)))
            if unity not in STRUCTURAL_TYPES:
                context = self.configure(oid, "$", "", tree, "configured_resource",
                    "concrete_configured_variant" if (script or unity in RENDER_TYPES) else "declared_configuration",
                    source, unity, script)
            else:
                context = None
                self.dependency(oid, oid, "structural_detail_observation", source, "$",
                                resolution="structural_object_not_mechanism",
                                extra={"configurationSha256": fingerprint})
            if unity == "MonoBehaviour" and not script:
                self.out.gap("component_script_identity_unresolved", source, oid,
                             action="Resolve the script's exact serialized-file/pathID identity and assembly type; do not infer subclass coverage.")
            self.walk_detail(tree, oid, source, script, unity, context=context)
            values = tree.get("_serializedStateValues")
            if values is not None:
                keys = tree.get("_serializedStateKeys")
                if not isinstance(values, list) or not isinstance(keys, list) or len(values) != len(keys):
                    self.out.gap("embedded_behavior_key_value_mismatch", source, oid, fatal=True,
                                 action="Recover the exact serializer key/value occurrence pairing before interpreting behavior configurations.")
                    continue
                for i, (key, encoded) in enumerate(zip(keys, values)):
                    path = "$._serializedStateValues[" + str(i) + "]:" + str(key)
                    jp = "/_serializedStateValues/" + str(i)
                    try:
                        if not isinstance(encoded, str) or not isinstance(key, str):
                            raise ValueError("untyped_embedded_record")
                        decoded = decode(encoded)
                    except (ValueError, TypeError, RecursionError):
                        self.out.gap("malformed_embedded_behavior", source, oid, fatal=True,
                                     action="Re-extract this exact FullInspector JSON entry; no neighboring behavior is coverage proof.",
                                     fieldPath=path, jsonPointer=jp)
                        continue
                    group = self.configure(oid, path, jp, decoded, "serialized_behavior_group",
                                           "declared_configuration", source, unity, script, decoded_pointer="")
                    if isinstance(decoded, dict) and record_kind(decoded, path, False, script):
                        kind, nature = record_kind(decoded, path, False, script)
                        self.configure(oid, path, jp, decoded, kind, nature, source, unity,
                                       decoded.get("$type") or decoded.get("scriptTypeName") or script,
                                       decoded_pointer="")
                    self.walk_detail(decoded, oid, source, script, unity, base=path, precise=jp,
                                     context=group, decoded=True)
                if tree.get("_objectReferences"):
                    self.out.gap("fullinspector_integer_object_binding_unproven", source, oid,
                                 action="Use serializer field-type metadata to bind encoded object indices; only typed PPtrs were resolved here.",
                                 fieldPath="$._objectReferences", referenceCount=len(tree["_objectReferences"]))
        self.db.commit()
        for oid, count, distinct in self.db.execute("SELECT id,count(*),count(DISTINCT fingerprint) FROM details GROUP BY id HAVING count(*)>1"):
            self.out.gap("duplicate_detail_identity", subject=oid, fatal=distinct > 1,
                         action="Inspect every detail source row; duplicates remain distinct observations and conflicting configurations invalidate identity.",
                         occurrenceCount=count, distinctConfigurations=distinct)
        for oid, unity, raw_source in self.db.execute("SELECT id,unity,source FROM inv WHERE kind='resource_object' AND NOT EXISTS(SELECT 1 FROM details WHERE details.id=inv.id AND valid=1)"):
            self.out.gap("resource_detail_missing" if unity in DETAIL_TYPES else "resource_detail_outside_original_scanner",
                         json.loads(raw_source), oid,
                         action="The structural resource identity and audit relationships are retained; obtain hash-verified typed metadata if this object's configured behavior is relevant.",
                         unityType=unity)

    def root(self, root_id, subject, source, field, kind):
        state, aliases = self.object_state(subject)
        root_occurrence = identity("root", root_id, subject, source, field, kind)
        row = {"recordType": "declared_root_occurrence", "id": root_occurrence,
               "originalInputId": root_id, "subjectId": subject, "source": source,
               "fieldPath": field, "kind": kind, "resolution": state,
               "provenanceAliases": aliases, "runtimeEntryPointProven": False}
        self.db.execute("INSERT INTO roots(id,subject,data) VALUES(?,?,?)", (root_occurrence, subject, json.dumps(row)))
        if state != "resolved":
            self.out.gap("declared_root_" + state, source, subject,
                         action="Resolve this exact declared root occurrence; duplicate labels or class ancestry cannot replace it.",
                         rootId=root_occurrence, fieldPath=field)

    def ingest_roots(self):
        for source, row in self.rows("enemy-boss-index.jsonl"):
            if row is None:
                continue
            rid = row.get("id")
            if not isinstance(rid, str):
                self.out.gap("enemy_index_schema_invalid", source, fatal=True,
                             action="Retain an original stable ID for every enemy/boss index occurrence.")
                continue
            owner = row.get("actor") if isinstance(row.get("actor"), str) else row.get("databaseEntry")
            self.add_item("enemy_boss_index_occurrence", "declared_configuration", owner, owner,
                          "$", source, original=rid, script="EnemyDatabase",
                          extra={"originalIndexState": row.get("state"), "isBossCandidate": row.get("isBossCandidate"),
                                 "runtimeEntryPointProven": False})
            for field in ("actor", "databaseEntry", "gameObjects", "components", "behaviorVariants"):
                value = row.get(field)
                entries = enumerate(value) if isinstance(value, list) else [(None, value)]
                for i, target in entries:
                    if target is None:
                        continue
                    path = "$." + field + ("[" + str(i) + "]" if i is not None else "")
                    if not isinstance(target, str):
                        self.out.gap("enemy_index_reference_not_identity", source, rid,
                                     action="Recover a full stable resource identity for this index field; no name-only join is performed.",
                                     fieldPath=path)
                        continue
                    self.root(rid, target, source, path, "enemy_boss_index_declared")
        for oid, script, unity, raw_source in self.db.execute("SELECT id,script,unity,source FROM inv WHERE kind='resource_object' ORDER BY seq"):
            if script in ROOT_CLASSES or unity == "AssetBundle":
                self.root(oid, oid, json.loads(raw_source), "$", "database_or_asset_export_declared")
        self.db.commit()

    def traverse(self):
        for root_id, subject, raw in self.db.execute("SELECT id,subject,data FROM roots ORDER BY seq"):
            row = json.loads(raw)
            if row["resolution"] == "resolved":
                self.db.execute("INSERT OR IGNORE INTO reach(vertex,root,depth,via) VALUES(?,?,0,NULL)", (subject, root_id))
            chosen = self.db.execute("SELECT root FROM reach WHERE vertex=?", (subject,)).fetchone()
            row["firstWitnessRootId"] = chosen[0] if chosen else None
            row["duplicateOrAliasRoot"] = bool(chosen and chosen[0] != root_id)
            self.out.emit("roots", row)
        node_count = self.db.execute("SELECT count(*) FROM reach").fetchone()[0]
        edges_seen, last, stopped, depth_boundaries = 0, 0, False, 0
        if node_count > self.args.max_reachable_nodes:
            stopped = True
        while not stopped:
            batch = self.db.execute("SELECT seq,vertex,root,depth FROM reach WHERE seq>? ORDER BY seq LIMIT 128", (last,)).fetchall()
            if not batch:
                break
            for seq, vertex, root, depth in batch:
                last = seq
                for target, dep in self.db.execute("SELECT dst,dependency FROM edges WHERE src=? ORDER BY seq", (vertex,)):
                    if edges_seen >= self.args.max_traversal_edges:
                        stopped = True
                        self.db.execute("INSERT INTO frontier(vertex,reason,dependency) VALUES(?,?,?)", (target, "edge_budget", dep))
                        break
                    edges_seen += 1
                    found = self.db.execute("SELECT 1 FROM reach WHERE vertex=?", (target,)).fetchone()
                    if found:
                        self.out.counts["traversalRevisitedEdgeOccurrences"] += 1
                        continue
                    if depth >= self.args.max_reach_depth:
                        depth_boundaries += 1
                        self.db.execute("INSERT INTO frontier(vertex,reason,dependency) VALUES(?,?,?)", (target, "depth_budget", dep))
                        continue
                    if node_count >= self.args.max_reachable_nodes:
                        stopped = True
                        self.db.execute("INSERT INTO frontier(vertex,reason,dependency) VALUES(?,?,?)", (target, "node_budget", dep))
                        break
                    self.db.execute("INSERT INTO reach(vertex,root,depth,via) VALUES(?,?,?,?)", (target, root, depth + 1, dep))
                    node_count += 1
                if stopped:
                    break
                self.db.execute("UPDATE reach SET expanded=1 WHERE seq=?", (seq,))
        pending = self.db.execute("SELECT count(*) FROM reach WHERE expanded=0").fetchone()[0]
        if stopped or depth_boundaries:
            self.out.gap("reference_closure_traversal_bounded", fatal=True,
                         action="Inspect every retained frontier and rerun with reviewed larger bounds in a fresh output; do not call this closure complete.",
                         indexedPendingVertices=pending, depthBoundaryOccurrences=depth_boundaries,
                         visitedVertices=node_count, visitedEdgeOccurrences=edges_seen)
        for vertex, reason, dep in self.db.execute("SELECT vertex,reason,dependency FROM frontier ORDER BY seq"):
            self.out.emit("frontier", {"recordType": "closure_boundary", "vertexId": vertex, "reason": reason, "dependencyId": dep})
        for vertex, root, depth, via, expanded in self.db.execute("SELECT vertex,root,depth,via,expanded FROM reach ORDER BY seq"):
            row = {"recordType": "serialized_reference_witness", "vertexId": vertex, "firstWitnessRootId": root,
                   "depth": depth, "viaDependencyId": via, "expanded": bool(expanded),
                   "runtimeReachabilityProven": False, "allRootPathsEnumerated": False}
            self.out.emit("reachability", row)
            if not expanded:
                self.out.emit("frontier", {"recordType": "closure_boundary", "vertexId": vertex,
                              "reason": "unexpanded_vertex", "firstWitnessRootId": root})
        self.traversal.update({"indexedVerticesVisited": node_count, "indexedEdgeOccurrencesVisited": edges_seen,
            "duplicateCycleOrAliasRevisits": self.out.counts["traversalRevisitedEdgeOccurrences"],
            "indexedFrontierVertices": pending, "depthBoundaryOccurrences": depth_boundaries,
            "completeForAdmittedEdges": not stopped and not depth_boundaries,
            "completeForAllReferences": False, "globalDenominatorFinal": False,
            "bounds": {"nodes": self.args.max_reachable_nodes, "edges": self.args.max_traversal_edges,
                       "depth": self.args.max_reach_depth}})
        self.db.commit()

    def emit_items(self):
        for data, subject, owner in self.db.execute("SELECT data,subject,owner FROM items ORDER BY seq"):
            row = json.loads(data)
            reach = self.db.execute("SELECT root,depth,via FROM reach WHERE vertex=?", (subject,)).fetchone()
            role, vertex = ("subject", subject) if reach else (None, None)
            if reach is None and owner != subject:
                reach = self.db.execute("SELECT root,depth,via FROM reach WHERE vertex=?", (owner,)).fetchone()
                if reach:
                    role, vertex = "owner", owner
            self.witness_roles[role or "unproven"] += 1
            row["reachability"] = {"state": "serialized_union_witness" if reach else "unproven",
                                   "firstWitnessRootId": reach[0] if reach else None,
                                   "depth": reach[1] if reach else None,
                                   "witnessRole": role, "witnessVertexId": vertex,
                                   "configurationOccurrenceReachabilityProven": False,
                                   "runtimeReachabilityProven": False,
                                   "scope": "union_not_per_root_or_runtime_path"}
            self.out.emit("items", row)
        for domain, nature, count in self.db.execute("SELECT domain,nature,count(*) FROM items GROUP BY domain,nature ORDER BY domain,nature"):
            self.out.emit("statistics", {"recordType": "exact_domain_nature_count", "domainHint": domain,
                          "nature": nature, "count": count, "visibleMechanismConfirmed": False})
        for role, count in sorted(self.witness_roles.items()):
            self.out.emit("statistics", {"recordType": "exact_item_witness_role_count", "witnessRole": role,
                          "count": count, "runtimeReachabilityProven": False})
        for kind, count in sorted(self.inventory_kinds.items()):
            self.out.emit("statistics", {"recordType": "exact_raw_inventory_kind_count", "kind": kind, "count": count})
        for script, unity, count in self.db.execute("SELECT script,unity,count(*) FROM inv WHERE kind='resource_object' GROUP BY script,unity ORDER BY script,unity"):
            self.out.emit("statistics", {"recordType": "resource_type_occurrence_count", "configuredType": script or None,
                          "unityType": unity, "count": count, "classificationIsCoverageProof": False})
        self.out.counts["resourceInventoryOccurrences"] = self.db.execute("SELECT count(*) FROM inv").fetchone()[0]
        self.out.counts["originalResourceObjectOccurrences"] = self.db.execute("SELECT count(*) FROM inv WHERE kind='resource_object'").fetchone()[0]
        self.out.counts["originalResourceFileOccurrences"] = self.db.execute("SELECT count(*) FROM inv WHERE kind='resource_file'").fetchone()[0]
        self.out.counts["auditResourceRelationOccurrences"] = self.db.execute("SELECT count(*) FROM audit_rel").fetchone()[0]
        self.out.counts["declaredRootOccurrences"] = self.db.execute("SELECT count(*) FROM roots").fetchone()[0]
        self.out.counts["admittedGraphEdgeOccurrences"] = self.db.execute("SELECT count(*) FROM edges").fetchone()[0]
        self.out.counts["newDetailConfigurationOccurrences"] = self.detail_config_count

    def close(self):
        self.db.close()
        self.path.unlink()  # Our disposable index only; never an audit/CodeGraph database.
