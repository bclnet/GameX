// PORT-SOURCE: Families/GameX.Embracer/Engines/SrmObjectBuilder.cs
// PORT-SHA: be5a2d8a5be8e6f1
// PORT-STATUS: done
//
// Shared mesh for a Soul Reaver model. Positions stay as stored. Normals are the triangle crosses.

use std::sync::Arc;

use glam::{Vec2, Vec3};
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};

use crate::crystal::formats::binary::Binary_Srm;

/// C# `SrmObjectBuilder.SrmSubmesh`.
#[derive(Debug, Clone)]
pub struct SrmSubmesh {
    pub MatId: i32,
    pub Triangles: Vec<i32>,
}

/// C# `SrmObjectBuilder.SrmMesh`.
#[derive(Debug, Clone, Default)]
pub struct SrmMesh {
    pub Vertices: Vec<Vec3>,
    pub Normals: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Submeshes: Vec<SrmSubmesh>,
}

/// C# `GetTexturePaths`.
pub fn getTexturePaths(srm: &Binary_Srm) -> Vec<String> {
    let mut r = Vec::new();
    for path in &srm.Textures {
        if !path.is_empty() { r.push(path.clone()); }
    }
    r
}

/// C# `ToMaterialProp`.
pub fn toMaterialProp(srm: &Binary_Srm, matId: i32) -> MaterialStd2Prop {
    let mut mp = MaterialStd2Prop::default();
    if matId >= 0 {
        if let Some(path) = srm.Textures.get(matId as usize) {
            if !path.is_empty() { mp.std.textures.insert("Main".to_string(), Arc::new(path.clone()) as AnyArc); }
        }
    }
    mp
}

/// C# `ToGeometry`. A triangle whose index is out of range is skipped.
pub fn toGeometry(srm: &Binary_Srm) -> SrmMesh {
    let verts = srm.Positions.clone();
    let uvs = srm.UVs.clone();
    let indices = &srm.Indices;
    let mut normals = vec![Vec3::ZERO; verts.len()];
    let mut ranges = srm.Ranges.clone();
    if ranges.is_empty() && !indices.is_empty() { ranges = vec![(0, indices.len() as i32)]; }
    let matCount = srm.Materials.len() as i32;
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
        subs.push(SrmSubmesh { MatId: matId, Triangles: tris });
    }
    for n in &mut normals {
        let len = n.length();
        if len > 1e-8 { *n /= len; }
    }
    SrmMesh { Vertices: verts, Normals: normals, UVs: uvs, Submeshes: subs }
}
