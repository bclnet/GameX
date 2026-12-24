// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Models/PhysicsData.cs
// PORT-SHA: 55d1ad4efe069ef1
// PORT-STATUS: partial
//
// Ported: `struct PhysicsData`.
// The field types that struct names live in `binary_types.rs` and are
// re-exported here: `Quaternion`, `PhysicsPrimitiveType`, `PhysicsCube`,
// `PhysicsPolyhedron`, `PhysicsCylinder`, `PhysicsShape6`, `PhysicsStruct1`,
// and `PhysicsDataType2`. `PhysicsData` itself stays here; `binary_types.rs`
// keeps that C# block commented.
// C# `default(Quaternion)` is (0,0,0,0). glam `Quat::default` is identity, and
// glam is not a dependency of this crate, so `Rot` is four floats.

use openx_poly::poly::Float3;
pub use crate::formats::binary_types::{
    PhysicsCube, PhysicsCylinder, PhysicsDataType2, PhysicsPolyhedron, PhysicsPrimitiveType,
    PhysicsShape6, PhysicsStruct1, Quaternion,
};

/// C# `struct PhysicsData`. Array fields start null, as in C#.
#[derive(Clone, Debug, Default)]
pub struct PhysicsData {
    pub Unknown4: i32,
    pub Unknown5: i32,
    pub Unknown6: Option<Vec<f32>>,
    pub Rot: Quaternion,
    pub Center: Float3,
    pub Unknown10: f32,
    pub Unknown11: i32,
    pub Unknown12: i32,
    pub Unknown13: f32,
    pub Unknown14: f32,
    pub PrimitiveType: PhysicsPrimitiveType,
    pub Cube: PhysicsCube,
    pub PolyHedron: PhysicsPolyhedron,
    pub Cylinder: PhysicsCylinder,
    pub UnknownShape6: PhysicsShape6,
}
