// PORT-SOURCE: Engines/GameX.Engine.EginX/EginX_Bioware.cs
// PORT-SHA: b0b54748bdfc7ed3
// PORT-STATUS: partial
//
// A WED kept as the shared mesh. The EginX runtime is not built yet, so nothing is uploaded.

pub mod egin_x_wed_object_builder {
    use std::any::Any;

    use gamex_bioware::engines::wed_object_builder;
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    use crate::egin_x_object_holder::EginXObjectHolder;

    /// C# `EginXWedObjectBuilder.BuildObject`.
    pub fn buildObject(path: &dyn Any, isStatic: bool, materialManager: Option<&dyn Any>) -> EginXObjectHolder {
        let wed = path.downcast_ref::<Binary_Wed>().unwrap_or_else(|| panic!("InvalidCastException: Binary_Wed"));
        for texturePath in wed_object_builder::getTexturePaths(wed) {
            if materialManager.is_some() { let _ = texturePath; }
        }
        let mesh = wed_object_builder::toGeometry(wed);
        let mut materials = Vec::with_capacity(mesh.Submeshes.len());
        for sub in &mesh.Submeshes {
            materials.push(wed_object_builder::toMaterialProp(&sub.Texture));
        }
        EginXObjectHolder {
            Name: "wed".to_string(),
            IsStatic: isStatic,
            Mesh: Box::new(mesh),
            Materials: materials,
            Groups: Vec::new(),
        }
    }
}
