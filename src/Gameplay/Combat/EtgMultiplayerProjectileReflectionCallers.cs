using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NativeReflectionCallerScope
        {
            public EtgMultiplayerPlugin plugin;
            public NativeReflectionCallerScope parent;
            public readonly HashSet<NativeReflectionCall> calls = new HashSet<NativeReflectionCall>();
            public NativeReflectionInvocation tailInvocation;
            public object lifetime;
            public Guid session, incarnation, branch;
            public uint epoch, binding;
            public int floor;
            public bool completed, failed;
            // On a client the scope brackets a parent caller that must not run
            // until the host has authorized the reflection inside it. The scope
            // therefore owns the deferred invocation: the original entry with
            // its real arguments is kept here and replayed once, inside the
            // granted window, so ReflectBullet and the complete synchronous
            // tail after it run together under one authorization.
            public bool clientDeferred;
            public NativeReflectionDeferredCall deferred;
            // The entry was left early at an unauthorized reflection and its
            // authorization is still in flight. The scope must survive until the
            // single authorized replay has run, so its finalizer neither retires
            // it nor commits anything.
            public bool aborted;
            // True for the one parent entry that keeps its own body in this call
            // stack: `PassiveReflectItem.ReflectBulletsInRange` returns the number of
            // reflections that really executed, and real callers consume that value
            // here (Gun.Update pops it, Gun.ShootSingleProjectile keeps it in a
            // local), so deferring the body would hand them zero and no later
            // network result could put the value back into a stack that already
            // returned.
            // Its tail after the inner ReflectBullet is real and is NOT harmless.
            // Inside the loop the shipped IL does: num++ (IL_00B4..00B7), the
            // applyPostprocess test (IL_00B8), SpawnManager.get_PoolManager
            // (IL_00CA), SpawnPool.Remove(transform) (IL_00D6) and
            // PlayerController.CustomPostProcessProjectile (IL_00E8), all before the
            // loop increment at IL_00ED. An unauthorized projectile must therefore
            // skip exactly that tail, which is why this entry carries its own
            // call-site gate (ProjectileReflectionTailAllowed) instead of being
            // excused by a claim that no tail exists.
            public bool immediate;
            public bool replayed;
        }

        // Control-flow signal, not an error. It leaves a client parent entry at
        // the exact point where an unauthorized ReflectBullet sits, so none of
        // the entry's synchronous tail runs against a host projection. The
        // enclosing caller's own finalizer swallows it, so the game only ever
        // sees a normal return and the failure bookkeeping never counts it.
        private sealed class ClientReflectionAbort : ApplicationException
        {
        }

        // One deferred client parent entry. The real arguments are kept by
        // reference (never copied field by field) so the replay runs the very
        // same objects the game handed the original call.
        private sealed class NativeReflectionDeferredCall
        {
            public EtgMultiplayerPlugin plugin;
            public MethodBase method;
            public object instance;
            public object[] arguments;
            public NativeReflectionCallerScope scope;
            public uint id;
            public bool replayed;
            // Which projectiles already used their one replay of this parent entry.
            // Several projectiles can share one entry, so the once-only guard cannot
            // live on the record alone: it is claimed per projectile, which lets a
            // sibling still take its own single replay while a repeat grant for the
            // same projectile can never re-run the entry again.
            public readonly List<object> replayedProjectiles = new List<object>();

            public bool ClaimReplay(object projectile)
            {
                if (projectile == null) return false;
                foreach (object seen in replayedProjectiles)
                {
                    if (ReferenceEquals(seen, projectile)) return false;
                }
                replayedProjectiles.Add(projectile);
                return true;
            }

            // The replayed entry reaches this prefix again, because Harmony patches
            // the real method rather than the deferred record. Only the first entry
            // that matches this record's method, instance and argument objects may
            // re-bind the authorized scope; every other entry -- a nested contact
            // from inside the replayed body, a different instance, a different
            // entry point or a different projectile -- must keep its native path.
            public bool bound;
            // Set only where the entry was really suppressed before its body ran.
            // That is the fact the granted execution branches on: an entry that got
            // as far as its reflection and only then unwound has already run its
            // front half, so replaying it whole would run that half twice.
            public bool wholeEntry;
            // The entry was deferred whole because it was aimed at a host
            // projection, and its authorization is still in flight. Only a waiting
            // record keeps its scope alive; a plain local record does not.
            public bool waiting;
            // The guard field the contact was accepted under, and its value at that
            // moment. The replay puts it back so a changed animation state cannot
            // drop an entry the host already authorized.
            public object animator;
            public object owner;
            public object projectile;
            public bool authorized;
        }

        private sealed class ReflectionCallerStackCore
        {
            private NativeReflectionCallerScope nativeReflectionCaller;
            public NativeReflectionCallerScope Current { get { return nativeReflectionCaller; } }

            public NativeReflectionCallerScope BeginCaller(EtgMultiplayerPlugin plugin, bool client)
            {
                NativeReflectionCallerScope scope = new NativeReflectionCallerScope {
                    plugin = plugin, lifetime = plugin.projectileReflectionLifetime,
                    parent = plugin.NativeReflectionCallerCurrent(nativeReflectionCaller) ? nativeReflectionCaller : null,
                    clientDeferred = client,
                    session = plugin.wireSessionId, epoch = plugin.sessionEpoch,
                    floor = client ? plugin.myFloor : plugin.hostFloorCounter,
                    binding = plugin.LocalOriginBinding(), incarnation = plugin.EnsureLocalIncarnation(),
                    branch = plugin.CurrentBranchId()
                };
                nativeReflectionCaller = scope;
                return scope;
            }

            public void BindReplay(NativeReflectionDeferredCall replay)
            {
                nativeReflectionCaller = replay.scope;
            }

            public void EndCaller(NativeReflectionCallerScope scope)
            {
                if (ReferenceEquals(nativeReflectionCaller, scope)) nativeReflectionCaller = scope.parent;
            }

            public void RestoreAfterReplay(NativeReflectionCallerScope previous)
            {
                nativeReflectionCaller = previous;
            }

            public void Clear()
            {
                nativeReflectionCaller = null;
            }
        }

        private readonly ReflectionCallerStackCore reflectionCallerStack = new ReflectionCallerStackCore();
        private NativeReflectionCallerScope nativeReflectionCaller { get { return reflectionCallerStack.Current; } }

        private void InstallProjectileReflectionCallerHooks(Harmony harmony)
        {
            Type[] collision = { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                typeof(SpeculativeRigidbody), typeof(PixelCollider) };
            PatchProjectileReflectionCaller(harmony, typeof(PassiveReflectItem), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(PassiveReflectItem), "ReflectBulletsInRange",
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(GameActor), typeof(float),
                    typeof(float), typeof(float), typeof(bool) });
            PatchProjectileReflectionCaller(harmony, typeof(ActiveShieldItem), "PreventBulletCollisions", collision);
            PatchProjectileReflectionCaller(harmony, typeof(ReflectShieldPlayerItem), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(KnifeShieldEffect), "OnPreCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(AgunimReflectProjectile), "OnPreRigidbodyCollision", collision);
            PatchProjectileReflectionCaller(harmony, typeof(Gun), "HandleHeroSwordSlash",
                new Type[] { typeof(List<SpeculativeRigidbody>), typeof(Vector2), typeof(int) });
            PatchProjectileReflectionCaller(harmony, typeof(SilencerInstance), "DestroyBulletsInRange",
                new Type[] { typeof(Vector2), typeof(float), typeof(bool), typeof(bool), typeof(PlayerController),
                    typeof(bool), typeof(float?), typeof(bool), typeof(Action<Projectile>) });
            PatchProjectileReflectionGuardCallSite(harmony);
            PatchProjectileReflectionTailCallSite(harmony);
            PatchProjectileReflectionReflectTailCallSite(harmony);
        }

        // The same gate, wired to the contact entry's *own* reflection site instead of
        // the range entry's. `PassiveReflectItem.OnPreCollision` reflects at exactly one
        // instruction; everything after it -- the ammo gift, the deflection sound, the
        // rigidbody move, the reinitialise and the collision skip -- is that
        // invocation's tail. It must not land while this invocation's reflection has not
        // been authorized, and it must land exactly once when it has. The gate is asked
        // through a call, so the answer is read from this invocation's own record at the
        // moment its tail runs; nothing is decided up front and nothing is cached.
        private static void PatchProjectileReflectionReflectTailCallSite(Harmony harmony)
        {
            Type[] collision = { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                typeof(SpeculativeRigidbody), typeof(PixelCollider) };
            MethodInfo method = AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "OnPreCollision", collision);
            if (method == null)
            {
                throw new MissingMethodException("PassiveReflectItem.OnPreCollision is missing its contact entry.");
            }
            MethodInfo transpiler = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ProjectileReflectionReflectTailTranspiler");
            if (transpiler == null)
            {
                throw new MissingMethodException("ProjectileReflectionReflectTailTranspiler");
            }
            harmony.Patch(method, null, null, new HarmonyMethod(transpiler) { priority = Priority.Last });
        }

        private static IEnumerable<CodeInstruction> ProjectileReflectionReflectTailTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase original,
            System.Reflection.Emit.ILGenerator generator)
        {
            List<CodeInstruction> input = new List<CodeInstruction>(instructions);
            MethodInfo allowed = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ProjectileReflectionTailAllowed");
            if (allowed == null) throw new MissingMethodException("ProjectileReflectionTailAllowed");
            int reflectIndex = -1;
            int reflectCount = 0;
            for (int i = 0; i < input.Count; i++)
            {
                MethodInfo called = input[i].operand as MethodInfo;
                if (called == null || called.DeclaringType != typeof(PassiveReflectItem)) continue;
                if (called.Name != "ReflectBullet") continue;
                reflectCount++;
                reflectIndex = i;
            }
            // The contract, checked rather than assumed. A method that reflects must do
            // it at exactly one instruction, and it must have an exit after that
            // instruction for the gate to branch to. Returning the body unchanged here
            // would leave the hook installed and silently ungated -- it would look
            // wired up while deciding nothing -- so an unmet contract is a failure, not
            // a skip.
            if (reflectCount != 1)
            {
                throw new InvalidOperationException(
                    "PassiveReflectItem.OnPreCollision no longer holds exactly one reflection call site.");
            }
            int exit = -1;
            for (int i = reflectIndex + 1; i < input.Count; i++)
            {
                if (input[i].opcode == System.Reflection.Emit.OpCodes.Ret) { exit = i; break; }
            }
            if (exit < 0)
            {
                throw new InvalidOperationException(
                    "PassiveReflectItem.OnPreCollision holds no exit after its reflection call site.");
            }
            System.Reflection.Emit.Label tail = generator.DefineLabel();
            input[exit].labels.Add(tail);
            List<CodeInstruction> output = new List<CodeInstruction>();
            for (int i = 0; i < input.Count; i++)
            {
                output.Add(input[i]);
                if (i != reflectIndex) continue;
                output.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Call, allowed));
                output.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Brfalse, tail));
            }
            return output;
        }

        // The guard's second question, answered at the entry's own call site. The
        // adaptation is a transpiler on `PassiveReflectItem.OnPreCollision` alone:
        // the entry reaches `tk2dSpriteAnimator.QueryInvulnerabilityFrame` at
        // exactly one instruction, and only that instruction is rewritten. No other
        // caller of the animator anywhere in the game is patched, so no unrelated
        // query can ever see a substituted answer.
        private static void PatchProjectileReflectionGuardCallSite(Harmony harmony)
        {
            MethodInfo method = AccessTools.DeclaredMethod(typeof(PassiveReflectItem), "OnPreCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (method == null)
                throw new MissingMethodException(typeof(PassiveReflectItem).FullName, "OnPreCollision");
            // The transpiler is a private static, so it has to be looked up with
            // non-public binding: a plain GetMethod would hand Harmony a null and the
            // call site would silently never be rewritten.
            MethodInfo transpiler = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ProjectileReflectionGuardTranspiler");
            if (transpiler == null)
                throw new MissingMethodException(typeof(EtgMultiplayerPlugin).FullName,
                    "ProjectileReflectionGuardTranspiler");
            harmony.Patch(method,
                transpiler: new HarmonyMethod(transpiler) { priority = Priority.Last });
        }

        // Rewrites the single guard call site to a helper that answers from the
        // authorized context when -- and only when -- this exact deferred call is
        // replaying, and otherwise forwards to the shipped method unchanged.
        private static IEnumerable<CodeInstruction> ProjectileReflectionGuardTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            List<CodeInstruction> output = new List<CodeInstruction>(instructions);
            if (__originalMethod == null
                || __originalMethod.DeclaringType != typeof(PassiveReflectItem)
                || __originalMethod.Name != "OnPreCollision") return output;
            MethodInfo replacement = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ClientReflectionGuardFrame", new Type[] { typeof(object) });
            if (replacement == null) return output;
            int rewritten = 0;
            for (int i = 0; i < output.Count; i++)
            {
                CodeInstruction instruction = output[i];
                if (instruction.opcode != System.Reflection.Emit.OpCodes.Callvirt
                    && instruction.opcode != System.Reflection.Emit.OpCodes.Call) continue;
                // Matched by the shape of the shipped call itself -- the animator's
                // no-argument bool query -- so the adaptation names no game type and
                // can only ever rewrite that one call.
                MethodInfo called = instruction.operand as MethodInfo;
                if (called == null || called.Name != "QueryInvulnerabilityFrame"
                    || called.ReturnType != typeof(bool)
                    || called.GetParameters().Length != 0) continue;
                // The real declaring type, not merely any same-named zero-argument
                // bool method: `tk2dSpriteAnimator` lives in the global namespace,
                // and only its own query is the guard call the IL was read from.
                Type declaring = called.DeclaringType;
                if (declaring == null || declaring.Name != "tk2dSpriteAnimator"
                    || !string.IsNullOrEmpty(declaring.Namespace)) continue;
                instruction.opcode = System.Reflection.Emit.OpCodes.Call;
                instruction.operand = replacement;
                rewritten++;
            }
            // The entry is only adapted while it still has exactly the one guard
            // call the IL was read from. A second one would mean the shipped method
            // changed under us and the substitution is no longer a local adaptation.
            if (rewritten != 1)
                throw new InvalidOperationException(
                    "PassiveReflectItem.OnPreCollision no longer holds exactly one guard call site.");
            return output;
        }

        // The tail gate for the one entry that keeps its body in this call stack.
        // `ReflectBulletsInRange` runs its loop for real, so a refused projectile has
        // to skip the tail that belongs to its own reflection: num++ (IL_00B4..00B7),
        // the applyPostprocess test (IL_00B8), SpawnManager.get_PoolManager
        // (IL_00CA), SpawnPool.Remove(transform) (IL_00D6) and
        // PlayerController.CustomPostProcessProjectile (IL_00E8). The branch is
        // inserted immediately after the inner ReflectBullet call and jumps to the
        // loop increment at IL_00ED, so the remaining candidates are still enumerated
        // and still decide for themselves -- one refusal never swallows the batch.
        private static void PatchProjectileReflectionTailCallSite(Harmony harmony)
        {
            MethodInfo transpiler = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ProjectileReflectionTailTranspiler");
            if (transpiler == null)
                throw new MissingMethodException(typeof(EtgMultiplayerPlugin).FullName,
                    "ProjectileReflectionTailTranspiler");
            MethodInfo range = AccessTools.DeclaredMethod(typeof(PassiveReflectItem),
                "ReflectBulletsInRange");
            if (range == null)
                throw new MissingMethodException(typeof(PassiveReflectItem).FullName,
                    "ReflectBulletsInRange");
            harmony.Patch(range, transpiler: new HarmonyMethod(transpiler) { priority = Priority.Last });
            // Gun.HandleHeroSwordSlash is the second entry that reflects more than one
            // projectile per call, and it too writes a per-projectile field right after
            // the inner call. Its arc damage, its breakable damage and the caller's
            // alreadyHit list are NOT part of that per-projectile write: they stay on
            // the original synchronous path and run exactly once.
            MethodInfo sword = AccessTools.DeclaredMethod(typeof(Gun), "HandleHeroSwordSlash");
            if (sword == null)
                throw new MissingMethodException(typeof(Gun).FullName, "HandleHeroSwordSlash");
            harmony.Patch(sword, transpiler: new HarmonyMethod(transpiler) { priority = Priority.Last });
        }

        private static IEnumerable<CodeInstruction> ProjectileReflectionTailTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod,
            System.Reflection.Emit.ILGenerator generator)
        {
            List<CodeInstruction> output = new List<CodeInstruction>(instructions);
            if (__originalMethod == null) return output;
            // Which per-projectile write ends the tail, and on which type. Both
            // entries reflect several projectiles per call, so the tail that belongs
            // to one projectile has to be named exactly; nothing else in either body
            // is part of the grant.
            string tailName;
            Type tailType;
            bool rangeEntry;
            if (__originalMethod.DeclaringType == typeof(PassiveReflectItem)
                && __originalMethod.Name == "ReflectBulletsInRange")
            {
                tailName = "CustomPostProcessProjectile";
                tailType = typeof(PlayerController);
                rangeEntry = true;
            }
            else if (__originalMethod.DeclaringType == typeof(Gun)
                && __originalMethod.Name == "HandleHeroSwordSlash")
            {
                // Projectile.set_LastReflectedSlashId, written on the projectile this
                // iteration just reflected (IL_0136..IL_0139). The arc damage at
                // IL_0228 onward, the minor/major breakable damage and the caller's
                // alreadyHit write are outside this region and keep running once.
                tailName = "set_LastReflectedSlashId";
                tailType = typeof(Projectile);
                rangeEntry = false;
            }
            else return output;
            MethodInfo allowed = AccessTools.DeclaredMethod(typeof(EtgMultiplayerPlugin),
                "ProjectileReflectionTailAllowed");
            if (allowed == null) return output;
            // The tail ends where the shipped IL leaves it: the instruction right after
            // the anchor call. The branch target is anchored on that real call rather
            // than on a raw offset, so the adaptation names the shipped shape it was
            // read from.
            int reflectIndex = -1;
            int reflectCount = 0;
            int tailEndIndex = -1;
            bool anchorSeen = false;
            for (int i = 0; i < output.Count; i++)
            {
                CodeInstruction candidate = output[i];
                if (candidate.opcode != System.Reflection.Emit.OpCodes.Call
                    && candidate.opcode != System.Reflection.Emit.OpCodes.Callvirt) continue;
                MethodInfo called = candidate.operand as MethodInfo;
                if (called == null) continue;
                // Both anchors are matched by declaring type as well as name, and the
                // reflection itself must occur exactly once: picking the first
                // same-named call would adapt the wrong site on any other shape.
                if (called.Name == "ReflectBullet"
                    && called.DeclaringType == typeof(PassiveReflectItem))
                {
                    reflectCount++;
                    if (reflectIndex < 0) reflectIndex = i;
                    continue;
                }
                if (reflectIndex >= 0 && called.Name == tailName && called.DeclaringType == tailType)
                {
                    anchorSeen = true;
                    tailEndIndex = i + 1;
                    break;
                }
            }
            if (reflectCount != 1 || reflectIndex < 0)
                throw new InvalidOperationException(
                    __originalMethod.DeclaringType.Name + "." + __originalMethod.Name
                    + " no longer holds exactly one ReflectBullet call site.");
            if (!anchorSeen || tailEndIndex < 0 || tailEndIndex >= output.Count)
                throw new InvalidOperationException(
                    __originalMethod.DeclaringType.Name + "." + __originalMethod.Name
                    + " no longer holds its " + tailName + " tail.");
            // The region between the two anchors must still be the shipped tail the IL
            // was read from. A different body means the adaptation is no longer local.
            if (rangeEntry)
            {
                bool poolLookup = false, poolRemove = false, postprocess = false;
                for (int i = reflectIndex + 1; i < tailEndIndex; i++)
                {
                    MethodInfo step = output[i].operand as MethodInfo;
                    if (step == null) continue;
                    if (step.Name == "get_PoolManager") poolLookup = true;
                    else if (step.Name == "Remove") poolRemove = true;
                    else if (step.Name == "CustomPostProcessProjectile") postprocess = true;
                }
                if (!poolLookup || !poolRemove || !postprocess)
                    throw new InvalidOperationException(
                        "PassiveReflectItem.ReflectBulletsInRange no longer holds the shipped reflection tail.");
            }
            else
            {
                // The sword tail is exactly the write of the reflected projectile's
                // LastReflectedSlashId. Nothing else may sit in that region: a second
                // reflection or a different write would mean the region is not the one
                // the IL was read from, and gating it would deny real shipped work.
                bool slashWrite = false;
                for (int i = reflectIndex + 1; i < tailEndIndex; i++)
                {
                    MethodInfo step = output[i].operand as MethodInfo;
                    if (step == null) continue;
                    if (step.Name == "ReflectBullet") slashWrite = false;
                    else if (step.Name == "set_LastReflectedSlashId") slashWrite = true;
                }
                if (!slashWrite)
                    throw new InvalidOperationException(
                        "Gun.HandleHeroSwordSlash no longer holds the shipped LastReflectedSlashId tail.");
            }
            // The ReflectBullet call keeps its own labels. It may be a branch target
            // itself, and moving those labels onto the test would make every branch
            // that was meant to reach the reflection skip the reflection entirely.
            // The branch operand is a real Label attached to the instruction the tail
            // ends at -- never a CodeInstruction. Harmony's writer accepts only Label
            // (or a few primitive shapes) as a branch operand and otherwise takes the
            // "The operand is none of the supported types!" path.
            // The gate is inserted AFTER the range entry's own counting block, and it
            // branches only over the tail that follows. The shipped body counts what it
            // reflected into local 0 (IL_00B4 ldloc.0 / IL_00B5 ldc.i4.1 / IL_00B6 add /
            // IL_00B7 stloc.0) and returns that same local (IL_00FD ldloc.0 / IL_00FE
            // ret), so the count is the entry's return value and is not part of the tail.
            // Emitting the gate right after the reflection would jump over the whole
            // load/add/store and the entry would report a number its body never produced.
            // The block is matched as that exact shape, not as "any store": a different
            // store would be a different local and the count would not be the returned
            // one. No match is an explicit rejection, never a silent fallback.
            int gateIndex = reflectIndex + 1;
            if (rangeEntry)
            {
                bool counted = false;
                for (int i = reflectIndex + 1; i + 3 < tailEndIndex; i++)
                {
                    if (output[i].opcode != System.Reflection.Emit.OpCodes.Ldloc_0) continue;
                    if (output[i + 1].opcode != System.Reflection.Emit.OpCodes.Ldc_I4_1) continue;
                    if (output[i + 2].opcode != System.Reflection.Emit.OpCodes.Add) continue;
                    if (output[i + 3].opcode != System.Reflection.Emit.OpCodes.Stloc_0) continue;
                    gateIndex = i + 4;
                    counted = true;
                    break;
                }
                // Every ret in the entry has to hand back the counted local's value. The
                // shipped body loads that local straight into ret; a compiler may copy it
                // once into a temporary of its own and load that copy back for the ret.
                // A copy counts only when the temporary was written from the counted
                // local by the instruction right before it. If the temporary was written
                // again from anything else first, or the ret reads a constant or another
                // local, that ret does not return the count -- and because every ret is
                // checked, a ret the count path never reaches cannot be offered as
                // evidence either. Unknown shapes are refused rather than skipped.
                int retCount = 0;
                int countedRets = 0;
                for (int i = 1; i < output.Count; i++)
                {
                    if (output[i].opcode != System.Reflection.Emit.OpCodes.Ret) continue;
                    retCount++;
                    if (output[i - 1].opcode == System.Reflection.Emit.OpCodes.Ldloc_0)
                    {
                        countedRets++;
                        continue;
                    }
                    if (output[i - 1].opcode != System.Reflection.Emit.OpCodes.Ldloc_S) continue;
                    System.Reflection.Emit.LocalBuilder carried =
                        output[i - 1].operand as System.Reflection.Emit.LocalBuilder;
                    if (carried == null) continue;
                    for (int j = i - 2; j >= 1; j--)
                    {
                        if (output[j].opcode == System.Reflection.Emit.OpCodes.Stloc_S
                            && ReferenceEquals(output[j].operand as System.Reflection.Emit.LocalBuilder, carried))
                        {
                            // The value in that temporary is the count only when the
                            // counted local was loaded immediately before the store.
                            if (output[j - 1].opcode != System.Reflection.Emit.OpCodes.Ldloc_0) break;
                            // The copy is evidence only when the entry's real edges say the
                            // count actually reaches the ret through it. Two things are
                            // checked, both local to the return: the suffix between the copy
                            // and the load may carry only nops and unconditional branches
                            // that land on the load, and no conditional branch anywhere may
                            // reach the load or the copy by another route. A conditional
                            // branch can hop straight to the ret, and then the temporary
                            // holds whatever it held before. Unknown edges are refused
                            // instead of guessed, so no whole-function walk is needed.
                            System.Collections.Generic.Dictionary<System.Reflection.Emit.Label, int> marks =
                                new System.Collections.Generic.Dictionary<System.Reflection.Emit.Label, int>();
                            for (int k = 0; k < output.Count; k++)
                            {
                                foreach (System.Reflection.Emit.Label mark in output[k].labels) marks[mark] = k;
                            }
                            bool provable = true;
                            for (int k = j + 1; k < i - 1 && provable; k++)
                            {
                                if (output[k].opcode == System.Reflection.Emit.OpCodes.Nop) continue;
                                if (output[k].opcode == System.Reflection.Emit.OpCodes.Br
                                    || output[k].opcode == System.Reflection.Emit.OpCodes.Br_S)
                                {
                                    System.Reflection.Emit.Label hop = (System.Reflection.Emit.Label)output[k].operand;
                                    int dest;
                                    if (!marks.TryGetValue(hop, out dest) || dest != i - 1) provable = false;
                                    continue;
                                }
                                provable = false;
                            }
                            if (provable && j >= 2
                                && (output[j - 2].opcode == System.Reflection.Emit.OpCodes.Br
                                    || output[j - 2].opcode == System.Reflection.Emit.OpCodes.Br_S
                                    || output[j - 2].opcode == System.Reflection.Emit.OpCodes.Ret))
                            {
                                bool entered = false;
                                for (int k = 0; k < output.Count && !entered; k++)
                                {
                                    foreach (System.Reflection.Emit.Label mark in output[k].labels)
                                    {
                                        int dest;
                                        if (marks.TryGetValue(mark, out dest) && dest == j - 1) { entered = true; break; }
                                    }
                                }
                                if (!entered) provable = false;
                            }
                            for (int k = 0; k < output.Count && provable; k++)
                            {
                                System.Reflection.Emit.OpCode op = output[k].opcode;
                                bool conditional = op == System.Reflection.Emit.OpCodes.Brtrue
                                    || op == System.Reflection.Emit.OpCodes.Brtrue_S
                                    || op == System.Reflection.Emit.OpCodes.Brfalse
                                    || op == System.Reflection.Emit.OpCodes.Brfalse_S
                                    || op == System.Reflection.Emit.OpCodes.Beq
                                    || op == System.Reflection.Emit.OpCodes.Beq_S
                                    || op == System.Reflection.Emit.OpCodes.Bne_Un
                                    || op == System.Reflection.Emit.OpCodes.Bne_Un_S
                                    || op == System.Reflection.Emit.OpCodes.Bge
                                    || op == System.Reflection.Emit.OpCodes.Bge_S
                                    || op == System.Reflection.Emit.OpCodes.Bgt
                                    || op == System.Reflection.Emit.OpCodes.Bgt_S
                                    || op == System.Reflection.Emit.OpCodes.Ble
                                    || op == System.Reflection.Emit.OpCodes.Ble_S
                                    || op == System.Reflection.Emit.OpCodes.Blt
                                    || op == System.Reflection.Emit.OpCodes.Blt_S;
                                if (!conditional) continue;
                                System.Reflection.Emit.Label hop = (System.Reflection.Emit.Label)output[k].operand;
                                int dest;
                                if (!marks.TryGetValue(hop, out dest)) continue;
                                if (dest == i - 1 || dest == j - 1) provable = false;
                            }
                            if (provable) countedRets++;
                            break;
                        }
                        if (output[j].opcode == System.Reflection.Emit.OpCodes.Stloc_0)
                            break;
                    }
                }
                bool returnsCount = retCount > 0 && countedRets == retCount;
                if (!counted || !returnsCount)
                    throw new InvalidOperationException(
                        "PassiveReflectItem.ReflectBulletsInRange no longer counts what it reflected"
                        + " into the local it returns.");
            }
            CodeInstruction tailEnd = output[tailEndIndex];
            // A branch target has to be a label the writer can actually place. Harmony
            // hands the transpiler the method's own ILGenerator for exactly this, so the
            // label is defined by it instead of being constructed out of thin air --
            // a hand-made Label has no position and the branch would have nowhere to go.
            if (generator == null)
                throw new InvalidOperationException(
                    "The tail adaptation needs the method's own ILGenerator to place its branch target.");
            System.Reflection.Emit.Label tailLabel = generator.DefineLabel();
            tailEnd.labels.Add(tailLabel);
            // The counting block has already run by this point, so a refusal here skips
            // only the pool return and the player's post-process -- the two writes that
            // belong to this projectile's authority -- and the loop keeps enumerating.
            output.Insert(gateIndex,
                new CodeInstruction(System.Reflection.Emit.OpCodes.Call, allowed));
            output.Insert(gateIndex + 1,
                new CodeInstruction(System.Reflection.Emit.OpCodes.Brfalse, tailLabel));
            return output;
        }

        // Each reflection publishes to its own parent scope only after it returns.
        // Consuming that record cannot lend a sibling or nested invocation a tail.
        public static bool ProjectileReflectionTailAllowed()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            NativeReflectionCallerScope caller = plugin.nativeReflectionCaller;
            if (caller != null)
            {
                NativeReflectionInvocation invocation = caller.tailInvocation;
                caller.tailInvocation = null;
                return plugin.NativeReflectionCallerCurrent(caller) && invocation != null
                    && ReferenceEquals(invocation.caller, caller) && invocation.bodyCompleted;
            }
            // Preserve the refusal fallback for entries outside a live session scope.
            return !plugin.reflectionClientTailSkipLatch.TryConsumeSkip();
        }

        // Answers the guard's second question. The context is bound to the exact
        // deferred call that is replaying right now: the same record object, the
        // same caller scope, the entry instance the record was taken from, and the
        // animator that entry's owner actually carries. A reentrant call, a
        // different entry, a different animator, or no replay at all forwards to
        // the shipped method, so the window can never leak.
        private static bool ClientReflectionGuardFrame(object animator)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NativeReflectionDeferredCall replaying = plugin == null ? null : plugin.clientReflectionReplaying;
            if (replaying != null && replaying.authorized
                && ReferenceEquals(plugin.nativeReflectionCaller, replaying.scope)
                && ReferenceEquals(replaying.animator, animator)
                && replaying.instance != null && replaying.owner != null
                && replaying.projectile != null)
            {
                return true;
            }
            if (animator == null) return false;
            MethodInfo shipped = animator.GetType().GetMethod("QueryInvulnerabilityFrame",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                Type.EmptyTypes, null);
            if (shipped == null) return false;
            object answer = shipped.Invoke(animator, null);
            return answer is bool && (bool)answer;
        }

        private static void PatchProjectileReflectionCaller(Harmony harmony, Type type, string name,
            Type[] parameters)
        {
            MethodInfo method = AccessTools.DeclaredMethod(type, name, parameters);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            harmony.Patch(method,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerPrefix"))
                    { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerObserveFinalizer"))
                    { priority = Priority.First });
            harmony.Patch(method,
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileReflectionCallerFinalizer"))
                    { priority = Priority.Last });
        }

        // The replayed entry is the very method the game called, so the authorization
        // is bound to that method's identity and not merely to the MethodBase instance
        // the record happens to hold: declaring type, name, static-ness, return type
        // and every parameter type must match exactly. A different overload, a
        // different type with a same-named method or a generic instantiation can never
        // ride someone else's grant.
        private static bool SameReflectionMethod(MethodBase left, MethodBase right)
        {
            if (left == null || right == null) return false;
            if (ReferenceEquals(left, right)) return true;
            if (left.DeclaringType != right.DeclaringType) return false;
            if (left.Name != right.Name) return false;
            if (left.IsStatic != right.IsStatic) return false;
            if (left.ContainsGenericParameters != right.ContainsGenericParameters) return false;
            MethodInfo mine = left as MethodInfo;
            MethodInfo theirs = right as MethodInfo;
            if ((mine == null) != (theirs == null)) return false;
            if (mine != null && mine.ReturnType != theirs.ReturnType) return false;
            // Two instantiations of one generic method share name, declaring type,
            // return type and every parameter type whenever the signature does not
            // mention T -- and they are still different methods that must never
            // share a grant. The instantiation itself is compared, so a
            // `Foo<int>` can never be authorized by a record made for `Foo<string>`.
            if (mine != null)
            {
                if (mine.IsGenericMethod != theirs.IsGenericMethod) return false;
                if (mine.IsGenericMethod)
                {
                    Type[] mineArguments = mine.GetGenericArguments();
                    Type[] theirArguments = theirs.GetGenericArguments();
                    if (mineArguments.Length != theirArguments.Length) return false;
                    for (int index = 0; index < mineArguments.Length; index++)
                    {
                        if (mineArguments[index] != theirArguments[index]) return false;
                    }
                }
            }
            ParameterInfo[] mineParameters = left.GetParameters();
            ParameterInfo[] theirParameters = right.GetParameters();
            if (mineParameters.Length != theirParameters.Length) return false;
            for (int index = 0; index < mineParameters.Length; index++)
            {
                if (mineParameters[index].ParameterType != theirParameters[index].ParameterType) return false;
            }
            return true;
        }

        // The replayed entry carries the argument objects the game handed the original
        // call, but only reference arguments keep their identity: a value argument is
        // re-boxed on every call, so the same float arrives in a different box. Each
        // slot is judged by the parameter's own signature. A Nullable<T> needs its own
        // path, because the CLR boxes a valueless one to null and a valued one to the
        // underlying T -- so "no value" and "a value" are told apart first, and a value
        // must match the underlying type exactly. Reference parameters must still be
        // the very same object. A wrong value, a wrong type, a different instance and a
        // re-entry all fail this test and fall back to the ordinary native path.
        private static bool SameReflectionArguments(MethodBase method, object[] left, object[] right)
        {
            if (method == null || left == null || right == null || left.Length != right.Length) return false;
            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != left.Length) return false;
            for (int index = 0; index < left.Length; index++)
            {
                Type type = parameters[index].ParameterType;
                if (type != null && type.IsByRef) type = type.GetElementType();
                if (type == null) return false;
                Type nullable = Nullable.GetUnderlyingType(type);
                if (nullable != null)
                {
                    object mine = left[index];
                    object theirs = right[index];
                    if (mine == null || theirs == null)
                    {
                        // Two valueless Nullable<T> slots agree, but that says
                        // nothing about the remaining slots: the loop must keep
                        // checking them, because a later Silencer callback or bool
                        // argument still has to match. Only a genuine mismatch
                        // fails here.
                        if (mine != null || theirs != null) return false;
                        continue;
                    }
                    if (mine.GetType() != nullable || theirs.GetType() != nullable) return false;
                    if (!mine.Equals(theirs)) return false;
                    continue;
                }
                if (type.IsValueType)
                {
                    object mine = left[index];
                    object theirs = right[index];
                    if (mine == null || theirs == null) return false;
                    if (mine.GetType() != type || theirs.GetType() != type) return false;
                    if (!mine.Equals(theirs)) return false;
                    continue;
                }
                if (!ReferenceEquals(left[index], right[index])) return false;
            }
            return true;
        }

        public static bool ProjectileReflectionCallerPrefix(bool __runOriginal, ref object __state,
            object __instance, object[] __args, MethodBase __originalMethod)
        {
            __state = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (!__runOriginal || plugin == null || !plugin.sessionStarted
                || plugin.wireSessionId == Guid.Empty || plugin.sessionEpoch == 0
                || plugin.LocalOriginBinding() == 0u) return true;
            // #13: Blasphemy (HeroSwordDoesntBlank == false) destroys bullets rather than reflecting;
            // exit early so it never enters reflection tracking or queues.
            if (__originalMethod != null && __originalMethod.DeclaringType == typeof(Gun)
                && __originalMethod.Name == "HandleHeroSwordSlash")
            {
                Gun swordGun = __instance as Gun;
                if (swordGun != null && !swordGun.HeroSwordDoesntBlank) return true;
            }
            // The host keeps its execution-permit scope exactly as before. The
            // client opens the same bracket for a different reason: its parent
            // caller is about to run postprocessing around a ReflectBullet that
            // must not execute locally, and that boundary has to be known.
            bool client = plugin.IsClient;
            if (!client && (!plugin.hosting || plugin.hostFloorCounter <= 0
                || plugin.hostFloorCounter > ushort.MaxValue)) return true;
            // The replay of an authorized entry arrives here again, because Harmony
            // patches the real method and not the deferred record. It may only
            // re-bind the scope its grant was issued for, and only on the first
            // entry that matches that record's method, instance and argument
            // objects. A nested contact fired from inside the replayed body, a
            // different parent entry, a different instance and a different
            // projectile all fall through to an ordinary scope below and keep
            // their native path.
            if (client)
            {
                NativeReflectionDeferredCall replaying = plugin.clientReflectionReplaying;
                if (replaying != null && !replaying.bound
                    && SameReflectionMethod(replaying.method, __originalMethod)
                    && ReferenceEquals(replaying.instance, __instance)
                    && SameReflectionArguments(replaying.method, replaying.arguments, __args))
                {
                    replaying.bound = true;
                    plugin.reflectionCallerStack.BindReplay(replaying);
                    __state = replaying.scope;
                    return true;
                }
            }
            NativeReflectionCallerScope scope = plugin.reflectionCallerStack.BeginCaller(plugin, client);
            __state = scope;
            // From here the two halves differ, and only in what a scope means.
            // Host: a bracket; the body runs and the native prefix hands out the
            // execution permit.
            if (!client) return true;
            // Client callers retain their exact invocation on the scope. Only a
            // successfully queued request keeps it alive through its pending record;
            // a local entry or a refused enqueue leaves no waiting parent behind.
            // ReflectBulletsInRange is the one entry whose own body must run: it
            // returns the number of reflections that really executed, and real
            // callers consume that value in this same stack (Gun.Update pops it,
            // Gun.ShootSingleProjectile keeps it in a local), so deferring the body
            // would hand them zero and no later network result could put the value
            // back into a stack that already returned.
            // Its tail after the inner ReflectBullet is real and must not be denied:
            // num++ (IL_00B4..00B7), the applyPostprocess test (IL_00B8),
            // SpawnManager.get_PoolManager (IL_00CA), SpawnPool.Remove(transform)
            // (IL_00D6) and PlayerController.CustomPostProcessProjectile (IL_00E8)
            // all sit inside the loop before its increment at IL_00ED. An
            // unauthorized projectile has to skip exactly that tail and nothing
            // else, so this entry carries its own call-site branch
            // (ProjectileReflectionTailAllowed) instead of being excused by a claim
            // that no tail exists.
            // The inner ReflectBullet stays gated per projectile, so the body runs
            // in this call stack while every authority action -- that tail included
            // -- stays tied to its own grant.
            if (__originalMethod != null
                && ((__originalMethod.DeclaringType == typeof(PassiveReflectItem)
                        && __originalMethod.Name == "ReflectBulletsInRange")
                    || (__originalMethod.DeclaringType == typeof(Gun)
                        && __originalMethod.Name == "HandleHeroSwordSlash")
                    || (__originalMethod.DeclaringType == typeof(SilencerInstance)
                        && __originalMethod.Name == "DestroyBulletsInRange")))
            {
                // Every entry that reflects more than one projectile per call runs its
                // own body in this stack. One refusal must not swallow the siblings,
                // and the range entry's Int32 return is consumed by its caller before
                // this stack unwinds, so the body cannot be deferred and replayed.
                // Each inner reflection still has to earn its own grant: the per-
                // projectile writes that follow it are gated by the tail adaptation
                // (LastReflectedSlashId for the sword, the postprocess tail for the
                // range), while the entry's shared tail keeps running exactly once.
                // The body keeps running in this stack, but the parent invocation is
                // still recorded. A granted reflection has to be executed with the
                // real parent method and its full argument list, because the work
                // that follows the inner call depends on them -- the range's
                // applyPostprocess flag, the sword's slashId -- and the entry's return
                // value belongs to this stack. Keeping only the seven ReflectBullet
                // parameters would lose that tail outright, and ReflectBullet itself
                // is static: there is no instance to invent for it.
                scope.immediate = true;
                scope.deferred = plugin.RememberClientReflectionCaller(
                    scope, __originalMethod, __instance, __args);
                return true;
            }
            scope.deferred = plugin.RememberClientReflectionCaller(
                scope, __originalMethod, __instance, __args);
            // The one case where the body must not run at all: this exact call is
            // aimed at a host projection. It is deferred whole -- not probed and
            // then replayed, which would run everything before the reflection
            // twice -- and the request is built here, from the same arguments the
            // native method would have used. The contact is answered locally at
            // the same time, because this is the real contact.
            if (plugin.TryDeferProjectionEntry(scope, scope.deferred)) return false;
            return true;
        }

        public static Exception ProjectileReflectionCallerObserveFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionCallerScope scope = __state as NativeReflectionCallerScope;
            if (scope != null && scope.clientDeferred && __exception is ClientReflectionAbort)
            {
                // The entry was left exactly where the unauthorized reflection
                // sits and its authorization is still in flight. Swallowing the
                // signal is what keeps the game from ever seeing it: the original
                // method returns normally with none of its tail run, and the
                // failure bookkeeping below must not file it as an error.
                scope.aborted = true;
                return null;
            }
            // Remember failure before another finalizer can suppress the exception.
            if (scope != null) scope.failed |= __exception != null || !__runOriginal;
            return __exception;
        }

        public static Exception ProjectileReflectionCallerFinalizer(Exception __exception, object __state,
            bool __runOriginal)
        {
            NativeReflectionCallerScope scope = __state as NativeReflectionCallerScope;
            if (scope != null) scope.plugin.CompleteNativeReflectionCaller(scope, __exception, __runOriginal);
            return __exception;
        }

        private bool NativeReflectionCallerCurrent(NativeReflectionCallerScope scope)
        {
            return scope != null && !scope.completed && ReferenceEquals(scope.plugin, this)
                && ReferenceEquals(scope.lifetime, projectileReflectionLifetime)
                && sessionStarted && scope.session == wireSessionId && scope.epoch == sessionEpoch
                && scope.binding == LocalOriginBinding()
                && scope.incarnation == EnsureLocalIncarnation() && scope.branch == CurrentBranchId()
                && (scope.clientDeferred
                    ? IsClient && scope.floor == myFloor
                    : hosting && !IsClient && scope.floor == hostFloorCounter);
        }

        private void AttachNativeReflectionCaller(NativeReflectionCall call)
        {
            if (!NativeReflectionCallerCurrent(nativeReflectionCaller)) return;
            // A client scope never hands out an execution permit: the local
            // native body must not run against a host projection.
            if (nativeReflectionCaller.clientDeferred) return;
            call.caller = nativeReflectionCaller;
            nativeReflectionCaller.calls.Add(call);
            call.entry.pendingCaller = call;
        }

        private bool ContinueNativeReflectionCaller(HostProjectileReflection entry, out NativeReflectionCall call)
        {
            call = entry.pendingCaller;
            if (call == null || call.completed || call.nativeRunning || call.failed
                || !NativeReflectionCallerCurrent(nativeReflectionCaller)) return false;
            NativeReflectionCallerScope ancestor = nativeReflectionCaller;
            while (ancestor != null && !ReferenceEquals(ancestor, call.caller)) ancestor = ancestor.parent;
            if (ancestor == null) return false;
            // The caller still holds this execution permit. A later native call
            // is not recursion, but a single-invocation export would be incomplete.
            entry.invocation = null;
            call.nativeRunning = true;
            AttachNativeReflectionCaller(call);
            return true;
        }

        private void CompleteNativeReflectionCaller(NativeReflectionCallerScope scope, Exception exception,
            bool originalRan)
        {
            if (scope.completed) return;
            // Pending requests retain their parent scope. Immediate callers have
            // already run their shared work; each pending sibling still needs its
            // own granted reflection and tail before that scope can be released.
            if (scope.clientDeferred && !scope.replayed && scope.deferred != null
                && scope.deferred.waiting && !scope.deferred.replayed)
            {
                reflectionCallerStack.EndCaller(scope);
                if (IsClient) FlushReflectionTransportBatch(manualPeer, 4);
                return;
            }
            bool valid = NativeReflectionCallerCurrent(scope) && ReferenceEquals(nativeReflectionCaller, scope);
            reflectionCallerStack.EndCaller(scope);
            scope.completed = true;
            NativeReflectionCallerScope parent = valid && NativeReflectionCallerCurrent(scope.parent)
                ? scope.parent : null;
            foreach (NativeReflectionCall call in scope.calls)
            {
                if (call.completed) continue;
                call.failed |= !valid || scope.failed || exception != null || !originalRan || call.nativeRunning;
                if (parent != null)
                {
                    parent.calls.Add(call);
                    call.caller = parent;
                }
                else FinishProjectileReflection(call, !call.failed);
            }
            scope.calls.Clear();
        }

        // Keeps one client parent entry whole so it can be replayed after the
        // host authorizes the reflection inside it. Only real, resolvable
        // entries are kept: an entry the plugin cannot name cannot be replayed
        // faithfully, so a reflection inside it is refused rather than
        // half-executed.
        private NativeReflectionDeferredCall RememberClientReflectionCaller(NativeReflectionCallerScope scope,
            MethodBase method, object instance, object[] arguments)
        {
            if (scope == null || method == null || arguments == null
                || !NativeReflectionCallerCurrent(scope)) return null;
            NativeReflectionDeferredCall deferred = new NativeReflectionDeferredCall {
                plugin = this, method = method, instance = instance,
                arguments = (object[])arguments.Clone(), scope = scope };
            // The shipped guard re-reads live state -- the animation frame -- so
            // by the time the grant lands it can refuse an entry the host has
            // already authorized. What is replayed is the decision this contact
            // already made, so the guard field the entry itself consults is
            // snapshotted now and put back for the length of the replay. The
            // first gate is untouched: a deferral only ever becomes replayable
            // after a real grant, which requires the contact to have reached
            // the inner reflection in the first place.
            deferred.animator = ClientReflectionEntryAnimator(instance);
            deferred.owner = ClientReflectionEntryOwner(instance);
            // The contact's own third argument -- the rigidbody the entry took the
            // projectile from. Frozen with the contact so the guard adaptation is
            // bound to this contact's object, not to whatever is current later.
            deferred.projectile = arguments != null && arguments.Length > 2 ? arguments[2] : null;
            return deferred;
        }

        // The shipped guard asks two questions: the item's own `condition` field
        // (typed `PassiveReflectItem/Condition`, an enum whose only named member is
        // `WhileDodgeRolling = 0`) and, while that is zero, whether the player's
        // animator sits on an invulnerability frame. The first cannot be answered
        // for the replay without inventing an enum value the game never defines, so
        // the decision is re-established at the second question: the animator the
        // contact actually queried is recorded here, and only that animator, only
        // while this exact deferred call is replaying, reports the contact's answer.
        // Nothing about the player's state is written.
        private static object ClientReflectionEntryAnimator(object instance)
        {
            if (instance == null) return null;
            Type type = instance.GetType();
            if (type == null || type.Name != "PassiveReflectItem") return null;
            object owner = null;
            for (Type current = type; current != null && owner == null; current = current.BaseType)
            {
                FieldInfo field = current.GetField("m_player",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) owner = field.GetValue(instance);
            }
            if (owner == null) return null;
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            PropertyInfo property = owner.GetType().GetProperty("spriteAnimator", Any);
            if (property != null) return property.GetValue(owner, null);
            FieldInfo animatorField = owner.GetType().GetField("spriteAnimator", Any);
            return animatorField == null ? null : animatorField.GetValue(owner);
        }

        // The entry's own owner, read from the shipped `m_owner` field on its base
        // type. Recorded with the contact so the guard adaptation is bound to the
        // entry and owner that contact actually had, not to whatever is current.
        private static object ClientReflectionEntryOwner(object instance)
        {
            if (instance == null) return null;
            for (Type current = instance.GetType(); current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField("m_owner",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null) return field.GetValue(instance);
            }
            return null;
        }

        private long reflectionSnapshotsPublished, reflectionSnapshotsApplied, reflectionSnapshotsRejected;
        private long reflectionReplicaComponentsRestored, reflectionReplicaComponentsRejected;
        private sealed class ProjectileReflectionReplicasState
        {
            public long reflectionReplicaMotionRestored, reflectionReplicaMotionSkipped;
            // How often the adopted collision bits had to be put back after the world
            // layer rewrote the object from its own sample.
            public long reflectionReplicaAuthorityReasserted;
            public ulong reflectionSnapshotRevision;
            public readonly List<KeyValuePair<uint, ProjectileReflectionReplicaState>> pendingReflectionScratch =
                new List<KeyValuePair<uint, ProjectileReflectionReplicaState>>(ProjectileReflectionDeliveryChannel.Window);
        }

        private readonly ProjectileReflectionReplicasState projectileReflectionReplicasState = new ProjectileReflectionReplicasState();

        private readonly ProjectileReflectionReplicaFlow.Publication[] reflectionPublications =
            new ProjectileReflectionReplicaFlow.Publication[4];
        private readonly Dictionary<uint, HostProjectileReflection> reflectionSnapshotSources =
            new Dictionary<uint, HostProjectileReflection>();

        private void NoteReflectionSnapshot(HostProjectileReflection entry)
        {
            ProjectileReflectionReplicaFlow.Note(reflectionSnapshotSources,
                ref projectileReflectionReplicasState.reflectionSnapshotRevision, entry.id, entry);
        }

        private void RetireReflectionSnapshot(uint id)
        {
            ProjectileReflectionReplicaFlow.Retire(reflectionSnapshotSources, reflectionPublications, id);
        }

        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery channel,
            Dictionary<uint, ulong> published)
        {
            if (!hosting || IsClient) return;
            ProjectileReflectionReplicaFlow.Publish(new ReflectionReplicaAdapter(this), reflectionSnapshotSources,
                reflectionPublications, projectileReflectionReplicasState.reflectionSnapshotRevision,
                channel, published, ref reflectionSnapshotsPublished);
        }

        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer)
        {
            if (peer != null)
                ProjectileReflectionReplicaFlow.Drain(new ReflectionReplicaAdapter(this, peer), peer.pendingReflections,
                    projectileReflectionReplicasState.pendingReflectionScratch, ref reflectionSnapshotsRejected);
        }

        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer, ProjectileReflectionReplicaState snapshot)
        {
            if (ApplyProjectileReflectionSnapshot(snapshot, peer.delivery.Route, peer.delivery)) return true;
            return ProjectileReflectionReplicaFlow.Retain(peer.pendingReflections, snapshot, ref reflectionSnapshotsRejected);
        }

        partial void LeaseSnapshotChanged(NetworkProjectile state, ProjectileReflectionMessageDelivery channel);
        partial void LeaseReplicaMaterialized(NetworkProjectile state);

        private bool ApplyProjectileReflectionSnapshot(ProjectileReflectionReplicaState snapshot,
            ProjectileReflectionDeliveryRoute route, ProjectileReflectionMessageDelivery channel = null)
        {
            return ProjectileReflectionReplicaFlow.Apply(new ReflectionReplicaAdapter(this), snapshot,
                route, channel, ref reflectionSnapshotsRejected);
        }

        private void ApplyProjectileReflectionComponents(NetworkProjectile state)
        {
            ProjectileReflectionReplicaFlow.Replay(new ReflectionReplicaAdapter(this), state);
        }

        // A stack-only adapter: native references, private host entries, and per-peer
        // transport tables never change owner and the quiet paths allocate no delegates.
        private struct ReflectionReplicaAdapter : ProjectileReflectionReplicaFlow.ISource<HostProjectileReflection>,
            ProjectileReflectionReplicaFlow.IWorld
        {
            private readonly EtgMultiplayerPlugin owner;
            private readonly ReflectionTransportPeer peer;
            internal ReflectionReplicaAdapter(EtgMultiplayerPlugin owner, ReflectionTransportPeer peer = null)
            { this.owner = owner; this.peer = peer; }
            public ProjectileReflectionMessageDelivery Delivery { get { return peer.delivery; } }

            public bool TryRead(HostProjectileReflection entry, out ProjectileReflectionReplicaFlow.Source source)
            {
                source = default(ProjectileReflectionReplicaFlow.Source);
                if (!owner.HostReflectionCurrent(entry) || entry.pendingCaller != null
                    || entry.authority.Phase != ProjectileReflectionPhase.Stable
                    || entry.endpoint.ExecutionState != TxnState.Executed || !entry.endpoint.CanSimulate
                    || entry.applied == null || entry.applied.encoded == null) return false;
                source.id = entry.id;
                source.lease = entry.authority.CurrentLease;
                source.holder = entry.authority.Holder;
                source.worldSequence = entry.appliedWorldSequence;
                source.encoded = entry.applied.encoded;
                return true;
            }

            public bool Accepts(ProjectileReflectionReplicaState snapshot, ProjectileReflectionDeliveryRoute route)
            {
                return owner.IsClient && !owner.hosting && owner.sessionStarted && snapshot != null && route != null && route.IsValid
                    && route.WireSession == owner.wireSessionId && route.Floor == owner.myFloor
                    && route.Local.Slot == owner.mySlot && route.Local.ConnectionGeneration == owner.LocalOriginBinding()
                    && route.Remote.Slot == 0 && route.Remote.Incarnation == route.AuthorityIncarnation
                    && route.Contains(snapshot.Lease);
            }

            public bool Removed(uint id) { return owner.projectilesState.removedProjectileIds.Contains(id); }
            public bool TryFind(uint id, out NetworkProjectile state)
            {
                return owner.projectilesState.remoteProjectiles.TryGetValue(id, out state)
                    || owner.projectilesState.pendingProjectiles.TryGetValue(id, out state);
            }
            public bool HasPending(uint id, ulong version) { return owner.HasPendingClientReflectionFor(id, version); }
            public bool NewerSample(uint sequence, uint watermark) { return IsProjectileSampleNewer(sequence, watermark); }
            public bool BoundBody(NetworkProjectile state, Projectile projectile)
            {
                return ReflectionReplicaCurrent(state, projectile) && projectile.specRigidbody != null;
            }

            public void Adopt(NetworkProjectile state, ProjectileReflectionReplicaState snapshot, ProjectileReflectionMessageDelivery channel,
                ProjectileReflectionObservation observation, ProjectileReflectionAgunimState agunim)
            {
                state.reflection = snapshot;
                state.reflectionObservation = observation;
                state.reflectionAgunim = agunim;
                state.reflectionAppliedTo = null;
                state.reflectionComponentsRestored = false;
                state.reflectionMotionRestored = false;
                // Seed the native projection from the host-owned lease, not a fresh query.
                if (ProjectileReflectionReplicaFlow.RefreshHostLease(state, snapshot))
                {
                    state.reflectionLease = new ProjectileReflectionLeaseLookup(
                        snapshot.Lease.ProjectileId, 0UL, ProjectileReflectionLeaseStatus.Available,
                        snapshot.Lease, snapshot.Holder);
                    if (channel != null) state.reflectionLeaseChannel = channel;
                    state.reflectionLeaseProjectile = state.projectile;
                    state.reflectionLeaseAttemptAt = Time.unscaledTime;
                }
                // A non-host snapshot may also supersede a previously usable lease.
                owner.LeaseSnapshotChanged(state, channel);
                if (ProjectileReflectionReplicaFlow.SupersedesPrediction(this, state, snapshot))
                {
                    owner.AbortClientReflectionPrediction(state, "snapshot-superseded");
                    owner.TriggerClientReflectionRejectGrace();
                }
                // Authoritative reflection always governs player-collision allegiance even if a
                // faster 0x30 world sample arrived first.
                state.flags = (byte)((state.flags & ~2) | (observation.PlayerCollision ? 2 : 0));
                if (!IsProjectileSampleNewer(state.sequence, snapshot.WorldSequence))
                {
                    state.position = new Vector3(observation.X, observation.Y, observation.Z);
                    state.velocity = new Vector2(observation.VelocityX, observation.VelocityY);
                    state.damage = observation.Damage;
                    state.damageTypes = (CoreDamageTypes)observation.DamageTypes;
                    state.angle = observation.Angle;
                    state.scale = new Vector2(observation.ScaleX, observation.ScaleY);
                    if (observation.SpriteId >= 0)
                        state.spriteId = (ushort)Mathf.Clamp(observation.SpriteId, 0, ushort.MaxValue);
                    state.flags = (byte)((state.flags & (12 | 0x30 | 0x40)) | (observation.Black ? 1 : 0)
                        | (observation.PlayerCollision ? 2 : 0));
                    // The existing per-projectile 0x30 sequence gate rejects pre-reflection packets.
                    state.sequence = snapshot.WorldSequence;
                    state.lastPacket = Time.unscaledTime;
                    state.motion = new ProjectileMotionHistory();
                    state.motion.Add(state.position.x, state.position.y, state.position.z, state.lastPacket, state.sequence);
                }
                owner.reflectionSnapshotsApplied++;
                owner.ApplyProjectileVisual(state);
            }

            public void Reassert(NetworkProjectile state, Projectile projectile, ProjectileReflectionObservation observation)
            {
                ApplyReplicaCollisionFlags(state, projectile, observation);
                owner.projectileReflectionReplicasState.reflectionReplicaAuthorityReasserted++;
            }

            public void Materialize(NetworkProjectile state, Projectile projectile, ProjectileReflectionObservation observation,
                ProjectileReflectionAgunimState agunim)
            {
                owner.LeaseReplicaMaterialized(state);
                SpeculativeRigidbody body = projectile.specRigidbody;
                bool projectileEnabled = projectile.enabled, bodyEnabled = body.enabled;
                state.reflectionAppliedTo = projectile;
                state.reflectionMotionRestored = false;
                try
                {
                    projectile.enabled = false;
                    body.enabled = false;
                    // Recheck at materialization: newer world samples may have arrived while the prefab was unavailable.
                    if (!IsProjectileSampleNewer(state.sequence, state.reflection.WorldSequence))
                    {
                        projectile.Direction = new Vector2(observation.DirectionX, observation.DirectionY);
                        projectile.Speed = observation.Speed;
                        projectile.LastVelocity = new Vector2(observation.LastVelocityX, observation.LastVelocityY);
                        projectile.AdditionalScaleMultiplier = observation.AdditionalScale;
                        body.Velocity = new Vector2(observation.VelocityX, observation.VelocityY);
                        state.reflectionMotionRestored = true;
                        owner.projectileReflectionReplicasState.reflectionReplicaMotionRestored++;
                    }
                    else owner.projectileReflectionReplicasState.reflectionReplicaMotionSkipped++;
                    // Always restore Owner/Shooter and collision masks from the authoritative reflection
                    // snapshot even when a newer 0x30 position packet arrived first; otherwise high-speed
                    // multi-bounce shots (e.g. Agunim volley 3) leave Owner stuck as PlayerController.
                    GameActor resolvedOwner;
                    if (owner.TryResolveReflectionActor(observation.Owner, out resolvedOwner))
                        projectile.Owner = resolvedOwner;
                    else if (observation.Owner.Kind != ProjectileReflectionActorKind.Player
                        && projectile.Owner is PlayerController)
                        projectile.Owner = null;
                    SpeculativeRigidbody resolvedShooter;
                    if (owner.TryResolveReflectionShooter(observation.Shooter, out resolvedShooter))
                        projectile.Shooter = resolvedShooter;
                    else if (observation.Shooter.Kind != ProjectileReflectionActorKind.Player
                        && projectile.Owner == null)
                        projectile.Shooter = null;
                    ApplyReplicaCollisionFlags(state, projectile, observation);
                    projectile.UpdateCollisionMask();
                    state.reflectionComponentsRestored = ProjectileReflectionAgunimNative.TryRestoreStopped(projectile, agunim);
                    if (state.reflectionComponentsRestored) owner.reflectionReplicaComponentsRestored++;
                    else
                    {
                        owner.reflectionReplicaComponentsRejected++;
                        owner.LogBoth("Reflection replica component state rejected for world projectile " + state.id + ".");
                    }
                }
                finally
                {
                    // Replica Update remains gated by remoteProjectileIds; this is not a handoff.
                    if (ReflectionReplicaCurrent(state, projectile) && ReferenceEquals(projectile.specRigidbody, body))
                    {
                        projectile.enabled = projectileEnabled;
                        body.enabled = bodyEnabled;
                    }
                }
            }

            private bool ReflectionReplicaCurrent(NetworkProjectile state, Projectile projectile)
            {
                uint id;
                NetworkProjectile current;
                return owner.IsClient && !owner.hosting && projectile != null && ReferenceEquals(state.projectile, projectile)
                    && owner.projectilesState.remoteProjectileIds.TryGetValue(projectile, out id) && id == state.id
                    && owner.projectilesState.remoteProjectiles.TryGetValue(id, out current) && ReferenceEquals(current, state)
                    && !owner.NativeReflectionQuarantined(projectile);
            }

            private static void ApplyReplicaCollisionFlags(NetworkProjectile state, Projectile projectile,
                ProjectileReflectionObservation observation)
            {
                projectile.collidesWithPlayer = !state.reflectionPrediction.Predicting && observation.PlayerCollision;
                projectile.collidesWithEnemies = observation.EnemyCollision;
                projectile.collidesWithProjectiles = observation.ProjectileCollision;
                SetProjectileBlackBullet(projectile, observation.Black);
            }
        }
    }
}
