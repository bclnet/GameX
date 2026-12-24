// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Models/CompiledBone.cs
// PORT-SHA: 86722ce1b75c6a49
// PORT-STATUS: partial
//
// Ported: every member of `CompiledBone`, including the `#if LOG` method.
// `GameX.Crytek.csproj` defines `LOG` in Debug and Release.
// `PhysicsGeometry` lives in `binary_types.rs` and is re-exported here.
// `Matrix3x4` is `openx_poly::io::reader::Matrix3x4`. That struct has no
// `ConvertToTransformMatrix`, `ToMatrix4x4`, or `CreateFromParts`, so those
// C# calls are free functions in this file with the same math.
// `ParentBone` is a class reference. The port stores `Option<Rc<CompiledBone>>`
// so assignment shares the parent the way C# does.

use std::io::{Read, Seek};
use std::rc::Rc;
use openx_poly::io::reader::{BinaryReaderExt, Matrix3x4};
use openx_poly::log::Log;
use openx_poly::poly::Float3;
use crate::formats::binary_types::Quaternion;
pub use crate::formats::binary_types::PhysicsGeometry;

/// C# `System.Numerics.Matrix4x4`. Default is all zeros, not identity.
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct Matrix4x4 {
    pub M11: f32, pub M12: f32, pub M13: f32, pub M14: f32,
    pub M21: f32, pub M22: f32, pub M23: f32, pub M24: f32,
    pub M31: f32, pub M32: f32, pub M33: f32, pub M34: f32,
    pub M41: f32, pub M42: f32, pub M43: f32, pub M44: f32,
}

impl Matrix4x4 {
    /// C# `Matrix4x4.Identity`.
    pub fn Identity() -> Self {
        Self {
            M11: 1.0, M22: 1.0, M33: 1.0, M44: 1.0,
            ..Default::default()
        }
    }

    /// C# `Matrix4x4.CreateFromQuaternion`.
    pub fn CreateFromQuaternion(q: Quaternion) -> Self {
        let xx = q.X * q.X;
        let yy = q.Y * q.Y;
        let zz = q.Z * q.Z;
        let xy = q.X * q.Y;
        let wz = q.Z * q.W;
        let xz = q.Z * q.X;
        let wy = q.Y * q.W;
        let yz = q.Y * q.Z;
        let wx = q.X * q.W;
        Self {
            M11: 1.0 - 2.0 * (yy + zz), M12: 2.0 * (xy + wz), M13: 2.0 * (xz - wy), M14: 0.0,
            M21: 2.0 * (xy - wz), M22: 1.0 - 2.0 * (zz + xx), M23: 2.0 * (yz + wx), M24: 0.0,
            M31: 2.0 * (xz + wy), M32: 2.0 * (yz - wx), M33: 1.0 - 2.0 * (yy + xx), M34: 0.0,
            M41: 0.0, M42: 0.0, M43: 0.0, M44: 1.0,
        }
    }
}

impl std::ops::Mul for Matrix4x4 {
    type Output = Self;
    fn mul(self, other: Self) -> Self {
        Self {
            M11: self.M11 * other.M11 + self.M12 * other.M21 + self.M13 * other.M31 + self.M14 * other.M41,
            M12: self.M11 * other.M12 + self.M12 * other.M22 + self.M13 * other.M32 + self.M14 * other.M42,
            M13: self.M11 * other.M13 + self.M12 * other.M23 + self.M13 * other.M33 + self.M14 * other.M43,
            M14: self.M11 * other.M14 + self.M12 * other.M24 + self.M13 * other.M34 + self.M14 * other.M44,
            M21: self.M21 * other.M11 + self.M22 * other.M21 + self.M23 * other.M31 + self.M24 * other.M41,
            M22: self.M21 * other.M12 + self.M22 * other.M22 + self.M23 * other.M32 + self.M24 * other.M42,
            M23: self.M21 * other.M13 + self.M22 * other.M23 + self.M23 * other.M33 + self.M24 * other.M43,
            M24: self.M21 * other.M14 + self.M22 * other.M24 + self.M23 * other.M34 + self.M24 * other.M44,
            M31: self.M31 * other.M11 + self.M32 * other.M21 + self.M33 * other.M31 + self.M34 * other.M41,
            M32: self.M31 * other.M12 + self.M32 * other.M22 + self.M33 * other.M32 + self.M34 * other.M42,
            M33: self.M31 * other.M13 + self.M32 * other.M23 + self.M33 * other.M33 + self.M34 * other.M43,
            M34: self.M31 * other.M14 + self.M32 * other.M24 + self.M33 * other.M34 + self.M34 * other.M44,
            M41: self.M41 * other.M11 + self.M42 * other.M21 + self.M43 * other.M31 + self.M44 * other.M41,
            M42: self.M41 * other.M12 + self.M42 * other.M22 + self.M43 * other.M32 + self.M44 * other.M42,
            M43: self.M41 * other.M13 + self.M42 * other.M23 + self.M43 * other.M33 + self.M44 * other.M43,
            M44: self.M41 * other.M14 + self.M42 * other.M24 + self.M43 * other.M34 + self.M44 * other.M44,
        }
    }
}

fn zeroMatrix3x4() -> Matrix3x4 {
    Matrix3x4 {
        M11: 0.0, M12: 0.0, M13: 0.0, M14: 0.0,
        M21: 0.0, M22: 0.0, M23: 0.0, M24: 0.0,
        M31: 0.0, M32: 0.0, M33: 0.0, M34: 0.0,
    }
}

/// C# `Matrix3x4.ConvertToTransformMatrix`.
pub fn ConvertToTransformMatrix(source: Matrix3x4) -> Matrix4x4 {
    Matrix4x4 {
        M11: source.M11, M12: source.M12, M13: source.M13, M14: source.M14,
        M21: source.M21, M22: source.M22, M23: source.M23, M24: source.M24,
        M31: source.M31, M32: source.M32, M33: source.M33, M34: source.M34,
        M41: 0.0, M42: 0.0, M43: 0.0, M44: 1.0,
    }
}

/// C# `Polyfill.ToMatrix4x4(this Matrix3x4)`. Same values as `ConvertToTransformMatrix`.
pub fn ToMatrix4x4(source: Matrix3x4) -> Matrix4x4 { ConvertToTransformMatrix(source) }

/// C# `Matrix3x4.CreateFromParts`.
pub fn CreateFromParts(quaternion: Quaternion, translation: Float3) -> Matrix3x4 {
    let sqw = quaternion.W * quaternion.W;
    let sqx = quaternion.X * quaternion.X;
    let sqy = quaternion.Y * quaternion.Y;
    let sqz = quaternion.Z * quaternion.Z;
    let invs = 1.0 / (sqx + sqy + sqz + sqw);
    let tmp1 = quaternion.X * quaternion.Y;
    let tmp2 = quaternion.Z * quaternion.W;
    let m11 = (sqx - sqy - sqz + sqw) * invs;
    let m22 = (-sqx + sqy - sqz + sqw) * invs;
    let m33 = (-sqx - sqy + sqz + sqw) * invs;
    let m21 = 2.0 * (tmp1 + tmp2) * invs;
    let m12 = 2.0 * (tmp1 - tmp2) * invs;
    let tmp1 = quaternion.X * quaternion.Z;
    let tmp2 = quaternion.Y * quaternion.W;
    let m31 = 2.0 * (tmp1 - tmp2) * invs;
    let m13 = 2.0 * (tmp1 + tmp2) * invs;
    let tmp1 = quaternion.Y * quaternion.Z;
    let tmp2 = quaternion.X * quaternion.W;
    let m32 = 2.0 * (tmp1 + tmp2) * invs;
    let m23 = 2.0 * (tmp1 - tmp2) * invs;
    Matrix3x4 {
        M11: m11, M12: m12, M13: m13, M14: translation.x,
        M21: m21, M22: m22, M23: m23, M24: translation.y,
        M31: m31, M32: m32, M33: m33, M34: translation.z,
    }
}

fn readQuaternion<R: Read + Seek>(r: &mut R) -> Quaternion {
    let q = r.readQuaternion().unwrap();
    Quaternion { X: q.x, Y: q.y, Z: q.z, W: q.w }
}

/// C# `class CompiledBone`.
#[derive(Clone, Debug)]
pub struct CompiledBone {
    pub ControllerID: u32,
    pub physicsGeometry: Option<Vec<PhysicsGeometry>>,
    pub mass: f32,
    pub WorldToBone: Matrix3x4,
    pub BoneToWorld: Matrix3x4,
    pub boneName: Option<String>,
    pub limbID: i32,
    pub offsetParent: i32,
    pub offsetChild: i32,
    pub numChildren: u32,
    pub BindPoseMatrix: Matrix4x4,
    pub offset: i64,
    pub parentID: u32,
    pub childIDs: Vec<u32>,
    pub ParentBone: Option<Rc<CompiledBone>>,
}

impl Default for CompiledBone {
    fn default() -> Self {
        Self {
            ControllerID: 0,
            physicsGeometry: None,
            mass: 0.0,
            WorldToBone: zeroMatrix3x4(),
            BoneToWorld: zeroMatrix3x4(),
            boneName: None,
            limbID: 0,
            offsetParent: 0,
            offsetChild: 0,
            numChildren: 0,
            BindPoseMatrix: Matrix4x4::default(),
            offset: 0,
            parentID: 0,
            childIDs: Vec::new(),
            ParentBone: None,
        }
    }
}

impl CompiledBone {
    /// C# `LocalTransform`.
    pub fn LocalTransform(&self) -> Matrix4x4 {
        if self.ParentBone.is_none() { ToMatrix4x4(self.BoneToWorld) }
        else { ToMatrix4x4(self.ParentBone.as_ref().unwrap().BoneToWorld) * ToMatrix4x4(self.BoneToWorld) }
    }

    /// C# `ReadCompiledBone_800`.
    pub fn ReadCompiledBone_800<R: Read + Seek>(&mut self, r: &mut R) {
        self.ControllerID = r.readUInt32().unwrap();
        self.physicsGeometry = Some(vec![PhysicsGeometry::default(), PhysicsGeometry::default()]);
        let geometry = self.physicsGeometry.as_mut().unwrap();
        geometry[0].readPhysicsGeometry(r);
        geometry[1].readPhysicsGeometry(r);
        self.mass = r.readSingle().unwrap();
        self.WorldToBone = r.readMatrix3x4().unwrap();
        self.BindPoseMatrix = ConvertToTransformMatrix(self.WorldToBone);
        self.BoneToWorld = r.readMatrix3x4().unwrap();
        self.boneName = r.readFWString(256).unwrap();
        self.limbID = r.readInt32().unwrap();
        self.offsetParent = r.readInt32().unwrap();
        self.numChildren = r.readUInt32().unwrap();
        self.offsetChild = r.readInt32().unwrap();
    }

    /// C# `ReadCompiledBone_801`.
    pub fn ReadCompiledBone_801<R: Read + Seek>(&mut self, r: &mut R) {
        self.ControllerID = r.readUInt32().unwrap();
        self.limbID = r.readInt32().unwrap();
        r.skip(208).unwrap();
        self.boneName = r.readFWString(48).unwrap();
        self.offsetParent = r.readInt32().unwrap();
        self.numChildren = r.readUInt32().unwrap();
        self.offsetChild = r.readInt32().unwrap();
        self.WorldToBone = r.readMatrix3x4().unwrap();
        self.BindPoseMatrix = ConvertToTransformMatrix(self.WorldToBone);
        self.BoneToWorld = Matrix3x4 {
            M11: 1.0, M12: 0.0, M13: 0.0, M14: 0.0,
            M21: 0.0, M22: 1.0, M23: 0.0, M24: 0.0,
            M31: 0.0, M32: 0.0, M33: 1.0, M34: 0.0,
        };
    }

    /// C# `ReadCompiledBone_900`.
    pub fn ReadCompiledBone_900<R: Read + Seek>(&mut self, r: &mut R) {
        self.ControllerID = r.readUInt32().unwrap();
        self.limbID = r.readInt32().unwrap();
        self.offsetParent = r.readInt32().unwrap();
        let relativeQuat = readQuaternion(r);
        let relativeZ = r.readSingle().unwrap();
        let relativeY = r.readSingle().unwrap();
        let relativeX = -r.readSingle().unwrap();
        let relativeTranslation = Float3::new(relativeX, relativeY, relativeZ);
        let worldQuat = readQuaternion(r);
        let worldZ = r.readSingle().unwrap();
        let worldY = r.readSingle().unwrap();
        let worldX = -r.readSingle().unwrap();
        let worldTranslation = Float3::new(worldX, worldY, worldZ);
        self.BindPoseMatrix = Matrix4x4::CreateFromQuaternion(relativeQuat);
        self.BindPoseMatrix.M14 = relativeTranslation.x;
        self.BindPoseMatrix.M24 = relativeTranslation.y;
        self.BindPoseMatrix.M34 = relativeTranslation.z;
        self.BindPoseMatrix.M41 = 0.0;
        self.BindPoseMatrix.M42 = 0.0;
        self.BindPoseMatrix.M43 = 0.0;
        self.BindPoseMatrix.M44 = 1.0;
        self.BoneToWorld = CreateFromParts(worldQuat, worldTranslation);
    }

    /// C# `LogCompiledBone`. Compiled because the project defines `LOG`.
    pub fn LogCompiledBone(&self) {
        Log::info(&format!("*** Compiled bone {}", self.boneName.as_deref().unwrap_or("")));
        Log::info(&format!("    Parent Name: {}", self.parentID));
        Log::info(&format!("    Offset in file: {}", self.offset));
        Log::info(&format!("    Controller ID: {}", self.ControllerID));
        Log::info(&format!("    World To Bone: {:?}", self.BoneToWorld));
        Log::info(&format!("    Limb ID: {}", self.limbID));
        Log::info(&format!("    Parent Offset: {}", self.offsetParent));
        Log::info(&format!("    Child Offset:  {}", self.offsetChild));
        Log::info(&format!("    Number of Children:  {}", self.numChildren));
        Log::info(&format!("*** End Bone {}", self.boneName.as_deref().unwrap_or("")));
    }
}
