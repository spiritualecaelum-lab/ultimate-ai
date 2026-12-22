[CmdletBinding()]
param([string]$WebView2SdkPath,[switch]$ValidateReleaseLayout)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = $PSScriptRoot
$src = Join-Path $project 'src'
$dist = Join-Path $project 'dist'
$version = '1.0.2903.40'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'The 64-bit .NET Framework 4.x C# compiler is required.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (!$WebView2SdkPath) {
  $cache = Join-Path $project '.build'
  $null = New-Item -ItemType Directory -Force $cache
  $WebView2SdkPath = Join-Path $cache $version
  if (!(Test-Path -LiteralPath (Join-Path $WebView2SdkPath 'lib\net462\Microsoft.Web.WebView2.Core.dll'))) {
    $package = Join-Path $cache "Microsoft.Web.WebView2.$version.nupkg"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $package
    $sdkTmp = Join-Path $cache ('sdk-' + [guid]::NewGuid().ToString('N'))
    [IO.Compression.ZipFile]::ExtractToDirectory($package,$sdkTmp)
    Move-Item -LiteralPath $sdkTmp -Destination $WebView2SdkPath
  }
}
$WebView2SdkPath = (Resolve-Path -LiteralPath $WebView2SdkPath).Path
$sdkLib = Join-Path $WebView2SdkPath 'lib\net462'
$wv = @((Join-Path $sdkLib 'Microsoft.Web.WebView2.Core.dll'),
        (Join-Path $sdkLib 'Microsoft.Web.WebView2.WinForms.dll'),
        (Join-Path $WebView2SdkPath 'build\native\x64\WebView2Loader.dll'))
$refs = @('System.Web.Extensions.dll','System.Net.Http.dll','Microsoft.VisualBasic.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')
foreach ($assembly in @('System.Speech','UIAutomationClient','UIAutomationTypes','WindowsBase')) {
  $gac = Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL\$assembly\v4.0_4.0.0.0__31bf3856ad364e35\$assembly.dll"
  if (!(Test-Path -LiteralPath $gac -PathType Leaf)) { throw "Missing .NET Framework reference assembly: $assembly" }
  $refs += $gac
}
foreach ($dll in $wv) { if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Incomplete WebView2 SDK: $(Split-Path -Leaf $dll)" } }
$refs += $wv[0..1]
$null = New-Item -ItemType Directory -Force $dist,(Join-Path $dist 'ui')
$out = Join-Path $dist 'Ultimate AI.exe'
$icon = Join-Path $src 'assets\UltimateAI.ico'
$sources = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$parameters = @('/nologo','/target:winexe','/main:ModernProgram','/platform:x64','/optimize+',("/out:$out"),("/win32icon:$icon")) + @($refs | ForEach-Object { "/r:$_" }) + $sources
& $compiler @parameters
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
foreach ($dll in $wv) { Copy-Item -LiteralPath $dll -Destination $dist -Force }
foreach ($notice in @('LICENSE.txt','NOTICE.txt')) { $file=Join-Path $WebView2SdkPath $notice; if(Test-Path -LiteralPath $file){Copy-Item -LiteralPath $file -Destination (Join-Path $dist ("WebView2-"+$notice)) -Force} }
foreach ($name in @('Backup.ps1','ImageStudio.Big.ps1','backup.config.example.json','wan.py','wan.json')) { Copy-Item -LiteralPath (Join-Path $src $name) -Destination $dist -Force }
Get-ChildItem -LiteralPath (Join-Path $src 'ui') -File | Copy-Item -Destination (Join-Path $dist 'ui') -Force
Write-Output 'Built dist\Ultimate AI.exe. Keep it together with its adjacent files.'
if ($ValidateReleaseLayout) {
  & (Join-Path $project 'Test-ReleaseLayout.ps1') -DistPath $dist
  if ($LASTEXITCODE) { throw 'Release layout validation failed.' }
}