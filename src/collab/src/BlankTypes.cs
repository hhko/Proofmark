using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Proofmark.Cli
{
    /// <summary>
    /// 인터페이스와 추상 클래스와 대리자의 빈 물건(<see cref="BlankObjects"/>). 구현한 형식을 이 프로세스 안에서 만들고, 본문이 없는 멤버는 모두 stub의 답을 낸다. 답의 답도 부를 때 같은 길로 만든다.
    /// <para>
    /// 생성자는 돌리지 않고 종료자도 돌지 않는다. 본문이 있는 멤버(추상 클래스가 쓴 것)는 원래 것이 돈다. 인터페이스의 기본 구현은 stub의 답으로 덮는다: 제품의 본문이 모두 틀리기 때문이다.
    /// </para>
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = Answers.NotTrimmed)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = Answers.NotTrimmed)]
    static class BlankTypes
    {
        static readonly Dictionary<(Type, bool), Func<object?>> makers = [];
        static int count;

        static readonly MethodInfo value = typeof(BlankObjects).GetMethod(nameof(BlankObjects.Value))!, variable = typeof(BlankObjects).GetMethod(nameof(BlankObjects.Variable))!;

        public static object? Make(Type type, bool minus)
        {
            Func<object?>? make;
            lock (makers)
            {
                if (!makers.TryGetValue((type, minus), out make)) makers[(type, minus)] = make = typeof(Delegate).IsAssignableFrom(type) ? Function(type, minus) : Implementation(type, minus);
            }

            return make();
        }

        /// <summary>
        /// 형식 하나를 담을 어셈블리를 새로 만든다. 사용자의 형식과 멤버는 internal이나 private일 수 있으므로, 그 어셈블리들의 접근 제한을 보지 않겠다고 적는다(<see cref="IgnoresAccessChecksToAttribute"/>). 런타임은 그것을 한 번만 읽으므로 어셈블리를 함께 쓰지 않는다.
        /// </summary>
        static TypeBuilder Define(Type type, Type parent)
        {
            HashSet<Assembly> used = [];
            Use(type);
            // 이름은 이 형식이 든 곳에서 찾는다.
            var context = used.Select(AssemblyLoadContext.GetLoadContext).FirstOrDefault(static one => one is not null && one != AssemblyLoadContext.Default) ?? AssemblyLoadContext.GetLoadContext(typeof(BlankTypes).Assembly)!;
            using var _ = context.EnterContextualReflection();
            var name = "Proofmark.Blank" + ++count;
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new(name), AssemblyBuilderAccess.Run);
            var ignores = typeof(IgnoresAccessChecksToAttribute).GetConstructor([typeof(string)])!;
            foreach (var one in used) assembly.SetCustomAttribute(new CustomAttributeBuilder(ignores, [one.GetName().Name]));
            return assembly.DefineDynamicModule(name).DefineType("Blank", TypeAttributes.Public, parent);

            void Use(Type one)
            {
                for (var at = one; at is not null; at = at.BaseType)
                {
                    used.Add(at.Assembly);
                    foreach (var argument in at.GenericTypeArguments) Use(argument);
                }

                foreach (var above in one.GetInterfaces()) used.Add(above.Assembly);
            }
        }

        static Func<object?> Implementation(Type type, bool minus)
        {
            var builder = Define(type, type.IsInterface ? typeof(object) : type);
            if (type.IsInterface) builder.AddInterfaceImplementation(type);
            const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var open = type.IsInterface ? type.GetInterfaces().Append(type).SelectMany(static one => one.GetMethods(All)).Where(static one => one.IsVirtual && !one.IsFinal && (!one.IsStatic || one.IsAbstract)) : Abstract(type);
            foreach (var method in open) Write(builder, method, minus, type.IsInterface);
            WriteEquality(builder, type);
            // 부르지 않는 생성자. 없으면 부모의 인자 없는 생성자를 부르는 것이 생기는데, 부모에는 그것이 없을 수 있다.
            var never = builder.DefineConstructor(MethodAttributes.Private, CallingConventions.Standard, []).GetILGenerator();
            never.Emit(OpCodes.Ldnull);
            never.Emit(OpCodes.Throw);
            var made = builder.CreateType();
            return () => BlankObjects.Filled(type, () => RuntimeHelpers.GetUninitializedObject(made), minus);
        }

        /// <summary>같은 형식의 빈 물건끼리는 같고 해시도 같다. 컴파일러가 쓴 것(추상 record)은 필드로 견주므로 그대로 둔다. 사용자가 쓴 것은 덮는다: 제품의 것은 본문이 이미 틀려 늘 다르다고 답한다.</summary>
        static void WriteEquality(TypeBuilder builder, Type type)
        {
            var parent = type.IsInterface ? typeof(object) : type;
            foreach (var (name, parameters) in ((string, Type[])[])[(nameof(Equals), [typeof(object)]), (nameof(GetHashCode), [])])
            {
                var written = parent.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, parameters)!;
                if (written.IsFinal || written.IsAbstract || written.IsDefined(typeof(CompilerGeneratedAttribute), false)) continue;
                var code = builder.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig, written.ReturnType, parameters).GetILGenerator();
                if (parameters.Length == 0) code.Emit(OpCodes.Ldc_I4_0);
                else WriteSame(code, typeof(object));
                code.Emit(OpCodes.Ret);
            }
        }

        static void WriteSame(ILGenerator code, Type other)
        {
            code.Emit(OpCodes.Ldarg_0);
            code.Emit(OpCodes.Ldarg_1);
            code.Emit(OpCodes.Box, other);
            code.Emit(OpCodes.Call, typeof(BlankObjects).GetMethod(nameof(BlankObjects.AreSame))!);
        }

        /// <summary>추상 클래스에 본문이 없이 남은 메서드. 답의 형식을 좁혀 다시 적은 것(추상 record의 복사)이 있으면 그것만 채운다: 런타임이 위의 것도 그리로 보낸다.</summary>
        static List<MethodInfo> Abstract(Type type)
        {
            List<MethodInfo> met = [], left = [];
            for (var at = type; at is not null; at = at.BaseType)
            {
                foreach (var method in at.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(static one => one.IsVirtual))
                {
                    if (met.Exists(below => below.GetBaseDefinition() == method.GetBaseDefinition() || (below.IsDefined(typeof(PreserveBaseOverridesAttribute), false) && IsSame(below, method)))) continue;
                    met.Add(method);
                    if (method.IsAbstract) left.Add(method);
                }
            }

            return left;

            static bool IsSame(MethodInfo below, MethodInfo above) =>
                below.Name == above.Name && below.GetParameters().Select(static one => one.ParameterType).SequenceEqual(above.GetParameters().Select(static one => one.ParameterType));
        }

        static void Write(TypeBuilder builder, MethodInfo method, bool minus, bool isInterface)
        {
            var parameters = method.GetParameters();
            var attributes = MethodAttributes.HideBySig | (method.IsStatic ? MethodAttributes.Static : MethodAttributes.Virtual)
                | (isInterface ? MethodAttributes.Private | (method.IsStatic ? 0 : MethodAttributes.NewSlot | MethodAttributes.Final) : method.Attributes & MethodAttributes.MemberAccessMask);
            var made = builder.DefineMethod(isInterface ? method.DeclaringType!.FullName + "." + method.Name : method.Name, attributes, method.CallingConvention);
            var (from, to) = (method.GetGenericArguments(), (Type[])[]);
            if (from.Length > 0)
            {
                // 제약은 옮기지 않는다: 구현이 덜 요구하는 것은 괜찮고, 닫힌 제네릭 형식에서는 제약이 그 형식의 T를 그대로 가리켜 옮기면 맞지 않는다. ref struct를 받는 것은 덜 요구하는 쪽이라 옮겨야 한다.
                var defined = made.DefineGenericParameters([.. from.Select(static one => one.Name)]);
                foreach (var (one, like) in defined.Zip(from)) one.SetGenericParameterAttributes(like.GenericParameterAttributes & GenericParameterAttributes.AllowByRefLike);
                to = [.. defined];
            }

            Type Own(Type type) => Mapped(type, from, to);
            made.SetSignature(Own(method.ReturnType), method.ReturnParameter.GetRequiredCustomModifiers(), method.ReturnParameter.GetOptionalCustomModifiers(),
                [.. parameters.Select(one => Own(one.ParameterType))], [.. parameters.Select(static one => one.GetRequiredCustomModifiers())], [.. parameters.Select(static one => one.GetOptionalCustomModifiers())]);
            WriteAnswer(made.GetILGenerator(), method, Own, method.IsStatic ? 0 : 1, minus);
            // 부모의 가상 메서드는 이름과 서명으로 덮는다.
            if (isInterface) builder.DefineMethodOverride(made, method);
        }

        /// <summary>서명 안의 메서드 형식 변수를 새 메서드의 것으로 바꾼다.</summary>
        static Type Mapped(Type type, Type[] from, Type[] to)
        {
            if (Array.IndexOf(from, type) is >= 0 and var at) return to[at];
            if (from.Length == 0 || !type.ContainsGenericParameters) return type;
            if (type.IsByRef) return Mapped(type.GetElementType()!, from, to).MakeByRefType();
            if (type.IsPointer) return Mapped(type.GetElementType()!, from, to).MakePointerType();
            if (type.IsArray) return type.IsSZArray ? Mapped(type.GetElementType()!, from, to).MakeArrayType() : Mapped(type.GetElementType()!, from, to).MakeArrayType(type.GetArrayRank());
            return type.GetGenericTypeDefinition().MakeGenericType([.. type.GetGenericArguments().Select(one => Mapped(one, from, to))]);
        }

        /// <summary>out 인자를 채우고 답을 돌려주는 본문. 끝났는지 묻는 것(<c>IsCompleted</c>)에는 끝났다고 답한다: 아니면 기다리는 쪽이 끝나지 않는다.</summary>
        static void WriteAnswer(ILGenerator code, MethodInfo method, Func<Type, Type> own, int first, bool minus)
        {
            foreach (var one in method.GetParameters().Where(static one => one.IsOut && !one.IsIn && one.ParameterType.IsByRef))
            {
                var target = own(one.ParameterType.GetElementType()!);
                code.Emit(OpCodes.Ldarg, (short)(one.Position + first));
                Push(code, target, minus: false);
                code.Emit(OpCodes.Stobj, target);
            }

            if (method.ReturnType.IsByRef)
            {
                // 칸이 하나인 새 배열의 자리. 배열에 담지 못하는 것이면 null 참조다.
                var place = own(method.ReturnType.GetElementType()!);
                if (IsHeld(place))
                {
                    code.Emit(OpCodes.Ldc_I4_1);
                    code.Emit(OpCodes.Newarr, place);
                    code.Emit(OpCodes.Dup);
                    code.Emit(OpCodes.Ldc_I4_0);
                    Push(code, place, minus);
                    code.Emit(OpCodes.Stelem, place);
                    code.Emit(OpCodes.Ldc_I4_0);
                    code.Emit(OpCodes.Ldelema, place);
                }
                else
                {
                    code.Emit(OpCodes.Ldc_I4_0);
                    code.Emit(OpCodes.Conv_U);
                }
            }
            else if (method.ReturnType == typeof(bool) && method.Name == "get_IsCompleted") code.Emit(OpCodes.Ldc_I4_1);
            // IEquatable<T>.Equals
            else if (method is { IsStatic: false, Name: nameof(Equals) } && method.ReturnType == typeof(bool) && method.GetParameters() is [var other] && IsHeld(own(other.ParameterType)) && !other.ParameterType.IsByRef) WriteSame(code, own(other.ParameterType));
            else if (method is { IsStatic: false, Name: nameof(GetHashCode) } && method.ReturnType == typeof(int) && method.GetParameters() is []) code.Emit(OpCodes.Ldc_I4_0);
            else if (method.ReturnType != typeof(void)) Push(code, own(method.ReturnType), minus);
            code.Emit(OpCodes.Ret);
        }

        /// <summary>형식 인자나 배열의 원소가 될 수 있는 형식인가.</summary>
        static bool IsHeld(Type type) => type.IsArray || (type.IsGenericParameter ? !type.GenericParameterAttributes.HasFlag(GenericParameterAttributes.AllowByRefLike)
            : !type.IsPointer && !type.IsFunctionPointer && !(type.IsGenericType ? type.GetGenericTypeDefinition() : type).IsByRefLike);

        static void Push(ILGenerator code, Type type, bool minus)
        {
            if (IsHeld(type))
            {
                code.Emit(minus ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                code.Emit(OpCodes.Call, (type.IsGenericParameter ? variable : value).MakeGenericMethod(type));
                return;
            }

            var local = code.DeclareLocal(type);
            code.Emit(OpCodes.Ldloca, local);
            code.Emit(OpCodes.Initobj, type);
            code.Emit(OpCodes.Ldloc, local);
        }

        /// <summary>대리자: 답만 내는 정적 메서드를 가리킨다.</summary>
        static Func<object?> Function(Type type, bool minus)
        {
            var invoke = type.GetMethod("Invoke")!;
            var parameters = invoke.GetParameters();
            var builder = Define(type, typeof(object));
            var made = builder.DefineMethod("Invoke", MethodAttributes.Public | MethodAttributes.Static, CallingConventions.Standard, invoke.ReturnType, invoke.ReturnParameter.GetRequiredCustomModifiers(), null,
                [.. parameters.Select(static one => one.ParameterType)], [.. parameters.Select(static one => one.GetRequiredCustomModifiers())], null);
            WriteAnswer(made.GetILGenerator(), invoke, static one => one, 0, minus);
            var method = builder.CreateType().GetMethod("Invoke")!;
            return () => method.CreateDelegate(type);
        }
    }
}

namespace System.Runtime.CompilerServices
{
    /// <summary>런타임이 이름으로 알아보는 표시: 이 어셈블리의 코드는 적은 어셈블리의 접근 제한을 보지 않는다.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    sealed class IgnoresAccessChecksToAttribute(string assemblyName) : Attribute
    {
        public string AssemblyName { get; } = assemblyName;
    }
}
