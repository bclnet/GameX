// PORT-SOURCE: Families/GameX.EA/Engines/DffObjectBuilder.cs
// PORT-SHA: 46a30bab237dd497
// PORT-STATUS: partial
//
// Shared mesh for a RenderWare clump. A child frame is parent * child.
// v' = right * v.x + up * v.y + at * v.z + pos. Each atomic copies its geometry.
// Cargo is not on this machine, so this file was not compiled. C# nested Frame is `DffFrame`.

use std::collections::HashMap;
use std::sync::Arc;

use glam::{Vec2, Vec3};
use openx_gfx::gfx::{AnyArc, MaterialStd2Prop};

use crate::criterion::formats::renderware::binary::{Binary_Dff, DffFrame};

/// C# `DffObjectBuilder.DffSubmesh`.
#[derive(Clone, Debug)]
pub struct DffSubmesh {
    pub MatId: i32,
    pub Triangles: Vec<i32>,
    pub Texture: String,
    pub Txd: String,
}

/// C# `DffObjectBuilder.DffMesh`.
#[derive(Clone, Debug, Default)]
pub struct DffMesh {
    pub Vertices: Vec<Vec3>,
    pub Normals: Vec<Vec3>,
    pub UVs: Vec<Vec2>,
    pub Submeshes: Vec<DffSubmesh>,
}

/// C# `DffObjectBuilder.Frame`. A world matrix. It does not alias the reader frame.
#[derive(Clone, Debug)]
pub struct Frame {
    pub Right: Vec3,
    pub Up: Vec3,
    pub At: Vec3,
    pub Pos: Vec3,
}

/// C# `GetTexturePaths`.
pub fn getTexturePaths(dff: &Binary_Dff) -> Vec<String> {
    let mut paths = Vec::new();
    for geom in &dff.Geoms {
        for mat in &geom.Materials {
            if !mat.Texture.is_empty() { paths.push(mat.Texture.clone()); }
        }
    }
    paths
}

/// C# `ToMaterialProp`. `matId` is the index in `mesh.Submeshes`.
pub fn toMaterialProp(mesh: &DffMesh, matId: i32) -> MaterialStd2Prop {
    let mut mp = MaterialStd2Prop::default();
    if matId >= 0 {
        if let Some(sub) = mesh.Submeshes.get(matId as usize) {
            if !sub.Texture.is_empty() { mp.std.textures.insert("Main".to_string(), Arc::new(sub.Texture.clone()) as AnyArc); }
        }
    }
    mp
}

/// C# `ToGeometry`. An atomic without the render bit, or an empty geom, is skipped.
pub fn toGeometry(dff: &Binary_Dff) -> DffMesh {
    let world = worlds(&dff.Frames);
    let mut verts = Vec::new();
    let mut norms = Vec::new();
    let mut uvs = Vec::new();
    let mut subs = Vec::new();
    for atomic in &dff.Atomics {
        if (atomic.Flags & 4) == 0 { continue; }
        if atomic.Geom < 0 || (atomic.Geom as usize) >= dff.Geoms.len() || atomic.Frame < 0 || (atomic.Frame as usize) >= world.len() { continue; }
        let geom = &dff.Geoms[atomic.Geom as usize];
        if geom.Positions.is_empty() { continue; }
        let frame = &world[atomic.Frame as usize];
        let baseV = verts.len() as i32;
        for i in 0..geom.Positions.len() {
            verts.push(mulPoint(frame, geom.Positions[i]));
            let n = geom.Normals.get(i).copied().unwrap_or(Vec3::ZERO);
            norms.push(unit(mulDir(frame, n)));
            uvs.push(geom.UVs.get(i).copied().unwrap_or(Vec2::ZERO));
        }
        let nTri = geom.Indices.len() / 3;
        let mut buckets: HashMap<i32, Vec<i32>> = HashMap::new();
        let mut order = Vec::new();
        for t in 0..nTri {
            let mat = geom.MatIds.get(t).copied().unwrap_or(0);
            if !buckets.contains_key(&mat) { order.push(mat); }
            let list = buckets.entry(mat).or_default();
            list.push(baseV + geom.Indices[t * 3]);
            list.push(baseV + geom.Indices[t * 3 + 1]);
            list.push(baseV + geom.Indices[t * 3 + 2]);
        }
        for mat in order {
            let tex = geom.Materials.get(mat as usize).map(|m| m.Texture.clone()).unwrap_or_default();
            subs.push(DffSubmesh { MatId: subs.len() as i32, Triangles: buckets.remove(&mat).unwrap_or_default(), Texture: tex, Txd: String::new() });
        }
    }
    DffMesh { Vertices: verts, Normals: norms, UVs: uvs, Submeshes: subs }
}

/// World frame of each node. A parent outside the list leaves the local matrix.
pub fn worlds(frames: &[DffFrame]) -> Vec<Frame> {
    let mut world: Vec<Option<Frame>> = vec![None; frames.len()];
    for i in 0..frames.len() { worldAt(frames, i, &mut world, 0); }
    world.into_iter().map(|f| f.unwrap_or(Frame { Right: Vec3::X, Up: Vec3::Y, At: Vec3::Z, Pos: Vec3::ZERO })).collect()
}

fn worldAt(frames: &[DffFrame], i: usize, world: &mut [Option<Frame>], depth: usize) -> Frame {
    if let Some(done) = &world[i] { return done.clone(); }
    let local = &frames[i];
    let p = local.Parent;
    let w = if p < 0 || (p as usize) >= frames.len() || p == i as i32 || depth > frames.len() { copyFrame(local) }
        else { mul(&worldAt(frames, p as usize, world, depth + 1), local) };
    world[i] = Some(w.clone());
    w
}

pub fn mul(parent: &Frame, child: &DffFrame) -> Frame {
    Frame { Right: mulDir(parent, child.Right), Up: mulDir(parent, child.Up), At: mulDir(parent, child.At), Pos: mulPoint(parent, child.Pos) }
}

pub fn mulPoint(f: &Frame, v: Vec3) -> Vec3 { f.Right * v.x + f.Up * v.y + f.At * v.z + f.Pos }
pub fn mulDir(f: &Frame, v: Vec3) -> Vec3 { f.Right * v.x + f.Up * v.y + f.At * v.z }

fn copyFrame(f: &DffFrame) -> Frame { Frame { Right: f.Right, Up: f.Up, At: f.At, Pos: f.Pos } }
fn unit(v: Vec3) -> Vec3 { let len = v.length(); if len > 1e-8 { v / len } else { v } }
