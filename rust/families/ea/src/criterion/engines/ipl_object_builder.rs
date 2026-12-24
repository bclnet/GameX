// PORT-SOURCE: Families/GameX.EA/Engines/IplObjectBuilder.cs
// PORT-SHA: 65c389141b6173ee
// PORT-STATUS: partial
//
// Places model meshes at IPL instances. Scale is on the model axes, then the quaternion, then the position.
// v' = right * v.x + up * v.y + at * v.z + pos. Normals use the same rotation without the scale.
// Cargo is not on this machine, so this file was not compiled. Status stays partial. C# live_loc is 87.

use std::any::Any;
use std::collections::{HashMap, HashSet};

use glam::{Vec2, Vec3, Vec4};

use gamex::binary::{getResult, Archive};
use gamex::meta::{IHaveMetaInfo, Tag};

use crate::criterion::formats::renderware::binary::{Binary_Dff, Binary_Ipl};

use super::dff_object_builder::{mulDir, mulPoint, toGeometry, DffMesh, DffSubmesh, Frame};
use super::txd_lookup::{self, forModel, stamp};

/// C# `InstanceFrame`. Right, up, and at are the scaled quaternion axes. w is the real part.
pub fn instanceFrame(q: Vec4, scale: Vec3, pos: Vec3) -> Frame {
    let (x, y, z, w) = (q.x, q.y, q.z, q.w);
    let (x2, y2, z2) = (x + x, y + y, z + z);
    let (xx, xy, xz) = (x * x2, x * y2, x * z2);
    let (yy, yz, zz) = (y * y2, y * z2, z * z2);
    let (wx, wy, wz) = (w * x2, w * y2, w * z2);
    Frame {
        Right: Vec3::new(1.0 - (yy + zz), xy + wz, xz - wy) * scale.x,
        Up: Vec3::new(xy - wz, 1.0 - (xx + zz), yz + wx) * scale.y,
        At: Vec3::new(xz + wy, yz - wx, 1.0 - (xx + yy)) * scale.z,
        Pos: pos,
    }
}

/// C# `Load`. Each model is `models/gta3.img:{name}.dff`. A missing archive returns an empty mesh.
pub fn load(source: &dyn Archive, ipl: &Binary_Ipl) -> DffMesh {
    if ipl.Instances.is_empty() { return DffMesh::default(); }
    let mut names = Vec::new();
    let mut seen = HashSet::new();
    for inst in &ipl.Instances {
        if inst.Model.is_empty() { continue; }
        if seen.insert(inst.Model.to_lowercase()) { names.push(inst.Model.clone()); }
    }
    let map = txd_lookup::models(source);
    let mut loaded: HashMap<String, Option<DffMesh>> = HashMap::new();
    for name in &names { loaded.insert(name.to_lowercase(), model(source, name, &map)); }
    place(ipl, |n| loaded.get(&n.to_lowercase()).and_then(|m| m.clone()))
}

fn model(source: &dyn Archive, name: &str, map: &HashMap<String, String>) -> Option<DffMesh> {
    let path = Tag::Str(format!("models/gta3.img:{name}.dff"));
    if !source.contains(&path).unwrap_or(false) { return None; }
    let Ok(asset) = getResult(source.getAsset(&path, &Tag::None, false)) else { return None };
    let Tag::Info(info) = asset else { return None };
    let dff = (info.as_ref() as &dyn Any).downcast_ref::<Binary_Dff>()?;
    let mut mesh = toGeometry(dff);
    stamp(&mut mesh, &forModel(map, name));
    Some(mesh)
}

/// C# `Place`. A missing model, or a model with no vertices, is skipped. The name match ignores case.
pub fn place(ipl: &Binary_Ipl, model: impl FnMut(&str) -> Option<DffMesh>) -> DffMesh {
    placeAll(std::slice::from_ref(ipl), model)
}

/// C# `PlaceAll`. The districts share one model cache.
pub fn placeAll<'a>(ipls: impl IntoIterator<Item = &'a Binary_Ipl>, mut model: impl FnMut(&str) -> Option<DffMesh>) -> DffMesh {
    let mut verts = Vec::new();
    let mut norms = Vec::new();
    let mut uvs = Vec::new();
    let mut subs = Vec::new();
    let mut cache: HashMap<String, Option<DffMesh>> = HashMap::new();
    for ipl in ipls {
        for inst in &ipl.Instances {
            if inst.Model.is_empty() { continue; }
            let key = inst.Model.to_lowercase();
            if !cache.contains_key(&key) {
                let loaded = model(&inst.Model);
                cache.insert(key.clone(), loaded);
            }
            let Some(src) = cache.get(&key).and_then(|m| m.as_ref()) else { continue };
            if src.Vertices.is_empty() { continue; }
            let placed = instanceFrame(inst.Rotation, inst.Scale, inst.Position);
            let spin = instanceFrame(inst.Rotation, Vec3::ONE, Vec3::ZERO);
            let baseV = verts.len() as i32;
            for i in 0..src.Vertices.len() {
                verts.push(mulPoint(&placed, src.Vertices[i]));
                let n = src.Normals.get(i).copied().unwrap_or(Vec3::ZERO);
                norms.push(unit(mulDir(&spin, n)));
                uvs.push(src.UVs.get(i).copied().unwrap_or(Vec2::ZERO));
            }
            for sub in &src.Submeshes {
                let tris = sub.Triangles.iter().map(|t| t + baseV).collect();
                subs.push(DffSubmesh { MatId: subs.len() as i32, Triangles: tris, Texture: sub.Texture.clone(), Txd: sub.Txd.clone() });
            }
        }
    }
    DffMesh { Vertices: verts, Normals: norms, UVs: uvs, Submeshes: subs }
}

fn unit(v: Vec3) -> Vec3 { let len = v.length(); if len > 1e-8 { v / len } else { v } }

#[cfg(test)]
mod tests {
    use super::*;
    use crate::criterion::formats::renderware::binary::IplInst;

    fn near(v: Vec3, x: f32, y: f32, z: f32) -> bool {
        (v.x - x).abs() < 1e-4 && (v.y - y).abs() < 1e-4 && (v.z - z).abs() < 1e-4
    }

    #[test]
    fn scaleThenQuarterTurn() {
        let frame = instanceFrame(Vec4::new(0.0, 0.0, 0.0, 1.0), Vec3::new(2.0, 3.0, 4.0), Vec3::new(10.0, 20.0, 30.0));
        assert!(near(mulPoint(&frame, Vec3::new(1.0, 1.0, 1.0)), 12.0, 23.0, 34.0));
        let s = 0.70710677f32;
        let frame = instanceFrame(Vec4::new(0.0, 0.0, s, s), Vec3::ONE, Vec3::ZERO);
        assert!(near(mulPoint(&frame, Vec3::X), 0.0, 1.0, 0.0));
    }

    #[test]
    fn placeSkipsAMissingModel() {
        let ipl = Binary_Ipl {
            Sections: Vec::new(),
            Instances: vec![IplInst {
                Id: 1,
                Interior: 0,
                Model: "box".into(),
                Position: Vec3::new(10.0, 20.0, 30.0),
                Scale: Vec3::new(2.0, 3.0, 4.0),
                Rotation: Vec4::new(0.0, 0.0, 0.0, 1.0),
            }],
        };
        let mesh = place(&ipl, |_| None);
        assert!(mesh.Vertices.is_empty());
        let src = DffMesh {
            Vertices: vec![Vec3::X],
            Normals: vec![Vec3::Z],
            UVs: vec![Vec2::ZERO],
            Submeshes: vec![DffSubmesh { MatId: 0, Triangles: vec![0], Texture: "t".into(), Txd: "tx".into() }],
        };
        let mesh = place(&ipl, |_| Some(src.clone()));
        assert!(near(mesh.Vertices[0], 12.0, 20.0, 30.0));
        assert_eq!(mesh.Submeshes.len(), 1);
        assert_eq!(mesh.Submeshes[0].Triangles, vec![0]);
    }

    #[test]
    fn placeAllLoadsASharedModelOnce() {
        let inst = IplInst {
            Id: 1,
            Interior: 0,
            Model: "box".into(),
            Position: Vec3::new(10.0, 20.0, 30.0),
            Scale: Vec3::new(2.0, 3.0, 4.0),
            Rotation: Vec4::new(0.0, 0.0, 0.0, 1.0),
        };
        let a = Binary_Ipl { Sections: Vec::new(), Instances: vec![inst.clone()] };
        let b = Binary_Ipl { Sections: Vec::new(), Instances: vec![inst] };
        let mut calls = 0;
        let src = DffMesh {
            Vertices: vec![Vec3::X],
            Normals: vec![Vec3::Z],
            UVs: vec![Vec2::ZERO],
            Submeshes: vec![DffSubmesh { MatId: 0, Triangles: vec![0], Texture: "t".into(), Txd: "tx".into() }],
        };
        let mesh = placeAll([&a, &b], |_| { calls += 1; Some(src.clone()) });
        assert_eq!(calls, 1);
        assert_eq!(mesh.Vertices.len(), 2);
        assert!(near(mesh.Vertices[0], 12.0, 20.0, 30.0));
        assert!(near(mesh.Vertices[1], 12.0, 20.0, 30.0));
        assert_eq!(mesh.Submeshes[1].Triangles, vec![1]);
    }
}
