using GameX.Uncore.Formats;
using OpenX;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace GameX.App.Explorer.Views;

/// <summary>
/// Hosts <see cref="MediaPlayer"/> in the Windows Media Player control.
/// </summary>
public partial class VideoRenderer : UserControl {
    MediaPlayer Player;
    WmpAx Ax;

    public VideoRenderer() {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(object), typeof(VideoRenderer), new PropertyMetadata((d, e) => (d as VideoRenderer).Open()));
    public static readonly DependencyProperty FormatProperty = DependencyProperty.Register(nameof(Format), typeof(string), typeof(VideoRenderer), new PropertyMetadata((d, e) => (d as VideoRenderer).Open()));

    public object Value {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Format {
        get => GetValue(FormatProperty) as string;
        set => SetValue(FormatProperty, value);
    }

    void OnLoaded(object sender, RoutedEventArgs e) {
        try {
            if (Ax == null) {
                Ax = new WmpAx();
                Ax.Dock = System.Windows.Forms.DockStyle.Fill;
                Host.Child = Ax;
                Ax.CreateControl();
            }
            Open();
        }
        catch (Exception ex) { Log.Exception(ex); }
    }

    void OnUnloaded(object sender, RoutedEventArgs e) {
        Player?.Dispose();
        Player = null;
    }

    void Open() {
        if (!IsLoaded || Ax == null || Value is not Stream data) return;
        try {
            Player?.Dispose();
            Player = new MediaPlayer(Ax.Player);
            Player.Open(data, Format);
        }
        catch (Exception ex) { Log.Exception(ex); }
    }
}

sealed class WmpAx : System.Windows.Forms.AxHost {
    public WmpAx() : base("6BF52A52-394A-11d3-B153-00C04F79FAA6") { }
    public object Player => GetOcx();
}
