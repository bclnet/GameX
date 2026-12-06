// PORT-SOURCE: Families/GameX.EA/Bioware/Engines/WedObjectBuilder.cs
// PORT-SHA: dce3d89ed46d97fd
// PORT-STATUS: partial
//
// Shared Infinity WED mesh. Cells sit on the XY plane. One quad per cell, one
// submesh per PVRZ page. UVs address the 1024 page. Page -1 is left out.

use std::collections::HashMap;
use std::sync::Arc;

use glam::{Vec2, Vec3};
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};

use crate::bioware::formats::wed::binary::{pageFile, Binary_Wed, PageSize, Tile};

#[derive(Clone)]
pub struct WedSubmesh {
    pub Page: i32,
    pub Texture: String,
    pub Triangles: Vec<i32>,
}

#[derive(Clone, Default)]
pub struct WedMesh {
    pub Vertices: Vec<Vec3>,
    pub Normals: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Submeshes: Vec<WedSubmesh>,
}

pub fn getTexturePaths(wed: &Binary_Wed) -> Vec<String> {
    wed.Pages.iter().filter_map(|p| p.clone()).filter(|p| !p.is_empty()).collect()
}

pub fn toMaterialProp(texture: &str) -> MaterialStd2Prop {
    let mut mp = MaterialStd2Prop::default();
    if !texture.is_empty() { mp.std.textures.insert("Main".to_string(), Arc::new(texture.to_string()) as AnyArc); }
    mp
}

pub fn toGeometry(wed: &Binary_Wed) -> WedMesh {
    if wed.Tiles.is_empty() || wed.Width <= 0 || wed.Height <= 0 { return WedMesh::default(); }
    let mut vertices = Vec::new();
    let mut normals = Vec::new();
    let mut uvs = Vec::new();
    let mut tris: HashMap<i32, Vec<i32>> = HashMap::new();
    let mut order = Vec::new();
    let normal = Vec3::new(0.0, 0.0, 1.0);
    let page = PageSize as f32;
    let tile = Tile as f32;
    for ty in 0..wed.Height {
        for tx in 0..wed.Width {
            let cell = wed.Tiles[(ty * wed.Width + tx) as usize];
            if cell.Page < 0 { continue; }
            if !tris.contains_key(&cell.Page) { order.push(cell.Page); }
            let list = tris.entry(cell.Page).or_default();
            let b = vertices.len() as i32;
            let x0 = tx as f32 * tile;
            let y0 = ty as f32 * tile;
            vertices.push(Vec3::new(x0, y0, 0.0));
            vertices.push(Vec3::new(x0 + tile, y0, 0.0));
            vertices.push(Vec3::new(x0 + tile, y0 + tile, 0.0));
            vertices.push(Vec3::new(x0, y0 + tile, 0.0));
            for _ in 0..4 { normals.push(normal); }
            let u0 = cell.X as f32 / page;
            let v0 = cell.Y as f32 / page;
            let u1 = (cell.X as f32 + tile) / page;
            let v1 = (cell.Y as f32 + tile) / page;
            uvs.push(Vec2::new(u0, v0));
            uvs.push(Vec2::new(u1, v0));
            uvs.push(Vec2::new(u1, v1));
            uvs.push(Vec2::new(u0, v1));
            list.extend_from_slice(&[b, b + 1, b + 2, b, b + 2, b + 3]);
        }
    }
    order.sort();
    let mut sub = Vec::with_capacity(order.len());
    for id in order {
        let texture = wed.Pages.get(id as usize).and_then(|p| p.clone()).filter(|p| !p.is_empty()).unwrap_or_else(|| pageFile(&wed.Tileset, id));
        sub.push(WedSubmesh { Page: id, Texture: texture, Triangles: tris.remove(&id).unwrap_or_default() });
    }
    WedMesh { Vertices: vertices, Normals: normals, UVs: uvs, Submeshes: sub }
}
