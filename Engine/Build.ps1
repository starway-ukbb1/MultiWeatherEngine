param([string]$Game = "$PSScriptRoot\..\Spaceflight Simulator Game", [switch]$Test, [switch]$Check)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$managed = (Resolve-Path "$Game\Spaceflight Simulator_Data\Managed").Path
$sdk = (dotnet --list-sdks | Select-Object -Last 1)
if ($sdk -notmatch '^(\S+) \[(.+)\]') { throw 'Install a .NET SDK first' }
$csc = "$($Matches[2])\$($Matches[1])\Roslyn\bincore\csc.dll"
function Build-SfsLibrary([string]$name, [string]$sources, [string]$dest, [string[]]$extra) {
    $refs = @('mscorlib','System','System.Core','netstandard','Assembly-CSharp','Assembly-CSharp-firstpass','0Harmony','UnityEngine','UnityEngine.CoreModule','UnityEngine.InputLegacyModule','UnityEngine.AudioModule','UnityEngine.ImageConversionModule','UnityEngine.Physics2DModule','UnityEngine.IMGUIModule','UnityEngine.TextRenderingModule','UnityEngine.ScreenCaptureModule','UnityEngine.UIModule','UnityEngine.UI','Unity.TextMeshPro','UnityEngine.JSONSerializeModule')
    $options = $refs | ForEach-Object { "-r:$managed\$_.dll" }
    [string[]]$files = Get-ChildItem -Path $sources -File | Sort-Object Name | ForEach-Object { $_.FullName }
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    & dotnet $csc -nologo -noconfig -nostdlib -langversion:latest -utf8output -target:library -optimize+ -deterministic "-out:$dest\$name.dll" @options @extra @files
    if ($LASTEXITCODE -ne 0) { throw "Could not build $name" }
    Get-Item "$dest\$name.dll" | Format-Table Name,Length,LastWriteTime
}
if ($Check) {
    $framework = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    New-Item -ItemType Directory -Force -Path '.build' | Out-Null
    & dotnet $csc -nologo -noconfig -nostdlib "-r:$framework\mscorlib.dll" "-r:$framework\System.dll" -optimize+ -out:.build\ClimateTests.exe src\Climate.cs src\Systems.cs src\Coupling.cs src\Population.cs src\Atmospheres.cs tests\ClimateTests.cs tests\VisibilityAudit.cs
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile tests' }
    & .\.build\ClimateTests.exe
    if ($LASTEXITCODE -ne 0) { throw 'Climate tests failed' }
} elseif ($Test) {
    $suite = if(Test-Path '.build\flight\panel-test'){'tests\PanelTest.cs'}elseif(Test-Path '.build\flight\vortex-test'){'tests\VortexTest.cs'}elseif(Test-Path '.build\flight\wind-test'){'tests\WindTest.cs'}elseif(Test-Path '.build\flight\cyclone-test'){'tests\CycloneTest.cs'}elseif(Test-Path '.build\flight\volume-test'){'tests\VolumeTest.cs'}elseif(Test-Path '.build\flight\eye-test'){'tests\EyeTest.cs'}elseif(Test-Path '.build\flight\ui-test'){'tests\UITest.cs'}elseif(Test-Path '.build\flight\planet-test'){'tests\PlanetTest.cs'}else{'tests\WeatherTest.cs'}
    Build-SfsLibrary WeatherTest $suite '.build\flight\Mods\WeatherTest' @()
} else {
    Build-SfsLibrary MultiWeatherEngine 'src\*.cs' 'dist\MultiWeatherEngine' @('-resource:assets\sky.png,MultiWeatherEngine.sky','-resource:assets\volumes.png,MultiWeatherEngine.volumes')
}






