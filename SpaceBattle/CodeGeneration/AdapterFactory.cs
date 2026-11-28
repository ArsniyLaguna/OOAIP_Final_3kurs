using System.Reflection;
using System.Reflection.Emit;

namespace SpaceBattle.CodeGeneration;

/// <summary>Создаёт реализацию интерфейса, передающую вызовы обработчику объекта.</summary>
public static class AdapterFactory
{
    private static readonly AssemblyBuilder Assembly = AssemblyBuilder.DefineDynamicAssembly(
        new AssemblyName("SpaceBattle.DynamicAdapters"), AssemblyBuilderAccess.Run);
    private static readonly ModuleBuilder Module = Assembly.DefineDynamicModule("Adapters");
    private static readonly object Gate = new();
    private static readonly Dictionary<Type, Type> Types = new();

    public static T Create<T>(Func<string, object?[], object?> dispatch) where T : class
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        var contract = typeof(T);
        lock (Gate)
        {
            if (!Types.TryGetValue(contract, out var adapter))
            {
                adapter = Generate(contract);
                Types.Add(contract, adapter);
            }
            return (T)Activator.CreateInstance(adapter, dispatch)!;
        }
    }

    private static Type Generate(Type contract)
    {
        if (!contract.IsInterface || !contract.IsVisible || contract.ContainsGenericParameters)
            throw new ArgumentException("Требуется открыто доступный закрытый интерфейс.", nameof(contract));
        var interfaces = contract.GetInterfaces().Append(contract).Distinct().ToArray();
        var methods = interfaces.SelectMany(i => i.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)).Distinct().ToArray();
        foreach (var method in methods)
        {
            if (method.IsGenericMethod || method.IsSpecialName || method.ReturnType.IsByRef || method.ReturnType.IsByRefLike ||
                method.GetParameters().Any(p => p.ParameterType.IsByRef || p.ParameterType.IsByRefLike || p.ParameterType.IsPointer) || method.ReturnType.IsPointer)
                throw new NotSupportedException($"Метод {method.Name} не поддерживается генератором.");
        }
        var builder = Module.DefineType($"Adapter_{Guid.NewGuid():N}", TypeAttributes.Public | TypeAttributes.Sealed);
        builder.AddInterfaceImplementation(contract);
        var handler = builder.DefineField("_dispatch", typeof(Func<string, object?[], object?>), FieldAttributes.Private | FieldAttributes.InitOnly);
        var ctor = builder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [handler.FieldType]);
        var il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes)!);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, handler);
        il.Emit(OpCodes.Ret);
        for (var index = 0; index < methods.Length; index++)
            Implement(builder, handler, methods[index], index);
        return builder.CreateType()!;
    }

    private static void Implement(TypeBuilder builder, FieldInfo handler, MethodInfo method, int index)
    {
        var parameters = method.GetParameters();
        var body = builder.DefineMethod($"Method_{index}", MethodAttributes.Private | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot,
            method.ReturnType, parameters.Select(p => p.ParameterType).ToArray());
        var il = body.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, handler);
        il.Emit(OpCodes.Ldstr, method.Name);
        il.Emit(OpCodes.Ldc_I4, parameters.Length);
        il.Emit(OpCodes.Newarr, typeof(object));
        for (var i = 0; i < parameters.Length; i++)
        {
            il.Emit(OpCodes.Dup);
            il.Emit(OpCodes.Ldc_I4, i);
            il.Emit(OpCodes.Ldarg, i + 1);
            if (parameters[i].ParameterType.IsValueType) il.Emit(OpCodes.Box, parameters[i].ParameterType);
            il.Emit(OpCodes.Stelem_Ref);
        }
        il.Emit(OpCodes.Callvirt, typeof(Func<string, object?[], object?>).GetMethod("Invoke")!);
        if (method.ReturnType == typeof(void)) il.Emit(OpCodes.Pop);
        else if (method.ReturnType.IsValueType) il.Emit(OpCodes.Unbox_Any, method.ReturnType);
        else il.Emit(OpCodes.Castclass, method.ReturnType);
        il.Emit(OpCodes.Ret);
        builder.DefineMethodOverride(body, method);
    }
}
