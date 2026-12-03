using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;

namespace CustomStub
{
    // The runtime is loaded from bytes. Read the host's JSON tree through
    // reflection so nested DTOs do not depend on Unity's native type registry.
    internal static class HordeSuperJson
    {
        internal static HordeSuperMode Parse(string json)
        {
            var mapper = HordeSuperApi.Type("LitJson.JsonMapper");
            MethodInfo parse = null;
            foreach (var candidate in mapper.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                var parameters = candidate.GetParameters();
                if (candidate.Name == "ToObject" && !candidate.IsGenericMethod && parameters.Length == 1
                    && parameters[0].ParameterType == typeof(string))
                    parse = candidate;
            }
            if (parse == null) throw new MissingMethodException(mapper.FullName, "ToObject(string)");
            object tree;
            var previousCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                // The host reader uses current-culture TryParse for JSON numbers.
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                tree = parse.Invoke(null, new object[] { json });
            }
            catch (TargetInvocationException ex)
            {
                throw new InvalidOperationException("Invalid HordeSuper JSON", ex.InnerException ?? ex);
            }
            finally { Thread.CurrentThread.CurrentCulture = previousCulture; }
            return (HordeSuperMode)new Reader().Read(tree, typeof(HordeSuperMode), "$");
        }

        private sealed class Reader
        {
            private readonly Type m_wrapper = HordeSuperApi.Type("LitJson.IJsonWrapper");
            private readonly Dictionary<string, MethodInfo> m_getters = new Dictionary<string, MethodInfo>();

            internal object Read(object value, Type type, string path)
            {
                if (value == null)
                {
                    Require(!type.IsValueType, path, type.Name);
                    return null;
                }
                Require(m_wrapper.IsInstanceOfType(value), path, "JSON value");
                if (type == typeof(string))
                {
                    Require(Is(value, "String"), path, "string");
                    return Get(value, "GetString");
                }
                if (type == typeof(bool))
                {
                    Require(Is(value, "Boolean"), path, "boolean");
                    return Get(value, "GetBoolean");
                }
                if (type == typeof(int))
                {
                    var number = Number(value, path);
                    Require(number >= int.MinValue && number <= int.MaxValue
                        && Math.Truncate(number) == number, path, "32-bit integer");
                    return (int)number;
                }
                if (type == typeof(float))
                {
                    var number = Number(value, path);
                    Require(number >= -float.MaxValue && number <= float.MaxValue, path, "finite single-precision number");
                    return (float)number;
                }
                if (type.IsArray)
                {
                    Require(Is(value, "Array"), path, "array");
                    var items = (IList)value;
                    var elementType = type.GetElementType();
                    var result = Array.CreateInstance(elementType, items.Count);
                    for (int i = 0; i < items.Count; i++)
                        result.SetValue(Read(items[i], elementType, path + "[" + i + "]"), i);
                    return result;
                }
                Require(IsDto(type) && Is(value, "Object"), path, "configuration object");
                var fields = (IDictionary)value;
                var instance = Activator.CreateInstance(type);
                foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (fields.Contains(field.Name))
                        field.SetValue(instance, Read(fields[field.Name], field.FieldType, path + "." + field.Name));
                return instance;
            }

            private double Number(object value, string path)
            {
                if (Is(value, "Int")) return (int)Get(value, "GetInt");
                if (Is(value, "Long")) return (long)Get(value, "GetLong");
                Require(Is(value, "Double"), path, "number");
                var result = (double)Get(value, "GetDouble");
                Require(!double.IsNaN(result) && !double.IsInfinity(result), path, "finite number");
                return result;
            }

            private bool Is(object value, string kind)
            {
                return (bool)Get(value, "get_Is" + kind);
            }

            private object Get(object value, string name)
            {
                MethodInfo method;
                if (!m_getters.TryGetValue(name, out method))
                {
                    method = m_wrapper.GetMethod(name);
                    if (method == null) throw new MissingMethodException(m_wrapper.FullName, name);
                    m_getters.Add(name, method);
                }
                return method.Invoke(value, null);
            }

            private static bool IsDto(Type type)
            {
                return type == typeof(HordeSuperMode) || type == typeof(HordeSuperSettings)
                    || type == typeof(HordeSuperPlayer) || type == typeof(HordeSuperRule)
                    || type == typeof(HordeSuperWave) || type == typeof(HordeDoorQueue);
            }

            private static void Require(bool condition, string path, string expected)
            {
                if (!condition) throw new InvalidOperationException("HordeSuper JSON " + path + " requires " + expected);
            }
        }
    }
}
