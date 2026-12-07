using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if IL2CPP
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
#endif

namespace UnityInfoBridge
{
    internal static partial class UnityInspectionService
    {
        private static int MetadataOffset(JObject args) { return Math.Max(0, ArgInt(args, "offset", 0)); }
        private static int MetadataLimit(JObject args) { return Clamp(ArgInt(args, "limit", 50), 1, 200); }
        private static string MetadataScope
        {
            get
            {
#if IL2CPP
                return "loaded_managed_assemblies_and_il2cpp_wrappers";
#else
                return "loaded_managed_assemblies";
#endif
            }
        }

        private static string MetadataString(JObject args, string name, bool required)
        {
            string value = required ? ArgRequiredString(args, name) : ArgString(args, name, null);
            if (value != null && (value.Length > 1024 || (required && value.Trim().Length == 0)))
                throw new BridgeRpcException(-32602, "invalid_params", "Invalid length for " + name);
            return value;
        }

        private static Dictionary<string, object> WithMetadataScope(Dictionary<string, object> data)
        {
            data["metadata_scope"] = MetadataScope;
            return data;
        }

        private static object ListRuntimeAssemblies(JObject args)
        {
            return WithMetadataScope(ManagedTypeCatalog.ListAssemblies(
                MetadataString(args, "query", false), MetadataOffset(args), MetadataLimit(args)));
        }

        private static object FindTypes(JObject args)
        {
            string query = MetadataString(args, "query", true);
            string mode = ArgString(args, "match_mode", "contains");
            if (mode != "contains" && mode != "exact" && mode != "glob")
                throw new BridgeRpcException(-32602, "invalid_params", "Invalid type match mode.");
            int incomplete;
            Func<Type, string, bool> additionalInheritance = null;
#if IL2CPP
            additionalInheritance = (type, name) => NativeInterfaceNames(type).Contains(name);
#endif
            var types = ManagedTypeCatalog.QueryTypes(query, MetadataString(args, "assembly", false),
                MetadataString(args, "base_type", false), mode, out incomplete, additionalInheritance);
            var page = ManagedTypeCatalog.Page(types, MetadataOffset(args), MetadataLimit(args), t => ManagedTypeCatalog.Describe(t));
            page["partially_read_or_unreadable_assembly_count"] = incomplete;
            return WithMetadataScope(page);
        }

        private static Type RequireRuntimeType(JObject args)
        {
            string name = MetadataString(args, "type_name", true);
            if (name.IndexOf('[') >= 0)
                throw new BridgeRpcException(-32602, "invalid_params", "Use a full type definition name from find_types.");
            int incomplete;
            var candidates = ManagedTypeCatalog.QueryTypes(name, MetadataString(args, "assembly", false), null, "exact-full", out incomplete);
            if (candidates.Count == 1) return candidates[0];
            var notes = new Dictionary<string, object>
            {
                { "type_name", name }, { "metadata_scope", MetadataScope },
                { "partially_read_or_unreadable_assembly_count", incomplete }
            };
            if (candidates.Count == 0) throw new BridgeRpcException(-32014, "type_not_found", notes);
            notes["candidates"] = ManagedTypeCatalog.Page(candidates, 0, 20, t => ManagedTypeCatalog.Describe(t));
            throw new BridgeRpcException(-32015, "type_ambiguous", notes);
        }

        private static object InspectType(JObject args)
        {
            Type type = RequireRuntimeType(args);
            string kind = ArgString(args, "member_kind", "all");
            if (kind != "all" && kind != "field" && kind != "property" && kind != "method" &&
                kind != "event" && kind != "constructor")
                throw new BridgeRpcException(-32602, "invalid_params", "Invalid member kind.");
            var metadata = ManagedTypeCatalog.Inspect(type, ArgBool(args, "include_non_public", false),
                ArgBool(args, "include_inherited", false), kind, MetadataOffset(args), MetadataLimit(args));
#if IL2CPP
            var interfaces = (List<string>)metadata["interfaces"];
            foreach (string native in NativeInterfaceNames(type))
                if (!interfaces.Contains(native)) interfaces.Add(native);
            interfaces.Sort(StringComparer.Ordinal);
#endif
            return WithMetadataScope(metadata);
        }

#if IL2CPP
        private static HashSet<string> NativeInterfaceNames(Type type)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!typeof(Il2CppObjectBase).IsAssignableFrom(type) || type.IsNested || type.IsGenericType) return names;

            // Resolve only the generated wrapper's native class; do not access wrapper static fields or instantiate it.
            IntPtr klass = IL2CPP.GetIl2CppClass(type.Assembly.GetName().Name + ".dll", type.Namespace ?? "", type.Name);
            var visited = new HashSet<IntPtr>();
            for (IntPtr ancestor = klass; ancestor != IntPtr.Zero; ancestor = IL2CPP.il2cpp_class_get_parent(ancestor))
                AddNativeInterfaces(ancestor, visited, names);
            return names;
        }

        private static void AddNativeInterfaces(IntPtr klass, HashSet<IntPtr> visited, HashSet<string> names)
        {
            if (!visited.Add(klass)) return;
            IntPtr iterator = IntPtr.Zero;
            IntPtr iface;
            while ((iface = IL2CPP.il2cpp_class_get_interfaces(klass, ref iterator)) != IntPtr.Zero)
            {
                string name = PtrToAnsi(IL2CPP.il2cpp_class_get_name(iface));
                string ns = PtrToAnsi(IL2CPP.il2cpp_class_get_namespace(iface));
                if (name.Length != 0) names.Add(ns.Length == 0 ? name : ns + "." + name);
                AddNativeInterfaces(iface, visited, names);
            }
        }
#endif

        private sealed class SceneInstance
        {
            public int Id;
            public Type Type;
            public GameObject Owner;
            public bool IsComponent;
        }

        private static object FindInstancesOfType(JObject args)
        {
            Type requested = RequireRuntimeType(args);
            bool includeDerived = ArgBool(args, "include_derived", true);
            string scene = MetadataString(args, "scene_name", false);
            var hits = new List<SceneInstance>();
            int unresolved = 0;
#if IL2CPP
            var wrappers = new Dictionary<IntPtr, Type>();
#endif
            // Some IL2CPP interfaces can't be related to Component using managed metadata alone.
            bool canBeComponent = requested.IsInterface || typeof(Component).IsAssignableFrom(requested) ||
                requested.IsAssignableFrom(typeof(Component));
            bool canBeGameObject = requested.IsAssignableFrom(typeof(GameObject));

            if (canBeComponent || canBeGameObject)
            foreach (GameObject go in CollectGameObjects(scene, ArgBool(args, "include_inactive", true)))
            {
                if (go == null) continue;
                Type actual = go.GetType();
                if (canBeGameObject && (includeDerived ? requested.IsAssignableFrom(actual) : requested == actual))
                    hits.Add(new SceneInstance { Id = go.GetInstanceID(), Type = actual, Owner = go });
                if (!canBeComponent) continue;
                foreach (Component c in GetSceneComponents(go))
                {
                    if (c == null) continue;
                    actual = c.GetType();
#if IL2CPP
                    // A generic proxy may represent a more specific native type. Never invoke its constructor.
                    IntPtr pointer;
                    if (TryGetIl2CppPointer(c, out pointer))
                    {
                        IntPtr nativeClass = IL2CPP.il2cpp_object_get_class(pointer);
                        if (nativeClass != IntPtr.Zero)
                        {
                            Type wrapper;
                            if (!wrappers.TryGetValue(nativeClass, out wrapper))
                            {
                                var meta = GetIl2CppTypeMetadata(c);
                                string native = DictString(meta, "full_name");
                                if (native == NormalizeTypeName(ManagedTypeCatalog.NameOf(actual))) wrapper = actual;
                                else
                                {
                                    string assembly = DictString(meta, "assembly_name");
                                    if (assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                        assembly = assembly.Substring(0, assembly.Length - 4);
                                    wrapper = string.IsNullOrEmpty(native) ? null : FindNativeWrapper(native, assembly);
                                }
                                wrappers[nativeClass] = wrapper;
                            }
                            if (wrapper != null) actual = wrapper;
                            else
                            {
                                unresolved++;
                                // A proxy alone cannot prove an exact native type match.
                                if (!includeDerived) continue;
                            }
                        }
                    }
#endif
                    if (includeDerived ? requested.IsAssignableFrom(actual) : requested == actual)
                        hits.Add(new SceneInstance { Id = c.GetInstanceID(), Type = actual, Owner = go, IsComponent = true });
                }
            }

            hits.Sort(delegate(SceneInstance a, SceneInstance b) { return a.Id.CompareTo(b.Id); });
            var page = ManagedTypeCatalog.Page(hits, MetadataOffset(args), MetadataLimit(args), hit =>
            {
                var row = GameObjectInfo(hit.Owner);
                row["gameobject_instance_id"] = row["instance_id"];
                row["instance_id"] = hit.Id;
                row["kind"] = hit.IsComponent ? "component" : "gameobject";
                row["type"] = ManagedTypeCatalog.Describe(hit.Type);
                return row;
            });
            page["type"] = ManagedTypeCatalog.Describe(requested);
            page["instance_scope"] = "loaded_scene_gameobjects_and_components";
            page["unresolved_native_component_count"] = unresolved;
            return WithMetadataScope(page);
        }

#if IL2CPP
        private static Type FindNativeWrapper(string name, string assembly)
        {
            foreach (string candidate in new[] { name, "Il2Cpp." + name, "Il2Cpp" + name })
            {
                int ignored;
                var matches = ManagedTypeCatalog.QueryTypes(candidate, assembly, null, "exact-full", out ignored);
                if (matches.Count == 1 && typeof(Component).IsAssignableFrom(matches[0])) return matches[0];
            }
            return null;
        }
#endif

        private static object GetObjectReferences(JObject args)
        {
            int id = ArgRequiredInt(args, "instance_id");
            UnityEngine.Object source = FindSceneObjectById(id) ?? (UnityEngine.Object)FindComponentById(id) ?? FindGameObjectById(id);
            if (source == null)
                throw new BridgeRpcException(-32011, "object_not_found", new Dictionary<string, object> { { "instance_id", id } });

            Type sourceType = source.GetType();
            int unavailable = 0;
            var items = new List<object>();
            var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            if (ArgBool(args, "include_non_public", false)) flags |= BindingFlags.NonPublic;
            int limit = MetadataLimit(args);
            for (Type t = sourceType; t != null; t = t.BaseType)
            {
                FieldInfo[] fields;
                try { fields = t.GetFields(flags); }
                catch (Exception) { unavailable++; continue; }
                Array.Sort(fields, delegate(FieldInfo a, FieldInfo b) { return string.CompareOrdinal(a.Name, b.Name); });
                foreach (FieldInfo field in fields)
                {
                    try
                    {
                        if (!typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) continue;
                        var value = field.GetValue(source) as UnityEngine.Object;
                        if (value == null) continue;
                        var row = new Dictionary<string, object>
                        {
                            { "field", field.Name }, { "declaring_type", ManagedTypeCatalog.NameOf(field.DeclaringType) },
                            { "instance_id", value.GetInstanceID() }, { "name", value.name },
                            { "type", ManagedTypeCatalog.Describe(value.GetType()) }
                        };
                        GameObject go = value as GameObject;
                        Component component = value as Component;
                        if (go == null && component != null) go = component.gameObject;
                        if (go != null && go.scene.IsValid()) row["owner"] = GameObjectInfo(go);
                        items.Add(row);
                    }
                    catch (Exception) { unavailable++; }
                }
            }

            var result = ManagedTypeCatalog.Page(items, 0, limit, x => x);
            result.Remove("next_offset");
            result.Remove("offset");
            result["truncated"] = items.Count > limit;
            result["source_instance_id"] = id;
            result["source_type"] = ManagedTypeCatalog.Describe(sourceType);
            result["reference_scope"] = "direct_unity_object_instance_fields_only";
            result["unreadable_field_count"] = unavailable;
            return WithMetadataScope(result);
        }
    }
}
