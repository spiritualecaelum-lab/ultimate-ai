[CmdletBinding()]
param([string]$Config)
if(-not $Config){$Config=Join-Path $env:LOCALAPPDATA 'Ultimate AI\backup.config.json'}
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$utf=[Text.UTF8Encoding]::new($false)
$cfg=Get-Content -Raw -LiteralPath $Config | ConvertFrom-Json
function ConfigPath([string]$path){
 $expanded=[Environment]::ExpandEnvironmentVariables($path)
 if(![IO.Path]::IsPathRooted($expanded) -or $expanded -match '^[A-Za-z]:[^\\/]'){throw 'Use absolute paths in the backup configuration.'}
 return [IO.Path]::GetFullPath($expanded)
}
$out=ConfigPath ([string]$cfg.output)

$lock=$null
function Write-Text($f,$s){[IO.File]::WriteAllText($f,$s,$utf)}
function File-Hash($file){$sha=[Security.Cryptography.SHA256]::Create();try{$stream=[IO.File]::OpenRead($file);try{[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose()}}finally{$sha.Dispose()}}
function Add-LocalFile([string]$file,[string]$key,[hashtable]$files) {
 if($key -notmatch '^[a-zA-Z0-9][a-zA-Z0-9_.-]*(/[^/]+)+$' -or ($key.Split('/') -contains '..') -or $key.Contains('\')){throw "Unsafe archive name: $key"}
 if($files.ContainsKey($key)){throw "Duplicate archive name: $key"}
 $f=Get-Item -LiteralPath $file
 if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked file is not included: $key"}
 $files[$key]=[pscustomobject]@{source=$f.FullName; size=$f.Length; hash=(File-Hash $f.FullName)}
}
function Resolve-Tree([string]$root,[string]$prefix,[hashtable]$files) {
 $root=(Resolve-Path -LiteralPath $root).Path
 if($out.TrimEnd('\').StartsWith($root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $out -eq $root){throw 'Backup destination cannot be inside a source folder.'}
 $dirs=[Collections.Generic.Queue[string]]::new()
 $dirs.Enqueue($root)
 while($dirs.Count){
   $dir=$dirs.Dequeue()
   $item=Get-Item -LiteralPath $dir
   if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked folder rejected under $prefix"}
   foreach($e in Get-ChildItem -LiteralPath $dir -Force){
     if($e.PSIsContainer){if($e.Name -notin @('.git','.codex','node_modules')){$dirs.Enqueue($e.FullName)}}
     else {
       $r=$e.FullName.Substring($root.Length+1).Replace('\','/')
       Add-LocalFile $e.FullName "$prefix/$r" $files
     }
   }
 }
}
function Area([string]$k){
 $parts=$k.Split('/')
 if($parts[0] -eq 'project-notes'){return 'Project notes'}
 switch ($parts[1]) {
   'events' {'Events'}
   'localisation' {'Writing / localisation'}
   'history' {'Starting map or country history'}
   'map' {'Map'}
   'gfx' {'Artwork'}
   'interface' {'Interface'}
   'music' {'Audio'}
   'sound' {'Audio'}
   'common' {
     if($parts.Length -gt 3){switch($parts[2]){
       'national_focus' {'Focus trees'}
       'ideas' {'National spirits / ideas'}
       'decisions' {'Decisions'}
       'technologies' {'Research'}
       default {'Gameplay rules'}
     }}else{'Gameplay rules'}
   }
   default {'Other files'}
 }
}
function Latest-Text([string]$s) {
 $dst=Join-Path $out 'LATEST.txt'
 $tmp=Join-Path $out ('report-'+[guid]::NewGuid().ToString('N')+'.tmp')
 Write-Text $tmp $s
 if([IO.File]::Exists($dst)){[IO.File]::Replace($tmp,$dst,(Join-Path $out 'PREVIOUS.txt'))}else{[IO.File]::Move($tmp,$dst)}
}
try{
 $files=@{}
 foreach($s in $cfg.sources){Resolve-Tree (ConfigPath ([string]$s.path)) $s.label $files}
 foreach($n in $cfg.notes){Add-LocalFile (ConfigPath ([string]$n.path)) ("project-notes/"+$n.name) $files}
 if($files.Count -eq 0){throw 'Nothing to back up.'}
 $null=[IO.Directory]::CreateDirectory($out)
 $lock=[IO.File]::Open((Join-Path $out 'backup.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
 $previous=Get-ChildItem -LiteralPath $out -Directory -Filter 'snapshot-*' |Sort-Object Name -Descending |Select-Object -First 1
 $old=@{}
 if($previous){
   if(-not (Test-Path -LiteralPath (Join-Path $previous.FullName 'Project.zip') -PathType Leaf)){throw 'The newest backup is missing its ZIP. Move the damaged snapshot aside before retrying.'}
   $manifest=Get-Content -LiteralPath (Join-Path $previous.FullName 'manifest.json') -Raw |ConvertFrom-Json
   foreach($obj in $manifest.files){$old[$obj.name]=$obj.hash}
 }
 $changes=New-Object 'Collections.Generic.List[Object]'
 foreach($key in ($files.Keys|Sort-Object)){
   if(-not $old.ContainsKey($key)){$changes.Add([pscustomobject]@{kind='Added';name=$key;area=(Area $key)})}
   elseif($old[$key] -ne $files[$key].hash){$changes.Add([pscustomobject]@{kind='Modified';name=$key;area=(Area $key)})}
 }
 foreach($key in ($old.Keys|Sort-Object)){if(-not $files.ContainsKey($key)){$changes.Add([pscustomobject]@{kind='Removed';name=$key;area=(Area $key)})}}
 $today=(Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
 if($previous -and $changes.Count -eq 0){
   $z=Join-Path $previous.FullName 'Project.zip'
   if((File-Hash $z) -ne $manifest.zipHash){throw 'Newest ZIP has changed on disk; no clean backup was reused.'}
   Latest-Text "Project backup | $today`r`n`r`nNo file contents changed. No duplicate backup created.`r`nReused verified archive: $z`r`n"
   Write-Output 'No changes. Existing backup verified.'; return
 }
 $stamp=(Get-Date).ToString('yyyyMMdd-HHmmss-fff')
 $part=Join-Path $out ('incomplete-'+$stamp+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))
 $dest=Join-Path $out ('snapshot-'+$stamp)
 $null=[IO.Directory]::CreateDirectory($part)
 $zipPath=Join-Path $part 'Project.zip'
 $archive=[IO.Compression.ZipFile]::Open($zipPath,[IO.Compression.ZipArchiveMode]::Create)
 try {
   foreach($key in ($files.Keys | Sort-Object)){
     $entry=$archive.CreateEntry($key,[IO.Compression.CompressionLevel]::Fastest)
     $src=[IO.File]::OpenRead($files[$key].source)
     try{$dst=$entry.Open();try{$src.CopyTo($dst)}finally{$dst.Dispose()}}finally{$src.Dispose()}
   }
 }finally{$archive.Dispose()}
 $archive=[IO.Compression.ZipFile]::OpenRead($zipPath)
 try {
   if($archive.Entries.Count -ne $files.Count){throw 'ZIP entry count mismatch.'}
   $sha=[Security.Cryptography.SHA256]::Create()
   try{
     foreach($entry in $archive.Entries){
       if(-not $files.ContainsKey($entry.FullName)){throw 'Unexpected ZIP entry.'}
       $rs=$entry.Open()
       try{$h=[BitConverter]::ToString($sha.ComputeHash($rs)).Replace('-','')}finally{$rs.Dispose()}
       if($h -ne $files[$entry.FullName].hash){throw "Source changed during backup: $($entry.FullName). Retry when edits settle."}
     }
   }finally{$sha.Dispose()}
 }finally{$archive.Dispose()}
 $entries=@(foreach($key in ($files.Keys | Sort-Object)){[ordered]@{name=$key;hash=$files[$key].hash;size=$files[$key].size}})
 $m=[ordered]@{date=$today;profile=$cfg.profile;baseline=(-not [bool]$previous);zipHash=(File-Hash $zipPath);files=$entries}
 Write-Text (Join-Path $part 'manifest.json') ($m|ConvertTo-Json -Depth 5)
 $lines=New-Object 'Collections.Generic.List[string]'
 $lines.Add("Project backup | $today")
 $lines.Add("Profile: $($cfg.profile)")
 $lines.Add("Verified archive: $dest\Project.zip ($($files.Count) files)")
 $lines.Add('')
 if(-not $previous){$lines.Add('First snapshot: baseline created. Future runs show changes against it.')}
 else{
   $lines.Add("Compared to $($previous.Name)")
   $lines.Add((($changes|Group-Object kind|Sort-Object Name|ForEach-Object {"$($_.Count) $($_.Name.ToLowerInvariant())"}) -join ', '))
   foreach($group in ($changes|Group-Object area|Sort-Object Count -Descending)){
     $lines.Add('')
     $lines.Add("$($group.Name) ($($group.Count))")
     foreach($ch in ($group.Group|Select-Object -First 8)){$lines.Add("  $($ch.kind): $($ch.name)")}
     if($group.Count -gt 8){$lines.Add('  More entries in changes.csv.')}
   }
 }
 $report=$lines -join [Environment]::NewLine
 Write-Text (Join-Path $part 'summary.txt') $report
 if($previous){$changes | Export-Csv -NoTypeInformation -Encoding UTF8 -LiteralPath (Join-Path $part 'changes.csv')}
 [IO.Directory]::Move($part,$dest)
 Latest-Text $report
 Write-Output "Verified backup: $($files.Count) files."
}catch{
 if($lock){try{Latest-Text "Backup failed: $($_.Exception.Message)"}catch{}}
 throw
}finally{if($lock){$lock.Dispose()}}

