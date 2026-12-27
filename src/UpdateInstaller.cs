// A replacement is prepared beside the current executable. No shell commands,
// elevation, or paths supplied by release notes, the cache or an archive entry.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;

namespace MacShell
{
    sealed class StagedUpdate : IDisposable
    {
        static readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "MacShell.exe", null }, { "LICENSE.txt", "MacShell.LICENSE" },
            { "Прочитай меня.txt", "MacShell.Guide" }, { "Что нового.txt", "MacShell.Changes" }
        };
        readonly string root, stage;
        readonly List<string> extracted = new List<string>(), replaced = new List<string>();
        bool committed;

        internal StagedUpdate(string directory)
        {
            root = directory;
            stage = Path.Combine(root, ".MacShell-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
        }

        internal void Extract(byte[] source, Version version)
        {
            using (var zip = new ZipArchive(new MemoryStream(source, false), ZipArchiveMode.Read))
            {
                if (zip.Entries.Count != Files.Count) throw UpdateRelease.Invalid();
                var left = new HashSet<string>(Files.Keys, StringComparer.Ordinal);
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName;
                    long limit = name == "MacShell.exe" ? 64 * 1024 * 1024 : 1024 * 1024;
                    if (!left.Remove(name) || entry.Length < 1 || entry.Length > limit) throw UpdateRelease.Invalid();
                    string destination = Path.Combine(stage, name);
                    using (var input = entry.Open())
                    using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        extracted.Add(name);
                        var buffer = new byte[65536]; int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            if (output.Length + read > entry.Length) throw UpdateRelease.Invalid();
                            output.Write(buffer, 0, read);
                        }
                        if (output.Length != entry.Length) throw UpdateRelease.Invalid();
                        output.Flush(true);
                    }
                }
            }
            var info = FileVersionInfo.GetVersionInfo(Path.Combine(stage, "MacShell.exe"));
            if (info.ProductName != "MacShell" || info.FileVersion != version.ToString(4)) throw UpdateRelease.Invalid();
        }

        // A portable copy can be the only MacShell file in a folder. Preserve
        // unrelated readmes and user-edited copies even if their names coincide.
        static bool Unmodified(string file, string resource)
        {
            if (!File.Exists(file) || new FileInfo(file).Length > 1024 * 1024 ||
                (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return false;
            using (var original = typeof(StagedUpdate).Assembly.GetManifestResourceStream(resource))
            using (var disk = File.OpenRead(file))
            {
                if (original == null || disk.Length != original.Length) return false;
                int c;
                while ((c = original.ReadByte()) != -1) if (disk.ReadByte() != c) return false;
                return true;
            }
        }

        internal void Replace()
        {
            foreach (var item in Files)
            {
                if (item.Value != null && !Unmodified(Path.Combine(root, item.Key), item.Value)) continue;
                ReplaceOne(item.Key);
            }
        }

        void ReplaceOne(string name)
        {
            string file = Path.Combine(root, name);
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw UpdateRelease.Invalid();
            Swap(Path.Combine(stage, name), file, Path.Combine(stage, name + ".previous"));
            replaced.Add(name);
        }

        static void Swap(string from, string to, string backup)
        {
            for (int attempt = 0; ; attempt++)
            {
                // The previous watchdog may still be restoring Explorer.
                try { File.Replace(from, to, backup); return; }
                catch (IOException) when (attempt < 35) { Thread.Sleep(200); }
                catch (UnauthorizedAccessException) when (attempt < 10) { Thread.Sleep(200); }
            }
        }

        internal void Commit() { committed = true; }
        internal bool Rollback()
        {
            bool ok = true;
            for (int i = replaced.Count - 1; i >= 0; i--)
            {
                string name = replaced[i];
                try
                {
                    Swap(Path.Combine(stage, name + ".previous"), Path.Combine(root, name), null);
                    replaced.RemoveAt(i);
                }
                catch (Exception) { ok = false; } // retain the backup if a file is still locked
            }
            return ok;
        }
        public void Dispose()
        {
            if (!committed) Rollback();
            foreach (string name in extracted)
            {
                try { File.Delete(Path.Combine(stage, name)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (committed) try { File.Delete(Path.Combine(stage, name + ".previous")); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            try { Directory.Delete(stage, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static class UpdateInstaller
    {
        static string Runner(string nonce) { return Path.Combine(Log.Home, "MacShell.Update." + nonce + ".exe"); }
        static string Target { get { return Path.Combine(Log.Home, "MacShell.exe"); } }
        static string Event(string nonce, string phase) { return "MacShell.Update." + nonce + "." + phase; }
        static bool Nonce(string s) { Guid id; return Guid.TryParseExact(s, "N", out id); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static Process Start(string path, string args)
        {
            return Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false, WorkingDirectory = Log.Home });
        }

        // A separate copy of this very executable waits for the settings process,
        // main shell and watchdog to release the old binary. No persistent service.
        internal static void Begin(UpdateRelease wanted, bool manual)
        {
            if (wanted == null || !Same(Startup.Exe, Target) || (File.GetAttributes(Target) & FileAttributes.ReparsePoint) != 0)
                throw new UpdateNotice("Распакуйте MacShell.exe в отдельную папку и попробуйте снова.");
            string nonce = Guid.NewGuid().ToString("N");
            string helper = Runner(nonce);
            using (var ready = new EventWaitHandle(false, EventResetMode.AutoReset, Event(nonce, "ready")))
            using (var accept = new EventWaitHandle(false, EventResetMode.AutoReset, Event(nonce, "accept")))
            {
                File.Copy(Target, helper, false);
                try
                {
                    using (var parent = Process.GetCurrentProcess())
                    using (var process = Start(helper, "--apply-update " + nonce + " " + parent.Id + " " +
                        (manual ? "manual" : "launch") + " " + wanted.Number))
                    {
                        for (int i = 0; i < 150 && !process.HasExited; i++)
                            if (ready.WaitOne(100)) { accept.Set(); return; }
                    }
                    throw new UpdateNotice("Не удалось подготовить установку. Проверьте папку программы и загрузите пакет повторно.");
                }
                catch { RemoveRunner(nonce); throw; }
            }
        }

        internal static bool TryQueued()
        {
            var store = UpdateStore.Local;
            if (!File.Exists(store.Archive) || File.Exists(store.Failure) || Config.Load().Updates != "launch")
                return false;
            try
            {
                var state = store.Load();
                if (state.Ready && state.Release != null) { Begin(state.Release, false); return true; }
            }
            catch (Exception e)
            {
                Log.Write("queued update: " + e.GetType().Name);
                try { Exchange.Write(store.Failure, "prepare", false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return false;
        }

        internal static int Worker(string[] args)
        {
            int parentId;
            if (args.Length != 5 || !Nonce(args[1]) || !Same(Startup.Exe, Runner(args[1])) ||
                !int.TryParse(args[2], out parentId) || (args[3] != "manual" && args[3] != "launch")) return 2;
            string nonce = args[1]; bool manual = args[3] == "manual";
            var store = UpdateStore.Local;
            bool accepted = false, healthy = false;
            try
            {
                using (var ready = EventWaitHandle.OpenExisting(Event(nonce, "ready")))
                using (var accept = EventWaitHandle.OpenExisting(Event(nonce, "accept")))
                using (var parent = Process.GetProcessById(parentId))
                using (store.Lock())
                {
                    if (!Same(parent.MainModule.FileName, Target)) return 2;
                    var status = store.Load();
                    if (status.Release == null || status.Release.Number != args[4] || !status.Ready ||
                        (!manual && (status.Failed || Config.Load().Updates != "launch"))) return 2;
                    using (var swap = new StagedUpdate(Log.Home))
                    {
                        try { swap.Extract(store.VerifiedBytes(status.Release), status.Release.Version); }
                        catch
                        {
                            // Even a same-sized corrupt file must prompt a fresh download
                            // after Settings reopens. Leave the running shell untouched.
                            Exchange.Write(store.Failure, status.Release.Number, false);
                            throw;
                        }
                        ready.Set();
                        if (!accept.WaitOne(15000) || !parent.WaitForExit(15000)) return 3;
                        accepted = true;
                        // A failed restart cannot trigger an automatic retry loop.
                        Exchange.Write(store.Failure, status.Release.Number, false);
                        if (!Program.StopForUpdate(Target, manual)) throw new IOException("Previous instance still in use");
                        swap.Replace();
                        using (var started = new EventWaitHandle(false, EventResetMode.AutoReset, Event(nonce, "started")))
                        using (var next = Start(Target, "--updated " + nonce))
                        {
                            for (int i = 0; i < 300 && !next.HasExited; i++)
                                if (started.WaitOne(100)) { healthy = !next.WaitForExit(800); break; }
                            if (!healthy && !next.HasExited) Program.StopForUpdate(Target, true);
                        }
                        if (!healthy) throw new IOException("No successful startup");
                        swap.Commit();
                    }
                    File.Delete(store.Archive);
                    File.Delete(store.Failure);
                    File.Delete(store.Notified);
                    File.Delete(store.Record);
                }
            }
            catch (Exception e)
            {
                Log.Write("update installation: " + e.GetType().Name);
                if (accepted && !healthy && File.Exists(Target))
                {
                    try
                    {
                        using (var recovered = new EventWaitHandle(false, EventResetMode.AutoReset, Event(nonce, "started")))
                        using (var previous = Start(Target, "--update-failed " + nonce))
                            for (int i = 0; i < 100 && !previous.HasExited; i++)
                                if (recovered.WaitOne(100)) break;
                    }
                    catch (Exception ex) { Log.Write("update recovery: " + ex.GetType().Name); }
                }
            }
            if (accepted && manual && !Log.Test)
            {
                try { using (Start(Target, "--updates")) { } }
                catch (Exception e) { Log.Write("update settings: " + e.GetType().Name); }
            }
            return healthy ? 0 : 1;
        }

        internal static void Started(string[] args)
        {
            if (args.Length != 2 || (args[0] != "--updated" && args[0] != "--update-failed") || !Nonce(args[1])) return;
            string nonce = args[1];
            EventWaitHandle started;
            if (!EventWaitHandle.TryOpenExisting(Event(nonce, "started"), out started)) return;
            using (started) started.Set();
            System.Threading.Tasks.Task.Run(() => RemoveRunner(nonce));
        }

        static void RemoveRunner(string nonce)
        {
            for (int i = 0; i < 100; i++)
            {
                try { File.Delete(Runner(nonce)); return; }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
                Thread.Sleep(200);
            }
        }
    }
}
