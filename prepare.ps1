#Requires -Version 7.0
# Bootstrap the four model files and the managed binding without installing them globally.
[CmdletBinding()]
param([string]$ModelArchive, [string]$BindingArchive)
$ErrorActionPreference='Stop'
$cache=Join-Path $PSScriptRoot '.build/downloads'
New-Item -Path $cache -ItemType Directory -Force | Out-Null

function Get-ShengyuArchive([string]$Local, [string]$Url, [string]$Hash) {
    if ($Local) {
        $path=(Resolve-Path -LiteralPath $Local).Path
    } else {
        $path=Join-Path $cache ($Url.Split('/')[-1])
        if (!(Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $Hash) {
            Write-Host "Downloading $Url"
            $partial="$path.part"
            curl.exe --fail --location --retry 3 --show-error --silent --output $partial $Url
            if ($LASTEXITCODE) {throw "Download failed: $Url"}
            if ((Get-FileHash -LiteralPath $partial).Hash -ne $Hash) {throw "Invalid SHA-256: $Url"}
            [IO.File]::Move($partial,$path,$true)
        }
    }
    if ((Get-FileHash -LiteralPath $path).Hash -ne $Hash) {throw "Invalid SHA-256: $path"}
    return $path
}

function Install-ShengyuFiles([string]$Local, [string]$Url, [string]$Hash, [hashtable]$Files) {
    $needed=@()
    foreach($target in $Files.Keys){
        $dest=Join-Path $PSScriptRoot $target
        if (Test-Path -LiteralPath $dest) {
            if ((Get-FileHash -LiteralPath $dest).Hash -ne $Files[$target][1]) {
                throw "Unexpected file at $target. Back it up and move it away before retrying."
            }
        } else { $needed += $target }
    }
    if (!$needed.Count) {return}
    $source=Get-ShengyuArchive $Local $Url $Hash
    $zip=[IO.Compression.ZipFile]::OpenRead($source)
    try {
        foreach($target in $needed) {
            $dest=Join-Path $PSScriptRoot $target
            $entry=$zip.GetEntry($Files[$target][0])
            if (!$entry) {throw "Missing $target in $source"}
            New-Item -Path (Split-Path $dest) -ItemType Directory -Force | Out-Null
            $tmp=Join-Path $cache ([guid]::NewGuid().ToString("N"))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$tmp)
            if ((Get-FileHash -LiteralPath $tmp).Hash -ne $Files[$target][1]) {throw "Invalid SHA-256: $target"}
            [IO.File]::Move($tmp,$dest,$false)
        }
    } finally {$zip.Dispose()}
}
Install-ShengyuFiles $BindingArchive 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/2.0.4/org.k2fsa.sherpa.onnx.2.0.4.nupkg' '899D99B2D6DAC47490771872C9317238077FD2A931B2DF705D82620EE820687D' @{
    'packages/sherpa-onnx.dll'=@('lib/net8.0/sherpa-onnx.dll','1B1AD63692E3E1A5535F6EF80EE64F46E5C7CE49264A6EC4AF148FB8A69D7ECF')
}
# This is an immutable model source. Never execute the packaged program during a build.
Install-ShengyuFiles $ModelArchive 'https://github.com/TiChuXiXi/shengyu/releases/download/v1.1.1/Shengyu-v1.1.1-win-x64.zip' 'DE91C224218476C7431010BFFFC8DC716952572E2EED7BE5599748EEB9BEB933' @{
    'model/decoder.onnx'=@('声屿/model/decoder.onnx','A1CBC9EAC2D5E3FB6617A218C67AD6DAAA7F4E0FD225F08B2C22AB0413C8C257')
    'model/encoder.int8.onnx'=@('声屿/model/encoder.int8.onnx','908596DCC137A73B95BE908CA55E88CAA1B3DBBE8027C171615F4B0609C5EB1E')
    'model/joiner.int8.onnx'=@('声屿/model/joiner.int8.onnx','AEDB7FA697B2AB43F20499826FFF7C997EEA7D67DB77BE97769AEEEB726E63B3')
    'model/tokens.txt'=@('声屿/model/tokens.txt','B818A60878B9AAE978CBB8AD594ACBD403D76D1AF2E31EF4197C84E2DBDBA27C')
}
Write-Host 'Model and binding verified.'
