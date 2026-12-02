# Tests Claude Buddy for Windows on a real Windows machine (GitHub Actions runs this):
#   pwsh windows/tests/test.ps1 -Exe dist/ClaudeBuddy.exe -Out shots
# Uses a throwaway Claude folder (CLAUDE_CONFIG_DIR), never the real ~/.claude.
param([Parameter(Mandatory)] [string] $Exe, [Parameter(Mandatory)] [string] $Out)
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("cb-" + [guid]::NewGuid())
$env:CLAUDE_CONFIG_DIR = Join-Path $tmp 'claude'
New-Item -ItemType Directory -Force $env:CLAUDE_CONFIG_DIR | Out-Null
$bar = Join-Path $env:CLAUDE_CONFIG_DIR 'claudebar'
$failures = @()
function Check($ok, $what) { if ($ok) { Write-Host "PASS  $what" } else { Write-Host "FAIL  $what"; $script:failures += $what } }

# Runs ClaudeBuddy.exe like Claude Code does: JSON on stdin, waits for it to finish.
function Invoke-Buddy([string[]] $argv, [string] $json) {
    $in = Join-Path $tmp 'stdin.json'
    Set-Content -Path $in -Value $json -NoNewline -Encoding utf8NoBOM
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $Exe -ArgumentList $argv -RedirectStandardInput $in -NoNewWindow -Wait -PassThru
    $sw.Stop()
    return @{ Code = $p.ExitCode; Ms = $sw.ElapsedMilliseconds }
}

# --- Hook -------------------------------------------------------------------------------------------
$repo = (Resolve-Path "$PSScriptRoot/../..").Path   # a git checkout: the hook should find its branch
$hookJson = @{ session_id = 'test-1'; tool_name = 'Bash'; hook_event_name = 'PreToolUse'; cwd = $repo
               transcript_path = (Join-Path $tmp 't.jsonl') } | ConvertTo-Json -Compress
$r = Invoke-Buddy @('--hook', 'working') $hookJson
$state = Get-Content (Join-Path $bar 'sessions/test-1') -Raw
Check ($r.Code -eq 0 -and $state -match '^working \d+ \d+ \d+ Bash') "hook writes the working state ($($state.Trim()))"
Write-Host "      hook took $($r.Ms) ms (first run)"
$r2 = Invoke-Buddy @('--hook', 'working') $hookJson
Write-Host "      hook took $($r2.Ms) ms (second run)"
Check ($r2.Ms -lt 1500) "hook is quick enough ($($r2.Ms) ms)"
$meta = Get-Content (Join-Path $bar 'meta/test-1')
$branch = (git -C $repo rev-parse --abbrev-ref HEAD).Trim()
Check ($meta[4] -eq (Split-Path $repo -Leaf) -and $meta[5] -eq $branch) "hook records project and branch ($($meta[4]) / $($meta[5]), git says $branch)"

$push = @{ session_id = 'test-1'; tool_name = 'Bash'; hook_event_name = 'PostToolUse'; tool_input = @{ command = 'git push origin main' } } | ConvertTo-Json -Compress
Invoke-Buddy @('--hook', 'working') $push | Out-Null
Check ((Get-Content (Join-Path $bar 'events/test-1') -Raw) -match '^push \d+') 'hook notes a git push for the celebration'

Invoke-Buddy @('--hook', 'done') '{"session_id":"test-1"}' | Out-Null
Check ((Get-Content (Join-Path $bar 'sessions/test-1') -Raw) -match '^done ') 'hook writes the done state'
Invoke-Buddy @('--hook', 'end') '{"session_id":"test-1"}' | Out-Null
Check (-not (Test-Path (Join-Path $bar 'sessions/test-1'))) 'hook clears the session when it ends'
$r = Invoke-Buddy @('--hook', 'working') 'not json at all'
Check ($r.Code -eq 0) 'hook never fails, even on bad input'

# --- Status line -----------------------------------------------------------------------------------
$sl = '{"session_id":"test-2","rate_limits":{"five_hour":{"used_percentage":12}}}'
Invoke-Buddy @('--statusline') $sl | Out-Null
Check ((Get-Content (Join-Path $bar 'status/test-2.json') -Raw) -eq $sl) 'status line saves what Claude Code sends'

# --- Connecting to Claude Code (settings.json) ------------------------------------------------------
$settings = Join-Path $env:CLAUDE_CONFIG_DIR 'settings.json'
Set-Content $settings -Encoding utf8NoBOM -Value '{
  "model": "opus",
  "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "echo mine" } ] } ] }
}'
Invoke-Buddy @('--connect') '' | Out-Null
$s = Get-Content $settings -Raw | ConvertFrom-Json
$stopCmds = @($s.hooks.Stop | ForEach-Object { $_.hooks.command })
Check ($s.model -eq 'opus') 'connect keeps your other settings'
Check (($stopCmds -contains 'echo mine') -and ($stopCmds | Where-Object { $_ -match 'ClaudeBuddy.* --hook done' })) "connect keeps your hooks and adds its own ($($stopCmds -join ' | '))"
Check ($s.statusLine.command -match 'ClaudeBuddy.* --statusline') 'connect adds the status line'
Check (Test-Path "$settings.claudebar-backup") 'connect saves a backup first'
Invoke-Buddy @('--connect') '' | Out-Null
$s = Get-Content $settings -Raw | ConvertFrom-Json
Check (@($s.hooks.Stop).Count -eq 2) 'connecting twice adds nothing twice'
Invoke-Buddy @('--disconnect') '' | Out-Null
$s = Get-Content $settings -Raw | ConvertFrom-Json
$all = (Get-Content $settings -Raw)
Check (($all -notmatch 'ClaudeBuddy') -and (@($s.hooks.Stop).Count -eq 1) -and $s.model -eq 'opus') 'disconnect removes only its own hooks'

# --- Pictures of the pill, rendered by the app --------------------------------------------------------
$p = Start-Process -FilePath $Exe -ArgumentList @('--snapshot', (Join-Path $Out 'render')) -Wait -PassThru
$renders = @(Get-ChildItem (Join-Path $Out 'render') -Filter *.png -ErrorAction SilentlyContinue)
Check ($p.ExitCode -eq 0 -and $renders.Count -eq 6) "renders the pill states ($($renders.Count) pictures)"

# --- The real app on the desktop ------------------------------------------------------------------------
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Shot([string] $name) {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $bmp.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
# A session that's been running a command for two minutes.
New-Item -ItemType Directory -Force (Join-Path $bar 'sessions') | Out-Null
$now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
Set-Content (Join-Path $bar 'sessions/live') "working $now $($now - 125) $now Bash" -NoNewline
foreach ($case in @(@{ name = 'desktop-closed'; argv = @('--no-setup', '--always') },
                    @{ name = 'desktop-open'; argv = @('--no-setup', '--always', '--expanded') },
                    @{ name = 'desktop-top-open'; argv = @('--no-setup', '--always', '--expanded', '--dock', 'top') })) {
    $app = Start-Process -FilePath $Exe -ArgumentList $case.argv -PassThru
    Start-Sleep -Seconds 5
    Shot $case.name
    Check (-not $app.HasExited) "app keeps running ($($case.name))"
    if (-not $app.HasExited) { Stop-Process -Id $app.Id -Force }
    Start-Sleep -Seconds 1
}

Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
if ($failures.Count) { Write-Host "`n$($failures.Count) check(s) failed"; exit 1 }
Write-Host "`nAll checks passed"
