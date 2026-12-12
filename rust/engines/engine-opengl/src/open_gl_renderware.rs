// PORT-SOURCE: Engines/GameX.Engine.OpenGL/OpenGL_RenderWare.cs
// PORT-SHA: 61c93d83d49f8582
// PORT-STATUS: partial
//
// A RenderWare clump kept as the shared mesh. Positions are in world space.
// C# DrawGl samples the dictionary face. This file only stamps the dictionary name.
// Cargo is not on this machine, so this file was not compiled.

use std::io::{Error, ErrorKind};
use std::sync::Arc;

use openx_engine_opengl::engine_open_gl::OpenGLMaterialManager;
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};
use openx_poly::core::{BoxFuture, SourcePath, SourceRef};

use gamex::binary::BinaryArchive;
use gamex_ea::criterion::engines::dff_object_builder::{self, DffMesh};
use gamex_ea::criterion::engines::txd_lookup;
use gamex_ea::criterion::formats::renderware::binary::Binary_Dff;
use openx_poly::core::ISource;

/// C# `OpenGLDffObject`.
pub struct OpenGLDffObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Data: DffMesh,
    pub Materials: Vec<MaterialStd2Prop>,
}

pub mod open_gl_dff_object_builder {
    use super::*;

    /// Builds a model the same way `open_gl_mod_object_builder::buildObject` builds an MDK2 mesh.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let dff = path.downcast_ref::<Binary_Dff>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Dff"))?;
            for texturePath in dff_object_builder::getTexturePaths(dff) {
                materialManager.textureManager.preload(source, &SourcePath::from(texturePath));
            }
            let mut data = dff_object_builder::toGeometry(dff);
            let map = match source.asAny().downcast_ref::<BinaryArchive>() {
                Some(arc) => txd_lookup::models(arc),
                None => std::collections::HashMap::new(),
            };
            let txd = txd_lookup::forModel(&map, &txd_lookup::stem(&dff.BinPath));
            txd_lookup::stamp(&mut data, &txd);
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(dff_object_builder::toMaterialProp(&data, sub.MatId));
            }
            let built = OpenGLDffObject { Name: "dff".to_string(), IsStatic: isStatic, Data: data, Materials: materials };
            Ok(Arc::new(built) as AnyArc)
        })
    }
}

/// One opened IPL placed from models/gta3.img. Load stamps each dictionary. C# samples that face. This builder has no GL upload.
pub mod open_gl_ipl_object_builder {
    use super::*;
    use gamex::binary::BinaryArchive;
    use gamex_ea::criterion::engines::ipl_object_builder;
    use gamex_ea::criterion::formats::renderware::binary::Binary_Ipl;
    use openx_poly::core::ISource;

    /// C# `OpenGLIplObjectBuilder.BuildObject`. A source that is not the archive returns an empty mesh.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, _materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let ipl = path.downcast_ref::<Binary_Ipl>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Ipl"))?;
            let data = match source.asAny().downcast_ref::<BinaryArchive>() {
                Some(arc) => ipl_object_builder::load(arc, ipl),
                None => DffMesh::default(),
            };
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(dff_object_builder::toMaterialProp(&data, sub.MatId));
            }
            let built = OpenGLDffObject { Name: "ipl".to_string(), IsStatic: isStatic, Data: data, Materials: materials };
            Ok(Arc::new(built) as AnyArc)
        })
    }
}
