[English](README.md) | **한국어**

# UnityInfoMCP

UnityInfoMCP는 실행 중인 Unity 게임을 AI 클라이언트에서 조사하고 가볍게 수정하기 위한 로컬 MCP 툴킷입니다.

스크린샷이나 로그 조각만으로는 부족한 모딩, 현지화, UI 조사, 런타임 리버스 엔지니어링 작업에서 구조화된 Unity 씬 데이터를 AI가 직접 사용할 수 있게 만드는 것이 목적입니다.

## 구조

프로젝트는 두 부분으로 나뉩니다.

- `UnityInfoMCP`: AI 클라이언트가 연결하는 Python MCP 서버
- `UnityInfoBridge`: 게임 내부에서 동작하며 로컬 line-delimited JSON-RPC로 런타임 데이터를 노출하는 Unity 플러그인

이 분리 구조 덕분에 게임이 재시작되어도 MCP 엔드포인트는 안정적으로 유지됩니다. MCP 서버는 계속 실행해 두고, Unity 프로세스가 다시 켜지면 게임 내부 브리지만 다시 연결하면 됩니다.

## 포트와 전송 방식

연결은 두 종류입니다.

| 연결 | 기본값 | 설명 |
|---|---:|---|
| AI 클라이언트 -> `UnityInfoMCP` | `http://127.0.0.1:16000/mcp` | 기본값은 Streamable HTTP입니다. 프로세스 실행형 클라이언트는 `--transport stdio`를 사용합니다. |
| `UnityInfoMCP` -> `UnityInfoBridge` | `127.0.0.1:16001~16100` | 브리지 플러그인은 이 범위에서 첫 번째 사용 가능한 포트에 바인드됩니다. |

중요한 점:

- `--port`는 Streamable HTTP MCP 서버 포트만 바꿉니다.
- `--transport stdio`는 `/mcp`를 열지 않습니다. 클라이언트가 프로세스 stdio로 MCP를 사용합니다.
- `UNITY_INFO_BRIDGE_PORT`는 예전 고정 포트 브리지 구성을 위한 fallback 값입니다.
- 브리지 탐색은 설정된 fallback 포트가 자동 범위 밖에 있으면 그 포트도 시도한 뒤 `16001~16100`을 스캔합니다.
- 기본 구성에서 `16000`은 MCP HTTP 서버 포트이며, 일반적인 게임 브리지 포트가 아닙니다.

## 요구 사항

- Python 3.10+
- `mcp>=2.0.0,<3`
- `pydantic>=2.0`
- `UnityInfoBridge` 빌드 시 .NET SDK 8.0+
- 지원되는 Unity 모드 로더:
  - [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Mono)
  - [BepInEx 6 BE #793](https://builds.bepinex.dev/projects/bepinex_be) (Mono 및 IL2CPP)
  - [MelonLoader 0.7.3](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3) (Mono 및 IL2CPP)

## 버전 관리

릴리즈와 로컬 빌드 버전의 단일 기준은 저장소 루트의 `version.txt`입니다.

- Python 패키징은 `pyproject.toml`의 dynamic version metadata로 이 파일을 읽습니다.
- `UnityInfoBridge`는 MSBuild 컴파일 중 이 파일에서 `PluginMetadata.Version`을 생성합니다.
- GitHub 릴리즈 워크플로우도 같은 값을 읽어 산출물 이름, 태그, 릴리즈 이름, PyPI 배포에 사용합니다.

## 설치와 실행

PyPI에서 MCP 서버를 설치합니다.

```powershell
pip install unity-info-mcp
```

로컬 개발용으로는 가상환경을 만들고 editable mode로 설치합니다.

```powershell
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -e .
```

릴리즈 패키징이나 PyInstaller 빌드가 필요하면 build extra로 설치합니다.

```powershell
pip install -e ".[build]"
```

기본 Streamable HTTP transport로 MCP 서버 실행:

```powershell
unity-info-mcp
```

동일한 모듈 직접 실행:

```powershell
python -m UnityInfoMCP
```

다른 HTTP 포트로 실행:

```powershell
unity-info-mcp --port 8080
```

프로세스를 직접 실행하는 클라이언트용 stdio 모드:

```powershell
unity-info-mcp --transport stdio
```

## MCP 클라이언트 설정

URL 기반 MCP 클라이언트는 다음 주소에 연결하면 됩니다.

```text
http://127.0.0.1:16000/mcp
```

프로세스를 직접 실행하는 클라이언트는 stdio 모드를 사용합니다.

PyPI/로컬 Python 설치용 Codex `config.toml` 예시:

```toml
[mcp_servers.UnityInfoMCP]
command = "python"
args = ["-m", "UnityInfoMCP", "--transport", "stdio"]
startup_timeout_sec = 45

[mcp_servers.UnityInfoMCP.env]
UNITY_INFO_BRIDGE_HOST = "127.0.0.1"
UNITY_INFO_BRIDGE_PORT = "16000"
```

`python`이 `unity-info-mcp`를 설치한 환경을 가리키지 않는다면 해당 환경의 `python.exe` 전체 경로를 사용하세요.

독립 실행 파일용 Codex `config.toml` 예시:

```toml
[mcp_servers.UnityInfoMCP]
command = "C:\\MCP\\UnityInfoMCP_vx.x.x.exe"
args = ["--transport", "stdio"]
startup_timeout_sec = 45

[mcp_servers.UnityInfoMCP.env]
UNITY_INFO_BRIDGE_HOST = "127.0.0.1"
UNITY_INFO_BRIDGE_PORT = "16000"
```

PyPI/로컬 Python 설치용 Claude Desktop `claude_desktop_config.json` 예시:

```json
{
  "mcpServers": {
    "UnityInfoMCP": {
      "command": "python",
      "args": ["-m", "UnityInfoMCP", "--transport", "stdio"],
      "env": {
        "UNITY_INFO_BRIDGE_HOST": "127.0.0.1",
        "UNITY_INFO_BRIDGE_PORT": "16000"
      }
    }
  }
}
```

독립 실행 파일용 Claude Desktop `claude_desktop_config.json` 예시:

```json
{
  "mcpServers": {
    "UnityInfoMCP": {
      "command": "C:\\MCP\\UnityInfoMCP_vx.x.x.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "UNITY_INFO_BRIDGE_HOST": "127.0.0.1",
        "UNITY_INFO_BRIDGE_PORT": "16000"
      }
    }
  }
}
```

## 환경 변수

| 변수 | 기본값 | 용도 |
|---|---|---|
| `UNITY_INFO_BRIDGE_TRANSPORT` | `tcp` | MCP 서버와 게임 브리지 사이의 전송 방식입니다. 현재 TCP만 구현되어 있습니다. |
| `UNITY_INFO_BRIDGE_HOST` | `127.0.0.1` | 브리지 호스트입니다. |
| `UNITY_INFO_BRIDGE_PORT` | `16000` | 레거시 fallback 브리지 포트입니다. 자동 탐색은 여전히 `16001~16100`을 스캔합니다. |
| `UNITY_INFO_BRIDGE_TIMEOUT_SEC` | `8.0` | 브리지 요청 제한 시간입니다. |
| `UNITY_INFO_MCP_NAME` | `UnityInfoMCP` | MCP 서버 이름입니다. |
| `UNITY_INFO_MCP_LOG_LEVEL` | `INFO` | Python 로그 레벨입니다. |

복사해서 쓸 템플릿은 `.env.example`에 있습니다.

## UnityInfoBridge 빌드

저장소 루트에서 아래 명령을 실행하세요. 첫 명령은 공식 로더 참조 파일을 내려받고 체크섬을 확인합니다. Unity 어셈블리는 본인의 게임 설치 폴더에서 가져와 컴파일에만 사용합니다.

```powershell
.\UnityInfoBridge\Get-LoaderReferences.ps1
.\UnityInfoBridge\build.ps1 -Configurations Release_BepInEx5_Mono -MonoAssemblies "C:\Games\Example\Example_Data\Managed" -Package
.\UnityInfoBridge\build.ps1 -Configurations Release_BepInEx_IL2CPP -BepInExInteropAssemblies "C:\Games\Example\BepInEx\interop" -Package
```

| 로더 / 게임 런타임 | 빌드 구성 | 어셈블리 경로 옵션 |
|---|---|---|
| BepInEx 5.4.23.6 / Mono | `Release_BepInEx5_Mono` | `-MonoAssemblies` |
| BepInEx 6 BE #793 / Mono (net472) | `Release_BepInEx_Mono` | `-MonoAssemblies` |
| BepInEx 6 BE #793 / IL2CPP | `Release_BepInEx_IL2CPP` | `-BepInExInteropAssemblies` |
| MelonLoader 0.7.3 / 레거시 Mono | `Release_MelonLoader_Mono` | `-MonoAssemblies` |
| MelonLoader 0.7.3 / 최신 Mono (net472) | `Release_MelonLoader_MonoModern` | `-MonoAssemblies` |
| MelonLoader 0.7.3 / IL2CPP | `Release_MelonLoader_IL2CPP` | `-MelonLoaderInteropAssemblies` |

Mono 게임은 `<게임명>_Data/Managed` 폴더를 지정하세요. IL2CPP 게임은 먼저 로더와 함께 실행해 어셈블리를 생성한 뒤, 해당 설치의 `BepInEx/interop` 또는 `MelonLoader/Il2CppAssemblies` 폴더를 지정하세요.

## 릴리즈 패키지

MCP 서버는 [릴리즈](https://github.com/snowyegret23/UnityInfoMCP/releases) 또는 PyPI에서 받을 수 있습니다. 브리지 ZIP은 위 예시처럼 `-Package`를 붙이면 `UnityInfoBridge/Release/`에 생성됩니다. ZIP에는 브리지, Newtonsoft.Json, 라이선스 고지가 들어가며 Unity와 로더 DLL은 포함하지 않습니다.

게임의 로더와 런타임에 맞는 ZIP **하나만** 게임 루트에 압축 해제하세요. BepInEx는 `BepInEx/plugins/UnityInfoBridge/`, MelonLoader는 `Mods/`에 설치됩니다. 다른 빌드로 전환하기 전에 이전 브리지 파일을 제거하세요.

## MCP 도구 구성

공개 도구들은 MCP 표준 discovery metadata를 포함합니다.

- `title`: 클라이언트와 도구 선택 UI에 쓰는 짧은 이름
- `description`: 모델이 도구 용도를 판단하기 위한 설명
- `inputSchema` 속성별 설명과 주요 범위
- `annotations.readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`
- `_meta.unityInfoMcp.category`, `_meta.unityInfoMcp.bridgeMethods`

도구 그룹:

| 그룹 | 도구 |
|---|---|
| 브리지/런타임 | `bridge_status`, `list_bridge_targets`, `select_bridge_target`, `get_runtime_summary` |
| 씬과 계층 | `list_scenes`, `get_scene_hierarchy`, `find_gameobjects_by_name`, `resolve_instance_id`, `get_gameobject`, `get_gameobject_by_path`, `get_gameobject_children` |
| 컴포넌트와 필드 | `get_components`, `get_component`, `get_component_fields`, `search_component_fields` |
| 런타임 타입 | `list_runtime_assemblies`, `find_types`, `inspect_type`, `find_instances_of_type`, `get_object_references` |
| 텍스트와 현지화 | `list_text_elements`, `search_text`, `get_text_context` |
| 스냅샷 | `snapshot_gameobject`, `snapshot_scene` |
| 라이브 수정 | `set_gameobject_active`, `set_component_member`, `set_text` |
| 캡처 | `capture_screenshot` |

참고:

- 텍스트와 계층 도구는 Unity가 유효한 런타임 씬 오브젝트로 노출하는 `DontDestroyOnLoad` UI도 포함합니다.
- 라이브 수정 도구는 실행 중인 게임 상태만 바꾸며, 게임 자산을 패치하지 않습니다.
- `capture_screenshot`는 PNG 이미지 내용을 MCP 클라이언트로 반환합니다.
- `output_path`를 생략하면 브리지는 `GameRoot\UnityInfoBridge\captures\` 아래에 임시 캡처를 쓰고, MCP 서버가 이미지를 포함한 뒤 삭제합니다.
- PNG를 디스크에 남기려면 `output_path`를 명시하세요.

## 사용 예시

실행 중인 대사 텍스트가 어떤 폰트를 쓰는지 찾기:

```json
UnityInfoMCP.search_text({
  "query": "어디까지나 이리스의 의견이니까",
  "include_inactive": true,
  "limit": 10
})
```

일반적인 후속 호출:

```json
UnityInfoMCP.get_text_context({
  "component_instance_id": 485632
})
```

대상 UI 오브젝트를 위로 옮기기 위해 `RectTransform.anchoredPosition` 수정:

```json
UnityInfoMCP.set_component_member({
  "component_instance_id": 485632,
  "member_name": "anchoredPosition",
  "value": { "x": 0.0, "y": -258.0 },
  "include_non_public": false
})
```

런타임 오브젝트/컴포넌트 ID는 세션마다 달라집니다. 새 게임 실행마다 `search_text`, `find_gameobjects_by_name`, `get_components`, 스냅샷 도구로 다시 찾아야 합니다.

## 문서

- 브리지 프로토콜: `docs/bridge-protocol.md`
- 도구 카탈로그: `docs/tool-catalog.md`

## 라이선스

[MIT](LICENSE). 배포물에 포함되는 Newtonsoft.Json의 MIT 고지는 별도로 유지합니다.

## 면책 조항

이 프로젝트는 독립적으로 개발되었으며 Unity Technologies와 제휴 관계가 없고, 후원이나 공식 보증을 받지 않습니다. Unity 및 관련 표장은 Unity Technologies 또는 그 계열사의 상표입니다.

이 소프트웨어는 [프로젝트 라이선스](LICENSE)에 따라 관련 법률이 허용하는 범위에서 보증 없이 있는 그대로 제공됩니다. 사용에 따른 위험은 사용자에게 있으므로 백업본에서 작업하고, 접근하거나 수정할 권한이 있는 콘텐츠에만 사용하세요. 프로젝트 라이선스는 제3자 콘텐츠나 구성요소에 관한 권리를 부여하지 않습니다.
