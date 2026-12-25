using System;
using System.IO;
using System.Windows.Forms;

namespace MuteMyMic
{
    // Entry point: Tests.exe audio | windows | app. Results go to <group>.txt next to the exe.
    static class Tests
    {
        [STAThread]
        static int Main(string[] args)
        {
            string group = args.Length > 0 ? args[0] : "";
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            TestPaths.Data = Path.Combine(dir, "data-" + group);
            Directory.CreateDirectory(Path.Combine(TestPaths.Data, "MuteMyMic"));
            foreach (var f in Directory.GetFiles(Path.Combine(TestPaths.Data, "MuteMyMic"))) File.Delete(f);

            using (T.Out = new StreamWriter(Path.Combine(dir, group + ".txt")))
            {
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (s, e) => T.Check("no unexpected error", false, e.Exception.ToString());
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    if (group == "audio") AudioTests.Run();
                    else if (group == "windows") UiTests.RunWindows();
                    else if (group == "app") UiTests.RunApp();
                    else T.Check("known test group", false, group);
                }
                catch (Exception ex) { T.Check("test run finished", false, ex.ToString()); }
                T.Line(group.ToUpperInvariant() + ": " + T.Ok + " ok, " + T.Bad + " failed");
            }
            return T.Bad == 0 ? 0 : 1;
        }
    }

    static class T
    {
        public static int Ok, Bad;
        public static StreamWriter Out;
        public static void Line(string s) { Out.WriteLine(s); Out.Flush(); }
        public static void Head(string s) { Line("== " + s); }
        public static void Check(string name, bool ok, string detail = null)
        {
            if (ok) Ok++; else Bad++;
            Line((ok ? "  ok    " : "  FAIL  ") + name + (!ok && detail != null ? "   -> " + detail : ""));
        }
    }

    // run.ps1 points the copied sources at these instead of %APPDATA% and the autostart entry.
    static class TestPaths { public static string Data; }
    static class AutostartLog { public static bool? Last; }
    static class TestScreen { public static int Monitor; }   // number of the chosen monitor, 0 = only one
}
