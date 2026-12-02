// Bevy is Rust-only. There is no C# `Bevy_Bioware.cs` and no PORT_MAP row.
// PORT-STATUS: partial
//
// A WED kept as this engine's object. Cells sit on the XY plane. No GPU upload.

use std::any::Any;

use gamex_bioware::engines::wed_object_builder::{self, WedMesh};
use gamex_bioware::formats::wed::binary::Binary_Wed;

use crate::bevy_render::BevyObjectMaterials;

/// Same fields as `BevyBspObject`. The mesh is the shared WED geometry.
pub struct BevyWedObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Mesh: WedMesh,
    pub Materials: BevyObjectMaterials,
}

pub fn buildWed(path: &(dyn Any + Send), isStatic: bool, _materialManager: &(dyn Any + Send)) -> Option<Box<dyn Any + Send>> {
    let wed = path.downcast_ref::<Binary_Wed>()?;
    let mesh = wed_object_builder::toGeometry(wed);
    let paths = wed_object_builder::getTexturePaths(wed);
    let mut props = Vec::with_capacity(mesh.Submeshes.len());
    for sub in &mesh.Submeshes {
        props.push(wed_object_builder::toMaterialProp(&sub.Texture));
    }
    Some(Box::new(BevyWedObject {
        Name: "wed".to_string(),
        IsStatic: isStatic,
        Mesh: mesh,
        Materials: BevyObjectMaterials { Paths: paths, Props: props },
    }))
}
