// One stand-in player on a headless server that runs the world (ServerRunsWorld on, the default), in a copy of a real world.
// Measures the server's frames and how many objects around the player are still waiting to be made, in four parts:
//   still   standing in the largest base            loop    round that base at a sprint (7 m/s), 128 m across
//   walk    straight out from it at a sprint        jump    a portal hop every 15 s between the five largest bases
// Prints "WALK <part> ..." lines and "WALK DONE". It judges nothing: run it on two versions of the mod and compare.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx;
using UnityEngine;

[BepInPlugin("wubarrk.noodles.walktest", "WalkTest", "1.0.0")]
public class WalkTest : BaseUnityPlugin
{
    private const long Uid = 900000001L;
    private ZNetPeer _peer;
    private readonly List<double> _frames = new List<double>();
    private readonly List<int> _waiting = new List<int>();
    private readonly List<ZDO> _near = new List<ZDO>();
    private readonly Stopwatch _clock = new Stopwatch();
    private bool _on;
    private float _nextLook;

    private void Awake() => StartCoroutine(Run());

    private void Update()
    {
        double ms = _clock.Elapsed.TotalMilliseconds; _clock.Restart();
        if (!_on) return;
        _frames.Add(ms);
        if (Time.realtimeSinceStartup < _nextLook) return;
        _nextLook = Time.realtimeSinceStartup + 0.5f;
        _waiting.Add(Waiting());
    }

    // Objects within the player's own zone and its neighbours that the server has not made yet.
    private int Waiting()
    {
        _near.Clear();
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(_peer.m_refPos), new SimulationDistance(1, 0, false), _near);
        int n = 0;
        foreach (ZDO z in _near) if (!z.Created) n++;
        return n;
    }

    private void Begin() { _frames.Clear(); _waiting.Clear(); _on = true; }

    private void End(string part)
    {
        _on = false;
        var f = _frames.OrderBy(x => x).ToList(); var w = _waiting.OrderBy(x => x).ToList();
        Logger.LogMessage($"WALK {part}: {f.Count} frames, mean {f.Average():0.0} ms, 99th {f[(int)(f.Count * 0.99)]:0} ms, max {f.Last():0} ms, " +
            $"over 50: {f.Count(x => x > 50)}, over 100: {f.Count(x => x > 100)}; objects waiting: mean {w.Average():0}, median {w[w.Count / 2]}, most {w.Last()}, " +
            $"looks with none waiting {w.Count(x => x == 0)} of {w.Count}; instances {ZNetScene.instance.m_instances.Count}");
    }

    private IEnumerator Run()
    {
        while (ZNet.instance == null || ZDOMan.instance == null || ZNetScene.instance == null || ZoneSystem.instance == null ||
               !ZoneSystem.instance.LocationsGenerated) yield return new WaitForSeconds(1f);
        yield return new WaitForSeconds(20f);

        var built = new Dictionary<Vector2s, int>();
        foreach (ZDO z in ZDOMan.instance.m_objectsByID.Values)
            if (z.GetLong(ZDOVars.s_creator, 0L) != 0L) { Vector2s s = z.GetSector(); built.TryGetValue(s, out int n); built[s] = n + 1; }
        var bases = new List<Vector3>();
        foreach (var b in built.OrderByDescending(b => b.Value).ThenBy(b => b.Key.x).ThenBy(b => b.Key.y))
        {
            Vector3 p = ZoneSystem.GetZonePos(b.Key) + Vector3.up * 40f;
            if (p.y > 3000f || bases.Any(q => Vector3.Distance(p, q) < 400f)) continue;
            bases.Add(p);
            Logger.LogMessage($"WALK base {bases.Count}: {b.Value} built pieces in its middle zone");
            if (bases.Count == 5) break;
        }
        if (bases.Count == 0) { Logger.LogMessage("WALK NOT ASSESSED: no base in this world"); yield break; }

        Begin(); _on = false;
        _peer = new ZNetPeer(new StandInSocket("Steam_" + (76561190000000000L + Uid)), false)
        { m_uid = Uid, m_playerName = "Walker", m_refPos = bases[0], m_simulationDistance = ZNet.instance.GetSyncedSimulationDistance() };
        ZNet.instance.m_peers.Add(_peer); ZDOMan.instance.AddPeer(_peer); ZRoutedRpc.instance.AddPeer(_peer);

        if (Environment.GetEnvironmentVariable("WALK_MODE") == "hops") { yield return FullHops(bases); yield break; }
        Begin(); yield return new WaitForSeconds(60f); End("arrive (first 60 s in the largest base)");
        Begin(); yield return new WaitForSeconds(20f); End("still");

        Begin(); float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 60f)
        {
            float a = (Time.realtimeSinceStartup - t0) * 7f / 64f;
            _peer.m_refPos = bases[0] + new Vector3(Mathf.Sin(a) * 64f, 0f, (1f - Mathf.Cos(a)) * 64f);
            yield return null;
        }
        End("loop");

        Begin(); t0 = Time.realtimeSinceStartup;
        Vector3 inward = bases[0].x > 0f ? Vector3.left : Vector3.right;   // toward the middle of the map, so it stays on it
        while (Time.realtimeSinceStartup - t0 < 120f) { _peer.m_refPos = bases[0] + inward * ((Time.realtimeSinceStartup - t0) * 7f); yield return null; }
        End("walk");

        Begin();
        for (int i = 0; i < 6; i++)
        {
            _peer.m_refPos = bases[(i + 1) % bases.Count]; float at = Time.realtimeSinceStartup, full = -1f; yield return null; int most = Waiting();
            while (Time.realtimeSinceStartup - at < 15f) { if (full < 0f && Time.realtimeSinceStartup - at > 1f && Waiting() <= most / 10) full = Time.realtimeSinceStartup - at; yield return null; }
            Logger.LogMessage($"WALK hop {i + 1}: {most} objects to make, " + (full < 0f ? $"{Waiting()} still waiting after 15 s" : $"nine of ten made after {full:0.0} s"));
        }
        End("jump");
        Logger.LogMessage("WALK DONE");
    }

    // Where the long frames of a hop come from: every hop starts from a base that is completely made, however long that takes,
    // and each frame over 50 ms is printed with its time after the hop and how many objects were made and removed in it.
    private IEnumerator FullHops(List<Vector3> bases)
    {
        for (int hop = 0; hop <= 4; hop++)
        {
            float at = Time.realtimeSinceStartup;
            int before = ZNetScene.instance.m_instances.Count, over50 = 0, over100 = 0; double worst = 0;
            _peer.m_refPos = bases[hop % bases.Count];
            yield return null;
            var watch = Stopwatch.StartNew(); int last = before;
            while (Time.realtimeSinceStartup - at < 20f || (Waiting() > 60 && Time.realtimeSinceStartup - at < 150f))
            {
                yield return null;
                double ms = watch.Elapsed.TotalMilliseconds; watch.Restart(); int now = ZNetScene.instance.m_instances.Count;
                if (ms > 50) { over50++; Logger.LogMessage($"WALK hop {hop} long frame {ms:0} ms at {Time.realtimeSinceStartup - at:0.0} s, objects {last} -> {now}"); }
                if (ms > 100) over100++;
                worst = Math.Max(worst, ms); last = now;
            }
            Logger.LogMessage($"WALK hop {hop} from a base with {before} objects made: full after {Time.realtimeSinceStartup - at:0} s, over 50: {over50}, over 100: {over100}, worst {worst:0} ms, {Waiting()} waiting, instances {last}");
        }
        Logger.LogMessage("WALK DONE");
    }

    /// <summary>Swallows everything except the game's ping, which it answers at once.</summary>
    private sealed class StandInSocket : ISocket
    {
        private readonly string _host; private readonly Queue<ZPackage> _pongs = new Queue<ZPackage>();
        public StandInSocket(string host) { _host = host; }
        public void Send(ZPackage pkg)
        {
            var read = new ZPackage(pkg.GetArray());
            if (read.Size() != 5 || read.ReadInt() != 0 || !read.ReadBool()) return;
            var pong = new ZPackage(); pong.Write(0); pong.Write(false); pong.SetPos(0);
            _pongs.Enqueue(pong);
        }
        public ZPackage Recv() => _pongs.Count > 0 ? _pongs.Dequeue() : null;
        public bool GotNewData() => _pongs.Count > 0;
        public bool IsConnected() => true;
        public int GetSendQueueSize() => 0;
        public int GetCurrentSendRate() => 0;
        public bool IsHost() => false;
        public void Dispose() { }
        public void Close() { }
        public string GetEndPointString() => _host;
        public string GetHostName() => _host;
        public void GetAndResetStats(out int totalSent, out int totalRecv) { totalSent = 0; totalRecv = 0; }
        public void GetConnectionQuality(out float localQuality, out float remoteQuality, out int ping, out float outByteSec, out float inByteSec)
        { localQuality = remoteQuality = 1f; ping = 20; outByteSec = inByteSec = 0f; }
        public ISocket Accept() => null;
        public int GetHostPort() => 0;
        public bool Flush() => true;
        public void VersionMatch() { }
    }
}
