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
    readonly List<(uint serial, string name)> _partyMembers = new();
    uint _timeToDelete;
    uint _razorAckAt;
    bool _staticsReady;
    uint _appliedLastAttack;
    ushort _prevStr;
    ushort _prevDex;
    ushort _prevInt;
    int _partyRevision = -1;

    public World() {
        WMapManager = new WorldMapEntityManager(this);
        CorpseManager = new CorpseManager(this);
        UOLoginNet.CorpseObjectExists = serial => CorpseManager.Exists(0, serial);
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

    /// <summary>ClassicUO Player.Pathfinder. LoginScene assigns the live pathfinder.</summary>
    public Pathfinder Pathfinder { get; set; }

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
    public AnimatedStaticsManager AnimatedStatics => _animatedStatics;

    /// <summary>This login only. Profile values stay in UOSettings. Logout clears these.</summary>
    public readonly HashSet<uint> OpenedCorpses = new();
    public readonly HashSet<uint> ManualOpenedCorpses = new();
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
        ManualOpenedCorpses.Clear();
        Following = false;
        FollowTarget = 0;
        IdleAnimation.Reset();
        _appliedLastAttack = 0;
        _prevStr = 0;
        _prevDex = 0;
        _prevInt = 0;
        UOLoginNet.CorpseObjectExists = null;
        Party.Clear();
        CorpseManager.Clear();
        WMapManager.Clear();
        _razorAckAt = 0;
        HouseManager.Clear();
        Journal.Clear();
        WorldTextManager.Clear();
        SeasonManager.Clear();
        _effectManager.Clear();
        MovingEffect.Clear();
        _partyRevision = -1;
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
        if (CorpseOpenBlockedNow(hidden)) return;
        var range = UOSettings.GetInt("AutoOpenCorpseRange", 2);
        var px = UOLoginNet.RangeX;
        var py = UOLoginNet.RangeY;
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

    /// <summary>ClassicUO CorpseOpenOptions. Also blocks when 1 or 3 and TargetManager.IsTargeting.</summary>
    public bool CorpseOpenBlockedNow(bool hidden) {
        if (CorpseOpenBlocked(hidden)) return true;
        var opt = UOSettings.GetInt("CorpseOpenOptions", 3);
        if ((opt == 1 || opt == 3) && TargetManager.IsTargeting) return true;
        return false;
    }

    /// <summary>Rebuilds the actor snapshot, drops a death body whose group has no frames, drops rows past the view range, updates ally and party rows on the world map, then ticks effects, world text, static animation, and stale world-map rows.</summary>
    public void Update() {
        RefreshActors();
        // ClassicUO Mobile.ProcessAnimation calls ProcessFootstepsSound for every mobile. The player step sound stays on WalkerManager.Walk.
        WalkerManager.Live?.StepSounds();
        // ClassicUO 0xF6 and a finished boat step call House.Generate after the foundation tile moves.
        HouseManager.ReloadMoved();
        CloseBank();
        var splitDeny = UOLoginNet.TakeSplitDeny();
        if (splitDeny != 0)
            UIManager.GetGump<SplitMenuGump>(splitDeny)?.Dispose();
        if (UOLoginNet.TakePartyInviteClose())
            UIManager.GetGump<PartyInviteGump>()?.Dispose();
        CloseRangedGumps();
        CopyParty();
        ApplyLastAttack();
        DrainNameClicks();
        DropEmptyDeaths();
        if (UOLoginNet.PlayerSerial != 0 && _timeToDelete < Time.Ticks) {
            _timeToDelete = Time.Ticks + 50;
            var px = UOLoginNet.RangeX;
            var py = UOLoginNet.RangeY;
            var range = UOLoginNet.ViewRange;
            var player = UOLoginNet.PlayerSerial;
            _far.Clear();
            foreach (var kv in Mobiles) {
                if (kv.Value is not Mobile m || m.Serial == player) continue;
                if (Math.Max(Math.Abs(m.X - px), Math.Abs(m.Y - py)) <= range) continue;
                _far.Add(m.Serial);
            }
            for (var i = 0; i < _far.Count; i++) Mobiles.Remove(_far[i]);
            _far.Clear();
            foreach (var kv in Items) {
                if (kv.Value is not Item it || !it.OnGround) continue;
                // ClassicUO LoadMulti adds the house and places the visible multi.mul blocks.
                if (UOLoginNet.IsMulti(it.Serial) && !HouseManager.TryGetHouse(it.Serial, out _))
                    HouseManager.Add(it.Serial);
                else if (UOLoginNet.IsMulti(it.Serial))
                    HouseManager.LoadMulti(it.Serial);
                if (Math.Max(Math.Abs(it.X - px), Math.Abs(it.Y - py)) <= range) continue;
                if (UOLoginNet.IsMulti(it.Serial)) {
                    if (HouseManager.TryToRemove(it.Serial, range))
                        _far.Add(it.Serial);
                } else {
                    _far.Add(it.Serial);
                }
            }
            for (var i = 0; i < _far.Count; i++) Items.Remove(_far[i]);
        }
        while (PacketHandlers.TakeKrrios(out var k)) {
            if (k.Kind == 0) {
                WMapManager.SetACKReceived();
                WMapManager.SetEnable(true);
            }
            else if (k.Kind == 1)
                WMapManager.AddOrUpdate(k.Serial, k.X, k.Y, k.Hits, k.Map, k.IsGuild, null, true);
            else if (k.Kind == 2)
                WMapManager.RemoveUnupdatedWEntity();
            else if (k.Kind == 0xFE)
                _razorAckAt = Time.Ticks + 5000;
        }
        if (_razorAckAt != 0 && Time.Ticks >= _razorAckAt) {
            _razorAckAt = 0;
            UOLoginNet.Send(OutgoingPackets.Send_RazorACK());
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
        DrainStatsChanged();
        DrainSkillsChanged();
        DrainDamage();
        DrainRemovedHouses();
        DrainMapNames();
    }

    /// <summary>ClassicUO 0x0B. AddDamage looks up Mobiles then Items.</summary>
    void DrainDamage() {
        while (UOLoginNet.TakeDamage(out var serial, out var amount))
            WorldTextManager.AddDamage(serial, amount);
    }

    /// <summary>ClassicUO CharacterStatus. Print only when the previous strength is nonzero, the option is on, and the new 0x11 has a stat block.</summary>
    void DrainStatsChanged() {
        var serial = UOLoginNet.PlayerSerial;
        if (serial == 0 || !UOLoginNet.TryStatus(serial, out var status) || !status.HasStats) return;
        if (_prevStr != 0 && UOSettings.GetBool("ShowStatsChangedMessage", true)) {
            var deltaStr = status.Str - _prevStr;
            var deltaDex = status.Dex - _prevDex;
            var deltaInt = status.Int - _prevInt;
            if (deltaStr != 0)
                MessageManager.HandleMessage(null, string.Format("Your {0} has changed by {1}.  It is now {2}", "strength", deltaStr, status.Str), "System", 0x0170, MessageType.System, 3, 1, false);
            if (deltaDex != 0)
                MessageManager.HandleMessage(null, string.Format("Your {0} has changed by {1}.  It is now {2}", "dexterity", deltaDex, status.Dex), "System", 0x0170, MessageType.System, 3, 1, false);
            if (deltaInt != 0)
                MessageManager.HandleMessage(null, string.Format("Your {0} has changed by {1}.  It is now {2}", "intelligence", deltaInt, status.Int), "System", 0x0170, MessageType.System, 3, 1, false);
        }
        _prevStr = status.Str;
        _prevDex = status.Dex;
        _prevInt = status.Int;
    }

    /// <summary>ClassicUO 0x3A single update. Print only when the option is on and the tenths delta meets the stored threshold.</summary>
    void DrainSkillsChanged() {
        while (UOLoginNet.TakeSkillsChanged(out var name, out var oldTenths, out var newTenths)) {
            if (!UOSettings.GetBool("ShowSkillsChangedMessage", true)) continue;
            if (Math.Abs(newTenths - oldTenths) < UOSettings.GetInt("ShowSkillsChangedDeltaValue", 1)) continue;
            var oldValue = oldTenths / 10f;
            var change = newTenths / 10f - oldValue;
            MessageManager.HandleMessage(null, string.Format("Your skill in {0} has {1} by {2:F1}.  It is now {3:F1}.", name, change < 0 ? "decreased" : "increased", Math.Abs(change), oldValue + change), "System", 0x58, MessageType.System, 3, 1, false);
        }
    }

    /// <summary>ClassicUO DeleteObject. A removed multi drops its house. A 0x1D delete of a ground multi also refreshes the minimap.</summary>
    void DrainRemovedHouses() {
        while (UOLoginNet.TakeRemovedHouse(out var serial, out var mini)) {
            HouseManager.Remove(serial);
            if (mini) UIManager.GetGump<MiniMapGump>()?.RequestUpdateContents();
        }
    }

    /// <summary>ClassicUO UpdateName. A nonempty 0x98 name overwrites an existing world-map row.</summary>
    void DrainMapNames() {
        while (UOLoginNet.TakeMapName(out var serial, out var name)) {
            var wme = WMapManager.GetEntity(serial);
            if (wme != null && !string.IsNullOrEmpty(name)) wme.Name = name;
        }
    }

    /// <summary>ClassicUO AttackCharacter. 0xAA already stores LastAttack and requests status. Close the previous bar, then copy the serial onto TargetManager.</summary>
    void ApplyLastAttack() {
        var serial = UOLoginNet.LastAttack;
        if (serial == 0 || serial == _appliedLastAttack) return;
        UOLoginNet.CloseStatus(TargetManager.LastAttack);
        TargetManager.LastAttack = serial;
        _appliedLastAttack = serial;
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

    /// <summary>ClassicUO SingleClick for a newly stored mobile or corpse. The option picks which serials are sent. No popup.</summary>
    void DrainNameClicks() {
        while (UOLoginNet.TakeNameClick(out var serial, out var corpse)) {
            if (corpse) {
                if (UOSettings.GetBool("ShowNewCorpseNameIncoming", true))
                    UOLoginNet.Send(OutgoingPackets.Send_ClickRequest(serial));
            }
            else if (UOSettings.GetBool("ShowNewMobileNameIncoming", true))
                UOLoginNet.Send(OutgoingPackets.Send_ClickRequest(serial));
        }
    }

    /// <summary>Drains TakeSpeech into HandleMessage. Kind 1 is unicode talk, kind 2 is cliloc, kind 0 is the rest. OnJournal writes the journal.</summary>
    void DrainSpeech() {
        while (UOLoginNet.TakeSpeech(out var line)) {
            object parent = null;
            if (line.Serial != 0) {
                if (Mobiles.TryGetValue(line.Serial, out var mobile)) parent = mobile;
                else if (Items.TryGetValue(line.Serial, out var item)) parent = item;
                else if (UOLoginNet.TryContained(line.Serial, out var row))
                    parent = new Item(row.Serial, row.Graphic, row.X, row.Y, 0, row.Hue, row.Amount, row.Container, 0);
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

    /// <summary>Copies UOParty into PartyManager when the live revision changes. Party.ParsePacket is not called; it opens health bars.</summary>
    void CopyParty() {
        var rev = UOParty.Revision;
        if (rev == _partyRevision) return;
        _partyRevision = rev;
        UOParty.CopyMembers(_partyMembers);
        Party.Leader = UOParty.Leader;
        for (var i = 0; i < Party.Members.Length; i++) {
            var serial = i < _partyMembers.Count ? _partyMembers[i].serial : 0u;
            if (serial == 0) { Party.Members[i] = null; continue; }
            if (Party.Members[i] != null && Party.Members[i].Serial == serial) continue;
            Party.Members[i] = new PartyMember(this, serial);
        }
    }

    /// <summary>ClassicUO PlayerMobile.CloseBank. Layer 0x1D is the bank. The request is drained after RefreshActors so the equip snapshot is current.</summary>
    public void CloseBank() {
        if (!UOLoginNet.TakeCloseBank()) return;
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _equip);
        uint bank = 0;
        for (var i = 0; i < _equip.Count; i++) {
            if (_equip[i].Layer != 0x1D) continue;
            bank = _equip[i].Serial;
            break;
        }
        if (bank == 0 || !UOLoginNet.IsOpened(bank)) return;
        UOLoginNet.RemoveContainerItems(bank);
        UIManager.GetGump<ContainerGump>(bank)?.Dispose();
        UOLoginNet.ClearOpened(bank);
    }

    /// <summary>ClassicUO PlayerMobile.CloseRangedGumps. Presence uses the socket map because LoginScene updates UI before World.Update.</summary>
    public void CloseRangedGumps() {
        UOLoginNet.CopyActors(_actors, _actorItems);
        foreach (var gump in UIManager.Gumps) {
            if (gump.IsDisposed) continue;
            switch (gump) {
                case PaperdollGump _:
                case MapGump _:
                case SpellbookGump _:
                    if (!SocketPresent(gump.LocalSerial)) gump.Dispose();
                    break;
                case TradingGump _:
                case ShopGump _:
                case VendorGump _:
                    // ClassicUO Constants.MIN_VIEW_RANGE is 5. VendorGump is this client's 0x24 vendor window.
                    if (SocketDistance(gump.LocalSerial) > 5) gump.Dispose();
                    break;
                case ContainerGump _:
                    // ClassicUO Constants.MAX_CONTAINER_OPENED_ON_GROUND_RANGE is 3.
                    if (SocketDistance(gump.LocalSerial) > 3) gump.Dispose();
                    break;
            }
        }
    }

    /// <summary>True when the serial is a socket mobile, ground item, contained item, or worn item.</summary>
    bool SocketPresent(uint serial) {
        if (serial == 0) return false;
        for (var i = 0; i < _actors.Count; i++)
            if (_actors[i].Serial == serial) return true;
        for (var i = 0; i < _actorItems.Count; i++)
            if (_actorItems[i].Serial == serial) return true;
        return UOLoginNet.HasItem(serial);
    }

    /// <summary>Chebyshev distance from the player tile. A missing entity is int.MaxValue.</summary>
    int SocketDistance(uint serial) {
        if (!TrySocketTile(serial, out var x, out var y)) return int.MaxValue;
        return Math.Max(Math.Abs(x - UOLoginNet.RangeX), Math.Abs(y - UOLoginNet.RangeY));
    }

    /// <summary>Tile of a mobile or ground item. A contained or worn item uses the root mobile or ground item.</summary>
    bool TrySocketTile(uint serial, out int x, out int y) {
        x = y = 0;
        if (serial == 0) return false;
        for (var i = 0; i < _actors.Count; i++) {
            if (_actors[i].Serial != serial) continue;
            x = _actors[i].X;
            y = _actors[i].Y;
            return true;
        }
        for (var i = 0; i < _actorItems.Count; i++) {
            if (_actorItems[i].Serial != serial) continue;
            x = _actorItems[i].X;
            y = _actorItems[i].Y;
            return true;
        }
        if (!UOLoginNet.HasItem(serial)) return false;
        for (var i = 0; i < _actors.Count; i++) {
            var m = _actors[i];
            UOLoginNet.CopyEquip(m.Serial, _equip);
            var worn = _equip.ToArray();
            for (var e = 0; e < worn.Length; e++) {
                if (worn[e].Serial != serial && !InContents(worn[e].Serial, serial)) continue;
                x = m.X;
                y = m.Y;
                return true;
            }
        }
        for (var i = 0; i < _actorItems.Count; i++) {
            var it = _actorItems[i];
            if (!InContents(it.Serial, serial)) continue;
            x = it.X;
            y = it.Y;
            return true;
        }
        return false;
    }

    /// <summary>Walks CopyContents until serial is found under container.</summary>
    bool InContents(uint container, uint serial) {
        UOLoginNet.CopyContents(container, _contents);
        var n = _contents.Count;
        var rows = new UOContainedState[n];
        for (var i = 0; i < n; i++) rows[i] = _contents[i];
        for (var i = 0; i < n; i++) {
            if (rows[i].Serial == serial) return true;
            if (InContents(rows[i].Serial, serial)) return true;
        }
        return false;
    }
}
