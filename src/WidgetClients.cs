// A missing media session or RPC connection says nothing about a client running in the tray.
// While the Dock is visible, even a crowded-out widget can shrink. All share one background check.
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace MacShell
{
    struct ClientPresence
    {
        public bool Spotify, Yandex, Discord, Telegram;
    }

    static class WidgetClients
    {
        static readonly DispatcherTimer poll = new DispatcherTimer(DispatcherPriority.Background);
        static Action<ClientPresence> listeners;
        static bool checking, pending;
        static WidgetClients() { poll.Tick += delegate { poll.Stop(); pending = false; Check(); }; }

        public static event Action<ClientPresence> Changed
        {
            add
            {
                listeners += value;
                if (!checking) Check(); // an in-flight check will notify all current subscribers
            }
            remove
            {
                listeners -= value;
                if (listeners == null) { poll.Stop(); pending = false; }
            }
        }

        // A window or tray icon usually goes away just before the process exits. Coalesce those
        // changes, ignoring window titles, playback position and tray icon animation.
        internal static void ProgramsChanged()
        {
            if (listeners == null || pending) return;
            pending = true; poll.Stop(); poll.Interval = TimeSpan.FromMilliseconds(850); poll.Start();
        }
        internal static void Match(string file, uint pid, uint session, ref ClientPresence apps)
        {
            const StringComparison ignore = StringComparison.OrdinalIgnoreCase;
            bool player = !apps.Spotify && string.Equals(file, "Spotify.exe", ignore);
            bool yandex = !apps.Yandex && string.Equals(file, YandexModule.Exe + ".exe", ignore);
            bool chat = !apps.Telegram && string.Equals(file, "Telegram.exe", ignore);
            if (!player && !yandex && !chat && (apps.Discord || (!string.Equals(file, "Discord.exe", ignore) &&
                !string.Equals(file, "DiscordPTB.exe", ignore) && !string.Equals(file, "DiscordCanary.exe", ignore)))) return;
            uint id;
            if (!ProcessIdToSessionId(pid, out id) || session != id) return;
            if (player) apps.Spotify = true;
            else if (yandex) apps.Yandex = true;
            else if (chat) apps.Telegram = true;
            else apps.Discord = true;
        }
        // The first letters of the programs we look for. Other names are skipped.
        static bool Known(char c) { return c == 's' || c == 'S' || c == 'd' || c == 'D' || c == 't' || c == 'T' || c == 'я' || c == 'Я'; }
        // SystemBasicProcessInformation is available starting with Windows 11 26100.4770.
        // This x64 list contains no threads or timings. Fall back to Toolhelp on older systems,
        // unexpected record layouts or a larger list. Never open handles to the clients.
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, IntPtr data, int size, out int bytes);
        internal static bool Basic(uint session, out ClientPresence apps)
        {
            apps = new ClientPresence();
            if (IntPtr.Size != 8) return false;
            const int SystemBasicProcessInformation = 252, capacity = 128 * 1024, header = 48;
            IntPtr buffer = Marshal.AllocHGlobal(capacity);
            try
            {
                int bytes;
                if (NtQuerySystemInformation(SystemBasicProcessInformation, buffer, capacity, out bytes) != 0 ||
                    bytes < header || bytes > capacity) return false;
                uint self = GapsNative.GetCurrentProcessId(); bool foundSelf = false;
                for (int offset = 0; offset <= bytes - header; )
                {
                    // SYSTEM_BASICPROCESS_INFORMATION on x64: next, PID, parent PID, sequence, UNICODE_STRING.
                    IntPtr p = buffer + offset;
                    int next = Marshal.ReadInt32(p), length = (ushort)Marshal.ReadInt16(p, 32);
                    uint pid = (uint)Marshal.ReadInt32(p, 8);
                    if (pid == self && length > 0) foundSelf = true;
                    if (length == 22 || length == 24 || length == 28 || length == 34) // UTF-16 byte lengths
                    {
                        IntPtr name = Marshal.ReadIntPtr(p, 40);
                        long pos = name.ToInt64() - buffer.ToInt64();
                        if (pos < 0 || pos > bytes - length) return false;
                        char c = (char)Marshal.ReadInt16(name);
                        if (Known(c))
                            Match(Marshal.PtrToStringUni(name, length / 2), pid, session, ref apps);
                    }
                    if (next == 0) return foundSelf;
                    if (next < header || next > bytes - offset) return false;
                    offset += next;
                }
                return false;
            }
            catch (EntryPointNotFoundException) { return false; }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            public uint Size, Usage, Pid;
            public UIntPtr Heap;
            public uint Module, Threads, Parent; public int Priority; public uint Flags;
            // PROCESSENTRY32W::szExeFile. Read the string only for potential matches.
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        }
        static readonly int entrySize = Marshal.SizeOf(typeof(Entry));
        static readonly int nameOffset = (int)Marshal.OffsetOf(typeof(Entry), nameof(Entry.Name));
        static readonly int pidOffset = (int)Marshal.OffsetOf(typeof(Entry), nameof(Entry.Pid));
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll")] static extern bool Process32FirstW(IntPtr snapshot, IntPtr entry);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool Process32NextW(IntPtr snapshot, IntPtr entry);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid, out uint id);

        internal static bool TryRead(out ClientPresence apps)
        {
            apps = new ClientPresence();
            uint session;
            if (!ProcessIdToSessionId(GapsNative.GetCurrentProcessId(), out session)) return false;
            return Basic(session, out apps) || Toolhelp(session, out apps);
        }
        internal static bool Toolhelp(uint session, out ClientPresence apps)
        {
            apps = new ClientPresence();
            var snapshot = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
            if (snapshot == new IntPtr(-1)) return false;
            IntPtr buffer = IntPtr.Zero;
            try
            {
                buffer = Marshal.AllocHGlobal(entrySize); Marshal.WriteInt32(buffer, entrySize);
                if (!Process32FirstW(snapshot, buffer)) return false;
                var name = buffer + nameOffset;
                do
                {
                    char c = (char)Marshal.ReadInt16(name);
                    if (!Known(c)) continue;
                    Match(Marshal.PtrToStringUni(name), (uint)Marshal.ReadInt32(buffer, pidOffset), session, ref apps);
                    if (apps.Spotify && apps.Yandex && apps.Discord && apps.Telegram) return true;
                } while (Process32NextW(snapshot, buffer));
                return Marshal.GetLastWin32Error() == 18; // ERROR_NO_MORE_FILES
            }
            finally { Marshal.FreeHGlobal(buffer); Native.CloseHandle(snapshot); }
        }
        static void Check()
        {
            if (listeners == null) return;
            if (checking) { ProgramsChanged(); return; }
            checking = true;
            Task.Run(delegate
            {
                var apps = new ClientPresence(); bool valid = false;
                try { valid = TryRead(out apps); }
                catch (Exception) { } // Unknown is not the same as closed. Keep the last confirmed state.
                poll.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    checking = false;
                    if (valid && listeners != null) listeners(apps);
                    if (listeners != null && !pending)
                    {
                        // Fallback for a client started without a window, media session or tray icon.
                        poll.Stop(); poll.Interval = TimeSpan.FromSeconds(valid ? 12 : 3); poll.Start();
                    }
                }));
            });
        }
    }
}
