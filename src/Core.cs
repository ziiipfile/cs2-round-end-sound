// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 ziiipfile
//
// Round End Sound — game-independent logic: playlists, randomizer, player settings, sound params.
using System.Text;

namespace RoundEndSound;

public enum ListId { Common = 0, T, CT, MapEnd }

public sealed class Playlist
{
    public readonly List<string> Items = new();
    internal List<int> Bag = new();
    internal int Pos;
    internal int Last = -1;
    internal int Order;

    public int Count => Items.Count;

    public bool Add(string item)
    {
        if (Items.Any(e => string.Equals(e, item, StringComparison.OrdinalIgnoreCase)))
            return false;
        Items.Add(item);
        Bag.Clear(); // reshuffle so the new item is included
        Pos = 0;
        return true;
    }
}

public sealed class Playlists
{
    public readonly Playlist[] Lists = { new(), new(), new(), new() };
    public int Total;
    public Playlist this[ListId id] => Lists[(int)id];

    public bool Contains(string name) =>
        Lists.Any(l => l.Items.Any(i => string.Equals(i, name, StringComparison.OrdinalIgnoreCase)));

    public string? Find(string name) =>
        Lists.SelectMany(l => l.Items).FirstOrDefault(i => string.Equals(i, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>res_list.cfg: "sound.event.name = T|CT|BOTH|MAPEND|ALL" (no tag = BOTH). // # ; comments.</summary>
    public static Playlists Load(string path, List<string> warnings)
    {
        var p = new Playlists();
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int number = 0;
        foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
        {
            number++;
            string line = StripComments(raw).Trim();
            if (line.Length == 0)
                continue;

            string sound, tag = "BOTH";
            int eq = line.IndexOf('=');
            if (eq < 0)
                sound = Unquote(line);
            else
            {
                sound = Unquote(line[..eq]);
                tag = Unquote(line[(eq + 1)..]).ToUpperInvariant();
                if (tag.Length == 0)
                    tag = "BOTH";
            }

            if (!IsValidSoundName(sound))
                throw new FormatException($"{path}:{number}: invalid sound name");

            bool t = tag is "T" or "RED" or "TEAM1" or "BOTH" or "ALL";
            bool ct = tag is "CT" or "BLU" or "TEAM2" or "BOTH" or "ALL";
            bool map = tag is "MAPEND" or "MAP" or "END" or "ALL";
            if (!t && !ct && !map)
                throw new FormatException($"{path}:{number}: unknown tag {tag}");

            bool any = false;
            if (t || ct) any |= p[ListId.Common].Add(sound);
            if (t) any |= p[ListId.T].Add(sound);
            if (ct) any |= p[ListId.CT].Add(sound);
            if (map) any |= p[ListId.MapEnd].Add(sound);
            if (!any)
                warnings.Add($"{path}:{number}: duplicate {sound} (skipped)");
            unique.Add(sound);
        }
        p.Total = unique.Count;
        return p;
    }

    /// <summary>
    /// A name that is safe to pass to the game: no control characters and nothing the console
    /// would treat as a command separator or quote (file paths are played via the client's
    /// "play" command, so "x; other_command" must never get through).
    /// </summary>
    public static bool IsValidSoundName(string s) =>
        s.Length is > 0 and <= 200 && !s.Any(c => c < 0x20 || c == 0x7F || c is '"' or ';' or '`' or '\\' or '\'');

    public static bool LooksLikeFilePath(string s)
    {
        string l = s.ToLowerInvariant();
        return l.Contains('/') || l.Contains('\\') || l.EndsWith(".vsnd") || l.EndsWith(".vsnd_c") || l.EndsWith(".wav") || l.EndsWith(".mp3");
    }

    internal static string StripComments(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
                quoted = !quoted;
            if (quoted)
                continue;
            if (c is '#' or ';')
                return line[..i];
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
                return line[..i];
        }
        return line;
    }

    private static string Unquote(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
            s = s[1..^1];
        return s;
    }
}

public sealed class Randomizer
{
    private readonly Random _rng = new();
    private readonly LinkedList<string> _history = new();
    public int HistoryLimit { get; set; } = 80;

    public IEnumerable<string> History => _history;
    public void ClearHistory() => _history.Clear();

    /// <summary>
    /// random=false: list order. random=true: Fisher-Yates shuffle-bag (each track once per cycle),
    /// a new cycle never starts with the track that ended the previous one, and tracks played
    /// recently (shared history across lists) are skipped while possible.
    /// </summary>
    public string? Pick(Playlist list, bool random)
    {
        if (list.Count == 0)
            return null;

        if (!random)
        {
            string r = list.Items[list.Order % list.Count];
            list.Order++;
            Remember(r);
            return r;
        }

        if (list.Bag.Count != list.Count || list.Pos >= list.Bag.Count)
            Reshuffle(list);

        // At most half of the list: a window of n-1 would force the next cycle to repeat the order.
        int window = Math.Min(HistoryLimit, list.Count / 2);
        for (int i = list.Pos; i < list.Bag.Count; i++)
        {
            if (!IsRecent(list.Items[list.Bag[i]], window))
            {
                (list.Bag[list.Pos], list.Bag[i]) = (list.Bag[i], list.Bag[list.Pos]);
                break;
            }
        }

        int idx = list.Bag[list.Pos++];
        list.Last = idx;
        Remember(list.Items[idx]);
        return list.Items[idx];
    }

    private void Reshuffle(Playlist list)
    {
        int n = list.Count;
        list.Bag = Enumerable.Range(0, n).ToList();
        for (int i = n; i > 1; i--)
        {
            int j = _rng.Next(i);
            (list.Bag[i - 1], list.Bag[j]) = (list.Bag[j], list.Bag[i - 1]);
        }
        if (n > 1 && list.Bag[0] == list.Last)
        {
            int j = 1 + _rng.Next(n - 1);
            (list.Bag[0], list.Bag[j]) = (list.Bag[j], list.Bag[0]);
        }
        list.Pos = 0;
    }

    private bool IsRecent(string item, int window)
    {
        if (window <= 0)
            return false;
        int seen = 0;
        for (var node = _history.Last; node != null && seen < window; node = node.Previous, seen++)
            if (string.Equals(node.Value, item, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private void Remember(string item)
    {
        _history.AddLast(item.ToLowerInvariant());
        while (_history.Count > Math.Max(HistoryLimit, 1))
            _history.RemoveFirst();
    }
}

public struct PlayerPrefs
{
    public bool Enabled;
    public int Level; // 1..10
}

/// <summary>Per-player settings, "SteamID64 enabled(0/1) volume(1-10)" per line. Same file format as the Metamod version.</summary>
public sealed class CookieStore
{
    private readonly Dictionary<ulong, PlayerPrefs> _map = new();
    public int Count => _map.Count;

    public void Load(string path)
    {
        _map.Clear();
        if (!File.Exists(path))
            return;
        foreach (var raw in File.ReadAllLines(path))
        {
            var parts = Playlists.StripComments(raw).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !ulong.TryParse(parts[0], out var id) || id == 0)
                continue;
            if (!int.TryParse(parts[1], out var en) || !int.TryParse(parts[2], out var lvl))
                continue;
            _map[id] = new PlayerPrefs { Enabled = en != 0, Level = Math.Clamp(lvl, 1, 10) };
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var sb = new StringBuilder("// Round End Sound: SteamID64 enabled(0/1) volume(1-10)\n");
        foreach (var kv in _map)
            sb.Append(kv.Key).Append(' ').Append(kv.Value.Enabled ? 1 : 0).Append(' ').Append(kv.Value.Level).Append('\n');
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, sb.ToString());
        File.Move(tmp, path, overwrite: true); // atomic replace
    }

    public PlayerPrefs Get(ulong steamId, PlayerPrefs def) => _map.TryGetValue(steamId, out var p) ? p : def;
    public void Set(ulong steamId, PlayerPrefs prefs) => _map[steamId] = prefs;
}

public static class SoundParams
{
    // Seed the game uses for sound event field names in CMsgSosSetSoundEventParams.packed_params
    // (same as the working cs2-quake-sounds plugin: field "volume", seed 0xB5D9F700).
    public const uint FieldNameSeed = 0xB5D9F700u;

    public static uint ParamHash(string name) => MurmurHash2(name, FieldNameSeed);

    // MurmurHash2 of the lowercased ASCII name.
    public static uint MurmurHash2(string name, uint seed)
    {
        byte[] data = Encoding.ASCII.GetBytes(name.ToLowerInvariant());
        const uint m = 0x5bd1e995;
        uint h = seed ^ (uint)data.Length;
        int i = 0, len = data.Length;
        while (len >= 4)
        {
            uint k = BitConverter.ToUInt32(data, i);
            k *= m; k ^= k >> 24; k *= m;
            h *= m; h ^= k;
            i += 4; len -= 4;
        }
        switch (len)
        {
            case 3: h ^= (uint)data[i + 2] << 16; goto case 2;
            case 2: h ^= (uint)data[i + 1] << 8; goto case 1;
            case 1: h ^= data[i]; h *= m; break;
        }
        h ^= h >> 13; h *= m; h ^= h >> 15;
        return h;
    }

    /// <summary>packed_params entry: [u32 hash][u8 type=4 float][u16 length=4][f32 value], little endian.</summary>
    public static byte[] PackFloat(uint paramHash, float value)
    {
        var b = new byte[11];
        BitConverter.GetBytes(paramHash).CopyTo(b, 0);
        b[4] = 0x04;
        b[5] = 0x04;
        b[6] = 0x00;
        BitConverter.GetBytes(value).CopyTo(b, 7);
        return b;
    }

    /// <summary>Volume sent to the client: base * level / 10, clamped to [0, 3].</summary>
    public static float EffectiveVolume(float baseVolume, int level) =>
        Math.Clamp(baseVolume * Math.Clamp(level, 1, 10) / 10f, 0f, 3f);
}
