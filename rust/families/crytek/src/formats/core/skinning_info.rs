// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/SkinningInfo.cs
// PORT-SHA: e00a930f34686789
// PORT-STATUS: partial
//
// Ported: every member of `SkinningInfo`.
// The list element types live in `binary_types.rs` and are re-exported here:
// `BoneEntity`, `BonePhysics`, `DirectionalBlends`, `PhysicalProxy`,
// `MorphTargets`, `MeshMorphTargetVertex`, `TFace`, `IntSkinVertex`, `IRGBA`,
// `MeshCollisionInfo`, `MeshBoneMapping`, `Matrix3x3`. `CompiledBone` is
// `Models/CompiledBone.cs`.

use super::models::compiled_bone::CompiledBone;
pub use crate::formats::binary_types::{
    BoneEntity, BonePhysics, DirectionalBlends, IRGBA, IntSkinVertex, Matrix3x3, MeshBoneMapping,
    MeshCollisionInfo, MeshMorphTargetVertex, MorphTargets, PhysicalProxy, TFace,
};

/// C# `class SkinningInfo`.
#[derive(Clone, Debug, Default)]
pub struct SkinningInfo {
    pub HasSkinningInfo: bool,
    pub HasBoneMapDatastream: bool,
    pub HasIntToExtMapping: bool,
    pub BoneEntities: Option<Vec<BoneEntity>>,
    pub CompiledBones: Option<Vec<CompiledBone>>,
    pub LookDirectionBlends: Option<Vec<DirectionalBlends>>,
    pub PhysicalBoneMeshes: Option<Vec<PhysicalProxy>>,
    pub MorphTargets: Option<Vec<MorphTargets>>,
    pub IntFaces: Option<Vec<TFace>>,
    pub IntVertices: Option<Vec<IntSkinVertex>>,
    pub Ext2IntMap: Option<Vec<u16>>,
    pub Collisions: Option<Vec<MeshCollisionInfo>>,
    pub BoneMapping: Option<Vec<MeshBoneMapping>>,
}

impl SkinningInfo {
    /// C# `GetJointIDByName`. A null `CompiledBones` throws, as in C#.
    pub fn GetJointIDByName(&self, jointName: &str) -> i32 {
        let bones = self.CompiledBones.as_ref().expect("CompiledBones");
        for i in 0..bones.len() {
            if bones[i].boneName.as_deref() == Some(jointName) { return i as i32; }
        }
        -1
    }

    /// C# `GetJointNameByID`.
    pub fn GetJointNameByID(&self, jointID: i32) -> String {
        let bones = self.CompiledBones.as_ref().expect("CompiledBones");
        if jointID >= 0 && (jointID as usize) < bones.len() {
            bones[jointID as usize].boneName.clone().unwrap_or_default()
        } else { String::new() }
    }
}
