// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GameX.EA.UO;

/// <summary>
/// Opens the gumps for packets that are already parsed. Each Take runs once.
/// A serial that is already open is updated. It is not opened again.
/// 0x90 or 0xF5 opens the map and 0x56 updates it. 0x93 or 0xD4 opens the book and 0x66 fills pages.
/// 0xE6 runs after 0xE5, so a remove in the same call clears the arrow that call just showed.
/// 0xBA opens or moves that gump, and a hide disposes the serial.
/// 0xBF subcommand 0x2A opens the race changer. A later packet updates that gump.
/// A window close runs after those opens. A missing gump is left alone.
/// House type 4 opens empty chrome. Type 5 disposes it. 0xD8 still fills the planes.
/// 0xB9 T2A sets ChatIsEnabled when the stored feature flags change. A later 0xB2 can override that.
/// </summary>
public static class PacketWindows {
    static uint _chatFeatures;
    static bool _chatFeaturesApplied;

    public static void Poll() {
        if (UOLoginNet.MapPatch == null) UOLoginNet.MapPatch = MapPatches.Apply;
        var world = UIManager.GetGump<WorldGump>()?.World;
        // ClassicUO EnableLockedFeatures: T2A enables chat. Apply when the flags change so 0xB2 is not overwritten every frame.
        if (world != null) {
            var features = UOLoginNet.Features;
            if (!_chatFeaturesApplied || _chatFeatures != features) {
                _chatFeatures = features;
                _chatFeaturesApplied = true;
                world.ChatManager.ChatIsEnabled = (features & CharCreationGump.LockedT2A) != 0 ? ChatStatus.Enabled : 0;
            }
        }
        while (PacketHandlers.TakeDisplayMap(out var map)) MapGump.Open(world, map);
        while (PacketHandlers.TakeMapData(out var pins)) MapGump.OnData(pins);
        while (PacketHandlers.TakeOpenBook(out var book)) ModernBookGump.Open(world, book);
        while (PacketHandlers.TakeBookData(out var pages)) ModernBookGump.OnPages(pages);
        while (PacketHandlers.TakeBulletin(out var board)) BulletinBoardGump.Open(world, board);
        while (PacketHandlers.TakeOpenUrl(out var url)) if (!string.IsNullOrEmpty(url.Url)) LaunchBrowser(url.Url);
        while (PacketHandlers.TakeTipWindow(out var tip)) TipNoticeGump.Open(world, tip);
        while (PacketHandlers.TakeCharacterProfile(out var profile)) ProfileGump.Open(world, profile);
        while (PacketHandlers.TakeDisplayWaypoint(out var point)) QuestArrowGump.Open(world, point);
        while (PacketHandlers.TakeRemoveWaypoint(out var gone)) QuestArrowGump.Close(gone.Serial);
        while (UOLoginNet.TakeQuestArrow(out var display, out var arrowSerial, out var ax, out var ay)) {
            if (display) QuestArrowGump.Open(world, arrowSerial, ax, ay);
            else QuestArrowGump.Close(arrowSerial);
        }
        BuffGump.Refresh(world);
        while (PacketHandlers.TakeChatMessage(out var chat)) ChatGump.OnMessage(world, chat);
        while (PacketHandlers.TakeCustomHouse(out var house)) {
            // ClassicUO 0xD8 adds the house when HouseManager has none, then returns on the zero rectangle before the minimap refresh and ClearSteps.
            if (!world.HouseManager.TryGetHouse(house.Serial, out _)) world.HouseManager.Add(house.Serial);
            if (!HouseManager.Load(house)) continue;
            HouseCustomizationGump.Open(world, house);
            // ClassicUO 0xD8 RequestUpdateContents on the open MiniMapGump, then ClearSteps.
            UIManager.GetGump<MiniMapGump>()?.RequestUpdateContents();
            world.BoatMovingManager.ClearSteps(house.Serial);
        }
        // ClassicUO matching 0x1D: house.Generate recopies the foundation hue, ClearSteps, then MiniMapGump.RequestUpdateContents. UpdateMaxDrawZ stays out while this client has no Camera.
        // ClassicUO requests the house again when HouseManager no longer has it, including after TryToRemove.
        while (UOLoginNet.TakeHouseGenerate(out var generated)) {
            if (world == null || !world.HouseManager.TryGetHouse(generated, out _)) {
                UOLoginNet.Send(OutgoingPackets.Send_CustomHouseDataRequest(generated));
                continue;
            }
            HouseManager.RecopyHue(generated);
            world.BoatMovingManager.ClearSteps(generated);
            UIManager.GetGump<MiniMapGump>()?.RequestUpdateContents();
        }
        while (PacketHandlers.TakeRaceChange(out var race)) RaceChangeGump.Open(world, race);
        PartyGump.Poll();
        while (UOLoginNet.TakeWindowClose(out var kind, out var serial)) CloseWindow(kind, serial);
        while (UOLoginNet.TakeHouseWindow(out var houseSerial, out var houseType)) HouseWindow(world, houseSerial, houseType);
        while (UOLoginNet.TakeRemovedBulletin(out var removedBulletin)) {
            UIManager.GetGump<BulletinBoardItem>(removedBulletin)?.Dispose();
            UIManager.GetGump<BulletinBoardGump>()?.RemoveBulletinObject(removedBulletin);
        }
        while (UOLoginNet.TakeBulletinAdd(out var addBoard, out var msg)) {
            if (UIManager.GetGump<BulletinBoardGump>(addBoard) != null)
                UOLoginNet.Send(OutgoingPackets.Send_BulletinBoardRequestMessageSummary(addBoard, msg));
        }
    }

    /// <summary>
    /// Kind 1 is the paperdoll. Kind 2 is the hits line, which is not a gump, and the player status.
    /// Kind 8 is the profile. Kind 0x0C is the container.
    /// </summary>
    static void CloseWindow(uint kind, uint serial) {
        switch (kind) {
            case 1: UIManager.GetGump<PaperdollGump>(serial)?.Dispose(); break;
            case 2:
                // ClassicUO 0xBF 0x0C and 0x16 kind 2 dispose HealthBarGump. The player also closes the status gump.
                UIManager.GetGump<MobileHealthGump>(serial)?.Dispose();
                UIManager.GetGump<HealthBarGumpCustom>(serial)?.Dispose();
                if (serial == UOLoginNet.PlayerSerial) StatusGumpOld.FindOpen()?.Dispose();
                break;
            case 8: UIManager.GetGump<ProfileGump>()?.Dispose(); break;
            case 0x0C: UIManager.GetGump<ContainerGump>(serial)?.Dispose(); break;
        }
    }

    static void HouseWindow(World world, uint serial, byte type) {
        switch (type) {
            case 4: HouseCustomizationGump.Open(world, serial); break;
            case 5: UIManager.GetGump<HouseCustomizationGump>(serial)?.Dispose(); break;
        }
    }

    /// <summary>ClassicUO PlatformHelper.LaunchBrowser. Windows uses the shell; OSX is open; otherwise xdg-open.</summary>
    static void LaunchBrowser(string url) {
        try {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                Process.Start(new ProcessStartInfo {
                    FileName = url,
                    UseShellExecute = true
                });
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Process.Start("open", url);
            else Process.Start("xdg-open", url);
        }
        catch { }
    }
}
