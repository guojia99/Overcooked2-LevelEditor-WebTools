using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace CustomStub
{
    // Local, lazy reflection cache: no Assembly-CSharp reference in the runtime asmdef.
    internal static class HordeSuperApi
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic
            | BindingFlags.Static | BindingFlags.Instance;
        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>();
        private static readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();
        private static readonly Dictionary<string, PropertyInfo> Properties = new Dictionary<string, PropertyInfo>();
        private static readonly Dictionary<string, MethodInfo> Methods = new Dictionary<string, MethodInfo>();

        internal static Type Type(string name)
        {
            Type value;
            if (!Types.TryGetValue(name, out value))
            {
                value = GameApi.Find(name);
                if (value == null) throw new MissingMemberException(name);
                Types.Add(name, value);
            }
            return value;
        }

        internal static FieldInfo Field(Type type, string name)
        {
            var key = type.FullName + ":" + name;
            FieldInfo value;
            if (!Fields.TryGetValue(key, out value))
            {
                var current = type;
                while (current != null && value == null)
                {
                    value = current.GetField(name, Flags);
                    current = current.BaseType;
                }
                if (value == null) throw new MissingFieldException(type.FullName, name);
                Fields.Add(key, value);
            }
            return value;
        }

        internal static object Get(object obj, string name)
        {
            return Field(obj.GetType(), name).GetValue(obj);
        }

        internal static void Set(object obj, string name, object value)
        {
            var field = Field(obj.GetType(), name);
            if (value != null && !field.FieldType.IsInstanceOfType(value))
                value = Convert.ChangeType(value, field.FieldType, CultureInfo.InvariantCulture);
            field.SetValue(obj, value);
        }

        internal static object Property(object obj, string name)
        {
            var key = obj.GetType().FullName + ":" + name;
            PropertyInfo prop;
            if (!Properties.TryGetValue(key, out prop))
            {
                prop = obj.GetType().GetProperty(name, Flags);
                if (prop == null) throw new MissingMemberException(key);
                Properties.Add(key, prop);
            }
            return prop.GetValue(obj, null);
        }

        internal static MethodInfo Method(Type type, string name, int arity)
        {
            var key = type.FullName + ":" + name + ":" + arity;
            MethodInfo value;
            if (!Methods.TryGetValue(key, out value))
            {
                foreach (var candidate in type.GetMethods(Flags))
                    if (candidate.Name == name && candidate.GetParameters().Length == arity)
                    {
                        if (value != null) throw new AmbiguousMatchException(key);
                        value = candidate;
                    }
                if (value == null) throw new MissingMethodException(key);
                Methods.Add(key, value);
            }
            return value;
        }

        internal static object Call(object obj, string name, params object[] args)
        {
            return Method(obj.GetType(), name, args.Length).Invoke(obj, args);
        }

        internal static object Static(string type, string name, params object[] args)
        {
            return Method(Type(type), name, args.Length).Invoke(null, args);
        }
    }
}
