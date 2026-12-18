$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'server\Monitor.Host\bin\Release\net10.0-windows10.0.19041.0\Monitor.Host.exe'
Get-Process -Name Monitor.Host -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $exe } | ForEach-Object {
        $server = $_
        $signal = $null
        if ([System.Threading.EventWaitHandle]::TryOpenExisting("Local\HardwareMonitor.Exit.$($server.Id)", [ref]$signal)) {
            try { [void]$signal.Set() } finally { $signal.Dispose() }
            if (-not $server.WaitForExit(8000)) { throw 'O servidor nao respondeu. Feche pelo icone na bandeja.' }
        } else {
            # Compatibility with the original console host.
            Stop-Process -InputObject $server
            [void]$server.WaitForExit(5000)
        }
    }
& adb -d reverse --remove localabstract:hardwaremonitor.v1
if ($LASTEXITCODE -ne 0) { Write-Warning 'Servidor parado. Nao foi possivel remover o tunel USB.' }
