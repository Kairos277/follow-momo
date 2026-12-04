# 打包发行版：把可运行文件、图标、示例、文档收进一个 zip，并生成 SHA256SUMS.txt
# 本地用法：pwsh -File tools/package-release.ps1 -Version v0.2.0
# CI 用法：由 .github/workflows/release.yml 在推送 tag 时调用

param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Set-Location $root

$dist  = Join-Path $root 'dist'
$stage = Join-Path $dist 'stage'
$zipName = "FollowMomo-$Version-windows.zip"
$zipPath = Join-Path $dist $zipName

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

if (-not $SkipBuild) {
    Write-Host '== 编译 =='
    $cmdExe = if ($env:ComSpec) { $env:ComSpec } else { Join-Path $env:WINDIR 'System32\cmd.exe' }
    & $cmdExe /c build.bat
    if ($LASTEXITCODE -ne 0) { throw 'build.bat 失败' }
}

$exe = Join-Path $root 'FollowMomo.exe'
if (-not (Test-Path $exe)) { throw "找不到 FollowMomo.exe，先运行 build.bat" }

Write-Host '== 组装 =='
Copy-Item $exe $stage
Copy-Item (Join-Path $root '启动跟喵走.bat') $stage
Copy-Item (Join-Path $root 'catpaw.ico') $stage
Copy-Item (Join-Path $root 'LICENSE') $stage
Copy-Item (Join-Path $root 'PRIVACY.md') $stage
Copy-Item (Join-Path $root 'README.md') $stage
Copy-Item (Join-Path $root '安装指南-从GitHub下载.md') $stage

New-Item -ItemType Directory -Force -Path (Join-Path $stage 'icons') | Out-Null
Copy-Item (Join-Path $root 'icons\*.png') (Join-Path $stage 'icons')

New-Item -ItemType Directory -Force -Path (Join-Path $stage 'docs') | Out-Null
Copy-Item (Join-Path $root 'docs\*.png') (Join-Path $stage 'docs')

New-Item -ItemType Directory -Force -Path (Join-Path $stage 'config\library') | Out-Null
Copy-Item (Join-Path $root 'samples\library\*.json') (Join-Path $stage 'config\library')

Write-Host '== 压缩 =='
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stage,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

Write-Host '== 校验值 =='
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
$sumLine = "$hash  $zipName"
Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Value $sumLine -Encoding ASCII -NoNewline

$size = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1KB, 1)
Write-Host "完成：$zipPath ($size KB)"
Write-Host $sumLine
