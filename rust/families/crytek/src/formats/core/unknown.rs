// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Unknown.cs
// PORT-SHA: ed50afe13121b875
// PORT-STATUS: partial
//
// Ported: `Material.Color.Vector3`, `Material.Texture` maps, `Material` colours
// and textures, and `ChunkCompiledPhysicalProxies` proxies.
// The Rust `IUnknownTexture` trait has `path` and no `Maps`. `Maps` is an
// inherent method on `Texture`. The Rust traits use snake_case method names;
// the bodies follow the C# members.
// `ChunkCompiledPhysicalProxies` lives in `chunks.rs`, which is still a stub.
// This file names `super::chunks::ChunkCompiledPhysicalProxies` and its
// `PhysicalProxies` field.
// C# `IUnknownMaterial.Textures` returns the array, including null. The Rust
// trait returns `Vec`, so a null `Textures` becomes an empty vec.

use gamex::formats::i_unknown::{Proxy, UnknownMaterial, UnknownTexture};
use openx_poly::poly::Float3;
use super::chunks::ChunkCompiledPhysicalProxies;
use super::material::{Color, MapTypeEnum, Material, Texture};
use super::skinning_info::PhysicalProxy;

impl Color {
    /// C# `Material.Color.Vector3`. The C# cache stores `(Red, Blue, Green)`.
    pub fn Vector3(&mut self) -> Float3 {
        if self._hasVector3 { return self._vector3; }
        self._vector3 = Float3::new(self.Red as f32, self.Blue as f32, self.Green as f32);
        self._hasVector3 = true;
        self._vector3
    }
}

impl Texture {
    /// C# `IUnknownTexture.Path`.
    pub fn Path(&self) -> Option<&str> { self.File.as_deref() }

    /// C# `IUnknownTexture.Maps`. Flag values match `IUnknownTexture.Map`.
    pub fn Maps(&self) -> i32 {
        match self.Map {
            MapTypeEnum::Unknown => 0,
            MapTypeEnum::Diffuse => 1 << 0,
            MapTypeEnum::Bumpmap => 1 << 1,
            MapTypeEnum::Specular => 1 << 2,
            MapTypeEnum::Environment => 1 << 3,
            MapTypeEnum::Decal => 1 << 4,
            MapTypeEnum::SubSurface => 1 << 5,
            MapTypeEnum::Opacity => 1 << 6,
            MapTypeEnum::Detail => 1 << 7,
            MapTypeEnum::Heightmap => 1 << 8,
            MapTypeEnum::BlendDetail => 1 << 9,
            MapTypeEnum::Custom => 1 << 10,
            other => panic!("Map {other:?}"),
        }
    }
}

impl UnknownTexture for Texture {
    fn path(&self) -> &str { self.File.as_deref().unwrap_or("") }
}

impl UnknownMaterial for Material {
    fn name(&self) -> &str { self.Name.as_deref().unwrap_or("") }
    fn diffuse(&self) -> Option<Float3> {
        self.Diffuse.as_ref().map(|c| Float3::new(c.Red as f32, c.Blue as f32, c.Green as f32))
    }
    fn specular(&self) -> Option<Float3> {
        self.Specular.as_ref().map(|c| Float3::new(c.Red as f32, c.Blue as f32, c.Green as f32))
    }
    fn emissive(&self) -> Option<Float3> {
        self.Emissive.as_ref().map(|c| Float3::new(c.Red as f32, c.Blue as f32, c.Green as f32))
    }
    fn shininess(&self) -> f32 { self.Shininess as f32 }
    fn opacity(&self) -> f32 { self.Opacity as f32 }
    fn textures(&self) -> Vec<&dyn UnknownTexture> {
        self.Textures.as_ref().map(|textures| textures.iter().map(|t| t as &dyn UnknownTexture).collect()).unwrap_or_default()
    }
}

impl ChunkCompiledPhysicalProxies {
    /// C# `IUnknownProxy.PhysicalProxys`.
    pub fn PhysicalProxys(&self) -> Vec<Proxy> {
        let proxies = self.PhysicalProxies.as_ref().expect("PhysicalProxies");
        proxies.iter().map(|x: &PhysicalProxy| Proxy {
            indexs: x.Indices.as_ref().expect("Indices").iter().map(|i| *i as i32).collect(),
            vertexs: x.Vertices.clone().expect("Vertices").into_iter().map(|v| Float3::new(v.X, v.Y, v.Z)).collect(),
        }).collect()
    }
}
