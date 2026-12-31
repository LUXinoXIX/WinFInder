# Spustí skúšobné servery SFTP, FTP, FTPS a WebDAV (tools/remote-test-server.py) a počká, kým začnú počúvať. Heslo aj meno: skuska.
# Použitie: tools\start-test-server.cmd <priečinok> [prvý port]. Potrebuje: pip install asyncssh pyftpdlib pyopenssl wsgidav cheroot
param([Parameter(Mandatory)][string]$Folder, [int]$Port = 42022)
$ErrorActionPreference = 'Stop'
$log = Join-Path ([IO.Path]::GetTempPath()) "finder-server-$PID.log"
$server = Join-Path $PSScriptRoot 'remote-test-server.py'
$process = Start-Process python -ArgumentList "`"$server`"", "`"$Folder`"", $Port -RedirectStandardOutput $log -RedirectStandardError "$log.err" -WindowStyle Hidden -PassThru
for ($i = 0; $i -lt 60; $i++) {
    if ($process.HasExited) { break }
    if ((Test-Path $log) -and (Get-Item $log).Length -gt 0) { Get-Content $log; return }
    Start-Sleep -Milliseconds 500
}
Get-Content "$log.err"
throw 'Skúšobný server sa nespustil.'
