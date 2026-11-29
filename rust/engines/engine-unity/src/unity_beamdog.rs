// PORT-SOURCE: Engines/GameX.Engine.Unity/Unity_Beamdog.cs
// PORT-SHA: 5ddc8119bd19b1bc
// PORT-STATUS: partial
//
// `buildObject` returns a summary from `gamex_beamdog::engines::mod_object_builder`.
// There is no UnityEngine, so this does not build a `GameObject`.

use std::any::Any;
use std::io::{Error, ErrorKind};

use gamex_beamdog::engines::mod_object_builder;
use gamex_beamdog::formats::binary::Binary_Mod;

use crate::unity_render::UnityObjectSummary;

/// MDK2 model, without a Unity `GameObject`. Positions stay as stored.
pub fn buildObject(path: &(dyn Any + Send + Sync)) -> Result<UnityObjectSummary, Error> {
    let mod_ = path.downcast_ref::<Binary_Mod>().ok_or_else(|| Error::new(ErrorKind::InvalidInput, "InvalidCastException: Binary_Mod"))?;
    let data = mod_object_builder::toGeometry(mod_);
    Ok(UnityObjectSummary {
        Name: "mod".to_string(),
        VertexCount: data.Vertices.len(),
        SubmeshCount: data.Submeshes.len(),
        GroupNames: Vec::new(),
    })
}
