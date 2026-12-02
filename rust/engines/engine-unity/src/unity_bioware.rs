// PORT-SOURCE: Engines/GameX.Engine.Unity/Unity_Bioware.cs
// PORT-SHA: 711a5b4ac18112c8
// PORT-STATUS: partial
//
// Not ported: UnityEngine (`GameObject`, `Mesh`, `MeshFilter`, `MeshRenderer`).
// The summary is the shared WED mesh. Cells sit on the XY plane.

pub mod unity_wed_object_builder {
    use std::any::Any;
    use std::io::{Error, ErrorKind};

    use gamex_bioware::engines::wed_object_builder;
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    use crate::unity_render::UnityObjectSummary;

    /// C# `UnityWedObjectBuilder.BuildObject`, without a Unity `GameObject`.
    pub fn buildObject(path: &(dyn Any + Send + Sync)) -> Result<UnityObjectSummary, Error> {
        let wed = path.downcast_ref::<Binary_Wed>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Wed"))?;
        let data = wed_object_builder::toGeometry(wed);
        Ok(UnityObjectSummary {
            Name: "wed".to_string(),
            VertexCount: data.Vertices.len(),
            SubmeshCount: data.Submeshes.len(),
            GroupNames: Vec::new(),
        })
    }
}
