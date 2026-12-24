// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO PartyInviteGump. Accept sends Send_PartyAccept. Decline sends Send_PartyDecline.
/// The name is NameOf. NiceButton clicks reach OnButtonClick.
/// </summary>
public sealed class PartyInviteGump : Gump {
    const int AcceptId = 1;
    const int DeclineId = 2;
    bool _sent;

    public PartyInviteGump(World world, uint inviter) : base(world, inviter, inviter) {
        CanCloseWithRightClick = true;
        var name = UOLoginNet.NameOf(inviter);
        if (string.IsNullOrEmpty(name)) name = "No Name";
        var caption = new Label(name + " has invited you to join a party.", true, 15, 1) { X = 10, Y = 15 };
        var extra = name.Length < 10 ? 0 : name.Length * 5;
        var width = 270 + extra;
        if (caption.Width + 24 > width) width = caption.Width + 24;
        WorldGump.ViewCenter(out var cx, out _);
        X = cx - 125;
        Y = 150;
        Add(new AlphaBlendControl(0.8f) { X = 0, Y = 0, Width = width, Height = 80 });
        Add(caption);
        Add(new NiceButton(width - 106, 55, 45, 25, ButtonAction.Activate, "Decline") { ButtonParameter = DeclineId, IsSelectable = false });
        Add(new NiceButton(width - 46, 55, 45, 25, ButtonAction.Activate, "Accept") { ButtonParameter = AcceptId, IsSelectable = false });
    }

    public override void OnButtonClick(int buttonID) {
        if (buttonID == AcceptId) Reply(true);
        else if (buttonID == DeclineId) Reply(false);
    }

    void Reply(bool accept) {
        if (_sent || IsDisposed) return;
        _sent = true;
        if (UOParty.Inviter != 0 && UOParty.Leader == 0) {
            if (accept) {
                UOLoginNet.Send(OutgoingPackets.Send_PartyAccept(UOParty.Inviter));
                UOParty.Leader = UOParty.Inviter;
                UOParty.Inviter = 0;
            }
            else {
                UOLoginNet.Send(OutgoingPackets.Send_PartyDecline(UOParty.Inviter));
                UOParty.Inviter = 0;
            }
        }
        Dispose();
    }
}
