// PORT-SOURCE: Families/GameX.Embracer/Beamdog/Engines/ModObjectBuilder.cs
// PORT-SHA: 6e209d0ddc294eee
// PORT-STATUS: done
//
// Shared MDK2 mesh. Positions stay as stored. Normals are the triangle crosses.

use std::sync::Arc;

use glam::{Vec2, Vec3};
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};

use crate::beamdog::formats::binary::Binary_Mod;

/// C# `ModObjectBuilder.ModSubmesh`.
#[derive(Debug, Clone)]
pub struct ModSubmesh {
    pub MatId: i32,
    pub Triangles: Vec<i32>,
}

/// C# `ModObjectBuilder.ModMesh`.
#[derive(Debug, Clone, Default)]
pub struct ModMesh {
    pub Vertices: Vec<Vec3>,
    pub Normals: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Submeshes: Vec<ModSubmesh>,
}

/// C# `GetTexturePaths`.
pub fn getTexturePaths(mod_: &Binary_Mod) -> Vec<String> {
    let mut r = Vec::new();
    for path in &mod_.Textures {
        if !path.is_empty() { r.push(path.clone()); }
    }
    r
}

/// C# `ToMaterialProp`.
pub fn toMaterialProp(mod_: &Binary_Mod, matId: i32) -> MaterialStd2Prop {
    let mut mp = MaterialStd2Prop::default();
    if matId >= 0 {
        if let Some(path) = mod_.Textures.get(matId as usize) {
            if !path.is_empty() { mp.std.textures.insert("Main".to_string(), Arc::new(path.clone()) as AnyArc); }
        }
    }
    mp
}

/// C# `ToGeometry`. A triangle whose index is out of range is skipped.
pub fn toGeometry(mod_: &Binary_Mod) -> ModMesh {
    let verts = mod_.Positions.clone();
    let uvs = mod_.UVs.clone();
    let indices = &mod_.Indices;
    let mut normals = vec![Vec3::ZERO; verts.len()];
    let mut ranges = mod_.Ranges.clone();
    if ranges.is_empty() && !indices.is_empty() { ranges = vec![(0, indices.len() as i32)]; }
    let matCount = mod_.Materials.len() as i32;
    let mut subs = Vec::new();
    for (m, (start, count)) in ranges.iter().copied().enumerate() {
        if count <= 0 || start < 0 || start as i64 + count as i64 > indices.len() as i64 { continue; }
        let tris: Vec<i32> = indices[start as usize..(start + count) as usize].to_vec();
        let mut i = 0;
        while i + 2 < count {
            let a = tris[i as usize];
            let b = tris[(i + 1) as usize];
            let c = tris[(i + 2) as usize];
            i += 3;
            if (a as usize) >= verts.len() || (b as usize) >= verts.len() || (c as usize) >= verts.len() { continue; }
            let n = (verts[b as usize] - verts[a as usize]).cross(verts[c as usize] - verts[a as usize]);
            normals[a as usize] += n;
            normals[b as usize] += n;
            normals[c as usize] += n;
        }
        let matId = if (m as i32) < matCount { m as i32 } else { 0 };
        subs.push(ModSubmesh { MatId: matId, Triangles: tris });
    }
    for n in &mut normals {
        let len = n.length();
        if len > 1e-8 { *n /= len; }
    }
    ModMesh { Vertices: verts, Normals: normals, UVs: uvs, Submeshes: subs }
}
