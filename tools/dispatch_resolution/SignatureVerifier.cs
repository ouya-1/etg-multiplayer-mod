using Mono.Cecil;

namespace DispatchResolution;

// Cecil selects the candidate. This verifier can only reject it, never select an
// overload by a name/string or infer a replacement from neighboring definitions.
// FullName alone loses calling convention, generic arity and nominal type scopes.
internal static class SignatureVerifier
{
    internal static void Verify(MethodReference operand, MethodDefinition target)
    {
        MethodReference method = operand.GetElementMethod();
        if (method.Name != target.Name || method.HasThis != target.HasThis ||
            method.ExplicitThis != target.ExplicitThis || method.CallingConvention != target.CallingConvention ||
            method.GenericParameters.Count != target.GenericParameters.Count ||
            method.Parameters.Count != target.Parameters.Count)
            throw new ScopeFailure("resolved-method-signature-mismatch");
        var declaring = method.DeclaringType.Resolve();
        if (declaring == null) throw new ScopeFailure("declaring-type-not-resolved", "resolution-unavailable");
        if (method.DeclaringType is GenericInstanceType instance && instance.GenericArguments.Count != declaring.GenericParameters.Count)
            throw new ScopeFailure("invalid-generic-type-arity");
        if (declaring != target.DeclaringType && (declaring.HasGenericParameters || target.DeclaringType.HasGenericParameters))
            throw new ScopeFailure("inherited-generic-signature-verification-unavailable", "resolution-unavailable");
        if (!TypeEqual(method.ReturnType, target.ReturnType) ||
            method.Parameters.Where((x, i) => !TypeEqual(x.ParameterType, target.Parameters[i].ParameterType)).Any())
            throw new ScopeFailure("resolved-method-signature-mismatch");
    }
    static string? ScopeIdentity(IMetadataScope? scope) => scope switch {
        AssemblyNameReference assembly => assembly.FullName,
        ModuleDefinition module when module.Assembly != null && module == module.Assembly.MainModule => module.Assembly.Name.FullName,
        _ => null
    };
    static bool TypeEqual(TypeReference a, TypeReference b)
    {
        if (a.MetadataType != b.MetadataType) return false;
        if (a is GenericParameter || b is GenericParameter)
            return a is GenericParameter x && b is GenericParameter y && x.Type == y.Type && x.Position == y.Position;
        if (a is GenericInstanceType || b is GenericInstanceType)
            return a is GenericInstanceType x && b is GenericInstanceType y && TypeEqual(x.ElementType, y.ElementType) &&
                x.GenericArguments.Count == y.GenericArguments.Count && !x.GenericArguments.Where((t, i) => !TypeEqual(t, y.GenericArguments[i])).Any();
        if (a is ArrayType || b is ArrayType)
            return a is ArrayType x && b is ArrayType y && x.IsVector == y.IsVector && x.Rank == y.Rank &&
                TypeEqual(x.ElementType, y.ElementType) && !x.Dimensions.Where((d, i) =>
                    d.LowerBound != y.Dimensions[i].LowerBound || d.UpperBound != y.Dimensions[i].UpperBound).Any();
        if (a is IModifierType || b is IModifierType)
            return a is IModifierType x && b is IModifierType y && TypeEqual(x.ModifierType, y.ModifierType) && TypeEqual(x.ElementType, y.ElementType);
        if (a is FunctionPointerType || b is FunctionPointerType)
            return a is FunctionPointerType x && b is FunctionPointerType y && x.HasThis == y.HasThis && x.ExplicitThis == y.ExplicitThis &&
                x.CallingConvention == y.CallingConvention && x.Parameters.Count == y.Parameters.Count && TypeEqual(x.ReturnType, y.ReturnType) &&
                !x.Parameters.Where((p, i) => !TypeEqual(p.ParameterType, y.Parameters[i].ParameterType)).Any();
        if (a is TypeSpecification || b is TypeSpecification)
            return a is TypeSpecification x && b is TypeSpecification y && TypeEqual(x.ElementType, y.ElementType);
        // Primitive CLI element types have intrinsic identities and require no host DLL.
        if (a.MetadataType is MetadataType.Void or MetadataType.Boolean or MetadataType.Char or MetadataType.SByte or
            MetadataType.Byte or MetadataType.Int16 or MetadataType.UInt16 or MetadataType.Int32 or MetadataType.UInt32 or
            MetadataType.Int64 or MetadataType.UInt64 or MetadataType.Single or MetadataType.Double or MetadataType.String or
            MetadataType.TypedByReference or MetadataType.IntPtr or MetadataType.UIntPtr or MetadataType.Object) return true;
        string? leftScope = ScopeIdentity(a.Scope), rightScope = ScopeIdentity(b.Scope);
        if (leftScope != null && leftScope == rightScope && a.FullName == b.FullName) return true;
        // Different nominal references can agree only through Cecil-resolved input
        // definitions (e.g. a type forwarder). No host/framework resolver is available.
        var left = a.Resolve();
        var right = b.Resolve();
        return left != null && right != null && left.Module == right.Module && left.MetadataToken == right.MetadataToken;
    }
}
