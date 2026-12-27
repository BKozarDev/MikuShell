// Only built by tests/updates/run.ps1 as an older version in a private build tree.
// The package under test is never modified. No real shell, desktop or user data.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace MacShell
{
    static class UpdateProbe
    {
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Unexpected update state");
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (!Log.Test || !new DirectoryInfo(Log.Dir).Name.StartsWith("probe-") || args.Length == 0) return 2;
            if (args[0] == "--apply-update") return UpdateInstaller.Worker(args);
            try
            {
                if (args[0] == "--update-failed")
                {
                    UpdateInstaller.Started(args);
                    Require(UpdateStore.Local.Load().Failed && !UpdateInstaller.TryQueued());
                    File.WriteAllText(Path.Combine(Log.Dir, "recovered.ok"), "ok");
                    Thread.Sleep(1500); // allow the previous worker to release its file
                    return 0;
                }
                if (args[0] == "--standby")
                {
                    bool first;
                    string prefix = "MacShell.Fallen." + new DirectoryInfo(Log.Dir).Name;
                    using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, prefix + ".Quit", out first))
                    {
                        Require(first);
                        File.WriteAllText(Path.Combine(Log.Dir, "macshell.pid"), Process.GetCurrentProcess().Id.ToString());
                        Require(quit.WaitOne(45000));
                        File.WriteAllText(Path.Combine(Log.Dir, "stopped.ok"), "ok");
                        return 0;
                    }
                }
                Require(args.Length == 2 && args[0] == "--exercise");
                var store = UpdateStore.Local;
                string test = args[1];
                Require(Config.Load().DockSize == 64);
                var state = store.Load();
                Require(state.Release != null && state.Ready && !state.Failed);
                if (test == "launch" || test == "rollback")
                {
                    Require(Config.Load().Updates == "launch" && UpdateInstaller.TryQueued());
                    return 0;
                }
                Require(Config.Load().Updates == "ask" && !UpdateInstaller.TryQueued());
                if (test == "corrupt")
                {
                    try { UpdateInstaller.Begin(state.Release, true); }
                    catch (UpdateNotice)
                    {
                        Require(store.Load().Failed && !UpdateInstaller.TryQueued());
                        return 0;
                    }
                    return 3;
                }
                Require(test == "button");
                UpdateInstaller.Begin(state.Release, true);
                return 0;
            }
            catch (Exception e)
            {
                File.AppendAllText(Path.Combine(Log.Dir, "problem.log"), e.ToString());
                return 1;
            }
        }
    }
}
