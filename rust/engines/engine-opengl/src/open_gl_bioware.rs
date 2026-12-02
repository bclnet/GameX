// PORT-SOURCE: Engines/GameX.Engine.OpenGL/OpenGL_Bioware.cs
// PORT-SHA: 5e7d6642201ec3e2
// PORT-STATUS: partial
//
// A WED drawn through the same clip-space mesh OpenGL already uses for a BSP.

pub mod open_gl_wed_object_builder {
    use std::io::{Error, ErrorKind};
    use std::sync::Arc;

    use openx_engine_opengl::engine_open_gl::OpenGLMaterialManager;
    use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};
    use openx_poly::core::{BoxFuture, SourcePath, SourceRef};

    use gamex_bioware::engines::wed_object_builder::{self, WedMesh};
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    /// C# `OpenGLWedObject`. `drawBuilt` packs `Data` the same way it packs a BSP.
    #[derive(Clone)]
    pub struct OpenGLWedObject {
        pub Name: String,
        pub IsStatic: bool,
        pub Data: WedMesh,
        pub Materials: Vec<MaterialStd2Prop>,
    }

    /// C# `OpenGLWedObjectBuilder.BuildObject`.
    pub fn buildObject<'a>(source: &'a SourceRef, path: &'a (dyn std::any::Any + Send + Sync), isStatic: bool, materialManager: &'a mut OpenGLMaterialManager) -> BoxFuture<'a, Result<AnyArc, Error>> {
        Box::pin(async move {
            let wed = path.downcast_ref::<Binary_Wed>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Wed"))?;
            for texturePath in wed_object_builder::getTexturePaths(wed) {
                materialManager.textureManager.preload(source, &SourcePath::from(texturePath));
            }
            let data = wed_object_builder::toGeometry(wed);
            let mut materials = Vec::with_capacity(data.Submeshes.len());
            for sub in &data.Submeshes {
                materials.push(wed_object_builder::toMaterialProp(&sub.Texture));
            }
            let built = OpenGLWedObject { Name: "wed".to_string(), IsStatic: isStatic, Data: data, Materials: materials };
            Ok(Arc::new(built) as AnyArc)
        })
    }
}
