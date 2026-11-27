using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MuteMyMic
{
    static class Program
    {
        // Added to the "Start with Windows" entry so the app knows it was started at sign-in.
        public const string AutostartArg = "--autostart";

        // Per user and per session: another user's copy (fast user switching) never blocks this one,
        // and the user's SID in the name makes it harder for an unrelated program to take it first.
        static string InstanceName()
        {
            string sid;
            try { sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; }
            catch { sid = Environment.UserName; }
            return @"Local\MuteMyMic_SingleInstance_" + sid;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetDefaultDllDirectories(uint flags);
        const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800;

        [STAThread]
        static void Main(string[] args)
        {
            // DLLs loaded from now on (by .NET or Windows on our behalf) come from System32 only,
            // never from the folder the exe sits in (Downloads may hold anything).
            try { SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32); }
            catch (EntryPointNotFoundException) { }   // Windows 7 without KB2533623
            // An unexpected error must not kill a tray app that may be holding the mic muted:
            // log it and keep running instead of showing the .NET crash dialog.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Log.Write(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write(e.ExceptionObject as Exception);

            bool autostarted = false;
            MicAction? command = null;
            foreach (string a in args)
            {
                string arg = a.Trim().ToLowerInvariant();
                if (arg == AutostartArg) autostarted = true;
                foreach (var info in ActionInfo.All)
                    if (arg == info.CliArg) command = info.Action;
            }

            var settings = Settings.Load();
            Theme.Mode = settings.ThemeMode;
            Theme.Refresh();
            L.Set(settings.Language == "" ? L.SystemLanguage() : settings.Language);

            bool createdNew;
            using (var mutex = new Mutex(true, InstanceName(), out createdNew))
            {
                if (!createdNew)
                {
                    // Already running: pass the command on, or explain where the app is.
                    if (command.HasValue) HotkeyManager.SendToRunningInstance(command.Value, 5000); // it may still be starting
                    else if (!autostarted)
                        MessageBox.Show(L.Get("already_running"), "Mute my Mic", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                bool firstRun = settings.Language == "";
                if (firstRun)
                {
                    using (var form = new FirstRunForm())
                    {
                        form.ShowDialog();
                        settings.Language = form.Language;
                        try
                        {
                            settings.Save();
                            if (form.Autostart) Autostart.Set(true);
                        }
                        catch (Exception ex) { Log.Write(ex); }
                    }
                    L.Set(settings.Language);
                }

                // AudioService posts its results through this context.
                if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                    SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                Application.Run(new TrayApp(settings, firstRun, autostarted, command));
            }
        }
    }
}
