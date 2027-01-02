using GameX.EA.UO;
using Godot;
using OpenX.Client;
using System;
using System.Threading.Tasks;
using GdControl = Godot.Control;

namespace GameX.EA.Gd.UO;

/// <summary>
/// IClientHost used inside the Godot process. App.Client launches GameX.App.Godot.
/// </summary>
public sealed class UoClientHost : IClientHost, ISceneHost {
    public GdControl Canvas { get; }
    public ClientBase Client { get; private set; }
    public SceneBase Scene { get; private set; }
    readonly Func<ClientBase> _client;

    public UoClientHost(GdControl canvas, Func<ClientBase> client = null) {
        Canvas = canvas;
        _client = client;
    }

    public void Dispose() {
        Scene?.Dispose();
        Client?.Dispose();
    }

    public void Run() {
        if (_client == null) return;
        Start(_client).GetAwaiter().GetResult();
    }

    public void SetScene(SceneBase scene) {
        Scene?.Dispose();
        Scene = scene;
        UoKeys.Scene = scene;
        Scene?.Load();
    }

    public async Task Start(Func<ClientBase> create) {
        Client = create();
        Client.Host = this;
        await Client.LoadContent();
    }

    public void Tick() {
        var now = (uint)Godot.Time.GetTicksMsec();
        GlobalTime.Delta = GlobalTime.Ticks == 0 ? 0.016f : (now - GlobalTime.Ticks) / 1000f;
        GlobalTime.Ticks = now;
        UoKeys.Poll();
        GameController.Update(Scene);
        Scene?.Update();
        Scene?.Draw();
        Canvas.QueueRedraw();
    }

    public void Paint() {
        if (GumpArt.Sink is UoGumpArt art) art.Paint(Canvas);
    }
}
