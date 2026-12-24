// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO Gump. The 0xB1 reply lives on ServerGump. Dispose clears Opened when the item exists.
/// World.Items is a typed item list now.
/// </summary>
public class Gump : Control {
    public Gump(World world, uint local, uint server) {
        World = world;
        LocalSerial = local;
        ServerSerial = server;
        AcceptMouseInput = false;
        AcceptKeyboardInput = false;
    }

    public World World { get; }
    public bool InvalidateContents { get; set; }
    public bool IsFromServer { get; set; }

    public void RequestUpdateContents() => InvalidateContents = true;

    /// <summary>Right-click close. A server gump replies before it disposes.</summary>
    public virtual void CloseWithRightClick() {
        if (!CanCloseWithRightClick || IsDisposed) return;
        Dispose();
    }

    public override void Update() {
        if (InvalidateContents) {
            UpdateContents();
            InvalidateContents = false;
        }
        if (ActivePage == 0) ActivePage = 1;
        base.Update();
    }

    public override bool Draw(int x, int y) => IsVisible && base.Draw(x, y);

    public override void Dispose() {
        if (IsDisposed) return;
        if ((World.Items.ContainsKey(LocalSerial) || UOLoginNet.HasItem(LocalSerial)) && UOLoginNet.IsOpened(LocalSerial))
            UOLoginNet.ClearOpened(LocalSerial);
        base.Dispose();
    }

    protected virtual void UpdateContents() { }
}
