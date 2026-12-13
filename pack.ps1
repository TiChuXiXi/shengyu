#Requires -Version 7.0
param([string]$ReleasePath = (Join-Path $PSScriptRoot 'dist\声屿'))
$ErrorActionPreference='Stop'
$base = Join-Path $PSScriptRoot 'dist'
$out = (Resolve-Path -LiteralPath $ReleasePath).Path
if ((Split-Path -Leaf $out) -ne '声屿') { throw '发布目录名必须为声屿' }
foreach($name in '声屿.exe','model\encoder.int8.onnx','model\decoder.onnx','model\joiner.int8.onnx','model\tokens.txt'){
    if (!(Test-Path -LiteralPath (Join-Path $out $name) -PathType Leaf)) {throw "缺少文件 $name"}
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination $out -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $out -Force
$licenseDir=New-Item -Path (Join-Path $out 'notices') -ItemType Directory -Force
Copy-Item -Path "$PSScriptRoot\notices\*.txt" -Destination $licenseDir.FullName -Force
$version=(Get-Item -LiteralPath (Join-Path $out '声屿.exe')).VersionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') {throw "无效的版本号 $version"}
$archive = Join-Path $base "Shengyu-v$version-win-x64.zip"
$temp = "$archive.$([guid]::NewGuid().ToString('N')).tmp"
[IO.Compression.ZipFile]::CreateFromDirectory($out,$temp,[IO.Compression.CompressionLevel]::Optimal,$true,[Text.Encoding]::UTF8)
[IO.File]::Move($temp,$archive,$true)
$hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
"$hash  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$archive.sha256" -Encoding utf8NoBOM
Get-Item -LiteralPath $archive | Format-Table Name,Length
