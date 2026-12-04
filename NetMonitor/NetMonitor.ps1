# Startet den Netzwerk-Monitor. Der C#-Code wird beim Start kompiliert,
# daher funktioniert das auch mit aktivem Smart App Control.
$ErrorActionPreference = 'Stop'
$refs = 'System.Windows.Forms', 'System.Drawing', 'System.Windows.Forms.DataVisualization'
Add-Type -AssemblyName $refs
try {
    Add-Type -TypeDefinition ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'NetMonitor.cs'))) `
        -ReferencedAssemblies $refs -WarningAction SilentlyContinue
    [NetMonitor.Program]::Main()
} catch {
    [System.Windows.Forms.MessageBox]::Show("Netzwerk-Monitor konnte nicht gestartet werden:`n`n$($_.Exception.Message)",
        'Netzwerk-Monitor', 'OK', 'Error') | Out-Null
}
