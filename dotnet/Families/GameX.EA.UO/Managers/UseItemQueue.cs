// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

public sealed class UseItemQueue {
    readonly Deque<uint> _actions = new Deque<uint>();
    long _timer;
    readonly World _world;

    public UseItemQueue(World world) {
        _timer = Time.Ticks + 1000;
        _world = world;
    }

    public void Update() {
        if (_timer < Time.Ticks) {
            _timer = Time.Ticks + 1000;

            if (_actions.Count == 0) {
                return;
            }

            uint serial = _actions.RemoveFromFront();

            object entity = null;
            if (SerialHelper.IsMobile(serial)) {
                if (_world.Mobiles.TryGetValue(serial, out object mobile)) {
                    entity = mobile;
                }
            }
            else if (_world.Items.TryGetValue(serial, out object item)) {
                entity = item;
            }
            // ClassicUO World.Get finds a contained item. World.Items is ground, worn, and one backpack level.
            else if (UOLoginNet.HasItem(serial)) {
                entity = serial;
            }

            if (entity != null) {
                if (SerialHelper.IsMobile(serial)) {
                    serial |= 0x8000_0000;
                }

                // ClassicUO GameActions.DoubleClick. The mobile bit is already set, so this serial is not a mobile.
                UOLoginNet.Send(OutgoingPackets.Send_DoubleClick(serial));

                _world.Macros.NoteLastObject(serial);
                ushort body = 0;
                if (_world.Mobiles.TryGetValue(serial, out object raw) && raw is Mobile mobile) {
                    body = mobile.Body;
                }
                else if (serial == UOLoginNet.PlayerSerial) {
                    body = UOLoginNet.PlayerBody;
                }

                if (SerialHelper.IsItem(serial) || (SerialHelper.IsMobile(serial) && MacroManager.Human(body))) {
                    if (SerialHelper.IsMobile(serial)) {
                        _world.TargetManager.NewTargetSystemSerial = serial;
                    }
                }
            }
        }
    }

    public void Add(uint serial) {
        foreach (uint s in _actions) {
            if (serial == s) {
                return;
            }
        }

        _actions.AddToBack(serial);
    }

    public void Clear() {
        _actions.Clear();
    }

    public void ClearCorpses() {
        for (int i = 0; i < _actions.Count; i++) {
            if (!_world.Items.TryGetValue(_actions[i], out object entity) || entity == null) {
                continue;
            }

            if (entity is Item item && item.IsCorpse) {
                _actions.RemoveAt(i--);
            }
        }
    }
}
