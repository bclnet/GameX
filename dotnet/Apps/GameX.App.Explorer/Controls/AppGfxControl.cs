using GameX.Engines.Bgfx;
using GameX.Engines.Diligent;
using GameX.Engines.O3de;
using GameX.Engines.Ogre;
using GameX.Engines.OpenGL;
using GameX.Engines.Raylib;
using GameX.Engines.Sdl;
using GameX.Engines.Stride;
using GameX.Engines.Vulkan;
using GameX.Engines.Wgpu;
using OpenX;
using OpenX.Gfx;
using OpenX.Gfx.Egin;
using OpenX.Wpf.Control;

namespace GameX.App.Explorer.Controls;

public class AppOpenGLControl() : OpenGLControl(ShellState.Create) {
    public readonly EginX Host = new(OpenGLEngine.This);
    protected override Renderer CreateRenderer() => OpenGLRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppVulkanControl() : VulkanControl(ShellState.Create) {
    public readonly EginX Host = new(VulkanEngine.This);
    protected override Renderer CreateRenderer() => VulkanRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppRaylibControl() : RaylibControl(ShellState.Create) {
    public readonly EginX Host = new(RaylibEngine.This);
    protected override Renderer CreateRenderer() => RaylibRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppBgfxControl() : BgfxControl(ShellState.Create) {
    public readonly EginX Host = new(BgfxEngine.This);
    protected override Renderer CreateRenderer() => BgfxRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppWgpuControl() : WgpuControl(ShellState.Create) {
    public readonly EginX Host = new(WgpuEngine.This);
    protected override Renderer CreateRenderer() => WgpuRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppDiligentControl() : DiligentControl(ShellState.Create) {
    public readonly EginX Host = new(DiligentEngine.This);
    protected override Renderer CreateRenderer() => DiligentRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppSdlControl() : SdlControl(ShellState.Create) {
    public readonly EginX Host = new(SdlEngine.This);
    protected override Renderer CreateRenderer() => SdlRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppGodotControl() : GodotControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => null; // GodotRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppO3deControl() : O3deControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => O3deRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppOgreControl() : OgreControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => OgreRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppStrideControl() : StrideControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => StrideRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppUnityControl() : UnityControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => null; // UnityRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}

public class AppUnrealControl() : UnrealControl(ShellState.Create) {
    protected override Renderer CreateRenderer() => null; // UnrealRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type);
}
