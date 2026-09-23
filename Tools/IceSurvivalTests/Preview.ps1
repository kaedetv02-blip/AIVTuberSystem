param([string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.20f1\Editor\Unity.exe')
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$previewRoot = Join-Path ([IO.Path]::GetTempPath()) ('IcePresentation-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$previewRoot/Assets/Editor", "$previewRoot/Packages", "$previewRoot/ProjectSettings" -Force | Out-Null
Copy-Item -LiteralPath "$projectRoot/Assets/IceSurvival" -Destination "$previewRoot/Assets/IceSurvival" -Recurse
Copy-Item -LiteralPath "$projectRoot/Assets/TextMesh Pro" -Destination "$previewRoot/Assets/TextMesh Pro" -Recurse
Copy-Item -LiteralPath "$projectRoot/Assets/Editor/IceSurvivalAnimatorSetup.cs", "$PSScriptRoot/PresentationPreview.cs" -Destination "$previewRoot/Assets/Editor/"
foreach ($clip in 'Idle', 'Running', 'Jump') {
    Copy-Item -LiteralPath "$projectRoot/Assets/X Bot@$clip.fbx", "$projectRoot/Assets/X Bot@$clip.fbx.meta" -Destination "$previewRoot/Assets/"
}
Copy-Item -LiteralPath "$projectRoot/ProjectSettings/ProjectVersion.txt" -Destination "$previewRoot/ProjectSettings/"
$cache = @{}
foreach ($package in Get-ChildItem "$projectRoot/Library/PackageCache" -Directory) {
    $infoPath = Join-Path $package.FullName 'package.json'
    if (Test-Path -LiteralPath $infoPath) { $info = Get-Content -Raw -LiteralPath $infoPath | ConvertFrom-Json; $cache[$info.name] = @{ path=$package.FullName; info=$info } }
}
$dependencies = @{}
function Add-PreviewPackage([string]$name) {
    if ($dependencies.ContainsKey($name)) { return }
    if ($name.StartsWith('com.unity.modules.')) { $dependencies[$name] = '1.0.0'; return }
    if (!$cache.ContainsKey($name)) { throw "Package not cached: $name" }
    $package = $cache[$name]
    $dependencies[$name] = 'file:' + $package.path.Replace('\','/')
    foreach ($dependency in $package.info.dependencies.PSObject.Properties) { Add-PreviewPackage $dependency.Name }
}
foreach ($name in 'com.unity.render-pipelines.universal','com.unity.ai.navigation','com.unity.ugui') { Add-PreviewPackage $name }
$manifest = Get-Content -Raw "$projectRoot/Packages/manifest.json" | ConvertFrom-Json
foreach ($module in $manifest.dependencies.PSObject.Properties) { if ($module.Name.StartsWith('com.unity.modules.')) { $dependencies[$module.Name] = $module.Value } }
@{dependencies=$dependencies} | ConvertTo-Json -Depth 5 | Set-Content "$previewRoot/Packages/manifest.json"
Write-Output "PREVIEW=$previewRoot"
$arguments = @('-batchmode','-force-d3d11','-screen-width','720','-screen-height','1280','-projectPath',('"'+$previewRoot+'"'),'-executeMethod','IceSurvivalPreview.Build','-logFile',('"'+"$previewRoot/editor.log"+'"'))
$process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
if ($process.ExitCode -ne 0) { throw "Preview failed: $previewRoot/editor.log" }
Get-Content "$previewRoot/preview-result.txt"
