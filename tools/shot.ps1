param(
    [string]$Exe = 'E:\Project\MHW_Helper\dist\MHW_Helper.exe',
    [string]$AppArgs = '',
    [string]$Out = 'E:\Project\MHW_Helper\docs\shot.png',
    [int]$WaitMs = 6000,
    [int]$HoldMs = 2500,
    [int]$Width = 0,
    [int]$Height = 0,
    [switch]$KeepOpen
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class Shot32 {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
}
'@

$procArgs = @()
if ($AppArgs.Length -gt 0) { $procArgs = $AppArgs -split '\|\|' }

$p = if ($procArgs.Count -gt 0) {
    Start-Process -FilePath $Exe -ArgumentList $procArgs -PassThru
} else {
    Start-Process -FilePath $Exe -PassThru
}

# 等窗口出现
$hwnd = [IntPtr]::Zero
for ($i = 0; $i -lt ($WaitMs / 200); $i++) {
    Start-Sleep -Milliseconds 200
    $p.Refresh()
    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $hwnd = $p.MainWindowHandle; break }
}
if ($hwnd -eq [IntPtr]::Zero) { throw '窗口没出来' }

Start-Sleep -Milliseconds 900

if ($Width -gt 0 -and $Height -gt 0) {
    [Shot32]::MoveWindow($hwnd, 60, 40, $Width, $Height, $true) | Out-Null
    Start-Sleep -Milliseconds 1200
}

# 再给页面留出异步计算的时间（配装求解跑起来可能要几十秒，用 -HoldMs 指定）
Start-Sleep -Milliseconds $HoldMs

$r = New-Object Shot32+RECT
[Shot32]::GetWindowRect($hwnd, [ref]$r) | Out-Null
$w = $r.Right - $r.Left
$h = $r.Bottom - $r.Top
"窗口 $w x $h"

$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [Shot32]::PrintWindow($hwnd, $hdc, 2)
$g.ReleaseHdc($hdc)
$g.Dispose()
"PrintWindow = $ok"

$dir = Split-Path -Parent $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
"saved $Out"

if (-not $KeepOpen) {
    Start-Sleep -Milliseconds 200
    try { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } catch { }
}
