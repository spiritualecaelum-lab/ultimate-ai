[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Job)
$ErrorActionPreference='Stop'
function Check-Path([string]$Path,[string]$Extension,[bool]$Existing) {
 if($Path -notmatch '^[A-Za-z]:\\' -or $Path.IndexOfAny([char[]]'*"<>|') -ge 0 -or $Path.Substring(2).Contains(':')) {throw 'Use an absolute local Windows file path.'}
 $f=[IO.Path]::GetFullPath($Path)
 if([IO.Path]::GetExtension($f) -ine $Extension){throw "Expected a $Extension file."}
 if(([IO.DriveInfo]::new([IO.Path]::GetPathRoot($f))).DriveType -eq [IO.DriveType]::Network){throw 'Network paths are not supported.'}
 $d=Get-Item -LiteralPath ([IO.Path]::GetDirectoryName($f)) -ErrorAction Stop
 while($null -ne $d){
  if(!($d -is [IO.DirectoryInfo]) -or ($d.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked locations are not supported.'}
  $d=$d.Parent
 }
 if($Existing){
  $item=Get-Item -LiteralPath $f -ErrorAction Stop
  if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Expected a regular local file.'}
 }elseif(Test-Path -LiteralPath $f){throw 'Image Studio will not overwrite an existing file.'}
 $f
}
function Int-Value($v,$name,$lo,$hi) {
 if($null -eq $v -or ([string]$v) -notmatch '^-?\d+$'){throw "$name must be a whole number."}
 $x=[long]$v
 if($x -lt $lo -or $x -gt $hi){throw "$name must be between $lo and $hi."}
 $x
}
function Check-Checkpoint([string]$File){
 $reader=[IO.BinaryReader]::new([IO.File]::OpenRead($File))
 try{
  if($reader.BaseStream.Length -lt 100MB){throw 'Checkpoint is too small to be a complete SD or SDXL model.'}
  $header=$reader.ReadUInt64()
  if($header -lt 2 -or $header -gt 16777216 -or ($header+8) -ge $reader.BaseStream.Length){throw 'Invalid safetensors header.'}
  $info=([Text.Encoding]::UTF8.GetString($reader.ReadBytes([int]$header)))|ConvertFrom-Json
  $keys=@($info.PSObject.Properties.Name)
  if(!($keys|Where-Object {$_ -match '(?:diffusion_model|unet|^down_blocks)'}|Select-Object -First 1)){throw 'This is not a supported full SD or SDXL checkpoint.'}
 }finally{$reader.Dispose()}
}
$loc=Join-Path $env:LOCALAPPDATA 'Ultimate AI\Image Studio'
$cli=Join-Path $loc 'vulkan-f5917dd\sd-cli.exe'
$jobFile=Check-Path $Job '.json' $true
if((Get-Item -LiteralPath $jobFile).Length -gt 64000){throw 'Job file is too large.'}
$request=[IO.File]::ReadAllText($jobFile) | ConvertFrom-Json
if($request.prompt -isnot [string] -or [string]::IsNullOrWhiteSpace($request.prompt) -or $request.prompt.Length -gt 2000){throw 'Enter a prompt of 1–2,000 characters.'}
$negative=$request.negativePrompt
if($null -eq $negative){$negative=''}
if($negative -isnot [string] -or $negative.Length -gt 2000){throw 'Use at most 2,000 characters in the negative prompt.'}
if(($request.prompt+$negative) -match '[\x00-\x08\x0B\x0C\x0E-\x1F]|(?i)<(?:lora|lyco|embedding)\s*:'){throw 'Prompt contains unsupported control characters or model references.'}
$w=Int-Value $request.width 'Width' 256 1216
$h=Int-Value $request.height 'Height' 256 1216
if($w%64 -or $h%64 -or $w*$h -gt 1048576){throw 'Use multiples of 64, up to 1,048,576 total pixels.'}
$steps=Int-Value $request.steps 'Steps' 1 50
$seed=Int-Value $request.seed 'Seed' -1 2147483647
$out=Check-Path ([string]$request.output) '.png' $false
$initPhoto=$null
$editStrength=$null
$hasInit=$null -ne $request.initImage
if($hasInit){
 if($request.initImage -isnot [string]){throw 'The source photo must be a gallery PNG.'}
 $root=[IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::MyPictures)) 'Ultimate AI'))
 $initPhoto=Check-Path $request.initImage '.png' $true
 if([IO.Path]::GetDirectoryName($initPhoto) -ine $root -or [IO.Path]::GetDirectoryName($out) -ine $root -or
    [IO.Path]::GetFileName($initPhoto) -cnotmatch '^ua-[a-zA-Z0-9._-]{1,140}\.png$' -or
    [IO.Path]::GetFileName($out) -cnotmatch '^ua-[a-zA-Z0-9._-]{1,140}\.png$' -or $initPhoto -ieq $out){throw 'Use a different output file in the local Ultimate AI gallery.'}
 $inputFile=Get-Item -LiteralPath $initPhoto
 $expectedSize=Int-Value $request.initSize 'Source size' 33 33554432
 if($inputFile.Length -ne $expectedSize -or $inputFile.LastWriteTimeUtc.Ticks.ToString([Globalization.CultureInfo]::InvariantCulture) -cne [string]$request.initModified){throw 'The source photo changed before the job started.'}
 $reader=[IO.BinaryReader]::new([IO.File]::OpenRead($initPhoto))
 try{
  $bytes=$reader.ReadBytes(24)
  if($bytes.Length -ne 24 -or ([BitConverter]::ToString($bytes,0,16)) -ne '89-50-4E-47-0D-0A-1A-0A-00-00-00-0D-49-48-44-52'){throw 'The source is not a valid PNG.'}
  $iw=([long]$bytes[16]*16777216)+([long]$bytes[17]*65536)+([long]$bytes[18]*256)+$bytes[19]
  $ih=([long]$bytes[20]*16777216)+([long]$bytes[21]*65536)+([long]$bytes[22]*256)+$bytes[23]
  if($iw -ne $w -or $ih -ne $h){throw 'Keep the source photo dimensions when editing.'}
 }finally{$reader.Dispose()}
 $percent=Int-Value $request.editStrength 'Change strength' 10 90
 $editStrength=($percent/100).ToString('0.00',[Globalization.CultureInfo]::InvariantCulture)
}
if(!(Test-Path -LiteralPath $cli -PathType Leaf)){throw 'Local Vulkan image engine is missing.'}
$basic=Join-Path $loc 'v1-5-pruned-emaonly.safetensors'
$isZ=$request.model -ceq 'zimage'
if($request.model -and $request.model -cnotin @('sd','zimage')){throw 'Unsupported image model.'}
if($isZ){
 if($request.checkpoint){throw 'Z-Image-Turbo uses its installed model files.'}
 $z=Join-Path $loc 'z-image-turbo'
 $variant=$request.zVariant
 if($variant -and $variant -cne 'ultimate-v2'){throw 'Unsupported Z-Image checkpoint variant.'}
 if($variant){
  $zDiT=Check-Path (Join-Path $z 'z_image_turbo_ultimate_unlock_v2.0_bf16.safetensors') '.safetensors' $true
  if((Get-Item -LiteralPath $zDiT).Length -ne 12309876360 -or !(Test-Path -LiteralPath (Join-Path $z 'ultimate-unlock-v2.0-download.json') -PathType Leaf)){throw 'The v2.0 checkpoint download is not verified yet.'}
 }else{$zDiT=Check-Path (Join-Path $z 'z_image_turbo-Q6_K.gguf') '.gguf' $true}
 $zEncoder=Check-Path (Join-Path $z 'Qwen3-4B-Instruct-2507-Q4_K_M.gguf') '.gguf' $true
 $zVae=Check-Path (Join-Path $z 'ae.safetensors') '.safetensors' $true
}
$model=if($isZ){$null}elseif($request.checkpoint){Check-Path ([string]$request.checkpoint) '.safetensors' $true}else{$basic}
if(!$isZ -and !(Test-Path -LiteralPath $model -PathType Leaf)){throw 'The local checkpoint is not installed yet.'}
if(!$isZ){
 Check-Checkpoint $model
 if($hasInit -and $model -ine $basic){throw 'Only the built-in Stable Diffusion 1.5 checkpoint is enabled for photo edits.'}
}
$tmp=Join-Path $loc ('render-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($tmp)|Out-Null
$promptPath=Join-Path $tmp 'prompt.txt'
$negativePath=Join-Path $tmp 'negative.txt'
$png=Join-Path $tmp 'result.png'
try{
 [IO.File]::WriteAllText($promptPath,$request.prompt,[Text.UTF8Encoding]::new($false))
 [IO.File]::WriteAllText($negativePath,$negative,[Text.UTF8Encoding]::new($false))
 $argv=@('-m',$model,'--prompt-file',$promptPath,'--negative-prompt-file',$negativePath,'-W',"$w",'-H',"$h",'--steps',"$steps",'-s',"$seed",'-o',$png,'--backend','Vulkan0','--max-vram','12','-t','4','--mmap','--sampling-method','dpm++2m','--scheduler','karras','--cfg-scale','6')
 if($isZ){
  $argv=@('--diffusion-model',$zDiT,'--llm',$zEncoder,'--vae',$zVae,'--prompt-file',$promptPath,'-W',"$w",'-H',"$h",'--steps',"$steps",'-s',"$seed",'-o',$png,'--backend','Vulkan0','--max-vram','12','-t','4','--mmap','--cfg-scale','1')
 }
 if($isZ -and $request.zVariant -ceq 'ultimate-v2'){$argv+=@('--offload-to-cpu')}
 if($request.gamingMode -eq $true){
  $ix=[Array]::IndexOf($argv,'--max-vram');$argv[$ix+1]='6'
  $ix=[Array]::IndexOf($argv,'-t');$argv[$ix+1]='2'
 }
 if($hasInit){$argv+=@('--init-img',$initPhoto,'--strength',$editStrength)}
 $global:LASTEXITCODE=0
 & $cli @argv
 if($LASTEXITCODE -ne 0){throw "The local image engine exited with code $LASTEXITCODE. Close GPU-heavy apps or try a smaller resolution."}
 if(!(Test-Path -LiteralPath $png -PathType Leaf)){throw 'The local image engine did not finish writing a PNG.'}
 $binary=[IO.BinaryReader]::new([IO.File]::OpenRead($png))
 try{
  if($binary.BaseStream.Length -lt 100 -or ([BitConverter]::ToString($binary.ReadBytes(8))) -ne '89-50-4E-47-0D-0A-1A-0A'){throw 'The generator did not write a valid PNG.'}
 }finally{$binary.Dispose()}
 [IO.File]::Move($png,$out)
 Write-Output "Image rendered: $out"
}finally{
 foreach($f in @($promptPath,$negativePath,$png)){if([IO.File]::Exists($f)){[IO.File]::Delete($f)}}
 if([IO.Directory]::Exists($tmp)){[IO.Directory]::Delete($tmp)}
}
