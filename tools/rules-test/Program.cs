// Offline check of 1.1.1's plain rules in the real built DLL: how many players Q2 serves per tick, T4's timeout, and
// which patch classes may be left out at boot. No game needed.
//   rules-test <NoodlesMcDoodles.dll> <libs-Tools folder>
// Exit 0 = every check passed, 1 = one failed.
using System.Reflection;

string dll = Path.GetFullPath(args[0]), libs = Path.GetFullPath(args[1]);
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    string name = new AssemblyName(e.Name).Name + ".dll";
    foreach (string dir in new[] { libs, Path.Combine(libs, "1.0", "client") })
        if (File.Exists(Path.Combine(dir, name))) return Assembly.LoadFrom(Path.Combine(dir, name));
    return null;
};
Assembly asm = Assembly.LoadFrom(dll);
const BindingFlags Any = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
MethodInfo M(string type, string method, int count) =>
    asm.GetType("NoodlesMcDoodles." + type, true).GetMethods(Any).Single(m => m.Name == method && m.GetParameters().Length == count);

int run = 0, failed = 0;
void Check(string what, object got, object want)
{
    run++;
    bool ok = Equals(got, want);
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}: {got}{(ok ? "" : $" (want {want})")}");
}

MethodInfo peers = M("Transport.AdaptiveK", "PeersFor", 2);
object Peers(int ceiling, float ms) => peers.Invoke(null, new object[] { ceiling, ms / 1000f });
Check("Q2 ceiling 2, idle 30 fps server (33.3 ms)", Peers(2, 33.3f), 2);
Check("Q2 ceiling 4, Scoop's 34.6 ms", Peers(4, 34.6f), 4);
Check("Q2 ceiling 4, 41 ms", Peers(4, 41f), 3);
Check("Q2 ceiling 4, 80 ms", Peers(4, 80f), 2);
Check("Q2 ceiling 3, 60 ms", Peers(3, 60f), 2);
Check("Q2 ceiling 8, 500 ms never below 1", Peers(8, 500f), 1);
Check("Q2 ceiling 1 stays 1", Peers(1, 20f), 1);

MethodInfo timeout = M("Transport.RpcTimeoutController", "EffectiveTimeoutSec", 2);
object Timeout(float s, bool playFab) => timeout.Invoke(null, new object[] { s, playFab });
Check("T4 default on Steam", Timeout(30f, false), 30f);
Check("T4 default on crossplay", Timeout(30f, true), 90f);
Check("T4 60 on Steam", Timeout(60f, false), 60f);
Check("T4 90 on crossplay", Timeout(90f, true), 90f);

MethodInfo wait = M("Core.PatchRegistry", "CanWait", 3);
object Wait(bool dedicated, string[] needs, params (string, bool)[] flags)
{
    var map = flags.ToDictionary(f => f.Item1, f => f.Item2);
    Func<string, bool?> look = n => map.TryGetValue(n, out bool v) ? v : null;
    return wait.Invoke(null, new object[] { dedicated, needs, look });
}
Check("patch: its feature off, dedicated", Wait(true, new[] { "A" }, ("A", false)), true);
Check("patch: its feature on", Wait(true, new[] { "A" }, ("A", true)), false);
Check("patch: off, but another feature needs it", Wait(true, new[] { "A", "B" }, ("A", false), ("B", true)), false);
Check("patch: all its features off", Wait(true, new[] { "A", "B" }, ("A", false), ("B", false)), true);
Check("patch: clients install everything", Wait(false, new[] { "A" }, ("A", false)), false);
Check("patch: unmarked is always installed", Wait(true, new string[0]), false);
Check("patch: unknown flag installs", Wait(true, new[] { "A" }), false);

Type windowType = asm.GetType("NoodlesMcDoodles.Core.PerformanceWindow", true);
object Window(int healthy, int slow, int stalls, int players)
{
    object w = Activator.CreateInstance(windowType, true);
    MethodInfo add = windowType.GetMethod("Add");
    void Many(int n, double ms) { for (int i = 0; i < n; i++) add.Invoke(w, new object[] { ms, players, 100, 250 }); }
    Many(healthy, 33.4); Many(slow, 150); Many(stalls, 400);
    return w;
}
object Get(object w, string f) => windowType.GetField(f).GetValue(w);
bool Bad(object w, int limit) => (bool)windowType.GetMethod("IsBad").Invoke(w, new object[] { limit, 37.0 });
MethodInfo limitFor = windowType.GetMethod("LimitFor");
foreach (var (n, want) in new[] { (1, 20), (2, 65), (3, 100), (9, 100) })
    Check($"guard: limit for {n} player(s)", limitFor.Invoke(null, new object[] { n, 20, 65, 100 }), want);
Check("guard: Scoop's own baseline (43 slow, 2 players) is good", Bad(Window(8700, 43, 3, 2), 65), false);
Check("guard: exactly the limit is good", Bad(Window(8700, 65, 0, 2), 65), false);
Check("guard: one over the limit is bad", Bad(Window(8700, 66, 0, 2), 65), true);
Check("guard: long stalls are left out of the count", Get(Window(8700, 10, 5, 2), "SlowFrames"), 10);
Check("guard: and reported on their own", Get(Window(8700, 10, 5, 2), "IgnoredFrames"), 5);
Check("guard: nothing but long stalls still trips the mean", Bad(Window(0, 0, 100, 2), 65), true);
Check("guard: an idle 30 fps server is good", Bad(Window(9000, 0, 0, 1), 20), false);

Console.WriteLine($"{(failed == 0 ? "PASS" : "FAIL")}: {run - failed} of {run} checks passed");
return failed == 0 ? 0 : 1;
