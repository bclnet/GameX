// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO RacialAbilitiesBookGump. Book 0x2B29, corners 0x08BB at 50,8 and 0x08BC at 321,8.
/// Two index pages, three names a side. Left names are 62,52 and right names are 225,52, then 15 pixels down.
/// Ability icons are pairs. Left is 62,40 with the name at 112,34. Right is 225,40 with the name at 275,34.
/// A passive line is at the name x, 64. The rule is 0x0835, 120 by 4, at the icon x, 88.
/// The icon base follows UOLoginNet.PlayerRace, the same split ClassicUO stores as Race.
/// Race 1, human, is 0x5DD0 through 0x5DD3, tooltip 1112198. Race 2, elf, is 0x5DD4 through 0x5DD9, tooltip 1112202.
/// Race 3, gargoyle, is 0x5DDA through 0x5DDE, tooltip 1112208. Any other race byte keeps icon 0 and tooltip 1112198, and the name is empty.
/// Page count is two plus half the ability count, so human and elf can turn onto an empty last page.
/// The first ability page is page 2, which is also the second index page, so that spread still draws INDEX.
/// A name click opens that ability page. A corner click steps. A corner double-click jumps to the first or last page.
/// Shift-click on an icon creates one RacialAbilityButton for that graphic, 20 pixels up and left of the mouse.
/// A second Shift-click shows that button. There is no drag that pulls a child out.
/// Double-click of 0x5DDA sends Send_ToggleGargoyleFlying when PlayerRace is 3. Other icons do not send.
/// Index names are labels. While the mouse is over a name its hue is 0x33, then the previous hue returns.
/// SetActivePage plays page-turn sound 0x0055 after the book is open. The first call, from the constructor, does not.
/// An ability icon sets its tooltip to ClilocText of that race's offset plus the ability index, max width 150. GameCursor draws that string while the mouse is over the icon.
/// </summary>
public sealed class RacialAbilitiesBookGump : Gump {
    readonly Corner _left, _right;
    readonly int _pages;
    readonly int _tooltipOffset;
    int _enqueuePage = -1;

    public RacialAbilitiesBookGump(World world, int x, int y) : base(world, 0, 0) {
        X = x;
        Y = y;
        CanMove = true;
        CanCloseWithRightClick = true;
        var names = NamesFor(UOLoginNet.PlayerRace, out var icon, out var tooltipOffset);
        _tooltipOffset = tooltipOffset;
        _pages = 2 + (names.Length >> 1);
        Add(new GumpPic(0, 0, 0x2B29, 0));
        _left = new Corner(this, 50, 8, 0x08BB, false);
        _right = new Corner(this, 321, 8, 0x08BC, true);
        if (!_left.IsDisposed) Add(_left);
        if (!_right.IsDisposed) Add(_right);
        BuildIndex(names);
        BuildAbilities(names, icon);
        SetActivePage(1);
    }

    public override void Update() {
        base.Update();
        if (IsDisposed) return;
        // ClassicUO waits MOUSE_DELAY_DOUBLE_CLICK after the index click.
        if (_enqueuePage >= 0 && Time.Ticks - Mouse.LastLeftButtonClickTime >= Mouse.MOUSE_DELAY_DOUBLE_CLICK) {
            SetActivePage(_enqueuePage);
            _enqueuePage = -1;
        }
    }

    void SetActivePage(int page) {
        if (page < 1) page = 1;
        else if (page > _pages) page = _pages;
        var play = ActivePage != 0;
        ActivePage = page;
        if (_left != null && !_left.IsDisposed) _left.Page = page != 1 ? 0 : int.MaxValue;
        if (_right != null && !_right.IsDisposed) _right.Page = page != _pages ? 0 : int.MaxValue;
        if (play) GameController.PlaySound(0x0055);
    }

    void BuildIndex(string[] names) {
        var count = names.Length;
        var offs = 0;
        var toPage = 1;
        for (var page = 1; page <= 2; page++) {
            for (var side = 0; side < 2; side++) {
                var right = side % 2 != 0;
                Add(new Label("INDEX", false, 0x0288, 6) { X = right ? 269 : 106, Y = 10 }, page);
                var y = 0;
                for (var i = 0; i < 3; i++) {
                    if (offs >= count) break;
                    if (offs % 2 == 0) toPage++;
                    Add(new IndexName(this, names[offs], toPage) { X = right ? 225 : 62, Y = 52 + y }, page);
                    y += 15;
                    offs++;
                }
            }
        }
    }

    void BuildAbilities(string[] names, ushort icon) {
        var page = 1;
        for (var i = 0; i < names.Length; i++) {
            int iconX = 62, textX = 112;
            if (i > 0 && i % 2 != 0) {
                iconX = 225;
                textX = 275;
            }
            else page++;
            Add(new Label(names[i], false, 0x0288, 6) { X = textX, Y = 34 }, page);
            if (icon != 0x5DDA || i != 0)
                Add(new Label("Passive", false, 0x0288, 6) { X = textX, Y = 64 }, page);
            var pic = new AbilityIcon(this, iconX, 40, (ushort)(icon + i));
            if (!pic.IsDisposed) {
                Add(pic, page);
                // ClassicUO pic.SetTooltip(Clilocs.GetString(_tooltipOffset + i), 150). AbilityIcon accepts mouse input.
                pic.SetTooltip(UOGamePackets.ClilocText(_tooltipOffset + i), 150);
            }
            var rule = new GumpPicTiled(iconX, 88, 120, 4, 0x0835);
            if (!rule.IsDisposed) Add(rule, page);
        }
    }

    static string[] NamesFor(byte race, out ushort icon, out int tooltipOffset) {
        if (race == 2) {
            icon = 0x5DD4;
            tooltipOffset = 1112202;
            return ElfNames;
        }
        if (race == 3) {
            icon = 0x5DDA;
            tooltipOffset = 1112208;
            return GargoyleNames;
        }
        if (race == 1) {
            icon = 0x5DD0;
            tooltipOffset = 1112198;
            return HumanNames;
        }
        // ClassicUO GetSummaryBookInfo has no default arm, so iconStartGraphic stays 0 and _tooltipOffset stays 1112198.
        // GetAbilityName default returns string.Empty. Ability count stays 4.
        icon = 0;
        tooltipOffset = 1112198;
        return UnknownNames;
    }

    sealed class Corner : GumpPic {
        readonly RacialAbilitiesBookGump _owner;
        readonly bool _next;

        public Corner(RacialAbilitiesBookGump owner, int x, int y, ushort graphic, bool next) : base(x, y, graphic, 0) {
            _owner = owner;
            _next = next;
        }

        public override void OnMouseClick(int x, int y) => _owner.SetActivePage(_next ? _owner.ActivePage + 1 : _owner.ActivePage - 1);

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            if (button != 1) return base.OnMouseDoubleClick(x, y, button);
            // ClassicUO racial-book corner does not set Result. The GumpPic default still bubbles.
            _owner.SetActivePage(_next ? _owner._pages : 1);
            return base.OnMouseDoubleClick(x, y, button);
        }
    }

    sealed class IndexName : HoveredLabel {
        readonly RacialAbilitiesBookGump _owner;
        readonly int _to;

        public IndexName(RacialAbilitiesBookGump owner, string text, int to) : base(text, false, 0x0288, 0x33, 0x0288, font: 9) {
            _owner = owner;
            _to = to;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _owner._enqueuePage = _to;
    }

    sealed class AbilityIcon : GumpPic {
        readonly RacialAbilitiesBookGump _book;

        public AbilityIcon(RacialAbilitiesBookGump book, int x, int y, ushort graphic) : base(x, y, graphic, 0) {
            _book = book;
        }

        public override void OnMouseClick(int x, int y) {
            if (!GameController.Shift) return;
            if (RacialAbilityButton.ShowExisting(Graphic)) return;
            var gump = new RacialAbilityButton(_book.World, Graphic) {
                X = UIManager.MouseX - 20,
                Y = UIManager.MouseY - 20,
            };
            UIManager.Add(gump);
            UIManager.AttemptDragControl(gump, true);
        }

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            // ClassicUO racial-book flying icon sets Result only when the toggle applies. A miss leaves the GumpPic default bubble.
            if (Graphic != 0x5DDA || UOLoginNet.PlayerRace != 3) return base.OnMouseDoubleClick(x, y, button);
            UOLoginNet.Send(OutgoingPackets.Send_ToggleGargoyleFlying());
            return true;
        }
    }

    static readonly string[] HumanNames = { "Strong Back", "Tough", "Workhorse", "Jack of All Trades" };
    static readonly string[] ElfNames = {
        "Night Sight", "Infused with Magic", "Knowledge of Nature", "Difficult to Track", "Perception", "Wisdom",
    };
    static readonly string[] GargoyleNames = { "Flying", "Berserk", "Master Artisan", "Deadly Aim", "Mystic Insight" };
    static readonly string[] UnknownNames = { string.Empty, string.Empty, string.Empty, string.Empty };
}
