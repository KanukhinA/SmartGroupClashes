param([string]$Configuration = '2026Release')
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild / Roslyn not found.' }
$compiler = Join-Path (Split-Path $msbuild -Parent) 'Roslyn\csc.exe'
$framework = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
$outputDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$testExe = Join-Path $outputDir 'ExclusionPanelTests.exe'
& $compiler /nologo /langversion:7.3 /target:exe "/out:$testExe" `
    "/r:$framework\WindowsBase.dll" "/r:$framework\PresentationFramework.dll" `
    "/r:$framework\PresentationCore.dll" "/r:$framework\System.Xaml.dll" `
    /r:System.Xml.Linq.dll `
    (Join-Path $repoRoot 'GroupClashes\ViewModels\ViewModelBase.cs') `
    (Join-Path $repoRoot 'GroupClashes\ViewModels\RelayCommand.cs') (Join-Path $PSScriptRoot 'ExclusionPanelTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Panel test compilation failed.' }
& $testExe (Join-Path $repoRoot 'GroupClashes\SmartGroupClashesInterface.xaml') `
    (Join-Path $repoRoot 'GroupClashes\Styles\SmartPluginTheme.xaml') (Join-Path $outputDir 'exclusion-panel.png') `
    (Join-Path $repoRoot 'GroupClashes\Styles\ExclusionRuleDiagram.xaml') `
    (Join-Path $repoRoot ('GroupClashes\bin\' + $Configuration + '\SmartGroupClashes.dll'))
if ($LASTEXITCODE -ne 0) { throw 'Exclusion panel tests failed.' }
