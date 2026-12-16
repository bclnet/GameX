// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO World. Mobiles and Items are filled from the game socket once 0x1B arrives.
/// </summary>
public sealed class World {
    readonly EffectManager _effectManager;
    readonly AnimatedStaticsManager _animatedStatics = new();
    readonly List<UOMobileState> _actors = new();
    readonly List<UOItemState> _actorItems = new();
    readonly List<UOEquipState> _equip = new();
    readonly List<UOContainedState> _contents = new();
    readonly List<uint> _far = new();
    uint _timeToDelete;
    bool _staticsReady;

    public World() {
        WMapManager = new WorldMapEntityManager(this);
        CorpseManager = new CorpseManager(this);
        Party = new PartyManager(this);
        HouseManager = new HouseManager(this);
        WorldTextManager = new WorldTextManager(this);
        _effectManager = new EffectManager(this);
        MessageManager = new MessageManager(this);
        Journal = new JournalManager();
        MessageManager.MessageReceived += OnJournal;
        ContainerManager = new ContainerManager(this);
        IgnoreManager = new IgnoreManager(this);
        SkillsGroupManager = new SkillsGroupManager(this);
        ChatManager = new ChatManager(this);
        AuraManager = new AuraManager(this);
        TargetManager = new TargetManager(this);
        DelayedObjectClickManager = new DelayedObjectClickManager(this);
        BoatMovingManager = new BoatMovingManager(this);
        NameOverHeadManager = new NameOverHeadManager(this);
        HealthLines = new HealthLinesManager(this);
        Macros = new MacroManager(this);
        CommandManager = new CommandManager(this);
        InfoBars = new InfoBarManager(this);
    }

    public Dictionary<uint, object> Items { get; } = new();
    public Dictionary<uint, object> Mobiles { get; } = new();
    public string ServerName { get; set; } = "_";

    public HouseCustomizationManager CustomHouseManager;

    public WorldMapEntityManager WMapManager { get; }
    public CorpseManager CorpseManager { get; }
    public PartyManager Party { get; }
    public HouseManager HouseManager { get; }
    public WorldTextManager WorldTextManager { get; }
    public MessageManager MessageManager { get; }
    public JournalManager Journal { get; }
    public ContainerManager ContainerManager { get; }
    public IgnoreManager IgnoreManager { get; }
    public SkillsGroupManager SkillsGroupManager { get; }
    public ChatManager ChatManager { get; }
    public AuraManager AuraManager { get; }
    public TargetManager TargetManager { get; }
    public DelayedObjectClickManager DelayedObjectClickManager { get; }
    public BoatMovingManager BoatMovingManager { get; }
    public NameOverHeadManager NameOverHeadManager { get; }
    public HealthLinesManager HealthLines { get; }
    public MacroManager Macros { get; }
    public CommandManager CommandManager { get; }
    public InfoBarManager InfoBars { get; }

    /// <summary>This login only. Profile values stay in UOSettings. Logout clears these.</summary>
    public readonly HashSet<uint> OpenedCorpses = new();
    public bool Following;
    public uint FollowTarget;

    /// <summary>Copies the socket actors into Mobiles and Items. Ground rows stay container 0. Worn rows and one backpack level are added after that.</summary>
    public void RefreshActors() {
        UOLoginNet.CopyActors(_actors, _actorItems);
        Mobiles.Clear();
        Items.Clear();
        for (var i = 0; i < _actors.Count; i++) {
            var m = _actors[i];
            Mobiles[m.Serial] = new Mobile(m.Serial, m.Body, m.X, m.Y, m.Z, m.Direction, m.Notoriety, m.Flags, m.Hue);
        }
        for (var i = 0; i < _actorItems.Count; i++) {
            var it = _actorItems[i];
            Items[it.Serial] = new Item(it.Serial, it.Graphic, it.X, it.Y, it.Z, it.Hue, it.Count, 0, it.Direction);
        }
        for (var i = 0; i < _actors.Count; i++) {
            var m = _actors[i];
            UOLoginNet.CopyEquip(m.Serial, _equip);
            for (var e = 0; e < _equip.Count; e++) {
                var eq = _equip[e];
                if (Items.ContainsKey(eq.Serial)) continue;
                Items[eq.Serial] = new Item(eq.Serial, eq.Graphic, m.X, m.Y, m.Z, eq.Hue, 0, eq.Parent, eq.Layer);
            }
        }
        var pack = UOLoginNet.PlayerBackpack;
        if (pack != 0) {
            UOLoginNet.CopyContents(pack, _contents);
            for (var i = 0; i < _contents.Count; i++) {
                var row = _contents[i];
                if (Items.ContainsKey(row.Serial)) continue;
                Items[row.Serial] = new Item(row.Serial, row.Graphic, row.X, row.Y, 0, row.Hue, row.Amount, pack, 0);
            }
        }
    }

    /// <summary>Drops follow and the corpses this login already opened.</summary>
    public void ClearSession() {
        OpenedCorpses.Clear();
        Following = false;
        FollowTarget = 0;
        IdleAnimation.Reset();
    }

    public void StartFollowing(uint serial) {
        Following = true;
        FollowTarget = serial;
        object parent = null;
        if (Mobiles.TryGetValue(UOLoginNet.PlayerSerial, out var player)) parent = player;
        MessageManager.HandleMessage(parent, "Now following.", "", 0, MessageType.Regular, 3, 0);
    }

    public void StopFollowing() {
        if (!Following) return;
        Following = false;
        FollowTarget = 0;
        object parent = null;
        if (Mobiles.TryGetValue(UOLoginNet.PlayerSerial, out var player)) parent = player;
        MessageManager.HandleMessage(parent, "Stopped following.", "", 0, MessageType.Regular, 3, 0);
    }

    /// <summary>ClassicUO TryOpenCorpses. The queue is the session UseItemQueue. A corpse already opened is skipped.</summary>
    public void TryOpenCorpses(UseItemQueue queue, bool hidden) {
        if (queue == null || !UOSettings.GetBool("AutoOpenCorpses", false)) return;
        if (CorpseOpenBlocked(hidden)) return;
        var range = UOSettings.GetInt("AutoOpenCorpseRange", 2);
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        foreach (var entry in Items) {
            if (entry.Value is not Item item || !item.IsCorpse) continue;
            if (Math.Max(Math.Abs(item.X - px), Math.Abs(item.Y - py)) > range) continue;
            if (!OpenedCorpses.Add(item.Serial)) continue;
            queue.Add(item.Serial);
        }
    }

    /// <summary>ClassicUO CorpseOpenOptions. 1 and 3 block while targeting. 2 and 3 block while hidden.</summary>
    public static bool CorpseOpenBlocked(bool hidden) {
        var opt = UOSettings.GetInt("CorpseOpenOptions", 3);
        if ((opt == 1 || opt == 3) && UOLoginNet.HasTarget) return true;
        if ((opt == 2 || opt == 3) && hidden) return true;
        return false;
    }

    /// <summary>Rebuilds the actor snapshot, drops a death body whose group has no frames, drops rows past the view range, updates ally and party rows on the world map, then ticks effects, world text, static animation, and stale world-map rows.</summary>
    public void Update() {
        RefreshActors();
        DropEmptyDeaths();
        if (UOLoginNet.PlayerSerial != 0 && _timeToDelete < Time.Ticks) {
            _timeToDelete = Time.Ticks + 50;
            var px = UOLoginNet.PlayerX;
            var py = UOLoginNet.PlayerY;
            var range = UOLoginNet.ViewRange;
            var player = UOLoginNet.PlayerSerial;
            _far.Clear();
            foreach (var kv in Mobiles) {
                if (kv.Value is not Mobile m || m.Serial == player) continue;
                if (Math.Max(Math.Abs(m.X - px), Math.Abs(m.Y - py)) <= range) continue;
                if (Party != null && Party.Contains(m.Serial) || m.Notoriety == 1 || m.Notoriety == 2)
                    WMapManager.AddOrUpdate(m.Serial, m.X, m.Y, 0, UOLoginNet.MapIndex, false, null);
                _far.Add(m.Serial);
            }
            for (var i = 0; i < _far.Count; i++) Mobiles.Remove(_far[i]);
            _far.Clear();
            foreach (var kv in Items) {
                if (kv.Value is not Item it || !it.OnGround) continue;
                if (Math.Max(Math.Abs(it.X - px), Math.Abs(it.Y - py)) <= range) continue;
                _far.Add(it.Serial);
            }
            for (var i = 0; i < _far.Count; i++) Items.Remove(_far[i]);
        }
        foreach (var kv in Mobiles) {
            if (kv.Value is not Mobile m) continue;
            var ally = m.Notoriety == (byte)NotorietyFlag.Ally;
            if (!ally && (Party.Leader == 0 || !Party.Contains(m.Serial))) continue;
            var hp = 0;
            if (UOLoginNet.TryStatus(m.Serial, out var status) && status.Hits > 0 && status.HitsMax > 0)
                hp = status.Hits * 100 / status.HitsMax;
            WMapManager.AddOrUpdate(m.Serial, m.X, m.Y, hp, UOLoginNet.MapIndex, ally, UOLoginNet.NameOf(m.Serial));
        }
        _effectManager.Update();
        WorldTextManager.Update();
        WMapManager.RemoveUnupdatedWEntity();
        if (!_staticsReady) {
            _animatedStatics.Initialize();
            _staticsReady = true;
        }
        _animatedStatics.Process();
        DrainSpeech();
    }

    /// <summary>ClassicUO ProcessAnimation when the death group has no frames. A body whose direct group is still playing stays until StepAnim wraps.</summary>
    void DropEmptyDeaths() {
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null) return;
        _far.Clear();
        foreach (var kv in Mobiles) {
            if (kv.Value is not Mobile m || (m.Serial & 0x80000000) == 0) continue;
            if (!UOLoginNet.TryDirectAnim(m.Serial, out var group, out _)) continue;
            if (assets.TryFrameCount(m.Body, group, m.Direction & 7, out var count) && count > 0) continue;
            _far.Add(m.Serial);
        }
        for (var i = 0; i < _far.Count; i++) {
            var serial = _far[i];
            if (!UOLoginNet.DropDeathBody(serial)) continue;
            CorpseManager.Remove(0, serial);
            Mobiles.Remove(serial);
        }
        _far.Clear();
    }

    /// <summary>ClassicUO ChatOnMessageReceived. Command returns. A line with text is added to the journal.</summary>
    void OnJournal(object sender, MessageEventArgs e) {
        if (e.Type == MessageType.Command) return;
        var name = e.Name;
        var text = e.Text;
        var hue = e.Hue;
        switch (e.Type) {
            case MessageType.Regular:
            case MessageType.Limit3Spell:
                name = e.Parent == null || SerialOf(e.Parent) == 0 ? "System" : e.Name;
                text = e.Text;
                break;
            case MessageType.System:
            case MessageType.GmChat:
                name = string.IsNullOrEmpty(e.Name) || string.Equals(e.Name, "system", StringComparison.OrdinalIgnoreCase) ? "System" : e.Name;
                text = e.Text;
                break;
            case MessageType.Emote:
                name = e.Name;
                text = e.Text;
                if (e.Hue == 0) hue = (ushort)UOSettings.GetInt("EmoteHue", 0x0021);
                break;
            case MessageType.Label:
                if (e.Parent == null || SerialOf(e.Parent) == 0) name = "";
                else if (string.IsNullOrEmpty(e.Name)) name = "You see";
                else name = e.Name;
                text = e.Text;
                break;
            case MessageType.Spell:
                name = e.Name;
                text = e.Text;
                break;
            case MessageType.Party:
                text = e.Text;
                name = string.Format("[Party][{0}]", e.Name);
                hue = (ushort)UOSettings.GetInt("PartyMessageHue", 0x0044);
                break;
            case MessageType.Alliance:
                text = e.Text;
                name = string.Format("[Alliance][{0}]", e.Name);
                hue = (ushort)UOSettings.GetInt("AllyMessageHue", 0x0057);
                break;
            case MessageType.Guild:
                text = e.Text;
                name = string.Format("[Guild][{0}]", e.Name);
                hue = (ushort)UOSettings.GetInt("GuildMessageHue", 0x0044);
                break;
            default:
                text = e.Text;
                name = e.Name;
                hue = e.Hue;
                break;
        }
        if (string.IsNullOrEmpty(text)) return;
        uint? serial = e.Parent is Mobile || e.Parent is Item ? SerialOf(e.Parent) : null;
        Journal.Add(text, hue, name, serial, e.TextType, e.IsUnicode, e.Type);
    }

    /// <summary>Drains TakeSpeech into HandleMessage. Kind 1 is unicode talk, kind 2 is cliloc, kind 0 is the rest. OnJournal writes the journal.</summary>
    void DrainSpeech() {
        while (UOLoginNet.TakeSpeech(out var line)) {
            object parent = null;
            if (line.Serial != 0) {
                if (Mobiles.TryGetValue(line.Serial, out var mobile)) parent = mobile;
                else if (Items.TryGetValue(line.Serial, out var item)) parent = item;
            }
            var type = (MessageType)line.Type;
            byte font;
            bool unicode;
            var guildCheck = false;
            if (line.Kind == 1) {
                font = (byte)UOSettings.GetInt("ChatFont", 1);
                unicode = true;
                guildCheck = true;
            }
            else if (line.Kind == 2) {
                font = (byte)line.Font;
                unicode = true;
            }
            else {
                font = (byte)line.Font;
                unicode = line.Unicode;
            }
            var textType = SpeechTextType(guildCheck, type, line.Serial, line.Name, parent);
            MessageManager.HandleMessage(parent, line.Text, line.Name ?? "", line.Hue, type, font, textType, unicode, null);
        }
    }

    /// <summary>ClassicUO text type. SYSTEM is 1, OBJECT is 2, GUILD_ALLY is 3. The guild check is unicode talk only.</summary>
    static byte SpeechTextType(bool guildCheck, MessageType type, uint serial, string name, object parent) {
        if (guildCheck && (type == MessageType.Alliance || type == MessageType.Guild)) return 3;
        if (type == MessageType.System || serial == 0xFFFFFFFF || serial == 0
            || (string.Equals(name, "system", StringComparison.OrdinalIgnoreCase) && parent == null))
            return 1;
        if (parent != null) return 2;
        return 1;
    }

    static uint SerialOf(object parent) {
        if (parent is Mobile m) return m.Serial;
        if (parent is Item it) return it.Serial;
        return 0;
    }
}
