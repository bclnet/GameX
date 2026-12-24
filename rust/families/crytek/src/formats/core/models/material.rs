// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Models/Material.cs
// PORT-SHA: f87aa870fba8dadb
// PORT-STATUS: partial
//
// Ported: `PublicParams`, `Material`, `Texture`, `Textures`, `SubMaterials`,
// `Xml`, and `Material.FromFile`.
// `FromFile` keeps the C# body: a missing file returns null, `OpenRead` runs,
// and the commented CryXml deserialize stays a `NotImplementedException`.
// The catch logs and returns null. C# `FileInfo` is a path string.

use std::fs::File;
use std::path::Path;
use openx_poly::log::Log;

/// C# `class PublicParams`.
#[derive(Clone, Debug, Default)]
pub struct PublicParams {
    pub FresnelPower: Option<String>,
    pub GlossFromDiffuseContrast: Option<String>,
    pub FresnelScale: Option<String>,
    pub GlossFromDiffuseOffset: Option<String>,
    pub FresnelBias: Option<String>,
    pub GlossFromDiffuseAmount: Option<String>,
    pub GlossFromDiffuseBrightness: Option<String>,
    pub IndirectColor: Option<String>,
    pub SpecMapChannelB: Option<String>,
    pub SpecMapChannelR: Option<String>,
    pub GlossMapChannelB: Option<String>,
    pub SpecMapChannelG: Option<String>,
    pub DirtTint: Option<String>,
    pub DirtGlossFactor: Option<String>,
    pub DirtTiling: Option<String>,
    pub DirtStrength: Option<String>,
    pub DirtMapAlphaInfluence: Option<String>,
    pub DetailBumpTillingU: Option<String>,
    pub DetailDiffuseScale: Option<String>,
    pub DetailBumpScale: Option<String>,
    pub DetailGlossScale: Option<String>,
}

/// C# `Models.Material`.
#[derive(Clone, Debug, Default)]
pub struct Material {
    pub PublicParams: Option<PublicParams>,
    pub Name: Option<String>,
    pub MtlFlags: Option<String>,
    pub Shader: Option<String>,
    pub GenMask: Option<String>,
    pub StringGenMask: Option<String>,
    pub SurfaceType: Option<String>,
    pub MatTemplate: Option<String>,
    pub Diffuse: Option<String>,
    pub Specular: Option<String>,
    pub Emissive: Option<String>,
    pub Shininess: Option<String>,
    pub Opacity: Option<String>,
    pub Textures: Option<Textures>,
    pub AlphaTest: Option<String>,
}

impl Material {
    /// C# `Material.FromFile(FileInfo materialfile)`.
    pub fn FromFile(materialfile: &str) -> Option<Material> {
        if !Path::new(materialfile).exists() { return None; }
        let result = (|| -> Result<Material, String> {
            let _fileStream = File::open(materialfile).map_err(|e| e.to_string())?;
            //return HoloXPLOR.DataForge.CryXmlSerializer.Deserialize<Material>(fileStream);
            Err("The method or operation is not implemented.".into())
        })();
        match result {
            Ok(material) => Some(material),
            Err(e) => { Log::error(&format!("{materialfile} failed deserialize - {e}")); None }
        }
    }
}

/// C# `class Texture`.
#[derive(Clone, Debug, Default)]
pub struct Texture {
    pub Map: Option<String>,
    pub File: Option<String>,
}

/// C# `class Textures`.
#[derive(Clone, Debug, Default)]
pub struct Textures {
    pub Texture: Option<Vec<Texture>>,
}

/// C# `class SubMaterials`.
#[derive(Clone, Debug, Default)]
pub struct SubMaterials {
    pub Material: Option<Vec<Material>>,
}

/// C# `class Xml`.
#[derive(Clone, Debug, Default)]
pub struct Xml {
    pub Material: Option<Material>,
}
