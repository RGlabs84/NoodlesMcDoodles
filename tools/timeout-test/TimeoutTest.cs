// TimeoutTest (NoodlesMcDoodles 1.1.3), on a throwaway headless CROSSPLAY server: the game asks its listening socket every frame whether
// somebody waits. The mod must put its timeouts back when somebody was let in, when a setting changes and when it is switched on again,
// and must do nothing in all the other frames. Prints "T4TEST PASS|FAIL <check>" and "T4TEST DONE n of m".
// Not shown here: a real player joining. The join is a bare socket object on a queue of its own, handed out by the game's real Accept.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("wubarrk.noodles.timeouttest", "TimeoutTest", "1.0.0")]
public class TimeoutTest : BaseUnityPlugin
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private int _passed, _run; private static int _polls;
    private static Assembly _mod; private static object _counter; private static PropertyInfo _value;

    private void Check(string what, bool ok, string detail = "")
    {
        _run++; if (ok) _passed++;
        Logger.LogMessage($"T4TEST {(ok ? "PASS" : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}");
    }
    private void Awake() => StartCoroutine(Run());
    private static void CountPoll() => _polls++;
    private static T Setting<T>(string type, string field) where T : class => (T)_mod.GetType("NoodlesMcDoodles." + type, true).GetField(field, Any).GetValue(null);
    private static long Resets() => Convert.ToInt64(_value.GetValue(_counter));
    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.001f;
    private static string Now() => $"ping {ZRpc.m_pingInterval:0.0#} s, timeout {ZRpc.m_timeout:0} s";
    private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

    private IEnumerator Run()
    {
        while (ZNet.instance == null || ZDOMan.instance == null || ZoneSystem.instance == null || !ZoneSystem.instance.LocationsGenerated) yield return new WaitForSeconds(1f);
        yield return new WaitForSeconds(5f);
        _mod = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "NoodlesMcDoodles");
        _counter = _mod.GetType("NoodlesMcDoodles.Core.Telemetry", true).GetMethod("GetCounter", Any).Invoke(null, new object[] { "transport_t4_reasserted" });
        _value = _counter.GetType().GetProperty("Value", Any);
        new Harmony("timeouttest").Patch(AccessTools.Method(typeof(ZPlayFabSocket), "Accept"), prefix: new HarmonyMethod(typeof(TimeoutTest), nameof(CountPoll)));
        var ping = Setting<ConfigEntry<float>>("Transport.TransportLeverConfig", "T4_PingIntervalSec");
        var core = (ConfigEntry<bool>)_mod.GetTypes().First(t => t.Name == "NoodlesConfig").GetField("CoreEnabled", Any).GetValue(null);
        ConfigEntry<bool> t4 = null;
        foreach (var d in Chainloader()) if (d.Definition.Key.Contains("Transport.T4.Active") && d is ConfigEntry<bool> b) t4 = b;

        Check("the scene: a crossplay server with a PlayFab listening socket", ZNet.m_onlineBackend == OnlineBackendType.PlayFab && ZNet.instance.m_hostSocket is ZPlayFabSocket);
        Check("after the start: vanilla's 90 s for crossplay, the mod's ping interval", Near(ZRpc.m_timeout, 90f) && Near(ZRpc.m_pingInterval, ping.Value), Now());

        long r0 = Resets(); _polls = 0; float t0 = Time.realtimeSinceStartup; ZRpc.m_timeout = 77f;
        while (Time.realtimeSinceStartup - t0 < 10f) yield return null;
        Check("the game asks every frame", _polls > 200, $"{_polls} times in 10 s");
        Check("nobody waiting: nothing is reset", Resets() == r0 && Near(ZRpc.m_timeout, 77f), $"{Resets() - r0} resets; {Now()}");

        var door = (ZPlayFabSocket)FormatterServices.GetUninitializedObject(typeof(ZPlayFabSocket)); GC.SuppressFinalize(door);
        var guest = (ZPlayFabSocket)FormatterServices.GetUninitializedObject(typeof(ZPlayFabSocket)); GC.SuppressFinalize(guest);
        var queue = new Queue<ZPlayFabSocket>(); typeof(ZPlayFabSocket).GetField("m_backlog", Any).SetValue(door, queue);
        door.Accept(); door.Accept();   // first call compiles
        long m0 = GC.GetTotalMemory(false); int c0 = GC.CollectionCount(0); var clock = Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) door.Accept();
        clock.Stop(); long made = GC.GetTotalMemory(false) - m0; bool clean = GC.CollectionCount(0) == c0;
        Check("1000 empty asks cost under 2 ms and 64 KB", clock.Elapsed.TotalMilliseconds < 2 && clean && made < 65536, $"{clock.Elapsed.TotalMilliseconds:0.00} ms, {made / 1024} KB{(clean ? "" : " (a collection ran in it)")}");

        ZRpc.m_pingInterval = 7f; ZRpc.m_timeout = 77f; queue.Enqueue(guest); r0 = Resets();
        bool handed = ReferenceEquals(door.Accept(), guest);
        Check("somebody let in: put back at once, once", handed && Resets() == r0 + 1 && Near(ZRpc.m_pingInterval, ping.Value) && Near(ZRpc.m_timeout, 90f), Now());

        float was = ping.Value; ping.Value = 0.5f; yield return Frames(5);
        Check("a live edit of the ping interval counts", Near(ZRpc.m_pingInterval, 0.5f), Now());
        core.Value = false; yield return Frames(5);
        Check("mod off: vanilla's 1 s and 90 s", Near(ZRpc.m_pingInterval, 1f) && Near(ZRpc.m_timeout, 90f), Now());
        yield return Frames(30);
        Check("and it stays off", Near(ZRpc.m_pingInterval, 1f), Now());
        core.Value = true; yield return Frames(5);
        Check("mod on again: its values are back", Near(ZRpc.m_pingInterval, 0.5f) && Near(ZRpc.m_timeout, 90f), Now());
        if (t4 == null) Check("the T4 switch was found", false);
        else
        {
            t4.Value = false; yield return Frames(5); bool off = Near(ZRpc.m_pingInterval, 1f); string a = Now();
            t4.Value = true; yield return Frames(5);
            Check("T4 off and on again", off && Near(ZRpc.m_pingInterval, 0.5f), $"off {a}; on {Now()}");
        }
        ping.Value = was; yield return Frames(5);
        Check("the old setting is back", Near(ZRpc.m_pingInterval, was), Now());
        Logger.LogMessage($"T4TEST DONE {_passed} of {_run}");
    }

    /// <summary>Every setting of the mod, in whichever of its two files.</summary>
    private static IEnumerable<ConfigEntryBase> Chainloader()
    {
        var files = new HashSet<ConfigFile>();
        foreach (Type t in _mod.GetTypes()) foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            if (typeof(ConfigEntryBase).IsAssignableFrom(f.FieldType) && f.GetValue(null) is ConfigEntryBase e) files.Add(e.ConfigFile);
        return files.SelectMany(f => f.Keys.Select(k => f[k]));
    }
}
