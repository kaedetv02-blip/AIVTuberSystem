param([string]$UnityData = 'C:/Program Files/Unity/Hub/Editor/6000.3.20f1/Editor/Data')
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Set-Location -LiteralPath $projectRoot
$validationRoot = Join-Path ([IO.Path]::GetTempPath()) ('IceCompile-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $validationRoot | Out-Null
$responseRoot = (Get-ChildItem Library/Bee/artifacts -Directory -Filter '*.dag' | Where-Object { Test-Path (Join-Path $_.FullName 'Assembly-CSharp.rsp') } | Select-Object -First 1).FullName
if (!$responseRoot) { throw 'Open the project in Unity once to generate compiler response files.' }
$built = @{}
foreach ($assembly in 'IceSurvival.Runtime','IceSurvival.Presentation','Assembly-CSharp','Assembly-CSharp-Editor') {
    $template = if ($assembly -eq 'IceSurvival.Presentation') { 'IceSurvival.Runtime' } else { $assembly }
    $lines = Get-Content -LiteralPath (Join-Path $responseRoot "$template.rsp")
    $lines = @($lines | Where-Object { $_ -notmatch '^[-/](out|refout|additionalfile|analyzer):' })
    foreach ($dependency in $built.Keys) {
        $lines = @($lines | Where-Object { $_ -notmatch ('^[-/]r(eference)?:.*[/\\]' + [regex]::Escape($dependency) + '(\.ref)?\.dll') })
        $lines += '-r:"' + $built[$dependency] + '"'
    }
    if ($assembly -eq 'IceSurvival.Presentation') {
        $lines = @($lines | Where-Object { $_ -notmatch '^"Assets/.*\.cs"$' })
        $lines += '"Assets/IceSurvival/Presentation/IceSurvivalArenaView.cs"'
        foreach ($dependency in 'UnityEngine.UI','Unity.TextMeshPro','Unity.RenderPipelines.Universal.Runtime','Unity.RenderPipelines.Core.Runtime') {
            $lines += '-r:"Library/ScriptAssemblies/' + $dependency + '.dll"'
        }
    }
    if ($assembly -eq 'Assembly-CSharp-Editor' -and !($lines -match 'IceSurvivalSceneUpgrade.cs')) { $lines += '"Assets/Editor/IceSurvivalSceneUpgrade.cs"' }
    $output = Join-Path $validationRoot "$assembly.dll"
    $lines += '-out:"' + $output + '"'
    $rsp = Join-Path $validationRoot "$assembly.rsp"
    $lines | Set-Content -LiteralPath $rsp
    & "$UnityData/NetCoreRuntime/dotnet.exe" "$UnityData/DotNetSdkRoslyn/csc.dll" "@$rsp"
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $assembly" }
    $built[$assembly] = $output
    Write-Output "COMPILED $assembly"
}
Write-Output "OUTPUT=$validationRoot"
