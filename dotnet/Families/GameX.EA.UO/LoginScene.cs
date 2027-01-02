// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using OpenX.Client;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO login steps.
/// </summary>
public enum LoginSteps {
    Main,
    Connecting,
    VerifyingAccount,
    ServerSelection,
    LoginInToServer,
    CharacterSelection,
    EnteringBritania,
    InWorld,
    CharacterCreation,
    CharacterCreationDone,
    PopUpMessage
}

/// <summary>
/// ClassicUO's LoginScene. SceneBase so MgClientHost.SetScene can run it.
/// Load builds the login gumps. It does not play music, resize to 640x480, or open a socket.
/// Draw walks the gump tree and asks GumpArt.Sink to paint gump art.
/// </summary>
public sealed class LoginScene : SceneBase {
    readonly World _world;
    readonly Pathfinder _path;
    readonly WalkerManager _walker = new WalkerManager();
    UseItemQueue _useItems;
    Gump _currentGump;
    LoginSteps _lastLoginStep;
    bool _autoLogin;
    bool _rightWalk;
    bool _continueRun;
    bool _boatRun, _boatIsMoving;
    Direction _lastBoatDirection;
    readonly List<UOEquipState> _boatEquip = new();
    bool _hasGoal;
    bool _followGoal;
    bool _useObjectHandles;
    bool _partyHealCursor;
    bool _kUp, _kDown, _kLeft, _kRight, _kRun;
    bool _macroWalkHeld;
    byte _macroWalkDir;
    string _windowName;
    bool _requestedWarMode;
    byte? _pad;
    int _goalX, _goalY;
    int _stuckX, _stuckY, _stuckPx, _stuckPy, _stuckAt;
    Binary_TileData.ItemData[] _targetTiles;
    bool _targetTilesMiss;
    uint _lastLeftDown;
    bool _mouseLeftDown;
    uint _holdMouseTime;
    bool _dragSelect;
    int _selX, _selY;
    uint _pingTime;
    long _reconnectTime;
    int _reconnectTryCounter = 1;
    readonly List<UOPathPoint> _serverPath = new();
    readonly List<UOEquipState> _holdEquip = new();

    public LoginScene(World world) {
        _world = world;
        _path = new Pathfinder(world);
        _world.Pathfinder = _path;
        _walker.World = world;
        WalkHook = IssueWalk;
    }

    /// <summary>LoginScene owns the walker. Macro Walk calls this instead of UOLoginNet.Walk.</summary>
    public static Action<byte> WalkHook;

    public World World => _world;
    public Gump CurrentGump => _currentGump;
    public bool Reconnect { get; set; }
    public LoginSteps CurrentLoginStep { get; set; } = LoginSteps.Main;
    public CityInfo[] Cities { get; set; }
    public string[] Servers { get; private set; }
    public string[] Characters { get; private set; }

    /// <summary>ClassicUO LoginScene.StepBack. Connecting, server, character, and popup close the socket and return to Main.</summary>
    /// <summary>ClassicUO LoginScene.DeleteCharacter. Sends 0x83 only on the character selection step.</summary>
    public void DeleteCharacter(int index) {
        if (CurrentLoginStep == LoginSteps.CharacterSelection)
            UOLoginNet.DeleteCharacter(index);
    }

    public void StepBack() {
        // ClassicUO StepBack clears the popup text first.
        PopupMessage = null;
        switch (CurrentLoginStep) {
            case LoginSteps.Connecting:
            case LoginSteps.VerifyingAccount:
            case LoginSteps.ServerSelection:
                CurrentLoginStep = LoginSteps.Main;
                UOLoginNet.Disconnect();
                break;
            case LoginSteps.CharacterCreation:
                CurrentLoginStep = LoginSteps.CharacterSelection;
                break;
            case LoginSteps.PopUpMessage:
            case LoginSteps.CharacterSelection:
                UOLoginNet.Disconnect();
                Characters = null;
                CurrentLoginStep = LoginSteps.Main;
                break;
        }
    }
    public string PopupMessage { get; set; }
    public byte ServerIndex { get; private set; }
    public string ServerName { get; internal set; }
    public static string Account { get; internal set; }
    public string Password { get; private set; }
    public bool CanAutologin => _autoLogin || Reconnect;
    public (int min, int max) LoginDelay { get; private set; }

    public override void Load() {
        base.Load();
        WalkHook = IssueWalk;
        // Login music and SetWindowSize(640, 480) stay on the host. This project has no MonoGame device.
        // ClassicUO LoginScene.Load: AllowUserResizing false, then RestoreWindow when the host is maximized.
        GameController.SetAllowUserResizing(false);
        GameController.RestoreHostWindowIfMaximized();
        UIManager.Clear();
        UOLoginSettings.Load();
        _autoLogin = UOLoginSettings.AutoLogin;
        UIManager.Add(new LoginBackground(_world));
        UIManager.Add(_currentGump = new LoginGump(_world, this));
        if (CanAutologin && !string.IsNullOrEmpty(UOLoginSettings.Username)) {
            Account = UOLoginSettings.Username;
            Password = UOLoginSettings.Password;
            var uo = UltimaOnline.Current;
            if (uo != null && !string.IsNullOrEmpty(uo.Host) && uo.Port > 0) {
                CurrentLoginStep = LoginSteps.Connecting;
                UOLoginNet.Begin(uo.Host, uo.Port, Account, Password, uo.Version, uo.VersionText, uo.Plain, UOSettings.Get("Language", "ENU"), UOSettings.GetInt("GameWindowWidth", 600), UOSettings.GetInt("GameWindowHeight", 480));
            }
        }
    }

    public override void Unload() {
        if (IsDestroyed) return;
        if (WalkHook == IssueWalk) WalkHook = null;
        UIManager.Clear();
        _currentGump = null;
        GameCursor.IsLoading = false;
        base.Unload();
    }

    public override void Update() {
        Time.Ticks = GlobalTime.Ticks;
        Time.Delta = GlobalTime.Delta;
        GameController.Update(this);
        base.Update();
        if (UOLoginNet.Take(out var servers, out var characters, out var message, out var phase)) {
            switch (phase) {
                case UOLoginPhase.ServersReady:
                    Servers = servers;
                    CurrentLoginStep = LoginSteps.ServerSelection;
                    if (CanAutologin && servers != null && servers.Length > 0) {
                        var index = UOLoginSettings.ServerIndex(servers);
                        ServerIndex = (byte)index;
                        ServerName = servers[index];
                        UOLoginSettings.NoteServer(ServerName, index);
                        UOLoginNet.SelectServer(index);
                        CurrentLoginStep = LoginSteps.LoginInToServer;
                    }
                    break;
                case UOLoginPhase.CharactersReady:
                    Characters = characters;
                    Cities = ReadCities();
                    CurrentLoginStep = LoginSteps.CharacterSelection;
                    // ClassicUO ReceiveCharacterList: StartCharCreation when no slot has a name, including when autologin is off.
                    var haveAnyCharacter = false;
                    if (characters != null)
                        for (var i = 0; i < characters.Length; i++)
                            if (!string.IsNullOrEmpty(characters[i])) { haveAnyCharacter = true; break; }
                    if (!haveAnyCharacter) CurrentLoginStep = LoginSteps.CharacterCreation;
                    else if (CanAutologin) {
                        _autoLogin = false;
                        var slot = UOLoginSettings.CharacterSlot(characters, Account, ServerName);
                        if (slot >= 0) {
                            UOLoginSettings.NoteCharacter(Account, ServerName, characters[slot]);
                            UOLoginNet.SelectCharacter(slot, characters[slot]);
                            CurrentLoginStep = LoginSteps.EnteringBritania;
                        }
                        else CurrentLoginStep = LoginSteps.CharacterCreation;
                    }
                    break;
                case UOLoginPhase.Failed:
                    // ClassicUO OnNetClientDisconnected returns during CharacterCreation and leaves the popup unset.
                    if (CurrentLoginStep == LoginSteps.CharacterCreation)
                        break;
                    // ClassicUO GameScene.SocketOnDisconnected reconnects by leaving the world. Without reconnect it stays and shows MessageBoxGump until OK.
                    if (CurrentLoginStep == LoginSteps.InWorld && UOLoginNet.LastFailDisconnect) {
                        if (UOSettings.GetBool("reconnect", false)) {
                            LeaveWorld();
                            Reconnect = true;
                            PopupMessage = string.Format("Reconnect, please wait...`{0}`\n`{1}`", _reconnectTryCounter, message ?? "");
                            CurrentLoginStep = LoginSteps.PopUpMessage;
                        }
                        else UIManager.Add(new MessageBoxGump(_world, 200, 200, string.Format("Connection lost:\n{0}", message ?? ""), s => { if (s) LeaveWorld(); }));
                        break;
                    }
                    // ClassicUO socket close: reconnect retries, otherwise Connection lost. A login reject keeps its own sentence.
                    if (UOLoginNet.LastFailDisconnect) {
                        if (UOSettings.GetBool("reconnect", false)) {
                            Reconnect = true;
                            PopupMessage = string.Format("Reconnect, please wait...`{0}`\n`{1}`", _reconnectTryCounter, message ?? "");
                        }
                        else PopupMessage = string.Format("Connection lost:\n{0}", message ?? "");
                    }
                    else PopupMessage = message;
                    CurrentLoginStep = LoginSteps.PopUpMessage;
                    break;
                case UOLoginPhase.RelayInProgress:
                    CurrentLoginStep = LoginSteps.LoginInToServer;
                    break;
                case UOLoginPhase.WorldEntered:
                    CurrentLoginStep = LoginSteps.InWorld;
                    _world.Macros.Clear();
                    CombatBookGump.ResetAbilities();
                    _world.Macros.Load();
                    GumpLayout.Load(_world);
                    _world.InfoBars.Load();
                    _world.SkillsGroupManager.Load();
                    _world.CommandManager.Initialize();
                    // ClassicUO GameScene constructor: UIManager.ContainerScale = ContainersScale / 100.
                    UIManager.ContainerScale = UOSettings.GetInt("ContainersScale", 100) / 100f;
                    // ClassicUO EnterWorld: Audio.UpdateCurrentMusicVolume after custom light.
                    GameController.UpdateCurrentMusicVolume();
                    // ClassicUO enter, from CV_70796, sends ShowPublicHouseContent.
                    if ((UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_70796)
                        UOLoginNet.Send(OutgoingPackets.Send_ShowPublicHouseContent(UOSettings.GetBool("ShowHouseContent", false)));
                    // ClassicUO GameScene constructor applies FPS, borderless, and inactive FPS.
                    GameController.ApplyHostVideo();
                    // ClassicUO GameScene.Load maximizes when the saved flag is set and the window is not borderless.
                    GameController.MaximizeHostWindowIfSaved();
                    // ClassicUO GameScene.Load sets AllowUserResizing true. LoginScene.Unload stops the login song and the sounds.
                    GameController.SetAllowUserResizing(true);
                    GameController.StopHostMusic();
                    GameController.StopSounds();
                    // ClassicUO Client.Load calls StaticFilters.Load after tiledata is open.
                    StaticFilters.Load();
                    BuffTable.Load();
                    ChairTable.Load();
                    break;
                case UOLoginPhase.LoggedOut:
                    // Main does not autologin. Do not call Load or Begin.
                    LeaveWorld();
                    break;
            }
        }
        // ClassicUO PacketHandlers.UpdateCharacterList returns when world.InGame.
        if (CurrentLoginStep != LoginSteps.InWorld) {
            while (PacketHandlers.TakeCharacterList(out var chars)) {
                Characters = chars.Names;
                if (CurrentLoginStep != LoginSteps.PopUpMessage) PopupMessage = null;
                CurrentLoginStep = LoginSteps.CharacterSelection;
                var selection = UIManager.GetGump<CharacterSelectionGump>();
                selection?.Dispose();
                if (_currentGump == selection) _currentGump = null;
                if (_lastLoginStep == LoginSteps.CharacterSelection) _lastLoginStep = LoginSteps.Main;
            }
        }
        else while (PacketHandlers.TakeCharacterList(out _)) { }
        // ClassicUO OnNetClientConnected sets VerifyingAccount after the socket connects. Started is set after the seed and the 0x80.
        if (CurrentLoginStep == LoginSteps.Connecting && UOLoginNet.Started)
            CurrentLoginStep = LoginSteps.VerifyingAccount;
        // ClassicUO PacketHandlers.LoginDelay returns when world.InGame.
        if (CurrentLoginStep != LoginSteps.InWorld) {
            while (PacketHandlers.TakeLoginDelay(out var delay)) {
                LoginDelay = (delay.Low, delay.High);
            }
        }
        else while (PacketHandlers.TakeLoginDelay(out _)) { }
        if (_lastLoginStep != CurrentLoginStep) {
            GameCursor.IsLoading = false;
            if (CurrentLoginStep != LoginSteps.InWorld) {
                _world.Items.Clear();
                _world.Mobiles.Clear();
            }
            var next = GumpForStep();
            if (next != null) {
                var prev = _currentGump;
                UIManager.Add(_currentGump = next);
                prev?.Dispose();
            }
            _lastLoginStep = CurrentLoginStep;
            // ClassicUO GetGumpForStep resets the ping clock on ServerSelection and CharacterCreation.
            if (CurrentLoginStep == LoginSteps.ServerSelection || CurrentLoginStep == LoginSteps.CharacterCreation)
                _pingTime = Time.Ticks + 60000;
        }
        // ClassicUO UpdateCharacterList keeps PopupMessage and adds a modal OK loading gump on character selection.
        if (CurrentLoginStep == LoginSteps.CharacterSelection && !string.IsNullOrWhiteSpace(PopupMessage)) {
            UIManager.Add(new PopupMessageGump(_world, this, true) { IsModal = true });
            PopupMessage = null;
        }
        // ClassicUO LoginScene.Update retries Connect while Reconnect is set and the socket is closed.
        if (Reconnect && (CurrentLoginStep == LoginSteps.PopUpMessage || CurrentLoginStep == LoginSteps.Main) && !UOLoginNet.IsConnected) {
            if (_reconnectTime < Time.Ticks) {
                var account = !string.IsNullOrEmpty(Account) ? Account : UOLoginSettings.Username;
                var password = !string.IsNullOrEmpty(Password) ? Password : UOLoginSettings.Password;
                var uo = UltimaOnline.Current;
                if (!string.IsNullOrEmpty(account) && uo != null && !string.IsNullOrEmpty(uo.Host) && uo.Port > 0)
                    UOLoginNet.Begin(uo.Host, uo.Port, account, password, uo.Version, uo.VersionText, uo.Plain, UOSettings.Get("Language", "ENU"), UOSettings.GetInt("GameWindowWidth", 600), UOSettings.GetInt("GameWindowHeight", 480));
                var timeT = UOSettings.GetInt("reconnectTime", 1) * 1000;
                if (timeT < 1000) timeT = 1000;
                _reconnectTime = Time.Ticks + timeT;
                _reconnectTryCounter++;
            }
        }
        // ClassicUO LoginScene.Update pings every 60s on CharacterCreation and CharacterSelection.
        if ((CurrentLoginStep == LoginSteps.CharacterCreation || CurrentLoginStep == LoginSteps.CharacterSelection) && Time.Ticks > _pingTime) {
            UOLoginNet.SendPing();
            _pingTime = Time.Ticks + 60000;
        }
        UIManager.Update();
        if (CurrentLoginStep == LoginSteps.InWorld) PropTip.Poll(_world);
        _world.Update();
        if (CurrentLoginStep == LoginSteps.InWorld) {
            NoteWindowTitle();
            UOLoginNet.SmoothBoat = UOSettings.GetBool("UseSmoothBoatMovement", false);
            while (UOLoginNet.TakeBoatStep(out var boat)) {
                _world.BoatMovingManager.AddStep(boat.Serial, boat.Speed, (Direction)boat.Moving, (Direction)boat.Facing, boat.X, boat.Y, (sbyte)boat.Z);
                var ents = boat.Entities;
                if (ents == null) continue;
                for (var i = 0; i < ents.Length; i++) {
                    var ent = ents[i];
                    _world.BoatMovingManager.PushItemToList(boat.Serial, ent.Serial, boat.X - ent.X, boat.Y - ent.Y, (sbyte)(boat.Z - ent.Z));
                }
            }
            _world.BoatMovingManager.Update();
            _world.DelayedObjectClickManager.Update();
        }
        DriveMouse();
        DriveKeys();
        if (CurrentLoginStep == LoginSteps.InWorld) {
            _walker.ProcessSteps();
            UOLoginNet.ProcessMobileSteps();
            _path.ProcessAutoWalk();
            if (_hasGoal && !_path.Active) {
                _hasGoal = false;
                _followGoal = false;
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld) {
            _world.Macros.Update();
            // ClassicUO TargetCursor: one new 0x6C, after PartyHealTimer, sends the stored party target.
            if (UOLoginNet.HasTarget && !_partyHealCursor) {
                _partyHealCursor = true;
                var heal = _world.Party.PartyHealTarget;
                var until = _world.Party.PartyHealTimer;
                if (heal != 0 && until != 0 && until < Time.Ticks) {
                    UOLoginNet.TargetSerial(heal);
                    _world.Party.PartyHealTimer = 0;
                    _world.Party.PartyHealTarget = 0;
                }
            }
            else if (!UOLoginNet.HasTarget) _partyHealCursor = false;
            UOLoginNet.WalkFailHook = seq => _walker.NoteFailed();
            UOLoginNet.WalkResetHook = () => _walker.DenyWalk(0xFF, -1, -1, -1);
            UOLoginNet.WalkConfirmHook = seq => _walker.ConfirmWalk(seq);
            UOLoginNet.WalkDenyHook = (seq, x, y, z) => _walker.DenyWalk(seq, x, y, z);
            PacketWindows.Poll();
            HoldPickup();
            bool ctrlShift = GameController.Ctrl && GameController.Shift;
            bool use = _world.NameOverHeadManager.IsToggled || ctrlShift;
            if (use != _useObjectHandles) {
                _useObjectHandles = use;
                if (use) {
                    _world.NameOverHeadManager.Open();
                    if (_world.NameOverHeadManager.IsToggled && !ctrlShift)
                        _world.NameOverHeadManager.SetMenuVisible(false);
                }
                else _world.NameOverHeadManager.Close();
            }
            else if (use && _world.NameOverHeadManager.IsToggled)
                _world.NameOverHeadManager.SetMenuVisible(ctrlShift);
            NameOverheadGump.Sync(_world);
            _walker.FastRotation = UOSettings.GetBool("FastRotation", false);
            _walker.AlwaysRun = UOSettings.GetBool("AlwaysRun", false);
            _walker.AlwaysRunUnlessHidden = UOSettings.GetBool("AlwaysRunUnlessHidden", false);
            _walker.SpeedMode = (CharacterSpeedType)UOLoginNet.SpeedMode;
            _walker.IsHidden = PlayerHidden();
            _walker.IsDead = PlayerDead();
            _walker.IsFlying = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x04) != 0;
            CopyWalkerVitals();
            // ClassicUO PacketHandlers.MovePlayer calls Player.Walk.
            while (UOLoginNet.TakeServerWalk(out var serverDir)) IssueWalk(serverDir);
            while (PacketHandlers.TakeMultiPlacement(out var multi)) {
                if (UOLoginNet.PlayerSerial == 0) continue;
                _world.TargetManager.SetTargetingMulti(multi.Target, multi.Multi, multi.XOff, multi.YOff, multi.ZOff, multi.Hue);
            }
            // ClassicUO PacketHandlers.Pathfinding: Player.Pathfinder.WalkTo(x, y, z, 0).
            if (UOLoginNet.TryTakePath(_serverPath)) {
                for (var i = 0; i < _serverPath.Count; i++) {
                    var pt = _serverPath[i];
                    _goalX = pt.X;
                    _goalY = pt.Y;
                    if ((UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x01) == 0) {
                        _followGoal = false;
                        _hasGoal = _path.Build(pt.X, pt.Y, pt.Z);
                    }
                }
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld && UOLoginNet.TakeLoginComplete()) {
            _useItems = new UseItemQueue(_world);
            if (UOLoginNet.PlayerSerial != 0) _useItems.Add(UOLoginNet.PlayerSerial);
        }
        if (CurrentLoginStep == LoginSteps.InWorld) {
            var hidden = PlayerHidden();
            if (_useItems != null && _world.CorpseOpenBlockedNow(hidden)) _useItems.ClearCorpses();
            else _world.TryOpenCorpses(_useItems, hidden);
            _useItems?.Update();
        }
        if (CurrentLoginStep == LoginSteps.InWorld) {
            while (UOLoginNet.TakeSwing(out var attacker, out var defender)) {
                if (attacker != UOLoginNet.PlayerSerial || UOLoginNet.LastAttack != defender || !UOLoginNet.InWarMode) continue;
                if (_world.Mobiles.TryGetValue(defender, out var obj) && obj is Mobile enemy) {
                    _walker.X = (ushort)UOLoginNet.PlayerX;
                    _walker.Y = (ushort)UOLoginNet.PlayerY;
                    _walker.Z = (sbyte)UOLoginNet.PlayerZ;
                    _walker.Direction = (Direction)(UOLoginNet.PlayerDirection & 7);
                    _walker.ServerDirection = _walker.Direction;
                    CopyWalkerVitals();
                    _walker.TurnToEnemy(enemy.X, enemy.Y);
                }
            }
        }
    }

    /// <summary>
    /// ClassicUO holds arrow flags and calls Walk every update. Up is screen-up (direction 7).
    /// Numpad stays cardinal: 8 is north. Keyboard walk passes AlwaysRun, which WalkerManager.Walk already ORs. The right button wins.
    /// </summary>
    void DriveKeys() {
        if (CurrentLoginStep != LoginSteps.InWorld) {
            _kUp = _kDown = _kLeft = _kRight = _kRun = false;
            _macroWalkHeld = false;
            _pad = null;
            return;
        }
        if (Mouse.RButtonPressed || _continueRun) return;
        if (_path.Active) return;
        if (UOSettings.GetBool("DisableArrowBtn", false)) return;
        var say = UIManager.GetGump<WorldGump>()?.Say;
        if (say != null && UIManager.KeyboardFocusControl != say
            && UIManager.KeyboardFocusControl is not TextBox and not StbTextBox)
            say.SetKeyboardFocus();
        if (!ArrowDir(out var dir)) {
            if (_pad is byte pad) dir = pad;
            else if (_macroWalkHeld) dir = _macroWalkDir;
            else return;
        }
        _hasGoal = false;
        _followGoal = false;
        _path.Stop();
        IssueWalk(dir);
    }

    /// <summary>ClassicUO key down MacroType.Walk holds a direction. Key up clears it. Mapping matches MacroManager Walk.</summary>
    public void HoldMacroWalk(MacroSubType sub, bool down) {
        if (!down) {
            _macroWalkHeld = false;
            return;
        }
        byte dt = (byte)Direction.Up;
        if (sub != MacroSubType.NW) {
            dt = (byte)((int)sub - 2);
            if (dt > 7) dt = 0;
        }
        _macroWalkDir = dt;
        _macroWalkHeld = true;
    }

    bool PlayerHidden() {
        if (_world.Mobiles.TryGetValue(UOLoginNet.PlayerSerial, out var self) && self is Mobile me)
            return (me.Flags & 0x80) != 0;
        return false;
    }

    /// <summary>ClassicUO CharacterStatus and UpdateName set the window title to the player name. An empty name leaves the host title.</summary>
    void NoteWindowTitle() {
        if (UOLoginNet.PlayerSerial == 0) return;
        var name = UOLoginNet.NameOf(UOLoginNet.PlayerSerial);
        if (string.IsNullOrEmpty(name) && UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var status))
            name = status.Name;
        if (string.IsNullOrEmpty(name) || name == _windowName) return;
        _windowName = name;
        GameController.SetWindowTitle(name);
    }

    void IssueWalk(byte dir) {
        // ClassicUO PlayerMobile.Walk keeps Walker X/Y/ServerDirection across steps. Reseeding every frame made a new 0x02 from the predicted tile with a reset facing.
        if (_walker.StepsCount == 0) {
            _walker.X = (ushort)UOLoginNet.PlayerX;
            _walker.Y = (ushort)UOLoginNet.PlayerY;
            _walker.Z = (sbyte)UOLoginNet.PlayerZ;
            _walker.Direction = (Direction)(UOLoginNet.PlayerDirection & 7);
        }
        _walker.IsMounted = UOLoginNet.PlayerMounted();
        _walker.IsHidden = PlayerHidden();
        _walker.IsDead = PlayerDead();
        _walker.IsFlying = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x04) != 0;
        _walker.FastRotation = UOSettings.GetBool("FastRotation", false);
        CopyWalkerVitals();
        _walker.Walk((Direction)(dir & 7), (dir & 0x80) != 0);
    }

    void CopyWalkerVitals() {
        _walker.Stamina = UOLoginNet.TryStatus(UOLoginNet.PlayerSerial, out var status) ? status.Stam : (ushort)0;
        _walker.IsParalyzed = (UOLoginNet.MobileFlags(UOLoginNet.PlayerSerial) & 0x01) != 0;
    }

    bool ArrowDir(out byte dir) {
        dir = 0;
        if (_kUp) {
            if (_kLeft) dir = 6;
            else if (_kRight) dir = 0;
            else dir = 7;
            return true;
        }
        if (_kDown) {
            if (_kLeft) dir = 4;
            else if (_kRight) dir = 2;
            else dir = 3;
            return true;
        }
        if (_kLeft) { dir = 5; return true; }
        if (_kRight) { dir = 1; return true; }
        return false;
    }

    bool HoldWalk(int key, int mod, bool down) {
        if (key == 1073741906 || key == 1073741904 || key == 1073741905 || key == 1073741903) {
            // ClassicUO walks when SystemChat is focused and empty. WorldGump.Say is a TextBox, which does not consume arrows, so an empty say walks even when a gump stole focus. An StbTextBox that is not Say still keeps the arrows.
            // Key up still clears, matching GameSceneInputHandler 1473-1492.
            if (down) {
                var say = UIManager.GetGump<WorldGump>()?.Say;
                if (say != null && UIManager.KeyboardFocusControl == say && !string.IsNullOrEmpty(say.Text)) return false;
                if (UIManager.KeyboardFocusControl is StbTextBox && UIManager.KeyboardFocusControl != say) return false;
            }
            if (key == 1073741906) _kUp = down;
            else if (key == 1073741904) _kLeft = down;
            else if (key == 1073741905) _kDown = down;
            else _kRight = down;
        }
        else if (PadDir(key) is byte pad) {
            if (down) _pad = pad;
            else if (_pad == pad) _pad = null;
        }
        else return false;
        _kRun = (mod & 3) != 0;
        return true;
    }

    static byte? PadDir(int key) => key switch {
        1073741920 => 0,
        1073741921 => 1,
        1073741918 => 2,
        1073741915 => 3,
        1073741914 => 4,
        1073741913 => 5,
        1073741916 => 6,
        1073741919 => 7,
        _ => null,
    };

    /// <summary>
    /// ClassicUO right-button walk. Direction is GetMouseDirection minus one, and North wraps through 8.
    /// The run bit is set at 190 pixels from the window center. Left-up while right is held keeps walking.
    /// A mount graphic 0x3E96 is IsDrivingBoat: MoveRequest(direction, run ? 2 : 1) instead of Walk. Right-up sends speed 0.
    /// A left-up on empty ground builds a path. Each update issues at most one Walk, after the last turn or step shows.
    /// </summary>
    void DriveMouse() {
        if (CurrentLoginStep != LoginSteps.InWorld) {
            _rightWalk = false;
            _continueRun = false;
            _hasGoal = false;
            _followGoal = false;
            _path.Stop();
            return;
        }
        if (Mouse.RButtonPressed) {
            StopFollow();
            if (_rightWalk || _continueRun) {
                _hasGoal = false;
                _followGoal = false;
                _path.Stop();
                WalkFacing();
            }
            return;
        }
        _rightWalk = false;
        if (_continueRun) {
            _hasGoal = false;
            _followGoal = false;
            _path.Stop();
            WalkFacing();
            return;
        }
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        if (!_hasGoal && _world.Following && !Mouse.RButtonPressed && !_continueRun) {
            if (!_world.Mobiles.TryGetValue(_world.FollowTarget, out var raw) || raw is not Mobile follow)
                StopFollow();
            else {
                // ClassicUO GameScene follow uses follow.Distance, which compares to World.RangeSize.
                var dx = follow.X - UOLoginNet.RangeX;
                var dy = follow.Y - UOLoginNet.RangeY;
                if (dx < 0) dx = -dx;
                if (dy < 0) dy = -dy;
                var dist = dx > dy ? dx : dy;
                if (dist > UOLoginNet.ViewRange) StopFollow();
                else if (dist > 3) {
                    _goalX = follow.X;
                    _goalY = follow.Y;
                    _followGoal = true;
                    _hasGoal = _path.Build(follow.X, follow.Y, follow.Z, 1);
                }
            }
        }
        if (!_hasGoal) return;
        if (_stuckX != _goalX || _stuckY != _goalY || _stuckPx != px || _stuckPy != py) {
            _stuckX = _goalX;
            _stuckY = _goalY;
            _stuckPx = px;
            _stuckPy = py;
            _stuckAt = System.Environment.TickCount;
        }
        else if (unchecked(System.Environment.TickCount - _stuckAt) > 1000) {
            _hasGoal = false;
            _followGoal = false;
            _path.Stop();
            return;
        }
        if (!_path.Active) {
            _hasGoal = false;
            _followGoal = false;
        }
    }

    void WalkFacing() {
        WorldGump.ViewCenter(out var cx, out var cy);
        var facing = GameCursor.GetMouseDirection(cx, cy, Mouse.Position.X, Mouse.Position.Y, 1);
        if (facing == 0) facing = 8;
        var dir = (byte)((facing - 1) & 7);
        var dx = Mouse.Position.X - cx;
        var dy = Mouse.Position.Y - cy;
        var run = (long)dx * dx + (long)dy * dy >= 190L * 190L;
        if (DrivingBoat()) {
            if (!_boatIsMoving || _boatRun != run || _lastBoatDirection != (Direction)dir) {
                _boatRun = run;
                _lastBoatDirection = (Direction)dir;
                _boatIsMoving = true;
                _world.BoatMovingManager.MoveRequest((Direction)dir, (byte)(run ? 2 : 1));
            }
            return;
        }
        var walk = dir;
        if (run) walk |= 0x80;
        IssueWalk(walk);
    }

    /// <summary>ClassicUO Mobile.IsDrivingBoat. The mount item graphic is 0x3E96, not the animation id.</summary>
    bool DrivingBoat() {
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _boatEquip);
        for (var i = 0; i < _boatEquip.Count; i++)
            if (_boatEquip[i].Layer == 0x19 && _boatEquip[i].Graphic == 0x3E96) return true;
        return false;
    }

    static bool OverWorld() {
        // ClassicUO UIManager.IsMouseOverWorld. Camera bounds and AllowDrawSDLCursor stay out: this client has no Camera, and GameCursor has no AllowDrawSDLCursor.
        if (UIManager.DraggingControl != null || UIManager.IsModalOpen) return false;
        var over = UIManager.MouseOverControl;
        return over == null || over is WorldGump;
    }

    /// <summary>ClassicUO StopFollowing also calls Pathfinder.StopAutoWalk.</summary>
    void StopFollow() {
        if (!_world.Following) return;
        _world.StopFollowing();
        if (!_followGoal) return;
        _followGoal = false;
        _hasGoal = false;
        _path.Stop();
    }

    public override bool Draw() {
        var sink = GumpArt.Sink;
        sink?.Begin();
        try {
            RenderedObjectsCount = UIManager.Draw();
            GameCursor.Draw(CurrentLoginStep == LoginSteps.InWorld);
            return base.Draw();
        }
        finally { sink?.End(); }
    }

    public override void OnMouseMove(int x, int y) {
        UIManager.OnMouseMove(x, y);
        base.OnMouseMove(x, y);
    }

    public override bool OnMouseDown(int button, int x, int y) {
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left) {
            var popup = UIManager.GetGump<PopupMenuGump>();
            if (popup != null && !popup.IsDisposed && (x < popup.X || y < popup.Y || x >= popup.X + popup.Width || y >= popup.Y + popup.Height))
                popup.Dispose();
            if (OverWorld()) {
                _lastLeftDown = 0;
                if (WorldGump.TryPick(x, y, out var downHit) && (downHit.Kind == 2 || downHit.Kind == 3))
                    _lastLeftDown = downHit.Serial;
                // ClassicUO GameSceneInputHandler.OnLeftMouseDown. Custom house sets the down flag and does not start the hold timer.
                if (_world.CustomHouseManager != null) {
                    _mouseLeftDown = true;
                    var house = _world.CustomHouseManager;
                    // ClassicUO calls OnTargetWorld on the mouse-down object. Hold-to-place stays out because that path reads SelectedObject.
                    if (_world.TargetManager.IsTargeting
                        && _world.TargetManager.TargetingState == CursorTarget.MultiPlacement
                        && (house.SelectedGraphic != 0 || house.Erasing || house.SeekTile)
                        && WorldGump.TryPick(x, y, out var houseHit)) {
                        house.OnTargetWorld(new CustomHouseHit {
                            X = houseHit.X,
                            Y = houseHit.Y,
                            Z = houseHit.Z,
                            Graphic = houseHit.Graphic,
                            IsPiece = houseHit.IsPiece
                        });
                    }
                }
                else if (UOSettings.GetBool("EnableDragSelect", false) && DragSelectModifierActive()) {
                    _dragSelect = true;
                    _selX = x;
                    _selY = y;
                }
                else {
                    _mouseLeftDown = true;
                    _holdMouseTime = Time.Ticks;
                }
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Right) {
            var popup = UIManager.GetGump<PopupMenuGump>();
            if (popup != null && !popup.IsDisposed && (x < popup.X || y < popup.Y || x >= popup.X + popup.Width || y >= popup.Y + popup.Height))
                popup.Dispose();
            if (OverWorld()) {
                StopFollow();
                _continueRun = false;
                _rightWalk = true;
            }
        }
        return UIManager.OnMouseDown(button, x, y) || base.OnMouseDown(button, x, y);
    }

    public override bool OnMouseUp(int button, int x, int y) {
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left) {
            var popup = UIManager.GetGump<PopupMenuGump>();
            if (popup != null && !popup.IsDisposed && (x < popup.X || y < popup.Y || x >= popup.X + popup.Width || y >= popup.Y + popup.Height))
                popup.Dispose();
            // ClassicUO OnLeftMouseUp clears the hold timer.
            if (_mouseLeftDown) {
                _mouseLeftDown = false;
                _holdMouseTime = 0;
            }
            if (_dragSelect) {
                _dragSelect = false;
                DoDragSelect(_selX, _selY, x, y);
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Right) {
            var popup = UIManager.GetGump<PopupMenuGump>();
            if (popup != null && !popup.IsDisposed && (x < popup.X || y < popup.Y || x >= popup.X + popup.Width || y >= popup.Y + popup.Height))
                popup.Dispose();
            if (_boatIsMoving) {
                _boatIsMoving = false;
                _world.BoatMovingManager.MoveRequest((Direction)(UOLoginNet.PlayerDirection & 7), 0);
            }
        }
        // ClassicUO OnLeftMouseUp sets continue-run only after IsMouseOverWorld.
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left && OverWorld() && Mouse.RButtonPressed && _rightWalk && !UOSettings.GetBool("DisableAutoMove", false))
            _continueRun = true;
        var ui = UIManager.OnMouseUp(button, x, y);
        // ClassicUO OnLeftMouseUp restores SystemChat focus when the mouse is over the world. WorldGump.Say is that stand-in.
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left && OverWorld()) {
            var say = UIManager.GetGump<WorldGump>()?.Say;
            if (say != null && UIManager.KeyboardFocusControl != say) {
                UIManager.KeyboardFocusControl = null;
                say.SetKeyboardFocus();
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left) {
            WorldGump.GroundTile(x, y, out var wx, out var wy, out var wz);
            if (OverWorld()) {
            if (_world.TargetManager.IsTargeting) {
                var state = _world.TargetManager.TargetingState;
                if (state == CursorTarget.HueCommandTarget) {
                    if (WorldGump.TryPick(x, y, out var hueHit) && (hueHit.Kind == 2 || hueHit.Kind == 3) && hueHit.Serial != 0)
                        _world.CommandManager.OnHueTarget(hueHit.Serial);
                    return true;
                }
                if (state == CursorTarget.SetTargetClientSide) {
                    Mouse.LastLeftButtonClickTime = 0;
                    if (WorldGump.TryPick(x, y, out var clientHit)) {
                        if ((clientHit.Kind == 2 || clientHit.Kind == 3) && clientHit.Serial != 0) {
                            _world.TargetManager.Target(clientHit.Serial, clientHit.Graphic, clientHit.X, clientHit.Y, (sbyte)clientHit.Z);
                            object obj = null;
                            if (_world.Mobiles.TryGetValue(clientHit.Serial, out var mob)) obj = mob;
                            else if (_world.Items.TryGetValue(clientHit.Serial, out var it)) obj = it;
                            if (obj != null) UIManager.Add(new InspectorGump(_world, obj));
                        }
                        else if (clientHit.Kind == 1) {
                            _world.TargetManager.Target(clientHit.Graphic, (ushort)clientHit.X, (ushort)clientHit.Y, (short)clientHit.Z);
                            UIManager.Add(new InspectorGump(_world, clientHit));
                        }
                        else if (clientHit.Kind == 0) {
                            _world.TargetManager.Target(0, (ushort)clientHit.X, (ushort)clientHit.Y, (short)clientHit.Z);
                            UIManager.Add(new InspectorGump(_world, clientHit));
                        }
                    }
                    return true;
                }
                if (state == CursorTarget.IgnorePlayerTarget) {
                    if (WorldGump.TryPick(x, y, out var ignoreHit) && (ignoreHit.Kind == 2 || ignoreHit.Kind == 3) && ignoreHit.Serial != 0)
                        IgnoreManager.Instance.AddIgnoredTarget(ignoreHit.Serial);
                    _world.TargetManager.CancelTarget();
                    return true;
                }
            }
            if (_world.TargetManager.IsTargeting) {
                var clientState = _world.TargetManager.TargetingState;
                if (clientState == CursorTarget.Grab || clientState == CursorTarget.SetGrabBag
                    || (clientState == CursorTarget.MultiPlacement && World.CustomHouseManager == null)
                    || clientState == CursorTarget.CallbackTarget) {
                    if (WorldGump.TryPick(x, y, out var clientHit)) {
                        if ((clientHit.Kind == 2 || clientHit.Kind == 3) && clientHit.Serial != 0)
                            _world.TargetManager.Target(clientHit.Serial, clientHit.Graphic, clientHit.X, clientHit.Y, (sbyte)clientHit.Z);
                        else if (clientHit.Kind == 1)
                            _world.TargetManager.Target(clientHit.Graphic, (ushort)clientHit.X, (ushort)clientHit.Y, (short)clientHit.Z);
                        else if (clientHit.Kind == 0)
                            _world.TargetManager.Target(0, (ushort)clientHit.X, (ushort)clientHit.Y, (short)clientHit.Z);
                    }
                    Mouse.LastLeftButtonClickTime = 0;
                    return true;
                }
            }
            if (UOLoginNet.HasTarget) {
                if (WorldGump.TryPick(x, y, out var hit)) {
                    if ((hit.Kind == 2 || hit.Kind == 3) && hit.Serial != 0) {
                        UOLoginNet.TargetSerial(hit.Serial);
                        if (hit.Serial != UOLoginNet.PlayerSerial)
                            _world.TargetManager.LastTargetInfo.SetEntity(hit.Serial);
                    }
                    else if (hit.Kind == 1 && hit.Graphic != 0) {
                        var tiles = TargetTiles();
                        var z = hit.Z;
                        if (tiles != null) {
                            if (hit.Graphic < tiles.Length) {
                                var data = tiles[hit.Graphic];
                                var ver = UltimaOnline.Current?.Version ?? default;
                                if (ver >= ClientVersion.CV_7090 && data.IsSurface) z += data.Height;
                                UOLoginNet.TargetStatic(hit.Graphic, hit.X, hit.Y, z);
                                _world.TargetManager.LastTargetInfo.SetStatic(hit.Graphic, (ushort)hit.X, (ushort)hit.Y, (sbyte)z);
                            }
                        }
                        else {
                            UOLoginNet.TargetStatic(hit.Graphic, hit.X, hit.Y, z);
                            _world.TargetManager.LastTargetInfo.SetStatic(hit.Graphic, (ushort)hit.X, (ushort)hit.Y, (sbyte)z);
                        }
                    }
                    else if (hit.Kind == 0 && UOLoginNet.TargetKind != 0) {
                        UOLoginNet.TargetGround(hit.X, hit.Y, hit.Z);
                        _world.TargetManager.LastTargetInfo.SetLand((ushort)hit.X, (ushort)hit.Y, (sbyte)hit.Z);
                    }
                }
                Mouse.LastLeftButtonClickTime = 0;
                return true;
            }
            }
            if (OverWorld()) _lastLeftDown = 0;
            if (UOLoginNet.Holding && OverWorld()) {
                DropHeldOnWorld(x, y);
                return true;
            }
            if (!ui && OverWorld()) {
                if (WorldGump.TryPick(x, y, out var pickHit) && (pickHit.Kind == 2 || pickHit.Kind == 3) && pickHit.Serial != 0) {
                    var picked = pickHit.Serial;
                    _hasGoal = false;
                    _followGoal = false;
                    _path.Stop();
                    if (GameController.Alt && picked != UOLoginNet.PlayerSerial && UOLoginNet.IsMobile(picked))
                        _world.StartFollowing(picked);
                    else if (!_world.DelayedObjectClickManager.IsEnabled)
                        _world.DelayedObjectClickManager.Set(picked, Mouse.Position.X, Mouse.Position.Y, Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK);
                }
                else if (pickHit.Kind == 1) {
                    // ClassicUO OnLeftMouseUp Static/Multi. Plural uses tiledata Quantity, not a map stack count.
                    var multi = false;
                    var graphic = pickHit.Graphic;
                    var pieces = new List<(ushort graphic, sbyte z)>();
                    HouseManager.CopyDrawnPieces(pickHit.X, pickHit.Y, pieces);
                    for (var i = 0; i < pieces.Count; i++) {
                        if (pieces[i].z != pickHit.Z) continue;
                        if (pieces[i].graphic != pickHit.Graphic && SeasonManager.GetSeasonGraphic(SeasonManager.Season, pieces[i].graphic) != pickHit.Graphic) continue;
                        multi = true;
                        graphic = pieces[i].graphic;
                        break;
                    }
                    var named = true;
                    if (multi) graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, graphic);
                    else if (pickHit.Graphic == 0x0E59) {
                        named = false;
                        var mapStatics = new List<(ushort graphic, sbyte z)>();
                        if (!MapPatches.CopyPathStatics(pickHit.X, pickHit.Y, mapStatics))
                            UltimaOnline.Current?.Assets?.CopyStatics(pickHit.X, pickHit.Y, mapStatics);
                        if (UOSettings.GetBool("TreeToStumps", false)) {
                            for (var i = 0; i < mapStatics.Count; i++) {
                                if (mapStatics[i].z != pickHit.Z) continue;
                                var season = SeasonManager.GetSeasonGraphic(SeasonManager.Season, mapStatics[i].graphic);
                                if (!StaticFilters.IsTree(season, out _)) continue;
                                graphic = season;
                                named = true;
                                break;
                            }
                        }
                        if (!named) {
                            graphic = SeasonManager.GetSeasonGraphic(SeasonManager.Season, pickHit.Graphic);
                            named = true;
                        }
                    }
                    else graphic = pickHit.Graphic;
                    if (named) {
                        var tileName = "";
                        var quantity = 0;
                        if (WorldGump.EffectTile(graphic, out var tile)) {
                            tileName = tile.Name ?? "";
                            quantity = tile.Quantity;
                        }
                        var name = tileName;
                        if (!multi && name.IndexOf('%') >= 0) {
                            var parts = name.Split(new[] { '%' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 2) {
                                name = parts[0];
                                if (parts[1].IndexOf('/') >= 0) {
                                    var pluralparts = parts[1].Split('/');
                                    if (quantity > 1) name += pluralparts[0];
                                    else if (pluralparts.Length > 1) name += pluralparts[1];
                                }
                                else if (quantity > 1) name += parts[1];
                                if (parts.Length == 3) name += parts[2];
                            }
                        }
                        if (string.IsNullOrEmpty(name)) {
                            name = Binary_StringTable.GetString(1020000 + graphic);
                            if (string.IsNullOrEmpty(name)) name = tileName;
                        }
                        _world.MessageManager.HandleMessage(null, name, "", 0x03b2, MessageType.Label, 3, 0);
                    }
                }
                // ClassicUO OnLeftMouseUp does not path. AddMessage and TextContainer.MaxSize stay out: GameX has no Static or Multi object, and MessageManager Label with parent null does not bind overhead text.
                return true;
            }
        }
        if (ui) return true;
        return base.OnMouseUp(button, x, y);
    }

    /// <summary>
    /// ClassicUO GameSceneInputHandler.OnMouseWheel. Ctrl+hold parks the art, then a wheel macro runs.
    /// </summary>
    public override bool OnMouseWheel(bool up) {
        if (GameController.Ctrl && UOLoginNet.Holding) {
            if (!up && !GameCursor.HoldFixedPosition) {
                GameCursor.HoldFixedPosition = true;
                GameCursor.IgnoreFixedPosition = true;
                GameCursor.FixedX = Mouse.Position.X;
                GameCursor.FixedY = Mouse.Position.Y;
            }
            if (GameCursor.IgnoreFixedPosition) return true;
        }
        if (GameController.CanExecuteMacro()) {
            var macros = World?.Macros;
            if (macros != null) {
                var macro = macros.FindMacro(up, GameController.Alt, GameController.Ctrl, GameController.Shift);
                if (macro != null && macro.Items is MacroObject mac) {
                    macros.SetMacroToExecute(mac);
                    macros.WaitingBandageTarget = false;
                    macros.WaitForTargetTimer = 0;
                    macros.Update();
                    return true;
                }
            }
        }
        return false;
    }

    public override bool OnMouseDragging() {
        if (CurrentLoginStep != LoginSteps.InWorld) return false;
        // ClassicUO OnMouseDragging returns false when IsMouseOverWorld is false.
        if (!OverWorld()) return false;
        var ok = true;
        if (Mouse.LButtonPressed && !UOLoginNet.Holding) {
            var offset = Mouse.LDragOffset;
            if (Math.Abs(offset.X) > 5 || Math.Abs(offset.Y) > 5) {
                uint serial = 0;
                if (UOSettings.GetBool("SallosEasyGrab", false) && _lastLeftDown == 0
                    && WorldGump.TryPick(Mouse.Position.X, Mouse.Position.Y, out var grabHit)
                    && (grabHit.Kind == 3 || (grabHit.Kind == 2 && grabHit.Serial != 0)))
                    serial = grabHit.Serial;
                else serial = _lastLeftDown;
                // ClassicUO GameSceneInputHandler.OnMouseDragging opens a health bar for a mobile or a damageable item, and otherwise picks the item up.
                if (serial != 0 && (UOLoginNet.IsMobile(serial) || UOLoginNet.IsDamageable(serial))) {
                    UIManager.GetGump<MobileHealthGump>(serial)?.Dispose();
                    UIManager.GetGump<HealthBarGumpCustom>(serial)?.Dispose();
                    if (serial == UOLoginNet.PlayerSerial && UOSettings.GetBool("StatusGumpBarMutuallyExclusive", true))
                        StatusGumpOld.FindOpen()?.Dispose();
                    AnchorableGump bar;
                    if (UOSettings.GetBool("CustomBarsToggled", false)) {
                        bar = new HealthBarGumpCustom(_world, serial);
                        bar.X = Mouse.LClickPosition.X - (HealthBarGumpCustom.HPB_WIDTH >> 1);
                        bar.Y = Mouse.LClickPosition.Y - (HealthBarGumpCustom.HPB_HEIGHT_SINGLELINE >> 1);
                    }
                    else {
                        bar = new MobileHealthGump(_world, serial);
                        bar.X = Mouse.LClickPosition.X - (bar.Width >> 1);
                        bar.Y = Mouse.LClickPosition.Y - (bar.Height >> 1);
                    }
                    UIManager.Add(bar);
                    // ClassicUO GameSceneInputHandler starts the drag on the new health bar.
                    UIManager.AttemptDragControl(bar, true);
                    ok = false;
                }
                else if (serial != 0) PickUpWorld(serial);
                _lastLeftDown = 0;
            }
        }
        return ok;
    }

    public override bool OnMouseDoubleClick(int button, int x, int y) {
        // ClassicUO GameController calls Scene.OnMouseDoubleClick, then UIManager.OnMouseDoubleClick. GameScene returns false when the mouse is not over the world.
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left
            && !OverWorld() && _world.DelayedObjectClickManager.IsEnabled) {
            _world.DelayedObjectClickManager.Clear();
            return false;
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left
            && OverWorld()
            && WorldGump.TryPick(x, y, out var dblHit) && (dblHit.Kind == 2 || dblHit.Kind == 3) && dblHit.Serial != 0) {
            var serial = dblHit.Serial;
            _hasGoal = false;
            _followGoal = false;
            _path.Stop();
            if (!UOLoginNet.IsMobile(serial) && _world.Items.TryGetValue(serial, out var raw) && raw is Item item && item.IsCorpse) {
                _world.ManualOpenedCorpses.Add(serial);
                UOLoginNet.Use(serial);
                _world.Macros.NoteLastObject(serial);
            }
            else if (serial != UOLoginNet.PlayerSerial && UOLoginNet.IsMobile(serial) && UOLoginNet.InWarMode) {
                // ClassicUO GameScene.OnLeftMouseDoubleClick calls GameActions.Attack, not DoubleClick.
                var playerNoto = (NotorietyFlag)UOLoginNet.Notoriety;
                // ClassicUO GameActions.Attack reads world.Mobiles. DriveMouse runs before World.Update, so the socket map is the presence test.
                if (UOSettings.GetBool("EnabledCriminalActionQuery", true)
                    && UOLoginNet.HasMobile(serial)
                    && (playerNoto == NotorietyFlag.Innocent || playerNoto == NotorietyFlag.Ally)
                    && (NotorietyFlag)UOLoginNet.MobileNotoriety(serial) == NotorietyFlag.Innocent) {
                    UIManager.Add(new QuestionGump(_world, "This may flag\nyou criminal!", s => {
                        if (s) UOLoginNet.Attack(serial);
                    }));
                }
                else {
                    _world.TargetManager.NewTargetSystemSerial = serial;
                    _world.TargetManager.LastAttack = serial;
                    UOLoginNet.Attack(serial);
                }
            }
            else {
                UOLoginNet.Use(serial);
                _world.Macros.NoteLastObject(serial);
                ushort body = 0;
                if (_world.Mobiles.TryGetValue(serial, out var humanRaw) && humanRaw is Mobile human) body = human.Body;
                else if (serial == UOLoginNet.PlayerSerial) body = UOLoginNet.PlayerBody;
                if (SerialHelper.IsItem(serial) || (SerialHelper.IsMobile(serial) && MacroManager.Human(body))) {
                    if (SerialHelper.IsMobile(serial))
                        _world.TargetManager.NewTargetSystemSerial = serial;
                }
            }
            _world.DelayedObjectClickManager.Clear();
            return true;
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left && OverWorld())
            _world.Macros.NoteLastObject(0);
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Right
            && OverWorld()
            && UOSettings.GetBool("EnablePathfind", false) && !_path.Active
            && (!UOSettings.GetBool("UseShiftToPathfind", false) || GameController.Shift)
            && WorldGump.TryPick(x, y, out var pathHit) && pathHit.Kind != 3) {
            _goalX = pathHit.X;
            _goalY = pathHit.Y;
            _followGoal = false;
            _hasGoal = _path.Build(pathHit.X, pathHit.Y, pathHit.Z);
            if (_hasGoal) {
                if (_world.Mobiles.TryGetValue(UOLoginNet.PlayerSerial, out var parent))
                    _world.MessageManager.HandleMessage(parent, "Pathfinding!", "", 3, MessageType.Label, 0, 0);
                return true;
            }
            return false;
        }
        return base.OnMouseDoubleClick(button, x, y);
    }

    public override bool OnKeyDown(int key, int mod) {
        if (CurrentLoginStep == LoginSteps.CharacterSelection && (key == 13 || key == 1073741912)) {
            // ClassicUO UpdateCharacterList OK loading gump only disposes. GameX uses the stay PopupMessageGump.
            var stay = UIManager.GetGump<PopupMessageGump>();
            if (stay != null) {
                stay.OnButtonClick(0);
                return true;
            }
            var selection = UIManager.GetGump<CharacterSelectionGump>();
            if (selection != null) {
                // ClassicUO LoadingGump.OnKeyDown Enter confirms the delete prompt before CharacterSelectionGump logs in.
                if (selection.EnterDelete()) return true;
                selection.LoginSelected();
                return true;
            }
        }
        // ClassicUO LoadingGump.OnKeyDown Enter calls OnButtonClick(OK), and OnLoadingGumpButtonClick StepBacks.
        if ((CurrentLoginStep == LoginSteps.Connecting || CurrentLoginStep == LoginSteps.VerifyingAccount) && (key == 13 || key == 1073741912)) {
            StepBack();
            return true;
        }
        if (CurrentLoginStep == LoginSteps.PopUpMessage && (key == 13 || key == 1073741912)) {
            UIManager.GetGump<PopupMessageGump>()?.OnButtonClick(0);
            return true;
        }
        if (CurrentLoginStep == LoginSteps.ServerSelection && (key == 13 || key == 1073741912)) {
            var hasName = false;
            if (Servers != null)
                for (var i = 0; i < Servers.Length; i++)
                    if (!string.IsNullOrEmpty(Servers[i])) { hasName = true; break; }
            if (UOLoginNet.Started && hasName) {
                var index = UOLoginSettings.ServerIndex(Servers);
                ServerIndex = (byte)index;
                ServerName = Servers[index];
                UOLoginSettings.NoteServer(ServerName, index);
                UOLoginNet.SelectServer(index);
                CurrentLoginStep = LoginSteps.LoginInToServer;
                return true;
            }
        }
        if (CurrentLoginStep == LoginSteps.InWorld && HoldWalk(key, mod, true)) return true;
        if (CurrentLoginStep == LoginSteps.InWorld) {
            // ClassicUO GameSceneInputHandler cancels a target on Esc before the SystemChat focus gate.
            if (key == 27) {
                if (_world.TargetManager.IsTargeting) {
                    _world.TargetManager.CancelTarget();
                    return true;
                }
                if (UOLoginNet.HasTarget) {
                    UOLoginNet.CancelTarget();
                    return true;
                }
                if (UOLoginNet.HasPrompt) {
                    UOLoginNet.ReplyPrompt("", true);
                    return true;
                }
            }
            // ClassicUO returns unless KeyboardFocusControl is SystemChat.TextBoxControl. WorldGump.Say stands in.
            var say = UIManager.GetGump<WorldGump>()?.Say;
            if (say != null && UIManager.KeyboardFocusControl == say) {
                // ClassicUO handles Tab only when DisableTabBtn is false. A disabled Tab falls through.
                if (key == 9 && !UOSettings.GetBool("DisableTabBtn", false)) {
                    if (UOSettings.GetBool("HoldDownKeyTab", true)) {
                        if (!_requestedWarMode) {
                            _requestedWarMode = true;
                            if (!UOLoginNet.InWarMode)
                                UOLoginNet.Send(OutgoingPackets.Send_ChangeWarMode(true));
                        }
                    }
                    return true;
                }
                if (key == 27 && _path.Active) {
                    _path.Stop();
                    _hasGoal = false;
                    _followGoal = false;
                    return true;
                }
                // ClassicUO SystemChatControl Ctrl+Q / Ctrl+W. Letters are XNA Keys. Q needs a history index.
                if ((mod & 0x00C0) != 0 && !UOSettings.GetBool("DisableCtrlQWBtn", false) && (key == 81 || key == 87)) {
                    var chat = UIManager.GetGump<WorldGump>();
                    if (chat != null && _world.Macros.FindMacro(key, false, true, false) == null) {
                        if (key == 81) {
                            if (chat.HistoryBack()) return true;
                        }
                        else {
                            chat.HistoryForward();
                            return true;
                        }
                    }
                }
                if (TryWorldKey(key, mod)) return true;
            }
        }
        return UIManager.OnKeyDown(key, mod) || base.OnKeyDown(key, mod);
    }

    /// <summary>
    /// ClassicUO CreateDefaultMacros. Alt is SDL_KMOD_ALT (0x0300). Shift and Ctrl stay up.
    /// Ctrl is 0x00C0 with Alt and Shift up: Ctrl+B bow, Ctrl+S salute. Alt+O opens settings.
    /// UoKeys.Map leaves letters as XNA Keys, which are uppercase ASCII, not SDLK.
    /// Paperdoll, backpack, and the radar map follow ClassicUO OpenPaperdoll, OpenBackpack, and OpenMiniMap.
    /// Journal is the gump TopBar opens.
    /// </summary>
    bool TryWorldKey(int key, int mod) {
        if ((mod & 0x00C0) != 0 && (mod & 0x0303) == 0) {
            switch (key) {
                case 66: // Keys.B, ClassicUO default macro Bow, SDL 98, ctrl not alt
                    UOLoginNet.Send(OutgoingPackets.Send_EmoteAction("bow"));
                    return true;
                case 83: // Keys.S, Salute, SDL 115, ctrl not alt
                    UOLoginNet.Send(OutgoingPackets.Send_EmoteAction("salute"));
                    return true;
            }
        }
        if ((mod & 0x0300) == 0 || (mod & 0x00C3) != 0) return false;
        switch (key) {
            case 80: // Keys.P, GameActions.OpenPaperdoll
                var player = UOLoginNet.PlayerSerial;
                if (player != 0) {
                    var paper = UIManager.GetGump<PaperdollGump>(player);
                    if (paper == null) UOLoginNet.Send(OutgoingPackets.Send_DoubleClick(player | 0x80000000));
                    else if (paper.IsMinimized) paper.IsMinimized = false;
                }
                return true;
            case 73: // Keys.I, GameActions.OpenBackpack
                var pack = UOLoginNet.PlayerBackpack;
                if (pack == 0) return true;
                var backpack = UIManager.GetGump<ContainerGump>(pack);
                if (backpack == null) UOLoginNet.Use(pack);
                else if (backpack.Minimized) backpack.Minimized = false;
                return true;
            case 74: // Keys.J, GameActions.OpenJournal
                if (UOSettings.GetBool("UseAlternateJournal", false)) {
                    UIManager.Add(new ResizableJournal(_world));
                    return true;
                }
                var journal = UIManager.GetGump<JournalGump>();
                if (journal == null) UIManager.Add(new JournalGump(_world) { X = 64, Y = 64 });
                else if (journal.Minimized) journal.Minimized = false;
                return true;
            case 82: // Keys.R, GameActions.OpenMiniMap
                var radar = UIManager.GetGump<MiniMapGump>();
                if (radar == null) UIManager.Add(new MiniMapGump(_world));
                else radar.ToggleSize();
                return true;
            case 79: // Keys.O, ClassicUO OpenSettings, SDL 111, alt, shift and ctrl up
                if (UIManager.GetGump<OptionsGump>() == null) UIManager.Add(new OptionsGump(_world));
                return true;
            default:
                return false;
        }
    }

    /// <summary>ClassicUO GameScene.OnLeftMouseUp hold drop, then GameActions.DropItem.</summary>
    void DropHeldOnWorld(int x, int y) {
        uint drop_container = 0xFFFFFFFF;
        var can_drop = false;
        var dropX = 0;
        var dropY = 0;
        var dropZ = 0;
        if (WorldGump.TryPick(x, y, out var hit)) {
            var dist = Math.Max(Math.Abs(hit.X - UOLoginNet.RangeX), Math.Abs(hit.Y - UOLoginNet.RangeY));
            if (hit.Kind == 2 || hit.Kind == 3) {
                can_drop = dist <= 3;
                if (can_drop) {
                    if (hit.Kind == 3) {
                        dropX = 0xFFFF;
                        dropY = 0xFFFF;
                        dropZ = 0;
                        drop_container = hit.Serial;
                    }
                    else {
                        var tiles = TargetTiles();
                        var graphic = (ushort)(hit.Graphic & 0x7FFF);
                        if (tiles != null && graphic < tiles.Length) {
                            var data = tiles[graphic];
                            if (data.IsContainer) {
                                dropX = 0xFFFF;
                                dropY = 0xFFFF;
                                dropZ = 0;
                                drop_container = hit.Serial;
                            }
                            else if (TryHeldGraphic(out var heldGraphic)
                                && (data.IsSurface || data.IsGeneric && graphic == heldGraphic)) {
                                dropX = hit.X;
                                dropY = hit.Y;
                                dropZ = hit.Z;
                                if (data.IsSurface) dropZ += data.Height == 0xFF ? 0 : data.Height;
                                else drop_container = hit.Serial;
                            }
                        }
                    }
                }
                else GameController.PlaySound(0x0051);
            }
            else if (hit.Kind == 0 || hit.Kind == 1) {
                can_drop = dist <= 3;
                if (can_drop) {
                    dropX = hit.X;
                    dropY = hit.Y;
                    dropZ = hit.Z;
                    if (hit.Kind == 1) {
                        var tiles = TargetTiles();
                        if (tiles != null && hit.Graphic < tiles.Length) {
                            var data = tiles[hit.Graphic];
                            if (data.IsSurface) dropZ += data.Height == 0xFF ? 0 : data.Height;
                        }
                    }
                }
                else GameController.PlaySound(0x0051);
            }
        }
        if (can_drop) {
            if (drop_container == 0xFFFFFFFF && dropX == 0 && dropY == 0) can_drop = false;
            if (can_drop && TryHeldGraphic(out var held) && HeldDropAllowed(held, drop_container))
                UOLoginNet.DropHeld(dropX, dropY, dropZ, drop_container);
        }
    }

    bool HeldDropAllowed(ushort heldGraphic, uint container) {
        if (UOLoginNet.HeldSerial != container) return true;
        var tiles = TargetTiles();
        return tiles != null && heldGraphic < tiles.Length && tiles[heldGraphic].IsGeneric;
    }

    bool TryHeldGraphic(out ushort graphic) {
        graphic = 0;
        var serial = UOLoginNet.HeldSerial;
        if (serial == 0) return false;
        if (_world.Items.TryGetValue(serial, out var obj) && obj is Item item) {
            graphic = (ushort)(item.Graphic & 0x7FFF);
            return true;
        }
        UOLoginNet.CopyEquip(UOLoginNet.PlayerSerial, _holdEquip);
        for (var i = 0; i < _holdEquip.Count; i++) {
            if (_holdEquip[i].Serial != serial) continue;
            graphic = (ushort)(_holdEquip[i].Graphic & 0x7FFF);
            return true;
        }
        return false;
    }

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }

    /// <summary>ClassicUO GameScene.Update hold pickup. After 1000 ms the item under the cursor is lifted. PickUp leaves amount at -1, so a stack can open SplitMenuGump.</summary>
    void HoldPickup() {
        if (!_mouseLeftDown || UOLoginNet.Holding) return;
        var house = _world.CustomHouseManager;
        // ClassicUO places a custom-house piece while the button is held. That path needs SelectedObject and stays out.
        if (house != null && house.SelectedGraphic != 0 && !house.SeekTile && !house.Erasing) return;
        if (Time.Ticks - _holdMouseTime < 1000) return;
        if (!WorldGump.TryPick(Mouse.Position.X, Mouse.Position.Y, out var hit) || hit.Kind != 2 || hit.Serial == 0) return;
        if (!LiftHold(hit.Serial)) return;
        _mouseLeftDown = false;
        _holdMouseTime = 0;
    }

    /// <summary>ClassicUO DragSelectModifierActive. Ctrl+Shift is off. Key 0 is always on. Key 1 is Ctrl. Key 2 is Shift.</summary>
    static bool DragSelectModifierActive() {
        if (GameController.Ctrl && GameController.Shift) return false;
        var key = UOSettings.GetInt("DragSelectModifierKey", 0);
        if (key == 0) return true;
        if (key == 1 && GameController.Ctrl) return true;
        if (key == 2 && GameController.Shift) return true;
        return false;
    }

    /// <summary>ClassicUO GameSceneInputHandler.DoDragSelect. CustomBarsToggled uses HealthBarGumpCustom. IsRenamable is not stored, so hostile-only skips Ally/Innocent/Invulnerable only. Rubber-band draw stays out: DrawRaw is opaque.</summary>
    void DoDragSelect(int startX, int startY, int endX, int endY) {
        var x0 = startX < endX ? startX : endX;
        var y0 = startY < endY ? startY : endY;
        var x1 = startX < endX ? endX : startX;
        var y1 = startY < endY ? endY : startY;
        if (x1 - x0 < 5 && y1 - y0 < 5) return;
        var finalX = UOSettings.GetInt("DragSelectStartX", 100);
        var finalY = UOSettings.GetInt("DragSelectStartY", 100);
        var useCHB = UOSettings.GetBool("CustomBarsToggled", false);
        int barW, barH;
        if (useCHB) {
            barW = HealthBarGumpCustom.HPB_BAR_WIDTH;
            barH = HealthBarGumpCustom.HPB_HEIGHT_MULTILINE;
        }
        else {
            GumpMetrics.TrySize(0x0804, out barW, out barH);
            if (barW <= 0) barW = 109;
            if (barH <= 0) barH = 39;
        }
        var anchor = UOSettings.GetBool("DragSelectAsAnchor", false) ? 0 : 2;
        var s = Mouse.Current;
        var bw = s.BufW > 0 ? s.BufW : 640;
        var bh = s.BufH > 0 ? s.BufH : 480;
        var humanoids = UOSettings.GetBool("DragSelectHumanoidsOnly", false);
        var hostile = UOSettings.GetBool("DragSelectHostileOnly", false);
        foreach (var kv in _world.Mobiles) {
            if (!(kv.Value is Mobile mobile)) continue;
            if (mobile.Serial == UOLoginNet.PlayerSerial) continue;
            if (humanoids && !DragSelectHuman(mobile.Body)) continue;
            if (hostile) {
                var n = (NotorietyFlag)mobile.Notoriety;
                if (n == NotorietyFlag.Ally || n == NotorietyFlag.Innocent || n == NotorietyFlag.Invulnerable) continue;
            }
            if (!WorldGump.TryMobileStamp(mobile.Serial, out var mx, out var my, out var mw, out var mh)) continue;
            if (mx >= x1 || my >= y1 || mx + mw <= x0 || my + mh <= y0) continue;
            if (UIManager.GetGump<MobileHealthGump>(mobile.Serial) != null || UIManager.GetGump<HealthBarGumpCustom>(mobile.Serial) != null) continue;
            AnchorableGump bar = useCHB ? new HealthBarGumpCustom(_world, mobile.Serial) : new MobileHealthGump(_world, mobile.Serial);
            if (finalY >= bh - 20) {
                finalY = UOSettings.GetInt("DragSelectStartY", 100);
                finalX += barW + 2;
            }
            if (finalX >= bw - 20) finalX = UOSettings.GetInt("DragSelectStartX", 100);
            bar.X = finalX;
            bar.Y = finalY;
            for (var n = UIManager.Gumps.First; n != null; n = n.Next) {
                if (!(n.Value is AnchorableGump other) || other.IsDisposed) continue;
                if (!(other is MobileHealthGump || other is HealthBarGumpCustom)) continue;
                if (other.X < bar.X + bar.Width && bar.X < other.X + other.Width && other.Y < bar.Y + bar.Height && bar.Y < other.Y + other.Height)
                    finalY = other.Y + other.Height + anchor;
            }
            bar.Y = finalY;
            UIManager.Add(bar);
            bar.SetInScreen();
            finalY += bar.Height + anchor;
        }
    }

    static bool DragSelectHuman(ushort body) =>
        body >= 0x0190 && body <= 0x0193
        || body >= 0x00B7 && body <= 0x00BA
        || body >= 0x025D && body <= 0x0260
        || body == 0x029A
        || body == 0x029B
        || body == 0x02B6
        || body == 0x02B7
        || body == 0x03DB
        || body == 0x03DF
        || body == 0x03E2
        || body == 0x02E8
        || body == 0x02E9
        || body == 0x04E5;

    /// <summary>ClassicUO GameActions.PickUp with the default amount -1. A stack opens SplitMenuGump when HoldShiftToSplitStack matches Shift. Otherwise the stored count is lifted.</summary>
    bool LiftHold(uint serial) {
        if (PlayerDead() || UOLoginNet.Holding) return false;
        if (!UOLoginNet.HasItem(serial) || UOLoginNet.IsMulti(serial)) return false;
        ushort graphic = 0;
        var onGround = UOLoginNet.TryGroundItem(serial, out var ground);
        if (onGround) graphic = (ushort)(ground.Graphic & 0x7FFF);
        else if (_world.Items.TryGetValue(serial, out var raw) && raw is Item item) graphic = (ushort)(item.Graphic & 0x7FFF);
        var tiles = TargetTiles();
        if (onGround) {
            var weight = tiles != null && graphic < tiles.Length ? tiles[graphic].Weight : 0;
            if ((ground.Flags & 0x20) == 0 && weight > 90) return false;
            if (Math.Max(Math.Abs(ground.X - UOLoginNet.RangeX), Math.Abs(ground.Y - UOLoginNet.RangeY)) > 3) return false;
        }
        var generic = tiles != null && graphic < tiles.Length && tiles[graphic].IsGeneric;
        if (UOSettings.GetBool("HoldShiftToSplitStack", false) == GameController.Shift && UOLoginNet.AmountOf(serial) > 1 && generic) {
            if (UIManager.GetGump<SplitMenuGump>(serial) != null) return false;
            var split = new SplitMenuGump(serial);
            UIManager.Add(split);
            // ClassicUO GameActions.PickUp calls AttemptDragControl(gump, true) after Add.
            UIManager.AttemptDragControl(split, true);
            return true;
        }
        UOLoginNet.Lift(serial);
        return UOLoginNet.Holding;
    }

    /// <summary>ClassicUO GameActions.PickUp for a world drag. IsDestroyed is not stored. WorldGump skips drawing HeldSerial.</summary>
    void PickUpWorld(uint serial) {
        if (PlayerDead() || UOLoginNet.Holding) return;
        if (!UOLoginNet.HasItem(serial) || UOLoginNet.IsMulti(serial)) return;
        ushort graphic = 0;
        var onGround = UOLoginNet.TryGroundItem(serial, out var ground);
        if (onGround) graphic = (ushort)(ground.Graphic & 0x7FFF);
        else if (_world.Items.TryGetValue(serial, out var raw) && raw is Item item) graphic = (ushort)(item.Graphic & 0x7FFF);
        var tiles = TargetTiles();
        if (onGround) {
            var weight = tiles != null && graphic < tiles.Length ? tiles[graphic].Weight : 0;
            if ((ground.Flags & 0x20) == 0 && weight > 90) return;
            if (Math.Max(Math.Abs(ground.X - UOLoginNet.RangeX), Math.Abs(ground.Y - UOLoginNet.RangeY)) > 3) return;
        }
        var generic = tiles != null && graphic < tiles.Length && tiles[graphic].IsGeneric;
        if (UOSettings.GetBool("HoldShiftToSplitStack", false) == GameController.Shift && UOLoginNet.AmountOf(serial) > 1 && generic) {
            if (UIManager.GetGump<SplitMenuGump>(serial) != null) return;
            var split = new SplitMenuGump(serial);
            UIManager.Add(split);
            // ClassicUO GameActions.PickUp calls AttemptDragControl(gump, true) after Add.
            UIManager.AttemptDragControl(split, true);
            return;
        }
        UOLoginNet.Lift(serial);
    }

    Binary_TileData.ItemData[] TargetTiles() {
        if (_targetTiles != null || _targetTilesMiss) return _targetTiles;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        _targetTilesMiss = true;
        try {
            var path = Path.Combine(root, "tiledata.mul");
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var r = new BinaryReader(fs);
            _targetTiles = new Binary_TileData(r).ItemDatas;
        }
        catch { _targetTiles = null; }
        return _targetTiles;
    }

    public override bool OnKeyUp(int key, int mod) {
        if (key == 160 || key == 161) _kRun = false;
        if (CurrentLoginStep == LoginSteps.InWorld && HoldWalk(key, mod, false)) return true;
        if (CurrentLoginStep == LoginSteps.InWorld && key == 9 && !UOSettings.GetBool("DisableTabBtn", false)) {
            if (UOSettings.GetBool("HoldDownKeyTab", true)) {
                if (_requestedWarMode) {
                    UOLoginNet.Send(OutgoingPackets.Send_ChangeWarMode(false));
                    _requestedWarMode = false;
                }
            }
            else {
                GameController.RequestWarMode(!UOLoginNet.InWarMode);
                UOLoginNet.ToggleWar();
            }
            return true;
        }
        return UIManager.OnKeyUp(key, mod) || base.OnKeyUp(key, mod);
    }

    public override void OnTextInput(string text) {
        UIManager.OnTextInput(text);
        base.OnTextInput(text);
    }

    /// <summary>
    /// Stores the account from LoginGump. Does not open a socket.
    /// </summary>
    internal void RememberLogin(string account, string password, bool autoLogin) {
        Account = account;
        Password = password;
        _autoLogin = autoLogin;
    }

    /// <summary>ClassicUO CreateCharacter walks Characters and uses the first empty slot.</summary>
    internal int CreateSlot() {
        var characters = Characters;
        if (characters == null) return 0;
        for (var i = 0; i < characters.Length; i++)
            if (string.IsNullOrEmpty(characters[i])) return i;
        return characters.Length;
    }

    /// <summary>
    /// Appends a character name. Ignores null or whitespace. Does not send a packet.
    /// </summary>
    internal void AddCharacter(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;
        Characters = [..(Characters ?? []), name];
    }

    CityInfo[] ReadCities() {
        var rows = UOLoginNet.CopyCities();
        var cities = new CityInfo[rows.Length];
        string[] descriptions = null;
        var isNew = (UltimaOnline.Current?.Version ?? default) >= ClientVersion.CV_70130;
        if (!isNew) descriptions = ReadCityTextFile(rows.Length);
        for (var i = 0; i < rows.Length; i++) {
            var row = rows[i];
            var description = row.IsNewCity ? row.Description : descriptions != null ? descriptions[i] : string.Empty;
            cities[i] = new CityInfo(row.Index, row.City, row.Building, description, row.X, row.Y, row.Z, row.Map, row.IsNewCity);
        }
        return cities;
    }

    string[] ReadCityTextFile(int count) {
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return null;
        string path = Path.Combine(root, "citytext.enu");

        if (!File.Exists(path)) {
            return null;
        }

        string[] descr = new string[count];

        // TODO: stackalloc ?
        byte[] data = new byte[4];

        StringBuilder name = new StringBuilder();
        StringBuilder text = new StringBuilder();

        using (FileStream stream = File.OpenRead(path)) {
            int cityIndex = 0;

            while (stream.Position < stream.Length) {
                int r = stream.Read(data, 0, 4);

                if (r == -1) {
                    break;
                }

                string dataText = Encoding.UTF8.GetString(data, 0, 4);

                if (dataText == "END\0") {
                    name.Clear();

                    while (stream.Position < stream.Length) {
                        char b = (char)stream.ReadByte();

                        if (b == '<') {
                            stream.Position -= 1;

                            break;
                        }

                        name.Append(b);
                    }

                    text.Clear();

                    while (stream.Position < stream.Length) {
                        char b;

                        while ((b = (char)stream.ReadByte()) != '\0') {
                            text.Append(b);
                        }

                        if (text.Length != 0) {
                            string t = text + "\n\n";
                            text.Clear();

                            text.Append(t);
                        }

                        long pos = stream.Position;
                        byte end = (byte)stream.ReadByte();
                        stream.Position = pos;

                        if (end == 0x2E) {
                            break;
                        }

                        int r1 = stream.Read(data, 0, 4);
                        stream.Position = pos;

                        if (r1 == -1) {
                            break;
                        }

                        string dataText1 = Encoding.UTF8.GetString(data, 0, 4);

                        if (dataText1 == "END\0") {
                            break;
                        }
                    }

                    if (descr.Length <= cityIndex) {
                        break;
                    }

                    descr[cityIndex++] = text.ToString();
                }
                else {
                    stream.Position -= 3;
                }
            }
        }

        return descr;
    }

    /// <summary>ClassicUO GameScene.Unload. LoginScene.Load then runs again. Empty title, plugins, and cave texture cleanup stay out.</summary>
    void LeaveWorld() {
        CurrentLoginStep = LoginSteps.Main;
        _rightWalk = false;
        _continueRun = false;
        _hasGoal = false;
        _followGoal = false;
        _kUp = _kDown = _kLeft = _kRight = _kRun = false;
        _macroWalkHeld = false;
        _windowName = null;
        _pad = null;
        _path.Stop();
        _world.Items.Clear();
        _world.Mobiles.Clear();
        _world.TargetManager.Reset();
        _world.Macros.Save();
        GumpLayout.Save(_world);
        _world.Macros.Clear();
        CombatBookGump.ResetAbilities();
        _world.InfoBars.Save();
        _world.SkillsGroupManager.Save();
        _world.CommandManager.UnRegisterAll();
        _world.ChatManager.Clear();
        ChatGump.ClearSession();
        _world.DelayedObjectClickManager.Clear();
        _world.ClearSession();
        GameController.StopAudio();
        // ClassicUO GameScene.Unload stops the song. LoginScene.Load then plays the login song again.
        GameController.StopHostMusic();
        GameController.AllowLoginMusic();
        // ClassicUO GameScene.Unload stores IsWindowMaximized, then calls SetWindowBorderless(false).
        GameController.SaveHostMaximized();
        GameController.ClearHostBorderless();
        // ClassicUO LoginScene.Load runs again after logout.
        GameController.SetAllowUserResizing(false);
        GameController.RestoreHostWindowIfMaximized();
        UIManager.Clear();
        UIManager.Add(new LoginBackground(_world));
        UIManager.Add(_currentGump = new LoginGump(_world, this));
        _lastLoginStep = LoginSteps.Main;
        _useItems?.Clear();
        _useItems = null;
    }

    // Main is LoginGump.
    Gump GumpForStep() {
        switch (CurrentLoginStep) {
            case LoginSteps.Connecting:
            case LoginSteps.VerifyingAccount:
            case LoginSteps.LoginInToServer:
            case LoginSteps.EnteringBritania:
            case LoginSteps.PopUpMessage:
            case LoginSteps.CharacterCreationDone:
                GameCursor.IsLoading = CurrentLoginStep != LoginSteps.PopUpMessage;
                break;
        }
        return CurrentLoginStep == LoginSteps.Main
            ? new LoginGump(_world, this)
            : LoginStepGumps.Create(CurrentLoginStep, _world, this);
    }
}

/// <summary>
/// ClassicUO city row parsed from the character-list packet.
/// </summary>
public class CityInfo {
    public CityInfo(int index, string city, string building, string description, ushort x, ushort y, sbyte z, uint map, bool isNew) {
        Index = index;
        City = city;
        Building = building;
        Description = description;
        X = x;
        Y = y;
        Z = z;
        Map = map;
        IsNewCity = isNew;
    }

    public readonly string Building;
    public readonly string City;
    public readonly string Description;
    public readonly int Index;
    public readonly bool IsNewCity;
    public readonly uint Map;
    public readonly ushort X, Y;
    public readonly sbyte Z;
}
