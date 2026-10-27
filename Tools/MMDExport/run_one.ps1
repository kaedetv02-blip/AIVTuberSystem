param([string]$Vrm, [string]$Out, [string]$Name, [string]$NameE)
$B = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
$D = Split-Path -Parent $MyInvocation.MyCommand.Path
& $B -b --factory-startup --python "$D\vrm_to_pmx.py" -- $Vrm $Out $Name $NameE 2>&1 | Select-String -Pattern 'Traceback|APOSE|FLOATER|REWEIGHT|BAKE_CHECK|pose mode|File "|Error' | Select-Object -Last 15
& $B -b --factory-startup --python "$D\verify_pmx.py" -- "$Out\$Name.pmx" $Out 2>&1 | Select-String -Pattern 'Traceback|File "|Error' | Select-Object -Last 10
"finished"
