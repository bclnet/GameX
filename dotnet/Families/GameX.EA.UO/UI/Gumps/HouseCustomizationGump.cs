// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;

namespace GameX.EA.UO;

/// <summary>
/// 0xD8 custom house. One gump per house serial. A later packet replaces the planes and the revision.
/// 0xBF type 4 opens this chrome with an empty plane list when that serial is not already open.
/// Each row is one component: id, x, y, z, and that plane's mode.
/// The id is drawn as static art, the graphic plus 0x4000, through TryArtPixels and GumpArt.Sink.
/// The tile designer draws Walls, Floors, Doors, Stairs, Roofs, and Miscs with StaticPic, GumpPic, and Button.
/// Go-floor sets CurrentFloor, sends 0xD7, and resets FloorVisionState. Backup, restore, sync, clear, and revert send 0xD7 with the player serial.
/// Close sends the building exit. Wall, door, erase, and the other tools set the manager and redraw.
/// Commit sends only when ValidateHouseForCommit is true.
/// </summary>
public sealed class HouseCustomizationGump : Gump {
    /// <summary>Button ids from the custom-house gump, in that order.</summary>
    enum Id {
        Wall = 1,
        Door = 2,
        Floor = 3,
        Stair = 4,
        Roof = 5,
        Misc = 6,
        Erase = 7,
        Eyedropper = 8,
        Menu = 9,
        Vis1 = 10,
        Vis2 = 11,
        Vis3 = 12,
        Vis4 = 13,
        Floor1 = 14,
        Floor2 = 15,
        Floor3 = 16,
        Floor4 = 17,
        ListLeft = 18,
        ListRight = 19,
        Backup = 20,
        Restore = 21,
        Sync = 22,
        Clear = 23,
        Commit = 24,
        Revert = 25,
        Category = 26,
        ShowWindow = 27,
        RoofUp = 28,
        RoofDown = 29,
        ItemInList = 33,
    }

    readonly HouseCustomizationManager _customHouseManager;
    readonly DataBox _dataBox, _dataBoxGUI;
    readonly GumpPic _gumpPic;
    readonly Label _components, _fixtures, _cost, _revision;
    readonly List<Label> _lines = [];
    readonly List<(int Y, int File)> _pics = [];
    UOCustomHouse _house;
    Button _eyedropper;
    bool _closed;

    public HouseCustomizationGump(World world, UOCustomHouse house) : base(world, house.Serial, house.Serial) {
        X = 50;
        Y = 50;
        CanMove = true;
        CanCloseWithRightClick = true;
        AcceptMouseInput = false;
        _customHouseManager = new HouseCustomizationManager(world, house.Serial);
        World.CustomHouseManager = _customHouseManager;
        Tile(121, 36, 397, 120, 0x0E14);
        _dataBox = new DataBox(0, 0, 0, 0) { WantUpdateSize = true, CanMove = false, AcceptMouseInput = false };
        Add(_dataBox);
        Pic(0, 17, 0x55F0);
        _gumpPic = new GumpPic(486, 17, (ushort)(_customHouseManager.FloorCount == 4 ? 0x55F2 : 0x55F9), 0);
        if (!_gumpPic.IsDisposed) Add(_gumpPic);
        Tile(153, 17, 333, 154, 0x55F1);
        Tool(Id.Wall, 0x5654, 0x5656, 0x5655, 9, 41);
        Tool(Id.Door, 0x5657, 0x5659, 0x5658, 39, 40);
        Tool(Id.Floor, 0x565A, 0x565C, 0x565B, 70, 40);
        Tool(Id.Stair, 0x565D, 0x565F, 0x565E, 9, 72);
        Tool(Id.Roof, 0x5788, 0x578A, 0x5789, 39, 72);
        Tool(Id.Misc, 0x5663, 0x5665, 0x5664, 69, 72);
        Tool(Id.Menu, 0x566C, 0x566E, 0x566D, 69, 100);
        _components = new Label("", false, 0x0481, 9) { Y = 142, AcceptMouseInput = true };
        _fixtures = new Label("0", false, 0x0481, 9) { X = 94, Y = 142, AcceptMouseInput = true };
        _cost = new Label("0", false, 0x0481, 9) { X = 524, Y = 142, AcceptMouseInput = true };
        _cost.SetTooltip("Cost");
        _revision = new Label("", false, 0x0481, 9) { X = 360, Y = 142 };
        Add(new Label(":", false, 0x0481, 9) { X = 84, Y = 142 });
        Add(_components);
        Add(_fixtures);
        Add(_cost);
        Add(_revision);
        Add(new Label("id x y z mode", false, 0x0481, 9) { X = 130, Y = 176 });
        _dataBoxGUI = new DataBox(0, 0, 0, 0) { WantUpdateSize = true, CanMove = false, AcceptMouseInput = false };
        Add(_dataBoxGUI);
        UpdateMaxPage();
        Show(house);
    }

    /// <summary>Opens the house, or replaces the planes and revision when that serial is already open.</summary>
    public static void Open(World world, UOCustomHouse house) {
        var open = UIManager.GetGump<HouseCustomizationGump>(house.Serial);
        if (open == null) UIManager.Add(new HouseCustomizationGump(world, house));
        else open.Show(house);
    }

    /// <summary>0xBF type 4. No planes. Any open HouseCustomizationGump is left as it is.</summary>
    public static void Open(World world, uint serial) {
        if (UIManager.GetGump<HouseCustomizationGump>() != null) return;
        UIManager.Add(new HouseCustomizationGump(world, new UOCustomHouse(false, false, serial, 0, [])));
    }

    public override void OnButtonClick(int buttonID) {
        var player = UOLoginNet.PlayerSerial;
        if (buttonID >= (int)Id.ItemInList) {
            PickList(buttonID - (int)Id.ItemInList);
            return;
        }
        switch ((Id)buttonID) {
            case Id.Wall: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL); break;
            case Id.Door: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR); break;
            case Id.Floor: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR); break;
            case Id.Stair: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR); break;
            case Id.Roof: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF); break;
            case Id.Misc: PickState(CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC); break;
            case Id.Erase:
                var wasErasing = _customHouseManager.Erasing;
                _customHouseManager.SetTargetMulti();
                _customHouseManager.Erasing = !wasErasing;
                _customHouseManager.SelectedGraphic = 0;
                _customHouseManager.CombinedStair = false;
                Update();
                break;
            case Id.Eyedropper:
                _customHouseManager.SetTargetMulti();
                _customHouseManager.SeekTile = true;
                _customHouseManager.SelectedGraphic = 0;
                _customHouseManager.CombinedStair = false;
                Update();
                break;
            case Id.Menu:
                _customHouseManager.Category = -1;
                _customHouseManager.State = CUSTOM_HOUSE_GUMP_STATE.CHGS_MENU;
                Page = 0;
                _customHouseManager.MaxPage = 1;
                _customHouseManager.SelectedGraphic = 0;
                _customHouseManager.CombinedStair = false;
                World.TargetManager.CancelTarget();
                Update();
                break;
            case Id.Vis1:
            case Id.Vis2:
            case Id.Vis3:
            case Id.Vis4:
                var selectedFloor = buttonID - (int)Id.Vis1;
                _customHouseManager.FloorVisionState[selectedFloor]++;
                if (_customHouseManager.FloorVisionState[selectedFloor] > (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_ALL)
                    _customHouseManager.FloorVisionState[selectedFloor] = (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_NORMAL;
                _customHouseManager.GenerateFloorPlace();
                Update();
                break;
            case Id.Floor1: GoFloor(1); break;
            case Id.Floor2: GoFloor(2); break;
            case Id.Floor3: GoFloor(3); break;
            case Id.Floor4: GoFloor(4); break;
            case Id.ListLeft:
                Page--;
                if (Page < 0) {
                    Page = _customHouseManager.MaxPage - 1;
                    if (Page < 0) Page = 0;
                }
                Update();
                break;
            case Id.ListRight:
                Page++;
                if (Page >= _customHouseManager.MaxPage) Page = 0;
                Update();
                break;
            case Id.Backup: UOLoginNet.Send(OutgoingPackets.Send_CustomHouseBackup(player)); break;
            case Id.Restore: UOLoginNet.Send(OutgoingPackets.Send_CustomHouseRestore(player)); break;
            case Id.Sync: UOLoginNet.Send(OutgoingPackets.Send_CustomHouseSync(player)); break;
            case Id.Clear: UOLoginNet.Send(OutgoingPackets.Send_CustomHouseClear(player)); break;
            case Id.Commit:
                if (_customHouseManager.ValidateHouseForCommit()) UOLoginNet.Send(OutgoingPackets.Send_CustomHouseCommit(player));
                else World.MessageManager.HandleMessage(null, "House not legal, not committing!", "System", 0x0021, MessageType.Regular, 3, 1, true);
                break;
            case Id.Revert: UOLoginNet.Send(OutgoingPackets.Send_CustomHouseRevert(player)); break;
            case Id.Category:
                _customHouseManager.Category = -1;
                Page = 0;
                _customHouseManager.SelectedGraphic = 0;
                _customHouseManager.CombinedStair = false;
                UpdateMaxPage();
                World.TargetManager.CancelTarget();
                Update();
                break;
            case Id.ShowWindow:
                _customHouseManager.ShowWindow = !_customHouseManager.ShowWindow;
                Update();
                break;
            case Id.RoofUp:
                if (_customHouseManager.RoofZ < 6) {
                    _customHouseManager.RoofZ++;
                    Update();
                }
                break;
            case Id.RoofDown:
                if (_customHouseManager.RoofZ > 1) {
                    _customHouseManager.RoofZ--;
                    Update();
                }
                break;
        }
    }

    /// <summary>ClassicUO StaticPic.MouseUp. GameX UIManager delivers that mouse-up to this gump.</summary>
    public override void OnMouseUp(int x, int y, int button) {
        if (button != 1) return;
        if (UIManager.MouseOverControl is StaticPic pic && pic.LocalSerial >= (uint)Id.ItemInList)
            OnButtonClick((int)pic.LocalSerial);
    }

    /// <summary>Close sends 0xD7 building exit. The serial is the player, same as the menu row.</summary>
    public override void Dispose() {
        if (IsDisposed) return;
        if (!_closed) {
            _closed = true;
            World.CustomHouseManager = null;
            UOLoginNet.Send(OutgoingPackets.Send_CustomHouseBuildingExit(UOLoginNet.PlayerSerial));
            World.TargetManager.CancelTarget();
        }
        base.Dispose();
    }

    void Show(UOCustomHouse house) {
        _house = house;
        var planes = house.Planes ?? [];
        foreach (var line in _lines) {
            line.Parent = null;
            line.Dispose();
        }
        _lines.Clear();
        _pics.Clear();
        var y = 192;
        for (var p = 0; p < planes.Length; p++) {
            var plane = planes[p];
            var parts = plane.Components;
            if (parts == null) continue;
            for (var i = 0; i < parts.Length; i++) {
                var c = parts[i];
                var row = new Label($"{c.Id:X4} {c.X} {c.Y} {c.Z} {plane.Mode}", false, 0x0481, 9) { X = 130, Y = y };
                var file = (c.Id & 0x7FFF) + 0x4000;
                if (c.Id != 0 && file <= 0xFFFF) _pics.Add((y, file));
                Add(row);
                _lines.Add(row);
                y += 16;
            }
        }
        _revision.Text = house.Revision.ToString();
        WantUpdateSize = true;
        Update();
    }

    /// <summary>Each stored component id, bottom-aligned on its row. A missing art file skips that picture.</summary>
    public override bool Draw(int x, int y) {
        if (!base.Draw(x, y)) return false;
        var assets = UltimaOnline.Current?.Assets;
        var sink = GumpArt.Sink;
        if (assets == null || sink == null) return true;
        for (var i = 0; i < _pics.Count; i++) {
            var pic = _pics[i];
            if (!assets.TryArtPixels(pic.File, out var px, out var w, out var h) || px == null) continue;
            sink.DrawRaw(0x20000 | pic.File, x + 96, y + pic.Y + 16 - h, w, h, px, w, h);
        }
        return true;
    }

    void Pic(int x, int y, ushort graphic) {
        var pic = new GumpPic(x, y, graphic, 0);
        if (!pic.IsDisposed) Add(pic);
    }

    void Tile(int x, int y, int width, int height, ushort graphic) {
        var pic = new GumpPicTiled(x, y, width, height, graphic);
        if (!pic.IsDisposed) Add(pic);
    }

    void Tool(Id id, ushort normal, ushort pressed, ushort over, int x, int y) {
        var button = new Button((int)id, normal, pressed, over) { X = x, Y = y, ButtonAction = ButtonAction.Activate };
        if (!button.IsDisposed) {
            button.SetTooltip(Tip(id));
            Add(button);
        }
    }

    static string Tip(Id id) => id switch {
        Id.Wall => "Walls",
        Id.Door => "Doors",
        Id.Floor => "Floors",
        Id.Stair => "Stairs",
        Id.Roof => "Roofs",
        Id.Misc => "Miscellaneous",
        Id.Erase => "Erase",
        Id.Eyedropper => "Eyedropper Tool",
        Id.Menu => "System Menu",
        Id.Vis1 => "Story 1 Visibility",
        Id.Vis2 => "Story 2 Visibility",
        Id.Vis3 => "Story 3 Visibility",
        Id.Vis4 => "Story 4 Visibility",
        Id.Floor1 => "Go To Story 1",
        Id.Floor2 => "Go To Story 2",
        Id.Floor3 => "Go To Story 3",
        Id.Floor4 => "Go To Story 4",
        Id.ListLeft => "PreviousPage",
        Id.ListRight => "Next Page",
        Id.Category => "To _customHouseManager.Category",
        Id.ShowWindow => "Window Toggle",
        Id.RoofDown => "Lower Roof Placement Level",
        Id.RoofUp => "Raise Roof Placement Level",
        Id.Backup => "Store design in progress in a back up buffer, but do not finalize design.",
        Id.Restore => "Restore your design in progress to a design you have previously backed up.",
        Id.Sync => "Synchronize design state with server.",
        Id.Clear => "Clear all changes, returning your design in progress to a blank foundation.",
        Id.Commit => "Save existing changes and finalize design.",
        Id.Revert => "Revert your design in progress to match your currently visible, finalized design.",
        _ => null,
    };

    void Command(Id id, string text, int x, int y) {
        ToolOn(_dataBox, id, 0x098D, 0x098D, 0x098D, x, y);
        _dataBox.Add(new Label(text, false, 0x0036) { X = x, Y = y });
    }

    void PickState(CUSTOM_HOUSE_GUMP_STATE state) {
        _customHouseManager.Category = -1;
        _customHouseManager.State = state;
        Page = 0;
        _customHouseManager.SelectedGraphic = 0;
        _customHouseManager.CombinedStair = false;
        UpdateMaxPage();
        World.TargetManager.CancelTarget();
        Update();
    }

    void GoFloor(int floor) {
        _customHouseManager.CurrentFloor = floor;
        UOLoginNet.Send(OutgoingPackets.Send_CustomHouseGoToFloor(UOLoginNet.PlayerSerial, (byte)floor));
        for (var i = 0; i < _customHouseManager.FloorVisionState.Length; i++)
            _customHouseManager.FloorVisionState[i] = (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_NORMAL;
        Update();
    }

    void PickList(int index) {
        if (_customHouseManager.Category == -1 && (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL || _customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF || _customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC)) {
            var newCategory = -1;
            if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL && index >= 0 && index < _customHouseManager.Walls.Count)
                newCategory = _customHouseManager.Walls[index].Index;
            else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF && index >= 0 && index < _customHouseManager.Roofs.Count)
                newCategory = _customHouseManager.Roofs[index].Index;
            else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC && index >= 0 && index < _customHouseManager.Miscs.Count)
                newCategory = _customHouseManager.Miscs[index].Index;
            if (newCategory != -1) {
                _customHouseManager.Category = newCategory;
                Page = 0;
                _customHouseManager.SelectedGraphic = 0;
                _customHouseManager.Erasing = false;
                _customHouseManager.SeekTile = false;
                _customHouseManager.CombinedStair = false;
                UpdateMaxPage();
                Update();
            }
        }
        else if (index >= 0 && Page >= 0) {
            var combinedStairs = false;
            ushort graphic = 0;
            if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL || _customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF || _customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC) {
                if (_customHouseManager.Category >= 0) {
                    if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL && _customHouseManager.Category < _customHouseManager.Walls.Count && index < CustomHouseWall.GRAPHICS_COUNT) {
                        var list = _customHouseManager.Walls[_customHouseManager.Category].Items;
                        if (Page < list.Count) graphic = _customHouseManager.ShowWindow ? list[Page].WindowGraphics[index] : list[Page].Graphics[index];
                    }
                    else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF && _customHouseManager.Category < _customHouseManager.Roofs.Count && index < CustomHouseRoof.GRAPHICS_COUNT) {
                        var list = _customHouseManager.Roofs[_customHouseManager.Category].Items;
                        if (Page < list.Count) graphic = list[Page].Graphics[index];
                    }
                    else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC && _customHouseManager.Category < _customHouseManager.Miscs.Count && index < CustomHouseMisc.GRAPHICS_COUNT) {
                        var list = _customHouseManager.Miscs[_customHouseManager.Category].Items;
                        if (Page < list.Count) graphic = list[Page].Graphics[index];
                    }
                }
            }
            else {
                if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR && Page < _customHouseManager.Doors.Count && index < CustomHouseDoor.GRAPHICS_COUNT)
                    graphic = _customHouseManager.Doors[Page].Graphics[index];
                else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR && Page < _customHouseManager.Floors.Count && index < CustomHouseFloor.GRAPHICS_COUNT)
                    graphic = _customHouseManager.Floors[Page].Graphics[index];
                else if (_customHouseManager.State == CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR && Page < _customHouseManager.Stairs.Count) {
                    if (index > 10) {
                        combinedStairs = true;
                        index -= 10;
                    }
                    if (index < CustomHouseStair.GRAPHICS_COUNT) graphic = _customHouseManager.Stairs[Page].Graphics[index];
                }
            }
            if (graphic != 0) {
                _customHouseManager.SetTargetMulti();
                _customHouseManager.CombinedStair = combinedStairs;
                _customHouseManager.SelectedGraphic = graphic;
                Update();
            }
        }
    }

    /// <summary>ClassicUO HouseCustomizationGump.Update. Hides Gump.Update so a frame does not rebuild the lists.</summary>
    public new void Update() {
        ClearBox(_dataBox);
        ClearBox(_dataBoxGUI);
        if (_gumpPic != null && !_gumpPic.IsDisposed) _gumpPic.Graphic = (ushort)(_customHouseManager.FloorCount == 4 ? 0x55F2 : 0x55F9);
        ToolOn(_dataBoxGUI, Id.Erase, (ushort)(0x5666 + (_customHouseManager.Erasing ? 1 : 0)), 0x5668, 0x5667, 9, 100);
        if (_eyedropper != null) {
            _eyedropper.Parent = null;
            _eyedropper.Dispose();
        }
        _eyedropper = new Button((int)Id.Eyedropper, (ushort)(0x5669 + (_customHouseManager.SeekTile ? 1 : 0)), 0x566B, 0x566A) { X = 39, Y = 100, ButtonAction = ButtonAction.Activate };
        if (!_eyedropper.IsDisposed) {
            _eyedropper.SetTooltip(Tip(Id.Eyedropper));
            Add(_eyedropper);
        }
        ushort[] floorVisionGraphic1 = { 0x572E, 0x5734, 0x5731 };
        ushort[] floorVisionGraphic2 = { 0x5725, 0x5728, 0x572B };
        int[] associateGraphicTable = { 0, 1, 2, 1, 2, 1, 2 };
        var floorVisionGraphic = floorVisionGraphic1[associateGraphicTable[_customHouseManager.FloorVisionState[0]]];
        var graphicOffset = _customHouseManager.CurrentFloor == 1 ? 3 : 0;
        var graphicOffset2 = _customHouseManager.CurrentFloor == 1 ? 4 : 0;
        ToolOn(_dataBoxGUI, Id.Vis1, floorVisionGraphic, (ushort)(floorVisionGraphic + 2), (ushort)(floorVisionGraphic + 1), 533, 108);
        ToolOn(_dataBoxGUI, Id.Floor1, (ushort)(0x56CD + graphicOffset2), 0x56D1, (ushort)(0x56CD + graphicOffset2), 583, 96);
        ToolOn(_dataBoxGUI, Id.Floor1, (ushort)(0x56F6 + graphicOffset), (ushort)(0x56F8 + graphicOffset), (ushort)(0x56F7 + graphicOffset), 623, 103);
        floorVisionGraphic = floorVisionGraphic2[associateGraphicTable[_customHouseManager.FloorVisionState[1]]];
        graphicOffset = _customHouseManager.CurrentFloor == 2 ? 3 : 0;
        graphicOffset2 = _customHouseManager.CurrentFloor == 2 ? 4 : 0;
        ToolOn(_dataBoxGUI, Id.Vis2, floorVisionGraphic, (ushort)(floorVisionGraphic + 2), (ushort)(floorVisionGraphic + 1), 533, 86);
        ToolOn(_dataBoxGUI, Id.Floor2, (ushort)(0x56CE + graphicOffset2), 0x56D2, (ushort)(0x56CE + graphicOffset2), 583, 73);
        ToolOn(_dataBoxGUI, Id.Floor2, (ushort)(0x56F0 + graphicOffset), (ushort)(0x56F2 + graphicOffset), (ushort)(0x56F1 + graphicOffset), 623, 86);
        graphicOffset = _customHouseManager.CurrentFloor == 3 ? 3 : 0;
        graphicOffset2 = _customHouseManager.CurrentFloor == 3 ? 4 : 0;
        if (_customHouseManager.FloorCount == 4) {
            floorVisionGraphic = floorVisionGraphic2[associateGraphicTable[_customHouseManager.FloorVisionState[2]]];
            ToolOn(_dataBoxGUI, Id.Vis3, floorVisionGraphic, (ushort)(floorVisionGraphic + 2), (ushort)(floorVisionGraphic + 1), 533, 64);
            ToolOn(_dataBoxGUI, Id.Floor3, (ushort)(0x56CE + graphicOffset2), 0x56D2, (ushort)(0x56CE + graphicOffset2), 582, 56);
            ToolOn(_dataBoxGUI, Id.Floor3, (ushort)(0x56F0 + graphicOffset), (ushort)(0x56F2 + graphicOffset), (ushort)(0x56F1 + graphicOffset), 623, 69);
            floorVisionGraphic = floorVisionGraphic2[associateGraphicTable[_customHouseManager.FloorVisionState[3]]];
            graphicOffset = _customHouseManager.CurrentFloor == 4 ? 3 : 0;
            graphicOffset2 = _customHouseManager.CurrentFloor == 4 ? 4 : 0;
            ToolOn(_dataBoxGUI, Id.Vis4, floorVisionGraphic, (ushort)(floorVisionGraphic + 2), (ushort)(floorVisionGraphic + 1), 533, 42);
            ToolOn(_dataBoxGUI, Id.Floor4, (ushort)(0x56D0 + graphicOffset2), 0x56D4, (ushort)(0x56D0 + graphicOffset2), 583, 42);
            ToolOn(_dataBoxGUI, Id.Floor4, (ushort)(0x56EA + graphicOffset), (ushort)(0x56EC + graphicOffset), (ushort)(0x56EB + graphicOffset), 623, 50);
        }
        else {
            floorVisionGraphic = floorVisionGraphic2[associateGraphicTable[_customHouseManager.FloorVisionState[2]]];
            ToolOn(_dataBoxGUI, Id.Vis3, floorVisionGraphic, (ushort)(floorVisionGraphic + 2), (ushort)(floorVisionGraphic + 1), 533, 64);
            ToolOn(_dataBoxGUI, Id.Floor3, (ushort)(0x56D0 + graphicOffset2), 0x56D4, (ushort)(0x56D0 + graphicOffset2), 582, 56);
            ToolOn(_dataBoxGUI, Id.Floor3, (ushort)(0x56EA + graphicOffset), (ushort)(0x56EC + graphicOffset), (ushort)(0x56EB + graphicOffset), 623, 69);
        }
        switch (_customHouseManager.State) {
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL: AddWall(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR: AddDoor(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR: AddFloor(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR: AddStair(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF: AddRoof(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC: AddMisc(); break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_MENU: AddMenu(); break;
        }
        if (_customHouseManager.MaxPage > 1) {
            ToolOn(_dataBoxGUI, Id.ListLeft, 0x5625, 0x5627, 0x5626, 110, 63);
            ToolOn(_dataBoxGUI, Id.ListRight, 0x5628, 0x562A, 0x5629, 510, 63);
        }
        Recount();
        _components.Hue = (ushort)(_customHouseManager.Components >= _customHouseManager.MaxComponets ? 0x0026 : 0x0481);
        _components.Text = _customHouseManager.Components.ToString();
        _components.X = 82 - _components.Width;
        _fixtures.Hue = (ushort)(_customHouseManager.Fixtures >= _customHouseManager.MaxFixtures ? 0x0026 : 0x0481);
        _fixtures.Text = _customHouseManager.Fixtures.ToString();
        var tooltip = Capitalize(UOGamePackets.ClilocText(1061039, $"{_customHouseManager.MaxComponets}\t{_customHouseManager.MaxFixtures}"));
        _components.SetTooltip(tooltip);
        _fixtures.SetTooltip(tooltip);
        _cost.Text = ((_customHouseManager.Components + _customHouseManager.Fixtures) * 500).ToString();
        WantUpdateSize = true;
    }

    public void UpdateMaxPage() {
        _customHouseManager.MaxPage = 1;
        switch (_customHouseManager.State) {
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL:
                if (_customHouseManager.Category == -1) _customHouseManager.MaxPage = (int)Math.Ceiling(_customHouseManager.Walls.Count / 16.0f);
                else {
                    foreach (var c in _customHouseManager.Walls) {
                        if (c.Index == _customHouseManager.Category) {
                            _customHouseManager.MaxPage = c.Items.Count;
                            break;
                        }
                    }
                }
                break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR:
                _customHouseManager.MaxPage = _customHouseManager.Doors.Count;
                break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR:
                _customHouseManager.MaxPage = _customHouseManager.Floors.Count;
                break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR:
                _customHouseManager.MaxPage = _customHouseManager.Stairs.Count;
                break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF:
                if (_customHouseManager.Category == -1) _customHouseManager.MaxPage = (int)Math.Ceiling(_customHouseManager.Roofs.Count / 16.0f);
                else {
                    foreach (var c in _customHouseManager.Roofs) {
                        if (c.Index == _customHouseManager.Category) {
                            _customHouseManager.MaxPage = c.Items.Count;
                            break;
                        }
                    }
                }
                break;
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC:
                if (_customHouseManager.Category == -1) _customHouseManager.MaxPage = (int)Math.Ceiling(_customHouseManager.Miscs.Count / 16.0f);
                else {
                    foreach (var c in _customHouseManager.Miscs) {
                        if (c.Index == _customHouseManager.Category) {
                            _customHouseManager.MaxPage = c.Items.Count;
                            break;
                        }
                    }
                }
                break;
        }
    }

    void Recount() {
        _customHouseManager.Components = 0;
        _customHouseManager.Fixtures = 0;
        if (!World.Items.ContainsKey(LocalSerial) || !World.HouseManager.TryGetHouse(LocalSerial, out _)) return;
        var planes = _house.Planes ?? [];
        for (var p = 0; p < planes.Length; p++) {
            var parts = planes[p].Components;
            if (parts == null) continue;
            for (var i = 0; i < parts.Length; i++) {
                var graphic = parts[i].Id;
                if (graphic == 0) continue;
                CUSTOM_HOUSE_GUMP_STATE state = 0;
                var res = _customHouseManager.ExistsInList(ref state, graphic);
                if (res.Item1 == -1 || res.Item2 == -1) continue;
                if (state == CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR || state == CUSTOM_HOUSE_GUMP_STATE.CHGS_FIXTURE) _customHouseManager.Fixtures++;
                else _customHouseManager.Components++;
            }
        }
    }

    void AddWall() {
        int x = 0, y = 0;
        if (_customHouseManager.Category == -1) {
            var startCategory = Page * 16;
            var endCategory = startCategory + 16;
            if (endCategory > _customHouseManager.Walls.Count) endCategory = _customHouseManager.Walls.Count;
            _dataBox.Add(new ScissorControl(true, 121, 36, 384, 60));
            for (var i = startCategory; i < endCategory; i++) {
                var vec = _customHouseManager.Walls[i].Items;
                if (vec.Count == 0) continue;
                var pic = ListPic((ushort)vec[0].East1, i);
                if (pic == null) { x += 48; continue; }
                pic.X = x + 121 + (48 - pic.Width) / 2;
                pic.Y = y + 36;
                if (pic.Height > 60) pic.Height = 60;
                _dataBox.Add(pic);
                x += 48;
                if (x >= 384) {
                    x = 0;
                    y += 60;
                    _dataBox.Add(new ScissorControl(false));
                    _dataBox.Add(new ScissorControl(true, 121, 96, 384, 60));
                }
            }
            _dataBox.Add(new ScissorControl(false));
        }
        else if (_customHouseManager.Category >= 0 && _customHouseManager.Category < _customHouseManager.Walls.Count) {
            var vec = _customHouseManager.Walls[_customHouseManager.Category].Items;
            if (Page >= 0 && Page < vec.Count) {
                var item = vec[Page];
                _dataBox.Add(new ScissorControl(true, 121, 36, 384, 120));
                for (var i = 0; i < 8; i++) {
                    var graphic = _customHouseManager.ShowWindow ? item.WindowGraphics[i] : item.Graphics[i];
                    if (graphic != 0) {
                        var pic = ListPic(graphic, i);
                        if (pic != null) {
                            pic.X = x + 130 + (48 - pic.Width) / 2;
                            pic.Y = y + 36 + (120 - pic.Height) / 2;
                            _dataBox.Add(pic);
                        }
                    }
                    x += 48;
                }
                _dataBox.Add(new ScissorControl(false));
            }
            PicOn(_dataBoxGUI, 152, 0, 0x55F3);
            ToolOn(_dataBoxGUI, Id.Category, 0x5622, 0x5624, 0x5623, 167, 5);
            PicOn(_dataBoxGUI, 218, 4, 0x55F4);
            if (_customHouseManager.ShowWindow) ToolOn(_dataBoxGUI, Id.ShowWindow, 0x562E, 0x5630, 0x562F, 228, 9);
            else ToolOn(_dataBoxGUI, Id.ShowWindow, 0x562B, 0x562D, 0x562C, 228, 9);
        }
    }

    void AddDoor() {
        if (Page < 0 || Page >= _customHouseManager.Doors.Count) return;
        var item = _customHouseManager.Doors[Page];
        int x = 0, y = 0;
        _dataBox.Add(new ScissorControl(true, 138, 36, 384, 120));
        for (var i = 0; i < 8; i++) {
            var graphic = item.Graphics[i];
            if (graphic != 0) {
                var pic = ListPic(graphic, i);
                if (pic != null) {
                    var offsetX = x + 138 + (48 - pic.Width) / 2;
                    if (i > 3) offsetX -= 20;
                    pic.X = offsetX;
                    pic.Y = y + 36 + (120 - pic.Height) / 2;
                    _dataBox.Add(pic);
                }
            }
            x += 48;
        }
        var direction = 0;
        switch (item.Category) {
            case 16:
            case 17:
            case 18:
                direction = 1;
                break;
            case 15:
                direction = 2;
                break;
            case 19:
            case 20:
            case 21:
            case 22:
            case 23:
            case 26:
            case 27:
            case 28:
            case 29:
            case 31:
            case 32:
            case 34:
                direction = 3;
                break;
            case 30:
            case 33:
                direction = 4;
                break;
        }
        switch (direction) {
            case 0:
                PicOn(_dataBox, 151, 39, 0x5780);
                PicOn(_dataBox, 196, 39, 0x5781);
                PicOn(_dataBox, 219, 133, 0x5782);
                PicOn(_dataBox, 266, 136, 0x5783);
                PicOn(_dataBox, 357, 136, 0x5784);
                PicOn(_dataBox, 404, 133, 0x5785);
                PicOn(_dataBox, 431, 39, 0x5786);
                PicOn(_dataBox, 474, 39, 0x5787);
                break;
            case 1:
                PicOn(_dataBox, 245, 39, 0x5785);
                PicOn(_dataBox, 290, 39, 0x5787);
                PicOn(_dataBox, 337, 39, 0x5780);
                PicOn(_dataBox, 380, 39, 0x5782);
                break;
            case 2:
                PicOn(_dataBox, 219, 133, 0x5782);
                PicOn(_dataBox, 404, 133, 0x5785);
                break;
            case 3:
                PicOn(_dataBox, 245, 39, 0x5780);
                PicOn(_dataBox, 290, 39, 0x5781);
                PicOn(_dataBox, 337, 39, 0x5786);
                PicOn(_dataBox, 380, 39, 0x5787);
                break;
            case 4:
                PicOn(_dataBox, 151, 39, 0x5780);
                PicOn(_dataBox, 196, 39, 0x5781);
                PicOn(_dataBox, 245, 39, 0x5780);
                PicOn(_dataBox, 290, 39, 0x5781);
                PicOn(_dataBox, 337, 39, 0x5786);
                PicOn(_dataBox, 380, 39, 0x5787);
                PicOn(_dataBox, 431, 39, 0x5786);
                PicOn(_dataBox, 474, 39, 0x5787);
                break;
        }
        _dataBox.Add(new ScissorControl(false));
    }

    void AddFloor() {
        if (Page < 0 || Page >= _customHouseManager.Floors.Count) return;
        var item = _customHouseManager.Floors[Page];
        int x = 0, y = 0;
        _dataBox.Add(new ScissorControl(true, 123, 36, 384, 120));
        var index = 0;
        for (var j = 0; j < 2; j++) {
            for (var i = 0; i < 8; i++) {
                var graphic = item.Graphics[index];
                if (graphic != 0) {
                    var pic = ListPic(graphic, index);
                    if (pic != null) {
                        pic.X = x + 123 + (48 - pic.Width) / 2;
                        pic.Y = y + 36 + (60 - pic.Height) / 2;
                        _dataBox.Add(pic);
                    }
                }
                x += 48;
                index++;
            }
            x = 0;
            y += 60;
        }
        _dataBox.Add(new ScissorControl(false));
    }

    void AddStair() {
        if (Page < 0 || Page >= _customHouseManager.Stairs.Count) return;
        var item = _customHouseManager.Stairs[Page];
        for (var j = 0; j < 2; j++) {
            var x = j != 0 ? 96 : 192;
            var y = j != 0 ? 60 : 0;
            _dataBox.Add(new ScissorControl(true, 121, 36 + y, 384, 60));
            _dataBox.Add(new Label(UOGamePackets.ClilocText(1062113 + j), true, 0xFFFF, 0) { X = 137, Y = j != 0 ? 111 : 51 });
            var start = j != 0 ? 0 : 5;
            var end = j != 0 ? 6 : 9;
            var combinedStair = j != 0 ? 0 : 10;
            for (var i = start; i < end; i++) {
                var graphic = item.Graphics[i];
                if (graphic != 0) {
                    var pic = ListPic(graphic, i + combinedStair);
                    if (pic != null) {
                        pic.X = x + 123 + (48 - pic.Width) / 2;
                        pic.Y = y + 36 + (60 - pic.Height) / 2;
                        pic.Height = 60;
                        _dataBox.Add(pic);
                    }
                }
                x += 48;
            }
            _dataBox.Add(new ScissorControl(false));
        }
        _dataBox.Add(new ColorBox(384, 2, 0) { X = 123, Y = 96 });
    }

    void AddRoof() {
        int x = 0, y = 0;
        if (_customHouseManager.Category == -1) {
            var startCategory = Page * 16;
            var endCategory = startCategory + 16;
            if (endCategory > _customHouseManager.Roofs.Count) endCategory = _customHouseManager.Roofs.Count;
            _dataBox.Add(new ScissorControl(true, 121, 36, 384, 60));
            for (var i = startCategory; i < endCategory; i++) {
                var vec = _customHouseManager.Roofs[i].Items;
                if (vec.Count == 0) continue;
                var pic = ListPic((ushort)vec[0].NSCrosspiece, i);
                if (pic == null) { x += 48; continue; }
                pic.X = x + 121 + (48 - pic.Width) / 2;
                pic.Y = y + 36;
                pic.Height = 60;
                _dataBox.Add(pic);
                x += 48;
                if (x >= 384) {
                    x = 0;
                    y += 60;
                    _dataBox.Add(new ScissorControl(false));
                    _dataBox.Add(new ScissorControl(true, 121, 96, 384, 60));
                }
            }
            _dataBox.Add(new ScissorControl(false));
        }
        else if (_customHouseManager.Category >= 0 && _customHouseManager.Category < _customHouseManager.Roofs.Count) {
            var vec = _customHouseManager.Roofs[_customHouseManager.Category].Items;
            if (Page >= 0 && Page < vec.Count) {
                var item = vec[Page];
                _dataBox.Add(new ScissorControl(true, 130, 44, 384, 120));
                var index = 0;
                for (var j = 0; j < 2; j++) {
                    for (var i = 0; i < 8; i++) {
                        var graphic = item.Graphics[index];
                        if (graphic != 0) {
                            var pic = ListPic(graphic, index);
                            if (pic != null) {
                                pic.X = x + 130 + (48 - pic.Width) / 2;
                                pic.Y = y + 44 + (60 - pic.Height) / 2;
                                _dataBox.Add(pic);
                            }
                        }
                        x += 48;
                        index++;
                    }
                    x = 0;
                    y += 60;
                }
                _dataBox.Add(new ScissorControl(false));
            }
            PicOn(_dataBoxGUI, 152, 0, 0x55F3);
            ToolOn(_dataBoxGUI, Id.Category, 0x5622, 0x5624, 0x5623, 167, 5);
            ToolOn(_dataBoxGUI, Id.RoofDown, 0x578B, 0x578D, 0x578C, 305, 0);
            ToolOn(_dataBoxGUI, Id.RoofUp, 0x578E, 0x5790, 0x578F, 349, 0);
            PicOn(_dataBoxGUI, 583, 4, 0x55F4);
            _dataBoxGUI.Add(new Label(_customHouseManager.RoofZ.ToString(), false, 0x04E9, 3) { X = 405, Y = 15 });
        }
    }

    void AddMisc() {
        int x = 0, y = 0;
        if (_customHouseManager.Category == -1) {
            var startCategory = Page * 16;
            var endCategory = startCategory + 16;
            if (endCategory > _customHouseManager.Miscs.Count) endCategory = _customHouseManager.Miscs.Count;
            _dataBox.Add(new ScissorControl(true, 121, 36, 384, 60));
            for (var i = startCategory; i < endCategory; i++) {
                var vec = _customHouseManager.Miscs[i].Items;
                if (vec.Count == 0) continue;
                var pic = ListPic((ushort)vec[0].Piece5, i);
                if (pic == null) { x += 48; continue; }
                pic.X = x + 121 + (48 - pic.Width) / 2;
                pic.Y = y + 36;
                if (pic.Width > 48) pic.Width = 48;
                if (pic.Height > 60) pic.Height = 60;
                _dataBox.Add(pic);
                x += 48;
                if (x >= 384) {
                    x = 0;
                    y += 60;
                    _dataBox.Add(new ScissorControl(false));
                    _dataBox.Add(new ScissorControl(true, 121, 96, 384, 60));
                }
            }
            _dataBox.Add(new ScissorControl(false));
        }
        else if (_customHouseManager.Category >= 0 && _customHouseManager.Category < _customHouseManager.Miscs.Count) {
            var vec = _customHouseManager.Miscs[_customHouseManager.Category].Items;
            if (Page >= 0 && Page < vec.Count) {
                var item = vec[Page];
                _dataBox.Add(new ScissorControl(true, 130, 44, 384, 120));
                for (var i = 0; i < 8; i++) {
                    var graphic = item.Graphics[i];
                    if (graphic != 0) {
                        var pic = ListPic(graphic, i);
                        if (pic != null) {
                            pic.X = x + 130 + (48 - pic.Width) / 2;
                            pic.Y = y + 44 + (120 - pic.Height) / 2;
                            _dataBox.Add(pic);
                        }
                    }
                    x += 48;
                }
                _dataBox.Add(new ScissorControl(false));
            }
            PicOn(_dataBoxGUI, 152, 0, 0x55F3);
            var category = new Button((int)Id.Category, 0x5622, 0x5624, 0x5623) { X = 167, Y = 5, ButtonAction = ButtonAction.Activate };
            if (!category.IsDisposed) _dataBoxGUI.Add(category);
        }
    }

    void AddMenu() {
        Command(Id.Backup, "Backup", 150, 50);
        Command(Id.Restore, "Restore", 150, 90);
        Command(Id.Sync, "Sync", 270, 50);
        Command(Id.Clear, "Clear", 270, 90);
        Command(Id.Commit, "Commit", 390, 50);
        Command(Id.Revert, "Revert", 390, 90);
    }

    StaticPic ListPic(ushort graphic, int index) {
        var pic = new StaticPic(graphic, 0) { CanMove = false, AcceptMouseInput = true, LocalSerial = (uint)((int)Id.ItemInList + index) };
        return pic.IsDisposed ? null : pic;
    }

    void ToolOn(Control parent, Id id, ushort normal, ushort pressed, ushort over, int x, int y) {
        var button = new Button((int)id, normal, pressed, over) { X = x, Y = y, ButtonAction = ButtonAction.Activate };
        if (!button.IsDisposed) {
            button.SetTooltip(Tip(id));
            parent.Add(button);
        }
    }

    void PicOn(Control parent, int x, int y, ushort graphic) {
        var pic = new GumpPic(x, y, graphic, 0);
        if (!pic.IsDisposed) parent.Add(pic);
    }

    static string Capitalize(string str) {
        if (string.IsNullOrEmpty(str)) return "";
        var chars = str.ToCharArray();
        var next = true;
        for (var i = 0; i < chars.Length; i++) {
            if (next) chars[i] = char.ToUpper(chars[i]);
            if (!char.IsWhiteSpace(chars[i]))
                next = i + 1 < chars.Length && char.IsWhiteSpace(chars[i + 1]);
        }
        return new string(chars);
    }

    static void ClearBox(DataBox box) {
        for (var i = box.Children.Count - 1; i >= 0; i--) {
            var c = box.Children[i];
            c.Parent = null;
            c.Dispose();
        }
    }
}
