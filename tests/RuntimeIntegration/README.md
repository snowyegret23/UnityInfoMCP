# Runtime type integration tests

This test launches two disposable Windows Unity players: one Mono, one IL2CPP. It uses real bridge RPC over localhost and does not need a commercial game or Python dependencies.

## Build the fixture

Use Unity 2022.3 or newer with Windows Mono and IL2CPP build support, plus the Windows C++ toolchain required by your Unity version. Copy the fixture project into a scratch directory first; Unity generates the scene and project settings during the build.

```powershell
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("unityinfo-fixture-" + [guid]::NewGuid())
New-Item -ItemType Directory $scratch | Out-Null
Copy-Item tests/RuntimeIntegration/Fixture "$scratch/Project" -Recurse
$unity = 'C:/path/to/Unity.exe'
foreach ($backend in 'Mono', 'Il2Cpp') {
    $env:UNITY_INFO_FIXTURE_EXE = "$scratch/$backend/Fixture.exe"
    $unityArgs = '-batchmode', '-nographics', '-quit', '-projectPath', ('"' + "$scratch/Project" + '"'),
        '-executeMethod', "BuildRuntimeFixture.$backend", '-logFile', ('"' + "$scratch/$backend-build.log" + '"')
    $build = Start-Process -FilePath $unity -ArgumentList $unityArgs -Wait -PassThru -WindowStyle Hidden
    if ($build.ExitCode -ne 0) { throw "Unity build failed: $scratch/$backend-build.log" }
}
Remove-Item Env:UNITY_INFO_FIXTURE_EXE
```

Install the matching BepInEx or MelonLoader build in each scratch player directory. For IL2CPP, run the fixture once without the bridge to generate interop assemblies, then close it. Build and install the matching bridge from this checkout using `UnityInfoBridge/build.ps1`. Use the Mono player's managed assemblies or the corresponding loader's generated IL2CPP assemblies as compile references. Keep only one bridge loader variant per fixture.

For BepInEx, if the Unity base-libraries download returns 404 for the editor version, put the matching library ZIP in the IL2CPP fixture's BepInEx/unity-libs folder before its first successful launch. With BE #793 and its default configuration, name the ZIP <major>.<minor>.<build>.zip and place the files at the ZIP root. You can build it locally from UnityEngine*.dll in the same-version Mono fixture's Fixture_Data/Managed folder. Do not distribute these Unity DLLs with the bridge.

## Run

```powershell
python tests/RuntimeIntegration/run.py --mono "$scratch/Mono/Fixture.exe" --il2cpp "$scratch/Il2Cpp/Fixture.exe"
```

Run the same command with separate fixture copies if testing both loader families. The runner matches bridge responses to the process it launched. It checks assembly discovery, exact/glob type matching, inheritance and pagination, metadata-only property inspection, active/inactive and exact/derived component lookup, GameObject IDs, and reference-scanning limits. Mono resolves direct Unity-object fields; IL2CPP-generated accessors are outside the direct-field contract. The test fails if the deliberately side-effecting getter is called on either backend.

CI on hosted runners does not run this test: it requires a licensed Unity Editor to build the players and matching native loader files to launch them.
