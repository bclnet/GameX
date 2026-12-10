// PORT-SOURCE: Engines/GameX.Engine.OpenGL/OpenGL_Crystal.cs
// PORT-SHA: 7264238dce5bfb05
// PORT-STATUS: done
//
// A Soul Reaver model kept as the shared mesh. Positions stay as stored.
// Rust has no Mirage crate, and this file is the OpenGL host.

use std::io::{Error, ErrorKind};
use std::sync::Arc;

use openx_engine_opengl::engine_open_gl::OpenGLMaterialManager;
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};
use openx_poly::core::{BoxFuture, SourcePath, SourceRef};

use gamex_crystal::engines::srm_object_builder::{self, SrmMesh};
use gamex_crystal::formats::binary::Binary_Srm;

/// C# `OpenGLSrmObject`.
pub struct OpenGLSrmObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Data: SrmMesh,
    pub Materials: Vec<MaterialStd2Prop>,
}

pub mod open_gl_srm_object_builder {
    use super::*;

    /// Builds a model the same way `open_gl_mod_object_builder::buildObject` builds an MDK2 model.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let srm = path.downcast_ref::<Binary_Srm>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Srm"))?;
            for texturePath in srm_object_builder::getTexturePaths(srm) {
                materialManager.textureManager.preload(source, &SourcePath::from(texturePath));
            }
            let data = srm_object_builder::toGeometry(srm);
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(srm_object_builder::toMaterialProp(srm, sub.MatId));
            }
            let built = OpenGLSrmObject { Name: "srm".to_string(), IsStatic: isStatic, Data: data, Materials: materials };
            Ok(Arc::new(built) as AnyArc)
        })
    }
}
