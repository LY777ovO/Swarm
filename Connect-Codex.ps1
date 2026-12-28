param([ValidatePattern('^[a-zA-Z0-9-]+$')][string]$Profile = 'B')
$ErrorActionPreference = 'Stop'
$env:CODEX_HOME = Join-Path $env:LOCALAPPDATA "Swarm\codex-$Profile"
New-Item -ItemType Directory -Path $env:CODEX_HOME -Force | Out-Null
codex login
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
codex login status
