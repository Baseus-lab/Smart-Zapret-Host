<# :
@echo off
net session >nul 2>&1 || (echo Run as administrator & pause & exit /b 1)
set "APP=%~dp0"
set "SELF=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex (Get-Content -LiteralPath $env:SELF -Raw -Encoding UTF8)"
pause
exit /b
#>
$app = $env:APP
$bin = Join-Path $app 'bin'
Write-Host "Папка: $app"
if ($app -match '[^\x00-\x7F]') { Write-Host "ВНИМАНИЕ: в пути есть кириллица или спецсимволы" }
Get-Process winws, winws2, goodbyedpi -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "УЖЕ ЗАПУЩЕН: $($_.Name), PID $($_.Id)" }
$p = @(Get-ChildItem -LiteralPath (Join-Path $app 'profiles') -Filter *.txt)
for ($i = 0; $i -lt $p.Count; $i++) { Write-Host ("{0}. {1}" -f ($i + 1), $p[$i].BaseName) }
$n = [int](Read-Host "Номер профиля, который не запускается")
$a = (Get-Content -LiteralPath $p[$n - 1].FullName -Raw -Encoding UTF8).Trim()
$a = [regex]::Replace($a, '"?(%LISTS%|%LUA%)[\\/]?([^\s"]+)"?', {
    param($m)
    $dir = 'lists'; if ($m.Groups[1].Value -eq '%LUA%') { $dir = 'lua' }
    $file = Join-Path (Join-Path $app $dir) $m.Groups[2].Value
    if (-not (Test-Path -LiteralPath $file)) { Write-Host "НЕТ ФАЙЛА: $file" }
    '"' + $file + '"'
})
$info = New-Object Diagnostics.ProcessStartInfo
$info.FileName = Join-Path $bin 'winws2.exe'
$info.Arguments = $a
$info.WorkingDirectory = $bin
$info.UseShellExecute = $false
Write-Host "----- вывод winws2 -----"
$proc = [Diagnostics.Process]::Start($info)
if ($proc.WaitForExit(5000)) { Write-Host "----- завершился, код $($proc.ExitCode) -----" }
else { $proc.Kill(); Write-Host "----- работал 5 секунд без ошибок, остановлен -----" }
