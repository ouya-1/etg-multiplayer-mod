using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HarmonyContractChecker
{
    private sealed class Issue
    {
        public string Severity;
        public string Category;
        public string Location;
        public string Message;
        public Site Registration;
    }

    private static readonly HashSet<string> SpecialHarmonyParams = new HashSet<string>(StringComparer.Ordinal)
    {
        "__instance", "__result", "__state", "__originalMethod", "__args", "__runOriginal", "__exception"
    };

    public static int Main(string[] args)
    {
        try { return Check(args); }
        catch (Exception e) { Console.Error.WriteLine("BLOCKED: " + e.Message); return 2; }
    }

    private static int Check(string[] args)
    {
        if (args.Length < 2 || args.Length>4 || (args.Length==4 && args[3]!="--pairs"))
        {
            Console.Error.WriteLine("Usage: HarmonyContractChecker.exe <ModDllPath> <ManagedDir> [BepInExCoreDir] [--pairs]");
            return 2;
        }

        string modDllPath = Path.GetFullPath(args[0]);
        string managedDir = Path.GetFullPath(args[1]);
        string bepInExCoreDir = args.Length >= 3 ? Path.GetFullPath(args[2]) : null;

        var resolver = new InputResolver(managedDir, bepInExCoreDir);
        var readerParams = new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = false };
        AssemblyDefinition modAsm = AssemblyDefinition.ReadAssembly(modDllPath, readerParams);
        resolver.Add(modAsm);
        foreach (var reference in modAsm.MainModule.AssemblyReferences) resolver.Resolve(reference);

        var issues = new List<Issue>();
        int checkedRefs = 0;
        int checkedAccessTools = 0;
        int checkedPatchPairs = 0;
        int unresolvedPatchSites = 0;

        // 1. Verify all external Type/Method/Field references in Mod DLL resolve against real Managed + BepInEx assemblies
        foreach (ModuleDefinition module in modAsm.Modules)
        {
            foreach (TypeReference tr in module.GetTypeReferences())
            {
                checkedRefs++;
                try
                {
                    if (tr.Resolve() == null)
                    {
                        issues.Add(new Issue
                        {
                            Severity = "ERROR",
                            Category = "MissingTypeRef",
                            Location = module.Name,
                            Message = "Unresolved type reference: " + tr.FullName
                        });
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "MissingTypeRef",
                        Location = module.Name,
                        Message = "Exception resolving type " + tr.FullName + ": " + ex.Message
                    });
                }
            }

            foreach (MemberReference mr in module.GetMemberReferences())
            {
                checkedRefs++;
                try
                {
                    MethodReference mref = mr as MethodReference;
                    FieldReference fref = mr as FieldReference;
                    if (mref != null)
                    {
                        if (mref.DeclaringType is ArrayType) continue;
                        if (mref.Resolve() == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "MissingMethodRef",
                                Location = module.Name,
                                Message = "Unresolved method reference: " + mref.FullName
                            });
                        }
                    }
                    else if (fref != null)
                    {
                        if (fref.Resolve() == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "MissingFieldRef",
                                Location = module.Name,
                                Message = "Unresolved field reference: " + fref.FullName
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new Issue
                    {
                        Severity = "ERROR",
                        Category = "MissingMemberRef",
                        Location = module.Name,
                        Message = "Exception resolving member " + mr.FullName + ": " + ex.Message
                    });
                }
            }
        }

        // 2. Scan all methods in Mod DLL for AccessTools.* string lookups and Harmony.Patch(...) calls
        var allModTypes = new List<TypeDefinition>();
        foreach (ModuleDefinition module in modAsm.Modules)
        {
            foreach (TypeDefinition t in module.Types)
                CollectTypes(t, allModTypes);
        }

        var flow = new Contracts(allModTypes, issues, resolver, args.Skip(3).Contains("--pairs"));
        foreach (TypeDefinition type in allModTypes)
        {
            foreach (MethodDefinition method in type.Methods)
            {
                if (!method.HasBody) continue;
                AnalyzeMethodBody(method, issues, ref checkedAccessTools);
                flow.Check(method, ref checkedPatchPairs, ref unresolvedPatchSites);
            }
        }

        flow.Finish();
        int rawErrors=issues.Count(i=>i.Severity=="ERROR"),rawSites=unresolvedPatchSites;
        var plugin=modAsm.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        if(modAsm.Name.Name=="EtgMultiplayerMod")
        {
            if(plugin==null)issues.Add(new Issue{Severity="ERROR",Category="MissingPatchSites",Location="module",Message="expected EtgMultiplayerPlugin"});
            else
            {
                new BaselineAudit().Apply(plugin,issues,flow);
                if(flow.SiteCount<1543)issues.Add(new Issue{Severity="ERROR",Category="MissingPatchSites",Location="module",Message="fewer direct Harmony.Patch calls than b57e37182 (1543): "+flow.SiteCount});
            }
        }
        Func<Issue,string> rawSite=i=>i.Location.Split(new[]{" <- "},StringSplitOptions.None)[0];
        var raw=issues.Where(i=>i.Category=="ContractUnresolved").Select(rawSite).Distinct().Count();
        if(raw!=rawSites)throw new InvalidDataException("Inconsistent raw patch-site accounting: "+raw+" vs "+rawSites);
        unresolvedPatchSites=issues.Where(i=>i.Severity=="ERROR" && i.Category=="ContractUnresolved").Select(rawSite).Distinct().Count();
        int exceptions=issues.Count(i=>i.Severity=="BASELINE");
        int errors = issues.Count(i => i.Severity == "ERROR");
        int warnings = issues.Count(i => i.Severity == "WARN");

        Console.WriteLine(string.Format(
            "SUMMARY: CheckedMemberRefs={0} CheckedAccessTools={1} CheckedPatchPairs={2} UnresolvedDynamicPatchSites={3} Errors={4} Warnings={5} AuditedBaselineExceptions={6} RawUnresolvedDynamicPatchSites={7} RawErrors={8}",
            checkedRefs, checkedAccessTools, checkedPatchPairs, unresolvedPatchSites, errors, warnings, exceptions, rawSites, rawErrors));
        foreach(var i in issues.Where(i=>i.Severity=="BASELINE"))
            Console.WriteLine("[AUDITED]["+i.Category+"] "+i.Location+" :: "+i.Message);

        foreach (Issue iss in issues.Where(i => i.Severity == "ERROR"))
        {
            Console.WriteLine(string.Format("[ERROR][{0}] {1} :: {2}", iss.Category, iss.Location, iss.Message));
        }
        foreach (Issue iss in issues.Where(i => i.Severity == "WARN").Take(50))
        {
            Console.WriteLine(string.Format("[WARN][{0}] {1} :: {2}", iss.Category, iss.Location, iss.Message));
        }

        return errors > 0 || warnings > 0 || unresolvedPatchSites > 0 ? 1 : 0;
    }

    // Reviewed at b57e37182 against the supplied Managed image. Exact records, not
    // a suppression for a whole installer, role, error class or count. The SHA seals
    // include all IL operands, locals and EH clauses of the indicated registrations
    // and their open-world providers. No expectations are learned from this run.
    private sealed class BaselineAudit
    {
        private const string P="EtgMultiplayer.EtgMultiplayerPlugin", H="HarmonyLib.Harmony", V="System.Void ", B="System.Boolean ", E="System.Exception ";
        private readonly Dictionary<string,string[]> rules=new Dictionary<string,string[]>(StringComparer.Ordinal);
        private readonly Dictionary<string,string> seals=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            {"InstallAllocMethodTimers","737B26999CDA5BD3233E5B7228332450E8E7303233297CE375341D6A4F60777B"},
            {"TryPatchTimer","94AC4078B38374EF37067EAF5BCEACB91936B2A79375DD2159B30719A61BF04C"},
            {"TryPatchNamed","2AC5C09830FC08458552ECC5AD02C2B29EB1828812513A96D2F5415018D1C4AD"},
            {"InstallProjectileReflectionCallerHooks","176C120A68F699909FA5B4D7346A9C3677D6BD6265508F1E98370D8F796A7131"},
            {"PatchProjectileReflectionCaller","B0D6DAE5A4DB1FD32221C08F44B3C76DE9D893791A0A296D530FB3A516BCFD36"},
            {"InstallPlayerMeshHooks","98EFD282BEDDC94963C82F13CDABE9F0FACE7C25C9B9BF5252379057FF07708E"}, // #3379: reviewed TrailController.Start prefix
            {"CollectConcreteBeamControllerTypes","59BF544CDA4A9A12174FED1009DE51802254752E0300D7B8DF846C8ED4A83B08"},
            {"InstallNpcMuncherCycleHooks","01731B6F057B10962C23506CB6904DD97A8956CF973F2D13F9788BACBB0CD4B8"},
            {"InstallNpcMuncherPersonalRewardHook","9490E2C60EF5B17DADA13F7697BA57ADDB30E25AA66F78E090CA8C44AB4B5FCE"}
        };
        private static string At(string name,string il,string args=H) {return V+P+"::"+name+"("+args+") IL_"+il;}
        private static string Key(string category,string loc,string detail) {return category+"\u001f"+loc+"\u001f"+detail;}
        private void Pin(string cat,string loc,string detail,params string[] required)
        {
            if(required.Length==0 || required.Any(s=>!seals.ContainsKey(s)) || string.IsNullOrEmpty(cat) || string.IsNullOrEmpty(loc) || string.IsNullOrEmpty(detail))
                throw new InvalidDataException("Malformed audited baseline record");
            rules.Add(Key(cat,loc,detail),required); // duplicate expected keys are fatal
        }
        private const string Unresolved="ContractUnresolved";
        private const string TimerRoles=" | roles: prefix "+V+P+"::AllocMethodPrefix(System.Reflection.MethodBase)[__originalMethod:0]; finalizer "+E+P+"::AllocMethodFinalizer(System.Exception)[__exception:0]";
        private const string BeamEnter=B+P+"/ShadowBeamHooks::ShadowBeamEffectEnter(BeamController,System.Boolean&)";
        private const string BeamExit=V+P+"/ShadowBeamHooks::ShadowBeamEffectExit(System.Boolean)";
        private const string BeamEnterRoles=" | roles: prefix "+BeamEnter+"[__instance:0,__state:2]; finalizer "+BeamExit+"[__state:0]";
        private const string BeamStartRole=" | roles: postfix "+V+P+"::LocalBeamStarted(BeamController)[__instance:0]";
        private const string BeamEndRole=" | roles: prefix "+V+P+"::LocalBeamDestroying(BeamController)[__instance:0]";
        private const string PickupRole=" | roles: prefix "+B+P+"::EquipmentPickupPrefix(PickupObject,PlayerController)[__instance:0,__0:0]";
        private static string LookupEvidence(string owner,string name,string signature,int flags,string roles)
        {
            return "original: lookup operands: owner="+owner+", name="+name+", signature="+signature+", flags="+flags+roles;
        }
        private void Dynamic(string loc,string owner,string name,string signature,int flags,string roles,params string[] refs)
        {
            Pin(Unresolved,loc,LookupEvidence(owner,name,signature,flags,roles),refs);
        }
        private void State(string target,string[] labels,string[] types,params string[] refs)
        {
            string[] rows=labels.Select((x,i)=>x+" -> "+target+": "+types[i]).ToArray();
            string msg="no matching byref prefix producer or incompatible shared __state: "+string.Join(", ",types.Distinct())+
                "; uses: "+string.Join(" | ",rows.OrderBy(x=>x,StringComparer.Ordinal));
            Pin("SharedState",labels[0]+" -> "+target+": ",msg,refs);
        }
        internal BaselineAudit()
        {
            const string scan="runtime Assembly.GetTypes(array element: AppDomain.GetAssemblies())",partial="array element: ReflectionTypeLoadException.Types",
                collect="CollectConcreteBeamControllerTypes",timers="InstallAllocMethodTimers",timer="TryPatchTimer",named="TryPatchNamed",mesh="InstallPlayerMeshHooks";
            // The runtime assembly set and ReflectionTypeLoadException.Types cannot be known
            // offline. The three explicit native beam fallbacks are still checked normally.
            foreach(var pair in new[]{new[]{"Update","030B"},new[]{"LateUpdate","0319"}})
                foreach(string src in new[]{scan,partial}) Dynamic(At(timer,"00A6",H+",System.Type,System.String")+" <- "+At(timers,pair[1],""),src,pair[0],"[]",62,TimerRoles,timer,timers);
            foreach(var pair in new[]{new[]{"Start","0135"},new[]{"DestroyBeam","0178"},new[]{"OnDestroy","01BB"}})
                foreach(string src in new[]{"array element: "+scan,partial}) Dynamic(At(mesh,pair[1]),src,pair[0],"null",62,pair[0]=="Start"?BeamStartRole:BeamEndRole,mesh,collect);

            // Known optional probes on this game image: no zero-arg Update on either
            // sprite, no declared FrameUpdate on these two beams, and all three declared
            // KnockbackDoer.ApplyKnockback overloads return ActiveKnockbackData, not void.
            string probe=At(named,"006B",H+",System.Type,System.String,System.String")+" <- ";
            Pin(Unresolved,probe+At(timers,"004C",""),"original: missing tk2dSprite::Update()"+TimerRoles,named,timers);
            Pin(Unresolved,probe+At(timers,"0082",""),"original: missing tk2dBaseSprite::Update()"+TimerRoles,named,timers);

            // Actual, pre-existing target/signature conflicts; keep them visible.
            string abs=" -> System.Void tk2dBaseSprite::Build(): abstract/open original",loc=probe+At(timers,"0067","");
            Pin("TargetShape",loc,"prefix "+V+P+"::AllocMethodPrefix(System.Reflection.MethodBase)"+abs,named,timers);
            Pin("TargetShape",loc,"finalizer "+E+P+"::AllocMethodFinalizer(System.Exception)"+abs,named,timers);
            string reflect="PatchProjectileReflectionCaller",install="InstallProjectileReflectionCallerHooks";
            loc=At(reflect,"0067",H+",System.Type,System.String,System.Type[]")+" <- ";
            string handler="prefix "+B+P+"::ProjectileReflectionCallerPrefix(System.Boolean,System.Object&,System.Object,System.Object[],System.Reflection.MethodBase) -> ";
            Pin("StaticTargetHasInstance",loc+At(install,"00D3"),handler+"System.Int32 PassiveReflectItem::ReflectBulletsInRange(UnityEngine.Vector2,System.Single,System.Boolean,GameActor,System.Single,System.Single,System.Single,System.Boolean): __instance",reflect,install);
            Pin("StaticTargetHasInstance",loc+At(install,"020D"),handler+"System.Void SilencerInstance::DestroyBulletsInRange(UnityEngine.Vector2,System.Single,System.Boolean,System.Boolean,PlayerController,System.Boolean,System.Nullable`1<System.Single>,System.Boolean,System.Action`1<Projectile>): __instance",reflect,install);
        }
        private static bool VoidKnockbackSelector(Site site)
        {
            var il=site.M.Body.Instructions.Take(site.I).Where(ins=>ins.OpCode!=OpCodes.Nop).ToList();
            int methods=il.FindLastIndex(ins=>Calls(ins,"System.Reflection.MethodInfo[] System.Type::GetMethods(System.Reflection.BindingFlags)"));
            int name=il.FindLastIndex(ins=>Equals(ins.Operand,"ApplyKnockback"));
            int result=il.FindLastIndex(ins=>Calls(ins,"System.Type System.Reflection.MethodInfo::get_ReturnType()"));
            if(methods<3 || name<methods+6 || result!=name+6 || il.Count!=result+14) return false;
            var owner=il[methods-3].Operand as TypeReference;
            var returnType=il[result+1].Operand as TypeReference;
            if(owner==null || owner.FullName!="KnockbackDoer" || owner.Scope.Name!="Assembly-CSharp" ||
                !Calls(il[methods-2],TypeHandle) || Number(il[methods-1])!=54) return false;
            int? array=TryGetStlocIndex(il[methods+1]),index=TryGetLdlocIndex(il[name-3]);
            foreach(int load in new[]{name-4,result-3,result+5})
                if(!array.HasValue || !index.HasValue || TryGetLdlocIndex(il[load])!=array ||
                    TryGetLdlocIndex(il[load+1])!=index || il[load+2].OpCode!=OpCodes.Ldelem_Ref) return false;
            var nameGuard=il[name+2];var returnGuard=il[result+3];
            var skip=nameGuard.Operand as Instruction;
            if(!Calls(il[name-1],"System.String System.Reflection.MemberInfo::get_Name()") ||
                !Calls(il[name+1],"System.Boolean System.String::op_Equality(System.String,System.String)") ||
                (nameGuard.OpCode!=OpCodes.Brfalse && nameGuard.OpCode!=OpCodes.Brfalse_S) ||
                il[result+1].OpCode!=OpCodes.Ldtoken || returnType==null || returnType.FullName!="System.Void" ||
                !Calls(il[result+2],TypeHandle) || (returnGuard.OpCode!=OpCodes.Bne_Un && returnGuard.OpCode!=OpCodes.Bne_Un_S) ||
                skip==null || skip.Offset<=site.M.Body.Instructions[site.I].Offset || returnGuard.Operand!=skip) return false;
            int? prefix=TryGetLdlocIndex(il[result+8]);
            var stores=il.Where(ins=>prefix.HasValue && TryGetStlocIndex(ins)==prefix).ToArray();
            return stores.Length==1 && Calls(stores[0].Previous,"System.Reflection.MethodInfo System.Type::GetMethod(System.String)")
                && Equals(stores[0].Previous.Previous.Operand,"ShadowEffectVoidPrefix")
                && il[result+9].OpCode==OpCodes.Newobj && il.Skip(result+10).All(ins=>ins.OpCode==OpCodes.Ldnull);
        }
        private void AuditShadow(List<Issue> issues,Contracts flow)
        {
            const string installer=V+P+"::InstallShadowPlayerHooks("+H+")", collect="CollectConcreteBeamControllerTypes";
            var gaps=issues.Where(issue=>issue.Category==Unresolved && issue.Registration!=null &&
                issue.Registration.M.FullName==installer && issue.Location==issue.Registration.Label).ToArray();
            var knockback=gaps.Where(issue=>issue.Message=="call: no reachable registration in any closed caller context").ToArray();
            if(knockback.Length==1 && VoidKnockbackSelector(knockback[0].Registration)) knockback[0].Severity="BASELINE";
            else issues.Add(new Issue{Severity="ERROR",Category="AuditedBaselineMismatch",Location=installer,
                Message="Expected the unbound void ApplyKnockback selector with ShadowEffectVoidPrefix"});

            const string scan="array element: runtime Assembly.GetTypes(array element: AppDomain.GetAssemblies())",
                partial="array element: ReflectionTypeLoadException.Types";
            var beams=gaps.Where(issue=>issue.Message==LookupEvidence(scan,"HandleBeamFrame","null",62,BeamEnterRoles)).ToArray();
            if(beams.Length!=1 || !BeamBindings(beams[0].Registration,flow))
            {
                issues.Add(new Issue{Severity="ERROR",Category="AuditedBaselineMismatch",Location=installer,
                    Message="Expected guarded Shadow beam registration and independent Shadow, targeting and Devolver state pairs"});
                return;
            }
            string location=beams[0].Location;
            foreach(string name in new[]{"Update","LateUpdatePosition","FrameUpdate","HandleBeamFrame"})
                foreach(string source in new[]{scan,partial}) Dynamic(location,source,name,"null",62,BeamEnterRoles,collect);
            foreach(string owner in new[]{"RaidenBeamController","ReverseBeamController"})
                Pin(Unresolved,location,"original: missing "+owner+"::FrameUpdate (unspecified overload)"+BeamEnterRoles,collect);
        }
        private static bool BeamBindings(Site site,Contracts flow)
        {
            var il=site.M.Body.Instructions;
            var lookup=il.Take(site.I).LastOrDefault(ins=>Calls(ins,"System.Reflection.MethodInfo HarmonyLib.AccessTools::DeclaredMethod(System.Type,System.String,System.Type[],System.Type[])"));
            if(lookup==null || !site.M.Body.ExceptionHandlers.Any(handler=>handler.CatchType!=null && handler.CatchType.FullName=="System.Exception"
                && handler.TryStart.Offset<=lookup.Offset && handler.TryEnd.Offset>il[site.I].Offset)) return false;
            var selector=il.SkipWhile(ins=>ins!=lookup).TakeWhile(ins=>ins!=il[site.I]);
            if(!selector.Any(ins=>Calls(ins,"System.Boolean System.Reflection.MethodBase::get_IsAbstract()")) ||
                !selector.Any(ins=>Calls(ins,"System.Boolean System.Reflection.MethodBase::get_ContainsGenericParameters()"))) return false;
            foreach(string owner in new[]{"BasicBeamController","RaidenBeamController","ReverseBeamController"})
            {
                bool basic=owner=="BasicBeamController";
                string handle=basic ? "System.Collections.Generic.List`1<SpeculativeRigidbody> BasicBeamController::HandleBeamFrame(UnityEngine.Vector2,UnityEngine.Vector2,System.Boolean,System.Boolean,System.Boolean,PixelCollider&,SpeculativeRigidbody[])"
                    : V+owner+"::HandleBeamFrame(UnityEngine.Vector2,UnityEngine.Vector2,System.Boolean)";
                foreach(string target in new[]{V+owner+"::Update()",V+owner+"::LateUpdatePosition(UnityEngine.Vector3)",handle})
                    if(!flow.StatePair(target,BeamEnter,BeamExit,site)) return false;
                string tracking=basic ? "ClientBasicBeamHomingTargetsPrefix(BasicBeamController,System.Boolean,System.Boolean&)" : "ClientAutoLockBeamTargetsPrefix(BeamController,System.Boolean&)";
                if(!flow.StatePair(handle,V+P+"::"+tracking,V+P+"::ClientProjectileTargetsScopeFinalizer(System.Boolean)")) return false;
            }
            const string frame=V+"BasicBeamController::FrameUpdate()";
            return flow.StatePair(frame,BeamEnter,BeamExit,site) && flow.StatePair(frame,V+P+"::DevolverBeamPrefix(BasicBeamController,System.Object&)",V+P+"::DevolverScopeFinalizer(System.Object)");
        }
        private void PinMuncher(TypeDefinition plugin,List<Issue> issues)
        {
            const string cycle="InstallNpcMuncherCycleHooks",personal="InstallNpcMuncherPersonalRewardHook",reward="InstallNpcPersonalRewardHooks";
            var outer=Unique(plugin,V+P+"::"+reward+"("+H+")");
            var inner=Unique(plugin,V+P+"::"+personal+"("+H+",System.Type)");
            var edge=MuncherEdge(plugin,outer,inner);
            if(edge==null)
            {
                issues.Add(new Issue{Severity="ERROR",Category="AuditedBaselineMismatch",Location=reward,
                    Message="expected unique Muncher edge with installer Harmony and an unrebound plugin Type"});
                return;
            }
            const string obj="System.Object@mscorlib, Version=2.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
            string cy=At(cycle,"01D5"),pr=At(personal,"0108",H+",System.Type")+" <- "+At(reward,edge.Offset.ToString("X4")),scope=P+"/NpcMuncherPersonalScope",
                owned=scope+"@EtgMultiplayerMod, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null";
            State(B+"GunberMuncherController/<DoReward>c__Iterator0::MoveNext()",new[]{cy+" prefix "+V+P+"::NpcMuncherCycleMovePrefix(System.Object,System.Object&)",
                cy+" finalizer "+E+P+"::NpcMuncherCycleMoveFinalizer(System.Object,System.Boolean,System.Exception)",pr+" prefix "+V+P+"::NpcMuncherPersonalRewardPrefix(System.Object,"+scope+"&)",
                pr+" finalizer "+E+P+"::NpcMuncherPersonalRewardFinalizer(System.Exception,"+scope+")"},new[]{obj,obj,owned,owned},cycle,personal);
        }
        private const string TypeHandle="System.Type System.Type::GetTypeFromHandle(System.RuntimeTypeHandle)";
        private static MethodDefinition Unique(TypeDefinition plugin,string signature)
        {
            var found=plugin.Methods.Where(m=>m.FullName==signature && m.HasBody && !m.HasGenericParameters).ToArray();
            return found.Length==1?found[0]:null;
        }
        private static Instruction MuncherEdge(TypeDefinition plugin,MethodDefinition outer,MethodDefinition inner)
        {
            if(outer==null || inner==null || outer.IsStatic || !inner.IsStatic || outer.Body.ExceptionHandlers.Count!=0)
                return null;
            var il=outer.Body.Instructions;
            if(il.Count<7 || il[0].OpCode!=OpCodes.Ldtoken || il[0].Operand!=plugin ||
                !Calls(il[1],TypeHandle) || TryGetStlocIndex(il[2])!=0 ||
                outer.Body.Variables.Count==0 || outer.Body.Variables[0].VariableType.FullName!="System.Type") return null;
            int tail=il.Count-4;
            if(ArgIndex(il[tail],outer)!=0 || TryGetLdlocIndex(il[tail+1])!=0 ||
                il[tail+2].OpCode!=OpCodes.Call || il[tail+2].Operand!=inner || il[tail+3].OpCode!=OpCodes.Ret) return null;
            // Bind both reaching operands. No alternative writer, escape, or branch into
            // the middle of the tail. The two inner implementations remain sealed.
            if(il.Skip(3).Take(tail-3).Any(o=>TryGetStlocIndex(o)==0 || o.OpCode==OpCodes.Ret || o.OpCode==OpCodes.Jmp ||
                o.OpCode==OpCodes.Calli ||
                (o.Operand is VariableDefinition && ((VariableDefinition)o.Operand).Index==0 && (o.OpCode==OpCodes.Ldloca || o.OpCode==OpCodes.Ldloca_S)) ||
                (o.Operand is ParameterDefinition && (o.OpCode==OpCodes.Starg || o.OpCode==OpCodes.Starg_S || o.OpCode==OpCodes.Ldarga || o.OpCode==OpCodes.Ldarga_S))) ||
                il.Any(o=>(o.Operand is Instruction && (((Instruction)o.Operand).Offset<=il[2].Offset || ((Instruction)o.Operand).Offset>il[tail].Offset)) ||
                    (o.Operand is Instruction[] && ((Instruction[])o.Operand).Any(target=>target.Offset<=il[2].Offset || target.Offset>il[tail].Offset))))
                return null;
            var types=new List<TypeDefinition>();
            foreach(var type in plugin.Module.Types) CollectTypes(type,types);
            int inbound=types.SelectMany(t=>t.Methods).Where(m=>m.HasBody)
                .Sum(m=>m.Body.Instructions.Count(o=>o.Operand is MethodReference && ((MethodReference)o.Operand).FullName==inner.FullName));
            return inbound==1?il[tail+2]:null;
        }

        private const string WheelFunc="System.Func`4<GameUIRoot,PlayerController,System.Int32,System.Collections.IEnumerator>";
        private const string WheelPrefix=B+P+"::WeaponWheelFactoryPrefix("+WheelFunc+",GameUIRoot,PlayerController,System.Int32,System.Collections.IEnumerator&)";
        private const string WheelGuard=B+P+"::TryInstallWeaponWheelGuard("+H+")";
        private const string WheelHelper="System.Reflection.MethodInfo "+P+"::UniqueWeaponWheelFactory(System.Reflection.MethodInfo[])";
        private const string WheelParam=B+P+"::ExactWheelParameter(System.Reflection.ParameterInfo,System.Type)";

        // These source-reviewed instruction witnesses bind every branch and its
        // target, including duplicate-factory rejection. They are not binary hashes.
        private static bool WheelIL(MethodDefinition m,string policy)
        {
            if(m==null || !m.IsStatic || !m.IsPrivate || m.Body.ExceptionHandlers.Count!=0) return false;
            var labels=new Dictionary<string,int>(StringComparer.Ordinal);
            var steps=new List<string>();
            foreach(string raw in policy.Split('|'))
            {
                string step=raw.Trim();
                if(step.StartsWith("#",StringComparison.Ordinal)) labels.Add(step.Substring(1),steps.Count);
                else if(step.Length!=0) steps.Add(step);
            }
            var il=m.Body.Instructions;
            if(il.Count!=steps.Count) return false;
            for(int i=0;i<il.Count;++i)
            {
                Instruction o=il[i]; string actual=o.OpCode.Name, expected=steps[i];
                int? k=ArgIndex(o,m);
                if(k.HasValue) actual="a"+k.Value;
                else if((k=TryGetLdlocIndex(o)).HasValue) actual="l"+k.Value;
                else if((k=TryGetStlocIndex(o)).HasValue) actual="s"+k.Value;
                else if((k=Number(o)).HasValue) actual="i"+k.Value;
                else if(o.OpCode==OpCodes.Ldloca || o.OpCode==OpCodes.Ldloca_S) actual="addr"+((VariableDefinition)o.Operand).Index;
                else if(o.Operand is Instruction)
                {
                    int at=expected.LastIndexOf(' '), index;
                    if(at<0 || !labels.TryGetValue(expected.Substring(at+1),out index) || index>=il.Count || il[index]!=o.Operand)
                        return false;
                    if(actual.EndsWith(".s",StringComparison.Ordinal)) actual=actual.Substring(0,actual.Length-2);
                    actual+=" "+expected.Substring(at+1);
                }
                else if(o.Operand is MethodReference)
                {
                    var call=(MethodReference)o.Operand;
                    string owner=call.DeclaringType.FullName;
                    actual+=" "+(owner==P?"P":owner)+"::"+call.Name+"/"+call.Parameters.Count;
                }
                else if(o.Operand is FieldReference)
                {
                    var field=(FieldReference)o.Operand;
                    actual+=" "+(field.DeclaringType.FullName==P?"P":field.DeclaringType.FullName)+"::"+field.Name;
                }
                else if(o.Operand is TypeReference)
                {
                    var t=(TypeReference)o.Operand;
                    actual+=" "+(t.FullName==P?"P":t.FullName);
                    if((t.FullName=="GameUIRoot" || t.FullName=="PlayerController") && t.Scope.Name!="Assembly-CSharp") return false;
                }
                else if(o.Operand is string) actual+=" "+(string)o.Operand;
                else if(o.Operand!=null) return false;
                if(actual!=expected) return false;
            }
            return true;
        }
        private static bool WheelProvider(TypeDefinition plugin,MethodDefinition guard,MethodDefinition prefix)
        {
            if(!WheelIL(guard,@"
                call BepInEx.Bootstrap.Chainloader::get_PluginInfos/0 | ldstr morphious86.etg.radialgunselect | addr0 |
                callvirt System.Collections.Generic.Dictionary`2<System.String,BepInEx.PluginInfo>::TryGetValue/2 |
                brfalse absent | l0 | brfalse absent | l0 | callvirt BepInEx.PluginInfo::get_Instance/0 |
                ldnull | call UnityEngine.Object::op_Equality/2 | brfalse metadata | #absent | i0 | ret |
                #metadata | l0 | callvirt BepInEx.PluginInfo::get_Metadata/0 | brfalse mdReject |
                l0 | callvirt BepInEx.PluginInfo::get_Metadata/0 | callvirt BepInEx.BepInPlugin::get_GUID/0 |
                ldstr morphious86.etg.radialgunselect | call System.String::op_Inequality/2 | brtrue mdReject |
                l0 | callvirt BepInEx.PluginInfo::get_Metadata/0 | callvirt BepInEx.BepInPlugin::get_Version/0 |
                i1 | i1 | i0 | newobj System.Version::.ctor/3 | call System.Version::op_Inequality/2 |
                brfalse assembly | #mdReject | i1 | ret |
                #assembly | l0 | callvirt BepInEx.PluginInfo::get_Instance/0 | callvirt System.Object::GetType/0 |
                callvirt System.Type::get_Assembly/0 | s1 | l1 | callvirt System.Reflection.Assembly::GetName/0 |
                s2 | l2 | callvirt System.Reflection.AssemblyName::get_Name/0 | ldstr RadialGunSelect |
                call System.String::op_Inequality/2 | brtrue assemblyReject |
                l2 | callvirt System.Reflection.AssemblyName::get_Version/0 |
                i1 | i0 | i0 | i0 | newobj System.Version::.ctor/4 | call System.Version::op_Inequality/2 |
                brfalse owner | #assemblyReject | i1 | ret |
                #owner | l1 | ldstr RadialGunSelect.HooksManager | i0 | i0 |
                callvirt System.Reflection.Assembly::GetType/3 | s3 | l3 | brfalse ownerReject |
                l3 | callvirt System.Type::get_Assembly/0 | l1 | beq select | #ownerReject | i1 | ret |
                #select | l3 | i42 | callvirt System.Type::GetMethods/1 | call P::UniqueWeaponWheelFactory/1 |
                s4 | l4 | brfalse done | a0 | l4 | ldtoken P |
                call System.Type::GetTypeFromHandle/1 | ldstr WeaponWheelFactoryPrefix | ldnull |
                newobj HarmonyLib.HarmonyMethod::.ctor/3 | ldnull | ldnull | ldnull | ldnull |
                callvirt HarmonyLib.Harmony::Patch/6 | pop | #done | i1 | ret")) return false;
            var refs=guard.Body.Instructions.Select(o=>o.Operand as MethodReference).Where(o=>o!=null).ToArray();
            if(!refs.Any(o=>o.FullName=="System.Type System.Reflection.Assembly::GetType(System.String,System.Boolean,System.Boolean)") ||
                !refs.Any(o=>o.FullName=="System.Reflection.MethodInfo[] System.Type::GetMethods(System.Reflection.BindingFlags)") ||
                !refs.Any(o=>o.FullName==WheelHelper && o.DeclaringType.Resolve()==plugin) ||
                !refs.Any(o=>o.FullName=="System.Void HarmonyLib.HarmonyMethod::.ctor(System.Type,System.String,System.Type[])")) return false;
            var parameterRule=Unique(plugin,WheelParam);
            if(!WheelIL(parameterRule,@"
                a0 | callvirt System.Reflection.ParameterInfo::get_ParameterType/0 | a1 | bne.un reject |
                a0 | callvirt System.Reflection.ParameterInfo::get_IsIn/0 | brtrue reject |
                a0 | callvirt System.Reflection.ParameterInfo::get_IsOut/0 | brtrue reject |
                a0 | callvirt System.Reflection.ParameterInfo::get_IsOptional/0 | brtrue reject |
                a0 | callvirt System.Reflection.ParameterInfo::GetRequiredCustomModifiers/0 | ldlen | conv.i4 | brtrue reject |
                a0 | callvirt System.Reflection.ParameterInfo::GetOptionalCustomModifiers/0 | ldlen | conv.i4 | i0 | ceq | ret |
                #reject | i0 | ret")) return false;
            string array="ldnull | s0 | i4 | newarr System.Type | s5 |";
            var types=new[]{WheelFunc,"GameUIRoot","PlayerController","System.Int32"};
            for(int k=0;k<types.Length;++k)
                array+=" l5 | i"+k+" | ldtoken "+types[k]+" | call System.Type::GetTypeFromHandle/1 | stelem.ref |";
            string slots="";
            for(int k=0;k<types.Length;++k)
                slots+=" l3 | i"+k+" | ldelem.ref | l1 | i"+k+" | ldelem.ref | call P::ExactWheelParameter/2 | brfalse next |";
            var factory=Unique(plugin,WheelHelper);
            if(!WheelIL(factory,array+@"
                l5 | s1 | a0 | s6 | i0 | s7 | br test |
                #each | l6 | l7 | ldelem.ref | s2 |
                l2 | callvirt System.Reflection.MemberInfo::get_Name/0 | ldstr HandleMetalGearGunSelect |
                call System.String::op_Inequality/2 | brtrue next |
                l2 | callvirt System.Reflection.MethodBase::get_IsStatic/0 | brfalse next |
                l2 | callvirt System.Reflection.MethodBase::get_IsPrivate/0 | brfalse next |
                l2 | callvirt System.Reflection.MethodBase::get_IsGenericMethod/0 | brtrue next |
                l2 | callvirt System.Reflection.MethodBase::get_ContainsGenericParameters/0 | brtrue next |
                l2 | callvirt System.Reflection.MethodBase::get_CallingConvention/0 | i1 | bne.un next |
                l2 | callvirt System.Reflection.MethodInfo::get_ReturnParameter/0 | ldtoken System.Collections.IEnumerator |
                call System.Type::GetTypeFromHandle/1 | call P::ExactWheelParameter/2 | brfalse next |
                l2 | callvirt System.Reflection.MethodBase::GetParameters/0 | s3 |
                l3 | ldlen | conv.i4 | l1 | ldlen | conv.i4 | bne.un next |"+slots+@"
                l0 | brfalse accept | ldnull | s4 | leave duplicate |
                #accept | l2 | s0 | #next | l7 | i1 | add | s7 |
                #test | l7 | l6 | ldlen | conv.i4 | blt each | l0 | ret | #duplicate | l4 | ret")) return false;
            if(factory.Body.Instructions.Count(o=>Calls(o,WheelParam) && ((MethodReference)o.Operand).Resolve()==parameterRule)!=5)
                return false;
            return prefix!=null && prefix.Parameters.Select(p=>p.Name).SequenceEqual(new[]{"__0","__1","__2","__3","__result"}) &&
                prefix.Parameters.All(p=>p.Attributes==ParameterAttributes.None) &&
                prefix.Parameters[1].ParameterType.Scope.Name=="Assembly-CSharp" &&
                prefix.Parameters[2].ParameterType.Scope.Name=="Assembly-CSharp" &&
                WheelIL(prefix,@"ldsfld P::Instance | s0 | l0 | ldnull | call UnityEngine.Object::op_Equality/2 |
                brtrue stock | l0 | callvirt P::get_sessionStarted/0 | brtrue forward | #stock | i1 | ret |
                #forward | a4 | a0 | a1 | a2 | a3 | callvirt "+WheelFunc+"::Invoke/3 | stind.ref | i0 | ret");
        }
        private static void AuditWheel(TypeDefinition plugin,List<Issue> issues)
        {
            const string issueText="original: array element: GetMethods(unsupported call System.Type System.Reflection.Assembly::GetType(System.String,System.Boolean,System.Boolean); 42)"+
                " | roles: prefix "+WheelPrefix+"[__0:0,__1:0,__2:0,__3:0,__result:0]";
            var guard=Unique(plugin,WheelGuard);
            var hits=issues.Where(i=>i.Severity=="ERROR" && i.Category==Unresolved && i.Message==issueText &&
                i.Registration!=null && i.Registration.M==guard && i.Location==i.Registration.Label &&
                i.Registration.M.Body.Instructions[i.Registration.I].Offset==0xEE).ToArray();
            if(hits.Length==1 && WheelProvider(plugin,guard,Unique(plugin,WheelPrefix))) hits[0].Severity="BASELINE";
        }

        private static bool PickupSelector(Site site)
        {
            var families=new HashSet<string>(StringComparer.Ordinal) {
                "Gun","PassiveItem","PlayerItem","HealthPickup","AmmoPickup","KeyBulletPickup","CurrencyPickup",
                "NPCCellKeyItem","RobotArmItem","RobotArmBalloonsItem","FragileGunItemPiece","SimplePuzzleItem" };
            var il=site.M.Body.Instructions.Take(site.I).Where(ins=>ins.OpCode!=OpCodes.Nop).ToList();
            int lookup=il.FindLastIndex(ins=>ins.OpCode==OpCodes.Ldstr && Equals(ins.Operand,"Pickup"));
            const int familyTestSize=5;
            int receiver=lookup-1, first=receiver-familyTestSize*families.Count;
            if(first<2 || il[first-2].OpCode!=OpCodes.Ldelem_Ref) return false;
            int? type=TryGetLdlocIndex(il[receiver]);
            if(!type.HasValue || TryGetStlocIndex(il[first-1])!=type) return false;
            var skip=il[receiver-1].Operand as Instruction;
            if(skip==null || skip.Offset<=site.M.Body.Instructions[site.I].Offset) return false;
            for(int index=first;index<receiver;index+=familyTestSize)
            {
                var family=il[index].Operand as TypeReference;
                if(il[index].OpCode!=OpCodes.Ldtoken || family==null || family.Scope.Name!="Assembly-CSharp"
                    || !families.Remove(family.FullName) || TryGetLdlocIndex(il[index+2])!=type
                    || !Calls(il[index+1],"System.Type System.Type::GetTypeFromHandle(System.RuntimeTypeHandle)")
                    || !Calls(il[index+3],"System.Boolean System.Type::IsAssignableFrom(System.Type)")) return false;
                var branch=il[index+4];
                if(index+familyTestSize==receiver) {
                    if(branch.OpCode!=OpCodes.Brfalse && branch.OpCode!=OpCodes.Brfalse_S) return false;
                } else if((branch.OpCode!=OpCodes.Brtrue && branch.OpCode!=OpCodes.Brtrue_S) || branch.Operand!=il[receiver]) return false;
            }
            for(int index=lookup;index+6<il.Count;++index)
            {
                if(!Calls(il[index],"System.Reflection.MethodInfo System.Type::GetMethod(System.String,System.Reflection.BindingFlags,System.Reflection.Binder,System.Type[],System.Reflection.ParameterModifier[])")) continue;
                int? target=TryGetStlocIndex(il[index+1]);
                return target.HasValue && TryGetLdlocIndex(il[index+2])==target && TryGetLdlocIndex(il[index+4])==target
                    && (il[index+3].OpCode==OpCodes.Brfalse || il[index+3].OpCode==OpCodes.Brfalse_S) && il[index+3].Operand==skip
                    && Calls(il[index+5],"System.Boolean System.Reflection.MethodBase::get_IsAbstract()")
                    && (il[index+6].OpCode==OpCodes.Brtrue || il[index+6].OpCode==OpCodes.Brtrue_S) && il[index+6].Operand==skip;
            }
            return false;
        }
        private static bool Calls(Instruction instruction,string signature)
        {
            var method=instruction.Operand as MethodReference;
            return (instruction.OpCode==OpCodes.Call || instruction.OpCode==OpCodes.Callvirt) && method!=null && method.FullName==signature;
        }
        private static void AuditPickup(List<Issue> issues)
        {
            const string installer=V+P+"::InstallPickupHooks("+H+")";
            string lookup=LookupEvidence("array element: runtime Assembly.GetTypes(Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null)",
                "Pickup","[PlayerController]",54,PickupRole);
            var matches=issues.Where(issue=>issue.Category==Unresolved && issue.Message==lookup && issue.Registration!=null
                && issue.Registration.M.FullName==installer && issue.Location==issue.Registration.Label).ToArray();
            if(matches.Length==1 && PickupSelector(matches[0].Registration)) matches[0].Severity="BASELINE";
            else issues.Add(new Issue{Severity="ERROR",Category="AuditedBaselineMismatch",Location=installer,
                Message="Expected one guarded equipment selector: "+lookup});
        }
        private static string Seal(MethodDefinition m)
        {
            var lines=new List<string>{m.FullName};lines.AddRange(m.Body.Variables.Select(v=>v.VariableType.FullName));
            lines.AddRange(m.Body.Instructions.Select(o=>o.ToString()));
            lines.AddRange(m.Body.ExceptionHandlers.Select(h=>h.HandlerType+":"+h.TryStart+":"+h.TryEnd+":"+h.HandlerStart+":"+h.HandlerEnd+":"+h.FilterStart+":"+h.CatchType));
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",lines)))).Replace("-","");
        }
        internal void Apply(TypeDefinition plugin,List<Issue> issues,Contracts flow)
        {
            AuditPickup(issues);
            AuditWheel(plugin,issues);
            AuditShadow(issues,flow);
            PinMuncher(plugin,issues);
            var valid=new Dictionary<string,bool>();
            foreach(var seal in seals)
            {
                var ms=plugin.Methods.Where(m=>m.Name==seal.Key).ToArray();
                valid[seal.Key]=ms.Length==1 && ms[0].HasBody && Seal(ms[0])==seal.Value;
            }
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var i in issues.Where(i=>i.Severity=="ERROR"))
            {
                string key=Key(i.Category,i.Location,i.Message);string[] deps;
                if(!rules.TryGetValue(key,out deps) || !deps.All(d=>valid[d]))continue;
                if(seen.Add(key))i.Severity="BASELINE";
            }
            foreach(var r in rules.Where(p=>!seen.Contains(p.Key)))
                issues.Add(new Issue{Severity="ERROR",Category="AuditedBaselineMismatch",Location="b57e37182",
                    Message="missing or changed reviewed finding: "+r.Key.Replace("\u001f"," | ")+(r.Value.All(d=>valid[d])?"":"; changed IL seal: "+string.Join(", ",r.Value.Where(d=>!valid[d])))});
        }
    }

    private static void CollectTypes(TypeDefinition t, List<TypeDefinition> list)
    {
        list.Add(t);
        foreach (TypeDefinition nested in t.NestedTypes)
            CollectTypes(nested, list);
    }

    private static void AnalyzeMethodBody(
        MethodDefinition caller,
        List<Issue> issues,
        ref int checkedAccessTools)
    {
        var instrs = caller.Body.Instructions;
        // Track simple local variable assignments: localIndex -> resolved MethodDefinition or TypeDefinition
        var localMethods = new Dictionary<int, MethodDefinition>();
        var localHarmonyMethods = new Dictionary<int, MethodDefinition>();
        var localTypes = new Dictionary<int, TypeDefinition>();

        for (int i = 0; i < instrs.Count; i++)
        {
            Instruction ins = instrs[i];
            if (ins.OpCode != OpCodes.Call && ins.OpCode != OpCodes.Callvirt && ins.OpCode != OpCodes.Newobj)
                continue;

            MethodReference callee = ins.Operand as MethodReference;
            if (callee == null) continue;

            string declName = callee.DeclaringType.FullName;

            // Track AccessTools.Method / Field / Property / PropertyGetter / PropertySetter / EnumeratorMoveNext
            if (declName == "HarmonyLib.AccessTools")
            {
                if (callee.Name == "Method" && callee.Parameters.Count >= 2 &&
                    callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                    callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string methodName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(methodName))
                    {
                        checkedAccessTools++;
                        var matches = FindMethodsInHierarchy(targetType, methodName);
                        if (matches.Count == 0)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsMethodMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.Method({0}, \"{1}\") not found in type hierarchy", targetType.FullName, methodName)
                            });
                        }
                        else if (matches.Count == 1)
                        {
                            RecordStoreLocalMethod(instrs, i, matches[0], localMethods);
                        }
                        else
                        {
                            // If parameter types array is passed, try to disambiguate; otherwise store first if exact match not needed
                            var exact = TryDisambiguateByParamTypes(instrs, i, callee.Parameters.Count, matches);
                            if (exact != null)
                                RecordStoreLocalMethod(instrs, i, exact, localMethods);
                        }
                    }
                }
                else if ((callee.Name == "Field" || callee.Name == "FieldRefAccess") &&
                         callee.Parameters.Count >= 2 &&
                         callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                         callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string fieldName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(fieldName))
                    {
                        checkedAccessTools++;
                        if (FindFieldInHierarchy(targetType, fieldName) == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsFieldMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.Field({0}, \"{1}\") not found in type hierarchy", targetType.FullName, fieldName)
                            });
                        }
                    }
                }
                else if ((callee.Name == "PropertyGetter" || callee.Name == "PropertySetter" || callee.Name == "Property") &&
                         callee.Parameters.Count >= 2 &&
                         callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                         callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition targetType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string propName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (targetType != null && !string.IsNullOrEmpty(propName))
                    {
                        checkedAccessTools++;
                        PropertyDefinition prop = FindPropertyInHierarchy(targetType, propName);
                        if (prop == null)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "AccessToolsPropertyMissing",
                                Location = caller.FullName,
                                Message = string.Format("AccessTools.{0}({1}, \"{2}\") not found in type hierarchy", callee.Name, targetType.FullName, propName)
                            });
                        }
                        else if (callee.Name == "PropertyGetter" && prop.GetMethod != null)
                        {
                            RecordStoreLocalMethod(instrs, i, prop.GetMethod, localMethods);
                        }
                        else if (callee.Name == "PropertySetter" && prop.SetMethod != null)
                        {
                            RecordStoreLocalMethod(instrs, i, prop.SetMethod, localMethods);
                        }
                    }
                }
                else if (callee.Name == "EnumeratorMoveNext" && callee.Parameters.Count == 1)
                {
                    MethodDefinition inner = TryFindMethodFromPrev(instrs, i - 1, localMethods);
                    if (inner != null)
                    {
                        MethodDefinition moveNext = FindEnumeratorMoveNext(inner);
                        if (moveNext != null)
                            RecordStoreLocalMethod(instrs, i, moveNext, localMethods);
                    }
                }
            }
            else if (declName == "HarmonyLib.HarmonyMethod" && callee.Name == ".ctor")
            {
                // new HarmonyMethod(typeof(P), "Name", ...) or new HarmonyMethod(MethodInfo)
                MethodDefinition patchMethod = null;
                if (callee.Parameters.Count >= 2 &&
                    callee.Parameters[0].ParameterType.FullName == "System.Type" &&
                    callee.Parameters[1].ParameterType.FullName == "System.String")
                {
                    TypeDefinition pType = TryFindTypeArgBefore(instrs, i, callee.Parameters.Count, 0, localTypes);
                    string pName = TryFindStringArgBefore(instrs, i, callee.Parameters.Count, 1);
                    if (pType != null && !string.IsNullOrEmpty(pName))
                    {
                        var ms = FindMethodsInHierarchy(pType, pName);
                        if (ms.Count == 0)
                        {
                            issues.Add(new Issue
                            {
                                Severity = "ERROR",
                                Category = "HarmonyMethodMissing",
                                Location = caller.FullName,
                                Message = string.Format("new HarmonyMethod({0}, \"{1}\") method not found", pType.FullName, pName)
                            });
                        }
                        else if (ms.Count == 1)
                        {
                            patchMethod = ms[0];
                        }
                    }
                }
                else if (callee.Parameters.Count == 1 && callee.Parameters[0].ParameterType.FullName == "System.Reflection.MethodInfo")
                {
                    patchMethod = TryFindMethodFromPrev(instrs, i - 1, localMethods);
                }

                if (patchMethod != null)
                    RecordStoreLocalMethod(instrs, i, patchMethod, localHarmonyMethods);
            }
        }
    }

    private struct InstrSlice { public int Start; public int End; }

    private static List<InstrSlice> CollectCallArguments(Mono.Collections.Generic.Collection<Instruction> instrs, int callIdx, int paramCount)
    {
        // Walk backwards tracking net stack delta to partition the paramCount argument expressions
        var slices = new List<InstrSlice>();
        int cursor = callIdx - 1;
        for (int p = paramCount - 1; p >= 0; p--)
        {
            if (cursor < 0) return null;
            int end = cursor;
            int needed = 1; // this argument must produce 1 value on the stack
            while (cursor >= 0 && needed > 0)
            {
                Instruction ins = instrs[cursor];
                if (ins.OpCode.FlowControl == FlowControl.Branch ||
                    ins.OpCode.FlowControl == FlowControl.Cond_Branch ||
                    ins.OpCode.FlowControl == FlowControl.Return ||
                    ins.OpCode.FlowControl == FlowControl.Throw)
                {
                    return null;
                }
                int pushed = GetPushDelta(ins);
                int popped = GetPopDelta(ins);
                needed = needed - pushed + popped;
                cursor--;
            }
            if (needed != 0) return null;
            slices.Add(new InstrSlice { Start = cursor + 1, End = end });
        }
        slices.Reverse();
        return slices;
    }

    private static int GetPushDelta(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
        {
            var mr = ins.Operand as MethodReference;
            if (mr == null) return 0;
            return mr.ReturnType.FullName == "System.Void" ? 0 : 1;
        }
        if (ins.OpCode == OpCodes.Newobj) return 1;
        switch (ins.OpCode.StackBehaviourPush)
        {
            case StackBehaviour.Push0: return 0;
            case StackBehaviour.Push1:
            case StackBehaviour.Pushi:
            case StackBehaviour.Pushi8:
            case StackBehaviour.Pushr4:
            case StackBehaviour.Pushr8:
            case StackBehaviour.Pushref: return 1;
            case StackBehaviour.Push1_push1: return 2;
            default: return 0;
        }
    }

    private static int GetPopDelta(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
        {
            var mr = ins.Operand as MethodReference;
            if (mr == null) return 0;
            return mr.Parameters.Count + (mr.HasThis ? 1 : 0);
        }
        if (ins.OpCode == OpCodes.Newobj)
        {
            var mr = ins.Operand as MethodReference;
            return mr == null ? 0 : mr.Parameters.Count;
        }
        switch (ins.OpCode.StackBehaviourPop)
        {
            case StackBehaviour.Pop0: return 0;
            case StackBehaviour.Pop1:
            case StackBehaviour.Popi:
            case StackBehaviour.Popref: return 1;
            case StackBehaviour.Pop1_pop1:
            case StackBehaviour.Popi_pop1:
            case StackBehaviour.Popi_popi:
            case StackBehaviour.Popi_popi8:
            case StackBehaviour.Popi_popr4:
            case StackBehaviour.Popi_popr8:
            case StackBehaviour.Popref_pop1:
            case StackBehaviour.Popref_popi: return 2;
            case StackBehaviour.Popi_popi_popi:
            case StackBehaviour.Popref_popi_popi:
            case StackBehaviour.Popref_popi_popi8:
            case StackBehaviour.Popref_popi_popr4:
            case StackBehaviour.Popref_popi_popr8:
            case StackBehaviour.Popref_popi_popref: return 3;
            default: return 0;
        }
    }

    private static TypeDefinition TryFindTypeArgBefore(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        int argIndex,
        Dictionary<int, TypeDefinition> localTypes)
    {
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || argIndex >= slices.Count) return null;
        var s = slices[argIndex];
        // typeof(T) compiles to: ldtoken T; call Type.GetTypeFromHandle
        TypeReference tr = (s.End - s.Start == 1 && instrs[s.Start].OpCode == OpCodes.Ldtoken) ? (instrs[s.Start].Operand as TypeReference) : null;
        if (tr != null)
        {
            try { return tr.Resolve(); } catch { return null; }
        }
        return null;
    }

    private static string TryFindStringArgBefore(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        int argIndex)
    {
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || argIndex >= slices.Count) return null;
        var s = slices[argIndex];
        if (s.Start == s.End && instrs[s.Start].OpCode == OpCodes.Ldstr)
            return instrs[s.Start].Operand as string;
        return null;
    }

    private static MethodDefinition TryDisambiguateByParamTypes(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        int paramCount,
        List<MethodDefinition> candidates)
    {
        // Best-effort: if paramCount >= 3 and arg 2 is a new Type[] { typeof(...), ... }, match parameter count & types
        if (paramCount < 3) return null;
        var slices = CollectCallArguments(instrs, callIdx, paramCount);
        if (slices == null || slices.Count < 3) return null;
        var s = slices[2];
        var typeRefs = new List<string>();
        for (int k = s.Start; k <= s.End; k++)
        {
            TypeReference tr = instrs[k].Operand as TypeReference;
            if (instrs[k].OpCode == OpCodes.Ldtoken && tr != null)
                typeRefs.Add(tr.FullName);
        }
        if (typeRefs.Count == 0) return null;
        var exact = candidates.Where(m =>
            m.Parameters.Count == typeRefs.Count &&
            Enumerable.Range(0, typeRefs.Count).All(idx => m.Parameters[idx].ParameterType.FullName == typeRefs[idx])).ToList();
        return exact.Count == 1 ? exact[0] : null;
    }

    private static MethodDefinition TryFindMethodFromPrev(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int idx,
        Dictionary<int, MethodDefinition> localMethods)
    {
        if (idx < 0) return null;
        int? loc = TryGetLdlocIndex(instrs[idx]);
        MethodDefinition m;
        if (loc.HasValue && localMethods.TryGetValue(loc.Value, out m))
            return m;
        return null;
    }

    private static void RecordStoreLocalMethod(
        Mono.Collections.Generic.Collection<Instruction> instrs,
        int callIdx,
        MethodDefinition m,
        Dictionary<int, MethodDefinition> map)
    {
        if (callIdx + 1 >= instrs.Count) return;
        int? loc = TryGetStlocIndex(instrs[callIdx + 1]);
        if (loc.HasValue) map[loc.Value] = m;
    }

    private static int? TryGetLdlocIndex(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Ldloc_0) return 0;
        if (ins.OpCode == OpCodes.Ldloc_1) return 1;
        if (ins.OpCode == OpCodes.Ldloc_2) return 2;
        if (ins.OpCode == OpCodes.Ldloc_3) return 3;
        VariableDefinition v = ins.Operand as VariableDefinition;
        if ((ins.OpCode == OpCodes.Ldloc || ins.OpCode == OpCodes.Ldloc_S) && v != null)
            return v.Index;
        return null;
    }

    private static int? TryGetStlocIndex(Instruction ins)
    {
        if (ins.OpCode == OpCodes.Stloc_0) return 0;
        if (ins.OpCode == OpCodes.Stloc_1) return 1;
        if (ins.OpCode == OpCodes.Stloc_2) return 2;
        if (ins.OpCode == OpCodes.Stloc_3) return 3;
        VariableDefinition v = ins.Operand as VariableDefinition;
        if ((ins.OpCode == OpCodes.Stloc || ins.OpCode == OpCodes.Stloc_S) && v != null)
            return v.Index;
        return null;
    }

    private static List<MethodDefinition> FindMethodsInHierarchy(TypeDefinition type, string name)
    {
        var result = new List<MethodDefinition>();
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (MethodDefinition m in cur.Methods)
            {
                if (m.Name == name) result.Add(m);
            }
            if (result.Count > 0) break;
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return result;
    }

    private static FieldDefinition FindFieldInHierarchy(TypeDefinition type, string name)
    {
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (FieldDefinition f in cur.Fields)
            {
                if (f.Name == name) return f;
            }
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return null;
    }

    private static PropertyDefinition FindPropertyInHierarchy(TypeDefinition type, string name)
    {
        TypeDefinition cur = type;
        while (cur != null)
        {
            foreach (PropertyDefinition p in cur.Properties)
            {
                if (p.Name == name) return p;
            }
            try { cur = cur.BaseType != null ? cur.BaseType.Resolve() : null; } catch { break; }
        }
        return null;
    }

    private static MethodDefinition FindEnumeratorMoveNext(MethodDefinition iteratorStarter)
    {
        if (!iteratorStarter.HasBody) return null;
        foreach (Instruction ins in iteratorStarter.Body.Instructions)
        {
            MethodReference ctor = ins.Operand as MethodReference;
            if (ins.OpCode == OpCodes.Newobj && ctor != null)
            {
                TypeDefinition nested = null;
                try { nested = ctor.DeclaringType.Resolve(); } catch { }
                if (nested != null && nested.Interfaces.Any(ii => ii.InterfaceType.FullName == "System.Collections.IEnumerator"))
                {
                    return nested.Methods.FirstOrDefault(m => m.Name == "MoveNext");
                }
            }
        }
        return null;
    }

    // Cecil's default resolver probes the current directory and the host GAC. Neither
    // is evidence for this game's ABI. Read only named assemblies from the two inputs.
    private sealed class InputResolver : IAssemblyResolver
    {
        private readonly string[] dirs;
        private readonly Dictionary<string, AssemblyDefinition> cache = new Dictionary<string, AssemblyDefinition>();
        public InputResolver(params string[] paths) { dirs = paths.Where(p => !string.IsNullOrEmpty(p)).ToArray(); }
        public void Add(AssemblyDefinition a) { cache[a.Name.FullName] = a; }
        public AssemblyDefinition Resolve(AssemblyNameReference r) { return Resolve(r, null); }
        public AssemblyDefinition Resolve(AssemblyNameReference r, ReaderParameters ignored)
        {
            AssemblyDefinition a;
            if (cache.TryGetValue(r.FullName, out a)) return a;
            if (string.IsNullOrEmpty(r.Name) || r.Name != Path.GetFileName(r.Name) || r.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid assembly name: " + r.Name);
            string found = null;
            foreach (string d in dirs)
            {
                string p = Path.Combine(d, r.Name + ".dll");
                if (!File.Exists(p)) continue;
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked assembly: " + p);
                if (found != null) throw new InvalidDataException("Duplicate assembly input: " + r.Name);
                found = p;
            }
            if (found == null) throw new FileNotFoundException("Missing required assembly: " + r.FullName);
            a = AssemblyDefinition.ReadAssembly(found, new ReaderParameters { AssemblyResolver = this, ReadSymbols = false });
            if (a.Name.FullName != r.FullName)
                throw new InvalidDataException("Assembly identity mismatch: expected " + r.FullName + ", got " + a.Name.FullName);
            Add(a);
            return a;
        }
        private List<TypeDefinition> namedTypes;
        internal List<object> ByName(string name)
        {
            if(name==null) return Unknown("null TypeByName name");
            if(namedTypes==null)
            {
                // Search metadata in the supplied ABI directories, never Assembly.Load(game).
                var modules=new Dictionary<string,ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
                foreach(var a in cache.Values) modules[Path.GetFullPath(a.MainModule.FileName)]=a.MainModule;
                foreach(var d in dirs) foreach(string p in Directory.GetFiles(d,"*.dll").OrderBy(s=>s,StringComparer.Ordinal))
                {
                    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) throw new IOException("Linked metadata: "+p);
                    if(!modules.ContainsKey(p)) modules[p]=ModuleDefinition.ReadModule(p,new ReaderParameters{AssemblyResolver=this,ReadSymbols=false});
                }
                namedTypes=modules.Values.SelectMany(mod=>mod.GetTypes()).ToList();
            }
            var hits=namedTypes.Where(t=>t.FullName==name.Replace('+','/')).ToList();
            if(hits.Count==0) hits=namedTypes.Where(t=>t.Name==name).ToList();
            return hits.Count==1?One(hits[0]):Unknown((hits.Count==0?"missing":"ambiguous")+" metadata TypeByName("+name+")");
        }
        public void Dispose() { foreach (var a in cache.Values) a.Dispose(); }
    }

    // Backward, demand-driven stack/definition slices across the actual IL control
    // flow. -1 is an *additional unknown possibility*, never a discarded edge.
    private sealed class Flow
    {
        internal readonly MethodDefinition Method;
        internal readonly Instruction[] Il;
        internal readonly Dictionary<Instruction,int> Ix = new Dictionary<Instruction,int>();
        private readonly List<int>[] prev, exceptions;
        private readonly bool[] handler;
        private readonly bool[] reachable;
        internal bool Reaches(int i) { return reachable==null || reachable[i]; }
        private readonly Dictionary<long,int[]> cache = new Dictionary<long,int[]>();
        public Flow(MethodDefinition m, Dictionary<int,bool> branches = null)
        {
            Method = m; Il = m.Body.Instructions.ToArray();
            prev = new List<int>[Il.Length]; exceptions = new List<int>[Il.Length]; handler = new bool[Il.Length];
            for (int i = 0; i < Il.Length; ++i) { Ix[Il[i]]=i; prev[i]=new List<int>(); exceptions[i]=new List<int>(); }
            for (int i = 0; i < Il.Length; ++i)
            {
                Instruction ins = Il[i];
                FlowControl f = ins.OpCode.FlowControl;
                var target = ins.Operand as Instruction;
                var targets = ins.Operand as Instruction[];
                bool take=false, fixedBranch=branches!=null && branches.TryGetValue(i,out take);
                if (target != null && (!fixedBranch || take)) prev[Ix[target]].Add(i);
                if (targets != null) foreach (var t in targets) prev[Ix[t]].Add(i);
                if ((!fixedBranch || !take) && i+1 < Il.Length && f != FlowControl.Branch && f != FlowControl.Return && f != FlowControl.Throw && ins.OpCode != OpCodes.Jmp)
                    prev[i+1].Add(i);
            }
            foreach (var eh in m.Body.ExceptionHandlers)
            {
                int start=Ix[eh.TryStart], end=eh.TryEnd == null ? Il.Length : Ix[eh.TryEnd];
                foreach (var h in new[] { eh.HandlerStart, eh.FilterStart }.Where(h => h!=null))
                {
                    int n=Ix[h]; handler[n]=true;
                    for (int j=start; j<end; ++j) exceptions[n].Add(j);
                }
            }
            if (branches!=null && branches.Count!=0)
            {
                // Cutting a conditional edge must also remove its dead predecessor blocks.
                var next=new List<int>[Il.Length];
                for(int i=0;i<Il.Length;++i) next[i]=new List<int>();
                for(int i=0;i<Il.Length;++i)
                {
                    foreach(int j in prev[i]) next[j].Add(i);
                    foreach(int j in exceptions[i]) next[j].Add(i);
                }
                reachable=new bool[Il.Length];var q=new Queue<int>();q.Enqueue(0);reachable[0]=true;
                while(q.Count!=0) foreach(int j in next[q.Dequeue()])
                    if(!reachable[j]) {reachable[j]=true;q.Enqueue(j);}
                for(int i=0;i<Il.Length;++i)
                {
                    prev[i].RemoveAll(j=>!reachable[j]);
                    exceptions[i].RemoveAll(j=>!reachable[j]);
                }
            }
        }
        internal bool MustPass(int use,int test,int stop=-1)
        {
            var todo=new Stack<int>();var seen=new HashSet<int>();todo.Push(use);
            while(todo.Count!=0)
            {
                int k=todo.Pop();if(k==test || !seen.Add(k)) continue;
                if(k==0 || k==stop || (prev[k].Count==0 && exceptions[k].Count==0)) return false;
                foreach(int j in prev[k]) todo.Push(j);foreach(int j in exceptions[k]) todo.Push(j);
            }
            return true;
        }
        internal bool CanPrecede(int first,int second)
        {
            var todo=new Stack<int>();var seen=new HashSet<int>();todo.Push(second);
            while(todo.Count!=0)
            {
                int current=todo.Pop();
                if(current==first) return true;
                if(!seen.Add(current)) continue;
                foreach(int parent in prev[current]) todo.Push(parent);
                foreach(int parent in exceptions[current]) todo.Push(parent);
            }
            return false;
        }
        internal int[] Stack(int at, int depth) { return Trace(at, depth, false); }
        internal int[] Locals(int at, int local) { return Trace(at, local, true); }
        private int[] Trace(int at,int slot,bool local)
        {
            long key=((long)at<<32) | (uint)(local ? -1-slot : slot);
            int[] hit; if (cache.TryGetValue(key,out hit)) return hit;
            var result=new HashSet<int>(); var seen=new HashSet<long>(); var work=new Stack<KeyValuePair<int,int>>();
            work.Push(new KeyValuePair<int,int>(at,slot));
            while (work.Count != 0)
            {
                var w=work.Pop(); int p=w.Key, n=w.Value;
                if (p<0 || n<0 || (!local && n>Method.Body.MaxStackSize+2)) { result.Add(-1); continue; }
                long id=((long)p<<32)|(uint)n;
                if (!seen.Add(id)) continue;
                if (seen.Count>200000 || result.Count>256) { result.Add(-1); break; }
                if (p==0 || (!local && handler[p])) result.Add(-1);
                if (local) foreach (int j in exceptions[p]) work.Push(new KeyValuePair<int,int>(j,n));
                foreach (int j in prev[p])
                {
                    Instruction ins=Il[j];
                    if (local)
                    {
                        if (TryGetStlocIndex(ins)==n) {result.Add(j); continue;}
                        if ((ins.OpCode==OpCodes.Ldloca || ins.OpCode==OpCodes.Ldloca_S) && ((VariableDefinition)ins.Operand).Index==n)
                            result.Add(-1);
                        if (ins.OpCode==OpCodes.Leave || ins.OpCode==OpCodes.Leave_S)
                        {
                            // A finally can alter a local on the implicit leave path.
                            foreach (var eh in Method.Body.ExceptionHandlers)
                                if (eh.HandlerType==ExceptionHandlerType.Finally && j>=Ix[eh.TryStart] && (eh.TryEnd==null || j<Ix[eh.TryEnd]))
                                    for (int k=Ix[eh.HandlerStart]; k<(eh.HandlerEnd==null?Il.Length:Ix[eh.HandlerEnd]); ++k)
                                        if (TryGetStlocIndex(Il[k])==n || ((Il[k].OpCode==OpCodes.Ldloca || Il[k].OpCode==OpCodes.Ldloca_S) && ((VariableDefinition)Il[k].Operand).Index==n)) result.Add(-1);
                        }
                        work.Push(new KeyValuePair<int,int>(j,n)); continue;
                    }
                    if (ins.OpCode==OpCodes.Dup) {work.Push(new KeyValuePair<int,int>(j, n<2 ? 0 : n-1)); continue;}
                    if (ins.OpCode==OpCodes.Calli || ins.OpCode==OpCodes.Jmp || ins.OpCode==OpCodes.Leave || ins.OpCode==OpCodes.Leave_S) {result.Add(-1); continue;}
                    int pushed=GetPushDelta(ins), popped=GetPopDelta(ins);
                    if (n<pushed) result.Add(j);
                    else work.Push(new KeyValuePair<int,int>(j,n-pushed+popped));
                }
            }
            if (result.Count==0) result.Add(-1);
            return cache[key]=result.OrderBy(x=>x).ToArray();
        }
    }

    private sealed class Site
    {
        internal MethodDefinition M;
        internal int I;
        internal string Label { get { return M.FullName + " IL_" + M.Body.Instructions[I].Offset.ToString("X4"); } }
    }
    private sealed class Frame
    {
        internal Flow F;
        internal Frame Parent;
        internal Site Call;
        internal readonly Dictionary<int,List<object>> Memo = new Dictionary<int,List<object>>();
        internal readonly HashSet<int> Busy = new HashSet<int>();
    }
    private sealed class SignatureGap
    {
        internal readonly string Why;
        internal SignatureGap(string why) { Why=why; }
        public override string ToString() {return Why;}
        public override bool Equals(object x) { var g=x as SignatureGap; return g!=null && g.Why==Why; }
        public override int GetHashCode() { return Why.GetHashCode(); }
    }
    private sealed class ObjectOf { internal TypeDefinition Type; }
    private sealed class DelegateTo { internal MethodDefinition Method; }
    private sealed class ValuesArray
    {
        internal List<object>[] Items;
        internal bool Reflected;
        internal string Query;
        public override string ToString() {return "["+string.Join(",",Items.Select(e=>e==null?"?":string.Join("|",e.Select(x=>x==null?"null":x.ToString()))))+"]";}
    }
    private static List<object> One(object o) { return new List<object> { o }; }
    private static List<object> Unknown(string why) { return One(new SignatureGap(why)); }
    private static void Join(List<object> to, IEnumerable<object> from)
    {
        foreach (object o in from) if (!to.Contains(o)) to.Add(o);
    }
    private static int? Number(Instruction i)
    {
        if (i.OpCode.Code>=Code.Ldc_I4_0 && i.OpCode.Code<=Code.Ldc_I4_8) return (int)i.OpCode.Code-(int)Code.Ldc_I4_0;
        if (i.OpCode==OpCodes.Ldc_I4_M1) return -1;
        if (i.OpCode==OpCodes.Ldc_I4 || i.OpCode==OpCodes.Ldc_I4_S) return Convert.ToInt32(i.Operand);
        return null;
    }
    private static int? ArgIndex(Instruction i, MethodDefinition m)
    {
        if (i.OpCode.Code>=Code.Ldarg_0 && i.OpCode.Code<=Code.Ldarg_3)
            return (int)i.OpCode.Code-(int)Code.Ldarg_0-(m.HasThis?1:0);
        if (i.OpCode==OpCodes.Ldarg || i.OpCode==OpCodes.Ldarg_S) return ((ParameterDefinition)i.Operand).Index;
        return null;
    }
    private sealed class OpenFrame : Exception { internal Frame Open; internal OpenFrame(Frame f) { Open=f; } }

    private sealed class Contracts
    {
        private readonly Dictionary<MethodDefinition,Flow> flows = new Dictionary<MethodDefinition,Flow>();
        private readonly Dictionary<MethodDefinition,List<Site>> callers = new Dictionary<MethodDefinition,List<Site>>();
        private readonly Dictionary<FieldDefinition,List<Site>> reads = new Dictionary<FieldDefinition,List<Site>>();
        private readonly Dictionary<FieldDefinition,bool> frozenArrays = new Dictionary<FieldDefinition,bool>();
        private readonly Dictionary<FieldDefinition,List<Site>> writes = new Dictionary<FieldDefinition,List<Site>>();
        private readonly Dictionary<MethodDefinition,List<Site>> delegates = new Dictionary<MethodDefinition,List<Site>>();
        private readonly InputResolver resolver;
        private readonly bool showPairs;
        private readonly HashSet<MethodDefinition> addressed = new HashSet<MethodDefinition>();
        private readonly HashSet<FieldDefinition> fieldAddress = new HashSet<FieldDefinition>();
        private readonly List<Issue> issues;
        private readonly HashSet<string> seenIssues = new HashSet<string>();
        private readonly Dictionary<string,string> registrations = new Dictionary<string,string>();
        private readonly Dictionary<string,List<StateUse>> state = new Dictionary<string,List<StateUse>>();
        private readonly Dictionary<string,int> roleCounts = new Dictionary<string,int>();
        private int sites;
        internal int SiteCount {get{return sites;}}
        private sealed class Work
        {
            internal List<Site> Chain;
            internal Dictionary<string,int> Choice;
        }
        private sealed class Split : Exception
        {
            internal string Key;internal int First,End;
        }
        private Dictionary<string,int> choice;
        private readonly Dictionary<string,MethodDefinition> firstMatches=new Dictionary<string,MethodDefinition>(StringComparer.Ordinal);
        private readonly HashSet<string> orderedSearches=new HashSet<string>(StringComparer.Ordinal);
        private Site activeSite;
        private readonly Dictionary<string,int> duplicateIterations=new Dictionary<string,int>();
        private bool summarizeInstructions;
        private int SelectIndex(Flow g,int store,int first,int end)
        {
            string key=g.Method.FullName+"@"+store;int value;
            if(choice.TryGetValue(key,out value))return value;
            throw new Split{Key=key,First=first,End=end};
        }
        private static void Index<K>(Dictionary<K,List<Site>> map, K key, Site s)
        {
            List<Site> list; if (!map.TryGetValue(key,out list)) map.Add(key,list=new List<Site>()); list.Add(s);
        }
        public Contracts(IEnumerable<TypeDefinition> types, List<Issue> report, InputResolver inputs, bool traces)
        {
            issues=report;resolver=inputs;showPairs=traces;
            foreach (var t in types) foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                var il=m.Body.Instructions;
                for (int i=0;i<il.Count;++i)
                {
                    var o=il[i]; var mr=o.Operand as MethodDefinition; var fr=o.Operand as FieldDefinition;
                    // MemberRefs are used for some generic/nested in-module calls.
                    var refM=o.Operand as MethodReference;
                    if (mr==null && refM!=null && refM.DeclaringType.Scope==m.Module) mr=refM.Resolve();
                    var refF=o.Operand as FieldReference;
                    if (fr==null && refF!=null && refF.DeclaringType.Scope==m.Module) fr=refF.Resolve();
                    if (mr!=null)
                    {
                        if (o.OpCode==OpCodes.Ldftn || o.OpCode==OpCodes.Ldvirtftn) {addressed.Add(mr);Index(delegates,mr,new Site{M=m,I=i});}
                        if (o.OpCode==OpCodes.Call || o.OpCode==OpCodes.Callvirt || o.OpCode==OpCodes.Newobj)
                            Index(callers,mr,new Site{M=m,I=i});
                    }
                    if (fr!=null)
                    {
                        if (o.OpCode==OpCodes.Ldsfld) Index(reads,fr,new Site{M=m,I=i});
                        if (o.OpCode==OpCodes.Stsfld || o.OpCode==OpCodes.Stfld) Index(writes,fr,new Site{M=m,I=i});
                        if (o.OpCode==OpCodes.Ldsflda || o.OpCode==OpCodes.Ldflda) fieldAddress.Add(fr);
                    }
                }
            }
        }
        private Flow G(MethodDefinition m)
        {
            Flow f; if (!flows.TryGetValue(m,out f)) flows[m]=f=new Flow(m); return f;
        }
        private void Issue(string cat,string loc,string msg,Site registration=null)
        {
            if (seenIssues.Add(cat+"|"+loc+"|"+msg)) issues.Add(new Issue{Severity="ERROR",Category=cat,Location=loc,Message=msg,Registration=registration});
        }
        private List<object> From(Frame f,int i,int depth)
        {
            var v=new List<object>(); foreach (int p in f.F.Stack(i,depth)) Join(v,Eval(f,p)); return v;
        }
        private List<object> Argument(Frame f,int i,int arg)
        {
            var m=(MethodReference)f.F.Il[i].Operand; return From(f,i,m.Parameters.Count-1-arg);
        }
        private List<object> Eval(Frame f,int i)
        {
            if (i<0) return Unknown("unknown reaching definition");
            List<object> hit; if (f.Memo.TryGetValue(i,out hit)) return hit;
            if (f.Busy.Count>128 || !f.Busy.Add(i)) return Unknown("cyclic or excessive value flow");
            try { return f.Memo[i]=Value(f,i); } finally { f.Busy.Remove(i); }
        }
        private List<object> Value(Frame f,int i)
        {
            Flow g=f.F; var ins=g.Il[i]; var op=ins.OpCode; var m=g.Method;
            if (op==OpCodes.Ldnull) return One(null);
            if (op==OpCodes.Ldstr) return One(ins.Operand);
            int? num=Number(ins); if (num.HasValue) return One(num.Value);
            if (op==OpCodes.Ldtoken) return One(ins.Operand);
            int? loc=TryGetLdlocIndex(ins);
            if (loc.HasValue)
            {
                if(choice!=null)
                {
                    var accumulated=NestedChoice(f,i,loc.Value);if(accumulated!=null)return accumulated;
                    int? index=Iteration(f,i,loc.Value);if(index.HasValue)return One(index.Value);
                }
                var v=new List<object>();
                int[] stores=g.Locals(i,loc.Value);
                foreach (int store in stores) Join(v,store<0?Unknown("V_"+loc+" has unknown incoming store"):From(f,store,0));
                if(choice!=null && v.Count>1 && v.Contains(null) && NonNullAt(g,i,loc.Value,stores))v.Remove(null);
                return v;
            }
            int? arg=ArgIndex(ins,m);
            if (arg.HasValue)
            {
                if (arg<0) return m.DeclaringType.IsSealed ? One(new ObjectOf{Type=m.DeclaringType}) : Unknown("open this");
                if (g.Il.Any(o=>(o.OpCode==OpCodes.Starg || o.OpCode==OpCodes.Starg_S || o.OpCode==OpCodes.Ldarga || o.OpCode==OpCodes.Ldarga_S) &&
                    ((ParameterDefinition)o.Operand).Index==arg.Value)) return Unknown("mutable formal "+m.Parameters[arg.Value].Name);
                if (f.Call==null)
                {
                    List<Site> supplied;
                    if ((m.IsPrivate || (m.DeclaringType.IsNestedPrivate && m.IsAssembly)) && !m.IsVirtual && !addressed.Contains(m) && callers.TryGetValue(m,out supplied) && supplied.Count!=0) throw new OpenFrame(f);
                    return Unknown("open formal "+m.Name+"."+m.Parameters[arg.Value].Name);
                }
                return Argument(f.Parent,f.Call.I,arg.Value);
            }
            if(op==OpCodes.Ldlen)return From(f,i,0).Select(x=>x is ValuesArray?(object)((ValuesArray)x).Items.Length:new SignatureGap("open array length")).ToList();
            if(op==OpCodes.Conv_I4)return From(f,i,0).Select(x=>x is int?x:new SignatureGap("non-integral conversion")).ToList();
            if (op==OpCodes.Newarr) return ArrayValue(f,i);
            if (op==OpCodes.Ldelem_Ref || op==OpCodes.Ldelem_Any)
            {
                var arrays=From(f,i,1); var index=From(f,i,0); var v=new List<object>();
                foreach (object a in arrays)
                {
                    var av=a as ValuesArray; if (av==null) {Join(v,Unknown("array element: "+Describe(a)));continue;}
                    if(choice!=null && !av.Reflected && index.Count==1 && index[0] is int && CountedLoop(G(m),i))
                    {
                        int use=G(m).Stack(i,0)[0];int variable=TryGetLdlocIndex(G(m).Il[use]).Value;
                        int init=G(m).Locals(use,variable)[0];duplicateIterations[m.FullName+" IL_"+G(m).Il[init].Offset.ToString("X4")]=(int)index[0];
                    }
                    if(!av.Reflected && av.Items.All(e=>e!=null && e.Count==1 && (e[0] is string || e[0] is TypeReference || e[0] is MethodDefinition)) &&
                        av.Items.Select(e=>e[0] is TypeReference?TypeId((TypeReference)e[0]):Describe(e[0])).Distinct().Count()!=av.Items.Length && CountedLoop(G(m),i))
                    {
                        if(choice==null){Join(v,Unknown("repeated literal loop entries require iteration identity"));continue;}
                        if(index.Count!=1 || !(index[0] is int)){Join(v,Unknown("unproved repeated-loop index"));continue;}
                    }
                    if(av.Reflected && (choice==null || !OrderFree(f,i))) {Join(v,Unknown("runtime reflection order: "+av.Query));continue;}
                    if (index.All(x=>x is int)) foreach (int k in index.Cast<int>()) Join(v,k>=0 && k<av.Items.Length?av.Items[k]:Unknown("array index out of bounds"));
                    else if (!av.Reflected && CountedLoop(g,i)) foreach(var elem in av.Items) Join(v,elem);
                    else Join(v,Unknown("array index not proved to be a counted iteration"));
                }
                return v.Count==0?Unknown("empty element set"):v;
            }
            if(op==OpCodes.Ldloca || op==OpCodes.Ldloca_S)
            {
                int local=((VariableDefinition)ins.Operand).Index;
                if(m.Body.Variables[local].VariableType.FullName.StartsWith("System.Collections.Generic.List`1/Enumerator<",StringComparison.Ordinal))
                {
                    var stores=Enumerable.Range(0,g.Il.Length).Where(k=>TryGetStlocIndex(g.Il[k])==local).ToArray();
                    bool safe=true;
                    for(int k=0;k<g.Il.Length && safe;++k)
                    {
                        if((g.Il[k].OpCode!=OpCodes.Ldloca && g.Il[k].OpCode!=OpCodes.Ldloca_S) || ((VariableDefinition)g.Il[k].Operand).Index!=local)continue;
                        int use=k+1;if(use<g.Il.Length && g.Il[use].OpCode==OpCodes.Constrained)++use;
                        var c=use<g.Il.Length?g.Il[use].Operand as MethodReference:null;
                        safe=c!=null && c.Parameters.Count==0 && (g.Il[use].OpCode==OpCodes.Call || g.Il[use].OpCode==OpCodes.Callvirt) &&
                            ((c.DeclaringType.FullName==m.Body.Variables[local].VariableType.FullName && (c.Name=="get_Current" || c.Name=="MoveNext")) || c.FullName=="System.Void System.IDisposable::Dispose()");
                    }
                    if(safe && stores.Length==1 && g.MustPass(i,stores[0]))return From(f,stores[0],0);
                }
                return Unknown("addressed or escaping local");
            }
            if (op==OpCodes.Ldfld)
            {
                var fr=(FieldReference)ins.Operand;
                if(fr.DeclaringType.FullName=="HarmonyLib.CodeInstruction" && (fr.Name=="opcode" || fr.Name=="operand"))
                {
                    var list=new List<object>();
                    foreach(object x in From(f,i,0))
                    {
                        var il=x as Instruction;if(il==null){Join(list,Unknown("runtime instruction "+fr.Name+": "+Describe(x)));continue;}
                        var mr=il.Operand as MethodReference;
                        Join(list,One(fr.Name=="opcode"?(object)il.OpCode.Name:mr!=null?(object)mr.Resolve():il.Operand));
                    }
                    return list;
                }
                var fd=fr.Resolve();List<Site> ws,uses;int[] receiver=g.Stack(i,0);
                if(fd!=null && !fd.IsStatic && fd.DeclaringType==m.DeclaringType && fd.DeclaringType.IsNestedPrivate &&
                    fd.DeclaringType.IsSealed && fd.DeclaringType.CustomAttributes.Any(a=>a.AttributeType.FullName=="System.Runtime.CompilerServices.CompilerGeneratedAttribute") &&
                    (fd.FieldType.FullName=="System.Type" || fd.FieldType.FullName=="System.Reflection.MethodInfo") &&
                    receiver.Length==1 && receiver[0]>=0 && ArgIndex(g.Il[receiver[0]],m)==-1 && !fieldAddress.Contains(fd) &&
                    writes.TryGetValue(fd,out ws) && ws.Count==1 && delegates.TryGetValue(m,out uses) && uses.Count==1 && !callers.ContainsKey(m) && uses[0].M==ws[0].M)
                {
                    var src=G(ws[0].M);int link=uses[0].I,store=ws[0].I;var a=Origins(src,store,1);var b=Origins(src,link,0);
                    if(src.Il[link].OpCode==OpCodes.Ldftn && link+1<src.Il.Length && src.Il[link+1].OpCode==OpCodes.Newobj &&
                        a.Length==1 && a[0]>=0 && a.SequenceEqual(b) && src.Il[a[0]].OpCode==OpCodes.Newobj &&
                        ((MethodReference)src.Il[a[0]].Operand).DeclaringType.Resolve()==fd.DeclaringType && src.MustPass(link,store,a[0]))
                        return From(new Frame{F=src,Parent=f},store,0);
                }
                return Unknown("unproved captured field "+((FieldReference)ins.Operand).FullName);
            }
            if (op==OpCodes.Ldsfld)
            {
                var field=(FieldReference)ins.Operand;
                if(field.DeclaringType.FullName=="System.Reflection.Emit.OpCodes" && field.Name=="Ldftn")return One("ldftn");
                if (field.DeclaringType.FullName=="System.Type" && field.Name=="EmptyTypes") return One(new ValuesArray{Items=new List<object>[0]});
                var fd=field.Resolve(); List<Site> ws;
                // Exact lazy delegate cache: a single private writer; if cached skip only the same assignment.
                if (fd!=null && fd.IsStatic && fd.IsPrivate && !fieldAddress.Contains(fd) && writes.TryGetValue(fd,out ws) && ws.Count==1 && ws[0].M==m && ws[0].I==i-1 && i>=6 &&
                    g.Il[i-6].OpCode==OpCodes.Ldsfld && g.Il[i-6].Operand==field && (g.Il[i-5].OpCode==OpCodes.Brtrue || g.Il[i-5].OpCode==OpCodes.Brtrue_S) && g.Il[i-5].Operand==ins &&
                    g.Il[i-4].OpCode==OpCodes.Ldnull && g.Il[i-3].OpCode==OpCodes.Ldftn && g.Il[i-2].OpCode==OpCodes.Newobj) return From(f,i-1,0);
                if (fd!=null && ((fd.FieldType is ArrayType && !FrozenArray(fd)) || fd.FieldType.FullName=="HarmonyLib.HarmonyMethod")) return Unknown("field object contents not proved immutable: "+fd.FullName);
                if (fd!=null && fd.IsStatic && fd.IsInitOnly && !fieldAddress.Contains(fd) && writes.TryGetValue(fd,out ws) &&
                    ws.Count==1 && ws[0].M.IsConstructor && ws[0].M.IsStatic && ws[0].M.DeclaringType==fd.DeclaringType)
                {
                    if (f.F.Method==ws[0].M && i<=ws[0].I) return Unknown("static field read before initialization: "+fd.Name);
                    if (ChainContains(f,ws[0].M)) return Unknown("recursive static field: "+fd.Name);
                    return From(new Frame{F=G(ws[0].M),Parent=f},ws[0].I,0);
                }
                return Unknown("unproved static field "+field.FullName);
            }
            if (op==OpCodes.Castclass || op==OpCodes.Isinst)
            {
                // Do not turn a failed cast into a valid patch method. Only these reflection upcasts are lossless.
                string tn=((TypeReference)ins.Operand).FullName;
                var vals=From(f,i,0);
                if ((tn=="System.Reflection.MethodBase" || tn=="System.Reflection.MethodInfo") && vals.All(o=>o==null || (o is MethodDefinition && !((MethodDefinition)o).IsConstructor))) return vals;
                if(op==OpCodes.Isinst && tn=="System.Reflection.MethodInfo" && !vals.Any(x=>x is SignatureGap))return vals.Select(x=>x is MethodDefinition && !((MethodDefinition)x).IsConstructor?x:null).Distinct().ToList();
                return Unknown("unproved "+op.Name+" "+tn+" from "+string.Join("|",vals.Select(Describe)));
            }
            if (op==OpCodes.Ceq) return Compare(From(f,i,1),From(f,i,0),false);
            if (op==OpCodes.Ldftn) return One(((MethodReference)ins.Operand).Resolve());
            if (op==OpCodes.Or) {var l=From(f,i,1);var r=From(f,i,0);if(l.Count==1 && r.Count==1 && l[0] is int && r[0] is int) return One((int)l[0]|(int)r[0]);}
            if (op!=OpCodes.Call && op!=OpCodes.Callvirt && op!=OpCodes.Newobj) return Unknown("unsupported producer "+op.Name);
            var callee=(MethodReference)ins.Operand;
            string dn=callee.DeclaringType.FullName, n=callee.Name;
            if(dn=="System.Reflection.MethodBase" && n=="get_IsStatic")return From(f,i,0).Select(x=>x is MethodDefinition?(object)(((MethodDefinition)x).IsStatic?1:0):new SignatureGap("open method staticness")).ToList();
            if(dn=="System.Reflection.MethodBase" && (n=="get_IsAbstract" || n=="get_ContainsGenericParameters" || n=="GetMethodBody"))
            {
                var ms=From(f,i,0);
                return ms.Select(x=>{var d=x as MethodDefinition;if(d==null)return (object)new SignatureGap(n+": "+Describe(x));
                    if(n=="GetMethodBody")return d.HasBody?(object)d.Body:null;
                    return (object)((n=="get_IsAbstract"?d.IsAbstract:d.HasGenericParameters || d.DeclaringType.HasGenericParameters)?1:0);}).ToList();
            }
            if(dn=="HarmonyLib.CodeInstructionExtensions" && n=="Calls" && callee.Parameters.Count==2)
            {
                var wanted=Argument(f,i,1);List<object> insns;
                bool old=summarizeInstructions;summarizeInstructions=true;
                try{insns=Argument(f,i,0);}finally{summarizeInstructions=old;}
                if(wanted.Count!=1 || !(wanted[0] is MethodDefinition) || !insns.All(v=>v is Instruction))return Unknown("open original call predicate");
                var want=MethodId((MethodDefinition)wanted[0]);return insns.Cast<Instruction>().Select(v=>
                    (object)((v.OpCode==OpCodes.Call || v.OpCode==OpCodes.Callvirt) && v.Operand is MethodReference && MethodId(((MethodReference)v.Operand).Resolve())==want?1:0)).Distinct().ToList();
            }
            if(dn=="System.Reflection.Assembly" && n=="GetTypes")
                return Unknown("runtime Assembly.GetTypes("+string.Join("|",From(f,i,0).Select(Describe))+")");
            if(dn=="System.AppDomain" && n=="GetAssemblies")return Unknown("AppDomain.GetAssemblies()");
            if(dn=="System.Reflection.ReflectionTypeLoadException" && n=="get_Types")return Unknown("ReflectionTypeLoadException.Types");
            if(dn=="HarmonyLib.AccessTools" && n=="GetDeclaredMethods")return MetadataSequence(Argument(f,i,0),One(62),"GetMethods");
            if(dn=="HarmonyLib.PatchProcessor" && n=="GetOriginalInstructions" && callee.Parameters.Count==2 && OnlyNull(Argument(f,i,1)))
            {
                var ms=Argument(f,i,0);
                if(ms.Count==1 && ms[0] is MethodDefinition && ((MethodDefinition)ms[0]).HasBody)
                {
                    var target=(MethodDefinition)ms[0];
                    return One(new ValuesArray{Items=target.Body.Instructions.Select(x=>One(x)).ToArray(),Query="original IL "+target.FullName});
                }
                return Unknown("runtime original instructions: "+string.Join("|",ms.Select(Describe)));
            }
            if(dn.StartsWith("System.Collections.Generic.List`1<",StringComparison.Ordinal))
            {
                if(n==".ctor" && !callee.Parameters.Any(p=>p.ParameterType.FullName!="System.Int32"))
                    return ListContents(f,i);
                if(n=="GetEnumerator")return From(f,i,0);
                if(n=="get_Item")return ListElement(f,i,From(f,i,1),true);
            }
            if(dn.StartsWith("System.Collections.Generic.List`1/Enumerator<",StringComparison.Ordinal) && n=="get_Current")return ListElement(f,i,From(f,i,0),false);
            if((dn=="System.String" || dn=="System.Type" || dn=="System.Reflection.Emit.OpCode") && (n=="op_Equality" || n=="op_Inequality") && callee.Parameters.Count==2)
                return Compare(Argument(f,i,0),Argument(f,i,1),n=="op_Inequality",dn!="System.Type");
            if(dn=="System.String" && n=="IsNullOrEmpty" && callee.Parameters.Count==1)
                return Argument(f,i,0).Select(x=>x==null || x is string?(object)(string.IsNullOrEmpty((string)x)?1:0):new SignatureGap("nonliteral string")).ToList();
            if (dn=="System.Object" && n=="GetType") return From(f,i,0).Select(x=>x is ObjectOf?(object)((ObjectOf)x).Type:new SignatureGap("open runtime type")).ToList();
            if (dn.StartsWith("System.Func`1<",StringComparison.Ordinal) && n==".ctor" && OnlyNull(Argument(f,i,0)))
                return Argument(f,i,1).Select(x=>x is MethodDefinition && ((MethodDefinition)x).IsStatic?(object)new DelegateTo{Method=(MethodDefinition)x}:new SignatureGap("open delegate")).ToList();
            if (dn.StartsWith("System.Func`1<",StringComparison.Ordinal) && n=="Invoke")
            {
                var values=new List<object>();
                foreach(object o in From(f,i,0))
                {
                    var d=o as DelegateTo;if(d==null || d.Method.Parameters.Count!=0 || !d.Method.HasBody || ChainContains(f,d.Method)) {Join(values,Unknown("delegate: "+Describe(o)));continue;}
                    var df=new Frame{F=G(d.Method),Parent=f}; for(int k=0;k<df.F.Il.Length;++k) if(df.F.Il[k].OpCode==OpCodes.Ret) Join(values,From(df,k,0));
                }
                return values;
            }
            if(dn=="System.Type" && (n=="GetMethods" || n=="GetNestedTypes") && callee.Parameters.Count==1 && callee.Parameters[0].ParameterType.FullName=="System.Reflection.BindingFlags")
                return MetadataSequence(From(f,i,1),Argument(f,i,0),n);
            if(dn=="System.Reflection.MemberInfo" && n=="get_Name")
                return From(f,i,0).Select(x=>x is MemberReference?(object)((MemberReference)x).Name:new SignatureGap("member name: "+Describe(x))).ToList();
            if(dn=="System.Reflection.MethodInfo" && n=="get_ReturnType")
                return From(f,i,0).Select(x=>x is MethodDefinition?(object)((MethodDefinition)x).ReturnType:new SignatureGap("return type: "+Describe(x))).ToList();
            if(dn=="System.Reflection.MethodBase" && n=="GetParameters")
                return From(f,i,0).Select(x=>x is MethodDefinition?(object)new ValuesArray{Items=((MethodDefinition)x).Parameters.Select(p=>One(p)).ToArray()}:new SignatureGap("parameters: "+Describe(x))).ToList();
            if(dn=="System.Reflection.ParameterInfo" && n=="get_ParameterType")
                return From(f,i,0).Select(x=>x is ParameterDefinition?(object)((ParameterDefinition)x).ParameterType:new SignatureGap("parameter type: "+Describe(x))).ToList();
            if(dn=="System.Type" && n=="IsAssignableFrom")
            {
                var dst=From(f,i,1);var src=Argument(f,i,0);
                if(dst.Count==1 && dst[0] is TypeReference && src.Count==1 && src[0] is TypeReference)
                    {
                    var d=(TypeReference)dst[0];var s=(TypeReference)src[0];
                    if(!Same(d,s) && (d is TypeSpecification || s is TypeSpecification || d is GenericParameter || s is GenericParameter))
                    {
                        // A closed generic value has exactly its definition's nominal non-generic
                        // ancestors. Do not apply that erasure to a generic destination, variance,
                        // arrays or an unconstrained parameter.
                        if(!(s is GenericInstanceType) || d is TypeSpecification || d is GenericParameter || d.Resolve().HasGenericParameters)return Unknown("constructed assignability");
                        var work=new Stack<TypeReference>();var visited=new HashSet<string>();work.Push(s);
                        while(work.Count!=0)
                        {
                            var item=work.Pop();if(item is GenericParameter)return Unknown("unbound assignability");
                            var nominal=item.Resolve();if(nominal==null)return Unknown("unresolved base type");
                            if(!visited.Add(TypeId(nominal)))continue;if(Same(d,nominal))return One(1);
                            if(nominal.BaseType!=null)work.Push(nominal.BaseType);foreach(var it in nominal.Interfaces)work.Push(it.InterfaceType);
                        }
                        return One(0);
                    }
                    return One(Accepts(d,s)?1:0);
                }
                return Unknown("open assignability");
            }
            if(dn=="System.String" && n=="StartsWith" && callee.Parameters.Count==2 && callee.Parameters[1].ParameterType.FullName=="System.StringComparison")
            {
                var s=From(f,i,2);var a=Argument(f,i,0);var cmp=Argument(f,i,1);
                if(s.Count==1 && s[0] is string && a.Count==1 && a[0] is string && cmp.SequenceEqual(One((int)StringComparison.Ordinal)))
                    return One(((string)s[0]).StartsWith((string)a[0],StringComparison.Ordinal)?1:0);
                return Unknown("open string prefix");
            }
            if(dn=="System.String" && n=="Concat" && callee.Parameters.All(p=>p.ParameterType.FullName=="System.String"))
            {
                var ss=new List<string>();
                for(int k=0;k<callee.Parameters.Count;++k){var v=Argument(f,i,k);if(v.Count!=1 || v[0]!=null && !(v[0] is string))return Unknown("open concatenation");ss.Add((string)v[0]);}
                return One(string.Concat(ss.ToArray()));
            }
            if(dn=="HarmonyLib.AccessTools" && n=="Field" && callee.Parameters.Count==2 && callee.Parameters[0].ParameterType.FullName=="System.Type")
            {
                var owners=Argument(f,i,0);var names=Argument(f,i,1);
                if(owners.Count!=1 || !(owners[0] is TypeReference) || names.Count!=1 || !(names[0] is string)) return Unknown("unproved field operands");
                var field=FindFieldInHierarchy(((TypeReference)owners[0]).Resolve(),(string)names[0]);
                return field==null?Unknown("missing field "+owners[0]+"::"+names[0]):One(field);
            }
            if(dn=="System.Reflection.FieldInfo" && n=="get_FieldType")
                return From(f,i,0).Select(x=>x is FieldDefinition?(object)((FieldDefinition)x).FieldType:new SignatureGap("field type: "+Describe(x))).ToList();
            if (dn=="System.Type" && n=="get_Assembly") return From(f,i,0).Select(x=>x is TypeReference?(object)((TypeReference)x).Resolve().Module.Assembly:new SignatureGap("unknown assembly")).ToList();
            if (dn=="System.Reflection.Assembly" && n=="GetType" && callee.Parameters.Count==1)
            {
                var asm=From(f,i,1);var names=Argument(f,i,0);
                if(asm.Count!=1 || !(asm[0] is AssemblyDefinition) || names.Count!=1 || !(names[0] is string)) return Unknown("unknown assembly type lookup");
                var found=((AssemblyDefinition)asm[0]).MainModule.GetType(((string)names[0]).Replace('+','/'));return found==null?Unknown("missing assembly type "+names[0]):One(found);
            }
            if (dn=="HarmonyLib.AccessTools" && n=="TypeByName" && callee.Parameters.Count==1)
            {
                var v=new List<object>();
                foreach(object x in Argument(f,i,0)) Join(v,x is string?resolver.ByName((string)x):Unknown("TypeByName argument: "+Describe(x)));
                return v;
            }
            if (dn=="HarmonyLib.AccessTools" && n=="Inner")
            {
                var owner=Argument(f,i,0); var names=Argument(f,i,1);
                if(owner.Count!=1 || !(owner[0] is TypeReference) || names.Count!=1 || !(names[0] is string)) return Unknown("unknown nested type lookup");
                var ds=((TypeReference)owner[0]).Resolve().NestedTypes.Where(t=>t.Name==(string)names[0]).ToArray();return ds.Length==1?One(ds[0]):Unknown("missing/ambiguous nested type "+names[0]);
            }
            if (dn=="System.Type" && n=="GetTypeFromHandle") return Argument(f,i,0);
            if (dn=="System.Reflection.MethodBase" && n=="GetMethodFromHandle")
                return Argument(f,i,0).Select(x=> x is MethodReference?(object)((MethodReference)x).Resolve():new SignatureGap("method handle")).ToList();
            if (dn=="System.Type" && n=="MakeByRefType") return From(f,i,0).Select(x=>x is TypeReference?(object)new ByReferenceType((TypeReference)x):new SignatureGap("byref type")).ToList();
            if (dn=="HarmonyLib.AccessTools" && n=="EnumeratorMoveNext")
            {
                var v=new List<object>();
                foreach (object x in Argument(f,i,0))
                {
                    var starter=x as MethodDefinition;
                    if (starter==null || !starter.HasBody) {Join(v,Unknown("iterator: "+Describe(x)));continue;}
                    var ctor=starter.Body.Instructions.FirstOrDefault(o=>o.OpCode==OpCodes.Newobj);
                    TypeDefinition t=ctor==null?null:((MethodReference)ctor.Operand).DeclaringType.Resolve();
                    var next=t==null?null:t.Methods.Where(a=>a.Name=="MoveNext" && !a.IsStatic && a.Parameters.Count==0 && a.ReturnType.FullName=="System.Boolean").ToArray();
                    if (t==null || next.Length!=1 || !t.Interfaces.Any(a=>a.InterfaceType.FullName=="System.Collections.IEnumerator"))
                        Join(v,Unknown("no unique iterator MoveNext on "+starter.FullName));
                    else Join(v,One(next[0]));
                }
                return v;
            }
            if (dn=="HarmonyLib.AccessTools" && (n=="Method" || n=="DeclaredMethod" || n=="PropertyGetter" || n=="PropertySetter") && callee.Parameters.Count>=2 && callee.Parameters[0].ParameterType.FullName=="System.Type")
            {
                if (callee.Parameters.Count>3 && !OnlyNull(Argument(f,i,3))) return Unknown("generic method construction");
                return Lookup(Argument(f,i,0),Argument(f,i,1),callee.Parameters.Count>2?Argument(f,i,2):One(null),
                    One(n=="DeclaredMethod"?62:60),n,false);
            }
            if (dn=="System.Type" && n=="GetMethod")
            {
                var flags=One(28); var sig=One(null);
                for (int k=1;k<callee.Parameters.Count;++k)
                {
                    string t=callee.Parameters[k].ParameterType.FullName;
                    if (t=="System.Reflection.BindingFlags") flags=Argument(f,i,k);
                    else if (t=="System.Type[]") sig=Argument(f,i,k);
                    else if ((t=="System.Reflection.Binder" || t=="System.Reflection.ParameterModifier[]") && OnlyNull(Argument(f,i,k))) {}
                    else return Unknown("unsupported GetMethod parameter: "+t);
                }
                return Lookup(From(f,i,callee.Parameters.Count),Argument(f,i,0),sig,flags,n,true);
            }
            if (dn=="HarmonyLib.HarmonyMethod" && n==".ctor")
            {
                int methodStore=-1;
                for(int j=0;j<g.Il.Length;++j)
                {
                    if(g.Il[j].OpCode!=OpCodes.Stfld)continue;
                    var field=(FieldReference)g.Il[j].Operand;
                    if(field.DeclaringType.FullName!=dn || !Derived(g,j,1,i))continue;
                    if(field.Name=="priority" || field.Name=="before" || field.Name=="after" || field.Name=="debug" || field.Name=="wrapTryCatch")continue;
                    if(field.Name!="method" || methodStore>=0) return Unknown("mutable HarmonyMethod."+field.Name);
                    methodStore=j;
                }
                for (int k=i+1;k<g.Il.Length && g.Il[k].OpCode==OpCodes.Dup;)
                {
                    int end=k+1;
                    while (end<g.Il.Length && g.Il[end].OpCode!=OpCodes.Stfld && g.Il[end].OpCode.FlowControl==FlowControl.Next) ++end;
                    if (end>=g.Il.Length || g.Il[end].OpCode!=OpCodes.Stfld) break;
                    var fd=(FieldReference)g.Il[end].Operand;
                    if (fd.DeclaringType.FullName!=dn) break;
                    if (fd.Name=="method" && end==methodStore) return From(f,end,0).Select(x=>x??new SignatureGap("null initialized method")).ToList();
                    if (fd.Name!="priority" && fd.Name!="before" && fd.Name!="after" && fd.Name!="debug" && fd.Name!="wrapTryCatch")
                        return Unknown("unsupported HarmonyMethod initializer: "+fd.Name);
                    k=end+1;
                }
                if(methodStore>=0) return Unknown("nonlocal HarmonyMethod.method mutation");
                if (callee.Parameters.Count>0 && callee.Parameters[0].ParameterType.FullName=="System.Reflection.MethodInfo")
                    return Argument(f,i,0).Select(x=>x??new SignatureGap("null HarmonyMethod.method")).ToList();
                if (callee.Parameters.Count==3 && callee.Parameters[0].ParameterType.FullName=="System.Type")
                    return Lookup(Argument(f,i,0),Argument(f,i,1),Argument(f,i,2),One(60),"Method",false);
                return Unknown("unresolved HarmonyMethod initializer");
            }
            var def=callee.DeclaringType.Scope==m.Module?callee.Resolve():null;
            if (def!=null && def.HasBody && (!def.IsVirtual || def.IsFinal || op==OpCodes.Call) && op!=OpCodes.Newobj &&
                (callee.ReturnType.FullName=="System.Reflection.MethodInfo" || callee.ReturnType.FullName=="System.Reflection.MethodBase" ||
                 callee.ReturnType.FullName=="HarmonyLib.HarmonyMethod" || callee.ReturnType.FullName=="System.Type" || callee.ReturnType.FullName=="System.String" ||
                  callee.ReturnType.FullName=="System.Collections.Generic.List`1<System.Type>"))
            {
                if (ChainContains(f,def)) return Unknown("recursive helper "+n);
                var inner=new Frame{F=G(def),Parent=f,Call=new Site{M=m,I=i}};var v=new List<object>();
                if (inner.F.Il.Any(o=>o.Operand is MethodReference && ((MethodReference)o.Operand).Name=="GetNestedTypes") && (!def.HasParameters || choice==null)) return NestedReturn(inner.F);
                if(choice!=null)Refine(inner,new Dictionary<int,bool>(),inner.F.Il.Length);
                for(int j=0;j<inner.F.Il.Length;++j) if(inner.F.Reaches(j) && inner.F.Il[j].OpCode==OpCodes.Ret) Join(v,From(inner,j,0));
                return v.Count==0?Unknown("no helper return "+n):v;
            }
            return Unknown("unsupported call "+callee.FullName);
        }
        // Evaluate the closed metadata search only, never the application's code. Vary
        // the first nested type to reject first-match dependence on reflection order.
        private static List<object> NestedReturn(Flow g)
        {
            if(!g.Method.IsStatic || g.Method.HasParameters || g.Method.Body.HasExceptionHandlers) return Unknown("open nested-type helper");
            var answers=new List<object>();int rotations=1;
            for(int turn=0;turn<rotations;++turn)
            {
                var st=new Stack<object>();var locals=new object[g.Method.Body.Variables.Count];int pc=0,steps=0,scans=0;
                while(pc>=0 && pc<g.Il.Length && ++steps<65536)
                {
                    var ins=g.Il[pc++];var op=ins.OpCode;int? k=TryGetLdlocIndex(ins);if(k.HasValue){st.Push(locals[k.Value]);continue;}
                    k=TryGetStlocIndex(ins);if(k.HasValue){locals[k.Value]=st.Pop();continue;}k=Number(ins);if(k.HasValue){st.Push(k.Value);continue;}
                    if(op==OpCodes.Ldnull) st.Push(null);
                    else if(op==OpCodes.Ldstr || op==OpCodes.Ldtoken) st.Push(ins.Operand);
                    else if(op==OpCodes.Nop || op==OpCodes.Conv_I4) {}
                    else if(op==OpCodes.Add) {int a=(int)st.Pop();st.Push((int)st.Pop()+a);}
                    else if(op==OpCodes.Ldlen) st.Push(((object[])st.Pop()).Length);
                    else if(op==OpCodes.Ldelem_Ref) {int a=(int)st.Pop();object[] arr=(object[])st.Pop();if(a<0||a>=arr.Length)return Unknown("nested array index out of range");st.Push(arr[a]);}
                    else if(op==OpCodes.Br || op==OpCodes.Br_S) pc=g.Ix[(Instruction)ins.Operand];
                    else if(op==OpCodes.Blt || op==OpCodes.Blt_S) {int b=(int)st.Pop(),a=(int)st.Pop();if(a<b)pc=g.Ix[(Instruction)ins.Operand];}
                    else if(op==OpCodes.Brfalse || op==OpCodes.Brfalse_S || op==OpCodes.Brtrue || op==OpCodes.Brtrue_S)
                    {object v=st.Pop();bool b=v!=null && (!(v is int) || (int)v!=0);if(b==(op==OpCodes.Brtrue || op==OpCodes.Brtrue_S)) pc=g.Ix[(Instruction)ins.Operand];}
                    else if(op==OpCodes.Call || op==OpCodes.Callvirt)
                    {
                        var call=(MethodReference)ins.Operand;string dn=call.DeclaringType.FullName, n=call.Name;
                        if(call.FullName=="System.Type System.Type::GetTypeFromHandle(System.RuntimeTypeHandle)") {}
                        else if(dn=="System.Type" && n=="GetNestedTypes" && call.Parameters.Count==1)
                        {
                            int flags=(int)st.Pop();var t=((TypeReference)st.Pop()).Resolve();
                            if(++scans>1 || (flags&~48)!=0) return Unknown("unsupported nested enumeration");
                            object[] arr=t.NestedTypes.Where(x=>(flags&(x.IsNestedPublic?16:32))!=0).Cast<object>().ToArray();if(arr.Length>128) return Unknown("nested search bound");
                            rotations=Math.Max(1,arr.Length);st.Push(arr.Skip(turn).Concat(arr.Take(turn)).ToArray());
                        }
                        else if(dn=="System.Reflection.MemberInfo" && n=="get_Name") st.Push(((MemberReference)st.Pop()).Name);
                        else if(dn=="System.String" && n=="IndexOf" && call.Parameters.Count==2 && call.Parameters[1].ParameterType.FullName=="System.StringComparison")
                        {int cmp=(int)st.Pop();string text=(string)st.Pop();if(cmp!=(int)StringComparison.Ordinal) return Unknown("culture-dependent name search");st.Push(((string)st.Pop()).IndexOf(text,StringComparison.Ordinal));}
                        else if(dn=="System.Type" && n=="GetMethod" && call.Parameters.Count==2 && call.Parameters[1].ParameterType.FullName=="System.Reflection.BindingFlags")
                        {object flags=st.Pop(),name=st.Pop(),owner=st.Pop();var r=Lookup(One(owner),One(name),One(null),One(flags),n,true);
                         if(r.Count!=1)return Unknown("ambiguous nested method");var gap=r[0] as SignatureGap;
                         if(gap!=null && !gap.Why.StartsWith("missing ",StringComparison.Ordinal)) return r;st.Push(gap==null?r[0]:null);}
                        else return Unknown("unsupported nested-search call "+call.FullName);
                    }
                    else if(op==OpCodes.Ret) {Join(answers,One(st.Pop()));break;}
                    else return Unknown("unsupported nested-search opcode "+op.Name);
                }
                if(steps>=65536 || pc<0 || pc>g.Il.Length) return Unknown("nested search did not terminate");
            }
            return answers.Count==1?answers:Unknown("nested search order-dependent or empty");
        }
        private static bool ChainContains(Frame f,MethodDefinition m)
        {
            int d=0; for (;f!=null;f=f.Parent) if (f.F.Method==m || ++d>32) return true; return false;
        }
        private List<object> ListContents(Frame f,int origin)
        {
            var g=f.F;var values=new List<object>();bool consumed=false;
            for(int j=origin+1;j<g.Il.Length;++j)
            {
                var o=g.Il[j];var c=o.Operand as MethodReference;
                if(o.OpCode==OpCodes.Ret || TryGetStlocIndex(o).HasValue || o.OpCode==OpCodes.Dup || o.OpCode==OpCodes.Pop)continue;
                int pops=GetPopDelta(o);
                for(int d=0;d<pops;++d) if(Derived(g,j,d,origin))
                {
                    if(c==null || d!=c.Parameters.Count || !c.HasThis || !c.DeclaringType.FullName.StartsWith("System.Collections.Generic.List`1<",StringComparison.Ordinal))return Unknown("list escapes at "+o);
                    if(c.Name=="Add" || c.Name=="AddRange")
                    {
                        if(consumed)return Unknown("list changed after enumeration began");
                        var v=Argument(f,j,0);foreach(var x in v)
                        {
                            var a=x as ValuesArray;if(c.Name=="AddRange" && a!=null)foreach(var e in a.Items)Join(values,e);
                            else Join(values,One(x));
                        }
                    }
                    else if(c.Name=="get_Item" || c.Name=="GetEnumerator")consumed=true;
                    else if(c.Name!="get_Count")return Unknown("mutable list at "+o);
                }
            }
            return One(new ValuesArray{Items=values.Select(One).ToArray(),Query="list in "+g.Method.FullName});
        }
        private List<object> ListElement(Frame f,int at,List<object> sources,bool indexed)
        {
            var results=new List<object>();var g=f.F;
            foreach(object x in sources)
            {
                var a=x as ValuesArray;if(a==null){Join(results,Unknown("list element: "+Describe(x)));continue;}
                if(indexed)
                {
                    // A union of possible elements is safe only for an iteration over the same list.
                    var ids=g.Stack(at,0);var obj=g.Stack(at,1);bool counted=false;
                    if(ids.Length==1 && ids[0]>=0 && obj.Length==1 && obj[0]>=0)
                    {
                        int? index=TryGetLdlocIndex(g.Il[ids[0]]),list=TryGetLdlocIndex(g.Il[obj[0]]);
                        for(int k=at+1;index.HasValue && list.HasValue && k<g.Il.Length;++k)
                        {
                            var b=g.Il[k];if((b.OpCode!=OpCodes.Blt && b.OpCode!=OpCodes.Blt_S) || g.Ix[(Instruction)b.Operand]>at || k<3)continue;
                            var count=g.Il[k-1].Operand as MethodReference;
                            if(count!=null && count.Name=="get_Count" && TryGetLdlocIndex(g.Il[k-2])==list && TryGetLdlocIndex(g.Il[k-3])==index) {counted=true;break;}
                        }
                    }
                    if(!counted){Join(results,Unknown("unproved list index: "+a.Query));continue;}
                }
                if(summarizeInstructions && a.Items.All(e=>e.Count==1 && e[0] is Instruction)){foreach(var e in a.Items)Join(results,e);continue;}
                if(choice==null){Join(results,Unknown("uncorrelated list selection: "+a.Query));continue;}
                if(a.Items.Length==0 || a.Items.Length>1800){Join(results,Unknown("empty or excessive list: "+a.Query));continue;}
                int ksel=SelectIndex(g,at,0,a.Items.Length);Join(results,a.Items[ksel]);
            }
            return results;
        }
        private static List<object> MetadataSequence(List<object> owners,List<object> modes,string api)
        {
            if(owners.Count!=1 || !(owners[0] is TypeReference) || modes.Count!=1 || !(modes[0] is int))
                return Unknown(api+"("+string.Join("|",owners.Select(Describe))+"; "+string.Join("|",modes.Select(Describe))+")");
            var owner=(TypeReference)owners[0];int fl=(int)modes[0];string query=api+"("+owner.FullName+"; "+fl+")";
            if(owner is TypeSpecification || (fl&~126)!=0)return Unknown("unsupported "+query);
            var root=owner.Resolve();var members=new List<object>();
            if(api=="GetNestedTypes")members.AddRange(root.NestedTypes.Where(t=>(fl&(t.IsNestedPublic?16:32))!=0));
            else
            {
                var hidden=new HashSet<string>();
                for(var cur=root;cur!=null;cur=cur.BaseType==null?null:cur.BaseType.Resolve())
                {
                    var seen=new List<string>();
                    foreach(var m in cur.Methods)
                    {
                        if(m.IsConstructor || (fl&(m.IsPublic?16:32))==0 || (fl&(m.IsStatic?8:4))==0)continue;
                        if(cur!=root && (m.IsPrivate || (m.IsStatic && ((fl&64)==0 || !(m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly))))) continue;
                        string sig=m.Name+"~"+m.GenericParameters.Count+"("+string.Join(",",m.Parameters.Select(p=>TypeId(p.ParameterType)))+")";
                        if(!hidden.Contains(sig))members.Add(m);
                        if(m.IsVirtual && !m.IsNewSlot)seen.Add(sig);
                    }
                    foreach(string x in seen)hidden.Add(x);
                    if((fl&2)!=0)break;
                    if(cur.BaseType is TypeSpecification)return Unknown("constructed base in "+query);
                }
            }
            return One(new ValuesArray{Items=members.Select(One).ToArray(),Reflected=true,Query=query});
        }
        private static List<object> Compare(List<object> l,List<object> r,bool invert,bool valueStrings=false)
        {
            if(l.Count!=1 || r.Count!=1 || l[0] is SignatureGap || r[0] is SignatureGap)return Unknown("open comparison");
            object a=l[0],b=r[0];bool eq;
            if(a==null || b==null)eq=a==b;
            else if(a is int && b is int)eq=(int)a==(int)b;
            else if(a is TypeReference && b is TypeReference)eq=Same((TypeReference)a,(TypeReference)b);
            else if(a is MethodDefinition && b is MethodDefinition)eq=MethodId((MethodDefinition)a)==MethodId((MethodDefinition)b);
            else if(valueStrings && a is string && b is string)eq=(string)a==(string)b;
            else return Unknown("open comparison");
            return One(eq!=invert?1:0);
        }
        private static bool? Truth(List<object> xs)
        {
            bool? result=null;
            foreach(object x in xs)
            {
                if(x is SignatureGap)return null;
                bool b=x!=null && (!(x is int) || (int)x!=0);
                if(result.HasValue && result.Value!=b)return null;result=b;
            }
            return result;
        }
        private void Refine(Frame f,Dictionary<int,bool> cuts,int limit)
        {
            // Do not decide loop backedges using a single iteration's value. For a
            // forward guard we require the same truth on every reaching definition.
            for(int pass=0;pass<3;++pass)
            {
                var g=f.F;int before=cuts.Count;
                int start=1;
                if(choice!=null && choice.Count!=0)
                {
                    string prefix=g.Method.FullName+"@";var vars=choice.Keys.Where(k=>k.StartsWith(prefix,StringComparison.Ordinal)).Select(k=>int.Parse(k.Substring(prefix.Length))).ToList();
                    if(vars.Count!=0)start=Math.Max(1,vars.Min()-8);
                }
                for(int j=start;j<Math.Min(limit,g.Il.Length);++j)
                {
                    var ins=g.Il[j];if(!g.Reaches(j) || cuts.ContainsKey(j) || !(ins.Operand is Instruction) || g.Ix[(Instruction)ins.Operand]<=j)continue;
                    var op=ins.OpCode;bool t=op==OpCodes.Brtrue || op==OpCodes.Brtrue_S,z=op==OpCodes.Brfalse || op==OpCodes.Brfalse_S;
                    bool eq=op==OpCodes.Beq || op==OpCodes.Beq_S,ne=op==OpCodes.Bne_Un || op==OpCodes.Bne_Un_S;
                    if(!t && !z && !eq && !ne)continue;
                    try
                    {
                        bool? b=t||z?Truth(From(f,j,0)):Truth(Compare(From(f,j,1),From(f,j,0),ne));
                        if(b.HasValue)cuts[j]=z?!b.Value:b.Value;
                    }
                    catch(OpenFrame) {} // A branch outside the requested value slice is not an input.
                    catch(Split) { if(f.Call!=null && (eq || ne) && g.Il.Take(j).Any(x=>ArgIndex(x,g.Method)>=0) && g.Il.Length<180) throw; }
                }
                if(before==cuts.Count)break;f.F=new Flow(g.Method,cuts);f.Memo.Clear();
            }
        }
        private static bool OnlyNull(List<object> v) { return v.Count==1 && v[0]==null; }
        private static string Describe(object x) {return x==null?"null":x.ToString();}
        // Resolve local aliases without consulting the value evaluator (which would
        // recurse while checking the allocation itself). Unknown paths never prove
        // an already-aliased object's contents unchanged.
        private static bool NonNullAt(Flow g,int use,int local,int[] stores)
        {
            if(stores.Contains(-1))return false;
            for(int j=1;j<use;++j)
            {
                var op=g.Il[j].OpCode;bool positive=op==OpCodes.Brtrue || op==OpCodes.Brtrue_S;
                if(!positive && op!=OpCodes.Brfalse && op!=OpCodes.Brfalse_S)continue;
                if(TryGetLdlocIndex(g.Il[j-1])!=local || !g.Stack(j,0).SequenceEqual(new[]{j-1}) || !g.Locals(j-1,local).SequenceEqual(stores))continue;
                int target=g.Ix[(Instruction)g.Il[j].Operand],yes=positive?target:j+1;
                // The nonnull edge alone must dominate use. Cutting it makes the load dead;
                // a new assignment, address escape or another loop iteration invalidates the guard.
                if(yes<=j || !g.MustPass(use,j) || stores.Any(k=>k>=j && k<use))continue;
                var cut=new Flow(g.Method,new Dictionary<int,bool>{{j,!positive}});
                if(!cut.Reaches(use))return true;
            }
            return false;
        }
        private static int[] Origins(Flow g,int at,int depth)
        {
            var todo=new Stack<int>(g.Stack(at,depth));var seen=new HashSet<int>();var found=new HashSet<int>();
            while(todo.Count!=0)
            {
                int i=todo.Pop();if(!seen.Add(i))continue;int? l=i<0?null:TryGetLdlocIndex(g.Il[i]);
                if(!l.HasValue)found.Add(i);
                else foreach(int s in g.Locals(i,l.Value)){if(s<0)found.Add(-1);else foreach(int p in g.Stack(s,0))todo.Push(p);}
            }
            return found.OrderBy(x=>x).ToArray();
        }
        private static bool Derived(Flow g,int at,int depth,int origin)
        {
            var todo=new Stack<int>(g.Stack(at,depth));var seen=new HashSet<int>();
            while(todo.Count>0)
            {
                int i=todo.Pop();if(i==origin)return true;if(i<0 || !seen.Add(i))continue;
                int? local=TryGetLdlocIndex(g.Il[i]);if(local.HasValue)
                    foreach(int st in g.Locals(i,local.Value)) if(st>=0) foreach(int j in g.Stack(st,0)) todo.Push(j);
                if(g.Il[i].OpCode==OpCodes.Castclass || g.Il[i].OpCode==OpCodes.Isinst) foreach(int j in g.Stack(i,0))todo.Push(j);
            }
            return false;
        }
        // Recognise an exact compiler-generated induction variable. A shared index binds
        // parallel arrays; independent nested loops acquire independent choices.
        // C# first/last unique nested type by ordinal prefix. Prove all iterations
        // tested that prefix and that only the matching candidate ever sets the local.
        private List<object> NestedChoice(Frame f,int use,int local)
        {
            var g=G(f.F.Method);var stores=g.Locals(use,local);
            if(stores.Length!=2 || stores[0]<1 || stores[1]<3 || g.Il[stores[0]-1].OpCode!=OpCodes.Ldnull)return null;
            int set=stores[1];int? candidate=TryGetLdlocIndex(g.Il[set-1]);if(!candidate.HasValue)return null;
            int[] definitions=g.Locals(set-1,candidate.Value);if(definitions.Length!=1 || definitions[0]<1)return null;
            int elem=definitions[0]-1;if(g.Il[elem].OpCode!=OpCodes.Ldelem_Ref || !CountedLoop(g,elem))return null;
            int j=elem+2;
            if(j+2>=set || TryGetLdlocIndex(g.Il[j])!=candidate || !(g.Il[j+1].Operand is MethodReference) ||
                ((MethodReference)g.Il[j+1].Operand).FullName!="System.String System.Reflection.MemberInfo::get_Name()")return null;
            int test=j+2;while(test<set && !(g.Il[test].Operand is MethodReference && ((MethodReference)g.Il[test].Operand).FullName=="System.Boolean System.String::StartsWith(System.String,System.StringComparison)"))
            {
                if(g.Il[test].OpCode.FlowControl!=FlowControl.Next && !(g.Il[test].OpCode==OpCodes.Call && ((MethodReference)g.Il[test].Operand).DeclaringType.FullName=="System.String" && ((MethodReference)g.Il[test].Operand).Name=="Concat"))return null;
                ++test;
            }
            if(test+1>=set || (g.Il[test+1].OpCode!=OpCodes.Brfalse && g.Il[test+1].OpCode!=OpCodes.Brfalse_S))return null;
            int next=g.Ix[(Instruction)g.Il[test+1].Operand];if(next<=set || use<=next || !g.MustPass(set,test+1))return null;
            // Optional second guard is exactly "if (found != null) throw", not an arbitrary filter.
            if(test+2!=set-1 && !(TryGetLdlocIndex(g.Il[test+2])==local && (g.Il[test+3].OpCode==OpCodes.Brfalse || g.Il[test+3].OpCode==OpCodes.Brfalse_S) && g.Il[test+3].Operand==g.Il[set-1] && g.Il[set-2].OpCode==OpCodes.Throw))return null;
            var seq=From(f,elem,1);var name=Argument(f,test,0);var mode=Argument(f,test,1);
            if(seq.Count!=1 || !(seq[0] is ValuesArray) || name.Count!=1 || !(name[0] is string) || !mode.SequenceEqual(One((int)StringComparison.Ordinal)))return null;
            var a=(ValuesArray)seq[0];if(!a.Reflected || !a.Items.All(e=>e.Count==1 && e[0] is TypeDefinition))return null;
            var found=a.Items.Select(e=>(TypeDefinition)e[0]).Where(t=>t.Name.StartsWith((string)name[0],StringComparison.Ordinal)).ToArray();
            return found.Length==1?One(found[0]):Unknown((found.Length==0?"missing":"ambiguous")+" nested prefix "+a.Query+" / "+name[0]);
        }
        private int? Iteration(Frame f,int load,int local)
        {
            var g=G(f.F.Method);int[] defs=g.Locals(load,local);if(defs.Length!=2 || defs.Any(d=>d<1))return null;
            int init=defs[0],step=defs[1],p=step-1;int? first=Number(g.Il[init-1]);
            if(!first.HasValue || first<0 || init+1>=g.Il.Length || (g.Il[init+1].OpCode!=OpCodes.Br && g.Il[init+1].OpCode!=OpCodes.Br_S))return null;
            if(g.Il[p].OpCode==OpCodes.Conv_U1)--p;
            if(p<2 || g.Il[p].OpCode!=OpCodes.Add || Number(g.Il[p-1])!=1 || TryGetLdlocIndex(g.Il[p-2])!=local)return null;
            int check=g.Ix[(Instruction)g.Il[init+1].Operand];if(check!=step+1 || check+2>=g.Il.Length || TryGetLdlocIndex(g.Il[check])!=local)return null;
            int test=check+2;int? bound=Number(g.Il[check+1]);
            if(!bound.HasValue)
            {
                if(!TryGetLdlocIndex(g.Il[check+1]).HasValue || g.Il[test].OpCode!=OpCodes.Ldlen)return null;
                if(++test<g.Il.Length && g.Il[test].OpCode==OpCodes.Conv_I4)++test;
            }
            if(test>=g.Il.Length || !(g.Il[test].Operand is Instruction))return null;
            int begin=g.Ix[(Instruction)g.Il[test].Operand];var op=g.Il[test].OpCode;
            bool inclusive=op==OpCodes.Ble || op==OpCodes.Ble_S;
            if(!inclusive && op!=OpCodes.Blt && op!=OpCodes.Blt_S && op!=OpCodes.Blt_Un && op!=OpCodes.Blt_Un_S)return null;
            if(load<begin || load>=p-2 || begin!=init+2)return null;
            if(!bound.HasValue)
            {
                var a=Eval(f,check+1);if(a.Count!=1 || !(a[0] is ValuesArray))return null;bound=((ValuesArray)a[0]).Items.Length;
            }
            int end=bound.Value+(inclusive?1:0);if(end<=first || end>1800)return null;
            return SelectIndex(g,init,first.Value,end);
        }
        private bool OrderFree(Frame f,int elem)
        {
            var g=G(f.F.Method);
            if(!CountedLoop(g,elem))return false;
            int index=TryGetLdlocIndex(g.Il[g.Stack(elem,0)[0]]).Value;
            int[] defs=g.Locals(g.Stack(elem,0)[0],index);
            var origin=Origins(g,elem,1);
            if(origin.Length!=1 || origin[0]<0)return false;
            for(int k=defs[0]+2;k<defs[1]-3;++k)
            {
                if(TryGetLdlocIndex(g.Il[k])!=index)continue;
                if(k+1>=g.Il.Length || (g.Il[k+1].OpCode!=OpCodes.Ldelem_Ref && g.Il[k+1].OpCode!=OpCodes.Ldelem_Any) ||
                    !Origins(g,k+1,1).SequenceEqual(origin))return false;
            }
            int observation=activeSite!=null && activeSite.M==g.Method?activeSite.I:-1;
            if(observation>defs[1])orderedSearches.Add(g.Method.FullName+"@"+defs[0]);
            return true;
        }
        private static bool CountedLoop(Flow g,int i)
        {
            // C#5 array foreach: index starts at zero, advances by one and is tested against array.Length.
            var ids=g.Stack(i,0); if (ids.Length!=1 || ids[0]<0) return false;
            int? local=TryGetLdlocIndex(g.Il[ids[0]]); if (local==null) return false;
            int[] defs=g.Locals(ids[0],local.Value); if(defs.Length!=2 || defs.Any(k=>k<1)) return false;
            bool zero=false,step=false;
            foreach(int s in defs) { zero|=Number(g.Il[s-1])==0;step|=s>=3 && g.Il[s-1].OpCode==OpCodes.Add && Number(g.Il[s-2])==1 && TryGetLdlocIndex(g.Il[s-3])==local; }
            if (!zero || !step) return false;
            for (int j=i+1;j<g.Il.Length;++j)
            {
                var b=g.Il[j]; if ((b.OpCode!=OpCodes.Blt && b.OpCode!=OpCodes.Blt_S && b.OpCode!=OpCodes.Blt_Un && b.OpCode!=OpCodes.Blt_Un_S) || g.Ix[(Instruction)b.Operand]>i) continue;
                int p=j-1; if (g.Il[p].OpCode==OpCodes.Conv_I4) --p;
                if (p<2 || g.Il[p].OpCode!=OpCodes.Ldlen || TryGetLdlocIndex(g.Il[p-2])!=local) continue;
                var array=g.Stack(i,1);
                if (array.Length==1 && array[0]>=0 && TryGetLdlocIndex(g.Il[array[0]]).HasValue && TryGetLdlocIndex(g.Il[array[0]])==TryGetLdlocIndex(g.Il[p-1])) return true;
            }
            return false;
        }
        private bool FrozenArray(FieldDefinition field)
        {
            bool ok;if(field==null)return false;if(frozenArrays.TryGetValue(field,out ok))return ok;
            List<Site> stores,loads;ok=field.IsPrivate && field.IsStatic && field.IsInitOnly && !fieldAddress.Contains(field) &&
                writes.TryGetValue(field,out stores) && stores.Count==1 && stores[0].M.IsConstructor && stores[0].M.IsStatic && stores[0].M.DeclaringType==field.DeclaringType;
            if(ok && reads.TryGetValue(field,out loads)) foreach(var r in loads)
            {
                Flow g=G(r.M);
                for(int k=0;k<g.Il.Length && ok;++k)
                {
                    var op=g.Il[k].OpCode;if(TryGetStlocIndex(g.Il[k]).HasValue || op==OpCodes.Dup || op==OpCodes.Pop || op==OpCodes.Ldlen)continue;
                    if(op==OpCodes.Ret && g.Method.ReturnType.FullName!="System.Void" && Derived(g,k,0,r.I)){ok=false;break;}
                    if(op==OpCodes.Ldloca || op==OpCodes.Ldloca_S)
                    {
                        int address=((VariableDefinition)g.Il[k].Operand).Index;
                        if(g.Locals(k,address).Any(st=>st>=0 && Derived(g,st,0,r.I))){ok=false;break;}
                    }
                    int pops=GetPopDelta(g.Il[k]);
                    for(int d=0;d<pops;++d)
                        if(!((op==OpCodes.Ldelem_Ref || op==OpCodes.Ldelem_Any) && d==1) && Derived(g,k,d,r.I)){ok=false;break;}
                }
            }
            return frozenArrays[field]=ok;
        }
        private List<object> ArrayValue(Frame f,int i)
        {
            var sizes=From(f,i,0);
            if (sizes.Count!=1 || !(sizes[0] is int) || (int)sizes[0]<0 || (int)sizes[0]>2048) return Unknown("nonliteral array size");
            int n=(int)sizes[0]; var a=new ValuesArray{Items=new List<object>[n]};
            var g=f.F; int j=i+1;
            int? temp=j<g.Il.Length?TryGetStlocIndex(g.Il[j]):null;
            if (temp.HasValue) ++j;
            for (int count=0;count<n;++count)
            {
                if (j>=g.Il.Length || (temp.HasValue ? TryGetLdlocIndex(g.Il[j])!=temp : g.Il[j].OpCode!=OpCodes.Dup)) return Unknown("array lacks a complete literal initializer");
                int? k=j+1<g.Il.Length?Number(g.Il[j+1]):null;
                if (!k.HasValue || k<0 || k>=n || a.Items[k.Value]!=null) return Unknown("ambiguous array initializer index");
                for (j+=2;j<g.Il.Length;++j)
                {
                    var o=g.Il[j]; if (o.OpCode.FlowControl==FlowControl.Branch || o.OpCode.FlowControl==FlowControl.Cond_Branch || o.OpCode.FlowControl==FlowControl.Return) return Unknown("branched array initializer");
                    if (o.OpCode==OpCodes.Stelem_Ref || o.OpCode==OpCodes.Stelem_Any)
                    {
                        var dest=g.Stack(j,2); if (dest.Length!=1 || dest[0]<0) continue;
                        if (temp.HasValue) { if (TryGetLdlocIndex(g.Il[dest[0]])!=temp || !g.Locals(dest[0],temp.Value).SequenceEqual(new[]{i+1})) continue; }
                        else if (dest[0]!=i) continue;
                        a.Items[k.Value]=From(f,j,0); ++j; break;
                    }
                }
                if (a.Items[k.Value]==null) return Unknown("incomplete array initializer");
            }
            // A later element store, including through a second local, invalidates the literal.
            for(int k=0;k<g.Il.Length;++k)
            {
                var op=g.Il[k].OpCode;
                if(k>=i && k<j)continue;
                if((op==OpCodes.Stelem_Ref || op==OpCodes.Stelem_Any) && Derived(g,k,2,i))return Unknown("array element reassigned after initialization");
                if(op==OpCodes.Ldelema && Derived(g,k,1,i))return Unknown("array element address escapes");
                if((op==OpCodes.Stsfld || op==OpCodes.Stfld) && Derived(g,k,0,i) &&
                   !(op==OpCodes.Stsfld && FrozenArray(((FieldReference)g.Il[k].Operand).Resolve())))return Unknown("array escapes to a field");
            }
            return One(a);
        }

        private static List<object> Lookup(List<object> owners,List<object> names,List<object> signatures,List<object> flags,string api,bool reflection)
        {
            var result=new List<object>();
            if (new[]{owners.Count,names.Count,signatures.Count,flags.Count}.Count(c=>c>1)>1) return Unknown("uncorrelated lookup alternatives");
            foreach(object owner in owners) foreach(object name in names) foreach(object signature in signatures) foreach(object mode in flags)
            {
                TypeReference type=owner as TypeReference; string label=name as string; var a=signature as ValuesArray;
                if (type==null || label==null || !(mode is int) || (signature!=null && a==null))
                {
                    Join(result,Unknown("lookup operands: owner="+Describe(owner)+", name="+Describe(name)+", signature="+Describe(signature)+", flags="+Describe(mode)));continue;
                }
                TypeDefinition t=type.Resolve();
                if (t==null || type is TypeSpecification) {Join(result,Unknown("unproved constructed owner "+type.FullName));continue;}
                TypeReference[] args=null;
                if (a!=null)
                {
                    if (a.Items.Any(item=>item==null || item.Count!=1 || !(item[0] is TypeReference))) {Join(result,Unknown("unproved parameter type vector for "+t.FullName+"::"+label));continue;}
                    args=a.Items.Select(item=>(TypeReference)item[0]).ToArray();
                }
                int fl=(int)mode;
                if ((fl & ~127)!=0) {Join(result,Unknown("unsupported BindingFlags "+fl));continue;}
                var matches=new List<MethodDefinition>(); var masks=new HashSet<string>();
                bool prop=api=="PropertyGetter" || api=="PropertySetter";
                for(TypeDefinition cur=t;cur!=null;cur=cur.BaseType==null?null:cur.BaseType.Resolve())
                {
                    var here=new List<MethodDefinition>();
                    IEnumerable<MethodDefinition> group=cur.Methods;
                    if (prop)
                        group=cur.Properties.Where(p=>p.Name==label).Select(p=>api=="PropertyGetter"?p.GetMethod:p.SetMethod).Where(m=>m!=null);
                    foreach(var m in group)
                    {
                        if(m.IsConstructor || (!prop && !string.Equals(m.Name,label,(fl&1)!=0?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))) continue;
                        if ((fl&(m.IsPublic?16:32))==0 || (fl&(m.IsStatic?8:4))==0) continue;
                        if (reflection && cur!=t && (m.IsPrivate || (m.IsStatic && ((fl&64)==0 || !(m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly))))) continue;
                        if (args!=null && (args.Length!=m.Parameters.Count || !Enumerable.Range(0,args.Length).All(k=>Same(args[k],m.Parameters[k].ParameterType)))) continue;
                        string ksig=m.Name+"~"+m.GenericParameters.Count+"("+string.Join(",",m.Parameters.Select(p=>TypeId(p.ParameterType)))+")";
                        if (!masks.Contains(ksig)) here.Add(m);
                    }
                    matches.AddRange(here);
                    foreach(var m in here) masks.Add(m.Name+"~"+m.GenericParameters.Count+"("+string.Join(",",m.Parameters.Select(p=>TypeId(p.ParameterType)))+")");
                    if ((fl&2)!=0) break;
                }
                string key=t.FullName+"::"+label+(args==null?" (unspecified overload)":"("+string.Join(",",args.Select(x=>x.FullName))+")");
                if(matches.Count==1)
                {
                    if(result.Contains(matches[0]))Join(result,Unknown("distinct selector tuples resolved to the same original: "+matches[0].FullName));
                    Join(result,One(matches[0]));
                }
                else Join(result,Unknown((matches.Count==0?"missing ":"ambiguous ("+matches.Count+") ")+key));
            }
            return result;
        }
        private void Gap(Site s, string role, string why) { Issue("ContractUnresolved",s.Label,role+": "+why,s); }
        private static string RoleEvidence(List<object>[] handlers)
        {
            var abi=new List<string>();
            for(int i=0;i<handlers.Length;++i)foreach(var value in handlers[i].Where(v=>v!=null))
            {
                var m=value as MethodDefinition;
                abi.Add(Roles[i]+" "+(m==null?Describe(value):m.FullName+"["+string.Join(",",m.Parameters.Select(p=>p.Name+":"+(int)p.Attributes))+"]"));
            }
            return " | roles: "+string.Join("; ",abi);
        }
        private static readonly string[] Roles={"prefix","postfix","transpiler","finalizer","ilmanipulator"};
        internal void Check(MethodDefinition m, ref int pairs, ref int unresolved)
        {
            var il=m.Body.Instructions;
            for (int i=0;i<il.Count;++i)
            {
                var o=il[i]; var mr=o.Operand as MethodReference;
                if ((o.OpCode!=OpCodes.Call && o.OpCode!=OpCodes.Callvirt) || mr==null || mr.Name!="Patch" || mr.DeclaringType.FullName!="HarmonyLib.Harmony") continue;
                ++sites; var s=new Site{M=m,I=i};var callee=mr.Resolve();bool gap=false;
                if (callee==null || callee.Module.Assembly.Name.Name!="0Harmony" || (callee.Parameters.Count!=5 && callee.Parameters.Count!=6) ||
                    callee.IsStatic || callee.Parameters[0].ParameterType.FullName!="System.Reflection.MethodBase" ||
                    !callee.Parameters.Skip(1).Select((p,k)=>p.Name==Roles[k] && p.ParameterType.FullName=="HarmonyLib.HarmonyMethod").All(b=>b))
                    { Gap(s,"call","unknown Harmony.Patch overload");++unresolved;continue; }
                var todo=new Queue<Work>();todo.Enqueue(new Work{Chain=new List<Site>()});int expanded=0;bool reachableContext=false;
                while(todo.Count!=0)
                {
                    var work=todo.Dequeue();var chain=work.Chain;choice=work.Choice;duplicateIterations.Clear(); if (++expanded>2048 || chain.Count>16) {Gap(s,"call","unbounded caller context");gap=true;break;}
                    Frame frame=new Frame{F=G(m)},open=frame;
                    foreach(var call in chain) {open.Call=call;open.Parent=new Frame{F=G(call.M)};open=open.Parent;}
                    try
                    {
                        // Fold exact caller-supplied constants. Unknown values keep both edges.
                        var decisions=new Dictionary<int,bool>();var g=frame.F;
                        for(int k=1;k<g.Il.Length;++k)
                        {
                            var op=g.Il[k].OpCode;bool positive=op==OpCodes.Brtrue || op==OpCodes.Brtrue_S;
                            if(!positive && op!=OpCodes.Brfalse && op!=OpCodes.Brfalse_S) continue;
                            int load=k-1;
                            bool empty=false;
                            if(g.Il[load].OpCode==OpCodes.Dup) --load;
                            else if(g.Il[load].OpCode==OpCodes.Call && ((MethodReference)g.Il[load].Operand).FullName=="System.Boolean System.String::IsNullOrEmpty(System.String)") {--load;empty=true;}
                            if(load<0 || !g.Stack(k,0).SequenceEqual(new[]{empty?k-1:load}) ||
                                (empty && !g.Stack(k-1,0).SequenceEqual(new[]{load}))) continue;
                            int? idx=ArgIndex(g.Il[load],m);if(!idx.HasValue || idx.Value<0) continue;
                            string type=m.Parameters[idx.Value].ParameterType.FullName;
                            if(type!="System.Boolean" && (frame.Call==null || (type!="System.String" && type!="System.Type"))) continue;
                            if(empty && type!="System.String") continue;
                            var vals=Eval(frame,load);if(vals.Count!=1) continue;
                            object v=vals[0];bool truth;
                            if(type=="System.Boolean" && v is int) truth=(int)v!=0;
                            else if(type=="System.String" && (v==null || v is string)) truth=empty?string.IsNullOrEmpty((string)v):v!=null;
                            else if(type=="System.Type" && (v==null || v is TypeReference)) truth=v!=null;
                            else continue;
                            decisions[k]=truth==positive;
                        }
                        if(decisions.Count!=0){frame.F=new Flow(m,decisions);frame.Memo.Clear();}
                        if(choice!=null)
                        {
                            if(frame.Parent!=null)Refine(frame.Parent,new Dictionary<int,bool>(),frame.Call.I);
                            if(frame.Parent!=null && !frame.Parent.F.Reaches(frame.Call.I))continue;
                            Refine(frame,decisions,i);
                        }
                        if(!frame.F.Reaches(i)) continue;
                        // Only provenance actually consumed by this registration contributes
                        // to a repeated-loop duplicate; speculative guard probes do not.
                        duplicateIterations.Clear();orderedSearches.Clear();activeSite=s;
                        for(Frame fresh=frame;fresh!=null;fresh=fresh.Parent)fresh.Memo.Clear();
                        var targets=Argument(frame,i,0);
                        var handlers=new List<object>[callee.Parameters.Count-1];
                        for(int r=0;r<handlers.Length;++r) handlers[r]=Argument(frame,i,r+1);
                        if(choice==null && (targets.Any(x=>!(x is MethodDefinition)) || handlers.Any(h=>h.Any(x=>x is SignatureGap) || (targets.Count>1 && h.Count>1))))
                        {
                            todo.Enqueue(new Work{Chain=chain,Choice=new Dictionary<string,int>()});continue;
                        }
                        reachableContext=true;
                        string context=s.Label+(chain.Count!=0?" <- "+string.Join(" <- ",chain.Select(c=>c.Label)):"");
                        if (targets.Count==0 || handlers.All(OnlyNull)) {Gap(s,"call","empty target/handler set");gap=true;}
                        foreach(var x in targets.Where(v=>!(v is MethodDefinition))) {Issue("ContractUnresolved",context,"original: "+Describe(x)+RoleEvidence(handlers),s);gap=true;}
                        for(int r=0;r<handlers.Length;++r)
                        {
                            string role=Roles[r];var patch=handlers[r];
                            if (patch.Count==0) {Gap(s,role,"empty handler set");gap=true;}
                            if (targets.Count>1 && patch.Count>1 && !OnlyNull(patch)) {Gap(s,role,"uncorrelated target and handler alternatives");gap=true;continue;}
                            foreach(object x in patch)
                            {
                                if(x==null) continue; // Proven ldnull on this path, not an unrecognised expression.
                                var pm=x as MethodDefinition;if(pm==null){Issue("ContractUnresolved",context,role+": "+Describe(x));gap=true;continue;}
                                HandlerShape(s.Label,role,pm);
                                foreach(var tm in targets.OfType<MethodDefinition>())
                                {
                                    ++pairs; if (!roleCounts.ContainsKey(role)) roleCounts[role]=0; ++roleCounts[role];
                                    foreach(string ordinal in orderedSearches)
                                    {
                                        string group=context+" / "+ordinal+" / "+string.Join(",",choice.Where(c=>c.Key!=ordinal).OrderBy(c=>c.Key,StringComparer.Ordinal).Select(c=>c.Key+"="+c.Value));
                                        MethodDefinition previous;
                                        if(firstMatches.TryGetValue(group,out previous) && MethodId(previous)!=MethodId(tm))
                                            Issue("AmbiguousReflectionSelection",context,previous.FullName+" or "+tm.FullName+"; first/last match depends on runtime enumeration order");
                                        else firstMatches[group]=tm;
                                    }
                                    string key=MethodId(tm)+"/"+role+"/"+MethodId(pm), first;
                                    string occurrence=context+(duplicateIterations.Count==0?"":"; iteration "+string.Join(",",duplicateIterations.OrderBy(d=>d.Key,StringComparer.Ordinal).Select(d=>d.Key+"="+d.Value)));
                                    if(registrations.TryGetValue(key,out first) && first!=occurrence) Issue("PossibleDuplicate",occurrence,tm.FullName+" / "+role+" / "+pm.FullName+"; also "+first);
                                    else registrations[key]=occurrence;
                                    if(showPairs)Console.WriteLine("PAIR "+context+" | "+role+" | "+tm.FullName+" | "+pm.FullName);
                                    Binding(context,role,tm,pm);
                                }
                            }
                        }
                    }
                    catch(Split step)
                    {
                        for(int z=step.First;z<step.End;++z)
                        {var c=new Dictionary<string,int>(choice);c.Add(step.Key,z);todo.Enqueue(new Work{Chain=chain,Choice=c});}
                    }
                    catch(OpenFrame e)
                    {
                        if(e.Open!=open || chain.Any(c=>c.M==m && c.I==i)) {Gap(s,"call","unbounded formal binding");gap=true;continue;}
                        foreach(var call in callers[open.F.Method])
                        {
                            if(ChainContains(frame,call.M)) {Gap(s,"call","recursive caller "+call.Label);gap=true;continue;}
                            var next=new List<Site>(chain);next.Add(call);todo.Enqueue(new Work{Chain=next,Choice=choice});
                        }
                    }
                }
                if(!reachableContext && !gap) {Gap(s,"call","no reachable registration in any closed caller context");gap=true;}
                if(gap) ++unresolved;
            }
        }
        private static string MethodId(MethodDefinition d) {return d.Module.Mvid+":"+d.MetadataToken.ToInt32();}
        private static string TypeId(TypeReference t)
        {
            if(t==null) return "?";
            var gen=t as GenericInstanceType;
            if(gen!=null) return TypeId(gen.ElementType)+"<"+string.Join(",",gen.GenericArguments.Select(TypeId))+">";
            var spec=t as TypeSpecification;
            if(spec!=null) return t.FullName+"@"+TypeId(spec.ElementType);
            var gp=t as GenericParameter;if(gp!=null) return gp.FullName+"@"+gp.Owner;
            var def=t.Resolve();return def==null?t.FullName+"@"+t.Scope:def.FullName+"@"+def.Module.Assembly.Name.FullName;
        }
        private static bool Same(TypeReference a,TypeReference b) {return a!=null && b!=null && TypeId(a)==TypeId(b);}
        private static bool Is(TypeReference t,string n,string assembly)
        {
            if(t.FullName!=n) return false;var d=t.Resolve();return d!=null && d.Module.Assembly.Name.Name==assembly;
        }
        private static TypeReference Element(TypeReference t) {return t is ByReferenceType?((ByReferenceType)t).ElementType:t;}
        private static bool Accepts(TypeReference formal,TypeReference actual)
        {
            if(Same(formal,actual)) return true;
            if(formal is ByReferenceType || actual is ByReferenceType || formal is PointerType || actual is PointerType) return false;
            if(Is(formal,"System.Object","mscorlib")) return true;
            if(actual is TypeSpecification || actual is GenericParameter) return false;
            var seen=new HashSet<string>();var types=new Queue<TypeReference>();types.Enqueue(actual);
            while(types.Count!=0)
            {
                var t=types.Dequeue();if(Same(formal,t)) return true;
                if(t is TypeSpecification || !seen.Add(TypeId(t))) continue;
                var d=t.Resolve();if(d==null) continue;
                if(d.BaseType!=null) types.Enqueue(d.BaseType);
                foreach(var it in d.Interfaces) types.Enqueue(it.InterfaceType);
            }
            return false;
        }
        private static bool CodeStream(TypeReference t)
        {
            var g=t as GenericInstanceType;
            return g!=null && Is(g.ElementType,"System.Collections.Generic.IEnumerable`1","mscorlib") && g.GenericArguments.Count==1 && Is(g.GenericArguments[0],"HarmonyLib.CodeInstruction","0Harmony");
        }
        private void HandlerShape(string loc,string role,MethodDefinition p)
        {
            string label=role+" "+p.FullName+": ";
            if(!p.IsStatic || p.IsConstructor || p.IsAbstract || p.HasGenericParameters || p.DeclaringType.HasGenericParameters)
                Issue("PatchShape",loc,label+"must be a concrete, closed static method");
            bool v=Is(p.ReturnType,"System.Void","mscorlib");
            if(role=="prefix" && !v && !Is(p.ReturnType,"System.Boolean","mscorlib")) Issue("PatchReturn",loc,label+"prefix must return void or bool");
            if(role=="finalizer" && !v && !Is(p.ReturnType,"System.Exception","mscorlib")) Issue("PatchReturn",loc,label+"finalizer must return void or Exception");
            if(role!="transpiler" && role!="ilmanipulator") return;
            bool tr=role=="transpiler";if(tr?!CodeStream(p.ReturnType):!v) Issue("PatchReturn",loc,label+(tr?"expected IEnumerable<CodeInstruction>":"expected void"));
            var seen=new HashSet<string>();int inputs=0;
            foreach(var arg in p.Parameters)
            {
                var t=arg.ParameterType;
                bool input=tr?CodeStream(t):Is(t,"MonoMod.Cil.ILContext","MonoMod.Utils");
                if(input) ++inputs;
                bool optional=Is(t,"System.Reflection.MethodBase","mscorlib") || (tr?Is(t,"System.Reflection.Emit.ILGenerator","mscorlib"):Is(t,"MonoMod.Cil.ILLabel","MonoMod.Utils"));
                if((!input && !optional) || !seen.Add(TypeId(t))) Issue("HandlerABI",loc,label+"unsupported or duplicate "+t.FullName);
            }
            if(inputs!=1) Issue("HandlerABI",loc,label+(tr?"requires one instruction sequence":"requires one ILContext"));
        }
        private sealed class StateUse
        {
            internal string Type,Location,Role;
            internal string Loc {get{return Location+" "+Role+" "+Handler.FullName+" -> "+Target.FullName+": ";}}
            internal bool Writer;
            internal MethodDefinition Target,Handler;
            internal Site Installer;
        }
        internal bool StatePair(string target,string prefix,string finalizer,Site site=null)
        {
            return state.Values.Any(group=>group[0].Target.FullName==target && group.Count==2
                && (site==null || group.All(use=>use.Installer==site))
                && group.Any(use=>use.Writer && use.Handler.FullName==prefix)
                && group.Any(use=>use.Role=="finalizer" && use.Handler.FullName==finalizer));
        }
        private void Binding(string loc,string role,MethodDefinition t,MethodDefinition p)
        {
            string label=role+" "+p.FullName+" -> "+t.FullName+": ";
            if(t.IsAbstract || t.HasGenericParameters || t.DeclaringType.HasGenericParameters) Issue("TargetShape",loc,label+"abstract/open original");
            if(role=="transpiler" && p.Name=="ObserveInitializedDerivedShot")
            {
                // This ABI binds to the stock void method and its actual child local, not its prefab parameter.
                var il=t.HasBody ? t.Body.Instructions : null;
                if(t.DeclaringType.FullName!="SpawnProjModifier" || t.Name!="SpawnProjectile"
                    || t.ReturnType.FullName!="System.Void" || il==null || il.Count!=267
                    || t.Body.Variables.Count<2 || t.Body.Variables[1].VariableType.FullName!="Projectile"
                    || t.Body.ExceptionHandlers.Count!=0 || il.Count(x=>x.OpCode==OpCodes.Ret)!=1
                    || il[7].OpCode!=OpCodes.Ldc_I4_1 || il[12].OpCode!=OpCodes.Stloc_1
                    || !object.Equals((il[18].Operand is FieldReference ? ((FieldReference)il[18].Operand).FullName : null),"System.Boolean Projectile::SpawnedFromOtherPlayerProjectile")
                    || !object.Equals((il[265].Operand is MethodReference ? ((MethodReference)il[265].Operand).Name : null),"RegisterOverlappingGhostCollisionExceptions")
                    || il[266].OpCode!=OpCodes.Ret)
                    Issue("DerivedSpawnNativeShape",loc,label+"child local or initialized return does not match stock IL");
            }
            if(role=="transpiler" || role=="ilmanipulator") return; // Full role-specific ABI already validated above.
            bool pass=role=="postfix" && !Is(p.ReturnType,"System.Void","mscorlib");
            if(pass && (!Same(p.ReturnType,t.ReturnType) || p.Parameters.Count==0 || !Same(p.Parameters[0].ParameterType,t.ReturnType)))
                Issue("PatchReturn",loc,label+"pass-through postfix requires original result type as its first parameter and return");
            for(int k=pass?1:0;k<p.Parameters.Count;++k)
            {
                var a=p.Parameters[k];string n=a.Name;var arg=a.ParameterType;bool by=arg is ByReferenceType;
                TypeReference actual=null;
                if(n=="__state")
                {
                    string key=MethodId(t)+"/"+TypeId(p.DeclaringType);List<StateUse> uses;
                    if(!state.TryGetValue(key,out uses)) state[key]=uses=new List<StateUse>();
                    uses.Add(new StateUse{Type=TypeId(Element(arg)),Location=loc,Writer=role=="prefix" && by,
                        Target=t,Handler=p,Role=role,Installer=activeSite});
                    continue;
                }
                if(n=="__instance") { if(t.IsStatic) Issue("StaticTargetHasInstance",loc,label+n); else actual=t.DeclaringType; }
                else if(n=="__result") {if(Is(t.ReturnType,"System.Void","mscorlib")) Issue("VoidTargetHasResult",loc,label+n);else actual=Element(t.ReturnType);}
                else if(n=="__runOriginal")
                    {if(by || !Is(arg,"System.Boolean","mscorlib")) Issue("InjectionType",loc,label+"expected bool "+n);}
                else if(n=="__exception")
                    {if(role!="finalizer" || !Is(Element(arg),"System.Exception","mscorlib")) Issue("InjectionType",loc,label+"expected finalizer Exception "+n);}
                else if(n=="__originalMethod")
                    {if(by || !(Is(arg,"System.Reflection.MethodBase","mscorlib") || (!t.IsConstructor && Is(arg,"System.Reflection.MethodInfo","mscorlib")) || (t.IsConstructor && Is(arg,"System.Reflection.ConstructorInfo","mscorlib")))) Issue("InjectionType",loc,label+n);}
                else if(n=="__args")
                    {var arr=arg as ArrayType;if(arr==null || !arr.IsVector || !Is(arr.ElementType,"System.Object","mscorlib")) Issue("InjectionType",loc,label+"expected object[] "+n);}
                else if(n.StartsWith("___",StringComparison.Ordinal))
                {
                    string name=n.Substring(3);int idx;
                    FieldDefinition fd=int.TryParse(name,out idx)?(idx>=0 && idx<t.DeclaringType.Fields.Count?t.DeclaringType.Fields[idx]:null):FindFieldInHierarchy(t.DeclaringType,name);
                    if(fd==null || (t.IsStatic && !fd.IsStatic)) Issue("InjectedFieldMissing",loc,label+n+" not accessible on original");
                    else actual=fd.FieldType;
                }
                else
                {
                    int pos;ParameterDefinition orig=null;
                    if(n.StartsWith("__",StringComparison.Ordinal) && int.TryParse(n.Substring(2),out pos)) {if(pos>=0 && pos<t.Parameters.Count) orig=t.Parameters[pos];}
                    else orig=t.Parameters.FirstOrDefault(q=>q.Name==n);
                    if(orig==null) Issue("PatchParamNameMismatch",loc,label+n);
                    else
                    {
                        actual=Element(orig.ParameterType);
                        if(role=="prefix" && orig.IsOut && !by) Issue("OutReadBeforeOriginal",loc,label+n);
                    }
                }
                if(actual!=null && (by?!Same(Element(arg),actual):!Accepts(arg,actual))) Issue("InjectionType",loc,label+n+" expects "+arg.FullName+", original supplies "+actual.FullName);
                if(a.IsOut && !by) Issue("InjectionDirection",loc,label+n+" out without byref");
            }
        }
        internal void Finish()
        {
            if(sites==0) Issue("MissingPatchSites","module","No Harmony.Patch registration found");
            foreach(var group in state.Values)
            {
                var writers=group.Where(use=>use.Writer).ToArray();
                int distinct=writers.Select(use=>MethodId(use.Handler)).Distinct().Count();
                if(distinct>1)
                {
                    var installers=writers.Select(use=>use.Installer).ToArray();
                    var unwired=installers.Select(site=>site.M).Distinct().Where(method=>method.IsPrivate && !method.IsVirtual &&
                        !callers.ContainsKey(method) && !addressed.Contains(method)).Select(method=>method.FullName).ToArray();
                    bool disjoint=installers.All(first=>installers.All(second=>first==second || (first.M==second.M &&
                        !G(first.M).CanPrecede(first.I,second.I)))) && installers.Distinct().Count()==installers.Length;
                    string review=unwired.Length>0 ? "no static caller (verify wiring): "+string.Join(", ",unwired)
                        : disjoint ? "exclusive paths per installer call (verify repeated installs)"
                        : "verify co-installation and intentional sharing";
                    var evidence=writers.Select(use=>use.Location+" prefix "+use.Handler.FullName+
                        (use.Handler.Parameters.First(param=>param.Name=="__state").IsOut?" out":" ref")+" __state");
                    Console.WriteLine("[REVIEW][StateProducers] "+group[0].Target.FullName+" | owner="+group[0].Handler.DeclaringType.FullName+
                        " | distinct="+distinct+" | "+review+" | "+string.Join(" | ",evidence.Distinct().OrderBy(text=>text,StringComparer.Ordinal)));
                }
                if(writers.Length==0 || group.Select(u=>u.Type).Distinct().Count()!=1)
                    Issue("SharedState",group[0].Loc,"no matching byref prefix producer or incompatible shared __state: "+string.Join(", ",group.Select(x=>x.Type).Distinct())+"; uses: "+string.Join(" | ",group.Select(u=>u.Loc.Trim()+" "+u.Type).Distinct().OrderBy(x=>x,StringComparer.Ordinal)));
            }
            Console.WriteLine("PATCH SITES: "+sites+"; checked pairs by role: "+string.Join(" ",Roles.Select(r=>r+"="+(roleCounts.ContainsKey(r)?roleCounts[r]:0))));
        }
    }
}
