// PORT-SOURCE: Engines/GameX.Engine.Unity/Unity_RenderWare.cs
// PORT-SHA: 39626e5ce4f1eef4
// PORT-STATUS: partial
//
// `buildObject` returns a summary from `gamex_ea::criterion::engines::dff_object_builder`.
// There is no UnityEngine, so this does not build a `GameObject`.
// Cargo is not on this machine, so this file was not compiled.

use std::any::Any;
use std::io::{Error, ErrorKind};

use gamex_ea::criterion::engines::dff_object_builder;
use gamex_ea::criterion::formats::renderware::binary::Binary_Dff;

use crate::unity_render::UnityObjectSummary;

/// RenderWare clump, without a Unity `GameObject`. Positions are in world space.
pub fn buildObject(path: &(dyn Any + Send + Sync)) -> Result<UnityObjectSummary, Error> {
    let dff = path.downcast_ref::<Binary_Dff>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Dff"))?;
    let data = dff_object_builder::toGeometry(dff);
    Ok(UnityObjectSummary {
        Name: "dff".to_string(),
        VertexCount: data.Vertices.len(),
        SubmeshCount: data.Submeshes.len(),
        GroupNames: Vec::new(),
    })
}
