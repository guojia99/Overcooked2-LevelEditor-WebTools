using System;
using System.Reflection;
using System.Reflection.Emit;

namespace CustomStub
{
    // The asmdef cannot reference the host. Emit real host byrefs, never boxed scores.
    internal static class HordeSuperScoreCodec
    {
        internal static MethodInfo SerialiseTarget;
        internal static MethodInfo DeserialiseTarget;
        internal static MethodInfo SerialisePrefix;
        internal static MethodInfo DeserialisePrefix;
        private static Type s_scoreType;
        private static FieldInfo s_active;

        internal static void SetActive(bool active)
        {
            if (s_active != null) s_active.SetValue(null, active);
        }

        internal static void Initialise(Type scoreType)
        {
            if (s_scoreType != null)
            {
                if (s_scoreType != scoreType) throw new InvalidOperationException("HordeSuper score assembly identity changed");
                return;
            }
            if (!scoreType.IsValueType || !scoreType.IsVisible) throw new InvalidOperationException("Expected public score struct");
            var targets = new MethodInfo[2];
            var streams = new MethodInfo[2];
            var names = new[] { "Serialise", "Deserialise" };
            for (int i = 0; i < names.Length; i++)
            {
                var target = scoreType.GetMethod(names[i], BindingFlags.Public | BindingFlags.Instance);
                if (target == null || target.GetParameters().Length != 1
                    || target.ReturnType != (i == 0 ? typeof(void) : typeof(bool)))
                    throw new MissingMethodException(scoreType.FullName, names[i]);
                // Derive stream identity from the actual target, not a name cache.
                var stream = target.GetParameters()[0].ParameterType;
                if (!stream.IsClass || !stream.IsVisible || stream.FullName != "BitStream.BitStream" + (i == 0 ? "Writer" : "Reader"))
                    throw new InvalidOperationException("Unexpected score stream signature");
                streams[i] = stream.GetMethod(i == 0 ? "Write" : "ReadUInt32", BindingFlags.Public | BindingFlags.Instance,
                    null, i == 0 ? new[] { typeof(uint), typeof(int) } : new[] { typeof(int) }, null);
                if (streams[i] == null || streams[i].ReturnType != (i == 0 ? typeof(void) : typeof(uint)))
                    throw new MissingMethodException(stream.FullName, i == 0 ? "Write(uint,int)" : "ReadUInt32(int)");
                targets[i] = target;
            }
            var fields = new FieldInfo[4];
            var fieldNames = new[] { "TotalHealth", "TotalMoneyEarned", "TotalMoneySpent", "TotalEnemiesDefeated" };
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i] = scoreType.GetField(fieldNames[i], BindingFlags.Public | BindingFlags.Instance);
                if (fields[i] == null || fields[i].FieldType != typeof(int) || fields[i].IsInitOnly)
                    throw new MissingFieldException(scoreType.FullName, fieldNames[i]);
            }
            var name = new AssemblyName("HordeSuper.ScoreCodec");
#if NET8_0_OR_GREATER
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
#else
            var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
#endif
            var builder = assembly.DefineDynamicModule(name.Name).DefineType("HordeSuperTypedScoreCodec",
                TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
            var active = builder.DefineField("s_active", typeof(bool), FieldAttributes.Public | FieldAttributes.Static);
            for (int i = 0; i < targets.Length; i++)
            {
                var args = i == 0
                    ? new[] { scoreType.MakeByRefType(), targets[i].GetParameters()[0].ParameterType }
                    : new[] { scoreType.MakeByRefType(), targets[i].GetParameters()[0].ParameterType, typeof(bool).MakeByRefType() };
                var prefix = builder.DefineMethod(names[i] + "Prefix", MethodAttributes.Public | MethodAttributes.Static, typeof(bool), args);
                prefix.DefineParameter(1, ParameterAttributes.None, "__instance");
                prefix.DefineParameter(2, ParameterAttributes.None, "__0");
                if (i == 1) prefix.DefineParameter(3, ParameterAttributes.None, "__result");
                var il = prefix.GetILGenerator();
                var enabled = il.DefineLabel();
                il.Emit(OpCodes.Ldsfld, active);
                il.Emit(OpCodes.Brtrue, enabled);
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Ret);
                il.MarkLabel(enabled);
                foreach (var field in fields)
                {
                    il.Emit(i == 0 ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0);
                    il.Emit(i == 0 ? OpCodes.Ldarg_0 : OpCodes.Ldarg_1);
                    if (i == 0) { il.Emit(OpCodes.Ldfld, field); il.Emit(OpCodes.Conv_U4); }
                    il.Emit(OpCodes.Ldc_I4, 32);
                    il.Emit(OpCodes.Callvirt, streams[i]);
                    if (i == 1) { il.Emit(OpCodes.Conv_I4); il.Emit(OpCodes.Stfld, field); }
                }
                if (i == 1)
                {
                    il.Emit(OpCodes.Ldarg_2);
                    il.Emit(OpCodes.Ldc_I4_1);
                    il.Emit(OpCodes.Stind_I1);
                }
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Ret);
            }
            var generated = builder.CreateType();
            SerialiseTarget = targets[0];
            DeserialiseTarget = targets[1];
            SerialisePrefix = generated.GetMethod("SerialisePrefix");
            DeserialisePrefix = generated.GetMethod("DeserialisePrefix");
            s_active = generated.GetField("s_active");
            s_scoreType = scoreType;
        }
    }
}
