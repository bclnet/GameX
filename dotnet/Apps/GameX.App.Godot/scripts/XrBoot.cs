using Godot;

/// <summary>
/// OpenXR is off in project settings so the engine starts flat. This tries OpenXR at runtime.
/// A headset uses the camera quad. No headset shows the UO SubViewport as a 2D window.
/// </summary>
public partial class XrBoot : Node3D {
    SubViewport _vp;
    SubViewportContainer _flat;
    MeshInstance3D _screen;
    Camera3D _cam;
    XRController3D _right;
    bool _xr;
    bool _xrClick;
    Vector2 _half = new(0.8f, 0.6f);

    public override void _Ready() {
        _cam = GetNodeOrNull<Camera3D>("XROrigin3D/XRCamera3D");
        _screen = GetNodeOrNull<MeshInstance3D>("XROrigin3D/XRCamera3D/Screen");
        _flat = GetNodeOrNull<SubViewportContainer>("CanvasLayer/FlatView");
        _vp = GetNodeOrNull<SubViewport>("CanvasLayer/FlatView/SubViewport");
        _right = GetNodeOrNull<XRController3D>("XROrigin3D/RightController");
        if (_screen?.Mesh is QuadMesh quad) _half = quad.Size * 0.5f;
        _xr = TryOpenXr();
        GetViewport().UseXR = _xr;
        if (_flat != null) _flat.Visible = !_xr;
        if (_cam != null) {
            _cam.Current = true;
            if (!_xr) _cam.Position = new Vector3(0, 1.65f, 0);
        }
        GD.Print(_xr ? "[App] OpenXR initialized." : "[App] OpenXR not started; flat window.");
        BindScreen();
    }

    static bool TryOpenXr() {
        var xr = XRServer.FindInterface("OpenXR");
        if (xr == null) return false;
        try {
            return xr.IsInitialized() || xr.Initialize();
        }
        catch {
            return false;
        }
    }

    void BindScreen() {
        if (_screen == null || _vp == null) return;
        _screen.SetSurfaceOverrideMaterial(0, new StandardMaterial3D {
            AlbedoTexture = _vp.GetTexture(),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
        });
    }

    public override void _Process(double delta) {
        if (!_xr || _vp == null || _right == null) return;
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
