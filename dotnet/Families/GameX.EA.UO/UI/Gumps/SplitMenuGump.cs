// SPDX-License-Identifier: BSD-2-Clause

using GameX.EA.Netcode.UO;

namespace GameX.EA.UO;

/// <summary>
/// ClassicUO split stack. The slider and the text box share one count.
/// OK and Enter lift that slider value. Right-click disposes and does not lift.
/// </summary>
public sealed class SplitMenuGump : Gump {
    bool _firstChange;
    int _lastValue;
    readonly Button _okButton;
    readonly HSliderBar _slider;
    readonly StbTextBox _textBox;
    bool _updating;

    public SplitMenuGump(uint serial) : base(null, serial, serial) {
        // ClassicUO closes when World.Items.Get is null or the item is destroyed. IsDestroyed is not stored.
        if (!UOLoginNet.HasItem(serial)) {
            Dispose();
            return;
        }

        X = UIManager.MouseX - 80;
        Y = UIManager.MouseY - 40;
        CanMove = true;
        AcceptMouseInput = false;
        CanCloseWithRightClick = true;

        GumpPic background = new GumpPic(0, 0, 0x085C, 0) { ContainsByBounds = true };
        Add(background);

        var amount = UOLoginNet.AmountOf(serial);
        Add
        (
            _slider = new HSliderBar
            (
                29,
                16,
                105,
                1,
                amount,
                amount,
                HSliderBarStyle.BlueWidgetNoBar
            )
        );

        _lastValue = _slider.Value;

        Add
        (
            _okButton = new Button(0, 0x085d, 0x085e, 0x085f)
            {
                ButtonAction = ButtonAction.Default,
                X = 102, Y = 37
            }
        );

        Add
        (
            _textBox = new StbTextBox(1, isUnicode: false, hue: 0x0386, maxWidth: 60)
            {
                X = 29, Y = 42,
                Width = 60,
                Height = 20,
                NumbersOnly = true
            }
        );

        _textBox.SetText(amount.ToString());
        _textBox.TextChanged += (sender, args) => { UpdateText(); };
        _textBox.SetKeyboardFocus();
        _slider.ValueChanged += (sender, args) => { UpdateText(); };
    }

    void UpdateText() {
        if (_updating) {
            return;
        }

        _updating = true;

        if (_slider.Value != _lastValue) {
            _textBox.SetText(_slider.Value.ToString());
        }
        else {
            if (_textBox.Text.Length == 0) {
                _slider.Value = _slider.MinValue;
            }
            else if (!int.TryParse(_textBox.Text, out int textValue)) {
                _textBox.SetText(_slider.Value.ToString());
            }
            else {
                if (textValue != _slider.Value) {
                    if (textValue <= _slider.MaxValue) {
                        _slider.Value = textValue;
                    }
                    else {
                        if (!_firstChange) {
                            string last = _textBox.Text[_textBox.Text.Length - 1].ToString();

                            _slider.Value = int.Parse(last);
                            _firstChange = true;
                        }
                        else {
                            _slider.Value = _slider.MaxValue;
                        }

                        _textBox.SetText(_slider.Value.ToString());
                    }
                }
            }
        }

        _lastValue = _slider.Value;

        _updating = false;
    }

    public override void OnButtonClick(int buttonID) {
        if (_okButton != null && buttonID == _okButton.ButtonID) PickUp();
    }

    public override void OnKeyboardReturn(int textID, string text) {
        PickUp();
    }

    void PickUp() {
        if (_slider.Value > 0) {
            // ClassicUO SplitMenuGump.PickUp calls GameActions.PickUp, then Dispose. A dead player does not lift, and the gump still closes.
            if (!PlayerDead()) UOLoginNet.Lift(LocalSerial, _slider.Value);
        }

        Dispose();
    }

    public override void Update() {
        // ClassicUO closes when World.Items.Get is null or the item is destroyed. IsDestroyed is not stored.
        if (!UOLoginNet.HasItem(LocalSerial)) {
            Dispose();
        }

        if (IsDisposed) {
            return;
        }

        base.Update();
    }

    /// <summary>ClassicUO Mobile.IsDead. Ghost graphics, or the 0xBF dead flag.</summary>
    static bool PlayerDead() {
        var body = UOLoginNet.PlayerBody;
        if (body == 0x0192 || body == 0x0193 || body == 0x025F || body == 0x0260 || body == 0x02B6 || body == 0x02B7) return true;
        return UOLoginNet.IsDead(UOLoginNet.PlayerSerial);
    }
}
