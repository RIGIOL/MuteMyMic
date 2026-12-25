using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace MuteMyMic
{
    // Simulated microphones behind the same interface as the real Endpoints class (src\AudioService.cs).
    // The tests never touch Windows audio, so they cannot mute or unmute anybody's real microphone.
    class FakeMic
    {
        public string Id, Name;
        public bool Muted;          // what Windows reports
        public bool HwMuted;        // what the hardware really does (a driver can wake up live)
        public bool Present = true;
        public bool FailSet;        // SetMute returns an error
        public int LiveBlips;       // times the app switched it on
    }

    static class World
    {
        public static readonly object Gate = new object();
        public static List<FakeMic> Mics = new List<FakeMic>();
        public static int ThrowRefresh;         // the next N reads fail (audio service not running)
        public static ManualResetEvent Hang;    // while set, reads wait for it (hung driver)
        public static Action<string> Notify;    // what Windows calls when something changes

        public static void Reset(params FakeMic[] mics)
        {
            lock (Gate) { Mics = new List<FakeMic>(mics); ThrowRefresh = 0; Hang = null; Notify = null; }
        }

        public static FakeMic Mic(string id, bool muted = false)
        {
            return new FakeMic { Id = id, Name = "Microphone (" + id + ")", Muted = muted, HwMuted = muted };
        }
    }

    sealed class Endpoints : IDisposable
    {
        readonly HashSet<string> known = new HashSet<string>();

        public Endpoints(Action<string> onChanged) { World.Notify = onChanged; }

        public Dictionary<string, bool> Refresh(ConcurrentDictionary<string, byte> goneIds)
        {
            var hang = World.Hang;
            if (hang != null) hang.WaitOne();
            lock (World.Gate)
            {
                if (World.ThrowRefresh > 0)
                {
                    World.ThrowRefresh--;
                    throw new InvalidOperationException("simulated: audio service is not running");
                }
                var states = new Dictionary<string, bool>();
                foreach (var m in World.Mics) if (m.Present) { states[m.Id] = m.Muted; known.Add(m.Id); }
                foreach (var id in new List<string>(known)) if (!states.ContainsKey(id)) { known.Remove(id); goneIds[id] = 0; }
                return states;
            }
        }

        public List<MicInfo> List(ConcurrentDictionary<string, byte> goneIds)
        {
            Refresh(goneIds);
            var list = new List<MicInfo>();
            lock (World.Gate)
                foreach (var m in World.Mics) if (m.Present) list.Add(new MicInfo { Id = m.Id, Name = m.Name });
            return list;
        }

        public bool SetMute(string id, bool mute)
        {
            lock (World.Gate)
                foreach (var m in World.Mics)
                {
                    if (m.Id != id || !m.Present) continue;
                    if (m.FailSet) return false;
                    if (m.Muted != mute)        // the same state again: Windows does nothing
                    {
                        m.HwMuted = mute;
                        if (!mute) m.LiveBlips++;
                    }
                    m.Muted = mute;
                    return true;
                }
            return false;
        }

        public void Dispose() { }
    }
}
