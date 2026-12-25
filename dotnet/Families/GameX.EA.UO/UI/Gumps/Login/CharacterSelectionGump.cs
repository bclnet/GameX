// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO CharacterSelectionGump. Shows scene.Characters, or no rows when that array is null.
/// A row selects that slot. Next sends 0x5D for the selected name. New opens the creation shell. Delete asks, then sends 0x83.
/// </summary>
public class CharacterSelectionGump : Gump {
    readonly LoginScene _scene;
    readonly Dictionary<int, Label> _names = new();
    int _selected = -1;

    public CharacterSelectionGump(World world, LoginScene scene) : base(world, 0, 0) {
        _scene = scene;
        CanCloseWithRightClick = false;
        AcceptKeyboardInput = true;

        var characters = scene.Characters ?? [];
        // ClassicUO selects the last character name for this account and server. When that name is absent and the list is not empty, the selected index is 0.
        var last = UOLoginSettings.LastCharacter(LoginScene.Account, _scene.ServerName);
        var slot = UOLoginSettings.CharacterSlot(characters, LoginScene.Account, _scene.ServerName);
        if (last.Length > 0 && slot >= 0 && slot < characters.Length && characters[slot] == last) _selected = slot;
        else if (characters.Length > 0) _selected = 0;
        var yOffset = 150;
        var yBonus = 0;
        var listTitleY = 106;
        var version = UltimaOnline.Current?.Version ?? 0;
        if (version >= ClientVersion.CV_6040 || version >= ClientVersion.CV_5020 && characters.Length > 5) {
            listTitleY = 96;
            yOffset = 125;
            yBonus = 45;
        }

        Add(new ResizePic(0x0A28) { X = 160, Y = 70, Width = 408, Height = 343 + yBonus }, 1);
        // ClassicUO CharacterSelectionGump uses unicode font 1 hue 0xFFFF for CHT, KOR, and JPN.
        var lang = UOSettings.Get("Language", "ENU");
        var asian = string.Compare(lang, "CHT", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "KOR", StringComparison.OrdinalIgnoreCase) == 0
            || string.Compare(lang, "JPN", StringComparison.OrdinalIgnoreCase) == 0;
        var title = UOGamePackets.ClilocText(3000050);
        if (string.IsNullOrEmpty(title) || title.StartsWith("MegaCliloc: missing", StringComparison.Ordinal)) title = "Character Selection";
        Add(new Label(title, asian, (ushort)(asian ? 0xFFFF : 0x0386), (byte)(asian ? 1 : 2)) { X = 267, Y = listTitleY }, 1);

        var pos = 0;
        var valid = 0;
        var locks = UOLoginNet.Features;
        for (var i = 0; i < characters.Length; i++) {
            var name = characters[i];
            if (string.IsNullOrEmpty(name)) continue;
            valid++;
            // ClassicUO CharacterSelectionGump: stop past ClientFeatures.MaxChars, then the 0xB9 sixth/seventh slot locks.
            if (valid > UOLoginNet.MaxChars) break;
            if (locks != 0 && (locks & 0x00001000) == 0 && valid == 6 && (locks & 0x00000020) == 0) break;
            if (_selected < 0) _selected = i;
            var y = yOffset + pos * 40;
            Add(new ResizePic(0x0BB8) { X = 224, Y = y, Width = 280, Height = 30 }, 1);
            var hue = (ushort)(i == _selected ? 0x0021 : 0x034F);
            var textW = GumpArt.Sink?.MeasureText(name, 5) ?? name.Length * 6;
            var nameX = textW < 280 ? 224 + (280 - textW) / 2 : 224;
            var label = new Label(name, false, hue, 5) { X = nameX, Y = y };
            _names[i] = label;
            Add(label, 1);
            Add(new CharHit(this, i) { X = 224, Y = y }, 1);
            pos++;
        }

        // ClassicUO CharacterSelectionGump adds New only when CanCreateChar is true.
        if (CanCreateChar())
            Add(new Button((int)Buttons.New, 0x159D, 0x159F, 0x159E) {
                X = 224, Y = 350 + yBonus, ButtonAction = ButtonAction.Activate,
            }, 1);
        Add(new Button((int)Buttons.Delete, 0x159A, 0x159C, 0x159B) {
            X = 442, Y = 350 + yBonus, ButtonAction = ButtonAction.Activate,
        }, 1);
        Add(new Button((int)Buttons.Prev, 0x15A1, 0x15A3, 0x15A2) {
            X = 586, Y = 445, ButtonAction = ButtonAction.Activate,
        }, 1);
        Add(new Button((int)Buttons.Next, 0x15A4, 0x15A6, 0x15A5) {
            X = 610, Y = 445, ButtonAction = ButtonAction.Activate,
        }, 1);
    }

    public override void OnButtonClick(int buttonID) {
        switch ((Buttons)buttonID) {
            case Buttons.New:
                // ClassicUO New runs only when CanCreateChar: named slots stay under MaxChars.
                if (CanCreateChar()) _scene.CurrentLoginStep = LoginSteps.CharacterCreation;
                break;
            case Buttons.Delete:
                DeleteCharacter();
                break;
            case Buttons.Prev:
                _scene.StepBack();
                break;
            case Buttons.Next:
                LoginCharacter(_selected);
                break;
        }
    }

    public void LoginSelected() => LoginCharacter(_selected);

    /// <summary>ClassicUO LoadingGump.OnKeyDown Enter calls OnButtonClick(OK). The delete prompt is that gump on page 2.</summary>
    public bool EnterDelete() {
        if (ActivePage != 2) return false;
        for (var i = 0; i < Children.Count; i++) {
            if (Children[i] is not LoadingGump loading || loading.IsDisposed) continue;
            loading.OnButtonClick(2);
            return true;
        }
        return false;
    }

    bool CanCreateChar() {
        var characters = _scene.Characters;
        if (characters == null) return false;
        var empty = 0;
        for (var i = 0; i < characters.Length; i++)
            if (string.IsNullOrEmpty(characters[i])) empty++;
        return characters.Length - empty < UOLoginNet.MaxChars;
    }

    void DeleteCharacter() {
        var characters = _scene.Characters;
        if (characters == null || _selected < 0 || _selected >= characters.Length) return;
        var charName = characters[_selected];
        if (string.IsNullOrEmpty(charName)) return;
        for (var i = Children.Count - 1; i >= 0; i--)
            if (Children[i] is LoadingGump existing) existing.Dispose();
        // ClassicUO ResGumps.PermanentlyDelete0. Label has no format helper, so the sentence is the same English text.
        Add(new LoadingGump(World, "Permanently delete character \"" + charName + "\"?", true, true, buttonID => {
            if (buttonID == 2) _scene.DeleteCharacter(_selected);
            else ActivePage = 1;
        }), 2);
        ActivePage = 2;
    }

    void LoginCharacter(int slot) {
        var characters = _scene.Characters;
        if (characters == null || slot < 0 || slot >= characters.Length) return;
        if (string.IsNullOrEmpty(characters[slot])) return;
        UOLoginSettings.NoteCharacter(LoginScene.Account, _scene.ServerName, characters[slot]);
        UOLoginNet.SelectCharacter(slot, characters[slot]);
        _scene.CurrentLoginStep = LoginSteps.EnteringBritania;
    }

    void Select(int slot) {
        if (slot == _selected) return;
        if (_names.TryGetValue(_selected, out var prev)) prev.Hue = 0x034F;
        _selected = slot;
        if (_names.TryGetValue(slot, out var next)) next.Hue = 0x0021;
    }

    sealed class CharHit : Control {
        readonly CharacterSelectionGump _gump;
        readonly int _slot;

        public CharHit(CharacterSelectionGump gump, int slot) {
            _gump = gump;
            _slot = slot;
            Width = 280;
            Height = 30;
            AcceptMouseInput = true;
        }

        public override void OnMouseClick(int x, int y) => _gump.Select(_slot);

        public override bool OnMouseDoubleClick(int x, int y, int button) {
            if (button != (int)MouseButtonType.Left) return false;
            _gump.LoginCharacter(_slot);
            return true;
        }
    }

    enum Buttons { New, Delete, Next, Prev }
}
