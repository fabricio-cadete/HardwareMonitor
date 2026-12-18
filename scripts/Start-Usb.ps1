[CmdletBinding()]
param([switch]$Install, [switch]$StartWithWindows)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'server\Monitor.Host'
$exe = Join-Path $project 'bin\Release\net10.0-windows10.0.19041.0\Monitor.Host.exe'
$apk = Join-Path $root 'android\app\build\outputs\apk\debug\app-debug.apk'

function Invoke-UsbAdb {
    & adb -d @args
    if ($LASTEXITCODE -ne 0) { throw 'Falha no ADB. Conecte um unico tablet por USB e autorize a depuracao.' }
}

Invoke-UsbAdb get-state
if ($Install) {
    Push-Location (Join-Path $root 'android')
    try {
        & .\gradlew.bat :app:assembleDebug
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o APK.' }
    } finally { Pop-Location }
    Invoke-UsbAdb install -r $apk
}

$running = Get-Process -Name Monitor.Host -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
if (-not $running) {
    & dotnet build $project -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o servidor.' }
}
Invoke-UsbAdb reverse localabstract:hardwaremonitor.v1 tcp:47821
if ($running) {
    Write-Host "Servidor ativo (PID $($running.Id)). Veja o PIN na bandeja do Windows."
    if ($StartWithWindows) { Write-Host 'Confira Iniciar com o Windows no menu da bandeja.' }
} else {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $exe
    $info.Arguments = '--print-pin'
    if ($StartWithWindows) { $info.Arguments += ' --enable-startup' }
    $info.WorkingDirectory = $project
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $server = [System.Diagnostics.Process]::Start($info)
    $line = $server.StandardOutput.ReadLine()
    if (-not $line) { throw 'Servidor nao iniciou. Verifique a porta 47821.' }
    Write-Host "$line | PID $($server.Id)"
    $server.Dispose()
}
Invoke-UsbAdb shell am start -n br.com.hardwaremonitor/.MainActivity
