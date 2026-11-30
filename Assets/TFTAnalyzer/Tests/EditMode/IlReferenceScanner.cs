using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

namespace TFTAnalyzer.Tests
{
    /// <summary>
    /// Phase-1 IL token scanner shared by separation tests: method-body tokens plus field, property, method signature,
    /// base type and interface checks, generic method arguments, local variable signatures and catch clause types.
    /// <see cref="WithNested"/> adds nested and compiler-generated types.
    /// </summary>
    internal static class IlReferenceScanner
    {
        internal const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                          BindingFlags.Static | BindingFlags.DeclaredOnly;

        private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (OpCode)field.GetValue(null))
            .ToDictionary(code => code.Value);

        /// <summary>Resolves every type, field and method token in a method body.</summary>
        internal static List<MemberInfo> References(MethodBase method)
        {
            var result = new List<MemberInfo>();
            var il = method.GetMethodBody()?.GetILAsByteArray();
            if (il == null) return result;
            var typeArguments = method.DeclaringType != null && method.DeclaringType.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
            var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
            for (var i = 0; i < il.Length;)
            {
                var code = il[i] == 0xFE ? OpCodesByValue[unchecked((short)(0xFE00 | il[i + 1]))] : OpCodesByValue[il[i]];
                i += code.Size;
                switch (code.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8: case OperandType.InlineR: i += 8; break;
                    case OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                    case OperandType.InlineField: case OperandType.InlineMethod: case OperandType.InlineType: case OperandType.InlineTok:
                        var token = BitConverter.ToInt32(il, i);
                        i += 4;
                        try { result.Add(method.Module.ResolveMember(token, typeArguments, methodArguments)); }
                        catch (ArgumentException) { }
                        break;
                    default: i += 4; break;
                }
            }
            return result;
        }

        /// <summary>Violations declared directly on <paramref name="type"/> (not its nested types).</summary>
        internal static List<string> Violations(Type type, Func<MemberInfo, bool> forbidden)
        {
            var violations = new List<string>();
            if ((type.BaseType != null && forbidden(type.BaseType)) || type.GetInterfaces().Any(forbidden)) violations.Add(type.FullName + " base");
            foreach (var field in type.GetFields(All).Where(forbidden)) violations.Add(type.FullName + "." + field.Name);
            foreach (var property in type.GetProperties(All).Where(p => forbidden(p.PropertyType))) violations.Add(type.FullName + "." + property.Name);
            foreach (var method in type.GetConstructors(All).Cast<MethodBase>().Concat(type.GetMethods(All)))
            {
                if (forbidden(method)) violations.Add(type.FullName + "." + method.Name + " signature");
                // Local variable signatures and catch clauses can name a type that no instruction token mentions.
                MethodBody body;
                try { body = method.GetMethodBody(); } catch (Exception) { body = null; }
                foreach (var local in body?.LocalVariables ?? (IList<LocalVariableInfo>)Array.Empty<LocalVariableInfo>())
                    if (forbidden(local.LocalType)) violations.Add(type.FullName + "." + method.Name + " local " + local.LocalType.FullName);
                foreach (var clause in body?.ExceptionHandlingClauses ?? (IList<ExceptionHandlingClause>)Array.Empty<ExceptionHandlingClause>())
                    // Only typed catch clauses carry CatchType; finally, fault and filter clauses are skipped.
                    if (clause.Flags == ExceptionHandlingClauseOptions.Clause && forbidden(clause.CatchType))
                        violations.Add(type.FullName + "." + method.Name + " catch " + clause.CatchType.FullName);
                foreach (var reference in References(method).Where(forbidden))
                    violations.Add(type.FullName + "." + method.Name + " -> " + reference.DeclaringType?.FullName + "." + reference.Name);
            }
            return violations;
        }

        /// <summary>The type and, recursively, every nested type including lambda closures and async state machines.</summary>
        internal static IEnumerable<Type> WithNested(Type type)
        {
            yield return type;
            foreach (var nested in type.GetNestedTypes(All))
                foreach (var inner in WithNested(nested)) yield return inner;
        }

        /// <summary>A member rule: the type itself (with element and generic arguments), its declaring type or any signature type.</summary>
        internal static Func<MemberInfo, bool> Rule(Func<Type, bool> forbiddenType)
        {
            bool IsForbidden(Type type)
            {
                if (type == null) return false;
                if (type.HasElementType) return IsForbidden(type.GetElementType());
                if (type.IsGenericType && type.GetGenericArguments().Any(IsForbidden)) return true;
                return forbiddenType(type);
            }
            return member =>
            {
                switch (member)
                {
                    case null: return false;
                    case Type type: return IsForbidden(type);
                    case FieldInfo field: return IsForbidden(field.DeclaringType) || IsForbidden(field.FieldType);
                    // Generic method arguments may name a type that appears in neither the return nor parameter types.
                    case MethodInfo method: return IsForbidden(method.DeclaringType) || IsForbidden(method.ReturnType) ||
                                                   method.GetParameters().Any(p => IsForbidden(p.ParameterType)) ||
                                                   (method.IsGenericMethod && method.GetGenericArguments().Any(IsForbidden));
                    case ConstructorInfo constructor: return IsForbidden(constructor.DeclaringType) ||
                                                             constructor.GetParameters().Any(p => IsForbidden(p.ParameterType));
                    default: return IsForbidden(member.DeclaringType);
                }
            };
        }
    }
}
