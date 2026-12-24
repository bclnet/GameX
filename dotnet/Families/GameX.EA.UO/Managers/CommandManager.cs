// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO CommandManager. The table is info, datetime, hue, and debug.
/// info starts SetTargetClientSide. hue starts HueCommandTarget. OnHueTarget prints the stored hue.
/// </summary>
public sealed class CommandManager {
    readonly Dictionary<string, Action<string[]>> _commands = new();
    readonly World _world;

    /// <summary>ClassicUO CUOEnviroment.Debug. The debug command flips this.</summary>
    public static bool Debug;

    public CommandManager(World world) => _world = world;

    public void Initialize() {
        Register("info", Info);
        Register("datetime", Datetime);
        Register("hue", Hue);
        Register("debug", ToggleDebug);
    }

    public void Register(string name, Action<string[]> callback) {
        name = name.ToLower();
        if (!_commands.ContainsKey(name)) _commands.Add(name, callback);
        else Trace.WriteLine($"Attempted to register command: '{name}' twice.");
    }

    public void UnRegister(string name) {
        name = name.ToLower();
        if (_commands.ContainsKey(name)) _commands.Remove(name);
    }

    public void UnRegisterAll() => _commands.Clear();

    public void Execute(string name, params string[] args) {
        name = name.ToLower();
        if (_commands.TryGetValue(name, out Action<string[]> action)) action.Invoke(args);
        else Trace.WriteLine($"Command: '{name}' not exists");
    }

    public void OnHueTarget(object entity) {
        if (entity != null) {
            if (GraphicOf(entity, out var graphic, out var hue, out var serial, out var x, out var y, out var z)) {
                _world.TargetManager.Target(serial, graphic, x, y, (sbyte)z);
                _world.MessageManager.HandleMessage(null, string.Format("Item ID: {0}\nHue: {1}", graphic, hue), "System", 946, MessageType.Regular, 3, 1, true);
            }
            Mouse.LastLeftButtonClickTime = 0;
        }
        else Mouse.LastLeftButtonClickTime = 0;
    }

    void Info(string[] s) {
        if (UOLoginNet.HasTarget) UOLoginNet.CancelTarget();
        if (_world.TargetManager.IsTargeting) _world.TargetManager.CancelTarget();
        _world.TargetManager.SetTargeting(CursorTarget.SetTargetClientSide, CursorType.Target, TargetType.Neutral);
    }

    void Datetime(string[] s) {
        if (UOLoginNet.PlayerSerial == 0) return;
        _world.MessageManager.HandleMessage(null, string.Format("Current DateTime.Now is {0}", DateTime.Now), "System", 946, MessageType.Regular, 3, 1, true);
    }

    void Hue(string[] s) {
        if (UOLoginNet.HasTarget) UOLoginNet.CancelTarget();
        if (_world.TargetManager.IsTargeting) _world.TargetManager.CancelTarget();
        _world.TargetManager.SetTargeting(CursorTarget.HueCommandTarget, CursorType.Target, TargetType.Neutral);
    }

    void ToggleDebug(string[] s) => Debug = !Debug;

    bool GraphicOf(object entity, out ushort graphic, out ushort hue, out uint serial, out int x, out int y, out int z) {
        if (entity is Mobile mobile) {
            graphic = mobile.Body;
            hue = mobile.Hue;
            serial = mobile.Serial;
            x = mobile.X;
            y = mobile.Y;
            z = mobile.Z;
            return true;
        }
        if (entity is Item item) {
            graphic = item.Graphic;
            hue = item.Hue;
            serial = item.Serial;
            x = item.X;
            y = item.Y;
            z = item.Z;
            return true;
        }
        if (entity is uint id) {
            if (_world.Mobiles.TryGetValue(id, out var mob) && mob is Mobile m) {
                graphic = m.Body;
                hue = m.Hue;
                serial = m.Serial;
                x = m.X;
                y = m.Y;
                z = m.Z;
                return true;
            }
            if (_world.Items.TryGetValue(id, out var it) && it is Item i) {
                graphic = i.Graphic;
                hue = i.Hue;
                serial = i.Serial;
                x = i.X;
                y = i.Y;
                z = i.Z;
                return true;
            }
        }
        graphic = 0;
        hue = 0;
        serial = 0;
        x = y = z = 0;
        return false;
    }
}
