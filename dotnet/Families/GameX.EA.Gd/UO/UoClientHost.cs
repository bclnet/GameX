using GameX.EA.UO;
using Godot;
using OpenX.Client;
using System;
using System.Threading.Tasks;
using static GameX.FamilyManager;
using GdControl = Godot.Control;

namespace GameX.EA.Gd.UO;

/// <summary>
/// IClientHost used inside the Godot process. App.Client launches GameX.App.Godot.
/// </summary>
public sealed class UoClientHost : IClientHost, ISceneHost {
    public GdControl Canvas { get; }
    public ClientBase Client { get; private set; }
    public SceneBase Scene { get; private set; }

    public UoClientHost(GdControl canvas) => Canvas = canvas;

    public void Dispose() {
        Scene?.Dispose();
        Client?.Dispose();
    }

    public void Run() { }

    public void SetScene(SceneBase scene) {
        Scene?.Dispose();
        Scene = scene;
        UoKeys.Scene = scene;
        Scene?.Load();
    }

    public async Task Start() {
        var archive = GetFamily("EA").GetArchive(FamilyGame.ToUri("UO", null));
        Client = archive.Game.GetClient(new ClientState(archive, Array.Empty<string>(), null));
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
