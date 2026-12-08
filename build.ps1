param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.8 compiler was not found.' }
New-Item -ItemType Directory -Force -Path 'bin' | Out-Null
$coreSources = @(Get-ChildItem 'src/VariSketch.Core/*.cs' | ForEach-Object FullName)
& $compiler /nologo /utf8output /optimize+ /target:library /out:bin/VariSketch.Core.dll /reference:System.Runtime.Serialization.dll @coreSources
if ($LASTEXITCODE -ne 0) { throw 'Core build failed.' }
$appSources = @(Get-ChildItem 'src/VariSketch.App/*.cs' | ForEach-Object FullName)
$references = @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF/' + $_)) }
& $compiler /nologo /utf8output /optimize+ /target:winexe /out:bin/VariSketch.exe /win32manifest:src/VariSketch.App/app.manifest /reference:bin/VariSketch.Core.dll /reference:System.Xaml.dll @references @appSources
if ($LASTEXITCODE -ne 0) { throw 'App build failed.' }
Copy-Item 'src/VariSketch.App/App.config' 'bin/VariSketch.exe.config' -Force
Copy-Item -Recurse 'examples' 'bin/' -Force
if ($Test) {
    $testSource = Join-Path $PSScriptRoot 'tests/Program.cs'
    & $compiler /nologo /utf8output /optimize+ /target:exe /out:bin/VariSketch.Tests.exe /reference:bin/VariSketch.Core.dll /reference:System.Runtime.Serialization.dll $testSource
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & './bin/VariSketch.Tests.exe'
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
}
Write-Host 'Build complete: bin/VariSketch.exe'
} finally {
    Pop-Location
}
