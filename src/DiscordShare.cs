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
        public void AllowShare() { wantedAt = Environment.TickCount; wanted = true; Use(id); }
        bool AskFirst()
        {
            bool ask = wanted && unchecked(Environment.TickCount - wantedAt) < 20000; wanted = forShare = false; if (unanswered != null) { unanswered.Dispose(); unanswered = null; }
            if (!ask) return false; asked = true; int mine = connection; Authorize(true);
            unanswered = new Timer(delegate { if (forShare && connection == mine) Use(id); }, null, 120000, Timeout.Infinite); return true;
        }
        // Without it, sign in with what there was.
        void NotGiven() { forShare = false; verifier = null; SignIn(); }
        // Only at a click of the user. The same command begins and ends it. pid: the game to show; 0 leaves the choice to Discord.
        public void Share(uint pid, Action refused = null) { var a = new Dictionary<string, object>(); if (pid != 0) a["pid"] = pid; Ask("TOGGLE_SCREENSHARE", a, d => { if (d == null && refused != null) refused(); }); }
    }
}
