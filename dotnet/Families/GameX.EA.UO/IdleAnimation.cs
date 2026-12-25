// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Clients.UO;
using GameX.EA.Formats.UO;
using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO Mobile.SetIdleAnimation. The group and the deadline are stored on UOLoginNet
/// because World.RefreshActors builds a new Mobile every update.
/// People fidgets are 5, 6, 34. High is 17, 18. Low is 9, 10.
/// A UOP idle on a non-person is 26, or 28 in war.
/// A flying gargoyle on client 7.0+ is 66 when GetValue(0, 2) != 0, else 67. Flying is MobileFlags 0x04.
/// </summary>
public static class IdleAnimation {
    // ClassicUO Mobile._animationIdle. GetValue(0, 2) picks a column, inclusive.
    // Low Fidget1, Fidget2, Fidget1. High Fidget1, Fidget2, Fidget1. People Fidget1, Fidget2, Fidget3.
    static readonly byte[,] IdleGroup = {
        { 9, 10, 9 },
        { 17, 18, 17 },
        { 5, 6, 34 },
    };

    static readonly Random Rng = new();
    static readonly Dictionary<uint, IdleRow> Rows = new();
    static readonly HashSet<uint> Server = new();
    static readonly Dictionary<int, (byte type, uint flags)> Types = new();
    static bool TypesLoaded;

    struct IdleRow {
        public int Group;
        public long Until;
        public int MaxFrame;
    }

    /// <summary>RandomHelper.GetValue. Both ends are inclusive.</summary>
    static int GetValue(int low, int high) => Rng.Next(low, high + 1);

    static long Deadline() => (long)Time.Ticks + 30000L + GetValue(0, 30000);

    /// <summary>Mobile.Update calls SetIdleAnimation when the deadline has passed.</summary>
    public static void Consider(Assets assets, uint serial, int body, bool war, bool mounted) {
        var now = (long)Time.Ticks;
        if (!Rows.TryGetValue(serial, out var row)) {
            Store(serial, -1, now + 30000L + GetValue(0, 30000));
            return;
        }
        // A mount or a war stance is SetAnimation: the fidget group is dropped and the deadline rolls once.
        if ((mounted || war) && row.Group >= 0) {
            Store(serial, -1, Deadline());
            return;
        }
        if (now < row.Until) return;
        Apply(assets, serial, body, war, mounted, row.Group);
    }

    /// <summary>SetAnimation from a server or death group resets the idle clock once.</summary>
    public static void ServerAnim(uint serial) {
        if (!Server.Add(serial)) return;
        Store(serial, -1, Deadline());
    }

    public static void ClearServer(uint serial) => Server.Remove(serial);

    /// <summary>A new login drops every mobile, so the fidget rows go with them.</summary>
    public static void Reset() {
        Rows.Clear();
        Server.Clear();
    }

    /// <summary>mobtypes.txt human or equipment. ClassicUO mounted groups 23, 24, 25, and 28 use that type. ConvertBodyIfNeeded stays out.</summary>
    public static bool People(int body) {
        EnsureTypes();
        var type = AnimType(body);
        return type == 3 || type == 4;
    }

    /// <summary>mobtypes.txt animation type. ClassicUO GetGroupForAnimation reads this.</summary>
    public static byte TypeOf(int body) {
        EnsureTypes();
        return AnimType(body);
    }

    /// <summary>mobtypes.txt animation flags. ClassicUO GetGroupForAnimation reads this.</summary>
    public static uint FlagsOf(int body) {
        EnsureTypes();
        return AnimFlags(body);
    }

    /// <summary>SetIdleAnimation plays the fidget once. SetAnimation(0xFF) then rolls a new deadline.</summary>
    public static void Saw(uint serial, int frame, int count) {
        if (!Rows.TryGetValue(serial, out var row) || row.Group < 0) return;
        if (count <= 1 || (frame == 0 && row.MaxFrame > 0)) {
            Store(serial, -1, Deadline());
            return;
        }
        if (frame <= row.MaxFrame) return;
        row.MaxFrame = frame;
        Rows[serial] = row;
    }

    static void Apply(Assets assets, uint serial, int body, bool war, bool mounted, int original) {
        // SetIdleAnimation rolls the deadline before the !IsMounted && !InWarMode guard.
        var until = Deadline();
        // ExecuteAnimation stays true. There is no stored flag that turns it off.
        if (mounted || war || assets == null || body <= 0) {
            Store(serial, -1, until);
            return;
        }
        Store(serial, Pick(assets, serial, body, war, original), until);
    }

    static int Pick(Assets assets, uint serial, int body, bool war, int original) {
        EnsureTypes();
        var type = AnimType(body);
        var flags = AnimFlags(body);
        var lowExtended = false;
        if ((flags & 0x20) != 0) {
            lowExtended = true;
            type = 0;
        }
        else if ((flags & 0x40) != 0)
            type = 2;

        var animGroup = 0;
        switch (type) {
            case 0:
            case 1:
                animGroup = 2;
                break;
            case 2:
                animGroup = 1;
                break;
            case 3:
            case 4:
                animGroup = 3;
                break;
        }
        if (animGroup == 0) return original;

        if ((flags & 0x10000) != 0) {
            if (animGroup != 3) {
                // The outer guard already requires peace. The war arm is SetIdleAnimation's 28.
                if (war) return 28;
                return 26;
            }
            // ClassicUO IsGargoyle && IsFlying. IsFlying is flag 0x04 on client 7.0+.
            var ver = UltimaOnline.Current?.Version ?? default;
            var gargoyle = (ver >= ClientVersion.CV_7000 && body == 0x029A) || body == 0x029B;
            var flying = ver >= ClientVersion.CV_7000 && (UOLoginNet.MobileFlags(serial) & 0x04) != 0;
            if (gargoyle && flying)
                return GetValue(0, 2) != 0 ? 66 : 67;
        }

        var first = GetValue(0, 2);
        var group = (int)IdleGroup[animGroup - 1, first];
        if (lowExtended && group == 18) {
            if (!Exists(assets, body, 18) && Exists(assets, body, 17))
                group = assets.ReplacedAction((ushort)body, (ushort)17);
            else
                group = 1;
        }
        if (!Exists(assets, body, group)) {
            first = first == 0 ? 1 : 0;
            group = IdleGroup[animGroup - 1, first];
            if (!Exists(assets, body, group)) return original;
        }
        return group;
    }

    static bool Exists(Assets assets, int body, int group) =>
        assets.TryBodyFrame(body, group, 0, 0, out _, out _, out _, out _, out _);

    static void Store(uint serial, int group, long until) {
        Rows[serial] = new IdleRow { Group = group, Until = until, MaxFrame = -1 };
        UOLoginNet.NoteIdle(serial, group, until);
    }

    static byte AnimType(int body) => Types.TryGetValue(body, out var row) ? row.type : (byte)0;

    static uint AnimFlags(int body) => Types.TryGetValue(body, out var row) ? row.flags : 0;

    /// <summary>
    /// ClassicUO ItemView.DrawCorpse calls GetDeathAction without isRunning, so that argument stays false.
    /// A sea monster returns 8. Assets.DeathGroup keeps isRunning true for the 0xAF path.
    /// Flag 0x40 forces animal, then flag 0x20 forces monster. The result is not run through ReplacedAction.
    /// </summary>
    public static byte CorpseDeathGroup(int body, bool second) {
        EnsureTypes();
        var flags = AnimFlags(body);
        var type = AnimType(body);
        if ((flags & 0x40) != 0) type = 2;
        if ((flags & 0x20) != 0) type = 0;
        switch (type) {
            case 2:
                if ((flags & 0x02) != 0 || (flags & 0x08) != 0) return 2;
                if ((flags & 0x10000) != 0) return second ? (byte)3 : (byte)2;
                return second ? (byte)12 : (byte)8;
            case 1:
                return 8;
            case 0:
                return second ? (byte)3 : (byte)2;
            case 3:
            case 4:
                return second ? (byte)22 : (byte)21;
        }
        return 0;
    }

    // Assets.LoadMobTypes. The same mobtypes.txt rows, including the found bit.
    static void EnsureTypes() {
        if (TypesLoaded) return;
        var root = UltimaOnline.Current?.ClientPath;
        if (string.IsNullOrEmpty(root)) return;
        TypesLoaded = true;
        var path = Path.Combine(root, "mobtypes.txt");
        if (!File.Exists(path)) return;
        foreach (var raw in File.ReadAllLines(path)) {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#' || !char.IsDigit(line[0])) continue;
            var hash = line.IndexOf('#');
            if (hash >= 0) line = line.Substring(0, hash).Trim();
            var parts = line.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;
            var id = int.Parse(parts[0]);
            var name = parts[1].ToLowerInvariant();
            byte type = name switch {
                "monster" => 0,
                "sea_monster" => 1,
                "animal" => 2,
                "human" => 3,
                "equipment" => 4,
                _ => 255,
            };
            if (type == 255) continue;
            var number = uint.Parse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Types[id] = (type, 0x80000000 | number);
        }
    }
}
