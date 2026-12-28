// Showing the screen in the voice channel. The commands and permissions for it are not in Discord's documentation, though programs for
// Stream Deck and the like use them, so any of it may be refused one day: the island then goes on without the button's effect.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MacShell
{
    partial class DiscordLink
    {
        // Asked for only when the user first wants to show the screen: a refusal must not cost the microphone.
        static readonly string[] ShareScopes = { "rpc.screenshare.read", "rpc.screenshare.write" };
        const string ShareEvent = "SCREENSHARE_STATE_UPDATE"; bool forShare, asked; volatile bool wanted; int wantedAt; Timer unanswered; // forShare: the open question of Discord is about the screen
        internal static bool MayShare(Dictionary<string, object> d) { var given = Get(d, "scopes") as object[]; return given != null && ShareScopes.All(s => given.Contains(s)); }
        internal static bool? Shares(Dictionary<string, object> d) { return Get(d, "active") as bool?; }

        // Discord does not ask on a connection that is signed in already (4002, "Already authenticated"): connect again and ask before signing in.
        public void AllowShare()
        {
            lock (session)
            {
                if (stop || renew || wanted || now.Stage != DiscordStage.Ready || !now.InChannel || now.CanShare) return;
                wantedAt = Environment.TickCount; wanted = true; Use(id);
            }
        }
        void EndQuestion()
        {
            forShare = false; verifier = null;
            var timer = Interlocked.Exchange(ref unanswered, null);
            if (timer != null) timer.Dispose();
        }
        bool AskFirst()
        {
            lock (session)
            {
                bool ask = wanted && !stop && !renew && unchecked(Environment.TickCount - wantedAt) < 20000;
                wanted = false; EndQuestion();
                if (!ask) return false;
                asked = true; int mine = connection;
                unanswered = new Timer(delegate
                {
                    lock (session) if (!stop && !renew && forShare && generation == mine) Use(id);
                }, null, 120000, Timeout.Infinite);
                Authorize(true); return true;
            }
        }
        // A toggle becomes the opposite command if a Discord event arrives before the write.
        // Check the channel and the intended direction again on the pipe worker.
        public void Share(uint pid, DiscordState shown, Action refused = null)
        {
            if (!shown.CanShare || !shown.InChannel || string.IsNullOrEmpty(shown.ChannelId)) return;
            var a = new Dictionary<string, object>();
            if (pid != 0 && !shown.Sharing) a["pid"] = pid;
            Ask("TOGGLE_SCREENSHARE", a, d => { if (d == null && refused != null) refused(); }, () =>
            {
                lock (now) return now.CanShare && now.InChannel && now.ChannelId == shown.ChannelId && now.Sharing == shown.Sharing;
            });
        }
    }
}
