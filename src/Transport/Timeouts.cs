using System;
using HarmonyLib;
using NoodlesMcDoodles.Core;

namespace NoodlesMcDoodles.Transport
{
    /// <summary>
    /// Hook 3 (T4) — <c>ZRpc.m_pingInterval</c>/<c>m_timeout</c> reassertion (docs/design/01 Hook 3). Both are
    /// process-wide <c>private static float</c> fields (SERVER:83859/83861 — <c>ZRpc</c> carries no
    /// build-specific branch anywhere in this doc's re-read, confirmed byte-identical on the client build) with
    /// exactly one other writer in the whole assembly, <c>ZRpc.SetLongTimeout(bool)</c> (SERVER:84201-84210):
    /// called with <c>false</c> (-&gt;30s) as the literal first statement of <c>ZNet.Start()</c>, and with
    /// <c>true</c> (-&gt;90s) from <c>ZPlayFabSocket.OnNetworkJoined</c> (SERVER:91357-91365) and
    /// <c>ZPlayFabSocket.Accept</c> (SERVER:91712-91719) — both of which fire on EVERY crossplay join/accept,
    /// not just the first. Since the field is <c>static</c>, any of these three vanilla call sites silently
    /// clobbers this mod's configured 60s value process-wide; reasserting after each is the only way to keep a
    /// stable configured value across a session that includes any PlayFab peer.
    ///
    /// Guard (per research/10-LEVERS.md's own T4 note): this only ever reasserts ONE configured process-wide
    /// value — it must never be called reactively for a single struggling peer, since the field isn't
    /// per-connection.
    /// </summary>
    internal static class RpcTimeoutController
    {
        // Vanilla's own field initializer (SERVER:83859, confirmed byte-identical on the client build per this
        // class's own doc comment) — the value m_pingInterval holds whenever nothing has ever reasserted it.
        private const float VanillaPingIntervalSec = 1f;

        /// <summary>Vanilla's own timeout on a crossplay (PlayFab) session: ZRpc.SetLongTimeout(true).</summary>
        internal const float VanillaPlayFabTimeoutSec = 90f;

        private static bool OnPlayFab => ZNet.m_onlineBackend == OnlineBackendType.PlayFab;

        /// <summary>
        /// 1.1.1: what T4 writes. On a crossplay session never less than vanilla's own 90 s: the setting's default (30)
        /// undercut it there and dropped players who load slowly. Free of Unity so tools/rules-test can call it.
        /// </summary>
        internal static float EffectiveTimeoutSec(float configured, bool onPlayFab) =>
            onPlayFab ? Math.Max(configured, VanillaPlayFabTimeoutSec) : configured;

        // Built once: AccessTools.StaticFieldRefAccess<F>(type, "name") compiles a new method at every call (see PeersPerTick.cs).
        // In a class of its own, so tools/rules-test can call EffectiveTimeoutSec without the game.
        private static class Refs
        {
            internal static readonly AccessTools.FieldRef<float> PingInterval =
                AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(ZRpc), "m_pingInterval"));
            internal static readonly AccessTools.FieldRef<float> Timeout =
                AccessTools.StaticFieldRefAccess<float>(AccessTools.Field(typeof(ZRpc), "m_timeout"));
        }

        /// <summary>Called when something can have changed the two fields or the settings behind them, never every frame.</summary>
        public static void Reassert()
        {
            if (!TransportLeverConfig.T4.Active) return;

            // RED-TEAM FIX (DATA-LOSS REVIEW, major — missing isAuthoritative/Q10 gate, same shape as every
            // sibling Transport lever: SteamRateController.Resync/RT1, AdaptiveRate.EligibleHere,
            // SharedBudget.EligibleForThisProcess, ClientSendLoopModule.ShouldApplyOnThisProcess). Without this,
            // a plain non-authoritative client with no Q10 opt-in still had its own process-wide
            // ZRpc.m_pingInterval/m_timeout overwritten by this mod's configured value every time ZNet.Start()
            // ran or it made/accepted a PlayFab connection — regardless of the remote peer's build. A genuine
            // remote client without the explicit Q10 opt-in must never have this touched at all.
            bool isAuthoritative = ZNet.instance != null && ZNet.instance.IsServer();
            if (!isAuthoritative && !TransportLeverConfig.Q10Active) return;

            // Private static fields, no public accessor — AccessTools.StaticFieldRefAccess bypasses the
            // Publicizer's compile-time-only visibility the same defensive way Core's own ZNetHelpers does for
            // GetPeer, rather than relying on direct field syntax against the real (still-private) runtime DLL.
            Refs.PingInterval() = TransportLeverConfig.T4_PingIntervalSec.Value;
            Refs.Timeout() = EffectiveTimeoutSec(TransportLeverConfig.T4_TimeoutSec.Value, OnPlayFab);

            Telemetry.GetCounter("transport_t4_reasserted").Increment();
        }

        /// <summary>
        /// RED-TEAM FIX (DATA-LOSS REVIEW, major — same root cause as T1/T3 in SteamRates.cs): T4 previously had
        /// no revert path — <see cref="Reassert"/> simply stopped being called once T4/Core.Enabled went off,
        /// leaving whichever configured value was last written in these process-wide static fields indefinitely.
        /// Called from TransportInit's KillSwitch flush callback and T4's own SettingChanged-to-off handler.
        /// <c>ZRpc.SetLongTimeout</c> is vanilla's own public method (SERVER:84201-84210) — the exact call
        /// <c>ZNet.Start()</c> itself makes with <c>enable: false</c> as its literal first statement — so this is
        /// not a guessed "vanilla-equivalent" value, it is vanilla's own reset path, reused rather than
        /// reimplemented.
        /// </summary>
        public static void RevertToVanilla()
        {
            Refs.PingInterval() = VanillaPingIntervalSec;
            // Vanilla's own call: 30 s on Steam (ZNet.Start()'s literal), 90 s on crossplay (what Accept/OnNetworkJoined
            // set there). 1.1.1: was always 30, which cut connected crossplay players' time until the next join.
            ZRpc.SetLongTimeout(OnPlayFab);

            Telemetry.GetCounter("transport_t4_reverted_to_vanilla").Increment();
            NoodlesLog.Info("Transport T4: reverted ZRpc.m_pingInterval/m_timeout to vanilla's own 1.0s/" + (OnPlayFab ? "90s (crossplay)." : "30s."));
        }
    }

    /// <summary>T4's init leg — same target method as Hook 1 (T1/T3), a separate postfix class so each lever gets its own independent PatchRegistry feature-name/force-off isolation (multiple postfixes on one vanilla method is explicitly supported).</summary>
    [HarmonyPatch(typeof(ZNet), "Start")]
    internal static class Patch_ZNet_Start_RpcTimeoutInit
    {
        static void Postfix()
        {
            try { RpcTimeoutController.Reassert(); }
            catch (Exception e) { NoodlesLog.PatchException(nameof(Patch_ZNet_Start_RpcTimeoutInit), e); }
        }
    }

    [HarmonyPatch(typeof(ZPlayFabSocket), "OnNetworkJoined")]
    internal static class Patch_ZPlayFabSocket_OnNetworkJoined_ReassertTimeout
    {
        static void Postfix()
        {
            try { RpcTimeoutController.Reassert(); }
            catch (Exception e) { NoodlesLog.PatchException(nameof(Patch_ZPlayFabSocket_OnNetworkJoined_ReassertTimeout), e); }
        }
    }

    [HarmonyPatch(typeof(ZPlayFabSocket), "Accept")]
    internal static class Patch_ZPlayFabSocket_Accept_ReassertTimeout
    {
        // 1.1.3: ZNet.CheckForIncommingServerConnections asks Accept every frame whether somebody waits (ZNet.cs:1681), and it nearly always
        // answers null. Vanilla touches the timeout only when it hands out a socket (ZPlayFabSocket.cs:795-800), so only then is there something to
        // put back. Up to 1.1.2 this ran every frame: 10 to 13 % of a crossplay server's main-thread work (measured on a live server, 24 Dec 2026).
        static void Postfix(ISocket __result)
        {
            if (__result == null) return;
            try { RpcTimeoutController.Reassert(); }
            catch (Exception e) { NoodlesLog.PatchException(nameof(Patch_ZPlayFabSocket_Accept_ReassertTimeout), e); }
        }
    }
}
