// Two stand-in players on a real, empty, headless server (Autotester Standard v2.3 section 5, the server's stand-in, without a
// client: best ping is decided by the server alone, from two connections). Each stand-in is a real ZNetPeer on a socket that
// answers the game's own pings after a set delay, so the mod measures a real round trip. All creatures start as Far's.
//   Far  150 ms, stands in the middle of a zone          Near  30 ms, stands one zone to the east
// Best ping must hand Near the calm creatures both of them simulate, and nothing else.
// Prints "TWOPLAYER PASS|FAIL <check>" and at the end "TWOPLAYER DONE n of m". What it cannot show: a creature really walking on
// a real player's machine after a hand-over.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

[BepInPlugin("wubarrk.noodles.twoplayertest", "TwoPlayerTest", "1.0.0")]
public class TwoPlayerTest : BaseUnityPlugin
{
    private const long Far = 900000001L, Near = 900000002L;
    private const int MaxPerPass = 16;
    private int _passed, _run;

    private void Check(string what, bool ok, string detail = "")
    {
        _run++; if (ok) _passed++;
        Logger.LogMessage($"TWOPLAYER {(ok ? "PASS" : "FAIL")} {what}{(detail == "" ? "" : ": " + detail)}");
    }

    private void Awake() => StartCoroutine(Run());

    private IEnumerator Run()
    {
        while (ZNet.instance == null || ZDOMan.instance == null || ZNetScene.instance == null || ZoneSystem.instance == null ||
               !ZoneSystem.instance.LocationsGenerated) yield return new WaitForSeconds(1f);
        yield return new WaitForSeconds(5f);

        Vector3 middle = ZoneSystem.GetZonePos(new Vector2s(12, 12)) + Vector3.up * 40f;
        AddPlayer(Far, "Far", middle, 0.150f);
        AddPlayer(Near, "Near", middle + new Vector3(64f, 0f, 0f), 0.030f);
        int reach = ZNet.instance.GetSyncedSimulationDistance().NearSimulationDistance;
        Logger.LogMessage($"TWOPLAYER two stand-in players are on (near simulation distance {reach})");

        Vector3 shared = middle + new Vector3(20f, 0f, 5f);
        ZDO calm = Make("Boar", shared), alert = Make("Boar", shared), target = Make("Boar", shared), follow = Make("Wolf", shared),
            ridden = Make("Lox", shared), tree = Make("Beech1", shared), wall = Make("woodwall", shared), chest = Make("piece_chest_wood", shared),
            avatar = Make("Player", shared), edge = Make("Boar", middle + new Vector3(-40f, 0f, 5f));
        alert.Set(ZDOVars.s_alert, true);
        target.Set(ZDOVars.s_haveTargetHash, true);
        follow.Set(ZDOVars.s_follow, "Far");
        ridden.Set(ZDOVars.s_user, 5L);
        var herd = new List<ZDO>();
        for (int i = 0; i < 40; i++) herd.Add(Make("Deer", shared + new Vector3(i % 8, 0f, i / 8)));

        // Sanity of the scene itself: a check below means nothing if these do not hold.
        Check("scene: everything starts as Far's", herd.Concat(new[] { calm, alert, target, follow, ridden, tree, wall, chest, avatar, edge }).All(z => z.GetOwner() == Far));
        Check("scene: the edge boar is in Far's area and not in Near's",
            ZNetScene.InActiveArea(edge.GetPosition(), middle) && !ZNetScene.InActiveArea(edge.GetPosition(), middle + new Vector3(64f, 0f, 0f)));
        var seen = new List<ZDO>();
        ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(middle + new Vector3(64f, 0f, 0f)),
            new SimulationDistance(reach, 0, ZNet.instance.GetSyncedSimulationDistance().IsClassic), seen);
        bool edgeSeen = seen.Contains(edge);

        float start = Time.realtimeSinceStartup, first = -1f, all = -1f;
        int before = 0, mostAtOnce = 0;
        while (Time.realtimeSinceStartup - start < 45f)
        {
            int now = herd.Count(z => z.GetOwner() == Near) + (calm.GetOwner() == Near ? 1 : 0);
            mostAtOnce = Math.Max(mostAtOnce, now - before);
            if (now > 0 && first < 0f) first = Time.realtimeSinceStartup - start;
            if (now == herd.Count + 1 && all < 0f) all = Time.realtimeSinceStartup - start;
            before = now;
            yield return null;
        }

        Check("a calm creature goes to the better ping", calm.GetOwner() == Near, $"first after {first:0.0} s");
        Check("not before the 5 s wait", first >= 5f, $"{first:0.0} s");
        Check("the whole herd follows", all > 0f, $"41 of 41 after {all:0.0} s");
        Check($"never more than {MaxPerPass} at once", mostAtOnce > 0 && mostAtOnce <= MaxPerPass, $"{mostAtOnce}");
        Check("handed over once, not back and forth", calm.OwnerRevision - _made[calm] == 1 && herd.All(z => z.OwnerRevision - _made[z] == 1),
            $"calm {calm.OwnerRevision - _made[calm]}, herd most {herd.Max(z => z.OwnerRevision - _made[z])}");
        Stays("an alerted creature", alert); Stays("a creature with a target", target); Stays("a creature following someone", follow);
        Stays("a creature being ridden", ridden); Stays("a tree", tree); Stays("a wall", wall); Stays("a chest", chest); Stays("a player's own body", avatar);
        if (edgeSeen) Stays("a creature outside Near's own area", edge);
        else Logger.LogMessage("TWOPLAYER NOT ASSESSED the edge of the area: Near's zones do not reach that far here");
        Logger.LogMessage($"TWOPLAYER DONE {_passed} of {_run}");
    }

    private void Stays(string what, ZDO z) =>
        Check(what + " stays", z.GetOwner() == Far && z.OwnerRevision == _made[z], $"owner {(z.GetOwner() == Far ? "Far" : z.GetOwner() == Near ? "Near" : z.GetOwner().ToString())}, {z.OwnerRevision - _made[z]} change(s)");

    private readonly Dictionary<ZDO, int> _made = new Dictionary<ZDO, int>();

    private ZDO Make(string prefab, Vector3 pos)
    {
        int hash = prefab.GetStableHashCode();
        if (ZNetScene.instance.GetPrefab(hash) == null) Check("scene: prefab " + prefab + " exists", false);
        ZDO z = ZDOMan.instance.CreateNewZDO(pos, hash);
        z.Persistent = true;
        z.SetPrefab(hash);
        z.SetOwner(Far);
        _made[z] = z.OwnerRevision;
        return z;
    }

    private static void AddPlayer(long uid, string name, Vector3 pos, float pingSeconds)
    {
        var peer = new ZNetPeer(new StandInSocket("Steam_" + (76561190000000000L + uid), pingSeconds), false)
        {
            m_uid = uid, m_playerName = name, m_refPos = pos, m_simulationDistance = ZNet.instance.GetSyncedSimulationDistance()
        };
        ZNet.instance.m_peers.Add(peer);
        ZDOMan.instance.AddPeer(peer);
        ZRoutedRpc.instance.AddPeer(peer);
    }

    /// <summary>Swallows everything except the game's ping, which it answers after the delay.</summary>
    private sealed class StandInSocket : ISocket
    {
        private readonly string _host; private readonly float _delay;
        private readonly Queue<(float due, ZPackage pong)> _pongs = new Queue<(float, ZPackage)>();
        public StandInSocket(string host, float delay) { _host = host; _delay = delay; }

        public void Send(ZPackage pkg)
        {
            var read = new ZPackage(pkg.GetArray());
            if (read.Size() != 5 || read.ReadInt() != 0 || !read.ReadBool()) return;
            var pong = new ZPackage(); pong.Write(0); pong.Write(false); pong.SetPos(0);
            _pongs.Enqueue((Time.realtimeSinceStartup + _delay, pong));
        }
        public ZPackage Recv() => _pongs.Count > 0 && _pongs.Peek().due <= Time.realtimeSinceStartup ? _pongs.Dequeue().pong : null;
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
        { localQuality = remoteQuality = 1f; ping = (int)(_delay * 1000f); outByteSec = inByteSec = 0f; }
        public ISocket Accept() => null;
        public int GetHostPort() => 0;
        public bool Flush() => true;
        public void VersionMatch() { }
    }
}
