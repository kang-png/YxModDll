param(
  [Parameter(Mandatory=$true)][string]$GameDirectory,
  [string]$IconPath = "$PSScriptRoot/../../distribution/x64/Human.ico"
)
$ErrorActionPreference = 'Stop'
$gameExe = [IO.Path]::GetFullPath((Join-Path $GameDirectory 'Human.exe'))
$gameInstances = @(Get-Process Human -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $gameExe -and $_.MainWindowHandle -ne 0 })
if ($gameInstances.Count -ne 1) { throw 'Expected one running Human.exe window in the requested directory.' }
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class GameWindowIcons {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr LoadImageW(IntPtr instance, string name, uint type, int width, int height, uint flags);
  [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
  [DllImport("user32.dll")] static extern IntPtr GetClassLongPtrW(IntPtr hwnd, int index);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint message, IntPtr kind, IntPtr param, uint flags, uint timeout, out IntPtr result);
  public static IntPtr Get(IntPtr window, int kind) {
    IntPtr handle;
    if (SendMessageTimeoutW(window, 0x7f, (IntPtr)kind, IntPtr.Zero, 2, 2000, out handle) == IntPtr.Zero)
      throw new Exception("Game window did not answer WM_GETICON.");
    if (handle == IntPtr.Zero) handle = GetClassLongPtrW(window, kind == 1 ? -14 : -34);
    if (handle == IntPtr.Zero) throw new Exception("Missing window/class icon.");
    return handle;
  }
}
'@
$result = [ordered]@{
  process_id = $gameInstances[0].Id
  window_title = $gameInstances[0].MainWindowTitle
}
foreach ($kind in @(1, 0)) {
  $handle = [GameWindowIcons]::Get($gameInstances[0].MainWindowHandle, $kind)
  $actual = [Drawing.Icon]::FromHandle($handle).ToBitmap()
  $expectedHandle = [GameWindowIcons]::LoadImageW([IntPtr]::Zero, [IO.Path]::GetFullPath($IconPath), 1, $actual.Width, $actual.Height, 0x10)
  if ($expectedHandle -eq [IntPtr]::Zero) { throw 'Unable to load original game icon.' }
  $expected = [Drawing.Icon]::FromHandle($expectedHandle).ToBitmap()
  try {
    if ($actual.Size -ne $expected.Size) { throw 'Icon dimensions differ.' }
    for ($y = 0; $y -lt $actual.Height; $y++) {
      for ($x = 0; $x -lt $actual.Width; $x++) {
        if ($actual.GetPixel($x,$y).ToArgb() -ne $expected.GetPixel($x,$y).ToArgb()) {
          throw "Window icon pixels differ from Steam original (kind=$kind, $x,$y)."
        }
      }
    }
    $key = if ($kind -eq 1) { 'large_icon' } else { 'small_icon' }
    $result[$key] = "$($actual.Width)x$($actual.Height)"
  } finally { $actual.Dispose(); $expected.Dispose(); [void][GameWindowIcons]::DestroyIcon($expectedHandle) }
}
$result['matches_steam_original'] = $true
$result | ConvertTo-Json | Tee-Object -FilePath "$PSScriptRoot/../../artifacts/x64/window-icon-check.json"
