# Builds and runs the tests (test.bat calls this). Takes about half a minute.
#   -All          print every check, not only the failed ones
#   -Only audio   run one group: audio, windows or app
#
# Safe to run while the app is in use: the sources are copied to tests\_out with a few changes, so that
#   - the microphones are simulated (FakeEndpoints.cs), real ones are never touched
#   - settings.ini and error.log are written to tests\_out, the autostart entry is never written
#   - windows open on a separate, invisible Windows desktop
param([switch]$All, [ValidateSet('audio', 'windows', 'app')][string]$Only)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $PSScriptRoot '_out'
$copy = Join-Path $out 'src'
New-Item -ItemType Directory -Force $copy | Out-Null
Get-ChildItem $copy -Filter *.cs | Remove-Item

# A replacement that no longer matches must stop the run: otherwise a test could reach the real microphone or settings.
function Edit-Source([string]$text, [string]$old, [string]$new, [string]$file) {
  if (-not $text.Contains($old)) { throw "tests\run.ps1: '$old' not found in $file" }
  $text.Replace($old, $new)
}
$appData = 'Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)'
foreach ($f in Get-ChildItem (Join-Path $root 'src') -Filter *.cs) {
  $t = [IO.File]::ReadAllText($f.FullName)
  switch ($f.Name) {
    'AudioService.cs' {
      $t = Edit-Source $t 'SafetyCheckMs = 10000' 'SafetyCheckMs = 250' $f.Name
      $i = $t.IndexOf('    // Core Audio objects for the capture devices.')
      if ($i -lt 0) { throw 'tests\run.ps1: start of the Endpoints class not found in AudioService.cs' }
      $t = $t.Substring(0, $i) + '}'
    }
    'Settings.cs' {
      $t = Edit-Source $t $appData 'TestPaths.Data' $f.Name
      $t = Edit-Source $t 'Software\Microsoft\Windows\CurrentVersion\Run' 'Software\MuteMyMicTestDoesNotExist' $f.Name
    }
    'SettingsForm.cs' { $t = Edit-Source $t 'if (all.Length < 2) return 0;' 'if (all != null) return TestScreen.Monitor;' $f.Name }
    'Log.cs' { $t = Edit-Source $t $appData 'TestPaths.Data' $f.Name }
    'TrayApp.cs' { $t = Edit-Source $t 'Autostart.Set(form.AutostartResult);' 'AutostartLog.Last = form.AutostartResult;' $f.Name }
  }
  if ($t.Contains('SpecialFolder.')) { throw "tests\run.ps1: $($f.Name) uses a real user folder" }
  [IO.File]::WriteAllText((Join-Path $copy $f.Name), $t)
}

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $out 'Tests.exe'
& $csc /nologo /codepage:65001 /target:exe "/out:$exe" /main:MuteMyMic.Tests "/win32manifest:$root\src\app.manifest" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll "$copy\*.cs" "$PSScriptRoot\*.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }

Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class HiddenDesktop
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO { public int cb; public string r1, desktop, title; public int x, y, w, h, cw, ch, fill, flags; public short show, r2; public IntPtr r3, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }
    [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr desktop, EnumProc f, IntPtr l);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    static IntPtr desktop;
    static string name;

    public static int Start(string command, string dir)
    {
        if (desktop == IntPtr.Zero)
        {
            name = "MuteMyMicTests_" + System.Diagnostics.Process.GetCurrentProcess().Id;
            desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);   // GENERIC_ALL
            if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        }
        var si = new STARTUPINFO(); si.cb = Marshal.SizeOf(typeof(STARTUPINFO)); si.desktop = "WinSta0\\" + name;
        PROCESS_INFORMATION pi;
        if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0x08000000 /* no console window */, IntPtr.Zero, dir, ref si, out pi))
            throw new System.ComponentModel.Win32Exception();
        CloseHandle(pi.process); CloseHandle(pi.thread);
        return pi.pid;
    }

    // Titles of the visible windows of these processes, on the user's screen or on the hidden desktop.
    public static string[] Windows(int[] pids, bool userScreen)
    {
        var titles = new List<string>();
        EnumProc f = (h, l) =>
        {
            int pid; GetWindowThreadProcessId(h, out pid);
            if (Array.IndexOf(pids, pid) < 0 || !IsWindowVisible(h)) return true;
            var t = new StringBuilder(200); GetWindowText(h, t, 200); titles.Add("'" + t + "'");
            return true;
        };
        if (userScreen) EnumWindows(f, IntPtr.Zero); else EnumDesktopWindows(desktop, f, IntPtr.Zero);
        return titles.ToArray();
    }
}
'@

$groups = @(if ($Only) { $Only } else { 'audio', 'windows', 'app' })
$watch = [Diagnostics.Stopwatch]::StartNew()
$procs = @(foreach ($g in $groups) {
  $p = Get-Process -Id ([HiddenDesktop]::Start("`"$exe`" $g", $out))
  $null = $p.Handle    # keeps the exit code readable
  $p
})
$ids = [int[]]$procs.Id
$seen = 0
while (($procs | Where-Object { -not $_.HasExited }) -and $watch.Elapsed.TotalSeconds -lt 120) {
  if ([HiddenDesktop]::Windows($ids, $true).Count) { $seen++ }
  Start-Sleep -Milliseconds 200
}
$failed = $false
for ($i = 0; $i -lt $groups.Count; $i++) {
  if (-not $procs[$i].HasExited) {
    "TIME LIMIT in '$($groups[$i])', open windows: " + ([HiddenDesktop]::Windows(@($procs[$i].Id), $false) -join ' ')
    $procs[$i].Kill(); $failed = $true
  } elseif ($procs[$i].ExitCode -ne 0) { $failed = $true }
  $lines = Get-Content (Join-Path $out "$($groups[$i]).txt") -Encoding UTF8
  if ($All) { $lines } else { $lines | Where-Object { $_ -match '^  FAIL|failed$' } }
}
if ($seen) { "A test window was seen on the user's screen $seen time(s)"; $failed = $true }
"$(if ($failed) { 'TESTS FAILED' } else { 'All tests passed' }), $([int]$watch.Elapsed.TotalSeconds) s"
exit [int]$failed
