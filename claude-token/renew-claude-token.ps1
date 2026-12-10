# Keeps Claude Code's sign-in fresh so PhoneBox can keep reading the Claude quota.
# Does nothing while the access token is still valid. Once it is about to expire, runs
# "claude -p /usage", which asks for usage numbers only (no model request, no quota used).
# This script reads the expiry time only and never writes the credentials file itself.
param([switch]$Force)   # run the command even if the token is still valid (for testing)

$cred = Join-Path $env:USERPROFILE '.claude\.credentials.json'
$claude = Join-Path $env:USERPROFILE '.local\bin\claude.exe'   # the native installer's location
if (-not (Test-Path -LiteralPath $claude)) {                    # otherwise whatever is on PATH (npm and others)
    $claude = (Get-Command claude -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
}
$log = Join-Path $PSScriptRoot 'renew-claude-token.log'

function Get-TokenExpiry {
    $ms = (Get-Content -LiteralPath $cred -Raw | ConvertFrom-Json).claudeAiOauth.expiresAt
    if (-not $ms) { throw 'no expiry time in the credentials file' }
    [DateTimeOffset]::FromUnixTimeMilliseconds($ms).LocalDateTime
}

function Write-Log([string]$text) {
    Add-Content -LiteralPath $log -Encoding utf8 -Value ('{0:yyyy-MM-dd HH:mm:ss}  {1}' -f (Get-Date), $text)
}

try {
    if (-not $claude) { throw 'Claude Code was not found' }
    $before = Get-TokenExpiry
    if (-not $Force -and ($before - (Get-Date)).TotalMinutes -gt 3) { exit 0 }

    # Variables set by a running Claude session would make the CLI use another sign-in.
    foreach ($v in @(Get-ChildItem env: | Where-Object Name -match '^(CLAUDE|ANTHROPIC)')) {
        Remove-Item -LiteralPath "env:$($v.Name)" -ErrorAction SilentlyContinue
    }
    Set-Location -LiteralPath $env:TEMP
    $out = $null | & $claude -p /usage --output-format json --safe-mode --no-session-persistence --strict-mcp-config
    $r = ($out -join "`n") | ConvertFrom-Json
    $after = Get-TokenExpiry
    Write-Log ("ran: error={0} turns={1} expiry {2:MM-dd HH:mm} -> {3:MM-dd HH:mm}" -f $r.is_error, $r.num_turns, $before, $after)
}
catch {
    Write-Log "failed: $($_.Exception.Message)"
    exit 1
}
