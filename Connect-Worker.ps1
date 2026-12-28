param([string]$CodexHome = "$env:USERPROFILE\.codex", [string]$Account = 'PC 2 Codex', [string]$Model = '', [string]$CodexBinary, [switch]$InstallRuntime)
$ErrorActionPreference = 'Stop'
$pairing = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'pairing.json') -Raw | ConvertFrom-Json
$env:NODE_EXTRA_CA_CERTS = Join-Path $PSScriptRoot 'hub.pem'
$env:SWARM_HOME = Join-Path $env:LOCALAPPDATA 'Swarm\remote'
$runtime = Get-Command node -ErrorAction Stop
Get-Command git -ErrorAction Stop | Out-Null
if ($InstallRuntime) {
    $runtimeHome = Join-Path $env:LOCALAPPDATA 'Swarm\runtime'
    npm.cmd install --prefix $runtimeHome --no-audit --no-fund --ignore-scripts @openai/codex@0.181.0-alpha.19
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $architecture = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
    $target = if ($architecture -eq 'arm64') { 'aarch64' } else { 'x86_64' }
    $CodexBinary = Join-Path $runtimeHome "node_modules\@openai\codex-win32-$architecture\vendor\$target-pc-windows-msvc\bin\codex.exe"
}
if (!$CodexBinary) { $CodexBinary = (Get-Command codex -ErrorAction Stop).Source }
$modelArgs = @()
if ($Model) { $modelArgs = @('--model',$Model) }
& $runtime.Source (Join-Path $PSScriptRoot 'cli.mjs') worker --id $pairing.id --url $pairing.url --key-file (Join-Path $PSScriptRoot 'worker.key') --account $Account --codex-home $CodexHome --codex $CodexBinary @modelArgs --viewer-port 4383
exit $LASTEXITCODE
