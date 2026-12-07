using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityInfoBridge
{
    // Metadata only: never construct a type, evaluate a property, or read a static value.
    internal static class ManagedTypeCatalog
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<Assembly, Type[]> Cache = new Dictionary<Assembly, Type[]>();

        internal static string NameOf(Type type) { return type == null ? null : type.FullName ?? type.Name; }

        internal static bool AssemblyMatches(Assembly assembly, string filter)
        {
            return string.IsNullOrEmpty(filter) ||
                string.Equals(assembly.GetName().Name, filter, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(assembly.FullName, filter, StringComparison.OrdinalIgnoreCase);
        }

        internal static Dictionary<string, object> Describe(Type type)
        {
            return new Dictionary<string, object>
            {
                { "name", type.Name }, { "full_name", NameOf(type) }, { "namespace", type.Namespace },
                { "assembly", type.Assembly.GetName().Name }, { "assembly_full_name", type.Assembly.FullName },
                { "kind", type.IsInterface ? "interface" : type.IsEnum ? "enum" : type.IsValueType ? "struct" : "class" },
                { "base_type", NameOf(type.BaseType) },
                { "is_abstract", type.IsAbstract }, { "is_generic", type.IsGenericType }
            };
        }

        internal static Dictionary<string, object> Page<T>(IList<T> items, int offset, int limit, Func<T, object> map)
        {
            int start = Math.Min(items.Count, offset);
            int count = Math.Min(items.Count - start, limit);
            var page = new List<object>(count);
            for (int i = 0; i < count; i++) page.Add(map(items[start + i]));
            return new Dictionary<string, object>
            {
                { "items", page }, { "count", count }, { "total", items.Count },
                { "offset", offset }, { "limit", limit },
                { "next_offset", start + count < items.Count ? (object)(start + count) : null }
            };
        }

        internal static Dictionary<string, object> ListAssemblies(string query, int offset, int limit)
        {
            var assemblies = new List<Assembly>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (string.IsNullOrEmpty(query) ||
                    (assembly.FullName ?? assembly.GetName().Name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    assemblies.Add(assembly);
            assemblies.Sort(delegate(Assembly x, Assembly y) { return string.CompareOrdinal(x.FullName, y.FullName); });
            return Page(assemblies, offset, limit, delegate(Assembly a)
            {
                var identity = a.GetName();
                return new Dictionary<string, object>
                {
                    { "name", identity.Name }, { "full_name", a.FullName },
                    { "version", identity.Version == null ? null : identity.Version.ToString() }
                };
            });
        }

        internal static List<Type> QueryTypes(string query, string assembly, string baseType, string mode, out int incomplete, Func<Type, string, bool> additionalInheritance = null)
        {
            incomplete = 0;
            var result = new List<Type>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!AssemblyMatches(a, assembly)) continue;
                if (mode == "exact-full")
                {
                    try
                    {
                        Type exact = a.GetType(query, false, false);
                        if (exact != null && exact.Assembly == a && !result.Contains(exact)) result.Add(exact);
                    }
                    catch (Exception) { incomplete++; }
                    continue;
                }

                bool partial;
                Type[] types = ReadTypes(a, out partial);
                if (partial) incomplete++;
                foreach (Type type in types)
                {
                    if (type == null || (!Matches(type.Name, query, mode) && !Matches(NameOf(type), query, mode))) continue;
                    if (!string.IsNullOrEmpty(baseType))
                    {
                        try
                        {
                            if (!Inherits(type, baseType) &&
                                (additionalInheritance == null || !additionalInheritance(type, baseType))) continue;
                        }
                        catch (Exception) { continue; }
                    }
                    result.Add(type);
                }
            }
            result.Sort(delegate(Type x, Type y)
            {
                int c = string.CompareOrdinal(NameOf(x), NameOf(y));
                return c != 0 ? c : string.CompareOrdinal(x.Assembly.FullName, y.Assembly.FullName);
            });
            return result;
        }

        private static bool Inherits(Type type, string name)
        {
            for (Type ancestor = type.BaseType; ancestor != null; ancestor = ancestor.BaseType)
                if (NameOf(ancestor) == name) return true;
            foreach (Type iface in type.GetInterfaces())
                if (NameOf(iface) == name) return true;
            return false;
        }

        internal static bool Matches(string text, string query, string mode)
        {
            if (text == null) return false;
            if (mode == "exact") return string.Equals(text, query, StringComparison.OrdinalIgnoreCase);
            if (mode != "glob") return text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

            int i = 0, j = 0, star = -1, retry = 0;
            while (i < text.Length)
            {
                if (j < query.Length && query[j] == '*') { star = j++; retry = i; }
                else if (j < query.Length && (query[j] == '?' || char.ToUpperInvariant(query[j]) == char.ToUpperInvariant(text[i]))) { i++; j++; }
                else if (star >= 0) { j = star + 1; i = ++retry; }
                else return false;
            }
            while (j < query.Length && query[j] == '*') j++;
            return j == query.Length;
        }

        private static Type[] ReadTypes(Assembly assembly, out bool partial)
        {
            partial = false;
            lock (Gate)
            {
                Type[] cached;
                if (Cache.TryGetValue(assembly, out cached)) return cached;
            }
            try
            {
                Type[] types = assembly.GetTypes();
                if (!(assembly is System.Reflection.Emit.AssemblyBuilder))
                    lock (Gate) Cache[assembly] = types;
                return types;
            }
            catch (ReflectionTypeLoadException e) { partial = true; return e.Types ?? new Type[0]; }
            catch (Exception) { partial = true; return new Type[0]; }
        }

        internal static Dictionary<string, object> Inspect(Type type, bool nonPublic, bool inherited, string kind, int offset, int limit)
        {
            int incomplete = 0;
            var interfaces = new List<string>();
            try { foreach (Type item in type.GetInterfaces()) interfaces.Add(NameOf(item)); }
            catch (Exception) { incomplete++; }
            interfaces.Sort(StringComparer.Ordinal);
            var ancestry = new List<string>();
            for (Type t = type.BaseType; t != null; t = t.BaseType) ancestry.Add(NameOf(t));
            var items = new List<Dictionary<string, object>>();
            var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            if (nonPublic) flags |= BindingFlags.NonPublic;
            for (Type current = type; current != null; current = inherited ? current.BaseType : null)
            {
                MemberInfo[] members;
                try { members = current.GetMembers(flags); }
                catch (Exception) { incomplete++; continue; }
                foreach (MemberInfo info in members)
                {
                    if (info is ConstructorInfo && current != type) continue;
                    try
                    {
                        var row = DescribeMember(info, kind, nonPublic);
                        if (row != null) items.Add(row);
                    }
                    catch (Exception) { incomplete++; }
                }
            }
            items.Sort(delegate(Dictionary<string, object> x, Dictionary<string, object> y)
            {
                int c = string.CompareOrdinal((string)x["name"], (string)y["name"]);
                if (c == 0) c = string.CompareOrdinal((string)x["declaring_type"], (string)y["declaring_type"]);
                return c != 0 ? c : string.CompareOrdinal((string)x["signature"], (string)y["signature"]);
            });
            var result = Page(items, offset, limit, x => x);
            result["type"] = Describe(type);
            result["base_types"] = ancestry;
            result["interfaces"] = interfaces;
            result["unavailable_metadata_count"] = incomplete;
            return result;
        }

        private static Dictionary<string, object> DescribeMember(MemberInfo info, string filter, bool nonPublic)
        {
            string kind;
            Type valueType = null;
            bool isStatic, isPublic;
            MethodBase method = info as MethodBase;
            ParameterInfo[] parameters = new ParameterInfo[0];
            if (method != null)
            {
                kind = method is ConstructorInfo ? "constructor" : "method";
                if (kind == "method" && method.IsSpecialName &&
                    (method.Name.StartsWith("get_", StringComparison.Ordinal) || method.Name.StartsWith("set_", StringComparison.Ordinal) ||
                     method.Name.StartsWith("add_", StringComparison.Ordinal) || method.Name.StartsWith("remove_", StringComparison.Ordinal))) return null;
                var mi = method as MethodInfo;
                if (mi != null) valueType = mi.ReturnType;
                isStatic = method.IsStatic; isPublic = method.IsPublic; parameters = method.GetParameters();
            }
            else if (info is FieldInfo)
            {
                var field = (FieldInfo)info;
                kind = "field"; valueType = field.FieldType; isStatic = field.IsStatic; isPublic = field.IsPublic;
            }
            else if (info is PropertyInfo)
            {
                var property = (PropertyInfo)info;
                MethodInfo accessor = property.GetGetMethod(false) ?? property.GetSetMethod(false) ??
                    (nonPublic ? property.GetGetMethod(true) ?? property.GetSetMethod(true) : null);
                if (accessor == null) return null;
                kind = "property"; valueType = property.PropertyType; isStatic = accessor.IsStatic; isPublic = accessor.IsPublic;
                parameters = property.GetIndexParameters();
            }
            else if (info is EventInfo)
            {
                var evt = (EventInfo)info;
                MethodInfo accessor = evt.GetAddMethod(nonPublic) ?? evt.GetRemoveMethod(nonPublic);
                if (accessor == null) return null;
                kind = "event"; valueType = evt.EventHandlerType; isStatic = accessor.IsStatic; isPublic = accessor.IsPublic;
            }
            else return null;
            if (filter != "all" && filter != kind) return null;

            var parameterRows = new List<object>();
            var parameterTypes = new List<string>();
            foreach (ParameterInfo p in parameters)
            {
                string name = NameOf(p.ParameterType);
                parameterTypes.Add(name);
                parameterRows.Add(new Dictionary<string, object>
                    { { "name", p.Name }, { "type", name }, { "is_out", p.IsOut }, { "is_optional", p.IsOptional } });
            }
            int arity = method != null && method.IsGenericMethod ? method.GetGenericArguments().Length : 0;
            string signature = (valueType == null ? string.Empty : NameOf(valueType) + " ") + info.Name;
            if (arity > 0) signature += "^" + arity;
            if (method != null || parameters.Length > 0) signature += "(" + string.Join(", ", parameterTypes.ToArray()) + ")";
            return new Dictionary<string, object>
            {
                { "name", info.Name }, { "kind", kind }, { "declaring_type", NameOf(info.DeclaringType) },
                { "value_type", NameOf(valueType) }, { "is_static", isStatic }, { "is_public", isPublic },
                { "generic_arity", arity }, { "signature", signature }, { "parameters", parameterRows }
            };
        }
    }
}
