param(
  [Parameter(Mandatory=$true)][string]$Plan,
  [Parameter(Mandatory=$true)][string]$Exe,
  [string]$Mode = '--drag'
)
$ErrorActionPreference = 'Stop'
# A long automatic painting run should not abort because the pointer drifted or
# another window briefly took focus; the runner keeps Photoshop in front itself.
if (-not $env:DSH_PAINT_ALLOW_MOUSE) { $env:DSH_PAINT_ALLOW_MOUSE = '1' }
if (-not $env:DSH_PAINT_ALLOW_FOCUS_LOSS) { $env:DSH_PAINT_ALLOW_FOCUS_LOSS = '1' }
Add-Type @'
using System; using System.Runtime.InteropServices; public class DshWinPaint {
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int n);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
'@
$out = [System.IO.Path]::ChangeExtension($Plan, '.out.txt')
$err = [System.IO.Path]::ChangeExtension($Plan, '.err.txt')
Remove-Item $out, $err -ErrorAction SilentlyContinue
$p = Start-Process -FilePath $Exe -ArgumentList @($Plan, $Mode) -PassThru -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err
$start = Get-Date
$h = [IntPtr]::Zero
while (-not $p.HasExited) {
  try {
    $proc = Get-Process Photoshop -ErrorAction Stop | Where-Object { -not $_.HasExited -and $_.MainWindowHandle -ne [IntPtr]::Zero } | Select-Object -First 1
    if ($proc) { $h = $proc.MainWindowHandle }
  } catch {}
  if ($h -ne [IntPtr]::Zero) {
    if ([DshWinPaint]::GetForegroundWindow() -ne $h) {
      # A background process cannot raise another window while the user's app owns
      # the foreground lock; a synthetic Alt tap releases that lock for us.
      [DshWinPaint]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero)
      [DshWinPaint]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
      [DshWinPaint]::ShowWindow($h, 3) | Out-Null
      [DshWinPaint]::BringWindowToTop($h) | Out-Null
      [DshWinPaint]::SetForegroundWindow($h) | Out-Null
    }
  }
  Start-Sleep -Milliseconds 120
}
$elapsed = (Get-Date) - $start
[Console]::Out.WriteLine("exit=$($p.ExitCode) elapsed=$elapsed")
if (Test-Path $out) { [Console]::Out.Write((Get-Content $out -Raw -Encoding UTF8)) }
if (Test-Path $err) { [Console]::Error.Write((Get-Content $err -Raw -Encoding UTF8)) }
exit $p.ExitCode
