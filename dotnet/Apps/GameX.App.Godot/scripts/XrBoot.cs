using Godot;
using TelemetryLib;

/// <summary>
/// OpenXR stays off on desktop so the engine starts flat. Android/Quest enable it in project.godot
/// so the export includes the OpenXR plugin and the Oculus VR intent. This still tries OpenXR at runtime.
/// A headset uses a world-fixed pane snapped once in front of the HMD.
/// Left-controller menu_button (≡, same as MedSchoolX) toggles the log. ` or M on desktop.
/// </summary>
public partial class XrBoot : Node3D {
    SubViewport _vp;
    SubViewportContainer _flat;
    MeshInstance3D _screen;
    Camera3D _cam;
    XRController3D _left;
    XRController3D _right;
    CanvasLayer _hud;
    bool _xr;
    bool _xrClick;
    bool _menuHeld;
    bool _placed;
    int _bindTries;
    Vector2 _half = new(0.6f, 0.55f);

    public override void _Ready() {
        _cam = GetNodeOrNull<Camera3D>("XROrigin3D/XRCamera3D");
        _screen = GetNodeOrNull<MeshInstance3D>("XROrigin3D/Screen");
        _hud = GetNodeOrNull<CanvasLayer>("CanvasLayer");
        _flat = GetNodeOrNull<SubViewportContainer>("CanvasLayer/FlatView");
        _vp = GetNodeOrNull<SubViewport>("CanvasLayer/FlatView/SubViewport");
        _left = GetNodeOrNull<XRController3D>("XROrigin3D/LeftController");
        _right = GetNodeOrNull<XRController3D>("XROrigin3D/RightController");
        if (_screen?.Mesh is QuadMesh quad) _half = quad.Size * 0.5f;
        AppLog.Attach();
        _xr = TryOpenXr();
        GetViewport().UseXR = _xr;
        if (_cam != null) {
            _cam.Current = true;
            if (!_xr) _cam.Position = new Vector3(0, 1.65f, 0);
        }
        SetupXrView();
        GD.Print(_xr ? "[App] OpenXR initialized." : "[App] OpenXR not started; flat window.");
        AppTelemetry.Start();
        AppTelemetry.Client?.SetPlace(_xr ? "xr" : "flat");
        AppTelemetry.Xr?.Invoke(new LogEvent(TelemetryLevel.Info, "openxr", _xr ? "initialized" : "not_started"));
        BindScreen();
        CallDeferred(nameof(BindScreen));
    }

    public override void _Notification(int what) {
        if (what == NotificationApplicationPaused) _ = AppTelemetry.Paused();
        if (what == NotificationWMCloseRequest) _ = AppTelemetry.Shutdown();
    }

    static bool TryOpenXr() {
        var xr = XRServer.FindInterface("OpenXR");
        if (xr == null) return false;
        try {
            if (!(xr.IsInitialized() || xr.Initialize())) return false;
            if (xr is OpenXRInterface oxr) {
                var sets = oxr.GetActionSets();
                GD.Print("[App] action sets: ", sets);
                oxr.SetActionSetActive("godot", true);
                if (sets is Godot.Collections.Array arr)
                    foreach (var s in arr) {
                        var n = s.AsString();
                        if (!string.IsNullOrEmpty(n)) oxr.SetActionSetActive(n, true);
                    }
                GD.Print("[App] action godot ", oxr.IsActionSetActive("godot"));
            }
            return true;
        }
        catch {
            return false;
        }
    }

    void SetupXrView() {
        if (!_xr) {
            if (_flat != null) _flat.Visible = true;
            return;
        }
        if (_vp != null && _vp.GetParent() != this) {
            _vp.GetParent().RemoveChild(_vp);
            AddChild(_vp);
            _vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        }
        if (_flat != null) _flat.Visible = false;
        if (_hud != null) _hud.Visible = false;
    }

    void BindScreen() {
        if (_screen == null) return;
        var mat = new StandardMaterial3D {
            AlbedoColor = new Color(0.18f, 0.2f, 0.26f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
        var tex = _vp?.GetTexture();
        if (tex != null) mat.AlbedoTexture = tex;
        _screen.SetSurfaceOverrideMaterial(0, mat);
    }

    public override void _Process(double delta) {
        if (_xr && _bindTries < 30) {
            _bindTries++;
            BindScreen();
            if (!_placed && _bindTries >= 8) PlacePane();
        }
        PollMenu();
        if (!_xr || _vp == null || _right == null || _screen == null) return;
        if (!TryHit(_right.GlobalPosition, -_right.GlobalTransform.Basis.Z, out var uv)) {
            if (_xrClick) PushClick(false, Vector2.Zero);
            _xrClick = false;
            return;
        }
        var pos = uv * _vp.Size;
        PushMouse(pos);
        var down = _right.IsButtonPressed("select") || _right.GetFloat("select") > 0.7f || _right.GetFloat("trigger") > 0.7f;
        if (down != _xrClick) {
            _xrClick = down;
            PushClick(down, pos);
        }
    }

    public override void _Input(InputEvent ev) {
        if (_vp == null) return;
        if (ev is InputEventKey k && k.Pressed && !k.Echo && k.Keycode is Key.Quoteleft) {
            TogglePane();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (!_xr) {
            if (ev is InputEventKey) _vp.PushInput(ev, true);
            return;
        }
        if (ev is InputEventMouseMotion or InputEventMouseButton) {
            if (_cam == null) return;
            var mouse = GetViewport().GetMousePosition();
            if (!TryHit(_cam.ProjectRayOrigin(mouse), _cam.ProjectRayNormal(mouse), out var uv)) return;
            if (ev.Duplicate() is not InputEventMouse next) return;
            next.Position = uv * _vp.Size;
            _vp.PushInput(next, true);
            GetViewport().SetInputAsHandled();
        }
    }

    void PlacePane() {
        if (_placed || _cam == null || _screen == null) return;
        var xf = _cam.GlobalTransform;
        var fwd = -xf.Basis.Z;
        fwd.Y = 0;
        if (fwd.LengthSquared() < 1e-4f) return;
        fwd = fwd.Normalized();
        var pos = xf.Origin + fwd * 0.65f + Vector3.Down * 0.12f;
        _screen.GlobalPosition = pos;
        _screen.LookAt(pos + fwd, Vector3.Up);
        _placed = true;
        GD.Print("[App] pane placed");
    }

    void PollMenu() {
        var down = MenuDown(_left);
        if (down && !_menuHeld) TogglePane();
        _menuHeld = down;
    }

    static bool MenuDown(XRController3D c) =>
        c != null && c.IsButtonPressed("menu_button");

    void TogglePane() {
        AppLog.Toggle();
        GD.Print(AppLog.Open ? "[App] log on" : "[App] log off");
    }

    void PushMouse(Vector2 pos) {
        _vp.WarpMouse(pos);
        var motion = new InputEventMouseMotion { Position = pos };
        Input.ParseInputEvent(motion);
        _vp.PushInput(motion, true);
    }

    void PushClick(bool down, Vector2 pos) {
        var click = new InputEventMouseButton {
            ButtonIndex = MouseButton.Left,
            Pressed = down,
            Position = pos,
        };
        Input.ParseInputEvent(click);
        _vp.PushInput(click, true);
    }

    bool TryHit(Vector3 from, Vector3 dir, out Vector2 uv) {
        uv = default;
        if (_screen == null || dir.LengthSquared() < 1e-8f) return false;
        var xf = _screen.GlobalTransform;
        var n = xf.Basis.Z;
        var denom = dir.Dot(n);
        if (Mathf.Abs(denom) < 1e-6f) return false;
        var t = (xf.Origin - from).Dot(n) / denom;
        if (t < 0) return false;
        var local = xf.AffineInverse() * (from + dir * t);
        if (Mathf.Abs(local.X) > _half.X || Mathf.Abs(local.Y) > _half.Y) return false;
        uv = new Vector2((local.X + _half.X) / (_half.X * 2f), 1f - (local.Y + _half.Y) / (_half.Y * 2f));
        return true;
    }
}
