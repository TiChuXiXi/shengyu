#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$out = Join-Path $PSScriptRoot 'dist\声屿'
$exe = Join-Path $out '声屿.exe'
if (Get-Process -Name '声屿' -ErrorAction SilentlyContinue | Where-Object Path -eq $exe) {throw '请先从托盘退出当前发布目录中的声屿。'}
& "$PSScriptRoot/prepare.ps1"
dotnet publish src/Shengyu.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $out
if ($LASTEXITCODE) { throw '构建失败' }
& "$PSScriptRoot\pack.ps1"
