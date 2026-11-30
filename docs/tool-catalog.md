# Tool Catalog

This file maps MCP tools to bridge methods and highlights why each tool is useful for game modding and localization analysis.

## MCP discovery metadata

Every public tool is registered with MCP-standard metadata so clients and models can distinguish inspection tools from state-changing tools:

- `title`: short human-readable name for UI/tool pickers.
- `description`: model-facing guidance that says when to use the tool.
- `inputSchema.properties.*.description`: parameter-level guidance and safe ranges.
- `annotations.readOnlyHint`: true for inspection/search/snapshot tools.
- `annotations.destructiveHint`: true for live runtime mutation tools and screenshot capture with possible file overwrite.
- `annotations.idempotentHint`: true only when repeated calls with the same arguments should have the same effect.
- `annotations.openWorldHint`: false because the server only interacts with the selected local Unity bridge, not the web or arbitrary remote services.
- `_meta.unityInfoMcp.category` and `_meta.unityInfoMcp.bridgeMethods`: implementation hints for clients that preserve MCP `_meta`.

| MCP Tool | Bridge Method | Main Purpose |
|---|---|---|
| `bridge_status` | `ping`, `get_capabilities` | Check whether game bridge is reachable and what methods are implemented. |
| `list_bridge_targets` | `ping` (multi-port scan) | Discover all running game bridges on localhost (`16001~16100`). |
| `select_bridge_target` | `ping` | Choose which discovered game target subsequent tools should use. |
| `get_runtime_summary` | `get_runtime_summary` | Quick runtime metadata (process, Unity version, active scene). |
| `list_runtime_assemblies` | `list_runtime_assemblies` | List already loaded assemblies and choose an exact assembly filter. |
| `find_types` | `find_types` | Search loaded type names with optional assembly and base type filters. |
| `inspect_type` | `inspect_type` | Read member metadata and signatures without calling methods or property getters. |
| `find_instances_of_type` | `find_instances_of_type` | Find matching Unity GameObjects and Components in loaded scenes. |
| `get_object_references` | `get_object_references` | Follow outgoing direct Unity object references stored in instance fields only. |
| `list_scenes` | `list_scenes` | Enumerate currently loaded scenes. |
| `get_scene_hierarchy` | `get_scene_hierarchy` | Inspect hierarchy tree for scene logic/UI discovery. |
| `find_gameobjects_by_name` | `find_gameobjects_by_name` | Name-based search (buttons, menus, controllers, managers). |
| `resolve_instance_id` | `resolve_instance_id` | Resolve raw IDs from logs/hooking outputs. |
| `get_gameobject` | `get_gameobject` | Object details for known instance id. |
| `get_gameobject_by_path` | `get_gameobject_by_path` | Path-based access to known hierarchy targets. |
| `get_gameobject_children` | `get_gameobject_children` | Traverse child tree from a parent object. |
| `get_components` | `get_components` | Component inventory per object. |
| `get_component` | `get_component` | Deep inspection for one component instance. |
| `get_component_fields` | `get_component_fields` | Field/property readout for reverse engineering. |
| `search_component_fields` | `search_component_fields` | String and value hunting in component state. |
| `list_text_elements` | `list_text_elements` | Enumerate candidate translatable text nodes. |
| `search_text` | `search_text` | Locate specific on-screen/internal text content, including persistent `DontDestroyOnLoad` UI. |
| `get_text_context` | `get_text_context` | Gather parent/sibling context around a text node. |
| `snapshot_gameobject` | `snapshot_gameobject` | Export subtree snapshot for offline AI analysis. |
| `snapshot_scene` | `snapshot_scene` | Export scene snapshot for broad structure analysis and diffing. |
| `set_gameobject_active` | `set_gameobject_active` | Toggle objects on and off to test state-dependent UI and flows. |
| `set_component_member` | `set_component_member` | Rewrite fields and properties, including common Unity structs such as positions and colors. |
| `invoke_component_method` | `invoke_component_method` | Invoke one public instance no-argument void method on an exact component and expected process, once on the selected bridge. |
| `set_text` | `set_text` | Temporarily patch live UI text without rebuilding the game. |
| `capture_screenshot` | `capture_screenshot` | Send the current game frame back to the MCP client as a PNG plus metadata. Provide `output_path` if you also want the file to remain on disk. |

## Runtime type discovery

1. Check `bridge_status` with capabilities enabled. Older UnityInfoBridge binaries return `method_not_found` for these five tools; install a bridge that advertises them.
2. Use `list_runtime_assemblies` and `find_types` to identify an exact full type name and its assembly.
3. Use `inspect_type` to read definitions and signatures, then `find_instances_of_type` to find matching GameObjects or Components in loaded scenes.
4. Use `get_object_references` on a known instance ID to inspect its direct outgoing Unity object fields. It does not evaluate getters, enumerate collections, or crawl the managed heap.

Paginated tools use `offset=0` and `limit=50` by default. Offsets are nonnegative and limits are 1–200.

## Typical localization workflow with these tools

1. `bridge_status`
2. `list_scenes`
3. `search_text` with known Korean/English fragments
4. `get_text_context` on matching component id
5. `get_components` and `get_component_fields` on owner object
6. `search_component_fields` for the same key/token across scene
7. `snapshot_gameobject` for persistent investigation

## Typical live-edit workflow with these tools

1. `bridge_status`
2. `search_text` or `find_gameobjects_by_name`
3. `get_components`
4. `set_component_member` for layout values such as `anchoredPosition`
5. `set_text` for quick translation or wording experiments
6. `capture_screenshot` to verify the result from the MCP client side
