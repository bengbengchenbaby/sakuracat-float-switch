$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$outputDir = Join-Path $projectRoot 'bin'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (!(Test-Path -LiteralPath $compiler)) {
    throw '未找到 .NET Framework 4.x 编译器。请在 Windows 10/11 上运行此脚本。'
}

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

$references = @(
    'C:\Windows\Microsoft.NET\assembly\GAC_32\PresentationCore\v4.0_4.0.0.0__31bf3856ad364e35\PresentationCore.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\PresentationFramework\v4.0_4.0.0.0__31bf3856ad364e35\PresentationFramework.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\v4.0_4.0.0.0__31bf3856ad364e35\WindowsBase.dll',
    'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Xaml\v4.0_4.0.0.0__b77a5c561934e089\System.Xaml.dll'
)

$args = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+')
$args += '/out:' + (Join-Path $outputDir 'SakuraCat悬浮开关.exe')
$args += '/resource:' + (Join-Path $projectRoot 'assets\SakuraCat花卉横向背景.png') + ',SakuraFloralWide.png'
$args += '/resource:' + (Join-Path $projectRoot 'assets\SakuraCat花卉展开背景.png') + ',SakuraFloralPortrait.png'
$args += $references | ForEach-Object { '/reference:' + $_ }
$args += Join-Path $projectRoot 'src\SakuraCatFloat.cs'

& $compiler $args
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }

Write-Host "已生成：$(Join-Path $outputDir 'SakuraCat悬浮开关.exe')"
