"""Exercise read-only bridge RPC against an owned Unity fixture player."""
import argparse
import json
import socket
import subprocess
import tempfile
import time
from pathlib import Path

SCENE = "UnityInfoRuntimeFixture"
ASSEMBLY = "UnityInfo.RuntimeFixture"
METHODS = {
    "list_runtime_assemblies", "find_types", "inspect_type",
    "find_instances_of_type", "get_object_references",
}


def check(condition, message):
    if not condition:
        raise AssertionError(message)


def rpc(port, method, params=None, timeout=10):
    request = {"jsonrpc": "2.0", "id": method, "method": method, "params": params or {}}
    with socket.create_connection(("127.0.0.1", port), timeout=timeout) as sock:
        sock.sendall(json.dumps(request).encode() + b"\n")
        with sock.makefile("rb") as response:
            line = response.readline(2_000_001)
    check(0 < len(line) <= 2_000_000, f"{method}: missing or oversized response")
    value = json.loads(line)
    check(value.get("id") == method and value.get("jsonrpc") == "2.0", value)
    return value


def call(port, method, **params):
    reply = rpc(port, method, params)
    check("result" in reply and "error" not in reply, reply)
    return reply["result"]


def verify(port, backend):
    methods = call(port, "get_capabilities")["methods"]
    check(METHODS <= set(methods), methods)
    assemblies = call(port, "list_runtime_assemblies", query=ASSEMBLY)
    scope = ("loaded_managed_assemblies" if backend == "mono"
             else "loaded_managed_assemblies_and_il2cpp_wrappers")
    check(assemblies["metadata_scope"] == scope, assemblies)
    check(any(row["name"] == ASSEMBLY for row in assemblies["items"]), assemblies)

    found = call(port, "find_types", query="*RuntimeProbe", match_mode="glob",
                 assembly=ASSEMBLY, limit=1)
    check(found["total"] == 3 and len(found["items"]) == 1 and found["next_offset"] == 1, found)
    rows = found["items"] + call(port, "find_types", query="*RuntimeProbe", match_mode="glob",
                                 assembly=ASSEMBLY, offset=1)["items"]
    types = {row["name"]: row["full_name"] for row in rows}
    check(set(types) == {"RuntimeProbe", "DerivedRuntimeProbe", "IRuntimeProbe"}, rows)
    base = types["RuntimeProbe"]
    derived = types["DerivedRuntimeProbe"]
    matching = call(port, "find_types", query=derived, match_mode="exact",
                    base_type=types["IRuntimeProbe"], assembly=ASSEMBLY)
    check([row["full_name"] for row in matching["items"]] == [derived], matching)
    missing = rpc(port, "inspect_type", {"type_name": "UnityInfo.MissingFixtureType"})
    check(missing.get("error", {}).get("message") == "type_not_found", missing)

    prop = call(port, "inspect_type", type_name=derived, assembly=ASSEMBLY,
                include_inherited=True, member_kind="property", limit=200)
    check(types["IRuntimeProbe"] in prop["interfaces"], prop)
    check(any(row["name"] == "Trap" and row["declaring_type"] == base for row in prop["items"]), prop)

    def instances(type_name, **kwargs):
        return call(port, "find_instances_of_type", type_name=type_name,
                    scene_name=SCENE, **kwargs)

    results = instances(base, assembly=ASSEMBLY, limit=1)
    check(results["total"] == 2 and results["next_offset"] == 1, results)
    items = results["items"] + instances(base, assembly=ASSEMBLY, offset=1)["items"]
    check(len(items) == 2 and len({row["instance_id"] for row in items}) == 2, items)
    by_name = {row["name"]: row for row in items}
    active, inactive = by_name["UIRuntime-Active"], by_name["UIRuntime-Inactive"]
    check(active["active_in_hierarchy"] and not inactive["active_in_hierarchy"], items)
    check(active["type"]["full_name"] == base and inactive["type"]["full_name"] == derived, items)
    check(all(row["kind"] == "component" and row["instance_id"] != row["gameobject_instance_id"]
              for row in items), items)
    for options in ({"include_inactive": False}, {"include_derived": False}):
        filtered = instances(base, assembly=ASSEMBLY, **options)
        check([row["instance_id"] for row in filtered["items"]] == [active["instance_id"]], filtered)
    objects = instances("UnityEngine.GameObject")
    targets = [row for row in objects["items"] if row["name"] == "UIRuntime-Target"]
    check(len(targets) == 1 and targets[0]["kind"] == "gameobject", objects)
    target = targets[0]["instance_id"]

    for non_public in (False, True):
        references = call(port, "get_object_references", instance_id=active["instance_id"],
                          include_non_public=non_public)
        check(references["reference_scope"] == "direct_unity_object_instance_fields_only", references)
        fields = {row["field"]: row["instance_id"] for row in references["items"]
                  if row["declaring_type"] == base}
        expected = {"PublicTarget": target} if backend == "mono" else {}
        if backend == "mono" and non_public:
            expected["privateTarget"] = target
        # IL2CPP generates properties for these native fields. This API deliberately avoids getters.
        check(fields == expected, (fields, expected))
    if backend == "mono":
        limited = call(port, "get_object_references", instance_id=active["instance_id"],
                       include_non_public=True, limit=1)
        check(limited["count"] == 1 and limited["total"] >= 2 and limited["truncated"], limited)
    objects = instances("UnityEngine.GameObject")
    check({row["name"] for row in objects["items"]} ==
          {"UIRuntime-Active", "UIRuntime-Inactive", "UIRuntime-Target"}, objects)


def fixture_ports(pid):
    output = subprocess.check_output(
        ["netstat.exe", "-ano", "-p", "tcp"], text=True, errors="replace", timeout=5,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    for line in output.splitlines():
        tokens = line.split()
        if len(tokens) != 5 or tokens[0] != "TCP" or tokens[-1] != str(pid):
            continue
        local, remote = tokens[1:3]
        if not local.startswith("127.0.0.1:") or remote != "0.0.0.0:0":
            continue
        port = int(local.rsplit(":", 1)[1])
        if 16001 <= port <= 16100:
            yield port


def run(executable, backend, startup_timeout):
    executable = executable.resolve(strict=True)
    check(executable.suffix.lower() == ".exe" and
          executable.with_name(executable.stem + "_Data").is_dir(), "Expected a Unity fixture player.")
    with tempfile.TemporaryDirectory(prefix="unityinfo-runtime-fixture-") as tmp:
        log = Path(tmp) / "Player.log"
        process = subprocess.Popen([str(executable), "-batchmode", "-nographics", "-logFile", str(log)],
                                   cwd=executable.parent)
        try:
            deadline = time.monotonic() + startup_timeout
            while time.monotonic() < deadline and process.poll() is None:
                for port in fixture_ports(process.pid):
                    if time.monotonic() >= deadline:
                        break
                    try:
                        runtime = rpc(port, "get_runtime_summary", timeout=0.2).get("result", {})
                    except (OSError, ValueError, AssertionError):
                        continue
                    if runtime.get("process_id") != process.pid:
                        continue
                    check(runtime.get("product_name") == SCENE, runtime)
                    if any(scene["name"] == SCENE for scene in call(port, "list_scenes")["items"]):
                        verify(port, backend)
                        print(f"PASS: {backend} {runtime['unity_version']} on port {port}")
                        return
                time.sleep(0.5)
            raise RuntimeError(f"{backend} fixture bridge did not become ready (exit={process.poll()})")
        except Exception:
            if log.is_file():
                print(log.read_text(encoding="utf-8", errors="replace")[-6000:])
            raise
        finally:
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=10)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mono", type=Path, required=True, help="Fixture Mono player EXE")
    parser.add_argument("--il2cpp", type=Path, required=True, help="Fixture IL2CPP player EXE")
    parser.add_argument("--startup-timeout", type=int, default=300)
    args = parser.parse_args()
    if args.startup_timeout <= 0:
        parser.error("--startup-timeout must be positive")
    if not hasattr(subprocess, "CREATE_NO_WINDOW"):
        parser.error("requires Windows fixture players")
    run(args.mono, "mono", args.startup_timeout)
    run(args.il2cpp, "il2cpp", args.startup_timeout)


if __name__ == "__main__":
    main()
