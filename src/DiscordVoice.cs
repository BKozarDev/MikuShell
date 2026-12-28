using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MacShell
{
    // Each snapshot sent to the UI owns an immutable roster. Channel and avatar identifiers
    // are kept in memory only. A rename, image change or mute event is a real row change.
    sealed class DiscordMember : IEquatable<DiscordMember>
    {
        public string Id, Name, Icon;
        public bool Mute, Deaf;
        public bool Equals(DiscordMember other)
        {
            return other != null && other.Id == Id && other.Name == Name && other.Icon == Icon && other.Mute == Mute && other.Deaf == Deaf;
        }
        public override bool Equals(object other) { return Equals(other as DiscordMember); }
        public override int GetHashCode() { return (Id ?? Name ?? "").GetHashCode(); }
    }

    class DiscordState
    {
        public DiscordStage Stage = DiscordStage.Off;
        public string Channel, ChannelId, Guild, GuildId, Icon, Error;
        public bool InChannel, Mute, Deaf;
        public bool CanShare, Sharing, NoShare; // Discord lets us show the screen; it is being shown; the answer to its question about that was no
        public List<DiscordMember> Members;
        public DiscordState Copy() { return (DiscordState)MemberwiseClone(); }
        public bool SameCard(DiscordState s)
        {
            return Stage == s.Stage && Channel == s.Channel && ChannelId == s.ChannelId && GuildId == s.GuildId && Guild == s.Guild &&
                Icon == s.Icon && Error == s.Error && InChannel == s.InChannel && Mute == s.Mute && Deaf == s.Deaf &&
                CanShare == s.CanShare && Sharing == s.Sharing && NoShare == s.NoShare;
        }
        public bool Same(DiscordState s)
        {
            return SameCard(s) && (Members == s.Members || (Members != null && s.Members != null && Members.SequenceEqual(s.Members)));
        }
    }

    partial class DiscordLink
    {
        const string Cdn = "https://cdn.discordapp.com/";
        static bool Hash(string hash) { return !string.IsNullOrEmpty(hash) && hash.Length <= 66 && Regex.IsMatch(hash, @"\A(?:a_)?[a-zA-Z0-9_-]{8,64}\z"); }
        static string ServerIcon(Dictionary<string, object> d)
        {
            string id = Str(d, "id"), hash = Str(d, "icon");
            return Number(id) && Hash(hash) ? Cdn + "icons/" + id + "/" + hash + ".png" : Str(d, "icon_url");
        }
        static string Avatar(Dictionary<string, object> user, Dictionary<string, object> member, string guild)
        {
            string id = Str(user, "id");
            if (!Number(id)) return null;
            string custom = Str(member, "avatar");
            if (Number(guild) && Hash(custom)) return Cdn + "guilds/" + guild + "/users/" + id + "/avatars/" + custom + ".png";
            string hash = Str(user, "avatar");
            if (Hash(hash)) return Cdn + "avatars/" + id + "/" + hash + ".png";
            string url = DiscordFaces.Address(hash) ?? DiscordFaces.Address(Str(user, "avatar_url"));
            if (url != null) return url;
            ulong number;
            if (ulong.TryParse(Str(user, "discriminator"), out number) && number > 0) number %= 5;
            else if (ulong.TryParse(id, out number)) number = (number >> 22) % 6;
            else return null;
            return Cdn + "embed/avatars/" + number.ToString(CultureInfo.InvariantCulture) + ".png";
        }
        static bool Flag(Dictionary<string, object> v, string key) { return true.Equals(Get(v, key)); }
        internal static DiscordMember Person(Dictionary<string, object> v, string guild)
        {
            var state = Get(v, "voice_state") as Dictionary<string, object>;
            var member = (Get(v, "member") ?? Get(state, "member")) as Dictionary<string, object>;
            var u = (Get(v, "user") ?? Get(member, "user")) as Dictionary<string, object>;
            string name = Str(v, "nick"); if (string.IsNullOrWhiteSpace(name)) name = Str(member, "nick");
            if (string.IsNullOrWhiteSpace(name)) name = Str(u, "global_name");
            if (string.IsNullOrWhiteSpace(name)) name = Str(u, "username");
            var id = Str(u, "id") ?? Str(v, "user_id") ?? Str(state, "user_id");
            if (string.IsNullOrWhiteSpace(name) && !Number(id)) return null;
            return new DiscordMember
            {
                Id = Number(id) ? id : null, Name = string.IsNullOrWhiteSpace(name) ? "Участник" : name.Trim(),
                Icon = Avatar(u, member, guild),
                Mute = Flag(v, "mute") || Flag(v, "self_mute") || Flag(state, "mute") || Flag(state, "self_mute"),
                Deaf = Flag(v, "deaf") || Flag(v, "self_deaf") || Flag(state, "deaf") || Flag(state, "self_deaf")
            };
        }
        internal static List<DiscordMember> Roster(Dictionary<string, object> data)
        {
            string guild = Str(data, "guild_id");
            return Items(data, "voice_states").Select(v => Person(v, guild)).Where(v => v != null).ToList();
        }
        public void People(string id, Action<int, List<DiscordMember>> back)
        {
            Ask("GET_CHANNEL", new Dictionary<string, object> { { "channel_id", id } }, delegate (Dictionary<string, object> d)
            {
                if (d == null || Get(d, "voice_states") == null) { back(-1, null); return; }
                var people = Roster(d);
                if (channel == id && (now.Members == null || !now.Members.SequenceEqual(people))) Tell(s => s.Members = people);
                back(Position(d), people);
            });
        }
        // Discord dispatches voice updates for subscribed channels. Subscribe only to the
        // selected one. Other rosters are fetched in small batches while the list is visible.
        static readonly string[] VoiceEvents = { "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE" };
        void ListenTo(string id)
        {
            if (channel == id) return;
            string old = channel; channel = id;
            if (Number(old)) foreach (string evt in VoiceEvents)
                Send("UNSUBSCRIBE", new Dictionary<string, object> { { "channel_id", old } }, evt);
            if (Number(id)) foreach (string evt in VoiceEvents)
                Send("SUBSCRIBE", new Dictionary<string, object> { { "channel_id", id } }, evt);
        }
        internal static List<DiscordMember> ChangeMember(List<DiscordMember> list, DiscordMember person, bool left)
        {
            if (person == null || person.Id == null) return list;
            int i = list == null ? -1 : list.FindIndex(p => p.Id == person.Id);
            if ((left && i < 0) || (!left && i >= 0 && person.Equals(list[i]))) return list;
            var next = list == null ? new List<DiscordMember>() : new List<DiscordMember>(list);
            if (left) next.RemoveAt(i); else if (i < 0) next.Add(person); else next[i] = person;
            return next;
        }
        void MemberEvent(string evt, Dictionary<string, object> d)
        {
            if (channel == null || now.ChannelId != channel || d == null) return;
            string id = Str(d, "channel_id"); if (id != null && id != channel) return;
            var next = ChangeMember(now.Members, Person(d, now.GuildId), evt == "VOICE_STATE_DELETE");
            if (now.Members != next) Tell(s => s.Members = next);
        }
    }
}
