// SPDX-License-Identifier: BSD-2-Clause

using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>ClassicUO UILayer.</summary>
public enum UILayer { Over, Default, Under }

/// <summary>ClassicUO ClickPriority.</summary>
public enum ClickPriority { High, Default, Low }

/// <summary>
/// Gump index size. False only when the archive is loaded and the graphic has no size.
/// True with 0,0 when the archive is not loaded, so the control is kept.
/// </summary>
public static class GumpMetrics {
    public static bool TrySize(ushort graphic, out int width, out int height) {
        width = height = 0;
        var assets = UltimaOnline.Current?.Assets;
        if (assets == null) return true;
        return assets.TryGumpSize(graphic, out width, out height);
    }
}

/// <summary>
/// ClassicUO Control, without a batcher. Draw walks children and does not upload pixels.
/// </summary>
public abstract class Control {
    Control _parent;
    bool _acceptKeyboardInput;

    protected Control() {
        Children = [];
        IsEnabled = true;
        IsVisible = true;
        CanCloseWithRightClick = true;
        Alpha = 1;
    }

    public uint ServerSerial { get; set; }
    public uint LocalSerial { get; set; }
    public int Page { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool IsDisposed { get; private set; }
    public bool IsVisible { get; set; }
    public bool IsEnabled { get; set; }
    public bool IsFocused { get; set; }
    public bool CanMove { get; set; }
    /// <summary>ClassicUO Control.IsModal. UIManager skips every other gump while a modal gump is open.</summary>
    public bool IsModal { get; set; }
    /// <summary>ClassicUO Control.ModalClickOutsideAreaClosesThisControl.</summary>
    public bool ModalClickOutsideAreaClosesThisControl { get; set; }
    public bool CanCloseWithRightClick { get; set; }
    public bool CanCloseWithEsc { get; set; }
    public float Alpha { get; set; }
    public bool WantUpdateSize { get; set; } = true;
    public int TooltipMaxLength { get; private set; }
    public UILayer LayerOrder { get; set; } = UILayer.Default;
    public virtual ClickPriority Priority { get; set; } = ClickPriority.Default;
    public List<Control> Children { get; }
    public bool HasKeyboardFocus => UIManager.KeyboardFocusControl == this;
    public object Tooltip { get; private set; }
    public bool HasTooltip => Tooltip != null;

    public virtual bool AcceptKeyboardInput {
        get => IsEnabled && !IsDisposed && IsVisible && _acceptKeyboardInput;
        set => _acceptKeyboardInput = value;
    }

    public virtual bool AcceptMouseInput { get; set; }

    /// <summary>ClassicUO Control.Contains. Local coordinates. Default is the control is not disposed.</summary>
    public virtual bool Contains(int x, int y) => !IsDisposed;

    public Control Parent {
        get => _parent;
        internal set {
            if (value == null) _parent?.Children.Remove(this);
            else {
                _parent?.Children.Remove(this);
                value.Children.Add(this);
            }
            _parent = value;
        }
    }

    public virtual T Add<T>(T c, int page = 0) where T : Control {
        c.Page = page;
        c.Parent = this;
        OnChildAdded();
        return c;
    }

    public virtual void Update() {
        if (IsDisposed || Children.Count == 0) return;
        int w = 0, h = 0;
        for (var i = 0; i < Children.Count; i++) {
            var c = Children[i];
            if (c.IsDisposed) {
                OnChildRemoved();
                Children.RemoveAt(i--);
                continue;
            }
            c.Update();
            if (WantUpdateSize && (c.Page == 0 || c.Page == ActivePage) && c.IsVisible) {
                if (w < c.X + c.Width) w = c.X + c.Width;
                if (h < c.Y + c.Height) h = c.Y + c.Height;
            }
        }
        if (WantUpdateSize && IsVisible) {
            if (w != Width) Width = w;
            if (h != Height) Height = h;
            WantUpdateSize = false;
        }
    }

    public int ActivePage { get; set; }

    /// <summary>Walks children. No pixels: this project does not reference MonoGame.</summary>
    public virtual bool Draw(int x, int y) {
        if (IsDisposed || !IsVisible) return false;
        foreach (var c in Children)
            if ((c.Page == 0 || c.Page == ActivePage) && c.IsVisible)
                c.Draw(c.X + x, c.Y + y);
        return true;
    }

    public void BringOnTop() => UIManager.MakeTopMostGump(this);

    /// <summary>ClassicUO Gump.SetInScreen. ClientBounds is the window. This client has no Camera, so the backbuffer is ClientBounds.</summary>
    public void SetInScreen() {
        var s = Mouse.Current;
        var bw = s.BufW > 0 ? s.BufW : 640;
        var bh = s.BufH > 0 ? s.BufH : 480;
        if (X < bw && Y < bh && X + Width > 0 && Y + Height > 0) return;
        X = 0;
        Y = 0;
    }

    public void SetTooltip(string text, int maxWidth = 0) {
        ClearTooltip();
        if (!string.IsNullOrEmpty(text)) {
            Tooltip = text;
            TooltipMaxLength = maxWidth;
        }
    }

    public void SetTooltip(uint entity) {
        ClearTooltip();
        Tooltip = entity;
    }

    public void ClearTooltip() {
        Tooltip = null;
    }

    public void SetKeyboardFocus() {
        if (AcceptKeyboardInput && !HasKeyboardFocus)
            UIManager.KeyboardFocusControl = this;
    }

    public virtual void OnFocusEnter() => IsFocused = true;
    public virtual void OnFocusLost() => IsFocused = false;
    public virtual void OnButtonClick(int buttonID) => Parent?.OnButtonClick(buttonID);
    public virtual void OnMouseClick(int x, int y) { }
    public virtual void OnMouseDown(int x, int y, int button) { }
    public virtual void OnMouseUp(int x, int y, int button) { }
    /// <summary>ClassicUO Control.OnMouseEnter. Coordinates stay screen, the same as OnMouseDown.</summary>
    public virtual void OnMouseEnter(int x, int y) { }
    /// <summary>ClassicUO Control.OnMouseExit. Coordinates stay screen, the same as OnMouseDown.</summary>
    public virtual void OnMouseExit(int x, int y) { }
    /// <summary>ClassicUO Control.RootParent. Null when this control has no parent.</summary>
    public Control RootParent {
        get {
            if (Parent == null) return null;
            var p = Parent;
            while (p.Parent != null) p = p.Parent;
            return p;
        }
    }
    /// <summary>ClassicUO Control.OnMouseDoubleClick bubbles to the parent.</summary>
    public virtual bool OnMouseDoubleClick(int x, int y, int button) => Parent?.OnMouseDoubleClick(x, y, button) ?? false;
    public virtual void OnMouseWheel(bool up) => Parent?.OnMouseWheel(up);
    public virtual bool OnKeyUp(int key, int mod) => Parent?.OnKeyUp(key, mod) ?? false;
    public virtual void OnKeyboardReturn(int textID, string text) => Parent?.OnKeyboardReturn(textID, text);
    protected virtual void OnChildAdded() { }
    protected virtual void OnChildRemoved() { }

    public virtual void Dispose() {
        if (IsDisposed) return;
        foreach (var c in Children) c.Dispose();
        Children.Clear();
        IsDisposed = true;
    }
}
