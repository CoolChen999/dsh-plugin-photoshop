param([Parameter(Mandatory=$true)][string]$ScriptPath)
$ErrorActionPreference = 'Stop'
try {
  [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
  $OutputEncoding = [System.Text.Encoding]::UTF8
  $ps = New-Object -ComObject Photoshop.Application
  $result = $ps.DoJavaScriptFile($ScriptPath)
  if ($null -ne $result) { [Console]::Out.Write([string]$result) }
  exit 0
} catch {
  [Console]::Error.Write($_.Exception.Message)
  exit 1
}
