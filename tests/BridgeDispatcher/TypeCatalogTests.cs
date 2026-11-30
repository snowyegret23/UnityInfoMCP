using System;
using System.Collections.Generic;
using System.Linq;
using UnityInfoBridge;

internal static class TypeCatalogTests
{
    internal static void Run()
    {
        var type = typeof(ProbeSystem);
        var assembly = type.Assembly;
        var filter = assembly.GetName().Name;
        int partial;
        var hits = ManagedTypeCatalog.QueryTypes("Probe?ystem", filter, typeof(IProbeSystem).FullName, "glob", out partial);
        Check(hits.Count == 1 && hits[0] == type && partial == 0, "glob, assembly and interface");
        Check(ManagedTypeCatalog.QueryTypes("Probe", "not-that-assembly", null, "contains", out partial).Count == 0, "assembly exclusion");
        Check(ManagedTypeCatalog.QueryTypes(type.FullName, assembly.FullName, null, "exact-full", out partial).Single() == type,
            "exact type and assembly identity");
        Check(ManagedTypeCatalog.Matches("Namespace.ProbeSystem", "namespace.*system", "glob"), "case-insensitive glob");
        Check(!ManagedTypeCatalog.Matches("ProbeSystem", "*Probe?System", "glob"), "glob length");
        var types = ManagedTypeCatalog.Page(new[] { "a", "b", "c" }, 1, 1, x => x);
        Check((int)types["next_offset"] == 2 && (int)types["total"] == 3, "paging");
        Check((int)ManagedTypeCatalog.Page(new[] { "a" }, int.MaxValue, 200, x => x)["count"] == 0, "past end");

        var methods = Items(ManagedTypeCatalog.Inspect(type, false, false, "method", 0, 200));
        Check(methods.Count(x => (string)x["name"] == "Overload") == 2, "overloads");
        Check(methods.Where(x => (string)x["name"] == "Overload").Select(x => x["signature"]).Distinct().Count() == 2, "overload signatures");
        Check(methods.All(x => (string)x["name"] != "get_Danger"), "accessors not duplicated");

        var publicMembers = Items(ManagedTypeCatalog.Inspect(type, false, false, "all", 0, 200));
        Check(publicMembers.Any(x => (string)x["name"] == "Danger" && (string)x["kind"] == "property"), "property metadata");
        Check(publicMembers.All(x => (string)x["name"] != "Secret"), "nonpublic fields hidden");
        var deepFields = Items(ManagedTypeCatalog.Inspect(type, true, true, "field", 0, 200));
        Check(deepFields.Any(x => (string)x["name"] == "Secret"), "nonpublic field");
        Check(deepFields.Any(x => (string)x["declaring_type"] == typeof(BaseProbeSystem).FullName), "inheritance");
        Check(ProbeCounter.Value == 0, "metadata must not initialize the type or run its getters");
        Console.WriteLine("Managed type catalog tests passed.");
    }

    private static List<Dictionary<string, object>> Items(Dictionary<string, object> result) =>
        ((List<object>)result["items"]).Cast<Dictionary<string, object>>().ToList();

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("Failed metadata check: " + name);
    }

    private interface IProbeSystem { }
    private abstract class BaseProbeSystem { protected int Inherited = 1; }
    private static class ProbeCounter { public static int Value; }

    private sealed class ProbeSystem : BaseProbeSystem, IProbeSystem
    {
        static ProbeSystem() { ProbeCounter.Value++; }
        private int Secret = 2;
        public int Danger => throw new InvalidOperationException("Getter must not run.");
        public int Overload() => Secret;
        public int Overload(int value) => value;
    }
}
