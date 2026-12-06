param(
    [Parameter(Mandatory)][string] $Name,
    [string] $DistPath = "pyinstaller-dist",
    [string] $WorkPath = "pyinstaller-build",
    [string] $SpecPath = "pyinstaller-spec"
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $WorkPath | Out-Null
$entry = Join-Path $WorkPath "build_entry.py"
@'
from UnityInfoMCP.__main__ import main

if __name__ == "__main__":
    main()
'@ | Set-Content -Path $entry -Encoding utf8

$pythonHome = python -c "import sys; print(sys.base_prefix)"
if ($LASTEXITCODE -ne 0) { throw "Could not locate the Python installation." }
# CPython 3.15 can ship this compatibility DLL outside PyInstaller's search path.
$abi3tDll = Join-Path $pythonHome "abi3t-compat/python3t.dll"
$pyinstallerArgs = @(
    "--noconfirm", "--clean", "--onefile", "--name", $Name,
    "--distpath", $DistPath, "--workpath", $WorkPath, "--specpath", $SpecPath,
    "--paths", ".", "--collect-all", "mcp", "--collect-all", "uvicorn",
    "--collect-all", "starlette", "--collect-all", "anyio"
)
if (Test-Path -LiteralPath $abi3tDll -PathType Leaf) {
    $pyinstallerArgs += @("--add-binary", "$abi3tDll;.")
}
python -m PyInstaller @pyinstallerArgs $entry
if ($LASTEXITCODE -ne 0) { throw "PyInstaller failed with exit code $LASTEXITCODE." }

$exe = (Resolve-Path -LiteralPath (Join-Path $DistPath "$Name.exe")).Path
& $exe --help
if ($LASTEXITCODE -ne 0) { throw "Packaged CLI smoke check failed with exit code $LASTEXITCODE." }
