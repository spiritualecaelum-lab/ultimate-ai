[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$WebView2SdkPath)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs=@('System.Web.Extensions.dll','System.Net.Http.dll','Microsoft.VisualBasic.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll')
foreach($assembly in @('System.Speech','UIAutomationClient','UIAutomationTypes','WindowsBase')){
 $refs+=Join-Path $env:WINDIR "Microsoft.NET\assembly\GAC_MSIL\$assembly\v4.0_4.0.0.0__31bf3856ad364e35\$assembly.dll"
}
$sdk=(Resolve-Path -LiteralPath $WebView2SdkPath).Path
foreach($name in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')){
 $refs+=Join-Path $sdk "lib\net462\$name"
}
$build=Join-Path $root '.build'
[void](New-Item -ItemType Directory -Force $build)
$out=Join-Path $build 'CompareProfileTest.exe'
$parameters=@('/nologo','/target:exe','/main:CompareProfileTest','/platform:x64',"/out:$out")+
 @($refs|ForEach-Object{"/r:$_"})+
 @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File|ForEach-Object FullName)+
 (Join-Path $PSScriptRoot 'CompareProfileTest.cs')
& $compiler @parameters
if($LASTEXITCODE){throw 'Native profile test did not compile.'}
& $out
if($LASTEXITCODE){throw 'Native profile test failed.'}
