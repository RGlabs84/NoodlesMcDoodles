using System;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using NoodlesMcDoodles.Transport;

namespace NoodlesMcDoodles.Core
{
    /// <summary>
    /// 1.1.1 (owner, 2026-12-23: "watching performance while on or add a fail safe"): the mod watches the server's own frame
    /// times and gives way when they go bad. Off by default, because the limits belong to one machine and its other mods.
    /// <para>
    /// It measures in windows (5 minutes) with players on. A window is bad when more frames than the limit for that many
    /// players took over SlowFrameMs, or when the mean is over MaxMeanFrameMs. Bad windows in a row (2) cost one step back,
    /// in this order, skipping what is already off: best ping off, one player per send tick, the whole mod off. Every step
    /// is written to the config file, so it is visible from outside and survives a restart, and logged on one line with the
    /// numbers that caused it. It never takes a step forward: only an admin does.
    /// </para>
    /// <para>
    /// It cannot tell whose fault a slow frame is. The window after each step is logged as well, so the effect of the step
    /// can be read. Frames during a world save are left out, and so are frames over IgnoreFrameMs: single stalls that long
    /// come from saves, dungeon resets and the like. A server where every frame is that bad still trips the mean.
    /// </para>
    /// </summary>
    internal static class PerformanceGuard
    {
        internal const string LogTag = "PERFORMANCE GUARD";
        private const double SaveQuietSeconds = 10.0;
        private const float StepHoldSeconds = 30f; // see AfterOutsideEdit

        private static ConfigEntry<bool> s_active;
        private static ConfigEntry<int> s_windowSeconds, s_slowFrameMs, s_ignoreFrameMs, s_max1, s_max2, s_max3, s_windowsInARow;
        private static ConfigEntry<float> s_maxMeanMs;

        private static readonly PerformanceWindow s_window = new PerformanceWindow();
        private static int s_badInARow;
        private static double s_quietMs;       // left of the pause after a world save started
        private static string s_reportAfter;   // set by a step: log the next full window whatever it says
        private static string s_lastStep;
        private static float s_lastStepAt;

        /// <summary>A world save started: its frames say nothing about this mod.</summary>
        internal static void NoteWorldSave() => s_quietMs = SaveQuietSeconds * 1000.0;

        /// <summary>Once per frame, right after <see cref="FrameTiming.Record"/>. Main thread.</summary>
        internal static void Tick()
        {
            if (s_active == null || !s_active.Value) { s_window.Reset(); s_badInARow = 0; s_reportAfter = null; return; }
            if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (!KillSwitch.Enabled && s_reportAfter == null) return; // the mod is off and its last window is reported

            double ms = FrameTiming.LastMs;
            if (ms <= 0) return;
            if (s_quietMs > 0) { s_quietMs -= ms; return; }

            int players = CountPlayers();
            if (players == 0) { s_window.Reset(); return; } // an empty server proves nothing; bad windows so far still count

            s_window.Add(ms, players, s_slowFrameMs.Value, s_ignoreFrameMs.Value);
            if (s_window.ElapsedMs < s_windowSeconds.Value * 1000.0) return;

            int limit = PerformanceWindow.LimitFor(s_window.MostPlayers, s_max1.Value, s_max2.Value, s_max3.Value);
            bool bad = s_window.IsBad(limit, s_maxMeanMs.Value);
            string numbers = $"{s_window.SlowFrames} frames over {s_slowFrameMs.Value} ms (limit {limit}), mean {s_window.MeanMs:0.0} ms " +
                $"(limit {s_maxMeanMs.Value:0.0}), {s_window.IgnoredFrames} left out over {s_ignoreFrameMs.Value} ms, " +
                $"{s_window.MostPlayers} player(s), {s_window.ElapsedMs / 1000.0:0} s";
            s_window.Reset();

            if (s_reportAfter != null)
            {
                NoodlesLog.Notice($"{LogTag}: the window after '{s_reportAfter}': {numbers}.");
                s_reportAfter = null;
                if (!KillSwitch.Enabled) return;
            }
            else NoodlesLog.Verbose($"{LogTag}: {(bad ? "BAD" : "good")} window: {numbers}.");

            s_badInARow = bad ? s_badInARow + 1 : 0;
            if (s_badInARow < s_windowsInARow.Value) return;
            int rows = s_badInARow;
            s_badInARow = 0;
            StepBack($"{rows} bad window(s) in a row, the last: {numbers}");
        }

        /// <summary>Players who are fully in. Kept apart so it can be patched.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int CountPlayers()
        {
            int players = 0;
            foreach (ZNetPeer peer in ZNet.instance.GetPeers()) if (peer != null && peer.IsReady()) players++;
            return players;
        }

        private static void StepBack(string why)
        {
            ConfigWatcher.LoadPendingNow(); // an edit waiting on disk counts first, and is not lost when the step is saved
            if (!s_active.Value || !KillSwitch.Enabled) return;

            string step;
            if (NoodlesConfig.BestPingOwnsSharedObjects.Value) step = "BestPingOwnsSharedObjects = false";
            else if (PeersPerTickModule.Q2.Active && PeersPerTickModule.Q2PeersPerTick.Value > 1) step = "Q2_PeersPerTick = 1";
            else step = "Enabled = false";

            // Logged before it is done: the line must exist even if applying it throws.
            NoodlesLog.Warning($"{LogTag} STEP BACK: {step}. {why}. It stays that way until an admin changes it.");
            s_reportAfter = step;
            s_lastStep = step;
            s_lastStepAt = UnityEngine.Time.realtimeSinceStartup;
            Apply(step);
        }

        /// <summary>
        /// After an outside edit was loaded. Somebody who pushes a whole config file prepared before the step would switch
        /// back on what was just switched off, without knowing. So for 30 s after a step it is put back; an edit made later
        /// is a decision, and stands.
        /// </summary>
        internal static void AfterOutsideEdit()
        {
            if (s_lastStep == null || UnityEngine.Time.realtimeSinceStartup - s_lastStepAt > StepHoldSeconds || StillInForce(s_lastStep)) return;
            NoodlesLog.Warning($"{LogTag}: kept '{s_lastStep}': a config edit within {StepHoldSeconds:0} s of it would have undone it. " +
                "Make the edit again to overrule the guard.");
            Apply(s_lastStep);
        }

        private static bool StillInForce(string step) =>
            step.StartsWith("Best", StringComparison.Ordinal) ? !NoodlesConfig.BestPingOwnsSharedObjects.Value
            : step.StartsWith("Q2", StringComparison.Ordinal) ? PeersPerTickModule.Q2PeersPerTick.Value <= 1
            : !NoodlesConfig.CoreEnabled.Value;

        private static void Apply(string step)
        {
            if (step.StartsWith("Best", StringComparison.Ordinal)) NoodlesConfig.BestPingOwnsSharedObjects.Value = false;
            else if (step.StartsWith("Q2", StringComparison.Ordinal)) PeersPerTickModule.Q2PeersPerTick.Value = 1;
            else KillSwitch.SetEnabled(false, "performance guard, see the line above", automatic: true);
        }

        [NoodlesModuleInit]
        internal static void Init()
        {
            const string S = "PerformanceGuard";
            ConfigFile cfg = NoodlesConfig.File;
            s_active = cfg.Bind(S, "Active", false,
                "Server only. On = the mod watches the server's frame times while players are on and gives way when they go bad: " +
                "first BestPingOwnsSharedObjects off, then Q2_PeersPerTick 1, then the whole mod off. Each step is logged with its " +
                "numbers and written to the config; it never turns anything back on. Measure your own server first and set the limits.");
            s_windowSeconds = cfg.Bind(S, "WindowSeconds", 300, new ConfigDescription("Length of one measuring window.",
                new AcceptableValueRange<int>(10, 1800)));
            s_windowsInARow = cfg.Bind(S, "WindowsInARow", 2, new ConfigDescription("Bad windows in a row before a step back.",
                new AcceptableValueRange<int>(1, 10)));
            s_slowFrameMs = cfg.Bind(S, "SlowFrameMs", 100, new ConfigDescription("A frame longer than this counts as slow.",
                new AcceptableValueRange<int>(40, 1000)));
            s_ignoreFrameMs = cfg.Bind(S, "IgnoreFrameMs", 250, new ConfigDescription("Frames longer than this are not counted as slow: " +
                "single stalls that long come from world saves, dungeon resets and the like. They still count in the mean.",
                new AcceptableValueRange<int>(50, 10000)));
            s_max1 = cfg.Bind(S, "MaxSlowFrames1Player", 20, new ConfigDescription("Slow frames allowed in a window with 1 player.",
                new AcceptableValueRange<int>(0, 10000)));
            s_max2 = cfg.Bind(S, "MaxSlowFrames2Players", 65, new ConfigDescription("Slow frames allowed in a window with 2 players.",
                new AcceptableValueRange<int>(0, 10000)));
            s_max3 = cfg.Bind(S, "MaxSlowFrames3PlusPlayers", 100, new ConfigDescription("Slow frames allowed in a window with 3 or more players.",
                new AcceptableValueRange<int>(0, 10000)));
            s_maxMeanMs = cfg.Bind(S, "MaxMeanFrameMs", 37f, new ConfigDescription("Mean frame time allowed in a window (ms). A healthy " +
                "dedicated server reads 33.3.", new AcceptableValueRange<float>(1f, 1000f)));
        }
    }

    /// <summary>One measuring window. Plain numbers, no game types, so tools/rules-test can check it.</summary>
    internal sealed class PerformanceWindow
    {
        public double ElapsedMs;
        public int Frames, SlowFrames, IgnoredFrames, MostPlayers;

        public double MeanMs => Frames == 0 ? 0 : ElapsedMs / Frames;

        public void Reset() { ElapsedMs = 0; Frames = SlowFrames = IgnoredFrames = MostPlayers = 0; }

        public void Add(double ms, int players, int slowMs, int ignoreMs)
        {
            ElapsedMs += ms;
            Frames++;
            if (players > MostPlayers) MostPlayers = players; // someone joining mid-window gets the roomier limit
            if (ms > ignoreMs) IgnoredFrames++;
            else if (ms > slowMs) SlowFrames++;
        }

        public static int LimitFor(int players, int one, int two, int threePlus) => players <= 1 ? one : players == 2 ? two : threePlus;

        public bool IsBad(int maxSlow, double maxMeanMs) => SlowFrames > maxSlow || MeanMs > maxMeanMs;
    }
}
