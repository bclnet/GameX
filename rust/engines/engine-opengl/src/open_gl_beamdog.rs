// PORT-SOURCE: Engines/GameX.Engine.OpenGL/OpenGL_Beamdog.cs
// PORT-SHA: 9ee0e26b890ac489
// PORT-STATUS: done
//
// An MDK2 model kept as the shared mesh. Positions stay as stored.
// Rust has no Mirage crate, and this file is the OpenGL host.

use std::io::{Error, ErrorKind};
use std::sync::Arc;

use openx_engine_opengl::engine_open_gl::OpenGLMaterialManager;
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};
use openx_poly::core::{BoxFuture, SourcePath, SourceRef};

use gamex_beamdog::engines::mod_object_builder::{self, ModMesh};
use gamex_beamdog::formats::binary::Binary_Mod;

/// C# `OpenGLModObject`.
pub struct OpenGLModObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Data: ModMesh,
    pub Materials: Vec<MaterialStd2Prop>,
}

pub mod open_gl_mod_object_builder {
    use super::*;

    /// Builds a model the same way `open_gl_bsp_object_builder::buildObject` builds a BSP.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let mod_ = path.downcast_ref::<Binary_Mod>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Mod"))?;
            for texturePath in mod_object_builder::getTexturePaths(mod_) {
                materialManager.textureManager.preload(source, &SourcePath::from(texturePath));
            }
            let data = mod_object_builder::toGeometry(mod_);
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(mod_object_builder::toMaterialProp(mod_, sub.MatId));
            }
            let built = OpenGLModObject { Name: "mod".to_string(), IsStatic: isStatic, Data: data, Materials: materials };
            Ok(Arc::new(built) as AnyArc)
        })
    }
}
