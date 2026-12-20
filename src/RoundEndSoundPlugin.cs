// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 ziiipfile
//
// Round End Sound — CounterStrikeSharp plugin for CS2.
//
// Music at round end, with per-player on/off and volume (1-10) saved between visits.
// The sound is a sound event from your Workshop addon (soundevents_addon.vsndevts), sent to each
// player separately with that player's volume. A volume change in the menu is applied to the track
// that is already playing (CMsgSosSetSoundEventParams); the previous track is stopped before a new
// one starts (CMsgSosStopSoundEvent).
//
// Settings menu (!res): W/S - choose a row, A/D - change the value (wraps around), E - confirm,
// R - close without saving. The player stands still while the menu is open.
using System.Text;
using System.Text.Json.Serialization;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Utils;

namespace RoundEndSound;

public sealed class ResConfig : BasePluginConfig
{
    [JsonPropertyName("Enable")] public bool Enable { get; set; } = true;

    /// Base volume multiplier for every track, 0.0 - 3.0. Player volume = Volume * (menu level / 10).
    [JsonPropertyName("Volume")] public float Volume { get; set; } = 1.0f;

    [JsonPropertyName("DefaultEnabled")] public bool DefaultEnabled { get; set; } = true;
    [JsonPropertyName("DefaultLevel")] public int DefaultLevel { get; set; } = 10;

    /// true = random order (shuffle-bag + anti-repeat), false = list order.
    [JsonPropertyName("Random")] public bool Random { get; set; } = true;
    [JsonPropertyName("History")] public int History { get; set; } = 80;

    /// true = one common list regardless of the winner (T/CT tags ignored).
    [JsonPropertyName("CommonSounds")] public bool CommonSounds { get; set; } = false;
    [JsonPropertyName("MapEndSound")] public bool MapEndSound { get; set; } = true;
    [JsonPropertyName("StopPrevious")] public bool StopPrevious { get; set; } = true;
    [JsonPropertyName("StopOnRoundStart")] public bool StopOnRoundStart { get; set; } = false;

    [JsonPropertyName("AnnounceConnect")] public bool AnnounceConnect { get; set; } = true;
    [JsonPropertyName("AnnounceDelay")] public float AnnounceDelay { get; set; } = 20f;

    /// Chat commands that open the menu: !res, /res (silent) ...
    [JsonPropertyName("ChatCommands")] public List<string> ChatCommands { get; set; } = new() { "res" };

    /// The menu closes without saving after this many seconds without a key press (0 = never).
    [JsonPropertyName("MenuTimeout")] public float MenuTimeout { get; set; } = 30f;

    /// Track list. A relative path is relative to the plugin folder.
    [JsonPropertyName("SoundsList")] public string SoundsList { get; set; } = "res_list.cfg";

    /// Sound event field that receives the per-player volume (CMsgSosSetSoundEventParams).
    [JsonPropertyName("VolumeParam")] public string VolumeParam { get; set; } = "volume";

    /// Who may use !resnext and the admin console commands (res_play, res_next, res_status, res_reload) in game:
    /// players with any of these CounterStrikeSharp permissions (comma separated) ...
    [JsonPropertyName("AdminFlag")] public string AdminFlag { get; set; } = "@css/root";
    /// ... or players whose SteamID64 is listed here, e.g. ["76561198000000000"].
    [JsonPropertyName("AdminSteamIds")] public List<string> AdminSteamIds { get; set; } = new();

    [JsonPropertyName("Debug")] public bool Debug { get; set; } = false;
}

public sealed partial class RoundEndSoundPlugin : BasePlugin, IPluginConfig<ResConfig>
{
    public override string ModuleName => "Round End Sound";
    public override string ModuleAuthor => "ziiipfile";
    public override string ModuleDescription => "Round-end music with per-player on/off and volume, shuffle and saved settings";

    public ResConfig Config { get; set; } = new();

    private sealed class PlayerState
    {
        public ulong SteamId;
        public PlayerPrefs Prefs;
        public uint PlayingGuid;

        // Settings menu: values shown in the menu are saved only on "Confirm".
        public bool MenuOpen;
        public int MenuRow;
        public bool PendingEnabled;
        public int PendingLevel;
        public PlayerButtons PrevButtons;
        public float MenuLastInput;
        public bool Frozen;
        public float LastTest; // Server.CurrentTime of the last test sound (anti-spam)
    }

    private const int MaxSlots = 64;
    private readonly PlayerState?[] _players = new PlayerState?[MaxSlots];
    private Playlists _lists = new();
    private readonly Randomizer _random = new();
    private readonly CookieStore _cookies = new();
    private string _nextTrack = "";
    private uint _volumeParamHash = SoundParams.ParamHash("volume");
    // CMsgSosStartSoundEvent: while our EmitSound runs, its guid is captured here.
    private const int SosStartSoundEventId = 208;
    private bool _capturingStart;
    private uint _capturedGuid;
    private bool _matchEnded;
    private bool _roundEndHandled;
    private CounterStrikeSharp.API.Modules.Timers.Timer? _pendingTimer;
    private readonly List<string> _registeredChat = new();

    private string CookiePath => Path.Combine(ModuleDirectory, "data", "res_cookies.txt");

    public void OnConfigParsed(ResConfig config)
    {
        config.Volume = Math.Clamp(config.Volume, 0f, 3f);
        config.DefaultLevel = Math.Clamp(config.DefaultLevel, 1, 10);
        config.History = Math.Clamp(config.History, 0, 1000);
        if (config.ChatCommands.Count == 0)
            config.ChatCommands = new() { "res" };
        config.MenuTimeout = Math.Clamp(config.MenuTimeout, 0f, 600f);
        // Configs written by 2.0.x hold the old, non-working "public.volume".
        if (string.IsNullOrWhiteSpace(config.VolumeParam) || config.VolumeParam.Trim().Equals("public.volume", StringComparison.OrdinalIgnoreCase))
            config.VolumeParam = "volume";
        Config = config;
    }

    public override void Load(bool hotReload)
    {
        ReloadLists(out var msg);
        Log(msg);

        try { _cookies.Load(CookiePath); }
        catch (Exception e) { Log($"could not read {CookiePath}: {e.Message}"); }

        foreach (var name in Config.ChatCommands.Select(c => c.Trim().TrimStart('!', '/').ToLowerInvariant()).Where(c => c.Length > 0).Distinct())
        {
            AddCommand("css_" + name, "Round End Sound: settings menu", OnMenuCommand);
            _registeredChat.Add(name);
        }
        AddCommand("css_restest", "", OnTestCommand);
        // Admins in chat: !resnext 5 (or a track name) orders the track for the next round end, !resnext cancel.
        AddCommand("css_resnext", "Round End Sound: order a track for the next round end", OnNextCommand);
        HookUserMessage(SosStartSoundEventId, OnSosStartSoundEvent, HookMode.Pre);

        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnClientDisconnect>(slot => { if (slot >= 0 && slot < MaxSlots) _players[slot] = null; });

        if (hotReload)
        {
            foreach (var p in Utilities.GetPlayers())
                EnsurePlayer(p);
            Log("loaded during a match: players already on the server picked up");
        }
    }

    public override void Unload(bool hotReload)
    {
        UnhookUserMessage(SosStartSoundEventId, OnSosStartSoundEvent, HookMode.Pre);
        // Nobody may stay frozen in a menu that no longer exists.
        for (int slot = 0; slot < MaxSlots; slot++)
        {
            var st = _players[slot];
            var p = st != null && st.MenuOpen ? Utilities.GetPlayerFromSlot(slot) : null;
            if (st != null && IsHuman(p) && p!.SteamID == st.SteamId)
                CancelMenu(p, st);
        }
        StopAll();
        SaveCookies();
    }

    // ------------------------------------------------------------------ config

    private bool ReloadLists(out string message)
    {
        string path = ResolveListPath(Config.SoundsList);
        var warnings = new List<string>();
        try
        {
            if (!File.Exists(path))
            {
                if (!TryCreateListTemplate(path))
                {
                    message = $"track list not found: {path}";
                    return false;
                }
                Log($"created an empty track list: {path} - add your sound events to it and run res_reload");
            }
            var lists = Playlists.Load(path, warnings);
            foreach (var w in warnings)
                Log(w);
            _lists = lists;
        }
        catch (Exception e)
        {
            message = $"track list error: {e.Message} (the previous list is kept)";
            return false;
        }

        _volumeParamHash = SoundParams.ParamHash(Config.VolumeParam);
        _random.HistoryLimit = Config.History;
        _random.ClearHistory();
        _nextTrack = "";
        message = $"tracks loaded: {_lists.Total} (common {_lists[ListId.Common].Count}, T {_lists[ListId.T].Count}, " +
                  $"CT {_lists[ListId.CT].Count}, map end {_lists[ListId.MapEnd].Count}) from {path}, volume {Config.Volume:0.00}";
        return true;
    }

    // First start: an empty, commented list instead of an error, so the format is right at hand.
    private static bool TryCreateListTemplate(string path)
    {
        const string template =
            "// Round End Sound - track list.\n" +
            "// One line = one sound event from your Workshop addon (soundevents/soundevents_addon.vsndevts).\n" +
            "//\n" +
            "// Format:   event_name = TAG        (no tag = BOTH)\n" +
            "//   BOTH   - after any round\n" +
            "//   T      - only when the terrorists win the round\n" +
            "//   CT     - only when the counter-terrorists win the round\n" +
            "//   MAPEND - only at the end of the map\n" +
            "//   ALL    - after rounds and at the end of the map\n" +
            "// Comments start with //, # or ;\n" +
            "//\n" +
            "// Example (remove the // at the start of a line):\n" +
            "// sound1 = BOTH\n" +
            "// sound2 = T\n" +
            "// sound3 = CT\n" +
            "// example.final = MAPEND\n";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, template, new UTF8Encoding(false));
            return true;
        }
        catch (Exception e)
        {
            Log($"could not create {path}: {e.Message}");
            return false;
        }
    }

    private string ResolveListPath(string name)
    {
        if (Path.IsPathRooted(name))
            return name;
        return Path.Combine(ModuleDirectory, name);
    }

    private void SaveCookies()
    {
        try { _cookies.Save(CookiePath); }
        catch (Exception e) { Log($"could not save player settings: {e.Message}"); }
    }

    private PlayerPrefs DefaultPrefs => new() { Enabled = Config.DefaultEnabled, Level = Config.DefaultLevel };

    // ------------------------------------------------------------------ players

    private static bool IsHuman(CCSPlayerController? p) =>
        p != null && p.IsValid && !p.IsBot && !p.IsHLTV && p.Connected == PlayerConnectedState.Connected && p.SteamID != 0;

    private PlayerState? EnsurePlayer(CCSPlayerController? p)
    {
        if (!IsHuman(p))
            return null;
        int slot = p!.Slot;
        if (slot < 0 || slot >= MaxSlots)
            return null;
        var st = _players[slot];
        if (st != null && st.SteamId == p.SteamID)
            return st;
        st = new PlayerState { SteamId = p.SteamID, Prefs = _cookies.Get(p.SteamID, DefaultPrefs) };
        _players[slot] = st;
        return st;
    }

    private void ApplyPrefs(PlayerState st)
    {
        _cookies.Set(st.SteamId, st.Prefs);
        SaveCookies();
    }

    // ------------------------------------------------------------------ sound

    private void SendStop(CCSPlayerController p, uint guid)
    {
        if (guid == 0)
            return;
        try
        {
            var msg = UserMessage.FromPartialName("SosStopSoundEvent");
            msg.SetUInt("soundevent_guid", guid);
            msg.Send(new RecipientFilter(p));
        }
        catch (Exception e) { Debug($"stop failed: {e.Message}"); }
    }

    private void SendVolume(CCSPlayerController p, uint guid, float volume)
    {
        if (guid == 0)
            return;
        try
        {
            var msg = UserMessage.FromPartialName("SosSetSoundEventParams");
            msg.SetUInt("soundevent_guid", guid);
            msg.SetBytes("packed_params", SoundParams.PackFloat(_volumeParamHash, volume));
            msg.Send(new RecipientFilter(p));
        }
        catch (Exception e) { Debug($"set volume failed: {e.Message}"); }
    }

    private void StopFor(CCSPlayerController p, PlayerState st)
    {
        if (st.PlayingGuid != 0)
        {
            SendStop(p, st.PlayingGuid);
            st.PlayingGuid = 0;
        }
    }

    private void StopAll()
    {
        foreach (var p in Utilities.GetPlayers())
        {
            var st = EnsurePlayer(p);
            if (st != null)
                StopFor(p, st);
        }
    }

    private int PlayTrack(string track)
    {
        int listeners = 0;
        foreach (var p in Utilities.GetPlayers())
        {
            var st = EnsurePlayer(p);
            if (st == null)
                continue;
            if (Config.StopPrevious)
                StopFor(p, st);
            if (!st.Prefs.Enabled)
                continue;
            PlayFor(p, st, track);
            listeners++;
        }
        Debug($"play {track} for {listeners} player(s)");
        return listeners;
    }

    // Plays one track to one player with that player's volume.
    private void PlayFor(CCSPlayerController p, PlayerState st, string track)
    {
        if (Playlists.LooksLikeFilePath(track))
        {
            // A file path (sounds/x/1.vsnd) is played by the client's "play" command, like
            // WelcomeSoundCS2 does. No sound event is needed, but the volume can't be set per player.
            if (!Playlists.IsValidSoundName(track))
                return; // never send anything that could chain another client command
            p.ExecuteClientCommand($"play {track}");
            st.PlayingGuid = 0;
        }
        else
        {
            float volume = SoundParams.EffectiveVolume(Config.Volume, st.Prefs.Level);
            uint returned;
            _capturedGuid = 0;
            _capturingStart = true;
            try { returned = (uint)p.EmitSound(track, new RecipientFilter(p), volume); }
            finally { _capturingStart = false; }
            uint guid = _capturedGuid != 0 ? _capturedGuid : returned;
            st.PlayingGuid = guid;
            // The start message is already out; now set this player's volume on that sound.
            SendVolume(p, guid, volume);
            Debug($"{track} -> {p.PlayerName}: guid {guid} (returned {returned}), volume {volume:0.00}");
        }
    }

    private HookResult OnSosStartSoundEvent(UserMessage um)
    {
        if (_capturingStart)
        {
            try { _capturedGuid = um.ReadUInt("soundevent_guid"); }
            catch (Exception e) { Debug($"read guid failed: {e.Message}"); }
        }
        return HookResult.Continue;
    }

    // "sound5", "5" (= sound5) or any name from the list; null if not found.
    private string? ResolveTrack(string req)
    {
        req = req.Trim();
        if (req.Length == 0)
            return null;
        return _lists.Find(req) ?? (req.All(char.IsDigit) ? _lists.Find("sound" + req) : null);
    }

    // A random track from all lists, without touching the round-end rotation.
    private string? AnyTrack()
    {
        var all = _lists.Lists.SelectMany(l => l.Items).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return all.Count == 0 ? null : all[System.Random.Shared.Next(all.Count)];
    }

    // Plays a track only to this player (volume check). Works even if their music is switched off.
    private void TestFor(CCSPlayerController p, PlayerState st, string? req)
    {
        string? track = string.IsNullOrWhiteSpace(req) ? AnyTrack() : ResolveTrack(req!);
        if (track == null)
        {
            Chat(p, string.IsNullOrWhiteSpace(req) ? T(p, "test.empty") : T(p, "test.notfound", req!));
            return;
        }
        StopFor(p, st);
        PlayFor(p, st, track);
        Chat(p, T(p, "test.playing", $"{ChatColors.Green}{track}{ChatColors.Default}", $"{ChatColors.Green}{st.Prefs.Level}{ChatColors.Default}"));
    }

    private void PlayFromList(ListId id)
    {
        if (_nextTrack.Length > 0)
        {
            string t = _nextTrack;
            _nextTrack = "";
            PlayTrack(t);
            return;
        }
        // Map end always uses MAPEND; a team list falls back to the common list if it is empty.
        if (_lists[id].Count == 0 && id != ListId.MapEnd)
            id = ListId.Common;
        string? track = _random.Pick(_lists[id], Config.Random);
        if (track != null)
            PlayTrack(track);
        else
            Debug($"list {id} is empty, nothing to play");
    }

    // ------------------------------------------------------------------ game events

    private void OnMapStart(string map)
    {
        _matchEnded = false;
        _roundEndHandled = false;
        _nextTrack = "";
        _pendingTimer?.Kill();
        _pendingTimer = null;
        Array.Clear(_players);
        if (ReloadLists(out var msg))
            Log($"{map}: {msg}");
        else
            Log(msg);
    }

    [GameEventHandler]
    public HookResult OnRoundStart(EventRoundStart e, GameEventInfo info)
    {
        _roundEndHandled = false;
        _matchEnded = false;
        _pendingTimer?.Kill();
        _pendingTimer = null;
        if (Config.Enable && Config.StopOnRoundStart)
            StopAll();
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnRoundEnd(EventRoundEnd e, GameEventInfo info)
    {
        if (!Config.Enable || _roundEndHandled || _matchEnded)
            return HookResult.Continue;
        _roundEndHandled = true;
        int winner = e.Winner;
        ListId list = ListId.Common;
        if (!Config.CommonSounds)
            list = winner == 2 ? ListId.T : winner == 3 ? ListId.CT : ListId.Common;
        Debug($"round_end winner={winner} list={list}");
        // Short delay so that cs_win_panel_match (end of match) can take priority.
        _pendingTimer?.Kill();
        _pendingTimer = AddTimer(0.25f, () =>
        {
            _pendingTimer = null;
            if (Config.Enable && !_matchEnded)
                PlayFromList(list);
        });
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnMatchEnd(EventCsWinPanelMatch e, GameEventInfo info)
    {
        if (!Config.Enable || _matchEnded)
            return HookResult.Continue;
        _matchEnded = true;
        bool haveMapEnd = Config.MapEndSound && _lists[ListId.MapEnd].Count > 0;
        if (haveMapEnd || _nextTrack.Length > 0)
        {
            _pendingTimer?.Kill();
            _pendingTimer = null;
            PlayFromList(ListId.MapEnd);
        }
        // Otherwise the pending round-end track (if any) still plays as usual.
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerConnectFull(EventPlayerConnectFull e, GameEventInfo info)
    {
        var p = e.Userid;
        if (EnsurePlayer(p) == null || !Config.AnnounceConnect)
            return HookResult.Continue;
        int slot = p!.Slot;
        ulong steamId = p.SteamID;
        AddTimer(Config.AnnounceDelay, () =>
        {
            var now = Utilities.GetPlayerFromSlot(slot);
            if (Config.Enable && IsHuman(now) && now!.SteamID == steamId)
                Chat(now, T(now, "chat.announce", $"{ChatColors.Green}!{_registeredChat.FirstOrDefault() ?? "res"}{ChatColors.Default}"));
        });
        return HookResult.Continue;
    }

    // ------------------------------------------------------------------ translations / chat
    // Player-facing texts come from lang/<language>.json (CounterStrikeSharp picks the player's
    // language: css_lang, otherwise ServerLanguage in core.json). English is built in as a fallback
    // in case the lang folder is missing.

    private static readonly Dictionary<string, string> EnglishTexts = new()
    {
        ["menu.title"] = "Round End Sound",
        ["menu.music"] = "Round-end music",
        ["menu.volume"] = "Volume",
        ["menu.on"] = "ON",
        ["menu.off"] = "OFF",
        ["menu.confirm"] = "Confirm",
        ["menu.hint"] = "W/S - select &nbsp; A/D - change &nbsp; E - confirm &nbsp; R - exit",
        ["menu.saved"] = "Settings saved",
        ["menu.saved.details"] = "Music: {0} &nbsp; Volume: {1}",
        ["menu.cancelled"] = "Changes not saved",
        ["chat.announce"] = "Round-end music: type {0} to turn it on/off and set the volume.",
        ["test.empty"] = "The track list is empty.",
        ["test.notfound"] = "Track {0} not found.",
        ["test.playing"] = "Playing only for you: {0}, volume {1}.",
        ["admin.noaccess"] = "No access.",
        ["next.usage"] = "Give a track number or name (cancel - remove the order). Ordered now: {0}",
        ["next.none"] = "none",
        ["next.cancelled"] = "Order cancelled.",
        ["next.notfound"] = "Track {0} is not in the list.",
        ["next.ordered"] = "Next round end: {0}",
    };

    private string T(CCSPlayerController? player, string key, params object[] args)
    {
        string text;
        try
        {
            text = player != null && player.IsValid ? Localizer.ForPlayer(player, key, args) : Localizer[key, args];
        }
        catch
        {
            text = key;
        }
        if (text == key && EnglishTexts.TryGetValue(key, out var english))
            text = args.Length == 0 ? english : string.Format(english, args);
        return text;
    }

    private static void Chat(CCSPlayerController p, string text) =>
        p.PrintToChat($" {ChatColors.Green}[RES]{ChatColors.Default} {text}");

    private void OnMenuCommand(CCSPlayerController? player, CommandInfo info)
    {
        var st = EnsurePlayer(player);
        if (st == null)
        {
            info.ReplyToCommand("[RES] this is a chat command for players: !res");
            return;
        }
        // !res opens the menu; !res while it is open closes it without saving.
        if (st.MenuOpen)
            CancelMenu(player!, st);
        else
            OpenMenu(player!, st);
    }

    private void OnTestCommand(CCSPlayerController? player, CommandInfo info)
    {
        var st = EnsurePlayer(player);
        if (st == null)
            return;
        string arg = info.ArgCount > 1 ? info.GetArg(1).Trim() : "";
        if (arg.Equals("stop", StringComparison.OrdinalIgnoreCase) || arg == "0")
        {
            StopFor(player!, st);
            return;
        }
        if (Server.CurrentTime - st.LastTest < TestCooldownSeconds && st.LastTest > 0f)
            return;
        st.LastTest = Server.CurrentTime;
        TestFor(player!, st, arg.Length == 0 ? null : arg);
    }

    private const float TestCooldownSeconds = 2f;

    // ------------------------------------------------------------------ settings menu
    // W/S - row, A/D - value (wraps around), E - confirm (on the "Confirm" row; on a value row
    // it works like D), R - close without saving. The player is frozen while the menu is open.

    private const int RowMusic = 0, RowVolume = 1, RowConfirm = 2, MenuRowCount = 3;

    private void OpenMenu(CCSPlayerController p, PlayerState st)
    {
        st.MenuOpen = true;
        st.MenuRow = RowMusic;
        st.PendingEnabled = st.Prefs.Enabled;
        st.PendingLevel = st.Prefs.Level;
        st.PrevButtons = ReadButtons(p); // keys already held when the menu opens don't count
        st.MenuLastInput = Server.CurrentTime;
        KeepFrozen(p, st);
        RenderMenu(p, st);
    }

    private void CloseMenu(CCSPlayerController p, PlayerState st, string notice, int seconds)
    {
        if (!st.MenuOpen)
            return;
        st.MenuOpen = false;
        Unfreeze(p, st);
        try { p.PrintToCenterHtml(notice, seconds); }
        catch (Exception e) { Debug($"center html failed: {e.Message}"); }
    }

    // Close without saving: a volume heard as a preview goes back to the saved one.
    private void CancelMenu(CCSPlayerController p, PlayerState st)
    {
        bool changed = st.PendingEnabled != st.Prefs.Enabled || st.PendingLevel != st.Prefs.Level;
        if (st.PlayingGuid != 0 && st.PendingLevel != st.Prefs.Level)
            SendVolume(p, st.PlayingGuid, SoundParams.EffectiveVolume(Config.Volume, st.Prefs.Level));
        CloseMenu(p, st, changed ? $"<font color='#AAAAAA'>{T(p, "menu.cancelled")}</font>" : " ", 1);
    }

    private void ConfirmMenu(CCSPlayerController p, PlayerState st)
    {
        st.Prefs.Enabled = st.PendingEnabled;
        st.Prefs.Level = Math.Clamp(st.PendingLevel, 1, 10);
        if (!st.Prefs.Enabled)
            StopFor(p, st);
        else if (st.PlayingGuid != 0)
            SendVolume(p, st.PlayingGuid, SoundParams.EffectiveVolume(Config.Volume, st.Prefs.Level));
        ApplyPrefs(st);
        string details = T(p, "menu.saved.details", OnOffHtml(p, st.Prefs.Enabled), $"<font color='#00FF7F'>{st.Prefs.Level}</font>");
        CloseMenu(p, st, $"<font color='#FFD700'>{T(p, "menu.saved")}</font><br>{details}", 2);
    }

    private string OnOffHtml(CCSPlayerController p, bool on) =>
        on ? $"<font color='#00FF7F'>{T(p, "menu.on")}</font>" : $"<font color='#FF5555'>{T(p, "menu.off")}</font>";

    private void ChangeValue(CCSPlayerController p, PlayerState st, int dir)
    {
        switch (st.MenuRow)
        {
            case RowMusic:
                st.PendingEnabled = !st.PendingEnabled;
                break;
            case RowVolume:
                st.PendingLevel = (st.PendingLevel - 1 + dir + 10) % 10 + 1; // 1..10, 10 -> 1 and 1 -> 10
                // Preview: a track that is playing right now changes volume at once.
                if (st.PlayingGuid != 0)
                    SendVolume(p, st.PlayingGuid, SoundParams.EffectiveVolume(Config.Volume, st.PendingLevel));
                break;
        }
    }

    private static PlayerButtons ReadButtons(CCSPlayerController p)
    {
        try { return p.Buttons; }
        catch { return 0; }
    }

    private void OnTick()
    {
        for (int slot = 0; slot < MaxSlots; slot++)
        {
            var st = _players[slot];
            if (st == null || !st.MenuOpen)
                continue;
            var p = Utilities.GetPlayerFromSlot(slot);
            if (!IsHuman(p) || p!.SteamID != st.SteamId)
            {
                st.MenuOpen = false;
                continue;
            }
            try
            {
                HandleMenuInput(p, st);
                if (!st.MenuOpen)
                    continue;
                KeepFrozen(p, st);
                RenderMenu(p, st);
            }
            catch (Exception e)
            {
                Debug($"menu tick failed for {p.PlayerName}: {e.Message}");
            }
        }
    }

    private void HandleMenuInput(CCSPlayerController p, PlayerState st)
    {
        PlayerButtons now = ReadButtons(p);
        PlayerButtons pressed = now & ~st.PrevButtons;
        st.PrevButtons = now;

        if (pressed == 0)
        {
            if (Config.MenuTimeout > 0f && Server.CurrentTime - st.MenuLastInput > Config.MenuTimeout)
                CancelMenu(p, st);
            return;
        }
        st.MenuLastInput = Server.CurrentTime;

        if ((pressed & PlayerButtons.Reload) != 0)
            CancelMenu(p, st);
        else if ((pressed & PlayerButtons.Forward) != 0)
            st.MenuRow = (st.MenuRow + MenuRowCount - 1) % MenuRowCount;
        else if ((pressed & PlayerButtons.Back) != 0)
            st.MenuRow = (st.MenuRow + 1) % MenuRowCount;
        else if ((pressed & PlayerButtons.Moveleft) != 0)
            ChangeValue(p, st, -1);
        else if ((pressed & PlayerButtons.Moveright) != 0)
            ChangeValue(p, st, +1);
        else if ((pressed & PlayerButtons.Use) != 0)
        {
            if (st.MenuRow == RowConfirm)
                ConfirmMenu(p, st);
            else
                ChangeValue(p, st, +1);
        }
    }

    private void RenderMenu(CCSPlayerController p, PlayerState st)
    {
        var sb = new StringBuilder();
        sb.Append($"<font class='fontSize-m' color='#FFD700'>{T(p, "menu.title")}</font><br>");

        AppendValueRow(sb, st.MenuRow == RowMusic, T(p, "menu.music"), OnOffHtml(p, st.PendingEnabled));

        string bar = $"<font color='#00FF7F'>{new string('■', st.PendingLevel)}</font><font color='#555555'>{new string('■', 10 - st.PendingLevel)}</font> {st.PendingLevel}";
        AppendValueRow(sb, st.MenuRow == RowVolume, T(p, "menu.volume"), bar);

        string confirm = T(p, "menu.confirm");
        sb.Append(st.MenuRow == RowConfirm
            ? $"<font color='#FFFFFF'>► </font><font color='#00FF7F'>[ {confirm} ]</font><br>"
            : $"<font color='#999999'>[ {confirm} ]</font><br>");

        sb.Append($"<font class='fontSize-s' color='#888888'>{T(p, "menu.hint")}</font>");
        p.PrintToCenterHtml(sb.ToString(), 1);
    }

    private static void AppendValueRow(StringBuilder sb, bool selected, string name, string value)
    {
        if (selected)
            sb.Append($"<font color='#FFFFFF'>► {name}: </font><font color='#FFD700'>◄</font> {value} <font color='#FFD700'>►</font><br>");
        else
            sb.Append($"<font color='#999999'>{name}: </font>{value}<br>");
    }

    // ------------------------------------------------------------------ freeze while the menu is open

    private static CCSPlayerPawn? AlivePawn(CCSPlayerController p)
    {
        var pawn = p.PlayerPawn.Value;
        return pawn != null && pawn.IsValid && pawn.LifeState == (byte)LifeState_t.LIFE_ALIVE ? pawn : null;
    }

    private static void SetMoveType(CCSPlayerPawn pawn, MoveType_t type)
    {
        pawn.MoveType = type;
        pawn.ActualMoveType = type;
        Utilities.SetStateChanged(pawn, "CBaseEntity", "m_MoveType");
    }

    // Checked every tick, so a player who respawns with the menu open is frozen again.
    private static void KeepFrozen(CCSPlayerController p, PlayerState st)
    {
        var pawn = AlivePawn(p);
        // Only on the ground (FL_ONGROUND): freezing in the air would let a player hang there.
        if (pawn != null && pawn.MoveType == MoveType_t.MOVETYPE_WALK && (pawn.Flags & 1u) != 0)
        {
            SetMoveType(pawn, MoveType_t.MOVETYPE_OBSOLETE);
            st.Frozen = true;
        }
    }

    private static void Unfreeze(CCSPlayerController p, PlayerState st)
    {
        if (!st.Frozen)
            return;
        st.Frozen = false;
        var pawn = AlivePawn(p);
        if (pawn != null && pawn.MoveType == MoveType_t.MOVETYPE_OBSOLETE)
            SetMoveType(pawn, MoveType_t.MOVETYPE_WALK);
    }

    // ------------------------------------------------------------------ admin commands
    // res_* are console commands (no "css_" prefix, so no chat command); !resnext is the chat alias of res_next.
    // Allowed from the server console / rcon, and for players matching AdminFlag or AdminSteamIds.

    private bool IsAdmin(CCSPlayerController? player)
    {
        if (player == null)
            return true;
        if (!player.IsValid)
            return false;
        // Only a SteamID confirmed by Steam counts: the plain SteamID is what the client claims.
        var authorized = player.AuthorizedSteamID;
        if (authorized != null)
        {
            string id = authorized.SteamId64.ToString();
            if (Config.AdminSteamIds.Any(s => s.Trim() == id))
                return true;
        }
        foreach (var flag in Config.AdminFlag.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (AdminManager.PlayerHasPermissions(player, flag))
                return true;
        return false;
    }

    private bool AdminOnly(CCSPlayerController? player, CommandInfo info)
    {
        if (IsAdmin(player))
            return true;
        info.ReplyToCommand("[RES] " + T(player, "admin.noaccess"));
        return false;
    }

    // Answer to whoever ran the command: server console, or the admin's console.
    private static void Reply(CCSPlayerController? player, CommandInfo info, string text)
    {
        Log(text);
        if (player != null)
            info.ReplyToCommand("[RES] " + text);
    }

    [ConsoleCommand("res_reload", "Round End Sound: reload the track list")]
    public void OnReloadCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!AdminOnly(player, info)) return;
        ReloadLists(out var msg);
        Reply(player, info, msg);
    }

    [ConsoleCommand("res_next", "Round End Sound: res_next <track|number> | cancel - track for the next round end")]
    public void OnNextCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!AdminOnly(player, info)) return;
        if (info.ArgCount < 2)
        {
            Reply(player, info, T(player, "next.usage", _nextTrack.Length == 0 ? T(player, "next.none") : _nextTrack));
            return;
        }
        string req = info.GetArg(1);
        if (req.Equals("cancel", StringComparison.OrdinalIgnoreCase))
        {
            _nextTrack = "";
            Reply(player, info, T(player, "next.cancelled"));
            return;
        }
        string? found = ResolveTrack(req);
        if (found == null)
        {
            Reply(player, info, T(player, "next.notfound", req));
            return;
        }
        _nextTrack = found;
        Reply(player, info, T(player, "next.ordered", found));
    }

    [ConsoleCommand("res_play", "Round End Sound: res_play [track|number] - play to everyone now (random without an argument)")]
    public void OnPlayCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!AdminOnly(player, info)) return;
        string? track;
        if (info.ArgCount < 2)
            track = AnyTrack();
        else
        {
            string req = info.GetArg(1);
            // A name that is not in the list is played as is (handy for testing other sound
            // events), but only if it is a safe name.
            track = ResolveTrack(req) ?? (req.All(char.IsDigit) || !Playlists.IsValidSoundName(req) ? null : req);
        }
        if (track == null)
        {
            Reply(player, info, info.ArgCount < 2 ? "the track list is empty" : $"track {info.GetArg(1)} is not in the list");
            return;
        }
        int n = PlayTrack(track);
        Reply(player, info, $"playing to everyone: {track}, listeners: {n}");
    }

    [ConsoleCommand("res_status", "Round End Sound: status")]
    public void OnStatusCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!AdminOnly(player, info)) return;
        int players = Utilities.GetPlayers().Count(IsHuman);
        Reply(player, info, $"enabled: {(Config.Enable ? 1 : 0)}, tracks: {_lists.Total}, players: {players}, saved settings: {_cookies.Count}, ordered: {(_nextTrack.Length == 0 ? "none" : _nextTrack)}");
        var recent = _random.History.Reverse().Take(10).ToList();
        Reply(player, info, $"recent tracks ({recent.Count}): {string.Join(", ", recent)}");
    }

    // ------------------------------------------------------------------ logging

    private static void Log(string text) => Console.WriteLine($"[RES] {text}");

    private void Debug(string text)
    {
        if (Config.Debug)
            Console.WriteLine($"[RES][debug] {text}");
    }
}
