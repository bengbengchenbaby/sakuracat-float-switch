$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputDir = Join-Path $projectRoot 'bin'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (!(Test-Path -LiteralPath $compiler)) {
    throw '.NET Framework 4.x compiler was not found.'
}

$assetFiles = @(Get-ChildItem -LiteralPath (Join-Path $projectRoot 'assets') -Filter '*.png' | Sort-Object Length -Descending)
if ($assetFiles.Count -ne 2) {
    throw 'Expected exactly two PNG files in the assets directory.'
}

$appFile = 'SakuraCat' + [char]0x60AC + [char]0x6D6E + [char]0x5F00 + [char]0x5173 + '.exe'
$sourceFile = Join-Path $projectRoot 'src\SakuraCatFloat.cs'
$wideAsset = $assetFiles[0].FullName
$portraitAsset = $assetFiles[1].FullName

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

$references = @(
    'C:\Windows\Microsoft.NET\assembly\GAC_32\PresentationCore\v4.0_4.0.0.0__31bf3856ad364e35\PresentationCore.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\PresentationFramework\v4.0_4.0.0.0__31bf3856ad364e35\PresentationFramework.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Xaml\v4.0_4.0.0.0__b77a5c561934e089\System.Xaml.dll'
)

$args = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+')
$args += '/out:' + (Join-Path $outputDir $appFile)
$args += '/resource:' + $wideAsset + ',SakuraFloralWide.png'
$args += '/resource:' + $portraitAsset + ',SakuraFloralPortrait.png'
$args += $references | ForEach-Object { '/reference:' + $_ }
$args += $sourceFile

& $compiler $args
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

Write-Host ("Built: " + (Join-Path $outputDir $appFile))
