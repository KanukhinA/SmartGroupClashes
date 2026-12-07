$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
if (-not $msbuild) { throw 'MSBuild / Roslyn not found.' }
$compiler = Join-Path (Split-Path $msbuild -Parent) 'Roslyn\csc.exe'
$outputDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$testExe = Join-Path $outputDir 'ExclusionConfigurationTests.exe'
& $compiler /nologo /langversion:7.3 /target:exe "/out:$testExe" /r:System.Xml.Linq.dll `
    (Join-Path $repoRoot 'GroupClashes\PipeExclusionRule.cs') `
    (Join-Path $repoRoot 'GroupClashes\ExclusionConfiguration.cs') (Join-Path $PSScriptRoot 'ExclusionConfigurationTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Configuration test compilation failed.' }
& $testExe (Join-Path $outputDir 'configuration-fixtures')
if ($LASTEXITCODE -ne 0) { throw 'Exclusion configuration tests failed.' }
