// PORT-SOURCE: Apps/GameX.App.Explorer/Controls/AppGfxControl.cs
// PORT-SHA: 8cdb9ab75bc3c650
// PORT-STATUS: done
//
// PARTIAL PORT: only `AppOpenGLControl`. The Godot, O3de, Ogre, Sdl, Stride,
// Unity and Unreal controls wait on a host. Their OpenX files under
// `engines/wpf-control` are placeholders (`NOT PORTED — WPF has no Rust
// counterpart`), so a wrapper around those files would not draw.
//
// C#'s `OpenGLRenderer.CreateRenderer(this, EngineX.Gfx, Source, Value, Type)`
// reads the control's bound properties; here they're the arguments.
// C#'s `ShellState.Create` argument has no use in the OpenGL control.
// `AppOpenGLControl` holds `EginX` around OpenGL. C# does the same for Vulkan,
// Raylib, bgfx, wgpu, Diligent, and SDL. SDL is the 2D canvas host. Those six
// have no Rust control. Framework controls do not.

use std::sync::{Arc, Mutex};
use gamex::meta::Tag;
use gamex_engine_opengl::open_gl_render::OpenGLRenderer;
use openx::engine::EngineX;
use openx_engine_opengl::engine_open_gl::OpenGLEngine;
use openx_engine_opengl::EginX;
use openx_poly::core::SourceRef;
use openx_wpf_control::open_gl_control::OpenGLControl;

/// AppOpenGLControl
pub struct AppOpenGLControl;

impl AppOpenGLControl {
    pub fn new(source: SourceRef, value: Tag, type_: String) -> Arc<Mutex<OpenGLControl>> {
        let host = EginX::around(Some(OpenGLEngine::This().id));
        OpenGLControl::new(Box::new(move || {
            let _ = &host;
            OpenGLRenderer::createRenderer(None, &EngineX::Gfx().unwrap_or_default(), &source, &value, &type_)
        }))
    }
}
