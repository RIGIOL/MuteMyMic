using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;

namespace MuteMyMic
{
    // AudioService with simulated microphones: what is muted, what the icon says, and what happens when things go wrong.
    static class AudioTests
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        // Results are collected and delivered later, like a busy UI thread would.
        class QueueContext : SynchronizationContext
        {
            readonly Queue<Action> q = new Queue<Action>();
            public override void Post(SendOrPostCallback d, object state) { lock (q) q.Enqueue(() => d(state)); }
            public void Pump()
            {
                while (true)
                {
                    Action a;
                    lock (q) { if (q.Count == 0) return; a = q.Dequeue(); }
                    a();
                }
            }
        }

        class Rig : IDisposable
        {
            readonly QueueContext ui = new QueueContext();
            public readonly AudioService A;
            public bool? Shown;                                      // what the tray icon shows
            public readonly List<string> Done = new List<string>();  // finished commands as result:state

            public Rig(params string[] excluded)
            {
                SynchronizationContext.SetSynchronizationContext(ui);
                A = new AudioService(excluded);
                A.StateChanged += m => Shown = m;
                A.CommandCompleted += (res, m, err) => Done.Add(res + ":" + (m ? "muted" : "live"));
            }

            // Waits until everything queued so far has run, then delivers the results.
            public void Settle() { A.ListMics(5000); ui.Pump(); }

            // Several of the regular safety re-checks (run.ps1 makes them run every 250 ms instead of 10 s).
            public void Rechecks() { Thread.Sleep(900); Settle(); }

            public void Do(MicAction a) { A.Do(a); }

            // The next pass of the worker finds a long gap, as after sleep that Windows did not announce.
            public void Slept() { typeof(AudioService).GetField("lastCheck", Private).SetValue(A, DateTime.UtcNow.AddMinutes(-5)); }

            public void Dispose() { A.Dispose(); }
        }

        static string LogText() { try { return File.ReadAllText(Log.FilePath); } catch (IOException) { return ""; } }
        static void ClearLog() { File.Delete(Log.FilePath); }

        public static void Run()
        {
            Commands(); Start(); Exceptions(); OutsideChanges(); Refusing(); LockScreen(); Sleep(); HungDriver(); ExitAndLog();
        }

        static void Commands()
        {
            T.Head("commands");
            FakeMic a = World.Mic("A"), b = World.Mic("B"); World.Reset(a, b);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Settle();
                T.Check("starts live", r.Shown == false && !a.Muted && !b.Muted);
                r.Do(MicAction.Toggle); r.Settle(); T.Check("toggle mutes every mic", r.Shown == true && a.Muted && b.Muted);
                r.Do(MicAction.Mute); r.Settle(); T.Check("mute twice stays muted", r.Shown == true && a.Muted);
                r.Do(MicAction.Unmute); r.Settle(); T.Check("unmute", r.Shown == false && !a.Muted && !b.Muted);
                r.Done.Clear(); r.Do(MicAction.Toggle); r.Do(MicAction.Toggle); r.Settle();
                T.Check("two quick presses end up live", !a.Muted && r.Shown == false);
                T.Check("two quick presses report muted, then live (the sounds)", string.Join(",", r.Done) == "Done:muted,Done:live", string.Join(",", r.Done));
            }
        }

        static void Start()
        {
            T.Head("start");
            FakeMic a = World.Mic("A", true), b = World.Mic("B", true); World.Reset(a);
            using (var r = new Rig()) { r.A.Initialize(true, false); r.Settle(); T.Check("with Windows: mic is switched on", !a.Muted && r.Shown == false); }

            a = World.Mic("A"); World.Reset(a);
            using (var r = new Rig()) { r.A.Initialize(false, true); r.Settle(); T.Check("by hand with 'start muted'", a.Muted && r.Shown == true); }

            a = World.Mic("A", true); World.Reset(a);
            using (var r = new Rig()) { r.A.Initialize(false, false); r.Settle(); T.Check("by hand: an already muted mic stays muted", a.Muted && r.Shown == true); }

            a = World.Mic("A"); b.Present = false; World.Reset(a, b);
            using (var r = new Rig()) { r.A.Initialize(true, false); r.Settle(); b.Present = true; r.Rechecks(); T.Check("with Windows: a late mic is switched on", !b.Muted); }

            a = World.Mic("A", true); World.Reset(a); World.ThrowRefresh = 3;
            using (var r = new Rig())
            {
                r.A.Initialize(true, false); r.Settle(); r.Rechecks(); r.Rechecks();
                T.Check("with Windows, before the audio service is up: mic still ends up on", !a.Muted && r.Shown != true);
                a.Muted = a.HwMuted = true; World.Notify(null); r.Settle();
                T.Check("...and muting it in Windows afterwards is respected", a.Muted && r.Shown == true);
            }
        }

        static void Exceptions()
        {
            T.Head("exceptions");
            FakeMic a = World.Mic("A"), b = World.Mic("B"); World.Reset(a, b);
            using (var r = new Rig("B"))
            {
                r.A.Initialize(false, false); r.Do(MicAction.Mute); r.Settle();
                T.Check("an exception is left alone", a.Muted && !b.Muted);
                r.A.SetExcluded(new[] { "A" }); r.Settle();
                T.Check("changing them while muted swaps the mics", !a.Muted && b.Muted && r.Shown == true);
                r.A.SetExcluded(new[] { "A", "B" }); r.Settle(); r.Rechecks();
                T.Check("everything excluded while muted: mics are on and the icon says so", !a.Muted && !b.Muted && r.Shown == false, "icon muted=" + r.Shown);
                r.Done.Clear(); r.Do(MicAction.Toggle); r.Settle();
                T.Check("a command then says that everything is excluded", r.Done.Count == 1 && r.Done[0] == "AllExcluded:live", string.Join(",", r.Done));
                r.A.MuteForLock(); r.Settle(); T.Check("locking with everything excluded changes nothing", r.Shown == false && !a.Muted);
            }
        }

        static void OutsideChanges()
        {
            T.Head("changes made outside the app");
            FakeMic a = World.Mic("A"), b = World.Mic("B"), c = World.Mic("C"); World.Reset(a, b);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Do(MicAction.Mute); r.Settle();
                a.Muted = a.HwMuted = false; World.Notify(null); r.Settle();
                T.Check("a mic switched on in Windows: the icon follows", r.Shown == false && !a.Muted);
                a.Muted = b.Muted = true; World.Notify(null); r.Settle();
                T.Check("everything muted in Windows: the icon follows", r.Shown == true);
                lock (World.Gate) World.Mics.Add(c);
                World.Notify(null); r.Settle();
                T.Check("a mic plugged in while muted is muted", c.Muted && r.Shown == true);
                b.Present = false; World.Notify("B"); r.Settle();
                b.Present = true; b.Muted = b.HwMuted = false; World.Notify(null); r.Settle();
                T.Check("a mic replugged while muted is muted again", b.Muted && r.Shown == true);
            }
        }

        static void Refusing()
        {
            T.Head("a mic that refuses");
            FakeMic a = World.Mic("A"), b = World.Mic("B"); b.FailSet = true; World.Reset(a, b); ClearLog();
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Do(MicAction.Mute); r.Settle();
                T.Check("reported as failed and live", r.Shown == false && r.Done[0] == "Failed:live", string.Join(",", r.Done));
                T.Check("written to the log", LogText().Contains("did not accept"));
                r.Do(MicAction.Unmute); r.Settle(); T.Check("unmute switches the other one back on", !a.Muted);
                ClearLog(); World.ThrowRefresh = 1; r.Do(MicAction.Mute); r.Settle();
                T.Check("audio service down during a command: written to the log", LogText().Contains("simulated:"));
            }
        }

        static void LockScreen()
        {
            T.Head("lock screen");
            FakeMic a = World.Mic("A"), b = World.Mic("B"); World.Reset(a, b);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.A.MuteForLock(); r.Settle();
                T.Check("lock mutes", a.Muted && b.Muted && r.Shown == true);
                r.A.UnmuteAfterLock(); r.A.Recheck(); r.Settle();
                T.Check("unlock switches back on", !a.Muted && !b.Muted && r.Shown == false);
                r.A.MuteForLock(); r.A.UnmuteAfterLock(); r.Settle();
                T.Check("fast lock and unlock ends live", !a.Muted && r.Shown == false);
                r.A.MuteForLock(); r.Do(MicAction.Unmute); r.Do(MicAction.Mute); r.A.UnmuteAfterLock(); r.Settle();
                T.Check("muted by hotkey while locked: stays muted", a.Muted && r.Shown == true);
                r.A.MuteForLock(); a.LiveBlips = b.LiveBlips = 0; r.A.UnmuteAfterLock(); r.A.Recheck(); r.Settle(); r.Rechecks();
                T.Check("muted by hand: stays muted, never live for a moment", a.Muted && r.Shown == true && a.LiveBlips + b.LiveBlips == 0, "switched on " + (a.LiveBlips + b.LiveBlips) + " time(s)");
                a.Muted = a.HwMuted = false; r.A.Recheck(); r.Settle();
                T.Check("a mute the driver dropped is restored on unlock", a.Muted && r.Shown == true);
            }

            a = World.Mic("A"); b = World.Mic("B"); b.FailSet = true; World.Reset(a, b); ClearLog();
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.A.MuteForLock(); r.Settle();
                T.Check("one mic refuses: written to the log", LogText().Contains("Lock screen"));
                b.FailSet = false; r.Rechecks(); T.Check("...and muted by the next re-check", b.Muted);
                r.A.UnmuteAfterLock(); r.Settle(); T.Check("...and unlock switches both back on", !a.Muted && !b.Muted && r.Shown == false);
                b.FailSet = true; r.A.MuteForLock(); r.A.UnmuteAfterLock(); r.Settle(); r.Rechecks();
                T.Check("one mic refuses for good: the other one is back on after unlock", !a.Muted && r.Shown == false);
            }

            a = World.Mic("A"); World.Reset(a);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Settle();
                World.ThrowRefresh = 1; r.A.MuteForLock(); r.Settle(); r.Rechecks();
                T.Check("audio service down while locking: muted as soon as it is back", a.Muted);
                World.ThrowRefresh = 1; r.A.UnmuteAfterLock(); r.Settle(); r.Rechecks();
                T.Check("audio service down while unlocking: on as soon as it is back", !a.Muted && r.Shown == false);
                World.ThrowRefresh = 2; r.A.MuteForLock(); r.A.UnmuteAfterLock(); r.Settle(); r.Rechecks();
                T.Check("down during both: the mic is not muted later by surprise", !a.Muted && r.Shown != true);
            }
        }

        static void Sleep()
        {
            T.Head("sleep");
            FakeMic a = World.Mic("A"); World.Reset(a);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Do(MicAction.Mute); r.Settle();
                a.HwMuted = false;   // the driver woke up live, Windows still says muted
                r.A.Reassert(); r.Settle(); T.Check("announced wake: the hardware is muted again", a.HwMuted && a.Muted);
                a.HwMuted = false; r.Slept(); r.Settle(); T.Check("silent wake: the hardware is muted again", a.HwMuted);
                a.HwMuted = false; World.ThrowRefresh = 2; r.Slept(); r.Settle(); r.Rechecks();
                T.Check("silent wake before the audio service is back: muted again once it is", a.HwMuted && r.Shown == true);
                a.LiveBlips = 0; r.Rechecks(); T.Check("...and then left in peace", a.LiveBlips == 0);
                a.FailSet = true; r.A.Reassert(); r.Settle(); a.FailSet = false; a.Muted = a.HwMuted = false; r.Rechecks();
                T.Check("re-muting failed: retried", a.Muted && r.Shown == true);
            }
        }

        static void HungDriver()
        {
            T.Head("hung driver");
            foreach (MicAction stuck in new[] { MicAction.Mute, MicAction.Unmute })
            {
                FakeMic a = World.Mic("A"); World.Reset(a); ClearLog();
                using (var r = new Rig())
                {
                    r.A.Initialize(false, false); r.Do(MicAction.Mute); r.Settle();
                    var gate = new ManualResetEvent(false);
                    World.Hang = gate;
                    r.Do(stuck);                        // hangs in the driver
                    Thread.Sleep(150);
                    r.Do(MicAction.Toggle);             // an impatient press waits behind it
                    T.Check("the hang is noticed", r.A.IsStuck(100));
                    r.A.Abandon();                      // the app starts a new worker instead
                    World.Hang = null;
                    using (var fresh = new Rig())
                    {
                        fresh.A.Initialize(false, true); fresh.Settle();
                        gate.Set();                     // the driver comes back
                        Thread.Sleep(300); fresh.Rechecks();
                        T.Check("the replaced worker touches nothing (stuck in " + stuck + ")", a.Muted && a.LiveBlips == 0 && fresh.Shown == true);
                        T.Check("...and drops the commands that waited behind it", !LogText().Contains("Toggle:"), LogText());
                        fresh.Do(MicAction.Unmute); fresh.Settle(); T.Check("the new one works", !a.Muted);
                    }
                }
            }
        }

        static void ExitAndLog()
        {
            T.Head("exit and log");
            FakeMic a = World.Mic("A"); World.Reset(a);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Do(MicAction.Mute); r.A.UnmuteAllAndWait(2000, true);
                T.Check("exit right after a key press leaves the mic on", !a.Muted);
            }
            a = World.Mic("A"); World.Reset(a);
            using (var r = new Rig())
            {
                r.A.Initialize(false, false); r.Settle(); ClearLog();
                World.ThrowRefresh = 3; r.Rechecks(); r.Rechecks();
                int n = LogText().Split(new[] { "simulated:" }, StringSplitOptions.None).Length - 1;
                T.Check("the same error is logged once", n == 1, n + " times");
                T.Check("the recovery is logged", LogText().Contains("works again"));
                r.Do(MicAction.Mute); r.Settle(); T.Check("works afterwards", a.Muted);
            }
        }
    }
}
