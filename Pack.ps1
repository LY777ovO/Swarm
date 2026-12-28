# PowerShell 7. Build from an explicit allowlist in a fresh directory, never from live settings.
$ErrorActionPreference='Stop'
$shared=@(
 'README.md','README.en.md','README.zh-CN.md','docs/macos.md','docs/media/logo.png','docs/media/logo.svg','docs/media/accounts-en.gif','docs/media/dispatch-en.gif','package.json','cli.mjs','Connect-Worker.ps1','Connect-Codex.ps1',
 'demo/sample.mjs','demo/verify.mjs','demo/seed/package.json','demo/seed/server.mjs','demo/seed/public/index.html',
 'public/index.html','public/style.css','public/board.js','skills/swarm-handoff/SKILL.md','skills/swarm/SKILL.md',
 'desktop/icons/LICENSE','docs/setup.md','docs/verification.md','docs/media/accounts.gif','docs/media/dispatch.gif'
 'docs/release-notes.md','docs/media/usage-benchmark-en.png','docs/media/usage-benchmark-zh.png','docs/media/pairing.gif','docs/media/pairing-en.gif'
 'docs/media/benchmark-card-en.png','docs/media/benchmark-card-zh.png','docs/media/two-pc-en.gif','docs/media/two-pc-zh.gif','docs/media/two-accounts-en.gif','docs/media/two-accounts-zh.gif','docs/media/team-tree-zh.gif','docs/media/team-tree-en.gif','docs/media/quota-zh.png','docs/media/quota-en.png'
)
$shared+=('api-worker chat clients codex hub install-codex manager mcp pairing state util worker workspaces'.Split(' ')|ForEach-Object{"lib/$_.mjs"})
$src=$shared+@('mac/Swarm.c','mac/app.js','mac/style.css','mac/index.html','mac/server.mjs','mac/pack.py','test/mac.test.mjs','test/identity.test.mjs','Pack.ps1','.gitignore','desktop/Build.cmd','desktop/Swarm.ico','desktop/prepare_font.py','test/MotionPreview.cs')
$src+=@('docs/media/swarm-launch-30s.mp4','docs/media/swarm-launch-poster.png')
$src+=('Appearance Board Compose Dashboard Dispatch FolderPicker Glass Hive Meadow Palette Profiles Program Providers Route Runtime Shell Studio Workspace'.Split(' ')|ForEach-Object{"desktop/$_.cs"})
$src+=('antigravity-color claude-color codex-color cursor deepseek-color openai trae-color'.Split(' ')|ForEach-Object{"desktop/icons/$_.png"})
$src+=('demo-media desktop.test latency pairing.test providers.test state.test transport.test workspaces.test'.Split(' ')|ForEach-Object{"test/$_.mjs"})
$out=Join-Path $PSScriptRoot ('dist/preview-'+(Get-Date -Format yyyyMMdd-HHmmss))
$source=Join-Path $out 'MergeBees'
$win=Join-Path $out 'MergeBees-Windows'
function Copy-ReleaseFiles($from,$to,$files){
 foreach($name in $files){
  $path=Join-Path $from $name
  $item=Get-Item -Force -LiteralPath $path
  if($item.LinkType){throw "Link rejected $name"}
  $target=Join-Path $to $name
  [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
  [IO.File]::Copy($item.FullName,$target,$false)
 }
}
function New-ReleaseZip($folder,$name,$files){
 $zip=Join-Path $out ($name+'.zip')
 [IO.Compression.ZipFile]::CreateFromDirectory($folder,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
 $archive=[IO.Compression.ZipFile]::OpenRead($zip)
 try{
   $diff=Compare-Object @($files) @($archive.Entries | ForEach-Object {$_.FullName.Replace('\','/')})
   if($diff){throw "Incorrect archive contents $name"}
   foreach($entry in $archive.Entries){
     $stream=$entry.Open()
     try{$digest=(Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash}
     finally{$stream.Dispose()}
     if($digest -ne (Get-FileHash -LiteralPath (Join-Path $folder $entry.FullName)).Hash){throw "File mismatch $($entry.FullName)"}
   }
 }finally{$archive.Dispose()}
 ((Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLower()+'  '+$name+'.zip')|Add-Content -Encoding ascii -LiteralPath (Join-Path $out 'SHA256SUMS.txt')
}
if(Test-Path -LiteralPath $out){throw 'Output folder exists'}
Copy-ReleaseFiles $PSScriptRoot $source $src
Copy-ReleaseFiles $source $win $shared
New-ReleaseZip $source 'MergeBees-GitHub' $src
Push-Location -LiteralPath $source
try{
 & .\desktop\Build.cmd '..\MergeBees-Windows\MergeBees.exe'
 if($LASTEXITCODE){throw 'Desktop build failed'}
 & npm.cmd test
 if($LASTEXITCODE){throw 'Tests failed'}
}finally{Pop-Location}
New-ReleaseZip $win 'MergeBees-Windows-x64' ($shared+@('MergeBees.exe'))
& python (Join-Path $PSScriptRoot 'mac/pack.py') $out
if($LASTEXITCODE){throw 'macOS packaging failed'}
$mac='MergeBees-macOS-Universal.zip'
((Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $out $mac)).Hash.ToLower()+'  '+$mac)|Add-Content -Encoding ascii -LiteralPath (Join-Path $out 'SHA256SUMS.txt')
# Latest-download URLs resolve by asset filename, including the pre-rename names.
foreach ($filename in 'Windows-x64.zip','macOS-Universal.zip','GitHub.zip') {
 $legacy='Swarm-'+$filename
 Copy-Item -LiteralPath (Join-Path $out ('MergeBees-'+$filename)) -Destination (Join-Path $out $legacy)
 ((Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $out $legacy)).Hash.ToLower()+'  '+$legacy)|Add-Content -Encoding ascii -LiteralPath (Join-Path $out 'SHA256SUMS.txt')
}
Write-Output $out
