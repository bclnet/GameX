// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GameX.EA.Netcode.UO;

/// <summary>
/// Login-socket result for LoginScene. Network thread posts; UI thread takes.
/// </summary>
public enum UOLoginPhase {
    ServersReady,
    CharactersReady,
    Failed,
    RelayInProgress,
    WorldEntered,
    LoggedOut
}

/// <summary>One graphic effect from 0x23, 0x70, 0xC0, or 0xC7. The view drains it.</summary>
public readonly struct UOGraphicEffect {
    public UOGraphicEffect(byte type, uint source, uint target, ushort graphic, ushort hue, ushort srcX, ushort srcY, sbyte srcZ, ushort targetX, ushort targetY, sbyte targetZ, byte speed, int duration, bool fixedDirection, bool explode) {
        Type = type;
        Source = source;
        Target = target;
        Graphic = graphic;
        Hue = hue;
        SrcX = srcX;
        SrcY = srcY;
        SrcZ = srcZ;
        TargetX = targetX;
        TargetY = targetY;
        TargetZ = targetZ;
        Speed = speed;
        Duration = duration;
        FixedDirection = fixedDirection;
        Explode = explode;
    }

    public byte Type { get; }
    public uint Source { get; }
    public uint Target { get; }
    public ushort Graphic { get; }
    public ushort Hue { get; }
    public ushort SrcX { get; }
    public ushort SrcY { get; }
    public sbyte SrcZ { get; }
    public ushort TargetX { get; }
    public ushort TargetY { get; }
    public sbyte TargetZ { get; }
    public byte Speed { get; }
    public int Duration { get; }
    public bool FixedDirection { get; }
    public bool Explode { get; }
}

/// <summary>One city row from the 0xA9 character list. LoginScene copies this into CityInfo.</summary>
public readonly struct UOCityState {
    public UOCityState(int index, string city, string building, string description, ushort x, ushort y, sbyte z, uint map, bool isNew) {
        Index = index;
        City = city ?? "";
        Building = building ?? "";
        Description = description ?? "";
        X = x;
        Y = y;
        Z = z;
        Map = map;
        IsNewCity = isNew;
    }

    public int Index { get; }
    public string City { get; }
    public string Building { get; }
    public string Description { get; }
    public ushort X { get; }
    public ushort Y { get; }
    public sbyte Z { get; }
    public uint Map { get; }
    public bool IsNewCity { get; }
}

/// <summary>
/// ClassicUO's first login socket. The first attempt is clear: 0xEF or a 4-byte seed, then 0x80, with no cipher.
/// A zero-byte close or a socket error tries once more with the login cipher. Login packets are not Huffman.
/// 0x5D switches this socket onto the Huffman game stream. Plain skips the game cipher too.
/// </summary>
public static class UOLoginNet {
    const int AsciiField = 30;
    const uint SeedWhenNotIpv4 = 0x7F000001;
    const int ReadWaitMs = 50;

    static readonly object Gate = new();
    static TcpClient _client;
    static int _runId;
    static string _password;
    static int? _select;
    static bool _have;
    static string[] _takeServers, _takeCharacters;
    static uint[] _serverAddresses = [];
    static string _takeMessage;
    static UOLoginPhase _takePhase;
    static int? _playIndex;
    static string _playName;
    static int? _deleteIndex;
    static readonly Queue<byte> _walks = new();
    static readonly Queue<byte> _serverWalks = new();
    static readonly uint[] _fastKeys = new uint[5];
    static readonly byte[] _sent = new byte[5];
    static readonly int[] _sentX = new int[5];
    static readonly int[] _sentY = new int[5];
    static int _sentCount;
    static int _unaccepted;
    static volatile bool _walkFailed;
    static bool _resyncSent;
    static readonly Dictionary<uint, UOMobileState> _mobiles = new();
    static readonly Dictionary<uint, UOItemState> _items = new();
    static readonly Dictionary<uint, UOEquipState> _equip = new();
    static readonly Dictionary<uint, UOContainedState> _contents = new();
    static readonly Dictionary<uint, UOStatusState> _status = new();
    static UOPlayerStats _playerStats;
    static bool _hasPlayerStats;
    // None 0, Pending 1, Received 2. Cleared with the rest of the login.
    static readonly Dictionary<uint, byte> _hitsRequest = new();
    static readonly Dictionary<uint, string> _names = new();
    static readonly Dictionary<uint, string> _titles = new();
    static readonly Dictionary<uint, Anim> _anims = new();
    // group below 0 is the stand wait. until is Time.Ticks plus the idle delay.
    static readonly Dictionary<uint, (int group, long until)> _idle = new();
    static readonly Dictionary<uint, MobileWalk> _walkQueue = new();
    static readonly List<uint> _walkSerials = new();
    static int _stepUntil;
    static bool _stepRun;
    static readonly List<UOSpeechState> _speech = new();
    static readonly Queue<UOSpeechState> _speechEvents = new();
    static readonly Queue<(uint serial, bool corpse)> _nameClicks = new();
    static readonly Queue<(byte season, byte music)> _seasonEvents = new();
    static readonly Queue<(bool reset, byte type, byte count, byte temp)> _weatherEvents = new();
    static readonly Queue<UOBoatMove> _boatSteps = new();
    static readonly Queue<(string text, ushort hue)> _says = new();
    static readonly Queue<uint> _uses = new();
    static readonly Queue<(uint serial, string title, byte flags)> _paperdolls = new();
    static readonly Queue<(uint serial, ushort gump)> _containers = new();
    static readonly Queue<UOGumpEvent> _gumps = new();
    static readonly Queue<UOMenu> _menus = new();
    static readonly Queue<UOPopupMenu> _popups = new();
    static readonly Queue<UOTextEntry> _entries = new();
    static readonly Queue<UOShop> _shops = new();
    static readonly Queue<UOTrade> _trades = new();
    static readonly Queue<UODye> _dyes = new();
    static readonly Queue<UOGraphicEffect> _effects = new();
    static readonly Queue<(uint serial, ushort body, ushort type, ushort action, byte mode)> _newAnims = new();
    static readonly Queue<(uint serial, ushort body, bool running)> _deathAnims = new();
    static readonly Queue<(uint corpse, uint mobile, byte direction, bool running)> _corpseAdds = new();
    static readonly Queue<(ushort index, ushort x, ushort y, bool positioned)> _sounds = new();
    static readonly Queue<(byte index, bool stop)> _songs = new();
    static readonly Queue<(uint attacker, uint defender)> _swings = new();
    static readonly Queue<uint> _spellbooks = new();
    static readonly Queue<uint> _vendors = new();
    static readonly Queue<byte[]> _out = new();
    static readonly Dictionary<ushort, UOSkillState> _skills = new();
    static readonly Dictionary<ushort, string> _skillNames = new();
    static readonly Dictionary<ushort, bool> _skillClickable = new();
    static readonly Queue<(string name, ushort oldTenths, ushort newTenths)> _skillChanges = new();
    static readonly Queue<(uint serial, ushort amount)> _damages = new();
    static bool _skillsRequested, _openSkills;
    static readonly Dictionary<uint, (byte flags, bool sa)> _health = new();
    static readonly Dictionary<uint, (string name, string data)> _props = new();
    static readonly Dictionary<uint, uint> _oplRev = new();
    static readonly Dictionary<uint, int> _oplNameCliloc = new();
    static readonly Dictionary<uint, int[]> _oplClilocs = new();
    static readonly List<uint> _cliloc = new();
    static readonly Dictionary<uint, (byte status, uint attacker)> _mobileStatus = new();
    static readonly List<UOPathPoint> _path = new();
    static readonly Dictionary<ushort, UOBuffState> _buffs = new();
    static readonly Dictionary<uint, (ushort x, ushort y)> _arrows = new();
    static readonly Queue<(bool display, uint serial, ushort x, ushort y)> _questArrows = new();
    static readonly HashSet<uint> _multis = new();
    static readonly HashSet<uint> _damageable = new();
    static readonly HashSet<uint> _opened = new();
    static bool _closeBank;
    static readonly Queue<(uint serial, bool mini)> _removedHouses = new();
    static readonly Queue<(uint serial, string name)> _mapNames = new();
    static readonly Queue<uint> _houseGenerate = new();
    static readonly Queue<uint> _removedBulletins = new();
    static readonly Queue<(uint board, uint msg)> _bulletinAdds = new();
    static readonly Dictionary<uint, UOCorpseEquip> _corpse = new();
    static readonly List<(uint corpse, uint mobile, byte direction, bool running)> _deaths = new();
    static readonly Queue<(uint kind, uint serial)> _windowClose = new();
    static readonly Queue<(uint serial, byte type)> _houseWindow = new();
    static readonly Dictionary<uint, (ushort graphic, ulong bits)> _bookBits = new();
    static readonly HashSet<ushort> _activeSpells = new();
    static readonly HashSet<uint> _dead = new();
    static bool _clearAbilities;
    static bool _refreshAbilities;
    static byte _strLock, _dexLock, _intLock, _speedMode;
    static readonly Dictionary<uint, int> _order = new();
    static int _orderNext;
    static int _revision;
    static uint _player;
    static ushort _pbody;
    static byte _prace;
    static int _lastSkill = 1;
    static int _lastSpell = 1;
    static int _px, _py, _pz;
    static int _rangeX, _rangeY;
    static byte _pdir;
    static uint _auth;
    static byte _seq;
    static bool _inWorld;
    static bool _gameStream;
    static bool _postedWorld, _chatSent, _loginComplete;
    static volatile bool _gameReady;
    static UOHuffman _huff = new();
    static int _mapIndex;
    static int _nextWalk;
    static bool _create;
    static bool _createFemale;
    static int _createSlot;
    static string _createName;
    static byte[] _ack;
    static bool _entered;
    static string _versionText = "";
    static string _language = "ENU";
    static int _windowWidth = 600, _windowHeight = 480;
    static ClientVersion _clientVersion;
    static byte _overall, _personal, _season, _music;
    // ClassicUO World.ClientViewRange starts at Constants.MAX_VIEW_RANGE.
    static byte _viewRange = 24;
    static uint _features;
    static int _loginDelayMin, _loginDelayMax;
    static uint _clientFlags;
    static bool _clientFlagsSet;
    static UOCityState[] _cities;
    static bool _disconnectRequested;
    static bool _target, _prompt, _promptUnicode, _war;
    static byte _targetKind, _targetType, _noto = 1, _weather, _wcount, _wtemp, _song, _pingIdx;
    static uint _targetId, _hold, _lastAttack, _splitDeny;
    static bool _partyInviteClose;
    static ulong _promptId;
    static ushort _sound;
    static bool _deathMusic;
    static bool _deathScreen;
    static int _nextPing, _targetedAt, _pingSent;
    static uint _pingMs;
    static readonly uint[] _pings = new uint[5];
    static readonly string[] DenyText = {
        "You can not pick that up.",
        "That is too far away.",
        "That is out of sight.",
        "That item does not belong to you.  You'll have to steal it.",
        "You are already holding an item.",
    };

    /// <summary>Stand height for a predicted step. Set from the UO asset slot. Null keeps the current Z.</summary>
    public static Func<int, int, int, int> StepHeight;

    /// <summary>Opens the map pack for 0xBF subcommand 0x0008. Set from the UO asset slot.</summary>
    public static Action<int> FacetSwitch;

    /// <summary>0xBF subcommand 0x0018. Set from the UO project. Null until that slot assigns it. True when a block was patched.</summary>
    public static Func<byte[], int, int, bool> MapPatch;

    /// <summary>True when 0x1D names a corpse object. Set from the UO project. Null keeps the current delete.</summary>
    public static Func<uint, bool> CorpseObjectExists;

    /// <summary>Connect or protocol failure.</summary>
    public static string LastError { get; private set; }

    static bool _failDisconnect;

    /// <summary>ClassicUO OnNetClientDisconnected runs for a socket close. A login reject is a different Fail.</summary>
    public static bool LastFailDisconnect { get { lock (Gate) return _failDisconnect; } }

    /// <summary>ClassicUO LoginScene.Update retries only while the socket is closed.</summary>
    public static bool IsConnected {
        get {
            lock (Gate) {
                try { return _client != null && _client.Connected; }
                catch { return false; }
            }
        }
    }

    /// <summary>True after the seed and the 0x80 have been written.</summary>
    public static bool Started => _started;
    static volatile bool _started;

    /// <summary>
    /// Opens the login server on a background thread and writes the seed and the account packet.
    /// plain is Options encryption 0: the 0x80 stays clear and the game stream stays Huffman only.
    /// A null or empty host returns without throwing.
    /// </summary>
    public static void Begin(string host, int port, string account, string password, ClientVersion version, string versionText = null, bool plain = true, string language = null, int windowWidth = 600, int windowHeight = 480) {
        if (string.IsNullOrEmpty(host)) return;
        if (version == 0) {
            _started = false;
            LastError = "client version is missing";
            Post(UOLoginPhase.Failed, message: LastError);
            return;
        }
        UOGamePackets.UseVersion(version);
        _started = false;
        LastError = null;
        var id = Interlocked.Increment(ref _runId);
        TcpClient previous;
        lock (Gate) {
            _select = null;
            _playIndex = null;
            _playName = null;
            _deleteIndex = null;
            _walks.Clear();
            _serverWalks.Clear();
            ResetWalker();
            Array.Clear(_fastKeys, 0, _fastKeys.Length);
            _mobiles.Clear();
            _walkQueue.Clear();
            _items.Clear();
            _multis.Clear();
            _damageable.Clear();
            _removedHouses.Clear();
            _mapNames.Clear();
            _houseGenerate.Clear();
            _removedBulletins.Clear();
            _bulletinAdds.Clear();
            _equip.Clear();
            _contents.Clear();
            _opened.Clear();
            _closeBank = false;
            _status.Clear();
            _playerStats = default;
            _hasPlayerStats = false;
            _hitsRequest.Clear();
            _names.Clear();
            _titles.Clear();
            _speech.Clear();
            _says.Clear();
            _uses.Clear();
            _paperdolls.Clear();
            _containers.Clear();
            _gumps.Clear();
            _menus.Clear();
            _popups.Clear();
            _entries.Clear();
            _shops.Clear();
            _trades.Clear();
            _dyes.Clear();
            _effects.Clear();
            _newAnims.Clear();
            _deathAnims.Clear();
            _corpseAdds.Clear();
            _sounds.Clear();
            _songs.Clear();
            _swings.Clear();
            _speechEvents.Clear();
            _nameClicks.Clear();
            _seasonEvents.Clear();
            _weatherEvents.Clear();
            _boatSteps.Clear();
            SmoothBoat = false;
            _spellbooks.Clear();
            _vendors.Clear();
            _out.Clear();
            _target = _prompt = _promptUnicode = _war = false;
            _targetKind = _targetType = _weather = _wcount = _wtemp = _song = _pingIdx = 0;
            _noto = 1;
            _targetId = _hold = _lastAttack = _splitDeny = 0;
            _partyInviteClose = false;
            _promptId = 0;
            _sound = 0;
            _deathMusic = false;
            _deathScreen = false;
            _chatSent = _loginComplete = false;
            _nextPing = _targetedAt = _pingSent = 0;
            _pingMs = 0;
            Array.Clear(_pings, 0, _pings.Length);
            _skills.Clear();
            _skillNames.Clear();
            _skillClickable.Clear();
            _skillChanges.Clear();
            _damages.Clear();
            _skillsRequested = _openSkills = false;
            _health.Clear();
            _props.Clear();
            _oplRev.Clear();
            _oplNameCliloc.Clear();
            _oplClilocs.Clear();
            _cliloc.Clear();
            _mobileStatus.Clear();
            _path.Clear();
            _buffs.Clear();
            _arrows.Clear();
            _questArrows.Clear();
            _corpse.Clear();
            _deaths.Clear();
            _idle.Clear();
            _windowClose.Clear();
            _houseWindow.Clear();
            _bookBits.Clear();
            PacketHandlers.ClearCustomRevision();
            _activeSpells.Clear();
            _dead.Clear();
            _clearAbilities = false;
            _refreshAbilities = false;
            _strLock = _dexLock = _intLock = _speedMode = 0;
            foreach (var anim in _anims.Values) anim.Hold = false;
            _order.Clear();
            _create = false;
            _deleteIndex = null;
            _ack = null;
            _entered = false;
            _versionText = string.IsNullOrWhiteSpace(versionText) ? "" : versionText.Trim();
            _language = string.IsNullOrWhiteSpace(language) ? "ENU" : language;
            // ClassicUO GameScene.Load copies GameWindowSize onto Camera.Bounds with Math.Max(0, ...).
            _windowWidth = Math.Max(0, windowWidth);
            _windowHeight = Math.Max(0, windowHeight);
            _clientVersion = version;
            // ClassicUO World.Clear resets light and season. It does not reset ClientViewRange.
            _overall = _personal = _season = _music = 0;
            _features = 0;
            _clientFlags = 0;
            _clientFlagsSet = false;
            _cities = null;
            _disconnectRequested = false;
            _player = 0;
            _pbody = 0;
            _prace = 0;
            _px = _py = _pz = 0;
            _rangeX = _rangeY = 0;
            _pdir = 0;
            _mapIndex = 0;
            _nextWalk = 0;
            _revision++;
            previous = _client;
            _client = null;
        }
        previous?.Close();
        FacetSwitch?.Invoke(0);
        Task.Run(() => Connect(host, port, account, password, version, id, plain));
    }

    /// <summary>
    /// True once per new network result. Call from the UI thread. The network thread does not touch the scene.
    /// </summary>
    public static bool Take(out string[] servers, out string[] characters, out string message, out UOLoginPhase phase) {
        lock (Gate) {
            if (!_have) {
                servers = null;
                characters = null;
                message = null;
                phase = default;
                return false;
            }
            _have = false;
            servers = _takeServers;
            characters = _takeCharacters;
            message = _takeMessage;
            phase = _takePhase;
            _takeServers = null;
            _takeCharacters = null;
            _takeMessage = null;
            return true;
        }
    }

    /// <summary>ClassicUO city rows from the last 0xA9. Old-city descriptions stay empty until LoginScene reads citytext.enu.</summary>
    public static UOCityState[] CopyCities() {
        lock (Gate) {
            if (_cities == null) return [];
            var copy = new UOCityState[_cities.Length];
            Array.Copy(_cities, copy, _cities.Length);
            return copy;
        }
    }

    /// <summary>
    /// Queues a 3-byte 0xA0 for the network thread.
    /// </summary>
    public static void SelectServer(int index) {
        lock (Gate) _select = index;
    }

    /// <summary>Queues 0x5D. The network thread sends it. Does not open a socket.</summary>
    public static void SelectCharacter(int index, string name) {
        lock (Gate) {
            _playIndex = index;
            _playName = name ?? "";
        }
    }

    /// <summary>Queues 0x83. The network thread sends it on the game socket before 0x5D. Does not open a socket.</summary>
    public static void DeleteCharacter(int index) {
        lock (Gate) _deleteIndex = index;
    }

    /// <summary>Queues 0x00 or 0xF8. The network thread sends it on the game socket. No password is written.</summary>
    public static void CreateCharacter(string name, bool female, int slot) {
        if (string.IsNullOrWhiteSpace(name)) return;
        lock (Gate) {
            _createName = name.Trim();
            _createFemale = female;
            _createSlot = slot;
            _create = true;
        }
    }

    /// <summary>Queues 0xAD once the world is up. Hue defaults to 0x02B2.</summary>
    public static void Say(string text, ushort hue = 0x02B2) {
        if (!_gameReady || string.IsNullOrWhiteSpace(text)) return;
        lock (Gate) {
            if (_says.Count >= 4) return;
            _says.Enqueue((text.Trim(), hue));
        }
    }

    /// <summary>Queues 0x06. Double-click a mobile for the paperdoll, or a container for its contents.</summary>
    public static void Use(uint serial) {
        if (!_gameReady || serial == 0) return;
        lock (Gate) {
            if (_uses.Count >= 8) return;
            _uses.Enqueue(serial);
        }
    }

    /// <summary>0xBF subcommand 0x0013. Nine bytes. Ignored until the game stream is up.</summary>
    public static void RequestPopup(uint serial) {
        if (!_gameReady) return;
        lock (Gate) _out.Enqueue(UOGamePackets.RequestPopup(serial));
    }

    /// <summary>0xBF subcommand 0x0015. Eleven bytes. Ignored until the game stream is up.</summary>
    public static void ReplyPopup(uint serial, ushort index) {
        if (!_gameReady) return;
        lock (Gate) _out.Enqueue(UOGamePackets.ReplyPopup(serial, index));
    }

    /// <summary>0x12 command 0x24. Ignored until the game stream is up.</summary>
    public static void UseSkill(int index) {
        if (index >= 0) lock (Gate) _lastSkill = index;
        if (!_gameReady) return;
        lock (Gate) _out.Enqueue(UOGamePackets.UseSkill(index));
    }

    /// <summary>0xBF 0x001C from client 6.0.14.2, otherwise 0x12 command 0x56. Ignored until the game stream is up.</summary>
    public static void CastSpell(int index) {
        if (index >= 0) lock (Gate) _lastSpell = index;
        if (!_gameReady) return;
        lock (Gate) _out.Enqueue(UOGamePackets.CastSpell(index));
    }

    public static Action<byte> WalkFailHook;
    public static Action WalkResetHook;
    public static Action<byte> WalkConfirmHook;
    public static Action<byte, int, int, sbyte> WalkDenyHook;

    /// <summary>Queues 0x02 once the game stream is up. Ignored before 0x5D. A bad confirm stops the queue until 0x20 or 0x21.</summary>
    public static void Walk(byte direction) {
        if (!_gameReady || _walkFailed) return;
        lock (Gate) {
            if (_walks.Count >= 4) return;
            _walks.Enqueue(direction);
        }
    }

    /// <summary>Sends one 0x02. ClassicUO does not write Player.X here; ProcessSteps copies the step when the delay elapses.</summary>
    public static bool CommitWalk(byte direction, int x, int y, int z) {
        if (!_gameReady || _walkFailed) return false;
        lock (Gate) {
            if (_unaccepted >= 5) return false;
            var key = UOGamePackets.TakeFastWalk(_fastKeys);
            var seq = _seq;
            if (_seq == 0xFF) _seq = 1;
            else _seq++;
            _out.Enqueue(OutgoingPackets.Send_WalkRequest(direction, seq, false, key));
            _unaccepted++;
            var facing = (byte)(direction & 7);
            var turn = facing != (_pdir & 7);
            var run = (direction & 0x80) != 0;
            _stepRun = !turn && run;
            var now = Environment.TickCount;
            _stepUntil = turn ? now : unchecked(now + (Mounted() ? (run ? 100 : 200) : (run ? 200 : 400)));
            if (_sentCount < _sent.Length) {
                _sent[_sentCount] = seq;
                _sentX[_sentCount] = x;
                _sentY[_sentCount] = y;
                _sentCount++;
            }
        }
        return true;
    }

    /// <summary>ClassicUO ProcessSteps copies the finished step into Player.X.</summary>
    public static void ApplyWalkPosition(int x, int y, int z, byte dir) {
        lock (Gate) {
            _px = x;
            _py = y;
            _pz = z;
            _pdir = (byte)(dir & 7);
            if (_player != 0 && _mobiles.TryGetValue(_player, out var m))
                _mobiles[_player] = new UOMobileState(_player, m.Body, _px, _py, _pz, _pdir, m.Notoriety, m.Flags, m.Hue);
            _revision++;
        }
    }

    public static bool PlayerMounted() => Mounted();

    public static uint PlayerSerial { get { lock (Gate) return _player; } }
    public static ushort PlayerBody { get { lock (Gate) return _pbody; } }
    public static byte PlayerRace { get { lock (Gate) return _prace; } }
    /// <summary>ClassicUO GameActions.LastSkillIndex. UseSkill stores the index. Starts at 1.</summary>
    public static int LastSkill { get { lock (Gate) return _lastSkill; } }
    /// <summary>ClassicUO GameActions.LastSpellIndex. CastSpell stores the index. Starts at 1.</summary>
    public static int LastSpell { get { lock (Gate) return _lastSpell; } }
    public static int PlayerX { get { lock (Gate) return _px; } }
    public static int PlayerY { get { lock (Gate) return _py; } }
    public static int PlayerZ { get { lock (Gate) return _pz; } }
    /// <summary>ClassicUO World.RangeSize. Predict does not move this. Distance readers use it.</summary>
    public static int RangeX { get { lock (Gate) return _rangeX; } }
    public static int RangeY { get { lock (Gate) return _rangeY; } }
    public static int MapIndex { get { lock (Gate) return _mapIndex; } }
    public static byte OverallLight { get { lock (Gate) return _overall; } }
    public static byte PersonalLight { get { lock (Gate) return _personal; } }
    public static byte Season { get { lock (Gate) return _season; } }
    public static byte SeasonMusic { get { lock (Gate) return _music; } }
    public static byte ViewRange { get { lock (Gate) return _viewRange; } }

    /// <summary>ClassicUO MacroManager writes World.ClientViewRange. The enter burst sends that value. A macro does not send 0xC8.</summary>
    public static void SetClientViewRange(byte range) {
        if (range < 5) range = 5;
        else if (range > 24) range = 24;
        lock (Gate) _viewRange = range;
    }
    public static uint Features { get { lock (Gate) return _features; } }

    /// <summary>ClassicUO ClientFeatures.Flags from the 0xA9 character list. Features stays the 0xB9 locked flags.</summary>
    public static uint ClientFlags { get { lock (Gate) return _clientFlags; } }

    /// <summary>ClassicUO ClientFeatures.TooltipsEnabled. True until 0xA9 SetFlags. Then flag 0x20 and CV_308Z.</summary>
    public static bool TooltipsEnabled {
        get {
            lock (Gate) {
                if (!_clientFlagsSet) return true;
                return (_clientFlags & 0x20) != 0 && _clientVersion >= ClientVersion.CV_308Z;
            }
        }
    }

    /// <summary>ClassicUO ClientFeatures.PopupEnabled. Flag 0x08.</summary>
    public static bool PopupEnabled { get { lock (Gate) return (_clientFlags & 0x08) != 0; } }

    /// <summary>ClassicUO ClientFeatures.PaperdollBooks. Flag 0x20, with no version gate.</summary>
    public static bool PaperdollBooks { get { lock (Gate) return (_clientFlags & 0x20) != 0; } }

    /// <summary>ClassicUO ClientFeatures.MaxChars. One slot is 0x04, seven is 0x1000, six is 0x40, otherwise 5.</summary>
    public static uint MaxChars {
        get {
            lock (Gate) {
                if ((_clientFlags & 0x04) != 0) return 1;
                if ((_clientFlags & 0x1000) != 0) return 7;
                if ((_clientFlags & 0x40) != 0) return 6;
                return 5;
            }
        }
    }

    /// <summary>ClassicUO RequestQuitGame. 0x02 is CLF_OWERWRITE_CONFIGURATION_BUTTON: send 0xD1 and wait. Otherwise leave locally.</summary>
    public static void RequestQuit() {
        if ((ClientFlags & 0x02) != 0) {
            lock (Gate) _disconnectRequested = true;
            Send(OutgoingPackets.Send_LogoutNotification());
            return;
        }
        LeaveLocal();
    }

    /// <summary>ClassicUO NetClient.Socket.Disconnect. Closes the socket and posts LoggedOut.</summary>
    public static void Disconnect() => LeaveLocal();

    public static byte PlayerDirection { get { lock (Gate) return _pdir; } }

    /// <summary>True while a step is in flight. run is ClassicUO's direction bit 0x80.</summary>
    public static bool MobileMoving(uint serial, out bool run) {
        lock (Gate) {
            if (serial == _player) {
                run = _stepRun;
                return unchecked(Environment.TickCount - _stepUntil) < 0;
            }
            if (_walkQueue.TryGetValue(serial, out var walk) && (walk.Steps.Count > 0 || walk.OffsetX != 0 || walk.OffsetY != 0)) {
                run = walk.Steps.Count > 0 ? walk.Steps[0].Run : false;
                return true;
            }
            run = false;
            return false;
        }
    }

    /// <summary>ClassicUO Mobile.ProcessSteps for every non-player with queued steps. LoginScene calls this.</summary>
    public static void ProcessMobileSteps() {
        lock (Gate) {
            _walkSerials.Clear();
            foreach (var serial in _walkQueue.Keys) _walkSerials.Add(serial);
            for (var i = 0; i < _walkSerials.Count; i++)
                ProcessOneMobile(_walkSerials[i]);
        }
    }

    /// <summary>Pixel offset toward the queued dest. Player serial is WalkerManager.</summary>
    public static bool TryMobileOffset(uint serial, out int ox, out int oy, out bool run) {
        lock (Gate) {
            ox = oy = 0;
            run = false;
            if (serial == _player) return false;
            if (!_walkQueue.TryGetValue(serial, out var walk)) return false;
            ox = walk.OffsetX;
            oy = walk.OffsetY;
            if (walk.Steps.Count > 0) run = walk.Steps[0].Run;
            return walk.Steps.Count > 0 || ox != 0 || oy != 0;
        }
    }

    /// <summary>0x6E state. fromServer is false until that packet, and again after its repeats finish.</summary>
    public static void TryServerAnim(uint serial, out bool fromServer, out ushort raw, out byte frame) {
        lock (Gate) {
            if (_anims.TryGetValue(serial, out var anim)) {
                fromServer = anim.FromServer;
                raw = anim.Raw;
                frame = anim.Frame;
                return;
            }
        }
        fromServer = false;
        raw = 0;
        frame = 0;
    }

    /// <summary>0xAF death group. True only while Direct is set. The group is not run through ReplacedAction.</summary>
    public static bool TryDirectAnim(uint serial, out ushort group, out byte frame) {
        lock (Gate) {
            if (_anims.TryGetValue(serial, out var anim) && anim.Direct) {
                group = anim.Raw;
                frame = anim.Frame;
                return true;
            }
        }
        group = 0;
        frame = 0;
        return false;
    }

    /// <summary>ClassicUO Mobile idle fidget. group below 0 is the stand wait. untilTicks is Time.Ticks plus the delay.</summary>
    public static void NoteIdle(uint serial, int group, long untilTicks) {
        lock (Gate) _idle[serial] = (group, untilTicks);
    }

    /// <summary>The stored fidget group. False when this serial is waiting on the stand group.</summary>
    public static bool TryIdle(uint serial, out int group) {
        lock (Gate) {
            if (_idle.TryGetValue(serial, out var row) && row.group >= 0) {
                group = row.group;
                return true;
            }
        }
        group = 0;
        return false;
    }

    /// <summary>ClassicUO Mobile.ProcessAnimation. The first call holds frame 0 for one interval. A death serial (bit 0x80000000) that wraps with FromServer clear is removed. No packet is sent.</summary>
    public static bool StepAnim(uint serial, int fileFrames) {
        if (fileFrames <= 0) return false;
        var now = Environment.TickCount;
        lock (Gate) {
            if (!_anims.TryGetValue(serial, out var anim)) {
                _anims[serial] = new Anim { Next = unchecked(now + 80) };
                return false;
            }
            if (anim.Hold) return false;
            if (unchecked(now - anim.Next) < 0) return false;
            var delay = anim.FromServer ? 80 + 80 * (anim.Delay + 1) : 80;
            if (anim.FromServer) {
                var idx = anim.Frame + (anim.Forward ? 1 : -1);
                var limit = anim.PacketFrames == 0 ? fileFrames : anim.PacketFrames;
                var wrapped = false;
                if (anim.Forward && idx >= limit) { idx = 0; wrapped = true; }
                else if (!anim.Forward && idx < 0) { idx = fileFrames - 1; wrapped = true; }
                if (wrapped && anim.Repeats != 0) {
                    anim.Repeats--;
                    if (anim.Repeats == 0) {
                        if (anim.Repeat) { anim.Repeats = anim.RepeatReset; anim.Repeat = false; }
                        else anim.FromServer = false;
                    }
                }
                anim.Frame = (byte)((idx % fileFrames + fileFrames) % fileFrames);
            }
            else {
                var idx = anim.Frame + 1;
                if (idx >= fileFrames) {
                    idx = 0;
                    anim.Direct = false;
                    if ((serial & 0x80000000) != 0 && DropDeathBodyLocked(serial)) return true;
                }
                anim.Frame = (byte)idx;
            }
            anim.Next = unchecked(now + delay);
        }
        return false;
    }

    /// <summary>ClassicUO RemoveMobile for a death body. The corpse item stays. Worn rows parented to this serial are dropped. No packet is sent.</summary>
    public static bool DropDeathBody(uint serial) {
        if ((serial & 0x80000000) == 0) return false;
        lock (Gate) return DropDeathBodyLocked(serial);
    }

    static bool DropDeathBodyLocked(uint serial) {
        if ((serial & 0x80000000) == 0 || !_mobiles.Remove(serial)) return false;
        List<uint> worn = null;
        foreach (var kv in _equip)
            if (kv.Value.Parent == serial) (worn ??= new List<uint>()).Add(kv.Key);
        if (worn != null)
            foreach (var key in worn) _equip.Remove(key);
        _anims.Remove(serial);
        _revision++;
        return true;
    }

    public static int WorldRevision { get { lock (Gate) return _revision; } }

    public static void CopyActors(List<UOMobileState> mobiles, List<UOItemState> items) {
        lock (Gate) {
            mobiles.Clear();
            items.Clear();
            foreach (var m in _mobiles.Values) mobiles.Add(m);
            foreach (var it in _items.Values) items.Add(it);
        }
    }

    public static void CopySpeech(List<UOSpeechState> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var line in _speech) dest.Add(line);
        }
    }

    /// <summary>One queued speech line. False when the queue is empty.</summary>
    public static bool TakeSpeech(out UOSpeechState line) {
        lock (Gate) {
            if (_speechEvents.Count == 0) {
                line = default;
                return false;
            }
            line = _speechEvents.Dequeue();
            return true;
        }
    }

    /// <summary>One newly stored mobile or corpse serial. False when the queue is empty. Corpse is graphic 0x2006.</summary>
    public static bool TakeNameClick(out uint serial, out bool corpse) {
        lock (Gate) {
            if (_nameClicks.Count == 0) {
                serial = 0;
                corpse = false;
                return false;
            }
            (serial, corpse) = _nameClicks.Dequeue();
            return true;
        }
    }

    /// <summary>ClassicUO UseSmoothBoatMovement. The 0xF6 handler reads this before it snaps the tile.</summary>
    public static bool SmoothBoat;

    /// <summary>One smooth 0xF6. False when the queue is empty. The handler enqueues only when SmoothBoat is set.</summary>
    public static bool TakeBoatStep(out UOBoatMove boat) {
        lock (Gate) {
            if (_boatSteps.Count == 0) {
                boat = default;
                return false;
            }
            boat = _boatSteps.Dequeue();
            return true;
        }
    }

    /// <summary>ClassicUO writes the tile when a smooth boat step finishes. A missing record stays.</summary>
    public static void PlaceBoatTile(uint serial, int x, int y, int z) {
        lock (Gate) {
            var changed = false;
            if (_items.TryGetValue(serial, out var item)) {
                _items[serial] = new UOItemState(serial, item.Graphic, x, y, z, item.Count, item.Direction, item.Hue, item.Flags);
                changed = true;
            }
            if (_mobiles.TryGetValue(serial, out var mob)) {
                _mobiles[serial] = new UOMobileState(serial, mob.Body, x, y, z, mob.Direction, mob.Notoriety, mob.Flags, mob.Hue);
                if (serial == _player) { _px = x; _py = y; _pz = z; }
                _walkQueue.Remove(serial);
                changed = true;
            }
            if (changed) _revision++;
        }
    }

    /// <summary>0xBC. One season and music pair. False when the queue is empty.</summary>
    public static bool TakeSeason(out byte season, out byte music) {
        lock (Gate) {
            if (_seasonEvents.Count == 0) {
                season = 0;
                music = 0;
                return false;
            }
            (season, music) = _seasonEvents.Dequeue();
            return true;
        }
    }

    /// <summary>0x65 Generate, or Weather.Reset from 0x20, 0x21, and 0x2C. False when the queue is empty. Packet order is kept.</summary>
    public static bool TakeWeather(out bool reset, out byte type, out byte count, out byte temp) {
        lock (Gate) {
            if (_weatherEvents.Count == 0) {
                reset = false;
                type = count = temp = 0;
                return false;
            }
            (reset, type, count, temp) = _weatherEvents.Dequeue();
            return true;
        }
    }

    /// <summary>ClassicUO OpenSkills. The next full skill list of type 1 or 3, or this request, opens the window.</summary>
    public static void RequestSkillsWindow() {
        if (PlayerSerial == 0) return;
        lock (Gate) _skillsRequested = true;
        Send(OutgoingPackets.Send_SkillsRequest(PlayerSerial));
    }

    /// <summary>One pending skills window, then cleared.</summary>
    public static bool TakeSkillsWindow() {
        lock (Gate) {
            if (!_openSkills) return false;
            _openSkills = false;
            return true;
        }
    }

    public static void CopySkills(List<UOSkillState> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var row in _skills.Values) {
                var clickable = _skillClickable.TryGetValue(row.Id, out var on) && on;
                var name = row.Name;
                if (string.IsNullOrEmpty(name))
                    _skillNames.TryGetValue(row.Id, out name);
                dest.Add(clickable || name != row.Name ? new UOSkillState(row.Id, row.Value, row.BaseValue, row.Lock, row.Cap, name, clickable) : row);
            }
        }
    }

    /// <summary>One skill value change from a single 0x3A. False when the queue is empty.</summary>
    public static bool TakeSkillsChanged(out string name, out ushort oldTenths, out ushort newTenths) {
        lock (Gate) {
            if (_skillChanges.Count == 0) {
                name = null;
                oldTenths = 0;
                newTenths = 0;
                return false;
            }
            (name, oldTenths, newTenths) = _skillChanges.Dequeue();
            return true;
        }
    }

    /// <summary>One 0x0B damage amount. False when the queue is empty.</summary>
    public static bool TakeDamage(out uint serial, out ushort amount) {
        lock (Gate) {
            if (_damages.Count == 0) {
                serial = 0;
                amount = 0;
                return false;
            }
            (serial, amount) = _damages.Dequeue();
            return true;
        }
    }

    /// <summary>Drains graphic effects queued by 0x23, 0x70, 0xC0, and 0xC7.</summary>
    public static void TakeGraphics(List<UOGraphicEffect> dest) {
        lock (Gate) {
            dest.Clear();
            while (_effects.Count > 0) dest.Add(_effects.Dequeue());
        }
    }

    public static void CopyEquip(uint parent, List<UOEquipState> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var e in _equip.Values)
                if (e.Parent == parent) dest.Add(e);
        }
    }

    public static void CopyContents(uint container, List<UOContainedState> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var it in _contents.Values)
                if (it.Container == container) dest.Add(it);
        }
    }

    public static bool TryStatus(uint serial, out UOStatusState status) {
        lock (Gate) return _status.TryGetValue(serial, out status);
    }

    /// <summary>0x11 player rows. False until a stat block has been stored for the player.</summary>
    public static bool TryPlayerStats(out UOPlayerStats stats) {
        lock (Gate) {
            stats = _playerStats;
            return _hasPlayerStats;
        }
    }

    /// <summary>0xDE. Status 1 stores the attacker. Any other status stores 0.</summary>
    public static bool TryMobileStatus(uint serial, out byte status, out uint attacker) {
        lock (Gate) {
            if (_mobileStatus.TryGetValue(serial, out var row)) {
                status = row.status;
                attacker = row.attacker;
                return true;
            }
        }
        status = 0;
        attacker = 0;
        return false;
    }

    /// <summary>0x38 points since the last take, in arrival order. Empty when none arrived.</summary>
    public static bool TryTakePath(List<UOPathPoint> dest) {
        lock (Gate) {
            dest.Clear();
            if (_path.Count == 0) return false;
            dest.AddRange(_path);
            _path.Clear();
            return true;
        }
    }

    /// <summary>0x16 and 0x17. Poison is the SA bool from 7.0, otherwise the poisoned flag. Yellow is the yellow-bar flag.</summary>
    public static bool TryHealthBar(uint serial, out bool poisoned, out bool yellow) {
        lock (Gate) {
            if (_health.TryGetValue(serial, out var h)) {
                poisoned = _clientVersion >= ClientVersion.CV_7000 ? h.sa : (h.flags & 0x04) != 0;
                yellow = (h.flags & 0x08) != 0;
                return true;
            }
        }
        poisoned = yellow = false;
        return false;
    }

    /// <summary>0xD6 request. ClassicUO asks when the pointer is on an object that has no list yet.</summary>
    public static void RequestProperties(uint serial) {
        if (!_gameReady || serial == 0) return;
        lock (Gate) QueueCliloc(serial);
    }

    /// <summary>Stored 0xD6 revision. ClassicUO ObjectPropertiesListManager.TryGetRevision.</summary>
    public static bool TryOplRevision(uint serial, out uint revision) {
        lock (Gate) {
            if (_oplRev.TryGetValue(serial, out revision)) return true;
        }
        revision = 0;
        return false;
    }

    /// <summary>ClassicUO ObjectPropertiesListManager.GetNameCliloc. Zero when the 0xD6 arrived before the item existed, or the serial is a mobile.</summary>
    public static int NameClilocOf(uint serial) {
        lock (Gate) {
            if (_oplNameCliloc.TryGetValue(serial, out var cliloc)) return cliloc;
        }
        return 0;
    }

    /// <summary>ClassicUO ObjectPropertiesListManager.GetClilocs. Empty when the serial has no stored 0xD6 list.</summary>
    public static int[] ClilocsOf(uint serial) {
        lock (Gate) {
            if (_oplClilocs.TryGetValue(serial, out var clilocs) && clilocs != null) return clilocs;
        }
        return Array.Empty<int>();
    }

    /// <summary>0xD6. Name is the first cliloc line. Data is the rest, one line each.</summary>
    public static bool TryProperties(uint serial, out string name, out string data) {
        lock (Gate) {
            if (_props.TryGetValue(serial, out var row)) {
                name = row.name;
                data = row.data;
                return true;
            }
        }
        name = data = "";
        return false;
    }

    /// <summary>0xBA. False when that serial's arrow is off.</summary>
    public static bool TryQuestArrow(uint serial, out ushort x, out ushort y) {
        lock (Gate) {
            if (_arrows.TryGetValue(serial, out var a)) {
                x = a.x;
                y = a.y;
                return true;
            }
        }
        x = y = 0;
        return false;
    }

    /// <summary>0xBA. One display event per call. A hide is queued even though the dictionary drops the serial.</summary>
    public static bool TakeQuestArrow(out bool display, out uint serial, out ushort x, out ushort y) {
        lock (Gate) {
            if (_questArrows.Count == 0) {
                display = false;
                serial = 0;
                x = y = 0;
                return false;
            }
            (display, serial, x, y) = _questArrows.Dequeue();
            return true;
        }
    }

    /// <summary>True when the serial is in the multi set from kind 2. 0x1A passes kind 2 when graphic >= 0x4000.</summary>
    public static bool IsMulti(uint serial) {
        lock (Gate) return _multis.Contains(serial);
    }

    /// <summary>ClassicUO Item.IsDamageable. Type 3 sets it. Type 2 leaves it. Any other type clears it.</summary>
    public static bool IsDamageable(uint serial) {
        lock (Gate) return _damageable.Contains(serial);
    }

    /// <summary>ClassicUO HealthBarGump treats a damageable item as present unless Layer is 0 and Container is the player.</summary>
    public static bool DamageableBar(uint serial) {
        lock (Gate) {
            if (!_damageable.Contains(serial)) return false;
            if (_equip.TryGetValue(serial, out var worn) && worn.Layer == 0 && worn.Parent == _player) return false;
            return _items.ContainsKey(serial) || _contents.ContainsKey(serial) || _equip.ContainsKey(serial);
        }
    }

    /// <summary>True when the serial is a ground item, a contained item, or worn equipment. Mobiles are not counted.</summary>
    public static bool HasItem(uint serial) {
        lock (Gate) return _items.ContainsKey(serial) || _equip.ContainsKey(serial) || _contents.ContainsKey(serial);
    }

    /// <summary>ClassicUO world.Mobiles.Get. True when that serial is in the socket mobile map.</summary>
    public static bool HasMobile(uint serial) {
        lock (Gate) return _mobiles.ContainsKey(serial);
    }

    /// <summary>ClassicUO Item.Flags from 0x1A or 0xF3. 0 when that serial is not a ground item.</summary>
    public static byte ItemFlags(uint serial) {
        lock (Gate) return _items.TryGetValue(serial, out var item) ? item.Flags : (byte)0;
    }

    /// <summary>The ground row. False when the serial is not in the world item map.</summary>
    public static bool TryGroundItem(uint serial, out UOItemState item) {
        lock (Gate) return _items.TryGetValue(serial, out item);
    }

    /// <summary>ClassicUO world.Items.Get for a contained serial. False when that serial is not in the contents map.</summary>
    public static bool TryContained(uint serial, out UOContainedState row) {
        lock (Gate) return _contents.TryGetValue(serial, out row);
    }

    /// <summary>ClassicUO world.Get graphic and tile. A mobile uses Body. A contained item uses z 0. Worn equipment uses the parent mobile tile.</summary>
    public static bool TryTargetEntity(uint serial, out ushort graphic, out int x, out int y, out sbyte z) {
        graphic = 0;
        x = 0;
        y = 0;
        z = 0;
        lock (Gate) {
            if (_mobiles.TryGetValue(serial, out var mobile)) {
                graphic = mobile.Body;
                x = mobile.X;
                y = mobile.Y;
                z = (sbyte)mobile.Z;
                return true;
            }
            if (_items.TryGetValue(serial, out var item)) {
                graphic = item.Graphic;
                x = item.X;
                y = item.Y;
                z = (sbyte)item.Z;
                return true;
            }
            if (_contents.TryGetValue(serial, out var row)) {
                graphic = row.Graphic;
                x = row.X;
                y = row.Y;
                return true;
            }
            if (_equip.TryGetValue(serial, out var worn)) {
                graphic = worn.Graphic;
                if (_mobiles.TryGetValue(worn.Parent, out var parent)) {
                    x = parent.X;
                    y = parent.Y;
                    z = (sbyte)parent.Z;
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>ClassicUO Item.Opened. Set when a container, spellbook, map, or bulletin opens.</summary>
    public static void NoteOpened(uint serial) {
        if (serial == 0) return;
        lock (Gate) _opened.Add(serial);
    }

    /// <summary>ClassicUO Gump.Dispose clears Opened when the item is still present.</summary>
    public static void ClearOpened(uint serial) {
        lock (Gate) _opened.Remove(serial);
    }

    /// <summary>True when NoteOpened stored that serial and ClearOpened has not removed it.</summary>
    public static bool IsOpened(uint serial) {
        lock (Gate) return _opened.Contains(serial);
    }

    /// <summary>ClassicUO PlayerMobile.CloseBank. 0x20, the 0xF7 player subpacket, and a successful walk set this.</summary>
    public static void RequestCloseBank() {
        lock (Gate) _closeBank = true;
    }

    /// <summary>One close-bank request. False when none is waiting.</summary>
    public static bool TakeCloseBank() {
        lock (Gate) {
            if (!_closeBank) return false;
            _closeBank = false;
            return true;
        }
    }

    /// <summary>ClassicUO ClearContainerAndRemoveItems. Nested children go with the direct rows. A corpse keeps the direct clear only, because contained Layer is not stored.</summary>
    public static void RemoveContainerItems(uint container) {
        lock (Gate) {
            ClearContentsLocked(container, ContainerGraphicLocked(container) != 0x2006);
            _revision++;
        }
    }

    /// <summary>ClassicUO matching 0x1D calls house.Generate, which recopies the foundation hue. One serial per call.</summary>
    public static bool TakeHouseGenerate(out uint serial) {
        lock (Gate) {
            if (_houseGenerate.Count == 0) {
                serial = 0;
                return false;
            }
            serial = _houseGenerate.Dequeue();
            return true;
        }
    }

    /// <summary>0x1D of a serial that arrived as 0xF3 kind 2. One serial per call. mini is true only for that delete.</summary>
    public static bool TakeRemovedHouse(out uint serial, out bool mini) {
        lock (Gate) {
            if (_removedHouses.Count == 0) {
                serial = 0;
                mini = false;
                return false;
            }
            var row = _removedHouses.Dequeue();
            serial = row.serial;
            mini = row.mini;
            return true;
        }
    }

    /// <summary>ClassicUO UpdateName. One nonempty world-map name per call.</summary>
    public static bool TakeMapName(out uint serial, out string name) {
        lock (Gate) {
            if (_mapNames.Count == 0) {
                serial = 0;
                name = "";
                return false;
            }
            var row = _mapNames.Dequeue();
            serial = row.serial;
            name = row.name;
            return true;
        }
    }

    /// <summary>ClassicUO MovePlayer. One 0x97 direction per call.</summary>
    public static bool TakeServerWalk(out byte direction) {
        lock (Gate) {
            if (_serverWalks.Count == 0) {
                direction = 0;
                return false;
            }
            direction = _serverWalks.Dequeue();
            return true;
        }
    }

    /// <summary>0x25 or 0x3C into an open bulletin board. One pair per call. PacketWindows sends the summary only while that board is open.</summary>
    public static bool TakeBulletinAdd(out uint board, out uint msg) {
        lock (Gate) {
            if (_bulletinAdds.Count == 0) {
                board = 0;
                msg = 0;
                return false;
            }
            var row = _bulletinAdds.Dequeue();
            board = row.board;
            msg = row.msg;
            return true;
        }
    }

    /// <summary>0x1D of a bulletin item, graphic 0x0EB0. One serial per call.</summary>
    public static bool TakeRemovedBulletin(out uint serial) {
        lock (Gate) {
            if (_removedBulletins.Count == 0) {
                serial = 0;
                return false;
            }
            serial = _removedBulletins.Dequeue();
            return true;
        }
    }

    public static void CopyBuffs(List<UOBuffState> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var row in _buffs.Values) dest.Add(row);
        }
    }

    public static void CopyCorpseEquip(uint corpse, List<UOCorpseEquip> dest) {
        lock (Gate) {
            dest.Clear();
            foreach (var row in _corpse.Values)
                if (row.Corpse == corpse) dest.Add(row);
        }
    }

    public static string NameOf(uint serial) {
        lock (Gate) return _names.TryGetValue(serial, out var name) ? name : "";
    }

    /// <summary>ClassicUO Mobile.Title from 0x88. Empty when that paperdoll has not arrived.</summary>
    public static string TitleOf(uint serial) {
        lock (Gate) return _titles.TryGetValue(serial, out var title) ? title : "";
    }

    /// <summary>Layer 0x15 on the player, or 0 when that item has not arrived.</summary>
    public static uint PlayerBackpack {
        get {
            lock (Gate) {
                foreach (var e in _equip.Values)
                    if (e.Parent == _player && e.Layer == 0x15) return e.Serial;
                return 0;
            }
        }
    }

    public static bool TakePaperdoll(out uint serial, out string title, out byte flags) {
        lock (Gate) {
            if (_paperdolls.Count == 0) {
                serial = 0;
                title = "";
                flags = 0;
                return false;
            }
            (serial, title, flags) = _paperdolls.Dequeue();
            return true;
        }
    }

    public static bool TakeSpellbook(out uint serial) {
        lock (Gate) {
            if (_spellbooks.Count == 0) { serial = 0; return false; }
            serial = _spellbooks.Dequeue();
            return true;
        }
    }

    public static bool TakeVendor(out uint serial) {
        lock (Gate) {
            if (_vendors.Count == 0) { serial = 0; return false; }
            serial = _vendors.Dequeue();
            return true;
        }
    }

    public static bool TakeNewAnim(out uint serial, out ushort body, out ushort type, out ushort action, out byte mode) {
        lock (Gate) {
            if (_newAnims.Count == 0) {
                serial = 0;
                body = type = action = 0;
                mode = 0;
                return false;
            }
            (serial, body, type, action, mode) = _newAnims.Dequeue();
            return true;
        }
    }

    /// <summary>0xAF. One moved mobile, its body, and whether it was running.</summary>
    public static bool TakeDeathAnim(out uint serial, out ushort body, out bool running) {
        lock (Gate) {
            if (_deathAnims.Count == 0) {
                serial = 0;
                body = 0;
                running = false;
                return false;
            }
            (serial, body, running) = _deathAnims.Dequeue();
            return true;
        }
    }

    public static bool TakeCorpse(out uint corpse, out uint mobile, out byte direction, out bool running) {
        lock (Gate) {
            if (_corpseAdds.Count == 0) {
                corpse = mobile = 0;
                direction = 0;
                running = false;
                return false;
            }
            (corpse, mobile, direction, running) = _corpseAdds.Dequeue();
            return true;
        }
    }

    /// <summary>0x54. One effect, its tile, and whether the frame carried a position.</summary>
    public static bool TakeSound(out ushort index, out ushort x, out ushort y, out bool positioned) {
        lock (Gate) {
            if (_sounds.Count == 0) {
                index = 0;
                x = 0;
                y = 0;
                positioned = false;
                return false;
            }
            (index, x, y, positioned) = _sounds.Dequeue();
            return true;
        }
    }

    /// <summary>0x6D. One song index, and true when the three-byte packet stops the song.</summary>
    public static bool TakeMusic(out byte index, out bool stop) {
        lock (Gate) {
            if (_songs.Count == 0) {
                index = 0;
                stop = false;
                return false;
            }
            (index, stop) = _songs.Dequeue();
            return true;
        }
    }

    /// <summary>0x2F. One attacker and one defender.</summary>
    public static bool TakeSwing(out uint attacker, out uint defender) {
        lock (Gate) {
            if (_swings.Count == 0) {
                attacker = defender = 0;
                return false;
            }
            (attacker, defender) = _swings.Dequeue();
            return true;
        }
    }

    /// <summary>0x2C. True once when the action byte was not 1.</summary>
    public static bool TakeDeathMusic() {
        lock (Gate) {
            var play = _deathMusic;
            _deathMusic = false;
            return play;
        }
    }

    /// <summary>0x2C. True once when the death screen was requested. GameController stamps GlobalTime.Ticks.</summary>
    public static bool TakeDeathScreen() {
        lock (Gate) {
            var requested = _deathScreen;
            _deathScreen = false;
            return requested;
        }
    }

    /// <summary>0x55 once. LoginScene queues the player double-click from this.</summary>
    public static bool TakeLoginComplete() {
        lock (Gate) {
            if (!_loginComplete) return false;
            _loginComplete = false;
            return true;
        }
    }

    /// <summary>0xE2 after the view has turned the packet into a group.</summary>
    public static void SetServerAnim(uint serial, ushort group, bool repeat) {
        NoteAnimation(serial, group, 0, 1, true, repeat, 0);
    }

    /// <summary>0xAF after the view has turned the body into a death group. FromServer stays false.</summary>
    public static void SetDirectAnim(uint serial, ushort group) {
        lock (Gate) {
            if (!_anims.TryGetValue(serial, out var anim)) _anims[serial] = anim = new Anim();
            anim.Direct = true;
            anim.FromServer = false;
            anim.Raw = group;
            anim.Frame = 0;
            anim.Forward = true;
            anim.Repeat = false;
            anim.Repeats = 1;
            anim.PacketFrames = 0;
            anim.Delay = 0;
            anim.Hold = false;
            anim.Next = unchecked(Environment.TickCount + (80 + 80 * (anim.Delay + 1)));
        }
    }

    public static bool TakeContainer(out uint serial, out ushort gump) {
        lock (Gate) {
            if (_containers.Count == 0) {
                serial = 0;
                gump = 0;
                return false;
            }
            (serial, gump) = _containers.Dequeue();
            return true;
        }
    }

    public static bool TakeGump(out UOGumpEvent ev) {
        lock (Gate) {
            if (_gumps.Count == 0) {
                ev = default;
                return false;
            }
            ev = _gumps.Dequeue();
            return true;
        }
    }

    /// <summary>0xB1. Checked boxes and text entries are collected by the gump.</summary>
    public static void ReplyGump(uint local, uint server, int button, uint[] switches, (ushort id, string text)[] entries) {
        var pkt = UOGamePackets.GumpResponse(local, server, button, switches, entries);
        lock (Gate) _out.Enqueue(pkt);
    }

    public static bool InWarMode { get { lock (Gate) return _war; } }
    public static bool HasTarget { get { lock (Gate) return _target; } }
    public static byte TargetKind { get { lock (Gate) return _targetKind; } }
    public static bool HasPrompt { get { lock (Gate) return _prompt; } }
    public static bool Holding { get { lock (Gate) return _hold != 0; } }
    public static uint HeldSerial { get { lock (Gate) return _hold; } }
    /// <summary>ClassicUO DenyMoveItem disposes SplitMenuGump for ItemHold.Serial, then clears the hold. Netcode queues that serial; World.Update drains it.</summary>
    public static uint TakeSplitDeny() {
        lock (Gate) {
            var serial = _splitDeny;
            _splitDeny = 0;
            return serial;
        }
    }
    /// <summary>ClassicUO DisplayClilocString disposes PartyInviteGump for cliloc 1008092 and 1005445. Netcode queues that close; World.Update drains it.</summary>
    public static bool TakePartyInviteClose() {
        lock (Gate) {
            var close = _partyInviteClose;
            _partyInviteClose = false;
            return close;
        }
    }
    public static byte Notoriety { get { lock (Gate) return _noto; } }

    /// <summary>Notoriety stored on that mobile. 0 when the serial is missing.</summary>
    public static byte MobileNotoriety(uint serial) {
        lock (Gate) return _mobiles.TryGetValue(serial, out var m) ? m.Notoriety : (byte)0;
    }

    /// <summary>Flags stored on that mobile. 0 when the serial is missing.</summary>
    public static byte MobileFlags(uint serial) {
        lock (Gate) return _mobiles.TryGetValue(serial, out var m) ? m.Flags : (byte)0;
    }

    /// <summary>Hue stored on that mobile. 0 when the serial is missing.</summary>
    public static ushort MobileHue(uint serial) {
        lock (Gate) return _mobiles.TryGetValue(serial, out var m) ? m.Hue : (ushort)0;
    }

    public static ushort SoundIndex { get { lock (Gate) return _sound; } }
    public static byte MusicIndex { get { lock (Gate) return _song; } }
    public static byte WeatherType { get { lock (Gate) return _weather; } }
    public static byte WeatherCount { get { lock (Gate) return _wcount; } }
    public static byte WeatherTemp { get { lock (Gate) return _wtemp; } }
    public static uint LastAttack { get { lock (Gate) return _lastAttack; } }

    /// <summary>ClassicUO NetStatistics.Ping. Average of the five echoed 0x73 samples. 0 until a reply arrives.</summary>
    public static uint Ping {
        get {
            lock (Gate) {
                byte count = 0;
                uint sum = 0;
                for (byte i = 0; i < 5; i++) {
                    if (_pings[i] == 0) continue;
                    count++;
                    sum += _pings[i];
                }
                return count == 0 ? 0u : sum / count;
            }
        }
    }

    /// <summary>True for a few hundred milliseconds after a target reply, so the double-click does not also send 0x06.</summary>
    public static bool TargetedJustNow => unchecked(Environment.TickCount - _targetedAt) < 500;

    /// <summary>Mobiles sit below 0x40000000. Items, including containers, sit at or above it.</summary>
    public static bool IsMobile(uint serial) => serial != 0 && serial < 0x40000000;

    /// <summary>Queues 0x72 with the opposite of the stored flag. The server echo is what sets the flag.</summary>
    public static void ToggleWar() {
        if (!_gameReady) return;
        lock (Gate) _out.Enqueue(UOGamePackets.WarMode(!_war));
    }

    /// <summary>0x6C cancel. The kind byte is the one the server sent.</summary>
    public static void CancelTarget() {
        lock (Gate) {
            if (!_target) return;
            _out.Enqueue(UOGamePackets.TargetCancel(_targetKind, _targetId, _targetType));
            _target = false;
            _targetedAt = Environment.TickCount;
            _revision++;
        }
    }

    /// <summary>0x6C object. Graphic and position come from the world, a container, or worn equipment.</summary>
    public static void TargetSerial(uint serial) {
        if (serial == 0) return;
        Place(serial, out var graphic, out var x, out var y, out var z);
        lock (Gate) {
            if (!_target) return;
            _out.Enqueue(UOGamePackets.TargetObject(_targetId, _targetType, serial, x, y, z, graphic));
            _target = false;
            _targetedAt = Environment.TickCount;
            _revision++;
        }
    }

    /// <summary>0x6C ground. The graphic is 0.</summary>
    public static void TargetGround(int x, int y, int z) {
        lock (Gate) {
            if (!_target) return;
            _out.Enqueue(UOGamePackets.TargetGround(_targetId, _targetType, x, y, z));
            _target = false;
            _targetedAt = Environment.TickCount;
            _revision++;
        }
    }

    /// <summary>0x6C static or multi. The graphic is the tile id. A zero graphic is not sent.</summary>
    public static void TargetStatic(ushort graphic, int x, int y, int z) {
        if (graphic == 0) return;
        lock (Gate) {
            if (!_target) return;
            _out.Enqueue(UOGamePackets.TargetStatic(_targetId, _targetType, graphic, x, y, z));
            _target = false;
            _targetedAt = Environment.TickCount;
            _revision++;
        }
    }

    /// <summary>0x9A or 0xC2. Cancel sends an empty body. This does not go through Say.</summary>
    public static void ReplyPrompt(string text, bool cancel) {
        lock (Gate) {
            if (!_prompt) return;
            var pkt = _promptUnicode
                ? UOGamePackets.PromptUnicode(_promptId, text, cancel)
                : UOGamePackets.PromptAscii(_promptId, text, cancel);
            _out.Enqueue(pkt);
            _prompt = false;
            _revision++;
        }
    }

    /// <summary>0x07. A negative amount is the container amount, or the ground Count, or 1. A positive amount is that count, capped by the row when it exists. A second lift is ignored.</summary>
    public static void Lift(uint serial, int amount = -1) {
        if (!_gameReady || serial == 0) return;
        lock (Gate) {
            if (_hold != 0) return;
            ushort count = 1;
            UOItemState item = default;
            var have = _contents.TryGetValue(serial, out var row);
            var ground = !have && _items.TryGetValue(serial, out item);
            if (have && row.Amount > 0) count = row.Amount;
            else if (ground && item.Count > 0) count = item.Count;
            if (amount > 0) {
                var want = amount > ushort.MaxValue ? ushort.MaxValue : (ushort)amount;
                if (have && want > row.Amount) want = row.Amount;
                else if (ground && want > item.Count) want = item.Count;
                count = want;
            }
            _hold = serial;
            _out.Enqueue(UOGamePackets.Pickup(serial, count));
            // ClassicUO World.Update calls UpdateAbilities when the lifted layer is OneHanded or TwoHanded.
            if (_equip.TryGetValue(serial, out var lifted) && lifted.Parent == _player && (lifted.Layer == 0x01 || lifted.Layer == 0x02))
                _refreshAbilities = true;
            _revision++;
        }
    }

    /// <summary>The contained amount, or the ground Count, or 0 when that serial is in neither map.</summary>
    public static ushort AmountOf(uint serial) {
        lock (Gate) {
            if (_contents.TryGetValue(serial, out var row)) return row.Amount;
            return _items.TryGetValue(serial, out var item) ? item.Count : (ushort)0;
        }
    }

    /// <summary>0x08. Container 0xFFFFFFFF is the ground. The hold clears when the packet is queued.</summary>
    public static void DropHeld(int x, int y, int z, uint container) {
        lock (Gate) {
            if (_hold == 0) return;
            var serial = _hold;
            _hold = 0;
            _out.Enqueue(UOGamePackets.Drop(serial, (ushort)x, (ushort)y, (sbyte)z, container));
            _revision++;
        }
    }

    /// <summary>ClassicUO GameActions.Equip. 0x13, then the hold clears. IsFixedPosition is not stored, so that check is skipped.</summary>
    public static void EquipHeld(byte layer, uint container) {
        lock (Gate) {
            if (_hold == 0) return;
            var serial = _hold;
            _hold = 0;
            _out.Enqueue(OutgoingPackets.Send_EquipRequest(serial, layer, container));
            _revision++;
        }
    }

    /// <summary>0x05, and a 0x34 status request. The player is not a valid target.</summary>
    public static void Attack(uint serial) {
        if (!_gameReady || serial == 0 || serial == _player) return;
        lock (Gate) {
            _lastAttack = serial;
            _out.Enqueue(UOGamePackets.Attack(serial));
            MarkHitsPending(serial);
            _out.Enqueue(UOGamePackets.StatusRequest(serial));
            _revision++;
        }
    }

    /// <summary>0xBF subcommand 0x0C. Client 2.0 or newer. Pending or received hits force the close.</summary>
    public static void CloseStatus(uint serial, bool force = false) {
        if (_clientVersion < ClientVersion.CV_200 || !_inWorld) return;
        lock (Gate) {
            if (_hitsRequest.TryGetValue(serial, out var state) && state >= 1) {
                _hitsRequest[serial] = 0;
                force = true;
            }
            if (force && serial > 0 && serial < 0x80000000)
                Send(OutgoingPackets.Send_CloseStatusBarGump(serial));
        }
    }

    /// <summary>0x34 status. A forced call closes a bar that is already pending or received.</summary>
    public static void RequestMobileStatus(uint serial, bool force = false) {
        if (!_inWorld) return;
        lock (Gate) {
            if (HasEntity(serial)) {
                if (force && _hitsRequest.TryGetValue(serial, out var pending) && pending >= 1)
                    CloseStatus(serial);
                if (!_hitsRequest.TryGetValue(serial, out var state) || state < 2) {
                    MarkHitsPending(serial);
                    force = true;
                }
            }
            if (force && serial > 0 && serial < 0x80000000)
                Send(OutgoingPackets.Send_StatusRequest(serial));
        }
    }

    /// <summary>0x7D. Code 0 is the cancel.</summary>
    public static void ReplyMenu(uint serial, ushort menu, ushort code, ushort graphic, ushort hue) {
        lock (Gate) _out.Enqueue(UOGamePackets.MenuResponse(serial, menu, code, graphic, hue));
    }

    /// <summary>0xAC.</summary>
    public static void ReplyText(uint serial, byte parent, byte button, string text, bool ok) {
        lock (Gate) _out.Enqueue(UOGamePackets.TextEntryReply(serial, parent, button, text, ok));
    }

    /// <summary>Empty 0x3B or 0x9F.</summary>
    public static void ReplyShop(uint serial, bool buy) {
        lock (Gate) _out.Enqueue(buy ? UOGamePackets.Buy(serial) : UOGamePackets.Sell(serial));
    }

    /// <summary>0x6F cancel. Eight bytes.</summary>
    public static void ReplyTrade(uint serial) {
        lock (Gate) _out.Enqueue(UOGamePackets.TradeCancel(serial));
    }

    /// <summary>0x95. The hue is the one the dye box confirmed.</summary>
    public static void ReplyDye(uint serial, ushort hue) {
        lock (Gate) _out.Enqueue(UOGamePackets.Dye(serial, hue));
    }

    public static void Send(byte[] packet) {
        if (packet == null || packet.Length == 0) return;
        lock (Gate) _out.Enqueue(packet);
    }

    public static bool TakeMenu(out UOMenu menu) {
        lock (Gate) {
            if (_menus.Count == 0) {
                menu = null;
                return false;
            }
            menu = _menus.Dequeue();
            return true;
        }
    }

    /// <summary>0xBF subcommand 0x0014. The gump polls this. Netcode does not open the gump.</summary>
    public static bool TryTakePopup(out UOPopupMenu menu) {
        lock (Gate) {
            if (_popups.Count == 0) {
                menu = null;
                return false;
            }
            menu = _popups.Dequeue();
            return true;
        }
    }

    public static bool TakeText(out UOTextEntry entry) {
        lock (Gate) {
            if (_entries.Count == 0) {
                entry = null;
                return false;
            }
            entry = _entries.Dequeue();
            return true;
        }
    }

    public static bool TakeShop(out UOShop shop) {
        lock (Gate) {
            if (_shops.Count == 0) {
                shop = default;
                return false;
            }
            shop = _shops.Dequeue();
            return true;
        }
    }

    public static bool TakeTrade(out UOTrade trade) {
        lock (Gate) {
            if (_trades.Count == 0) {
                trade = default;
                return false;
            }
            trade = _trades.Dequeue();
            return true;
        }
    }

    public static bool TakeDye(out UODye dye) {
        lock (Gate) {
            if (_dyes.Count == 0) {
                dye = default;
                return false;
            }
            dye = _dyes.Dequeue();
            return true;
        }
    }

    /// <summary>0xBF 0x001B. False until that packet. A graphic of 0 is still a stored book.</summary>
    public static bool TrySpellbook(uint serial, out ushort graphic, out ulong bits) {
        lock (Gate) {
            if (_bookBits.TryGetValue(serial, out var row)) {
                graphic = row.graphic;
                bits = row.bits;
                return true;
            }
        }
        graphic = 0;
        bits = 0;
        return false;
    }

    /// <summary>0xBF 0x000C enqueues kind 2. 0x0016 enqueues the packet kind and serial. One entry per call.</summary>
    public static bool TakeWindowClose(out uint kind, out uint serial) {
        lock (Gate) {
            if (_windowClose.Count == 0) {
                kind = 0;
                serial = 0;
                return false;
            }
            (kind, serial) = _windowClose.Dequeue();
            return true;
        }
    }

    /// <summary>0xBF 0x0020. Type 4 is an open and type 5 is a close. Types 1, 2, and 3 are not queued.</summary>
    public static bool TakeHouseWindow(out uint serial, out byte type) {
        lock (Gate) {
            if (_houseWindow.Count == 0) {
                serial = 0;
                type = 0;
                return false;
            }
            (serial, type) = _houseWindow.Dequeue();
            return true;
        }
    }

    /// <summary>0xBF 0x0025. A non-zero byte is active. Hue is not stored.</summary>
    public static bool IsSpellActive(int spellId) {
        if ((uint)spellId > ushort.MaxValue) return false;
        lock (Gate) return _activeSpells.Contains((ushort)spellId);
    }

    /// <summary>0xBF 0x0021. The next call returns true once.</summary>
    public static bool TakeClearAbilities() {
        lock (Gate) {
            if (!_clearAbilities) return false;
            _clearAbilities = false;
            return true;
        }
    }

    /// <summary>ClassicUO PlayerMobile.UpdateAbilities. The next call returns true once.</summary>
    public static bool TakeAbilityRefresh() {
        lock (Gate) {
            if (!_refreshAbilities) return false;
            _refreshAbilities = false;
            return true;
        }
    }

    static void NoteAbilityRefresh() {
        lock (Gate) _refreshAbilities = true;
    }

    /// <summary>0xBF 0x0019 version 2. 0 is up, 1 is down, and 2 is locked.</summary>
    public static void StatLocks(out byte str, out byte dex, out byte intel) {
        lock (Gate) {
            str = _strLock;
            dex = _dexLock;
            intel = _intLock;
        }
    }

    /// <summary>0xBF 0x0026. A byte above 3 is stored as 0. Walk delay is not changed.</summary>
    public static byte SpeedMode { get { lock (Gate) return _speedMode; } }

    /// <summary>0xBF 0x0019 version 0. False until that mobile is marked dead.</summary>
    public static bool IsDead(uint serial) {
        lock (Gate) return _dead.Contains(serial);
    }

    static void Place(uint serial, out ushort graphic, out int x, out int y, out int z) {
        lock (Gate) {
            if (_mobiles.TryGetValue(serial, out var m)) {
                graphic = m.Body;
                x = m.X;
                y = m.Y;
                z = m.Z;
                return;
            }
            if (_items.TryGetValue(serial, out var it)) {
                graphic = it.Graphic;
                x = it.X;
                y = it.Y;
                z = it.Z;
                return;
            }
            if (_contents.TryGetValue(serial, out var c)) {
                graphic = c.Graphic;
                x = c.X;
                y = c.Y;
                z = 0;
                return;
            }
            if (_equip.TryGetValue(serial, out var e)) {
                graphic = e.Graphic;
                if (_mobiles.TryGetValue(e.Parent, out var parent)) {
                    x = parent.X;
                    y = parent.Y;
                    z = parent.Z;
                }
                else x = y = z = 0;
                return;
            }
            graphic = 0;
            x = y = z = 0;
        }
    }

    static void Connect(string host, int port, string account, string password, ClientVersion version, int id, bool plain) {
        TcpClient client = null;
        _password = password;
        _inWorld = false;
        _gameReady = false;
        _gameStream = false;
        _postedWorld = _chatSent = _loginComplete = false;
        _seq = 0;
        _huff = new UOHuffman();
        ResetWalker();
        Array.Clear(_fastKeys, 0, _fastKeys.Length);
        try {
            client = new TcpClient { NoDelay = true };
            client.Connect(host, port);
            if (id != Volatile.Read(ref _runId)) return;
            SetClient(client, id);
            var stream = client.GetStream();
            stream.ReadTimeout = ReadWaitMs;
            var seed = Seed(client);
            var seedUint = ReadU32(seed, 0);
            var crypt = new UOLoginCrypt(version) { Plain = plain };
            crypt.Initialize(seedUint);
            if (((uint)version >> 24) >= 6) {
                var ef = LoginSeed(seedUint, version);
                stream.Write(ef, 0, ef.Length);
            }
            else stream.Write(seed, 0, seed.Length);
            var login = AccountLogin(account, password);
            crypt.Encrypt(login);
            stream.Write(login, 0, login.Length);
            stream.Flush();
            _started = true;
            Pump(ref client, ref stream, crypt, account, id);
        }
        catch (Exception ex) {
            if (id != Volatile.Read(ref _runId)) return;
            Fail(ex.Message, id, true);
        }
        finally {
            try { client?.Close(); } catch { }
            lock (Gate) {
                if (_client == client) _client = null;
            }
            if (id == Volatile.Read(ref _runId)) _password = null;
        }
    }

    static void Pump(ref TcpClient client, ref NetworkStream stream, UOLoginCrypt crypt, string account, int id) {
        var acc = new byte[8192];
        var tmp = new byte[4096];
        var accLen = 0;
        while (id == Volatile.Read(ref _runId)) {
            WriteSelect(stream, crypt);
            WriteDelete(stream, crypt, client);
            WritePlay(stream, crypt, client);
            WriteCreate(stream, crypt, client);
            WriteWalk(stream, crypt);
            WriteUse(stream, crypt);
            WriteSay(stream, crypt);
            WriteAck(stream, crypt);
            WriteOut(stream, crypt);
            WriteMegaCliloc(stream, crypt);
            WritePing(stream, crypt);
            int n;
            try { n = stream.Read(tmp, 0, tmp.Length); }
            catch (Exception ex) when (TimedOut(ex)) { continue; }
            if (n <= 0) {
                Fail("disconnected", id, true);
                return;
            }
            if (_gameStream) {
                if (!IngestGame(tmp, n, crypt, ref acc, ref accLen, id)) return;
                continue;
            }
            if (accLen + n > acc.Length) {
                var bigger = new byte[Math.Max(acc.Length * 2, accLen + n)];
                Buffer.BlockCopy(acc, 0, bigger, 0, accLen);
                acc = bigger;
            }
            Buffer.BlockCopy(tmp, 0, acc, accLen, n);
            accLen += n;
            var used = 0;
            while (used < accLen) {
                var need = PacketLength(acc.AsSpan(used, accLen - used));
                if (need == 0) break;
                if (need < 0) {
                    Fail($"unknown packet 0x{acc[used]:X2}", id);
                    return;
                }
                var kind = HandlePacket(acc, used, need, account, id, ref client, ref stream, ref crypt);
                if (kind == HandleResult.Stop) return;
                if (kind == HandleResult.Relay) {
                    accLen = 0;
                    used = 0;
                    break;
                }
                used += need;
            }
            if (used > 0 && accLen > used) {
                Buffer.BlockCopy(acc, used, acc, 0, accLen - used);
                accLen -= used;
            }
            else if (used > 0) accLen = 0;
        }
    }

    enum HandleResult { Continue, Stop, Relay }

    static HandleResult HandlePacket(byte[] p, int o, int len, string account, int id, ref TcpClient client, ref NetworkStream stream, ref UOLoginCrypt crypt) {
        switch (p[o]) {
            case 0xA8:
                Post(UOLoginPhase.ServersReady, servers: ReadServerNames(p, o, len));
                return HandleResult.Continue;
            case 0x82:
                Fail(RejectReason(len > 1 ? p[o + 1] : (byte)0xFF), id);
                return HandleResult.Stop;
            case 0x8C:
                return Relay(p, o, account, id, ref client, ref stream, ref crypt) ? HandleResult.Relay : HandleResult.Stop;
            case 0xA9: {
                var names = ReadCharacterNames(p, o, len);
                if (names == null) {
                    Fail("bad character list", id);
                    return HandleResult.Stop;
                }
                Post(UOLoginPhase.CharactersReady, characters: names);
                return HandleResult.Continue;
            }
            case 0x53:
            case 0x85:
                PacketHandlers.ReceiveLoginRejection(p, o, len);
                Fail(LoginReject(p[o], len > 1 ? p[o + 1] : (byte)0xFF), id);
                return HandleResult.Stop;
            default:
                PacketHandlers.Incoming(p, o, len);
                if (p[o] == 0xFD) RememberLoginDelay(p, o, len);
                return HandleResult.Continue;
        }
    }

    static bool Relay(byte[] p, int o, string account, int id, ref TcpClient client, ref NetworkStream stream, ref UOLoginCrypt crypt) {
        var ip = new IPAddress([p[o + 1], p[o + 2], p[o + 3], p[o + 4]]);
        var port = (p[o + 5] << 8) | p[o + 6];
        var auth = ReadU32(p, o + 7);
        _auth = auth;
        Post(UOLoginPhase.RelayInProgress);
        client.Close();
        var next = new TcpClient { NoDelay = true };
        next.Connect(ip, port);
        if (id != Volatile.Read(ref _runId)) {
            next.Close();
            return false;
        }
        SetClient(next, id);
        client = next;
        stream = next.GetStream();
        stream.ReadTimeout = ReadWaitMs;
        var seed = new[] { (byte)(auth >> 24), (byte)(auth >> 16), (byte)(auth >> 8), (byte)auth };
        stream.Write(seed, 0, seed.Length);
        crypt.BeginGame(auth);
        _huff.Reset();
        _gameStream = true;
        var login = GameLogin(auth, account, _password);
        crypt.EncryptGame(login);
        stream.Write(login, 0, login.Length);
        stream.Flush();
        return true;
    }

    static int PacketLength(Span<byte> s) => UOGamePackets.FrameLength(s);

    /// <summary>ClassicUO ServerListEntry.Address from the 0xA8 row. 0 when that index was not stored.</summary>
    public static uint ServerAddress(int index) {
        lock (Gate) return (uint)index < (uint)_serverAddresses.Length ? _serverAddresses[index] : 0;
    }

    static string[] ReadServerNames(byte[] p, int o, int len) {
        if (len < 6) {
            lock (Gate) _serverAddresses = [];
            return [];
        }
        var count = (p[o + 4] << 8) | p[o + 5];
        var names = new List<string>();
        var addresses = new List<uint>();
        var pos = o + 6;
        var end = o + len;
        for (var i = 0; i < count; i++) {
            if (pos + 40 > end) break;
            names.Add(ReadAscii(p, pos + 2, 32));
            // ClassicUO ServerListEntry.Create reads Address as the big-endian uint after timezone.
            addresses.Add((uint)((p[pos + 36] << 24) | (p[pos + 37] << 16) | (p[pos + 38] << 8) | p[pos + 39]));
            pos += 40;
        }
        lock (Gate) _serverAddresses = addresses.ToArray();
        return names.ToArray();
    }

    static string[] ReadCharacterNames(byte[] p, int o, int len) {
        if (len < 4) return null;
        var count = p[o + 3];
        if (count > 16 || 4 + count * 60 > len) return null;
        var names = new string[count];
        for (var i = 0; i < count; i++)
            names[i] = ReadAscii(p, o + 4 + i * 60, AsciiField);
        // ClassicUO ReceiveCharacterList: ParseCharacterList, ParseCities, then SetFlags of the trailing uint32. 0x86 does not set flags.
        ParseCities(p, o, len, count);
        NoteCharacterFlags(p, o, len, count);
        return names;
    }

    static void ParseCities(byte[] p, int o, int len, int count) {
        var pos = o + 4 + count * 60;
        var end = o + len;
        UOCityState[] rows = [];
        if (pos < end) {
            var cities = p[pos++];
            var isNew = _clientVersion >= ClientVersion.CV_70130;
            var stride = isNew ? 89 : 63;
            if (pos + cities * stride <= end) {
                rows = new UOCityState[cities];
                ushort[] townX = [105, 245, 165, 395, 200, 335, 160, 100, 270, 0xFFFF];
                ushort[] townY = [130, 90, 200, 160, 305, 250, 395, 250, 130, 0xFFFF];
                for (var i = 0; i < cities; i++) {
                    if (isNew) {
                        byte cityIndex = p[pos];
                        string cityName = ReadAscii(p, pos + 1, 32);
                        string cityBuilding = ReadAscii(p, pos + 33, 32);
                        ushort cityX = (ushort)ReadU32(p, pos + 65);
                        ushort cityY = (ushort)ReadU32(p, pos + 69);
                        sbyte cityZ = (sbyte)ReadU32(p, pos + 73);
                        uint cityMapIndex = ReadU32(p, pos + 77);
                        uint cityDescription = ReadU32(p, pos + 81);
                        rows[i] = new UOCityState(cityIndex, cityName, cityBuilding, Binary_StringTable.GetString((int)cityDescription), cityX, cityY, cityZ, cityMapIndex, isNew);
                    }
                    else {
                        byte cityIndex = p[pos];
                        string cityName = ReadAscii(p, pos + 1, 31);
                        string cityBuilding = ReadAscii(p, pos + 32, 31);
                        var spot = i % townX.Length;
                        rows[i] = new UOCityState(cityIndex, cityName, cityBuilding, "", townX[spot], townY[spot], 0, 0, isNew);
                    }
                    pos += stride;
                }
            }
        }
        lock (Gate) _cities = rows;
    }

    static void NoteCharacterFlags(byte[] p, int o, int len, int count) {
        var pos = o + 4 + count * 60;
        var end = o + len;
        if (pos >= end) return;
        var cities = p[pos++];
        var stride = _clientVersion >= ClientVersion.CV_70130 ? 89 : 63;
        if (pos + cities * stride + 4 > end) return;
        pos += cities * stride;
        var flags = ReadU32(p, pos);
        lock (Gate) {
            _clientFlags = flags;
            _clientFlagsSet = true;
        }
    }

    /// <summary>ClassicUO ServerErrorMessages.GetError for 0x82. A code of 9 or more becomes 8. A present cliloc wins over the resource sentence.</summary>
    static string RejectReason(byte reason) {
        if (reason >= 9) reason = 8;
        return reason switch {
            0 => UOGamePackets.ClilocFallback(3000007, "Incorrect name/password."),
            1 => UOGamePackets.ClilocFallback(3000034, "Someone is already using this account."),
            2 => UOGamePackets.ClilocFallback(3000035, "Your account has been blocked."),
            3 => UOGamePackets.ClilocFallback(3000036, "Your account credentials are invalid."),
            4 => UOGamePackets.ClilocFallback(-1, "Communication problem."),
            5 => UOGamePackets.ClilocFallback(-1, "The IGR concurrency limit has been met."),
            6 => UOGamePackets.ClilocFallback(-1, "The IGR time limit has been met."),
            7 => UOGamePackets.ClilocFallback(-1, "General IGR authentication failure."),
            _ => UOGamePackets.ClilocFallback(3000037, "Couldn't connect to Ultima Online.  Please try again in a few moments."),
        };
    }

    /// <summary>ClassicUO ServerErrorMessages.GetError for 0x27. DenyMoveItem journals only when the code is below 5.</summary>
    static string DenyReason(byte code) => code switch {
        0 => UOGamePackets.ClilocFallback(3000267, DenyText[0]),
        1 => UOGamePackets.ClilocFallback(3000268, DenyText[1]),
        2 => UOGamePackets.ClilocFallback(3000269, DenyText[2]),
        3 => UOGamePackets.ClilocFallback(3000270, DenyText[3]),
        _ => UOGamePackets.ClilocFallback(3000271, DenyText[4]),
    };

    /// <summary>ClassicUO ServerErrorMessages.GetError for 0x53 and 0x85. 0x82 stays on RejectReason.</summary>
    static string LoginReject(byte packet, byte code) {
        int delayMin, delayMax;
        lock (Gate) {
            delayMin = _loginDelayMin;
            delayMax = _loginDelayMax;
            _loginDelayMin = _loginDelayMax = 0;
        }
        if (packet == 0x85) {
            if (code >= 6) code = 5;
            return code switch {
                0 => UOGamePackets.ClilocFallback(3000018, "That character password is invalid."),
                1 => UOGamePackets.ClilocFallback(3000019, "That character does not exist."),
                2 => UOGamePackets.ClilocFallback(3000020, "That character is being played right now."),
                3 => UOGamePackets.ClilocFallback(3000021, "That character is not old enough to delete. The character must be 7 days old before it can be deleted."),
                4 => UOGamePackets.ClilocFallback(3000022, "That character is currently queued for backup and cannot be deleted."),
                _ => UOGamePackets.ClilocFallback(3000023, "Couldn't carry out your request."),
            };
        }
        return code switch {
            0 => UOGamePackets.ClilocFallback(3000007, "Incorrect password"),
            1 => UOGamePackets.ClilocFallback(3000009, "This character does not exist anymore.  You will have to recreate it."),
            2 => UOGamePackets.ClilocFallback(3000006, "This character already exists.\nPlaying..."),
            3 => UOGamePackets.ClilocFallback(3000016, "The client could not attach to the game server. It must have been taken down, please wait a few minutes and try again."),
            4 => UOGamePackets.ClilocFallback(3000017, "The client could not attach to the game server. It must have been taken down, please wait a few minutes and try again."),
            5 => UOGamePackets.ClilocFallback(3000012, "Another character from this account is currently online in this world.  You must either log in as that character or wait for it to time out."),
            6 => UOGamePackets.ClilocFallback(3000013, "An error has occurred in the synchronization between the login servers and this world.  Please close your client and try again."),
            7 => UOGamePackets.ClilocFallback(3000005, "You have been idle for too long.  If you do not do anything in the next minute, you will be logged out."),
            8 => UOGamePackets.ClilocFallback(-1, "Could not attach to game server."),
            9 => UOGamePackets.ClilocFallback(-1, "Character transfer in progress."),
            10 => UOGamePackets.ClilocFallback(-1, "Invalid name"),
            13 => UOGamePackets.ClilocTranslate(1161061, $"{delayMin}\t{delayMax}"),
            14 => UOGamePackets.ClilocTranslate(1161062, $"{delayMin}\t{delayMax}"),
            _ => $"Unkown error #{code}",
        };
    }

    /// <summary>0xFD. Remembers ClassicUO LoginDelay without taking PacketHandlers.TakeLoginDelay.</summary>
    static void RememberLoginDelay(byte[] p, int o, int len) {
        if (len < 2 || o < 0 || o + 1 >= p.Length) return;
        var delay = p[o + 1];
        lock (Gate) {
            _loginDelayMin = (delay - 1) * 10;
            _loginDelayMax = delay * 10;
        }
    }

    static void WriteSelect(NetworkStream stream, UOLoginCrypt crypt) {
        int index;
        lock (Gate) {
            if (_select is not int i) return;
            index = i;
            _select = null;
        }
        var pkt = new byte[] { 0xA0, (byte)(index >> 8), (byte)index };
        crypt.Encrypt(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static void LeaveLocal() {
        Interlocked.Increment(ref _runId);
        TcpClient client;
        lock (Gate) {
            client = _client;
            _client = null;
            _inWorld = false;
            _gameReady = false;
            _disconnectRequested = false;
            // ClassicUO GameScene.Unload clears ItemHold.
            _hold = 0;
        }
        try { client?.Close(); } catch { }
        Post(UOLoginPhase.LoggedOut);
    }

    static void Post(UOLoginPhase phase, string[] servers = null, string[] characters = null, string message = null) {
        lock (Gate) {
            _have = true;
            _takePhase = phase;
            _takeServers = servers;
            _takeCharacters = characters;
            _takeMessage = message;
        }
    }

    static void Fail(string message, int id, bool disconnect = false) {
        if (id != Volatile.Read(ref _runId)) return;
        LastError = message;
        // ClassicUO GameScene.Unload clears ItemHold. Failed leaves the world step, so the hold cannot stay.
        lock (Gate) {
            _hold = 0;
            _failDisconnect = disconnect;
        }
        Post(UOLoginPhase.Failed, message: message);
    }

    static void SetClient(TcpClient client, int id) {
        TcpClient previous;
        lock (Gate) {
            if (id != _runId) {
                client?.Close();
                return;
            }
            previous = _client;
            _client = client;
        }
        if (previous != null && previous != client) previous.Close();
    }

    static bool TimedOut(Exception ex) {
        for (; ex != null; ex = ex.InnerException)
            if (ex is SocketException se && se.SocketErrorCode == SocketError.TimedOut)
                return true;
        return false;
    }

    /// <summary>Four address bytes of the local endpoint, or 0x7F000001 when that address is not IPv4.</summary>
    static byte[] Seed(TcpClient client) {
        uint seed = SeedWhenNotIpv4;
        if (client.Client?.LocalEndPoint is IPEndPoint ep && ep.Address.AddressFamily == AddressFamily.InterNetwork) {
            var b = ep.Address.GetAddressBytes();
            if (b.Length == 4)
                seed = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
        return [(byte)(seed >> 24), (byte)(seed >> 16), (byte)(seed >> 8), (byte)seed];
    }

    static void WriteDelete(NetworkStream stream, UOLoginCrypt crypt, TcpClient client) {
        // ClassicUO LoginScene.DeleteCharacter sends 0x83 on the game socket while the step is CharacterSelection.
        if (!_gameStream || _inWorld) return;
        int index;
        lock (Gate) {
            if (_deleteIndex is not int i) return;
            index = i;
            _deleteIndex = null;
        }
        var pkt = OutgoingPackets.Send_DeleteCharacter((byte)index, ClientIp(client));
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static bool WritePlay(NetworkStream stream, UOLoginCrypt crypt, TcpClient client) {
        int index;
        string name;
        lock (Gate) {
            if (_playIndex is not int i) return false;
            index = i;
            name = _playName ?? "";
            _playIndex = null;
            _playName = null;
        }
        var pkt = UOGamePackets.PlayCharacter(name, index, ClientIp(client));
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
        _inWorld = true;
        _gameReady = true;
        _nextPing = Environment.TickCount == 0 ? -1 : Environment.TickCount;
        return true;
    }

    static uint ClientIp(TcpClient client) {
        if (client?.Client?.LocalEndPoint is IPEndPoint ep && ep.Address.AddressFamily == AddressFamily.InterNetwork) {
            var b = ep.Address.GetAddressBytes();
            if (b.Length == 4)
                return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
        return SeedWhenNotIpv4;
    }

    static bool Mounted() {
        lock (Gate) {
            foreach (var e in _equip.Values)
                if (e.Parent == _player && e.Layer == 0x19) return true;
        }
        return false;
    }

    static void WriteWalk(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_inWorld || _walkFailed) return;
        var now = Environment.TickCount;
        if (unchecked(now - _nextWalk) < 0) return;
        byte dir;
        lock (Gate) {
            if (_walks.Count == 0 || _unaccepted >= 5) return;
            dir = _walks.Dequeue();
        }
        var key = UOGamePackets.TakeFastWalk(_fastKeys);
        var seq = _seq;
        if (_seq == 0xFF) _seq = 1;
        else _seq++;
        var pkt = OutgoingPackets.Send_WalkRequest(dir, seq, false, key);
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
        var facing = (byte)(dir & 7);
        var turn = facing != (_pdir & 7);
        var run = (dir & 0x80) != 0;
        var delay = turn ? 80 : Mounted() ? (run ? 100 : 200) : (run ? 200 : 400);
        _nextWalk = unchecked(now + delay);
        _stepRun = !turn && (dir & 0x80) != 0;
        _stepUntil = turn ? now : _nextWalk;
        if (turn) Face(facing);
        if (_sentCount < _sent.Length) {
            _sent[_sentCount] = seq;
            _sentX[_sentCount] = _px;
            _sentY[_sentCount] = _py;
            _sentCount++;
        }
        _unaccepted++;
    }

    /// <summary>0x22. A known sequence leaves the outstanding list. An unknown one queues one 3-byte 0x22 and stops walking until 0x20 or 0x21.</summary>
    static bool ConfirmWalk(byte sequence) {
        var found = -1;
        for (var i = 0; i < _sentCount; i++) {
            if (_sent[i] != sequence) continue;
            found = i;
            break;
        }
        if (found < 0) {
            if (!_resyncSent) {
                lock (Gate) _out.Enqueue(OutgoingPackets.Send_Resync());
                WalkFailHook?.Invoke(sequence);
                _resyncSent = true;
            }
            _walkFailed = true;
            _sentCount = 0;
            _unaccepted = 0;
            return false;
        }
        // ClassicUO WalkerManager.ConfirmWalk writes RangeSize from the matched step.
        _rangeX = _sentX[found];
        _rangeY = _sentY[found];
        for (var i = found + 1; i < _sentCount; i++) {
            _sent[i - 1] = _sent[i];
            _sentX[i - 1] = _sentX[i];
            _sentY[i - 1] = _sentY[i];
        }
        _sentCount--;
        if (_unaccepted > 0) _unaccepted--;
        return true;
    }

    static void ResetWalker() {
        _seq = 0;
        _nextWalk = 0;
        _sentCount = 0;
        _unaccepted = 0;
        _walkFailed = false;
        _resyncSent = false;
        _stepUntil = 0;
        lock (Gate) _walks.Clear();
        WalkResetHook?.Invoke();
    }

    static void Face(byte facing) {
        lock (Gate) {
            _pdir = facing;
            if (_player != 0 && _mobiles.TryGetValue(_player, out var m))
                _mobiles[_player] = new UOMobileState(_player, m.Body, _px, _py, _pz, _pdir, m.Notoriety, m.Flags, m.Hue);
            _revision++;
        }
    }

    static void WriteCreate(NetworkStream stream, UOLoginCrypt crypt, TcpClient client) {
        if (!_gameStream || _inWorld) return;
        string name;
        bool female;
        int slot;
        lock (Gate) {
            if (!_create) return;
            name = _createName ?? "";
            female = _createFemale;
            slot = _createSlot;
            _create = false;
        }
        var pkt = UOGamePackets.CreateCharacter(name, female, slot, ClientIp(client));
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static void WriteUse(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_inWorld) return;
        uint serial;
        lock (Gate) {
            if (_uses.Count == 0) return;
            serial = _uses.Dequeue();
        }
        var pkt = UOGamePackets.Use(serial);
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static void WriteSay(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_inWorld) return;
        string text;
        ushort hue;
        lock (Gate) {
            if (_says.Count == 0) return;
            (text, hue) = _says.Dequeue();
        }
        var pkt = UOGamePackets.UnicodeSay(text, hue);
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static void QueueEnter(uint serial) {
        if (serial == 0) return;
        lock (Gate) {
            if (_entered) return;
            _entered = true;
            var version = _clientVersion;
            if (version >= ClientVersion.CV_200) {
                _out.Enqueue(UOGamePackets.WindowSize((uint)_windowWidth, (uint)_windowHeight));
                _out.Enqueue(UOGamePackets.Language(_language));
            }
            _out.Enqueue(UOGamePackets.VersionPacket(_versionText));
            _out.Enqueue(UOGamePackets.Click(serial));
            MarkHitsPending(serial);
            _out.Enqueue(UOGamePackets.StatusRequest(serial));
            _out.Enqueue(UOGamePackets.SkillsRequest(serial));
            if (version >= ClientVersion.CV_306E) _out.Enqueue(UOGamePackets.ClientType(version));
            // ClassicUO LoginComplete sends world.ClientViewRange.
            if (version >= ClientVersion.CV_305D) _out.Enqueue(UOGamePackets.ViewRange(_viewRange));
        }
    }

    static void WriteOut(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_inWorld) return;
        List<byte[]> batch;
        lock (Gate) {
            if (_out.Count == 0) return;
            batch = new List<byte[]>(_out.Count);
            while (_out.Count > 0) batch.Add(_out.Dequeue());
        }
        foreach (var pkt in batch) {
            crypt.EncryptGame(pkt);
            stream.Write(pkt, 0, pkt.Length);
        }
        stream.Flush();
    }

    /// <summary>ClassicUO LoginScene.Update SendPing. One 0x73. The login scene owns the 60s character-list clock.</summary>
    public static void SendPing() {
        if (!_gameStream) return;
        lock (Gate) {
            _pingSent = Environment.TickCount;
            _out.Enqueue(UOGamePackets.Ping(_pingIdx));
            _pingIdx = (byte)((_pingIdx + 1) % 5);
        }
    }

    static void WritePing(NetworkStream stream, UOLoginCrypt crypt) {
        var interval = 1000;
        // ClassicUO LoginScene.Update pings before the world. GameScene pings every second in the world.
        if (!_inWorld) return;
        if (_nextPing == 0) return;
        var now = Environment.TickCount;
        if (unchecked(now - _nextPing) < 0) return;
        _nextPing = unchecked(now + interval);
        lock (Gate) _pingSent = now;
        var pkt = UOGamePackets.Ping(_pingIdx);
        _pingIdx = (byte)((_pingIdx + 1) % 5);
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    /// <summary>ClassicUO GameScene.Update calls SendMegaClilocRequests every frame. From CV_5090 up to 15 serials go out on 0xD6. Older clients send one 0xBF 0x0010 per serial.</summary>
    static void WriteMegaCliloc(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_inWorld) return;
        byte[] mega = null;
        List<byte[]> old = null;
        lock (Gate) {
            if (!TooltipsOn() || _cliloc.Count == 0) return;
            if (_clientVersion >= ClientVersion.CV_5090) mega = UOGamePackets.MegaClilocRequest(_cliloc);
            else {
                old = new List<byte[]>(_cliloc.Count);
                for (var i = 0; i < _cliloc.Count; i++) old.Add(OutgoingPackets.Send_MegaClilocRequest_Old(_cliloc[i]));
                _cliloc.Clear();
            }
        }
        if (mega != null) {
            crypt.EncryptGame(mega);
            stream.Write(mega, 0, mega.Length);
            stream.Flush();
            return;
        }
        if (old == null) return;
        for (var i = 0; i < old.Count; i++) {
            var pkt = old[i];
            crypt.EncryptGame(pkt);
            stream.Write(pkt, 0, pkt.Length);
        }
        stream.Flush();
    }

    static void SetSkills(List<UOSkillState> rows, bool single) {
        lock (Gate) {
            foreach (var row in rows) {
                if (row.Name != null) {
                    _skillNames[row.Id] = row.Name;
                    _skillClickable[row.Id] = row.Clickable;
                    continue;
                }
                var had = _skills.TryGetValue(row.Id, out var prev);
                var changed = single && had && prev.Value != row.Value;
                _skills[row.Id] = row;
                if (!changed) continue;
                var name = _skillNames.TryGetValue(row.Id, out var known) && known.Length > 0 ? known : "skill " + row.Id;
                _skillChanges.Enqueue((name, prev.Value, row.Value));
            }
            _revision++;
        }
    }

    static void SetLight(bool personal, byte level) {
        if (level > 0x1E) level = 0x1E;
        lock (Gate) {
            if (personal) _personal = level;
            else _overall = level;
            _revision++;
        }
    }

    static void SetSeason(byte season, byte music) {
        if (season > 4) season = 0;
        lock (Gate) {
            // ClassicUO Season returns when the player is dead and the packet season is desolation.
            if (season == 4 && PlayerDeadLocked()) return;
            _season = season;
            _music = music;
            _seasonEvents.Enqueue((season, music));
            _revision++;
        }
    }

    static bool PlayerDeadLocked() {
        if (_pbody == 0x0192 || _pbody == 0x0193 || (_pbody >= 0x025F && _pbody <= 0x0260) || _pbody == 0x2B6 || _pbody == 0x02B7) return true;
        return _dead.Contains(_player);
    }

    static void WriteAck(NetworkStream stream, UOLoginCrypt crypt) {
        if (!_gameStream) return;
        byte[] pkt;
        lock (Gate) {
            pkt = _ack;
            _ack = null;
        }
        if (pkt == null) return;
        crypt.EncryptGame(pkt);
        stream.Write(pkt, 0, pkt.Length);
        stream.Flush();
    }

    static bool IngestGame(byte[] src, int n, UOLoginCrypt crypt, ref byte[] acc, ref int accLen, int id) {
        var raw = src.AsSpan(0, n);
        crypt.DecryptGame(raw);
        var decoded = new byte[n * 8 + 64];
        int produced;
        try { produced = _huff.Decompress(raw, decoded); }
        catch (Exception ex) {
            Fail(ex.Message, id);
            return false;
        }
        if (produced <= 0) return true;
        if (accLen + produced > acc.Length) {
            var bigger = new byte[Math.Max(acc.Length * 2, accLen + produced)];
            Buffer.BlockCopy(acc, 0, bigger, 0, accLen);
            acc = bigger;
        }
        Buffer.BlockCopy(decoded, 0, acc, accLen, produced);
        accLen += produced;
        var used = 0;
        while (used < accLen) {
            var need = PacketLength(acc.AsSpan(used, accLen - used));
            if (need == 0) break;
            if (need < 0) {
                Fail($"unknown packet 0x{acc[used]:X2}", id);
                return false;
            }
            if (HandleGame(acc, used, need, id) == HandleResult.Stop) return false;
            used += need;
        }
        if (used > 0 && accLen > used) {
            Buffer.BlockCopy(acc, used, acc, 0, accLen - used);
            accLen -= used;
        }
        else if (used > 0) accLen = 0;
        return true;
    }

    static HandleResult HandleGame(byte[] p, int o, int len, int id) {
        switch (p[o]) {
            case 0x1B:
                if (UOGamePackets.LoginConfirm(p, o, out var serial, out var body, out var x, out var y, out var z, out var dir)) {
                    ResetWalker();
                    SetPlayer(serial, body, x, y, z, dir, post: true);
                    QueueEnter(serial);
                }
                return HandleResult.Continue;
            case 0x55:
                PostWorld();
                // ClassicUO LoginComplete: RequestMobileStatus, OpenChat, SkillsRequest. DoubleClickDelayed stays on TakeLoginComplete.
                if (_player != 0) RequestMobileStatus(_player);
                lock (Gate) {
                    if (!_chatSent && _player != 0) {
                        _chatSent = true;
                        _loginComplete = true;
                        _out.Enqueue(OutgoingPackets.Send_OpenChat(""));
                    }
                    if (_player != 0) _out.Enqueue(UOGamePackets.SkillsRequest(_player));
                }
                QueueEnter(_player);
                return HandleResult.Continue;
            case 0x20:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.UpdatePlayer(p, o, len, out serial, out body, out x, out y, out z, out dir, out var playerHue, out var playerFlags) && serial == _player) {
                    ApplyUpdatePlayer(serial, body, x, y, z, dir, playerHue, playerFlags);
                    NoteAbilityRefresh();
                }
                return HandleResult.Continue;
            case 0x21:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.MoveReject(p, o, out x, out y, out dir, out z)) {
                    ResetWalker();
                    WalkDenyHook?.Invoke(p[o + 1], x, y, (sbyte)z);
                    SetPlayer(_player, _pbody, x, y, z, dir, post: false);
                    lock (Gate) { _weather = _wcount = _wtemp = 0; _weatherEvents.Enqueue((true, 0, 0, 0)); }
                }
                return HandleResult.Continue;
            case 0x22:
                if (_player == 0) return HandleResult.Continue;
                if (len >= 3) {
                    var seq = p[o + 1];
                    var noto = (byte)(p[o + 2] & ~0x40);
                    if (noto == 0 || noto >= 8) noto = 1;
                    var confirmed = false;
                    lock (Gate) {
                        _noto = noto;
                        _revision++;
                        confirmed = ConfirmWalk(seq);
                        if (_player != 0 && _mobiles.TryGetValue(_player, out var mob))
                            _mobiles[_player] = new UOMobileState(mob.Serial, mob.Body, mob.X, mob.Y, mob.Z, mob.Direction, noto, mob.Flags, mob.Hue);
                    }
                    if (confirmed)
                        WalkConfirmHook?.Invoke(seq);
                }
                return HandleResult.Continue;
            case 0xD2:
            case 0x77:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.Moving(p, o, len, out serial, out body, out x, out y, out z, out dir, out var moveHue, out var moveFlags, out var moveNoto)) {
                    var known = false;
                    lock (Gate) known = _mobiles.ContainsKey(serial);
                    if (known) SetMobile(serial, body, x, y, z, dir, notoriety: moveNoto, flags: moveFlags, hue: moveHue);
                }
                return HandleResult.Continue;
            case 0x78: {
                if (_player == 0) return HandleResult.Continue;
                var equip = new List<UOEquipState>();
                if (UOGamePackets.Incoming(p, o, len, out serial, out body, out x, out y, out z, out dir, equip, out var mobNoto, out var mobFlags, out var incHue)) {
                    SetMobile(serial, body, x, y, z, dir, equip, mobNoto, mobFlags, incHue);
                    if (serial == _player) NoteAbilityRefresh();
                }
                return HandleResult.Continue;
            }
            case 0x2E:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.WornItem(p, o, len, out var worn)) {
                    SetEquip(worn);
                    if (worn.Parent == _player && (worn.Layer == 0x01 || worn.Layer == 0x02)) NoteAbilityRefresh();
                }
                return HandleResult.Continue;
            case 0x11:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.Status(p, o, len, out var status)) {
                    // ClassicUO CharacterStatus returns when world.Get is null.
                    if (!HasEntity(status.Serial)) return HandleResult.Continue;
                    SetStatus(status);
                    if (status.Serial == _player && UOGamePackets.StatusRace(p, o, len, out var race))
                        SetPlayerRace(race);
                    if (status.Serial == _player && UOGamePackets.StatusPlayer(p, o, len, _clientVersion, out var playerStats))
                        SetPlayerStats(playerStats);
                }
                return HandleResult.Continue;
            case 0xA1:
                if (UOGamePackets.Vital(p, o, len, out serial, out var cur, out var max))
                    SetVital(serial, 0, cur, max);
                return HandleResult.Continue;
            case 0xA2:
                if (UOGamePackets.Vital(p, o, len, out serial, out cur, out max))
                    SetVital(serial, 1, cur, max);
                return HandleResult.Continue;
            case 0xA3:
                if (UOGamePackets.Vital(p, o, len, out serial, out cur, out max))
                    SetVital(serial, 2, cur, max);
                return HandleResult.Continue;
            case 0x1C:
                if (UOGamePackets.AsciiSpeech(p, o, len, out var line, out var probe)) {
                    FillSpeechName(line, false);
                    NoteSpeech(line, probe);
                }
                return HandleResult.Continue;
            case 0xAE:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.UnicodeSpeech(p, o, len, out line, out probe)) {
                    FillSpeechName(line, false);
                    NoteSpeech(line, probe);
                }
                return HandleResult.Continue;
            case 0x88:
                if (UOGamePackets.OpenPaperdoll(p, o, len, out serial, out var title, out var flags))
                    lock (Gate) {
                        // ClassicUO OpenPaperdoll returns when World.Mobiles.Get is null, then mobile.Title = text.
                        if (_mobiles.ContainsKey(serial)) {
                            _titles[serial] = title ?? "";
                            _paperdolls.Enqueue((serial, title, flags));
                        }
                    }
                return HandleResult.Continue;
            case 0x24:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.OpenContainer(p, o, len, out serial, out var gump)) {
                    lock (Gate) {
                        // ClassicUO OpenContainer returns when the spellbook item, the vendor mobile, or the container item is missing.
                        if (gump == 0x0030) {
                            if (_mobiles.ContainsKey(serial)) _vendors.Enqueue(serial);
                        }
                        else {
                            ushort openGraphic = 0;
                            var found = false;
                            if (_items.TryGetValue(serial, out var openItem)) { openGraphic = openItem.Graphic; found = true; }
                            else if (_contents.TryGetValue(serial, out var openRow)) { openGraphic = openRow.Graphic; found = true; }
                            else if (_equip.TryGetValue(serial, out var openWorn)) { openGraphic = openWorn.Graphic; found = true; }
                            if (found) {
                                if (gump == 0xFFFF) _spellbooks.Enqueue(serial);
                                else _containers.Enqueue((serial, gump));
                                // ClassicUO OpenContainer sets Opened when the item exists, then clears a non-corpse, non-spellbook container.
                                _opened.Add(serial);
                                if (gump != 0xFFFF && openGraphic != 0x2006) {
                                    ClearContentsLocked(serial, true);
                                    _revision++;
                                }
                            }
                        }
                    }
                }
                return HandleResult.Continue;
            case 0x25:
                if (!_inWorld) return HandleResult.Continue;
                // ClassicUO AddItemToContainer returns when world.Get(container) is null.
                if (UOGamePackets.ContainedItem(p, o, len, out var one) && HasEntity(one.Container)) {
                    SetContained(one, clear: false);
                    NoteBulletinAdd(one.Container, one.Serial);
                }
                return HandleResult.Continue;
            case 0x3C: {
                if (!_inWorld) return HandleResult.Continue;
                var rows = new List<UOContainedState>();
                // ClassicUO clears and adds only while that container exists. An empty count stores nothing.
                if (UOGamePackets.ContainedItems(p, o, len, rows) && rows.Count > 0 && HasEntity(rows[0].Container)) {
                    SetContained(rows);
                    for (var i = 0; i < rows.Count; i++)
                        if (HasEntity(rows[i].Container)) NoteBulletinAdd(rows[i].Container, rows[i].Serial);
                }
                return HandleResult.Continue;
            }
            case 0x1A:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.WorldItem(p, o, len, out var iserial, out var graphic, out var graphicInc, out x, out y, out z, out var count, out var itemDir, out var itemHue, out var itemFlags)) {
                    // ClassicUO UpdateItem sets type 2 when graphic >= 0x4000, before the increment is added.
                    var multi = graphic >= 0x4000;
                    // ClassicUO UpdateGameObject treats a mobile serial as a mobile when type != 3.
                    if (IsMobile(iserial)) {
                        graphic = (ushort)(graphic + graphicInc);
                        SetMobile(iserial, graphic, x, y, z, itemDir, flags: itemFlags, hue: itemHue);
                    }
                    else {
                        // ClassicUO adds the increment unless the graphic is 0x2006. Type 2 then stores graphic & 0x3FFF.
                        if (graphic != 0x2006) graphic = (ushort)(graphic + graphicInc);
                        if (multi) {
                            graphic = (ushort)(graphic & 0x3FFF);
                            SetItem(iserial, graphic, x, y, z, count, itemDir, itemHue, itemFlags, 2);
                        }
                        else SetItem(iserial, graphic, x, y, z, count, itemDir, itemHue, itemFlags);
                    }
                }
                return HandleResult.Continue;
            case 0x1D:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.DeleteObject(p, o, len, out var gone) && gone != _player) {
                    var exists = false;
                    var dropHold = false;
                    lock (Gate) {
                        exists = _mobiles.ContainsKey(gone) || _items.ContainsKey(gone) || _contents.ContainsKey(gone) || _equip.ContainsKey(gone);
                        if (exists) {
                            ushort goneGraphic = 0;
                            uint goneCont = 0;
                            var contained = false;
                            if (_contents.TryGetValue(gone, out var goneRow)) {
                                goneGraphic = goneRow.Graphic;
                                goneCont = goneRow.Container;
                                contained = true;
                                // ClassicUO DeleteObject: cont == Player && Layer.Invalid clears ItemHold. A _contents row has no Layer; Container == player is that case.
                                if ((goneRow.Container & 0x7FFFFFFF) == _player) dropHold = true;
                            }
                            else if (_equip.TryGetValue(gone, out var goneWorn)) {
                                goneGraphic = goneWorn.Graphic;
                                goneCont = goneWorn.Parent;
                                contained = true;
                            }
                            if (contained && goneGraphic == 0x0EB0 && goneCont > 0 && goneCont < 0x80000000) _removedBulletins.Enqueue(gone);
                        }
                    }
                    if (dropHold) ClearHold();
                    if (exists && (CorpseObjectExists == null || !CorpseObjectExists(gone))) {
                        var weapon = false;
                        lock (Gate) {
                            if (_equip.TryGetValue(gone, out var wornGone) && wornGone.Parent == _player && (wornGone.Layer == 0x01 || wornGone.Layer == 0x02))
                                weapon = true;
                        }
                        RemoveActor(gone);
                        if (weapon) NoteAbilityRefresh();
                    }
                }
                return HandleResult.Continue;
            case 0xF3:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.WorldObject(p, o, len, out var kind, out iserial, out graphic, out x, out y, out z, out dir, out var objHue, out var objFlags, out var amount)) {
                    // ClassicUO UpdateItemSA skips the player unless the packet is a 0xF7 subpacket.
                    // ClassicUO UpdateGameObject treats a mobile serial as a mobile when type != 3.
                    if (IsMobile(iserial) && kind != 3) {
                        if (iserial != _player) SetMobile(iserial, graphic, x, y, z, dir, flags: objFlags, hue: objHue);
                    }
                    else if (iserial != _player) {
                        // ClassicUO UpdateGameObject type 2 stores graphic & 0x3FFF after the increment.
                        if (kind == 2) graphic = (ushort)(graphic & 0x3FFF);
                        SetItem(iserial, graphic, x, y, z, amount, dir, objHue, objFlags, kind);
                    }
                }
                return HandleResult.Continue;
            case 0x3A: {
                if (!_inWorld) return HandleResult.Continue;
                var rows = new List<UOSkillState>();
                if (UOGamePackets.Skills(p, o, len, rows, out var single)) {
                    SetSkills(rows, single);
                    var skillType = o + 3 < p.Length ? p[o + 3] : (byte)0;
                    lock (Gate) {
                        if (!single && skillType != 0xFE && (skillType == 1 || skillType == 3 || _skillsRequested)) {
                            _skillsRequested = false;
                            _openSkills = true;
                        }
                    }
                }
                return HandleResult.Continue;
            }
            case 0x4E:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.PersonalLight(p, o, len, out var who, out var personal) && who == _player)
                    SetLight(true, personal);
                return HandleResult.Continue;
            case 0x4F:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.OverallLight(p, o, len, out var overall))
                    SetLight(false, overall);
                return HandleResult.Continue;
            case 0xB9:
                if (UOGamePackets.Features(p, o, len, out var feat))
                    lock (Gate) { _features = feat; _revision++; }
                return HandleResult.Continue;
            case 0xBC:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.Season(p, o, len, out var season, out var music))
                    SetSeason(season, music);
                return HandleResult.Continue;
            case 0xBD:
                lock (Gate) _out.Enqueue(UOGamePackets.VersionPacket(_versionText));
                return HandleResult.Continue;
            case 0xC1:
            case 0xCC:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.ClilocSpeech(p, o, len, out line)) {
                    // ClassicUO DisplayClilocString closes the party invite on these two clilocs before the text is shown.
                    if (len >= 18) {
                        var cliloc = ReadU32(p, o + 14);
                        if (cliloc == 1008092 || cliloc == 1005445) lock (Gate) _partyInviteClose = true;
                    }
                    FillSpeechName(line, true);
                    if (!DropClilocLabel(line)) NoteSpeech(line, false);
                }
                return HandleResult.Continue;
            case 0xC8:
                if (len > 1) lock (Gate) { _viewRange = p[o + 1]; _revision++; }
                return HandleResult.Continue;
            case 0xB0: {
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.PlainGump(p, o, len, out var open))
                    lock (Gate) _gumps.Enqueue(new UOGumpEvent(open));
                return HandleResult.Continue;
            }
            case 0xDD: {
                if (UOGamePackets.CompressedGump(p, o, len, out var open))
                    lock (Gate) _gumps.Enqueue(new UOGumpEvent(open));
                return HandleResult.Continue;
            }
            case 0xBF:
                // Subcommand 0x0001 is the fast-walk stack. 0x0002 adds a key. 0x0008 is the facet. 0x0004 closes a gump. 0x0014 is the popup.
                UOGamePackets.FastWalk(p, o, len, _fastKeys);
                if (UOGamePackets.TryFacet(p, o, len, out var facet)) {
                    lock (Gate) _mapIndex = facet;
                    FacetSwitch?.Invoke(facet);
                }
                if (UOGamePackets.TryCloseGump(p, o, len, out var gser, out var gbutton))
                    lock (Gate) _gumps.Enqueue(new UOGumpEvent(gser, gbutton));
                if (UOGamePackets.TryPopupMenu(p, o, len, out var popup))
                    lock (Gate) _popups.Enqueue(popup);
                UOParty.Parse(p, o, len);
                // Subcommand 0x2A is the race changer. Other subcommands return inside RaceChange.
                PacketHandlers.RaceChange(p, o, len);
                NoteExtended(p, o, len);
                return HandleResult.Continue;
            case 0x73:
                // ClassicUO PingReceived stores the echoed index, then Ping averages the five samples.
                if (len >= 2) {
                    var idx = p[o + 1];
                    lock (Gate) {
                        _pingMs = unchecked((uint)(Environment.TickCount - _pingSent));
                        _pings[idx % 5] = _pingMs;
                    }
                }
                return HandleResult.Continue;
            case 0x6C:
                if (UOGamePackets.TargetCursor(p, o, len, out var tkind, out var tid, out var ttype))
                    lock (Gate) {
                        _target = true;
                        _targetKind = tkind;
                        _targetId = tid;
                        _targetType = ttype;
                        _revision++;
                    }
                return HandleResult.Continue;
            case 0x7C:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Menu(p, o, len, out var menu))
                    lock (Gate) _menus.Enqueue(menu);
                return HandleResult.Continue;
            case 0x72:
                if (!_inWorld) return HandleResult.Continue;
                if (len >= 2) lock (Gate) { _war = p[o + 1] != 0; _revision++; }
                return HandleResult.Continue;
            case 0x9A:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Prompt(p, o, len, out var pid))
                    lock (Gate) { _prompt = true; _promptUnicode = false; _promptId = pid; _revision++; }
                return HandleResult.Continue;
            case 0xC2:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Prompt(p, o, len, out pid))
                    lock (Gate) { _prompt = true; _promptUnicode = true; _promptId = pid; _revision++; }
                return HandleResult.Continue;
            case 0xAB:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.TextEntry(p, o, len, out var entry))
                    lock (Gate) _entries.Enqueue(entry);
                return HandleResult.Continue;
            case 0x07:
                return HandleResult.Continue;
            case 0x27: {
                if (!_inWorld) return HandleResult.Continue;
                uint splitSerial;
                lock (Gate) splitSerial = _hold;
                ClearHold();
                // ClassicUO DenyMoveItem journals GetError(0x27) with hue 0x03B2, font 3, MessageType.System.
                if (len >= 2 && p[o + 1] < DenyText.Length)
                    NoteSpeech(new UOSpeechState(0, "", DenyReason(p[o + 1]), 0x03B2, 1, 3), false);
                if (splitSerial != 0) lock (Gate) _splitDeny = splitSerial;
                return HandleResult.Continue;
            }
            case 0x28:
            case 0x29:
                if (!_inWorld) return HandleResult.Continue;
                ClearHold();
                return HandleResult.Continue;
            case 0x05:
                return HandleResult.Continue;
            case 0xAA:
                if (UOGamePackets.Attacked(p, o, len, out var attacked)) {
                    uint previous;
                    lock (Gate) { previous = _lastAttack; _lastAttack = attacked; _revision++; }
                    CloseStatus(previous);
                    RequestMobileStatus(attacked);
                }
                return HandleResult.Continue;
            case 0x97:
                if (!_inWorld) return HandleResult.Continue;
                if (len >= 2 && _gameReady)
                    lock (Gate) _serverWalks.Enqueue(p[o + 1]);
                return HandleResult.Continue;
            case 0x98:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.UpdateName(p, o, len, out var named, out var nm)) {
                    if (!string.IsNullOrEmpty(nm)) lock (Gate) _mapNames.Enqueue((named, nm));
                    if (HasEntity(named)) lock (Gate) { _names[named] = nm ?? ""; _revision++; }
                }
                return HandleResult.Continue;
            case 0x54:
                if (_player == 0) return HandleResult.Continue;
                if (UOGamePackets.Sound(p, o, len, out var snd, out var sndX, out var sndY, out var sndAt))
                    lock (Gate) {
                        _sound = snd;
                        _sounds.Enqueue((snd, sndX, sndY, sndAt));
                    }
                return HandleResult.Continue;
            case 0x6D:
                if (UOGamePackets.Music(p, o, len, out var song, out var stop))
                    lock (Gate) {
                        _song = stop ? (byte)0 : song;
                        _songs.Enqueue((song, stop));
                    }
                return HandleResult.Continue;
            case 0x65:
                // ClassicUO SetWeather returns when GameScene is null.
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Weather(p, o, len, out var wtype, out var wcount, out var wtemp))
                    lock (Gate) { _weather = wtype; _wcount = wcount; _wtemp = wtemp; _weatherEvents.Enqueue((false, wtype, wcount, wtemp)); }
                return HandleResult.Continue;
            case 0x5B:
                return HandleResult.Continue;
            case 0x23:
                NoteDrag(p, o, len);
                return HandleResult.Continue;
            case 0x70:
            case 0xC0:
            case 0xC7:
                NoteGraphic(p, o, len);
                return HandleResult.Continue;
            case 0x2F:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Swing(p, o, len, out var swingAtk, out var swingDef))
                    lock (Gate) { _swings.Enqueue((swingAtk, swingDef)); }
                return HandleResult.Continue;
            case 0x6E:
                if (UOGamePackets.CharacterAnimation(p, o, len, out var aser, out var aact, out var aframes, out var arep, out var afwd, out var aagain, out var adelay))
                    NoteAnimation(aser, aact, aframes, arep, afwd, aagain, adelay);
                return HandleResult.Continue;
            case 0xE2:
                if (UOGamePackets.NewCharacterAnimation(p, o, len, out serial, out var ntype, out var naction, out var nmode))
                    NoteNewAnim(serial, ntype, naction, nmode);
                return HandleResult.Continue;
            case 0xD1: {
                bool quit;
                uint featureBits;
                lock (Gate) { quit = _disconnectRequested; featureBits = _clientFlags; }
                if (quit && (featureBits & 0x02) != 0 && len >= 2 && o + 1 < p.Length) {
                    if (p[o + 1] != 0) LeaveLocal();
                    else {
                        // Server refused the logout. ClassicUO leaves DisconnectionRequested set.
                    }
                }
                return HandleResult.Continue;
            }
            case 0xBE:
                return HandleResult.Continue;
            case 0x2C:
                if (len >= 2 && p[o + 1] != 1) {
                    lock (Gate) {
                        _weather = _wcount = _wtemp = 0;
                        _weatherEvents.Enqueue((true, 0, 0, 0));
                        _deathMusic = true;
                        _deathScreen = true;
                        _out.Enqueue(UOGamePackets.WarMode(false));
                    }
                }
                return HandleResult.Continue;
            case 0x2D:
                if (UOGamePackets.MobileAttributes(p, o, len, out serial, out var ahits, out var ahitsMax, out var amana, out var amanaMax, out var astam, out var astamMax))
                    SetAttributes(serial, ahits, ahitsMax, amana, amanaMax, astam, astamMax);
                return HandleResult.Continue;
            case 0x38:
                if (_inWorld && UOGamePackets.Pathfinding(p, o, len, out var pathX, out var pathY, out var pathZ))
                    lock (Gate) _path.Add(new UOPathPoint(pathX, pathY, pathZ));
                return HandleResult.Continue;
            case 0x74: {
                if (!_inWorld) return HandleResult.Continue;
                var prices = new List<uint>();
                // ClassicUO BuyList returns when the bag item or its vendor mobile is missing.
                if (UOGamePackets.BuyList(p, o, len, out var bag, prices) && HasItem(bag)) {
                    var vendor = VendorOf(bag);
                    var present = false;
                    lock (Gate) present = _mobiles.ContainsKey(vendor);
                    if (present) {
                        lock (Gate) _shops.Enqueue(new UOShop(vendor, true));
                        SetPrices(bag, prices);
                    }
                }
                return HandleResult.Continue;
            }
            case 0x9E: {
                if (!_inWorld) return HandleResult.Continue;
                // ClassicUO SellList returns when the vendor mobile is missing.
                if (UOGamePackets.SellList(p, o, len, out var vendor)) {
                    var present = false;
                    lock (Gate) present = _mobiles.ContainsKey(vendor);
                    if (present) lock (Gate) _shops.Enqueue(new UOShop(vendor, false));
                }
                return HandleResult.Continue;
            }
            case 0x6F:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.Trade(p, o, len, out var tradeType, out var tradeSerial, out var tradeName, out var tradeId1, out var tradeId2, out var tradeKind, out var tradeGold, out var tradePlatinum)) {
                    // ClassicUO SecureTrading returns when either trader is missing. world.Get is the socket map.
                    if (tradeType == 0 && (!HasMobile(tradeId1) || !HasMobile(tradeId2))) return HandleResult.Continue;
                    if (tradeType <= 4)
                        lock (Gate) _trades.Enqueue(new UOTrade(tradeSerial, tradeName, tradeType == 0, tradeId1, tradeId2, tradeKind, tradeGold, tradePlatinum));
                }
                return HandleResult.Continue;
            case 0x95:
                if (UOGamePackets.DyeWindow(p, o, len, out var dyeSerial, out var dyeGraphic))
                    lock (Gate) _dyes.Enqueue(new UODye(dyeSerial, dyeGraphic));
                return HandleResult.Continue;
            case 0x3B:
                if (!_inWorld) return HandleResult.Continue;
                if (UOGamePackets.VendorClose(p, o, len, out var shopClose))
                    lock (Gate) _shops.Enqueue(new UOShop(shopClose, false, false));
                return HandleResult.Continue;
            case 0x0B:
                // ClassicUO Damage returns when world.Player is null, and adds only when world.Get finds the serial and amount > 0.
                if (_player != 0 && UOGamePackets.Damage(p, o, len, out var dmgSerial, out var dmgAmount) && dmgAmount > 0 && HasEntity(dmgSerial))
                    lock (Gate) _damages.Enqueue((dmgSerial, dmgAmount));
                return HandleResult.Continue;
            case 0x16:
            case 0x17: {
                if (_player != 0) {
                    var marks = new List<(ushort type, bool enabled)>();
                    if (UOGamePackets.HealthBar(p, o, len, out serial, marks))
                        SetHealth(serial, marks);
                }
                return HandleResult.Continue;
            }
            case 0x89: {
                if (!_inWorld) return HandleResult.Continue;
                var corpse = new List<UOCorpseEquip>();
                if (UOGamePackets.CorpseEquipment(p, o, len, out serial, corpse))
                    SetCorpse(serial, corpse);
                return HandleResult.Continue;
            }
            case 0xBA:
                if (UOGamePackets.QuestArrow(p, o, len, out var show, out var ax, out var ay, out serial))
                    SetArrow(show, ax, ay, serial);
                return HandleResult.Continue;
            case 0xD6: {
                if (!_inWorld) return HandleResult.Continue;
                var strength = 0;
                lock (Gate) {
                    if (_status.TryGetValue(_player, out var st) && st.HasStats) strength = st.Str;
                }
                if (UOGamePackets.MegaCliloc(p, o, len, strength, out serial, out var pname, out var pdata, out var namecliloc, out var clilocs))
                    lock (Gate) {
                        _props[serial] = (pname ?? "", pdata ?? "");
                        _oplClilocs[serial] = clilocs ?? Array.Empty<int>();
                        // ClassicUO MegaCliloc sets entity.Name and namecliloc from the first OPL line for a non-mobile that exists.
                        if (!IsMobile(serial) && HasEntity(serial)) {
                            _names[serial] = pname ?? "";
                            _oplNameCliloc[serial] = namecliloc;
                        }
                        else _oplNameCliloc[serial] = 0;
                        _oplRev[serial] = ReadU32(p, o + 11);
                        _revision++;
                    }
                return HandleResult.Continue;
            }
            case 0xDC:
                if (UOGamePackets.OplInfo(p, o, len, out serial, out var oplRevision))
                    NoteOpl(serial, oplRevision);
                return HandleResult.Continue;
            case 0xDE:
                if (UOGamePackets.UpdateMobileStatus(p, o, len, out serial, out var mstatus, out var attacker))
                    lock (Gate) { _mobileStatus[serial] = (mstatus, attacker); _revision++; }
                return HandleResult.Continue;
            case 0xDF: {
                if (_player == 0) return HandleResult.Continue;
                var buffs = new List<UOBuffState>();
                if (UOGamePackets.BuffDebuff(p, o, len, out var btype, out var bremove, buffs))
                    lock (Gate) {
                        if (bremove) _buffs.Remove(btype);
                        else if (buffs.Count > 0) _buffs[buffs[buffs.Count - 1].Type] = buffs[buffs.Count - 1];
                        _revision++;
                    }
                return HandleResult.Continue;
            }
            case 0xA9: {
                if (_inWorld) return HandleResult.Continue;
                var names = ReadCharacterNames(p, o, len);
                if (names == null) {
                    Fail("bad character list", id);
                    return HandleResult.Stop;
                }
                Post(UOLoginPhase.CharactersReady, characters: names);
                return HandleResult.Continue;
            }
            case 0x82:
                if (_inWorld) return HandleResult.Continue;
                Fail(RejectReason(len > 1 ? p[o + 1] : (byte)0xFF), id);
                return HandleResult.Stop;
            case 0x53:
            case 0x85:
                // ClassicUO ReceiveLoginRejection returns when world.InGame.
                if (_inWorld) return HandleResult.Continue;
                PacketHandlers.ReceiveLoginRejection(p, o, len);
                Fail(LoginReject(p[o], len > 1 ? p[o + 1] : (byte)0xFF), id);
                return HandleResult.Stop;
            case 0xD3: {
                if (_player == 0) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                if (PacketHandlers.TakeUpdateObject(out var obj)) {
                    var equip = new List<UOEquipState>();
                    foreach (var e in obj.Equipment)
                        equip.Add(new UOEquipState(e.Serial, e.Graphic, e.Layer, e.Hue, obj.Serial));
                    SetMobile(obj.Serial, obj.Graphic, obj.X, obj.Y, obj.Z, obj.Direction, equip, obj.Notoriety, obj.Flags, obj.Hue);
                    if (obj.Serial == _player) NoteAbilityRefresh();
                }
                return HandleResult.Continue;
            }
            case 0xF7:
                if (_player == 0) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                while (PacketHandlers.TakeSubPacket(out var sub)) {
                    if (sub == null || sub.Length == 0 || sub[0] != 0xF3) continue;
                    if (UOGamePackets.WorldObject(sub, 0, sub.Length, out kind, out iserial, out graphic, out x, out y, out z, out dir, out objHue, out objFlags, out amount)) {
                        // ClassicUO UpdateItemSA calls UpdatePlayer when the 0xF7 serial is the player, regardless of type.
                        // UpdateGameObject treats a mobile serial as a mobile when type != 3.
                        if (iserial == _player) {
                            var playerBody = (ushort)((sub[8] << 8) | sub[9]);
                            ApplyUpdatePlayer(iserial, playerBody, x, y, z, dir, objHue, objFlags);
                            NoteAbilityRefresh();
                        }
                        else if (IsMobile(iserial) && kind != 3)
                            SetMobile(iserial, graphic, x, y, z, dir, flags: objFlags, hue: objHue);
                        else {
                            // ClassicUO UpdateGameObject type 2 stores graphic & 0x3FFF after the increment.
                            if (kind == 2) graphic = (ushort)(graphic & 0x3FFF);
                            SetItem(iserial, graphic, x, y, z, amount, dir, objHue, objFlags, kind);
                        }
                    }
                }
                return HandleResult.Continue;
            case 0xF6: {
                if (!_inWorld) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                if (PacketHandlers.TakeBoatMoving(out var boat)) {
                    var playerBoat = false;
                    lock (Gate) {
                        // ClassicUO returns when the boat item is missing, so nobody else moves.
                        if (_items.TryGetValue(boat.Serial, out var multi)) {
                            if (SmoothBoat) _boatSteps.Enqueue(boat);
                            else {
                                var changed = false;
                                var bz = (int)(sbyte)boat.Z;
                                _items[boat.Serial] = new UOItemState(boat.Serial, multi.Graphic, boat.X, boat.Y, bz, multi.Count, multi.Direction, multi.Hue, multi.Flags);
                                changed = true;
                                if (_mobiles.TryGetValue(boat.Serial, out var boatMob)) {
                                    _mobiles[boat.Serial] = new UOMobileState(boat.Serial, boatMob.Body, boat.X, boat.Y, bz, boatMob.Direction, boatMob.Notoriety, boatMob.Flags, boatMob.Hue);
                                    if (boat.Serial == _player) { _px = boat.X; _py = boat.Y; _pz = bz; playerBoat = true; }
                                    changed = true;
                                }
                                foreach (var ent in boat.Entities) {
                                    var ez = (int)(sbyte)ent.Z;
                                    if (_mobiles.TryGetValue(ent.Serial, out var mob)) {
                                        // ClassicUO BoatMoving keeps ent.Direction, and the player keeps world.Player.Direction.
                                        // A non-player tile change is ClassicUO UpdateGameObject EnqueueStep. Stored direction has no run bit.
                                        if (ent.Serial == _player) {
                                            _mobiles[ent.Serial] = new UOMobileState(ent.Serial, mob.Body, ent.X, ent.Y, ez, mob.Direction, mob.Notoriety, mob.Flags, mob.Hue);
                                            _px = ent.X; _py = ent.Y; _pz = ez; playerBoat = true;
                                        }
                                        else if (!EnqueueMobileStep(ent.Serial, ent.X, ent.Y, ez, (byte)(mob.Direction & 7), false)) {
                                            _mobiles[ent.Serial] = new UOMobileState(ent.Serial, mob.Body, ent.X, ent.Y, ez, mob.Direction, mob.Notoriety, mob.Flags, mob.Hue);
                                            _walkQueue.Remove(ent.Serial);
                                        }
                                        changed = true;
                                    }
                                    if (_items.TryGetValue(ent.Serial, out var item)) {
                                        _items[ent.Serial] = new UOItemState(ent.Serial, item.Graphic, ent.X, ent.Y, ez, item.Count, item.Direction, item.Hue, item.Flags);
                                        changed = true;
                                    }
                                }
                                if (changed) _revision++;
                            }
                            // ClassicUO BoatMoving writes RangeSize in the count loop even when smooth movement is on.
                            foreach (var ent in boat.Entities) {
                                if (ent.Serial != _player) continue;
                                _rangeX = ent.X;
                                _rangeY = ent.Y;
                            }
                        }
                    }
                    // ClassicUO non-smooth BoatMoving calls UpdatePlayer for the player, which DenyWalks, resets weather, and refreshes abilities.
                    if (playerBoat) {
                        ResetWalker();
                        lock (Gate) { _weather = _wcount = _wtemp = 0; _weatherEvents.Enqueue((true, 0, 0, 0)); _closeBank = true; }
                        NoteAbilityRefresh();
                    }
                }
                return HandleResult.Continue;
            }
            case 0xAF: {
                if (!_inWorld) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                if (PacketHandlers.TakeDisplayDeath(out var death)) NoteDeath(death);
                return HandleResult.Continue;
            }
            case 0x99:
                // ClassicUO MultiPlacement returns when world.Player is null.
                if (_player == 0) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                return HandleResult.Continue;
            case 0x56:
            case 0x66:
            case 0x71:
            case 0xB8:
                // ClassicUO MapData, BookData, BulletinBoardData, and CharacterProfile return when !world.InGame.
                if (!_inWorld) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                return HandleResult.Continue;
            case 0x86:
            case 0xFD:
                // ClassicUO UpdateCharacterList and LoginDelay return when world.InGame.
                if (_inWorld) return HandleResult.Continue;
                PacketHandlers.Incoming(p, o, len);
                if (p[o] == 0xFD) RememberLoginDelay(p, o, len);
                return HandleResult.Continue;
            default:
                PacketHandlers.Incoming(p, o, len);
                return HandleResult.Continue;
        }
    }

    /// <summary>0xBF subs after fast walk, facet, gump close, popup, party, and race. Any other sub returns.</summary>
    static void NoteExtended(byte[] p, int o, int len) {
        if (len < 5 || o < 0 || o + 5 > p.Length) return;
        var sub = (p[o + 3] << 8) | p[o + 4];
        switch (sub) {
            case 0x000C: NoteCloseHealth(p, o, len); break;
            case 0x0010: NoteEquipInfo(p, o, len); break;
            case 0x0016: NoteCloseWindow(p, o, len); break;
            case 0x0018: MapPatch?.Invoke(p, o, len); break;
            case 0x0019: NoteExtendedStats(p, o, len); break;
            case 0x001B: NoteSpellbook(p, o, len); break;
            case 0x001D: NoteHouseRevision(p, o, len); break;
            case 0x0020: NoteHouseWindow(p, o, len); break;
            case 0x0021: NoteClearAbilities(); break;
            case 0x0022: NoteDamage(p, o, len); break;
            case 0x0025: NoteSpellActive(p, o, len); break;
            case 0x0026: NoteSpeed(p, o, len); break;
            case 0x002B: NoteHeldAnim(p, o, len); break;
        }
    }

    static bool Has(byte[] p, int o, int len, int need) => need <= len && o >= 0 && o + need <= p.Length;

    static void NoteCloseHealth(byte[] p, int o, int len) {
        if (!Has(p, o, len, 9)) return;
        lock (Gate) _windowClose.Enqueue((2, ReadU32(p, o + 5)));
    }

    static void NoteCloseWindow(byte[] p, int o, int len) {
        if (!Has(p, o, len, 13)) return;
        lock (Gate) _windowClose.Enqueue((ReadU32(p, o + 5), ReadU32(p, o + 9)));
    }

    static void NoteExtendedStats(byte[] p, int o, int len) {
        if (!Has(p, o, len, 10)) return;
        var version = p[o + 5];
        var serial = ReadU32(p, o + 6);
        if (version == 0) {
            if (!Has(p, o, len, 11)) return;
            NoteDead(serial, p[o + 10] != 0);
            return;
        }
        if (version == 2) {
            if (!Has(p, o, len, 12)) return;
            NoteLocks(serial, p[o + 11]);
            return;
        }
        if (version != 5 || !Has(p, o, len, 12)) return;
        if (p[o + 11] == 0xFF) {
            if (!Has(p, o, len, 17)) return;
            var status = p[o + 12];
            var animation = (ushort)((p[o + 13] << 8) | p[o + 14]);
            var frame = (ushort)((p[o + 15] << 8) | p[o + 16]);
            if (status == 0 && animation == 0 && frame == 0) NoteDead(serial, p[o + 10] != 0);
            else HoldFrame(serial, animation, (byte)frame, false);
            return;
        }
        NoteLocks(serial, p[o + 11]);
    }

    static void NoteDead(uint serial, bool dead) {
        lock (Gate) {
            if (!_mobiles.ContainsKey(serial)) return;
            if (dead) _dead.Add(serial);
            else _dead.Remove(serial);
        }
    }

    static void NoteLocks(uint serial, byte state) {
        lock (Gate) {
            if (_player == 0 || serial != _player) return;
            _strLock = (byte)((state >> 4) & 3);
            _dexLock = (byte)((state >> 2) & 3);
            _intLock = (byte)(state & 3);
        }
    }

    static void NoteSpellbook(byte[] p, int o, int len) {
        if (!Has(p, o, len, 23)) return;
        var serial = ReadU32(p, o + 7);
        var graphic = (ushort)((p[o + 11] << 8) | p[o + 12]);
        _ = (ushort)((p[o + 13] << 8) | p[o + 14]);
        ulong bits = 0;
        var at = o + 15;
        for (var j = 0; j < 2; j++) {
            uint spells = 0;
            for (var i = 0; i < 4; i++) spells |= (uint)p[at++] << (i * 8);
            bits |= (ulong)spells << (j * 32);
        }
        lock (Gate) {
            _bookBits[serial] = (graphic, bits);
            _revision++;
        }
    }

    static void NoteHouseWindow(byte[] p, int o, int len) {
        if (!Has(p, o, len, 10)) return;
        var type = p[o + 9];
        if (type != 4 && type != 5) return;
        lock (Gate) _houseWindow.Enqueue((ReadU32(p, o + 5), type));
    }

    static void NoteClearAbilities() {
        lock (Gate) _clearAbilities = true;
    }

    static void NoteDamage(byte[] p, int o, int len) {
        if (!Has(p, o, len, 11)) return;
        var serial = ReadU32(p, o + 6);
        // ClassicUO 0xBF 0x22 reads the amount only when world.Get finds the serial, then AddDamage. It does not journal.
        if (!HasEntity(serial)) return;
        var damage = p[o + 10];
        if (damage == 0) return;
        lock (Gate) _damages.Enqueue((serial, damage));
    }

    static void NoteSpellActive(byte[] p, int o, int len) {
        if (!Has(p, o, len, 8)) return;
        var spell = (ushort)((p[o + 5] << 8) | p[o + 6]);
        lock (Gate) {
            if (p[o + 7] != 0) _activeSpells.Add(spell);
            else _activeSpells.Remove(spell);
        }
    }

    static void NoteSpeed(byte[] p, int o, int len) {
        if (!Has(p, o, len, 6)) return;
        var val = p[o + 5];
        if (val > 3) val = 0;
        lock (Gate) _speedMode = val;
    }

    static void NoteHeldAnim(byte[] p, int o, int len) {
        if (!Has(p, o, len, 9)) return;
        var serial = (uint)((p[o + 5] << 8) | p[o + 6]);
        HoldFrame(serial, p[o + 7], p[o + 8], true);
    }

    static void HoldFrame(uint serial, ushort group, byte frame, bool low16) {
        lock (Gate) {
            uint found = 0;
            var hit = false;
            if (low16) {
                foreach (var kv in _mobiles) {
                    if ((kv.Key & 0xFFFF) != serial) continue;
                    found = kv.Key;
                    hit = true;
                    break;
                }
            }
            else if (_mobiles.ContainsKey(serial)) {
                found = serial;
                hit = true;
            }
            if (!hit) return;
            if (!_anims.TryGetValue(found, out var anim)) _anims[found] = anim = new Anim();
            // ClassicUO SetAnimation defaults fromServer false, so the held frame stays on the walk or stand group.
            anim.FromServer = false;
            anim.Raw = group;
            anim.Frame = frame;
            anim.Hold = true;
        }
    }

    /// <summary>ClassicUO StringHelper.CapitalizeAllWords. Empty stays empty.</summary>
    static string CapitalizeAllWords(string str) {
        if (string.IsNullOrEmpty(str)) return string.Empty;
        var chars = new char[str.Length];
        var capitalizeNext = true;
        for (var i = 0; i < str.Length; i++) {
            chars[i] = capitalizeNext ? char.ToUpper(str[i]) : str[i];
            if (!char.IsWhiteSpace(str[i]))
                capitalizeNext = i + 1 < str.Length && char.IsWhiteSpace(str[i + 1]);
        }
        return new string(chars);
    }

    /// <summary>0xBF 0x0010. Equip info on an item that already exists. A missing name cliloc is not shown.</summary>
    static void NoteEquipInfo(byte[] p, int o, int len) {
        if (!Has(p, o, len, 13)) return;
        var serial = ReadU32(p, o + 5);
        var cliloc = ReadU32(p, o + 9);
        bool exists;
        lock (Gate) exists = _items.ContainsKey(serial) || _contents.ContainsKey(serial) || _equip.ContainsKey(serial);
        if (!exists) return;
        if (cliloc > 0) {
            var text = UOGamePackets.ClilocText((int)cliloc);
            // ClassicUO GetString(cliloc, true) uses fallback "", so a missing name stays empty.
            if (text == "#" + cliloc.ToString() || text.StartsWith("MegaCliloc: missing " + cliloc.ToString())) text = "";
            else text = CapitalizeAllWords(text);
            if (!string.IsNullOrEmpty(text)) {
                lock (Gate) { _names[serial] = text; _revision++; }
                NoteSpeech(new UOSpeechState(serial, text, text, 0x3B2), false);
            }
        }
        var end = o + len;
        if (end > p.Length) end = p.Length;
        var at = o + 13;
        uint next = 0;
        if (at + 4 <= end) {
            next = ReadU32(p, at);
            at += 4;
        }
        var built = new StringBuilder();
        ushort nameLen = 0;
        if (next == 0xFFFFFFFD && at + 2 <= end) {
            nameLen = (ushort)((p[at] << 8) | p[at + 1]);
            at += 2;
            if (nameLen > 0 && at + nameLen <= end) {
                built.Append("Crafted by ");
                built.Append(ReadAscii(p, at, nameLen));
                at += nameLen;
            }
        }
        if (nameLen != 0 && at + 4 <= end) {
            next = ReadU32(p, at);
            at += 4;
        }
        if (next == 0xFFFFFFFC) built.Append("[Unidentified");
        byte count = 0;
        while (at < end - 4) {
            if (count != 0 || next == 0xFFFFFFFD || next == 0xFFFFFFFC) {
                if (at + 4 > end) break;
                next = ReadU32(p, at);
                at += 4;
            }
            if (at + 2 > end) break;
            var charges = (short)((p[at] << 8) | p[at + 1]);
            at += 2;
            var id = (int)next;
            var attr = UOGamePackets.ClilocText(id);
            if (attr != null) {
                if (charges == -1) {
                    if (count > 0) built.Append('/').Append(attr);
                    else built.Append(" [").Append(attr);
                }
                else {
                    built.Append("\n[").Append(attr).Append(" : ").Append(charges.ToString()).Append(']');
                    count += 20;
                }
            }
            count++;
        }
        if ((count < 20 && count > 0) || (next == 0xFFFFFFFC && count == 0)) built.Append(']');
        if (built.Length != 0) NoteSpeech(new UOSpeechState(serial, NameOf(serial), built.ToString(), 0x3B2), false);
        lock (Gate) _out.Enqueue(OutgoingPackets.Send_MegaClilocRequest_Old(serial));
    }

    /// <summary>0xBF 0x001D. Requests custom house data unless 0xD8 already stored this revision.</summary>
    static void NoteHouseRevision(byte[] p, int o, int len) {
        if (!Has(p, o, len, 13)) return;
        var serial = ReadU32(p, o + 5);
        var revision = ReadU32(p, o + 9);
        bool exists;
        lock (Gate) exists = _items.ContainsKey(serial) || _contents.ContainsKey(serial) || _equip.ContainsKey(serial);
        if (!exists) {
            PacketHandlers.DropCustomRevision(serial);
            // ClassicUO HouseManager.Remove when the multi item is missing.
            lock (Gate) _removedHouses.Enqueue((serial, false));
        }
        if (PacketHandlers.TryCustomRevision(serial, out var stored) && stored == revision) {
            // ClassicUO house.Generate recopies item.Hue onto each custom piece.
            lock (Gate) _houseGenerate.Enqueue(serial);
            return;
        }
        lock (Gate) _out.Enqueue(OutgoingPackets.Send_CustomHouseDataRequest(serial));
    }

    /// <summary>0xAF. A missing mobile or the player returns. Any other mobile moves to serial | 0x80000000.</summary>
    static void NoteDeath(UODeathState death) {
        lock (Gate) {
            var serial = death.Serial;
            if (serial == _player || !_mobiles.TryGetValue(serial, out var mob)) return;
            var newSerial = serial | 0x80000000;
            _mobiles.Remove(serial);
            _mobiles[newSerial] = new UOMobileState(newSerial, mob.Body, mob.X, mob.Y, mob.Z, mob.Direction, mob.Notoriety, mob.Flags, mob.Hue);
            List<uint> worn = null;
            foreach (var kv in _equip)
                if (kv.Value.Parent == serial) (worn ??= new List<uint>()).Add(kv.Key);
            if (worn != null)
                foreach (var key in worn) {
                    var e = _equip[key];
                    _equip[key] = new UOEquipState(e.Serial, e.Graphic, e.Layer, e.Hue, newSerial);
                }
            if (_anims.TryGetValue(serial, out var anim)) {
                _anims.Remove(serial);
                _anims[newSerial] = anim;
            }
            if (_walkQueue.TryGetValue(serial, out var walk)) {
                _walkQueue.Remove(serial);
                _walkQueue[newSerial] = walk;
            }
            var corpse = death.Corpse;
            if (corpse > 0 && corpse < 0x80000000) {
                var known = false;
                for (var i = 0; i < _deaths.Count; i++)
                    if (_deaths[i].corpse == corpse) { known = true; break; }
                if (!known) {
                    _deaths.Add((corpse, newSerial, mob.Direction, death.Running != 0));
                    _corpseAdds.Enqueue((corpse, newSerial, mob.Direction, death.Running != 0));
                }
            }
            _deathAnims.Enqueue((newSerial, mob.Body, death.Running != 0));
            _revision++;
        }
    }

    static void NoteAnimation(uint serial, ushort action, ushort frames, ushort repeat, bool forward, bool again, byte delay) {
        lock (Gate) {
            if (!_mobiles.ContainsKey(serial)) return;
            if (!_anims.TryGetValue(serial, out var anim)) _anims[serial] = anim = new Anim();
            anim.FromServer = true;
            anim.Raw = action;
            anim.Delay = delay;
            anim.PacketFrames = (byte)frames;
            anim.Repeats = repeat;
            anim.RepeatReset = repeat;
            anim.Repeat = again;
            anim.Forward = forward;
            anim.Frame = forward ? (byte)0 : (byte)frames;
            anim.Hold = false;
            anim.Next = unchecked(Environment.TickCount + (80 + 80 * (delay + 1)));
        }
    }

    /// <summary>0xE2. Unknown mobiles return. repeat count 1, forward, from the server. Sea serpents of type 1 or 2 repeat.</summary>
    static void NoteNewAnim(uint serial, ushort type, ushort action, byte mode) {
        if (_player == 0) return;
        lock (Gate) {
            if (!_mobiles.TryGetValue(serial, out var mob)) return;
            _newAnims.Enqueue((serial, mob.Body, type, action, mode));
        }
    }

    /// <summary>0x70, and the same layout on 0xC0 and 0xC7. Types above FixedFrom return.</summary>
    static void NoteGraphic(byte[] p, int o, int len) {
        if (_player == 0) return;
        if (!UOGamePackets.GraphicEffect(p, o, len, out var type, out var source, out var target, out var graphic, out var hue, out var srcX, out var srcY, out var srcZ, out var targetX, out var targetY, out var targetZ, out var speed, out var duration, out var fixedDirection, out var explode))
            return;
        if (type > 3) return;
        lock (Gate) _effects.Enqueue(new UOGraphicEffect(type, source, target, graphic, hue, srcX, srcY, srcZ, targetX, targetY, targetZ, speed, duration, fixedDirection, explode));
    }

    /// <summary>0x23. ClassicUO DragAnimation remaps gold, snaps each mobile tile, and uses Drag when both serials are valid, otherwise Moving. Speed 5, duration 5000.</summary>
    static void NoteDrag(byte[] p, int o, int len) {
        if (!UOGamePackets.DragAnimation(p, o, len, out var graphic, out var hue, out var source, out var srcX, out var srcY, out var srcZ, out var dest, out var destX, out var destY, out var destZ))
            return;
        if (graphic == 0x0EED) graphic = 0x0EEF;
        else if (graphic == 0x0EEA) graphic = 0x0EEC;
        else if (graphic == 0x0EF0) graphic = 0x0EF2;
        lock (Gate) {
            if (_mobiles.TryGetValue(source, out var srcMob)) {
                srcX = (ushort)srcMob.X;
                srcY = (ushort)srcMob.Y;
                srcZ = (sbyte)srcMob.Z;
            }
            else source = 0;
            if (_mobiles.TryGetValue(dest, out var destMob)) {
                destX = (ushort)destMob.X;
                destY = (ushort)destMob.Y;
                destZ = (sbyte)destMob.Z;
            }
            else dest = 0;
            var type = (byte)(source > 0 && source < 0x80000000 && dest > 0 && dest < 0x80000000 ? 5 : 0);
            _effects.Enqueue(new UOGraphicEffect(type, source, dest, graphic, hue, srcX, srcY, srcZ, destX, destY, destZ, 5, 5000, true, false));
        }
    }

    sealed class Anim {
        public bool FromServer, Forward, Repeat, Direct;
        public ushort Raw, Repeats, RepeatReset;
        public byte Delay, PacketFrames, Frame;
        public int Next;
        // 0xBF 0x002B and 0x0019 version 5. StepAnim leaves Frame alone.
        public bool Hold;
    }

    struct MobileStep {
        public int X, Y, Z;
        public byte Direction;
        public bool Run;
    }

    sealed class MobileWalk {
        public readonly List<MobileStep> Steps = new();
        public int LastStepTime, OffsetX, OffsetY;
    }

    /// <summary>ClassicUO Mobile.EnqueueStep. Gate is held. False when the queue already has 5 steps.</summary>
    static bool EnqueueMobileStep(uint serial, int x, int y, int z, byte direction, bool run) {
        _walkQueue.TryGetValue(serial, out var walk);
        int endX, endY, endZ;
        byte endDir;
        if (walk == null || walk.Steps.Count == 0) {
            if (!_mobiles.TryGetValue(serial, out var mob)) return false;
            endX = mob.X;
            endY = mob.Y;
            endZ = mob.Z;
            endDir = (byte)(mob.Direction & 7);
        }
        else {
            var last = walk.Steps[walk.Steps.Count - 1];
            endX = last.X;
            endY = last.Y;
            endZ = last.Z;
            endDir = (byte)(last.Direction & 7);
        }
        if (endX == x && endY == y && endZ == z && endDir == direction) return true;
        if (walk != null && walk.Steps.Count >= 5) return false;
        if (walk == null) {
            walk = new MobileWalk();
            _walkQueue[serial] = walk;
        }
        if (walk.Steps.Count == 0) walk.LastStepTime = Environment.TickCount;
        var moveDir = StepDirection(endX, endY, x, y);
        if (moveDir != 0xED) {
            if (moveDir != endDir)
                walk.Steps.Add(new MobileStep { X = endX, Y = endY, Z = endZ, Direction = moveDir, Run = run });
            walk.Steps.Add(new MobileStep { X = x, Y = y, Z = z, Direction = moveDir, Run = run });
        }
        if (moveDir != direction)
            walk.Steps.Add(new MobileStep { X = x, Y = y, Z = z, Direction = direction, Run = run });
        return true;
    }

    /// <summary>ClassicUO DirectionHelper.CalculateDirection. 0xED is NONE.</summary>
    static byte StepDirection(int curX, int curY, int newX, int newY) {
        var deltaX = newX - curX;
        var deltaY = newY - curY;
        if (deltaX > 0) {
            if (deltaY > 0) return 3;
            return deltaY == 0 ? (byte)2 : (byte)1;
        }
        if (deltaX == 0) {
            if (deltaY > 0) return 4;
            return deltaY == 0 ? (byte)0xED : (byte)0;
        }
        if (deltaY > 0) return 5;
        return deltaY == 0 ? (byte)6 : (byte)7;
    }

    /// <summary>ClassicUO Mobile.ProcessSteps for one non-player. Gate is held.</summary>
    static void ProcessOneMobile(uint serial) {
        while (true) {
            if (!_walkQueue.TryGetValue(serial, out var walk) || walk.Steps.Count == 0) {
                _walkQueue.Remove(serial);
                return;
            }
            if (!_mobiles.TryGetValue(serial, out var mob)) {
                _walkQueue.Remove(serial);
                return;
            }
            var step = walk.Steps[0];
            var delay = unchecked(Environment.TickCount - walk.LastStepTime);
            if (delay < 0) delay = 0;
            var duration = step.Run ? 200 : 400;
            var removeStep = delay >= duration;
            var directionChange = false;
            if (mob.X != step.X || mob.Y != step.Y) {
                float frames = duration / 80f;
                if (frames < 1f) frames = 1f;
                float px = delay / 80f;
                float py = px;
                GetPixelOffset((byte)(step.Direction & 7), ref px, ref py, frames);
                walk.OffsetX = (int)px;
                walk.OffsetY = (int)py;
                var face = (byte)(step.Direction & 7);
                if ((mob.Direction & 7) != face)
                    _mobiles[serial] = new UOMobileState(serial, mob.Body, mob.X, mob.Y, mob.Z, face, mob.Notoriety, mob.Flags, mob.Hue);
            }
            else {
                directionChange = true;
                removeStep = true;
            }
            if (!removeStep) return;
            _mobiles[serial] = new UOMobileState(serial, mob.Body, step.X, step.Y, step.Z, (byte)(step.Direction & 7), mob.Notoriety, mob.Flags, mob.Hue);
            walk.Steps.RemoveAt(0);
            walk.LastStepTime = Environment.TickCount;
            walk.OffsetX = walk.OffsetY = 0;
            _revision++;
            if (walk.Steps.Count == 0) {
                _walkQueue.Remove(serial);
                return;
            }
            if (!directionChange) return;
        }
    }

    /// <summary>ClassicUO MovementSpeed.GetPixelOffset. dir 0 is x*nesw, y*-nesw.</summary>
    static void GetPixelOffset(byte dir, ref float x, ref float y, float framesPerTile) {
        var stepNeswD = 44.0f / framesPerTile;
        var stepNesw = 22.0f / framesPerTile;
        var checkX = 22;
        var checkY = 22;
        switch (dir & 7) {
            case 0:
                x *= stepNesw;
                y *= -stepNesw;
                break;
            case 1:
                x *= stepNeswD;
                checkX = 44;
                y = 0.0f;
                break;
            case 2:
                x *= stepNesw;
                y *= stepNesw;
                break;
            case 3:
                x = 0.0f;
                y *= stepNeswD;
                checkY = 44;
                break;
            case 4:
                x *= -stepNesw;
                y *= stepNesw;
                break;
            case 5:
                x *= -stepNeswD;
                checkX = 44;
                y = 0.0f;
                break;
            case 6:
                x *= -stepNesw;
                y *= -stepNesw;
                break;
            default:
                x = 0.0f;
                y *= -stepNeswD;
                checkY = 44;
                break;
        }
        var valueX = (int)x;
        if (Math.Abs(valueX) > checkX) x = valueX < 0 ? -checkX : checkX;
        var valueY = (int)y;
        if (Math.Abs(valueY) > checkY) y = valueY < 0 ? -checkY : checkY;
    }

    /// <summary>ClassicUO UpdatePlayer: DenyWalk(0xFF,-1,-1,-1) then SetInWorldTile. Player.X is still the old tile until ProcessSteps, so a pre-walk packet is a no-op.</summary>
    static void ApplyUpdatePlayer(uint serial, ushort body, int x, int y, int z, byte dir, int hue, int flags) {
        ResetWalker();
        SetPlayer(serial, body, x, y, z, dir, post: true, flags: flags, hue: hue);
        lock (Gate) {
            _weather = _wcount = _wtemp = 0;
            _weatherEvents.Enqueue((true, 0, 0, 0));
            _closeBank = true;
        }
    }

    static void SetPlayer(uint serial, ushort body, int x, int y, int z, byte dir, bool post, int notoriety = -1, int flags = -1, int hue = -1) {
        lock (Gate) {
            _player = serial;
            _pbody = body;
            switch (body) {
                case 0x0190:
                case 0x0192:
                    _prace = 1;
                    break;
                case 0x0191:
                case 0x0193:
                    _prace = 1;
                    break;
                case 0x025D:
                    _prace = 2;
                    break;
                case 0x025E:
                    _prace = 2;
                    break;
                case 0x029A:
                    _prace = 3;
                    break;
                case 0x029B:
                    _prace = 3;
                    break;
            }
            _px = x;
            _py = y;
            _pz = z;
            // ClassicUO EnterWorld, UpdatePlayer, and DenyWalk write RangeSize with the player tile.
            _rangeX = x;
            _rangeY = y;
            _pdir = (byte)(dir & 7);
            byte noto = 0, fl = 0;
            ushort hu = 0;
            var had = _mobiles.TryGetValue(serial, out var old);
            if (had) {
                noto = old.Notoriety;
                fl = old.Flags;
                hu = old.Hue;
            }
            if (notoriety >= 0) noto = (byte)notoriety;
            if (flags >= 0) fl = (byte)flags;
            if (hue >= 0) hu = (ushort)UOMobileState.FixHue((ushort)hue);
            var changed = !had
                || old.Body != body || old.X != x || old.Y != y || old.Z != z
                || old.Direction != _pdir || old.Notoriety != noto || old.Flags != fl || old.Hue != hu;
            _mobiles[serial] = new UOMobileState(serial, body, x, y, z, _pdir, noto, fl, hu);
            if (changed) _revision++;
        }
        if (post) PostWorld();
    }

    static void SetMobile(uint serial, ushort body, int x, int y, int z, byte dir, List<UOEquipState> equip = null, int notoriety = -1, int flags = -1, int hue = -1) {
        // ClassicUO UpdateCharacter and UpdateObject ignore the player's packet x, y, z, and direction.
        if (serial == _player) {
            int px, py, pz;
            byte pdir;
            lock (Gate) {
                px = _px;
                py = _py;
                pz = _pz;
                pdir = _pdir;
            }
            SetPlayer(serial, body, px, py, pz, pdir, false, notoriety, flags, hue);
        }
        else lock (Gate) {
            var added = !_mobiles.TryGetValue(serial, out var old);
            var noto = (byte)(notoriety < 0 ? (added ? 0 : old.Notoriety) : notoriety);
            var fl = (byte)(flags < 0 ? (added ? 0 : old.Flags) : flags);
            ushort hu = 0;
            if (hue >= 0) hu = (ushort)UOMobileState.FixHue((ushort)hue);
            else if (!added) hu = old.Hue;
            var facing = (byte)(dir & 7);
            var run = (dir & 0x80) != 0;
            if (added) {
                _walkQueue.Remove(serial);
                _mobiles[serial] = new UOMobileState(serial, body, x, y, z, facing, noto, fl, hu);
                if (serial > 0 && serial < 0x80000000) {
                    MarkHitsPending(serial);
                    _out.Enqueue(UOGamePackets.StatusRequest(serial));
                    _nameClicks.Enqueue((serial, false));
                }
            }
            else {
                _mobiles[serial] = new UOMobileState(serial, body, old.X, old.Y, old.Z, old.Direction, noto, fl, hu);
                if (!EnqueueMobileStep(serial, x, y, z, facing, run)) {
                    _mobiles[serial] = new UOMobileState(serial, body, x, y, z, facing, noto, fl, hu);
                    _walkQueue.Remove(serial);
                }
            }
            _revision++;
        }
        if (equip != null) ReplaceEquip(serial, equip);
    }

    static void RemoveActor(uint serial) {
        lock (Gate) {
            if (_multis.Remove(serial)) _removedHouses.Enqueue((serial, true));
            _damageable.Remove(serial);
            var changed = _mobiles.Remove(serial);
            if (_items.Remove(serial)) changed = true;
            if (_equip.Remove(serial)) changed = true;
            if (_contents.Remove(serial)) changed = true;
            DropOrder(serial);
            if (_names.Remove(serial)) changed = true;
            if (_titles.Remove(serial)) changed = true;
            if (_anims.Remove(serial)) changed = true;
            if (_walkQueue.Remove(serial)) changed = true;
            if (_status.Remove(serial)) changed = true;
            if (_health.Remove(serial)) changed = true;
            if (_props.Remove(serial)) changed = true;
            if (_oplRev.Remove(serial)) changed = true;
            if (_oplNameCliloc.Remove(serial)) changed = true;
            if (_oplClilocs.Remove(serial)) changed = true;
            if (_mobileStatus.Remove(serial)) changed = true;
            if (_corpse.Remove(serial)) changed = true;
            _opened.Remove(serial);
            List<uint> drop = null;
            foreach (var kv in _equip)
                if (kv.Value.Parent == serial) (drop ??= new List<uint>()).Add(kv.Key);
            if (drop != null) foreach (var s in drop) { _equip.Remove(s); changed = true; }
            drop = null;
            foreach (var kv in _contents)
                if (kv.Value.Container == serial) (drop ??= new List<uint>()).Add(kv.Key);
            if (drop != null) foreach (var s in drop) { _contents.Remove(s); DropOrder(s); changed = true; }
            drop = null;
            foreach (var kv in _corpse)
                if (kv.Value.Corpse == serial) (drop ??= new List<uint>()).Add(kv.Key);
            if (drop != null) foreach (var s in drop) { _corpse.Remove(s); changed = true; }
            if (changed) _revision++;
        }
        if (serial != 0) CloseStatus(serial);
    }

    static void ReplaceEquip(uint parent, List<UOEquipState> equip) {
        lock (Gate) {
            List<uint> drop = null;
            foreach (var kv in _equip) {
                if (kv.Value.Parent != parent) continue;
                // ClassicUO UpdateObject keeps the backpack and an Opened item the packet omits.
                if (kv.Value.Layer == 0x15 || _opened.Contains(kv.Key)) continue;
                (drop ??= new List<uint>()).Add(kv.Key);
            }
            if (drop != null) foreach (var s in drop) _equip.Remove(s);
            foreach (var e in equip) {
                _equip[e.Serial] = e;
                _items.Remove(e.Serial);
                _contents.Remove(e.Serial);
                DropOrder(e.Serial);
            }
            _revision++;
        }
    }

    static void SetEquip(UOEquipState item) {
        lock (Gate) {
            _equip[item.Serial] = item;
            _items.Remove(item.Serial);
            _contents.Remove(item.Serial);
            DropOrder(item.Serial);
            _revision++;
        }
    }

    static void MarkHitsPending(uint serial) {
        if (serial == 0) return;
        if (!_hitsRequest.TryGetValue(serial, out var state) || state < 2)
            _hitsRequest[serial] = 1;
    }

    static void MarkHitsReceived(uint serial) {
        if (_hitsRequest.TryGetValue(serial, out var state) && state == 1)
            _hitsRequest[serial] = 2;
    }

    static void SetStatus(UOStatusState status) {
        lock (Gate) {
            // ClassicUO CharacterStatus writes IsFemale and the stat block only when type > 0. A hits-only 0x11 leaves those fields.
            if (!status.HasStats && _status.TryGetValue(status.Serial, out var prev))
                status = new UOStatusState(status.Serial, status.Name, status.Hits, status.HitsMax, prev.Stam, prev.StamMax, prev.Mana, prev.ManaMax, prev.Str, prev.Dex, prev.Int, prev.HasStats, status.Renamable, prev.Female);
            _status[status.Serial] = status;
            MarkHitsReceived(status.Serial);
            // ClassicUO Status assigns the 30-byte name, including an empty name.
            _names[status.Serial] = status.Name ?? "";
            _revision++;
        }
    }

    static void SetPlayerRace(byte race) {
        lock (Gate) {
            _prace = race;
            _revision++;
        }
    }

    static void SetPlayerStats(UOPlayerStats stats) {
        lock (Gate) {
            _playerStats = stats;
            _hasPlayerStats = true;
            _revision++;
        }
    }

    static void SetVital(uint serial, int kind, ushort cur, ushort max) {
        lock (Gate) {
            // ClassicUO 0xA1 returns when world.Get is null. 0xA2 and 0xA3 return when the mobile is missing.
            if (kind == 0) {
                if (!_mobiles.ContainsKey(serial) && !_items.ContainsKey(serial) && !_contents.ContainsKey(serial) && !_equip.ContainsKey(serial)) return;
            }
            else if (!_mobiles.ContainsKey(serial)) return;
            if (!_status.TryGetValue(serial, out var s))
                s = new UOStatusState(serial, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, false);
            s = kind switch {
                1 => s.WithMana(cur, max),
                2 => s.WithStam(cur, max),
                _ => s.WithHits(cur, max),
            };
            _status[serial] = s;
            if (kind == 0) MarkHitsReceived(serial);
            _revision++;
        }
    }

    /// <summary>0x2D. The same hits, mana, and stamina TryStatus already returns.</summary>
    static void SetAttributes(uint serial, ushort hits, ushort hitsMax, ushort mana, ushort manaMax, ushort stam, ushort stamMax) {
        lock (Gate) {
            // ClassicUO MobileAttributes returns when world.Get is null.
            if (!_mobiles.ContainsKey(serial) && !_items.ContainsKey(serial) && !_contents.ContainsKey(serial) && !_equip.ContainsKey(serial)) return;
            if (!_status.TryGetValue(serial, out var s))
                s = new UOStatusState(serial, "", 0, 0, 0, 0, 0, 0, 0, 0, 0, false);
            s = s.WithHits(hits, hitsMax);
            // ClassicUO MobileAttributes writes mana and stamina only when the serial is a mobile and the entity is a Mobile.
            if (_mobiles.ContainsKey(serial)) s = s.WithMana(mana, manaMax).WithStam(stam, stamMax);
            _status[serial] = s;
            MarkHitsReceived(serial);
            _revision++;
        }
    }

    /// <summary>ClassicUO world.Get. A mobile, a ground item, a contained item, or worn equipment.</summary>
    static bool HasEntity(uint serial) {
        lock (Gate) return _mobiles.ContainsKey(serial) || _items.ContainsKey(serial) || _contents.ContainsKey(serial) || _equip.ContainsKey(serial);
    }

    static ushort ContainerGraphicLocked(uint serial) {
        if (_items.TryGetValue(serial, out var item)) return item.Graphic;
        if (_contents.TryGetValue(serial, out var row)) return row.Graphic;
        if (_equip.TryGetValue(serial, out var worn)) return worn.Graphic;
        return 0;
    }

    static void ClearContentsLocked(uint container, bool nested) {
        List<uint> drop = null;
        foreach (var kv in _contents)
            if (kv.Value.Container == container) (drop ??= new List<uint>()).Add(kv.Key);
        if (drop == null) return;
        if (nested) {
            for (var i = 0; i < drop.Count; i++) {
                var parent = drop[i];
                foreach (var kv in _contents)
                    if (kv.Value.Container == parent && !drop.Contains(kv.Key))
                        drop.Add(kv.Key);
            }
        }
        foreach (var s in drop) {
            _contents.Remove(s);
            _items.Remove(s);
            _props.Remove(s);
            _oplRev.Remove(s);
            _oplNameCliloc.Remove(s);
            _oplClilocs.Remove(s);
            _opened.Remove(s);
            DropOrder(s);
        }
    }

    /// <summary>ClassicUO AddItemToContainer sends the summary request when that BulletinBoardGump is open. The send waits for PacketWindows.</summary>
    static void NoteBulletinAdd(uint container, uint serial) {
        if (!SerialHelperItem(container)) return;
        lock (Gate) _bulletinAdds.Enqueue((container, serial));
    }

    static bool SerialHelperItem(uint serial) => serial >= 0x40000000 && serial < 0x80000000;

    static uint VendorOf(uint serial) {
        lock (Gate) {
            if (_equip.TryGetValue(serial, out var worn) && worn.Parent != 0) return worn.Parent;
            if (_contents.TryGetValue(serial, out var row) && _equip.TryGetValue(row.Container, out worn) && worn.Parent != 0)
                return worn.Parent;
            return serial;
        }
    }

    static void ClearHold() {
        lock (Gate) {
            if (_hold == 0) return;
            _hold = 0;
            _revision++;
        }
    }

    static void Note(string text) {
        if (string.IsNullOrEmpty(text)) return;
        NoteSpeech(new UOSpeechState(0, "", text, 0x03B2), false);
    }

    /// <summary>ClassicUO speech fills an empty entity name. Ascii and unicode use the text when the packet name is empty. Cliloc stores the packet name.</summary>
    static void FillSpeechName(UOSpeechState line, bool cliloc) {
        if (cliloc) {
            if (line.Serial == 0 || line.Serial == 0xFFFFFFFF) return;
            if (!string.IsNullOrEmpty(line.Name) && line.Name.Equals("system", StringComparison.InvariantCultureIgnoreCase)) return;
        }
        else if (line.Type == 1 || line.Serial == 0 || line.Serial == 0xFFFFFFFF) return;
        lock (Gate) {
            if (!_mobiles.ContainsKey(line.Serial) && !_items.ContainsKey(line.Serial) && !_contents.ContainsKey(line.Serial) && !_equip.ContainsKey(line.Serial)) return;
            if (_names.TryGetValue(line.Serial, out var have) && !string.IsNullOrEmpty(have)) return;
            var fill = cliloc ? line.Name : (string.IsNullOrEmpty(line.Name) ? line.Text : line.Name);
            if (!string.IsNullOrEmpty(fill)) _names[line.Serial] = fill;
        }
    }

    /// <summary>ClassicUO DisplayClilocString returns when the entity is missing and the type is Label.</summary>
    static bool DropClilocLabel(UOSpeechState line) {
        if (line.Type != 6) return false;
        lock (Gate) return !_mobiles.ContainsKey(line.Serial) && !_items.ContainsKey(line.Serial) && !_contents.ContainsKey(line.Serial) && !_equip.ContainsKey(line.Serial);
    }

    static void NoteSpeech(UOSpeechState line, bool probe) {
        if (probe) {
            lock (Gate) _ack = UOGamePackets.SpeechAck();
            return;
        }
        if (string.IsNullOrEmpty(line.Text)) {
            if (line.Serial != 0 && !string.IsNullOrEmpty(line.Name))
                lock (Gate) {
                    if (!_names.TryGetValue(line.Serial, out var have) || string.IsNullOrEmpty(have))
                        _names[line.Serial] = line.Name;
                }
            return;
        }
        lock (Gate) {
            _speech.Add(line);
            if (_speech.Count > 12) _speech.RemoveAt(0);
            _speechEvents.Enqueue(line);
            if (line.Serial != 0 && !string.IsNullOrEmpty(line.Name) && (!_names.TryGetValue(line.Serial, out var have) || string.IsNullOrEmpty(have)))
                _names[line.Serial] = line.Name;
            _revision++;
        }
    }

    static void SetContained(UOContainedState item, bool clear) {
        lock (Gate) {
            if (!clear && item.Price == 0 && _contents.TryGetValue(item.Serial, out var prev))
                item = item.WithPrice(prev.Price);
            if (clear) {
                List<uint> drop = null;
                foreach (var kv in _contents)
                    if (kv.Value.Container == item.Container) (drop ??= new List<uint>()).Add(kv.Key);
                if (drop != null) foreach (var s in drop) { _contents.Remove(s); DropOrder(s); }
            }
            _contents[item.Serial] = item;
            NoteContent(item.Serial);
            _items.Remove(item.Serial);
            _equip.Remove(item.Serial);
            // ClassicUO AddItemToContainer calls RemoveMobile when the serial is a mobile.
            if (IsMobile(item.Serial)) _mobiles.Remove(item.Serial);
            _revision++;
        }
    }

    static void SetContained(List<UOContainedState> rows) {
        if (rows.Count == 0) return;
        lock (Gate) {
            var container = rows[0].Container;
            // ClassicUO 0x3C clears when the container exists. A non-corpse clear is recursive. Corpse keep-equipped stays out while contained Layer is missing.
            ClearContentsLocked(container, ContainerGraphicLocked(container) != 0x2006);
            foreach (var item in rows) {
                // ClassicUO AddItemToContainer returns when world.Get(container) is null.
                if (!_mobiles.ContainsKey(item.Container) && !_items.ContainsKey(item.Container) && !_contents.ContainsKey(item.Container) && !_equip.ContainsKey(item.Container)) continue;
                _contents[item.Serial] = item;
                NoteContent(item.Serial);
                _items.Remove(item.Serial);
                _equip.Remove(item.Serial);
                if (IsMobile(item.Serial)) _mobiles.Remove(item.Serial);
            }
            _revision++;
        }
    }

    static void SetItem(uint serial, ushort graphic, int x, int y, int z, ushort count, byte direction, ushort hue, byte flags = 0, byte kind = 0) {
        lock (Gate) {
            // ClassicUO UpdateGameObject: an existing Item with a valid Container is removed from that container before the world update.
            if (_contents.Remove(serial)) DropOrder(serial);
            _equip.Remove(serial);
            var added = !_items.ContainsKey(serial);
            // ClassicUO UpdateGameObject stores 1 when the item count is 0.
            if (count == 0) count = 1;
            _items[serial] = new UOItemState(serial, graphic, x, y, z, count, direction, hue, flags);
            if (kind == 2) _multis.Add(serial);
            else _multis.Remove(serial);
            // ClassicUO UpdateGameObject: type 2 does not write IsDamageable. Any other type sets it from type == 3.
            if (kind != 2) {
                if (kind == 3) _damageable.Add(serial);
                else _damageable.Remove(serial);
            }
            if (added && graphic == 0x2006) _nameClicks.Enqueue((serial, true));
            _revision++;
        }
    }

    static bool PostWorld() {
        if (_postedWorld) return false;
        _postedWorld = true;
        Post(UOLoginPhase.WorldEntered);
        return true;
    }

    static byte[] LoginSeed(uint seed, ClientVersion version) {
        var packet = new byte[21];
        var v = (uint)version;
        packet[0] = 0xEF;
        WriteU32(packet, 1, seed);
        WriteU32(packet, 5, v >> 24);
        WriteU32(packet, 9, (v >> 16) & 0xFF);
        WriteU32(packet, 13, (v >> 8) & 0xFF);
        WriteU32(packet, 17, v & 0xFF);
        return packet;
    }

    /// <summary>Fixed 0x80 packet: id, 30-byte account, 30-byte password, 0xFF. Packet length 0x3E, no length word.</summary>
    static byte[] AccountLogin(string account, string password) {
        var packet = new byte[1 + AsciiField + AsciiField + 1];
        packet[0] = 0x80;
        WriteAscii(packet, 1, account);
        WriteAscii(packet, 1 + AsciiField, password);
        packet[packet.Length - 1] = 0xFF;
        return packet;
    }

    static byte[] GameLogin(uint auth, string account, string password) {
        var packet = new byte[1 + 4 + AsciiField + AsciiField];
        packet[0] = 0x91;
        WriteU32(packet, 1, auth);
        WriteAscii(packet, 5, account);
        WriteAscii(packet, 5 + AsciiField, password);
        return packet;
    }

    static void WriteAscii(byte[] dest, int offset, string value) {
        if (string.IsNullOrEmpty(value)) return;
        var bytes = Encoding.ASCII.GetBytes(value);
        var n = bytes.Length < AsciiField ? bytes.Length : AsciiField;
        Buffer.BlockCopy(bytes, 0, dest, offset, n);
    }

    static string ReadAscii(byte[] src, int offset, int max) {
        var n = 0;
        while (n < max && src[offset + n] != 0) n++;
        return n == 0 ? "" : Encoding.ASCII.GetString(src, offset, n);
    }

    static uint ReadU32(byte[] src, int offset)
        => ((uint)src[offset] << 24) | ((uint)src[offset + 1] << 16) | ((uint)src[offset + 2] << 8) | src[offset + 3];

    static void WriteU32(byte[] dest, int offset, uint value) {
        dest[offset] = (byte)(value >> 24);
        dest[offset + 1] = (byte)(value >> 16);
        dest[offset + 2] = (byte)(value >> 8);
        dest[offset + 3] = (byte)value;
    }

    static void SetHealth(uint serial, List<(ushort type, bool enabled)> rows) {
        lock (Gate) {
            if (!_mobiles.ContainsKey(serial)) return;
            _health.TryGetValue(serial, out var cur);
            var flags = cur.flags;
            var sa = cur.sa;
            var saClient = _clientVersion >= ClientVersion.CV_7000;
            foreach (var row in rows) {
                if (row.type == 1) {
                    if (saClient) sa = row.enabled;
                    else if (row.enabled) flags |= 0x04;
                    else flags = (byte)(flags & ~0x04);
                }
                else if (row.type == 2) {
                    if (row.enabled) flags |= 0x08;
                    else flags = (byte)(flags & ~0x08);
                }
            }
            _health[serial] = (flags, sa);
            _revision++;
        }
    }

    static void SetArrow(bool display, ushort x, ushort y, uint serial) {
        lock (Gate) {
            if (!display) _arrows.Remove(serial);
            else _arrows[serial] = (x, y);
            _questArrows.Enqueue((display, serial, x, y));
            _revision++;
        }
    }

    static void SetCorpse(uint serial, List<UOCorpseEquip> rows) {
        if (rows == null || rows.Count == 0) return;
        lock (Gate) {
            if (!_items.TryGetValue(serial, out var it) || it.Graphic != 0x2006) return;
            foreach (var row in rows) {
                _corpse[row.Serial] = row;
                // ClassicUO CorpseEquipment parents a known item onto the corpse. A serial with no graphic is left undrawn.
                ushort graphic = 0, hue = 0;
                var known = false;
                if (_equip.TryGetValue(row.Serial, out var worn)) {
                    graphic = worn.Graphic;
                    hue = worn.Hue;
                    known = true;
                }
                else if (_items.TryGetValue(row.Serial, out var ground)) {
                    graphic = ground.Graphic;
                    hue = ground.Hue;
                    known = true;
                    _items.Remove(row.Serial);
                    _multis.Remove(row.Serial);
                }
                else if (_contents.TryGetValue(row.Serial, out var contained)) {
                    graphic = contained.Graphic;
                    hue = contained.Hue;
                    known = true;
                    _contents.Remove(row.Serial);
                    DropOrder(row.Serial);
                }
                if (known) _equip[row.Serial] = new UOEquipState(row.Serial, graphic, row.Layer, hue, serial);
            }
            _revision++;
        }
    }

    static uint _pricedBag;

    static void SetPrices(uint bag, List<uint> prices) {
        if (prices == null || prices.Count == 0) return;
        lock (Gate) {
            if (!_equip.TryGetValue(bag, out var box)) return;
            if (box.Layer != 0x1A && box.Layer != 0x1B) return;
            if (!_mobiles.ContainsKey(box.Parent)) return;
            var rows = new List<UOContainedState>();
            foreach (var it in _contents.Values)
                if (it.Container == bag) rows.Add(it);
            if (rows.Count == 0) return;
            rows.Sort((a, b) => OrderOf(a.Serial).CompareTo(OrderOf(b.Serial)));
            if (box.Graphic == 0x2AF8) SortByX(rows);
            else rows.Reverse();
            var n = prices.Count < rows.Count ? prices.Count : rows.Count;
            for (var i = 0; i < n; i++)
                _contents[rows[i].Serial] = rows[i].WithPrice(prices[i]);
            _pricedBag = bag;
            _revision++;
        }
    }

    /// <summary>Rows of the bag SetPrices last priced, when this vendor owns it. Same order as that write.</summary>
    public static bool CopyLastBuy(uint vendor, List<UOContainedState> dest) {
        lock (Gate) {
            dest.Clear();
            if (_pricedBag == 0 || VendorOf(_pricedBag) != vendor) return false;
            if (!_equip.TryGetValue(_pricedBag, out var box)) return false;
            foreach (var it in _contents.Values)
                if (it.Container == _pricedBag) dest.Add(it);
            if (dest.Count == 0) return false;
            dest.Sort((a, b) => OrderOf(a.Serial).CompareTo(OrderOf(b.Serial)));
            if (box.Graphic == 0x2AF8) SortByX(dest);
            else dest.Reverse();
            return true;
        }
    }

    static int OrderOf(uint serial) => _order.TryGetValue(serial, out var n) ? n : 0;

    static void NoteContent(uint serial) => _order[serial] = _orderNext++;

    static void DropOrder(uint serial) => _order.Remove(serial);

    /// <summary>ClassicUO ClientFeatures.TooltipsEnabled. Called while Gate is held. CV_5090 selects 0xD6 at send time.</summary>
    static bool TooltipsOn() {
        return !_clientFlagsSet || ((_clientFlags & 0x20) != 0 && _clientVersion >= ClientVersion.CV_308Z);
    }

    static void QueueCliloc(uint serial) {
        if (!TooltipsOn()) return;
        for (var i = 0; i < _cliloc.Count; i++)
            if (_cliloc[i] == serial) return;
        _cliloc.Add(serial);
    }

    static void NoteOpl(uint serial, uint revision) {
        lock (Gate) {
            if (!TooltipsOn()) return;
            if (_oplRev.TryGetValue(serial, out var have) && ((revision & ~0x40000000) == have || revision == have))
                return;
            QueueCliloc(serial);
        }
    }

    static void SortByX(List<UOContainedState> rows) {
        for (var i = 1; i < rows.Count; i++) {
            var key = rows[i];
            var j = i - 1;
            while (j >= 0 && rows[j].X > key.X) {
                rows[j + 1] = rows[j];
                j--;
            }
            rows[j + 1] = key;
        }
    }
}
