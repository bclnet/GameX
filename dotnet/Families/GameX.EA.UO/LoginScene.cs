// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using OpenX.Client;
using System.Collections.Generic;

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
    bool _useObjectHandles;
    bool _partyHealCursor;
    bool _kUp, _kDown, _kLeft, _kRight, _kRun;
    byte? _pad;
    int _goalX, _goalY;
    int _stuckX, _stuckY, _stuckPx, _stuckPy, _stuckAt;

    public LoginScene(World world) {
        _world = world;
        _path = new Pathfinder(world);
    }

    public World World => _world;
    public Gump CurrentGump => _currentGump;
    public bool Reconnect { get; set; }
    public LoginSteps CurrentLoginStep { get; set; } = LoginSteps.Main;
    public CityInfo[] Cities { get; set; }
    public string[] Servers { get; private set; }
    public string[] Characters { get; private set; }
    public string PopupMessage { get; set; }
    public byte ServerIndex { get; private set; }
    public string ServerName { get; internal set; }
    public static string Account { get; internal set; }
    public string Password { get; private set; }
    public bool CanAutologin => _autoLogin || Reconnect;
    public (int min, int max) LoginDelay { get; private set; }

    public override void Load() {
        base.Load();
        // Login music and SetWindowSize(640, 480) stay on the host. This project has no MonoGame device.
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
                UOLoginNet.Begin(uo.Host, uo.Port, Account, Password, uo.Version, uo.VersionText, uo.Plain);
            }
        }
    }

    public override void Unload() {
        if (IsDestroyed) return;
        UIManager.Clear();
        _currentGump = null;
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
                    CurrentLoginStep = LoginSteps.CharacterSelection;
                    if (CanAutologin) {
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
                    PopupMessage = message;
                    CurrentLoginStep = LoginSteps.PopUpMessage;
                    break;
                case UOLoginPhase.RelayInProgress:
                    CurrentLoginStep = LoginSteps.LoginInToServer;
                    break;
                case UOLoginPhase.WorldEntered:
                    CurrentLoginStep = LoginSteps.InWorld;
                    _world.Macros.Clear();
                    _world.Macros.Load();
                    _world.InfoBars.Load();
                    _world.SkillsGroupManager.Load();
                    _world.CommandManager.Initialize();
                    break;
                case UOLoginPhase.LoggedOut:
                    // Main does not autologin. Do not call Load or Begin.
                    CurrentLoginStep = LoginSteps.Main;
                    _rightWalk = false;
                    _continueRun = false;
                    _hasGoal = false;
                    _kUp = _kDown = _kLeft = _kRight = _kRun = false;
                    _pad = null;
                    _path.Stop();
                    _world.Items.Clear();
                    _world.Mobiles.Clear();
                    _world.TargetManager.Reset();
                    _world.Macros.Save();
                    _world.Macros.Clear();
                    _world.InfoBars.Save();
                    _world.SkillsGroupManager.Save();
                    _world.CommandManager.UnRegisterAll();
                    _world.ChatManager.Clear();
                    _world.DelayedObjectClickManager.Clear();
                    _world.ClearSession();
                    GameController.StopAudio();
                    UIManager.Clear();
                    UIManager.Add(new LoginBackground(_world));
                    UIManager.Add(_currentGump = new LoginGump(_world, this));
                    _lastLoginStep = LoginSteps.Main;
                    _useItems?.Clear();
                    _useItems = null;
                    break;
            }
        }
        if (_lastLoginStep != CurrentLoginStep) {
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
        }
        UIManager.Update();
        if (CurrentLoginStep == LoginSteps.InWorld) PropTip.Poll(_world);
        DriveMouse();
        DriveKeys();
        if (CurrentLoginStep == LoginSteps.InWorld) {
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
            UOLoginNet.WalkResetHook = _walker.Reset;
            PacketWindows.Poll();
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
            _world.Macros.Update();
            _world.DelayedObjectClickManager.Update();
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
            _walker.IsDead = UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
            while (PacketHandlers.TakeLoginDelay(out var delay)) {
                LoginDelay = (delay.Low, delay.High);
            }
            while (PacketHandlers.TakeMultiPlacement(out var multi)) {
                _world.TargetManager.SetTargetingMulti(multi.Target, multi.Multi, multi.XOff, multi.YOff, multi.ZOff, multi.Hue);
            }
        }
        _world.Update();
        if (CurrentLoginStep == LoginSteps.InWorld && UOLoginNet.TakeLoginComplete()) {
            _useItems = new UseItemQueue(_world);
            if (UOLoginNet.PlayerSerial != 0) _useItems.Add(UOLoginNet.PlayerSerial);
        }
        if (CurrentLoginStep == LoginSteps.InWorld) {
            var hidden = PlayerHidden();
            if (_useItems != null && World.CorpseOpenBlocked(hidden)) _useItems.ClearCorpses();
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
                    _walker.TurnToEnemy(enemy.X, enemy.Y);
                }
            }
        }
    }

    /// <summary>
    /// ClassicUO holds arrow flags and calls Walk every update. Up is screen-up (direction 7).
    /// Numpad stays cardinal: 8 is north. Shift sets the run bit. The right button wins.
    /// </summary>
    void DriveKeys() {
        if (CurrentLoginStep != LoginSteps.InWorld) {
            _kUp = _kDown = _kLeft = _kRight = _kRun = false;
            _pad = null;
            return;
        }
        if (Mouse.RButtonPressed || _continueRun) return;
        if (!ArrowDir(out var dir)) {
            if (_pad is not byte pad) return;
            dir = pad;
        }
        _hasGoal = false;
        _path.Stop();
        if (_kRun) dir |= 0x80;
        IssueWalk(dir);
    }

    bool PlayerHidden() {
        if (_world.Mobiles.TryGetValue(UOLoginNet.PlayerSerial, out var self) && self is Mobile me)
            return (me.Flags & 0x80) != 0;
        return false;
    }

    void IssueWalk(byte dir) {
        _walker.X = (ushort)UOLoginNet.PlayerX;
        _walker.Y = (ushort)UOLoginNet.PlayerY;
        _walker.Z = (sbyte)UOLoginNet.PlayerZ;
        _walker.Direction = (Direction)(UOLoginNet.PlayerDirection & 7);
        _walker.ServerDirection = _walker.Direction;
        _walker.IsMounted = UOLoginNet.PlayerMounted();
        _walker.IsHidden = PlayerHidden();
        _walker.IsDead = UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
        _walker.FastRotation = UOSettings.GetBool("FastRotation", false);
        _walker.Stamina = 100;
        _walker.Walk((Direction)(dir & 7), (dir & 0x80) != 0);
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
        if (key == 1073741906) _kUp = down;
        else if (key == 1073741904) _kLeft = down;
        else if (key == 1073741905) _kDown = down;
        else if (key == 1073741903) _kRight = down;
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
            _path.Stop();
            return;
        }
        if (Mouse.RButtonPressed) {
            _world.StopFollowing();
            if (_rightWalk || _continueRun) {
                _hasGoal = false;
                _path.Stop();
                WalkFacing();
            }
            return;
        }
        _rightWalk = false;
        if (_continueRun) {
            _hasGoal = false;
            _path.Stop();
            WalkFacing();
            return;
        }
        var px = UOLoginNet.PlayerX;
        var py = UOLoginNet.PlayerY;
        if (!_hasGoal && _world.Following && !Mouse.RButtonPressed && !_continueRun) {
            if (!_world.Mobiles.TryGetValue(_world.FollowTarget, out var raw) || raw is not Mobile follow)
                _world.StopFollowing();
            else {
                var dx = follow.X - px;
                var dy = follow.Y - py;
                if (dx < 0) dx = -dx;
                if (dy < 0) dy = -dy;
                var dist = dx > dy ? dx : dy;
                if (dist > UOLoginNet.ViewRange) _world.StopFollowing();
                else if (dist > 3) {
                    _goalX = follow.X;
                    _goalY = follow.Y;
                    _hasGoal = _path.Build(follow.X, follow.Y, follow.Z);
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
            _path.Stop();
            return;
        }
        if (_path.Issue(out var step)) IssueWalk(step);
        else if (!_path.Active) _hasGoal = false;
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
        var over = UIManager.MouseOverControl;
        return over == null || over is WorldGump || over is UseLabel;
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
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Right) {
            _continueRun = false;
            if (OverWorld()) _rightWalk = true;
        }
        return UIManager.OnMouseDown(button, x, y) || base.OnMouseDown(button, x, y);
    }

    public override bool OnMouseUp(int button, int x, int y) {
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Right && _boatIsMoving) {
            _boatIsMoving = false;
            _world.BoatMovingManager.MoveRequest((Direction)(UOLoginNet.PlayerDirection & 7), 0);
        }
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left && Mouse.RButtonPressed && _rightWalk)
            _continueRun = true;
        var over = UIManager.MouseOverControl;
        var ui = UIManager.OnMouseUp(button, x, y);
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left) {
            WorldGump.GroundTile(x, y, out var wx, out var wy, out var wz);
            if (_world.TargetManager.IsTargeting && WorldPick.TryActor(_world, x, y, out var clientTarget)) {
                var state = _world.TargetManager.TargetingState;
                if (state == CursorTarget.HueCommandTarget) {
                    _world.CommandManager.OnHueTarget(clientTarget);
                    return true;
                }
                if (state == CursorTarget.SetTargetClientSide) {
                    object obj = null;
                    if (_world.Mobiles.TryGetValue(clientTarget, out var mob)) obj = mob;
                    else if (_world.Items.TryGetValue(clientTarget, out var it)) obj = it;
                    if (obj is Mobile mobile)
                        _world.TargetManager.Target(mobile.Serial, mobile.Body, mobile.X, mobile.Y, (sbyte)mobile.Z);
                    else if (obj is Item item)
                        _world.TargetManager.Target(item.Serial, item.Graphic, item.X, item.Y, (sbyte)item.Z);
                    if (obj != null) UIManager.Add(new InspectorGump(_world, obj));
                    return true;
                }
            }
            if (UOLoginNet.HasTarget) {
                if (WorldPick.TryActor(_world, x, y, out var serial)) UOLoginNet.TargetSerial(serial);
                else UOLoginNet.TargetGround(wx, wy, wz);
                return true;
            }
            if (UOLoginNet.Holding) {
                var drop = WorldPick.TryActor(_world, x, y, out var onto) ? onto : 0xFFFFFFFFu;
                UOLoginNet.DropHeld(wx, wy, wz, drop);
                return true;
            }
            if (!ui && (over is WorldGump || over == null)) {
                _continueRun = false;
                if (WorldPick.TryActor(_world, x, y, out var picked)) {
                    _hasGoal = false;
                    _path.Stop();
                    if (GameController.Alt && picked != UOLoginNet.PlayerSerial && UOLoginNet.IsMobile(picked))
                        _world.StartFollowing(picked);
                    else {
                        _world.StopFollowing();
                        if (!_world.DelayedObjectClickManager.IsEnabled)
                            _world.DelayedObjectClickManager.Set(picked, Mouse.Position.X, Mouse.Position.Y, Time.Ticks + Mouse.MOUSE_DELAY_DOUBLE_CLICK);
                    }
                }
                else {
                    _world.StopFollowing();
                    _goalX = wx;
                    _goalY = wy;
                    _hasGoal = _path.Build(wx, wy, wz);
                }
                return true;
            }
        }
        if (ui) return true;
        return base.OnMouseUp(button, x, y);
    }

    public override bool OnMouseDoubleClick(int button, int x, int y) {
        if (UIManager.OnMouseDoubleClick(button, x, y)) return true;
        if (CurrentLoginStep == LoginSteps.InWorld && button == (int)MouseButtonType.Left
            && WorldPick.TryActor(_world, x, y, out var serial)) {
            _hasGoal = false;
            _path.Stop();
            if (serial != UOLoginNet.PlayerSerial && UOLoginNet.IsMobile(serial) && UOLoginNet.InWarMode)
                UOLoginNet.Attack(serial);
            else UOLoginNet.Use(serial);
            return true;
        }
        return base.OnMouseDoubleClick(button, x, y);
    }

    public override bool OnKeyDown(int key, int mod) {
        if (CurrentLoginStep == LoginSteps.InWorld && HoldWalk(key, mod, true)) return true;
        if (CurrentLoginStep == LoginSteps.InWorld) {
            if (key == 9) {
                UOLoginNet.ToggleWar();
                return true;
            }
            if (key == 27) {
                if (UOLoginNet.HasTarget) {
                    UOLoginNet.CancelTarget();
                    return true;
                }
                if (UOLoginNet.HasPrompt) {
                    UOLoginNet.ReplyPrompt("", true);
                    return true;
                }
            }
            if (TryWorldKey(key, mod)) return true;
        }
        return UIManager.OnKeyDown(key, mod) || base.OnKeyDown(key, mod);
    }

    /// <summary>
    /// ClassicUO CreateDefaultMacros. Alt is SDL_KMOD_ALT (0x0300). Shift and Ctrl stay up.
    /// Ctrl is 0x00C0 with Alt and Shift up: Ctrl+B bow, Ctrl+S salute. Alt+O opens settings.
    /// UoKeys.Map leaves letters as XNA Keys, which are uppercase ASCII, not SDLK.
    /// Paperdoll and backpack call Use. Journal and the radar map are the gumps TopBar opens.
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
                if (player != 0) UOLoginNet.Use(player);
                return true;
            case 73: // Keys.I, GameActions.OpenBackpack
                var pack = UOLoginNet.PlayerBackpack;
                if (pack != 0) UOLoginNet.Use(pack);
                return true;
            case 74: // Keys.J, GameActions.OpenJournal
                if (UIManager.GetGump<JournalGump>() == null) UIManager.Add(new JournalGump(_world));
                return true;
            case 82: // Keys.R, GameActions.OpenMiniMap
                if (UIManager.GetGump<MiniMapGump>() == null) UIManager.Add(new MiniMapGump(_world));
                return true;
            case 79: // Keys.O, ClassicUO OpenSettings, SDL 111, alt, shift and ctrl up
                if (UIManager.GetGump<OptionsGump>() == null) UIManager.Add(new OptionsGump(_world));
                return true;
            default:
                return false;
        }
    }

    public override bool OnKeyUp(int key, int mod) {
        if (key == 160 || key == 161) _kRun = false;
        if (CurrentLoginStep == LoginSteps.InWorld && HoldWalk(key, mod, false)) return true;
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

    /// <summary>
    /// Appends a character name. Ignores null or whitespace. Does not send a packet.
    /// </summary>
    internal void AddCharacter(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;
        Characters = [..(Characters ?? []), name];
    }

    // Main is LoginGump.
    Gump GumpForStep() => CurrentLoginStep == LoginSteps.Main
        ? new LoginGump(_world, this)
        : LoginStepGumps.Create(CurrentLoginStep, _world, this);
}

/// <summary>
/// ClassicUO city row parsed from the character-list packet. No socket reader yet.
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
