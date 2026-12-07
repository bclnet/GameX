// PORT-SOURCE: Engines/GameX.Engine.Diligent/Diligent_Render.cs
// PORT-STATUS: partial
//
// Ported: `diligentLinked` / `diligentVersion` (still "not linked") and `createRenderer`
// for TestTri, Texture, Object, and the default.
// `BuildersByType` lives here. `Binary_Ftl` and `Binary_Fts` are registered.
// `Binary_Nif` is not ported, so it is not registered. No GPU upload.

/// False on this build. Forwards to the OpenX C shim, which does not host Diligent.
pub fn diligentLinked() -> bool {
    openx_engine_diligent::diligent_shim::linked()
}

/// This build returns "not linked".
pub fn diligentVersion() -> &'static str {
    openx_engine_diligent::diligent_shim::version()
}

/// TestTriRenderer. No GPU upload.
pub struct TestTriRenderer;

impl TestTriRenderer {
    pub fn new() -> Self { Self }
    pub fn start(&mut self) {}
    pub fn update(&mut self, _deltaTime: f32) {}
}

/// TextureRenderer. No GPU upload.
pub struct TextureRenderer;

impl TextureRenderer {
    pub fn new() -> Self { Self }
    pub fn start(&mut self) {}
    pub fn update(&mut self, _deltaTime: f32) {}
}


use std::any::{Any, TypeId};
use std::sync::Once;

use glam::Vec3;
use openx_gfx::gfx::MaterialStd2Prop;

use gamex_arkane::engines::ftl_object_builder::{self, FtlMesh};
use gamex_arkane::engines::fts_object_builder::{self, FtsMesh};
use gamex_arkane::formats::danae::binary::{Binary_Ftl, Binary_Fts};
use gamex_zenimax::engines::bsp_object_builder::{self, BspMesh};
use gamex_zenimax_idtech::formats::idtech::binary::Binary_BspX;
use gamex_bioware::formats::wed::binary::Binary_Wed;
use std::collections::HashMap;
use std::sync::{LazyLock, Mutex};

/// `Func<object, bool, object, object>`. The material manager is a reference: Rust has no null.
pub type Builder = fn(&(dyn Any + Send), bool, &(dyn Any + Send)) -> Option<Box<dyn Any + Send>>;

pub static BuildersByType: LazyLock<Mutex<HashMap<TypeId, Builder>>> = LazyLock::new(|| Mutex::new(HashMap::new()));
fn mapLock() -> std::sync::MutexGuard<'static, HashMap<TypeId, Builder>> {
    BuildersByType.lock().unwrap_or_else(|e| e.into_inner())
}


/// Texture paths and one prop per submesh. Danae stays Y-up.
pub struct DiligentObjectMaterials {
    pub Paths: Vec<String>,
    pub Props: Vec<MaterialStd2Prop>,
}

pub enum DiligentMesh {
    Ftl(FtlMesh),
    Fts(FtsMesh),
}

/// Holder. Name, IsStatic, mesh, materials, groups. No GPU upload.
pub struct DiligentObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Mesh: DiligentMesh,
    pub Materials: DiligentObjectMaterials,
    pub Groups: Vec<(String, Vec3)>,
}

fn buildFtl(path: &(dyn Any + Send), isStatic: bool, _materialManager: &(dyn Any + Send)) -> Option<Box<dyn Any + Send>> {
    let ftl = path.downcast_ref::<Binary_Ftl>()?;
    let obj = &ftl.Obj;
    let name = if obj.File.is_empty() { "ftl".to_string() } else { obj.File.clone() };
    let mesh = ftl_object_builder::toGeometry(obj);
    let paths = ftl_object_builder::getTexturePaths(obj);
    let mut props = Vec::with_capacity(mesh.Submeshes.len());
    for sub in &mesh.Submeshes {
        let tex = obj.Textures.as_ref().and_then(|ts| if sub.TexId >= 0 { ts.get(sub.TexId as usize) } else { None });
        props.push(ftl_object_builder::toMaterialProp(tex));
    }
    Some(Box::new(DiligentObject {
        Name: name,
        IsStatic: isStatic,
        Mesh: DiligentMesh::Ftl(mesh),
        Materials: DiligentObjectMaterials { Paths: paths, Props: props },
        Groups: ftl_object_builder::groupPositions(obj),
    }))
}

fn buildFts(path: &(dyn Any + Send), isStatic: bool, _materialManager: &(dyn Any + Send)) -> Option<Box<dyn Any + Send>> {
    let fts = path.downcast_ref::<Binary_Fts>()?;
    let level = &fts.Level;
    let mesh = fts_object_builder::toGeometry(level);
    let paths = fts_object_builder::getTexturePaths(level);
    let mut props = Vec::with_capacity(mesh.Submeshes.len());
    for sub in &mesh.Submeshes {
        let tex = level.Textures.as_ref().and_then(|ts| if sub.TexId >= 0 { ts.get(sub.TexId as usize) } else { None });
        props.push(fts_object_builder::toMaterialProp(tex, sub.Type));
    }
    Some(Box::new(DiligentObject {
        Name: "fts".to_string(),
        IsStatic: isStatic,
        Mesh: DiligentMesh::Fts(mesh),
        Materials: DiligentObjectMaterials { Paths: paths, Props: props },
        Groups: fts_object_builder::scenePositions(level),
    }))
}

/// Quake BSP holder. Z-up is swapped in `toGeometry`. No GPU upload.
pub struct DiligentBspObject {
    pub Name: String,
    pub IsStatic: bool,
    pub Mesh: BspMesh,
    pub Materials: DiligentObjectMaterials,
}

fn buildBsp(path: &(dyn Any + Send), isStatic: bool, _materialManager: &(dyn Any + Send)) -> Option<Box<dyn Any + Send>> {
    let bsp = path.downcast_ref::<Binary_BspX>()?;
    let mesh = bsp_object_builder::toGeometry(bsp);
    let paths = bsp_object_builder::getTexturePaths(bsp);
    let level = bsp.level();
    let mut props = Vec::with_capacity(mesh.Submeshes.len());
    for sub in &mesh.Submeshes {
        let prop = level.and_then(|l| if sub.TexId >= 0 { l.Textures.get(sub.TexId as usize) } else { None }).map(bsp_object_builder::toMaterialProp).unwrap_or_default();
        props.push(prop);
    }
    Some(Box::new(DiligentBspObject { Name: "bsp".to_string(), IsStatic: isStatic, Mesh: mesh, Materials: DiligentObjectMaterials { Paths: paths, Props: props } }))
}

fn register() {
    static ONCE: Once = Once::new();
    ONCE.call_once(|| {
        let mut map = mapLock();
        map.insert(TypeId::of::<Binary_Ftl>(), buildFtl as Builder);
        map.insert(TypeId::of::<Binary_Fts>(), buildFts as Builder);
        map.insert(TypeId::of::<Binary_BspX>(), buildBsp as Builder);
        map.insert(TypeId::of::<Binary_Wed>(), crate::diligent_bioware::buildWed as Builder);
    });
}

/// ObjectRenderer. `start` invokes the builder for `obj`'s type. An unknown type does nothing.
pub struct ObjectRenderer {
    obj: Option<Box<dyn Any + Send>>,
    pub Built: Option<Box<dyn Any + Send>>,
}

impl ObjectRenderer {
    pub fn new(obj: Option<Box<dyn Any + Send>>) -> Self { Self { obj, Built: None } }

    pub fn start(&mut self) {
        register();
        let Some(obj) = self.obj.as_deref() else { return };
        let id = obj.type_id();
        let build = {
            let map = mapLock();
            let Some(build) = map.get(&id).copied() else { return };
            build
        };
        let built = build(obj, true, &());
        self.Built = built;
    }

    pub fn update(&mut self, _deltaTime: f32) {}
}

/// Nearest equivalent of C# `Renderer` for the cases this port builds.
pub enum DiligentBuiltRenderer {
    TestTri(TestTriRenderer),
    Texture(TextureRenderer),
    Object(ObjectRenderer),
}

/// DiligentRenderer
pub struct DiligentRenderer;

impl DiligentRenderer {
    /// C# `CreateRenderer`. `obj` is the loaded object. TestTri and Texture ignore it.
    /// `Binary_Nif` is not registered: that type is not ported.
    pub fn createRenderer(type_: &str, obj: Option<Box<dyn Any + Send>>) -> Option<DiligentBuiltRenderer> {
        register();
        match type_ {
            "TestTri" => Some(DiligentBuiltRenderer::TestTri(TestTriRenderer::new())),
            "Texture" => Some(DiligentBuiltRenderer::Texture(TextureRenderer::new())),
            "Object" => Some(DiligentBuiltRenderer::Object(ObjectRenderer::new(obj))),
            _ => None,
        }
    }
}
