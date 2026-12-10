// PORT-SOURCE: Engines/GameX.Engine.Unity/Unity_Crystal.cs
// PORT-SHA: b05d8c77e3f1cebb
// PORT-STATUS: partial
//
// `buildObject` returns a summary from `gamex_crystal::engines::srm_object_builder`.
// There is no UnityEngine, so this does not build a `GameObject`.

use std::any::Any;
use std::io::{Error, ErrorKind};

use gamex_crystal::engines::srm_object_builder;
use gamex_crystal::formats::binary::Binary_Srm;

use crate::unity_render::UnityObjectSummary;

/// Soul Reaver model, without a Unity `GameObject`. Positions stay as stored.
pub fn buildObject(path: &(dyn Any + Send + Sync)) -> Result<UnityObjectSummary, Error> {
    let srm = path.downcast_ref::<Binary_Srm>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Srm"))?;
    let data = srm_object_builder::toGeometry(srm);
    Ok(UnityObjectSummary {
        Name: "srm".to_string(),
        VertexCount: data.Vertices.len(),
        SubmeshCount: data.Submeshes.len(),
        GroupNames: Vec::new(),
    })
}
