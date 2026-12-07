// PORT-SOURCE: Engines/GameX.Engine.O3de/O3de_Arkane.cs
// PORT-SHA: dc6add4b59444cab
// PORT-STATUS: done
//
// An FTL kept as the shared mesh. Danae is Y-up, so positions stay as stored.
// materialManager may be null. Texture paths are not uploaded.
//
// An FTS map kept as one mesh. Danae is Y-up, so positions stay as stored.
// materialManager may be null. Texture paths are not uploaded.

pub mod o3de_ftl_object_builder {
    use std::any::Any;

    use gamex_arkane::engines::ftl_object_builder;
    use gamex_arkane::formats::danae::binary::Binary_Ftl;

    use crate::o3de_object_holder::O3deObjectHolder;

    /// C# `O3deFtlObjectBuilder.BuildObject`.
    pub fn buildObject(path: &dyn Any, isStatic: bool, materialManager: Option<&dyn Any>) -> O3deObjectHolder {
        let ftl = path.downcast_ref::<Binary_Ftl>().unwrap_or_else(|| panic!("InvalidCastException: Binary_Ftl"));
        let obj = &ftl.Obj;
        let name = if obj.File.is_empty() { "ftl".to_string() } else { obj.File.clone() };
        for texturePath in ftl_object_builder::getTexturePaths(obj) {
            if materialManager.is_some() { let _ = texturePath; }
        }
        let mesh = ftl_object_builder::toGeometry(obj);
        let mut materials = Vec::with_capacity(mesh.Submeshes.len());
        for sub in &mesh.Submeshes {
            let tex = obj.Textures.as_ref().and_then(|ts| {
                if sub.TexId >= 0 && (sub.TexId as usize) < ts.len() { Some(&ts[sub.TexId as usize]) } else { None }
            });
            materials.push(ftl_object_builder::toMaterialProp(tex));
        }
        O3deObjectHolder {
            Name: name,
            IsStatic: isStatic,
            Mesh: Box::new(mesh),
            Materials: materials,
            Groups: ftl_object_builder::groupPositions(obj),
        }
    }
}

pub mod o3de_fts_object_builder {
    use std::any::Any;

    use gamex_arkane::engines::fts_object_builder;
    use gamex_arkane::formats::danae::binary::Binary_Fts;

    use crate::o3de_object_holder::O3deObjectHolder;

    /// C# `O3deFtsObjectBuilder.BuildObject`.
    pub fn buildObject(path: &dyn Any, isStatic: bool, materialManager: Option<&dyn Any>) -> O3deObjectHolder {
        let fts = path.downcast_ref::<Binary_Fts>().unwrap_or_else(|| panic!("InvalidCastException: Binary_Fts"));
        let level = &fts.Level;
        let name = "fts".to_string();
        for texturePath in fts_object_builder::getTexturePaths(level) {
            if materialManager.is_some() { let _ = texturePath; }
        }
        let mesh = fts_object_builder::toGeometry(level);
        let mut materials = Vec::with_capacity(mesh.Submeshes.len());
        for sub in &mesh.Submeshes {
            let tex = level.Textures.as_ref().and_then(|ts| {
                if sub.TexId >= 0 && (sub.TexId as usize) < ts.len() { Some(&ts[sub.TexId as usize]) } else { None }
            });
            materials.push(fts_object_builder::toMaterialProp(tex, sub.Type));
        }
        O3deObjectHolder {
            Name: name,
            IsStatic: isStatic,
            Mesh: Box::new(mesh),
            Materials: materials,
            Groups: fts_object_builder::scenePositions(level),
        }
    }
}

pub mod o3de_bsp_object_builder {
    use std::any::Any;

    use gamex_zenimax::engines::bsp_object_builder;
    use gamex_zenimax_idtech::formats::idtech::binary::Binary_BspX;

    use crate::o3de_object_holder::O3deObjectHolder;

    /// Quake BSP. Z-up is swapped in `toGeometry`.
    pub fn buildObject(path: &dyn Any, isStatic: bool, materialManager: Option<&dyn Any>) -> O3deObjectHolder {
        let bsp = path.downcast_ref::<Binary_BspX>().unwrap_or_else(|| panic!("InvalidCastException: Binary_BspX"));
        for texturePath in bsp_object_builder::getTexturePaths(bsp) {
            if materialManager.is_some() { let _ = texturePath; }
        }
        let mesh = bsp_object_builder::toGeometry(bsp);
        let level = bsp.level();
        let mut materials = Vec::with_capacity(mesh.Submeshes.len());
        for sub in &mesh.Submeshes {
            let prop = level.and_then(|l| if sub.TexId >= 0 { l.Textures.get(sub.TexId as usize) } else { None }).map(bsp_object_builder::toMaterialProp).unwrap_or_default();
            materials.push(prop);
        }
        O3deObjectHolder {
            Name: "bsp".to_string(),
            IsStatic: isStatic,
            Mesh: Box::new(mesh),
            Materials: materials,
            Groups: Vec::new(),
        }
    }
}
