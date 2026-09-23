param(
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.20f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
# An isolated project avoids loading or changing the live stream scene.
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('IceSurvivalTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$testRoot/Assets/Runtime", "$testRoot/Assets/Tests", "$testRoot/Packages", "$testRoot/ProjectSettings" -Force | Out-Null
Copy-Item -LiteralPath "$projectRoot/Assets/IceSurvival/IceSurvivalManager.cs" -Destination "$testRoot/Assets/Runtime/"
Copy-Item -LiteralPath "$projectRoot/Assets/IceSurvival/IceSurvivalParticipant.cs" -Destination "$testRoot/Assets/Runtime/"
Copy-Item -LiteralPath "$projectRoot/Assets/IceSurvival/AICharacterController.cs" -Destination "$testRoot/Assets/Runtime/"
Copy-Item -LiteralPath "$projectRoot/Assets/IceSurvival/HumanoidRagdoll.cs" -Destination "$testRoot/Assets/Runtime/"
Copy-Item -LiteralPath "$projectRoot/Assets/Tests/PlayMode/IceSurvivalPlayModeTests.cs" -Destination "$testRoot/Assets/Tests/"
Copy-Item -LiteralPath "$projectRoot/Assets/Tests/PlayMode/IceSurvivalMatchTests.cs" -Destination "$testRoot/Assets/Tests/"
Copy-Item -LiteralPath "$projectRoot/ProjectSettings/ProjectVersion.txt" -Destination "$testRoot/ProjectSettings/"
'{"name":"IceSurvival.Runtime","references":["Unity.AI.Navigation"]}' | Set-Content "$testRoot/Assets/Runtime/IceSurvival.Runtime.asmdef"
'{"name":"IceSurvival.Tests","references":["IceSurvival.Runtime"],"optionalUnityReferences":["TestAssemblies"]}' | Set-Content "$testRoot/Assets/Tests/IceSurvival.Tests.asmdef"
$framework = Get-ChildItem "$projectRoot/Library/PackageCache" -Directory -Filter 'com.unity.test-framework@*' | Select-Object -First 1
$nunit = Get-ChildItem "$projectRoot/Library/PackageCache" -Directory -Filter 'com.unity.ext.nunit@*' | Select-Object -First 1
$navigation = Get-ChildItem "$projectRoot/Library/PackageCache" -Directory -Filter 'com.unity.ai.navigation@*' | Select-Object -First 1
if (!$framework -or !$nunit -or !$navigation) { throw 'Open the main project in Unity once to populate its package cache.' }
@{ dependencies = @{
    'com.unity.test-framework' = 'file:' + $framework.FullName.Replace('\', '/')
    'com.unity.ext.nunit' = 'file:' + $nunit.FullName.Replace('\', '/')
    'com.unity.ai.navigation' = 'file:' + $navigation.FullName.Replace('\', '/')
    'com.unity.modules.ai' = '1.0.0'
    'com.unity.modules.animation' = '1.0.0'
    'com.unity.modules.audio' = '1.0.0'
    'com.unity.modules.director' = '1.0.0'
    'com.unity.modules.imgui' = '1.0.0'
    'com.unity.modules.jsonserialize' = '1.0.0'
    'com.unity.modules.physics' = '1.0.0'
    'com.unity.modules.particlesystem' = '1.0.0'
} } | ConvertTo-Json -Depth 3 | Set-Content "$testRoot/Packages/manifest.json"
Write-Output "Test project and logs: $testRoot"
$arguments = @('-batchmode', '-nographics', '-projectPath', ('"' + $testRoot + '"'), '-runTests', '-testPlatform', 'PlayMode', '-testResults', ('"' + "$testRoot/results.xml" + '"'), '-logFile', ('"' + "$testRoot/editor.log" + '"'))
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
# Wait for the editor only; -Wait also waits for persistent compiler/helper descendants.
$process.WaitForExit()
if (!(Test-Path "$testRoot/results.xml")) { throw "Unity produced no test results (exit $($process.ExitCode)); see $testRoot/editor.log" }
[xml]$results = Get-Content "$testRoot/results.xml"
$results.'test-run' | Select-Object result, total, passed, failed
if ($process.ExitCode -ne 0 -or $results.'test-run'.result -ne 'Passed') { throw "Tests failed; see $testRoot/results.xml" }
