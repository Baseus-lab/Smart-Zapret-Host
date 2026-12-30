# Runs against the built exe. Does not touch the system hosts file or DNS settings.
$ErrorActionPreference = "Stop"
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path "bin-build\Smart-Zapret-Host.exe").Path)
$engine = $asm.GetType("SmartZapretHost.Engine", $true)
$flags = [Reflection.BindingFlags]"Public, NonPublic, Static"
function Call($name, [object[]]$a) { ,($engine.GetMethod($name, $flags).Invoke($null, $a)) }
function Check($ok, $what) { if (-not $ok) { throw "FAIL: $what" }; Write-Host "ok  $what" }

# Check appearance without instantiating the main window or writing real settings.
$uiTheme = $asm.GetType("SmartZapretHost.UiTheme", $true)
$loadTheme = $uiTheme.GetMethod("Load", $flags)
$loadTheme.Invoke($null, @("unknown", "unknown"))
$baseBrush = $uiTheme.GetField("BgBase", $flags).GetValue($null)
$accentBrush = $uiTheme.GetField("Accent", $flags).GetValue($null)
$themes = $uiTheme.GetField("Themes", $flags).GetValue($null)
$accents = $uiTheme.GetField("Accents", $flags).GetValue($null)
Check ($baseBrush.Color -eq $themes[0].Base -and $accentBrush.Color -eq $accents[0].Color) "unknown palette falls back to defaults"
$copy = $uiTheme.GetMethod("LiveCopy", $flags).Invoke($null, @($accentBrush))
foreach ($theme in $themes) {
    foreach ($accent in $accents) {
        $loadTheme.Invoke($null, @($theme.Id.ToLowerInvariant(), $accent.Id))
        if ($baseBrush.Color -ne $theme.Base -or $accentBrush.Color -ne $accent.Color -or $copy.Color -ne $accent.Color) {
            throw "FAIL: stale theme brushes for $($theme.Id) / $($accent.Id)"
        }
    }
}
Check ($themes.Count -ge 4 -and $accents.Count -ge 8) "live brushes follow every theme and accent"

# hosts
$start = [string]$engine.GetField("MarkerStart", $flags).GetValue($null)
$end = [string]$engine.GetField("MarkerEnd", $flags).GetValue($null)
$text = "1.1.1.1 mine`r`n$start`r`n2.2.2.2 managed`r`n$end`r`n3.3.3.3 after`r`n"
Check ((Call "RemoveManagedHostsBlock" @($text)) -eq "1.1.1.1 mine`r`n3.3.3.3 after`r`n") "managed block removed, user lines kept"
$threw = $false
try { Call "RemoveManagedHostsBlock" @("$start`r`n2.2.2.2 x") | Out-Null } catch { $threw = $true }
Check $threw "broken block is refused"
Check ((Call "ValidateUserHosts" @("# c`r`n1.2.3.4 example.com`r`ngarbage`r`nnot-ip example.org")).Count -eq 1) "invalid hosts lines skipped"

# versions and DNS packet parsing
Check ((Call "ParseVersion" @("v2.10.0")) -gt (Call "ParseVersion" @("v2.9.9"))) "2.10.0 is newer than 2.9.9"
Check ((Call "ParseVersion" @("junk")).ToString() -eq "0.0.0.0") "bad tag becomes 0.0.0.0"
$name = [byte[]](3,119,119,119,0,9)
Check ((Call "SkipDnsName" @($name, 0)) -eq 5) "plain DNS name skipped"
Check ((Call "SkipDnsName" @([byte[]](192,12,9), 0)) -eq 2) "compressed DNS name skipped"

# updater: real cmd script on temporary folders
function Put($path, $value) { New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null; Set-Content -LiteralPath $path $value }
function Run-Update($lock) {
    $root = Join-Path $env:TEMP ("szh test " + [guid]::NewGuid().ToString("N"))
    $ext = "$root\work\extracted"; $dst = "$root\app"
    Put "$ext\bin\a.txt" "new"; Put "$dst\bin\a.txt" "old"
    Put "$ext\bin\b_added.txt" "new"
    Put "$ext\bin\z (1).txt" "new"; Put "$dst\bin\z (1).txt" "old"
    if ($lock) { (Get-Item -LiteralPath "$dst\bin\z (1).txt").IsReadOnly = $true }
    $bat = Call "BuildUpdateScript" @($ext, $dst, "$root\work", 999999)
    # do not launch the app or notepad on CI
    $bat = ($bat -split "`r`n" | Where-Object { $_ -notlike 'start *' }) -join "`r`n"
    $cmd = "$root\work\apply_update.cmd"
    [IO.File]::WriteAllText($cmd, $bat, (New-Object Text.UTF8Encoding($false)))
    cmd.exe /c "`"$cmd`" >nul 2>&1"
    $dst
}

$dst = Run-Update $false
Check ((Get-Content "$dst\bin\a.txt") -eq "new" -and (Test-Path "$dst\bin\b_added.txt")) "update applied"
Check (-not (Test-Path "$dst\update_error.log")) "no error log after success"
$dst = Run-Update $true
Check ((Get-Content "$dst\bin\a.txt") -eq "old") "rollback restored changed file"
Check (-not (Test-Path "$dst\bin\b_added.txt")) "rollback removed added file"
Check (Test-Path "$dst\update_error.log") "rollback wrote error log"
exit 0
