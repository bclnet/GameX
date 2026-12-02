// PORT-SOURCE: Engines/GameX.Engine.Stride/Stride_Bioware.cs
// PORT-SHA: f9b6ebedc2b655e6
// PORT-STATUS: partial
//
// A WED kept as the shared mesh. Cells sit on the XY plane. No GPU upload.

pub mod stride_wed_object_builder {
    use std::any::Any;

    use gamex_bioware::engines::wed_object_builder;
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    use crate::stride_object_holder::StrideObjectHolder;

    /// C# `StrideWedObjectBuilder.BuildObject`.
    pub fn buildObject(path: &dyn Any, isStatic: bool, materialManager: Option<&dyn Any>) -> StrideObjectHolder {
        let wed = path.downcast_ref::<Binary_Wed>().unwrap_or_else(|| panic!("InvalidCastException: Binary_Wed"));
        for texturePath in wed_object_builder::getTexturePaths(wed) {
            if materialManager.is_some() { let _ = texturePath; }
        }
        let mesh = wed_object_builder::toGeometry(wed);
        let mut materials = Vec::with_capacity(mesh.Submeshes.len());
        for sub in &mesh.Submeshes {
            materials.push(wed_object_builder::toMaterialProp(&sub.Texture));
        }
        StrideObjectHolder {
            Name: "wed".to_string(),
            IsStatic: isStatic,
            Mesh: Box::new(mesh),
            Materials: materials,
            Groups: Vec::new(),
        }
    }
}
