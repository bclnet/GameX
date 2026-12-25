// SPDX-License-Identifier: BSD-2-Clause

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO TextContainerGump. ClassicUO passes a TextObject and sets its Time to Ticks + 4000.
/// TextObject is not a public type here. AddText stores the line on TextRenderer.
/// DrawTextLines paints the lines after the gump art. DrawText takes no alpha.
/// </summary>
public abstract class TextContainerGump : Gump {
    protected TextContainerGump(World world, uint local, uint server) : base(world, local, server) {
        TextRenderer = new GameX.EA.UO.TextRenderer(World);
    }

    public TextRenderer TextRenderer { get; }

    public void AddText(string text, ushort hue, int x, int y, bool owned = false, byte font = 1) {
        if (text == null) return;
        TextRenderer.AddMessage(text, hue, x, y, Time.Ticks + 4000, owned, font);
    }

    public override void Update() {
        base.Update();
        TextRenderer.Update();
    }

    public override void Dispose() {
        // ClassicUO unlinks the renderer node. TextRenderer has no UnlinkD. Clear drops the lines.
        TextRenderer.Clear();
        base.Dispose();
    }

    public override bool Draw(int x, int y) => base.Draw(x, y);

    /// <summary>ClassicUO TextContainerGump draws the lines after the gump. Call this after the art.</summary>
    protected void DrawTextLines(int x, int y) {
        TextRenderer.ProcessWorldText(true);
        TextRenderer.Draw(x, y, 0f, true);
    }
}
