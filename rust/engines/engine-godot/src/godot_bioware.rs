// PORT-SOURCE: Engines/GameX.Engine.Godot/Godot_Bioware.cs
// PORT-SHA: cc74bfbade97d51e
// PORT-STATUS: partial
//
// A WED becomes one summary node. One child per PVRZ page. There is no Godot `Mesh`.

pub mod godot_wed_object_builder {
    use std::any::Any;
    use std::io::{Error, ErrorKind};

    use gamex_bioware::engines::wed_object_builder;
    use gamex_bioware::formats::wed::binary::Binary_Wed;

    use crate::godot_render::GodotBuiltNode;

    /// C# `GodotWedObjectBuilder.BuildObject`, without a Godot `Node3D`.
    pub fn buildObject(path: &(dyn Any + Send + Sync)) -> Result<GodotBuiltNode, Error> {
        let wed = path.downcast_ref::<Binary_Wed>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Wed"))?;
        let data = wed_object_builder::toGeometry(wed);
        let vertexCount = data.Vertices.len();
        let mut children = Vec::with_capacity(data.Submeshes.len());
        for sub in &data.Submeshes {
            children.push(GodotBuiltNode { Name: format!("tex{}", sub.Page), VertexCount: vertexCount, SubmeshCount: 1, Children: Vec::new() });
        }
        Ok(GodotBuiltNode { Name: "wed".to_string(), VertexCount: vertexCount, SubmeshCount: data.Submeshes.len(), Children: children })
    }
}
