// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Material.cs
// PORT-SHA: 420ce4e9178cf0b3
// PORT-STATUS: partial
//
// Ported: `Material`, nested `Color`, `Texture`, `TextureModifier`,
// `PublicParameters`, and `FromFile`.
// `FromFile` calls `Binary_CryXml::new`, the Rust twin of the reader
// `Binary_CryXml.Deserialize<Material>` uses. That twin has no `Deserialize`
// and no `XmlSerializer`. The attribute and element names on the C# members
// are applied to `CryXmlElement`. A file that already starts with `<` is kept
// by the reader as `text`, with `documentElement` empty, so that path logs and
// returns null. No XML parser was added.
// `double.TryParse` uses the current culture in C#. This port parses with the
// invariant `.` form.

use gamex::binary::Stream;
use openx_poly::log::Log;
use crate::formats::cryengine::binary::{Binary_CryXml, CryXmlElement};

/// C# `Material.Color`.
#[derive(Clone, Debug, Default)]
pub struct Color {
    pub Red: f64,
    pub Green: f64,
    pub Blue: f64,
    /// C# `Unknown.cs` cache field `_hasVector3`.
    pub(crate) _hasVector3: bool,
    /// C# `Unknown.cs` cache field `_vector3`.
    pub(crate) _vector3: openx_poly::poly::Float3,
}

impl Color {
    /// C# `Color.Deserialize`.
    pub fn Deserialize(value: Option<&str>) -> Option<Color> {
        let value = value?;
        if value.trim().is_empty() { return None; }
        let p: Vec<&str> = value.split(',').collect();
        if p.len() != 3 { return None; }
        let mut r = Color::default();
        r.Red = p[0].trim().parse().ok()?;
        r.Green = p[1].trim().parse().ok()?;
        r.Blue = p[2].trim().parse().ok()?;
        Some(r)
    }

    /// C# `Color.Serialize`.
    pub fn Serialize(input: Option<&Color>) -> Option<String> {
        input.map(|input| format!("{},{},{}", input.Red, input.Green, input.Blue))
    }
}

impl std::fmt::Display for Color {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        write!(f, "R: {}, G: {}, B: {}", self.Red, self.Green, self.Blue)
    }
}

/// C# `Material.Texture.TypeEnum`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct TypeEnum(pub i32);

impl TypeEnum {
    pub const Default: Self = Self(0);
    pub const Environment: Self = Self(3);
    pub const Interface: Self = Self(5);
    pub const CubeMap: Self = Self(7);
    pub const NearestCubeMap: Self = Self(8);
}

/// C# `Material.Texture.MapTypeEnum`.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct MapTypeEnum(pub i32);

impl MapTypeEnum {
    pub const Unknown: Self = Self(0);
    pub const Diffuse: Self = Self(1);
    pub const Bumpmap: Self = Self(2);
    pub const Specular: Self = Self(3);
    pub const Environment: Self = Self(4);
    pub const Decal: Self = Self(5);
    pub const SubSurface: Self = Self(6);
    pub const Custom: Self = Self(7);
    pub const Opacity: Self = Self(8);
    pub const Detail: Self = Self(9);
    pub const Heightmap: Self = Self(10);
    pub const BlendDetail: Self = Self(11);

    fn name(self) -> Option<&'static str> {
        Some(match self.0 {
            0 => "Unknown",
            1 => "Diffuse",
            2 => "Bumpmap",
            3 => "Specular",
            4 => "Environment",
            5 => "Decal",
            6 => "SubSurface",
            7 => "Custom",
            8 => "Opacity",
            9 => "Detail",
            10 => "Heightmap",
            11 => "BlendDetail",
            _ => return None,
        })
    }

    /// C# `Enum.TryParse`. Failure leaves the default, and the setter stores that.
    fn tryParse(value: &str) -> Self {
        if let Ok(n) = value.parse::<i32>() { return Self(n); }
        Self(match value {
            "Unknown" => 0,
            "Diffuse" => 1,
            "Bumpmap" => 2,
            "Specular" => 3,
            "Environment" => 4,
            "Decal" => 5,
            "SubSurface" => 6,
            "Custom" => 7,
            "Opacity" => 8,
            "Detail" => 9,
            "Heightmap" => 10,
            "BlendDetail" => 11,
            _ => 0,
        })
    }
}

/// C# `Material.Texture`.
#[derive(Clone, Debug, Default)]
pub struct Texture {
    pub Map: MapTypeEnum,
    pub File: Option<String>,
    pub TexType: TypeEnum,
    pub Modifier: Option<TextureModifier>,
}

impl Texture {
    /// C# `Texture.__Map` getter.
    pub fn __Map(&self) -> Option<String> { self.Map.name().map(|s| s.to_string()) }

    /// C# `Texture.__Map` setter.
    pub fn set__Map(&mut self, value: &str) { self.Map = MapTypeEnum::tryParse(value); }
}

/// C# `Material.TextureModifier`.
#[derive(Clone, Debug, Default)]
pub struct TextureModifier {
    pub RotateType: i32,
    pub GenType: i32,
    pub Projected: bool,
    pub TileU: f64,
    pub TileV: f64,
    pub OffsetU: f64,
}

impl TextureModifier {
    /// C# `TextureModifier.__Projected` getter.
    pub fn __Projected(&self) -> i32 { if self.Projected { 1 } else { 0 } }

    /// C# `TextureModifier.__Projected` setter.
    pub fn set__Projected(&mut self, value: i32) { self.Projected = value == 1; }
}

/// C# `Material.PublicParameters`.
#[derive(Clone, Debug, Default)]
pub struct PublicParameters {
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

/// C# `class Material`.
#[derive(Clone, Debug, Default)]
pub struct Material {
    pub SourceFileName: Option<String>,
    pub Name: Option<String>,
    pub Flags: i32,
    pub Template: Option<String>,
    pub SubTemplate: Option<String>,
    pub VertModifierType: i16,
    pub Shader: Option<String>,
    pub GenMask: Option<String>,
    pub StringGenMask: Option<String>,
    pub SurfaceType: Option<String>,
    pub Diffuse: Option<Color>,
    pub Specular: Option<Color>,
    pub Emissive: Option<Color>,
    pub Opacity: f64,
    pub Cloak: f64,
    pub Shininess: f64,
    pub Glossiness: f64,
    pub GlowAmount: f64,
    pub AlphaTest: f64,
    pub SubMaterials: Option<Vec<Material>>,
    pub PublicParams: Option<PublicParameters>,
    pub Textures: Option<Vec<Texture>>,
}

impl Material {
    /// C# `__Diffuse` getter.
    pub fn __Diffuse(&self) -> Option<String> { Color::Serialize(self.Diffuse.as_ref()) }
    /// C# `__Diffuse` setter.
    pub fn set__Diffuse(&mut self, value: Option<&str>) { self.Diffuse = Color::Deserialize(value); }
    /// C# `__Specular` getter.
    pub fn __Specular(&self) -> Option<String> { Color::Serialize(self.Specular.as_ref()) }
    /// C# `__Specular` setter.
    pub fn set__Specular(&mut self, value: Option<&str>) { self.Specular = Color::Deserialize(value); }
    /// C# `__Emissive` getter.
    pub fn __Emissive(&self) -> Option<String> { Color::Serialize(self.Emissive.as_ref()) }
    /// C# `__Emissive` setter.
    pub fn set__Emissive(&mut self, value: Option<&str>) { self.Emissive = Color::Deserialize(value); }

    /// C# `Material.FromFile`.
    pub fn FromFile(fileName: &str, stream: Option<Stream>) -> Option<Material> {
        let mut stream = stream?;
        let result = (|| -> Result<Material, String> {
            let xml = Binary_CryXml::new(&mut stream, false).map_err(|e| e.to_string())?;
            let root = xml.documentElement.as_ref().ok_or_else(|| {
                "Binary_CryXml kept a text document and did not expose CryXmlElement".to_string()
            })?;
            if root.name != "Material" { return Err(format!("<{0}> was not expected.", root.name)); }
            let mut fileData = readMaterial(root);
            fileData.SourceFileName = Some(fileName.replace('.', "_"));
            Ok(fileData)
        })();
        match result {
            Ok(fileData) => Some(fileData),
            Err(e) => { Log::error(&format!("{fileName} failed deserialize - {e}")); None }
        }
    }
}

fn attr<'a>(element: &'a CryXmlElement, name: &str) -> Option<&'a str> {
    element.attributes.iter().find(|(n, _)| n == name).map(|(_, v)| v.as_str())
}

fn child<'a>(element: &'a CryXmlElement, name: &str) -> Option<&'a CryXmlElement> {
    element.children.iter().find(|c| c.name == name)
}

fn parseOr<T: std::str::FromStr>(value: Option<&str>, fallback: T) -> T {
    value.and_then(|v| v.parse().ok()).unwrap_or(fallback)
}

fn readMaterial(element: &CryXmlElement) -> Material {
    let mut material = Material::default();
    material.Name = attr(element, "Name").map(|s| s.to_string());
    material.Flags = parseOr(attr(element, "MtlFlags"), 0);
    material.Template = attr(element, "MatTemplate").map(|s| s.to_string());
    material.SubTemplate = attr(element, "MatSubTemplate").map(|s| s.to_string());
    material.VertModifierType = parseOr(attr(element, "vertModifType"), 0);
    material.Shader = attr(element, "Shader").map(|s| s.to_string());
    material.GenMask = attr(element, "GenMask").map(|s| s.to_string());
    material.StringGenMask = attr(element, "StringGenMask").map(|s| s.to_string());
    material.SurfaceType = attr(element, "SurfaceType").map(|s| s.to_string());
    material.set__Diffuse(attr(element, "Diffuse"));
    material.set__Specular(attr(element, "Specular"));
    material.set__Emissive(attr(element, "Emissive"));
    material.Opacity = parseOr(attr(element, "Opacity"), 0.0);
    material.Cloak = parseOr(attr(element, "CloakAmount"), 0.0);
    material.Shininess = parseOr(attr(element, "Shininess"), 0.0);
    material.Glossiness = parseOr(attr(element, "Glossiness"), 0.0);
    material.GlowAmount = parseOr(attr(element, "GlowAmount"), 0.0);
    material.AlphaTest = parseOr(attr(element, "AlphaTest"), 0.0);
    if let Some(subs) = child(element, "SubMaterials") {
        material.SubMaterials = Some(subs.children.iter().filter(|c| c.name == "Material").map(readMaterial).collect());
    }
    if let Some(public) = child(element, "PublicParams") {
        material.PublicParams = Some(readPublic(public));
    }
    if let Some(textures) = child(element, "Textures") {
        material.Textures = Some(textures.children.iter().filter(|c| c.name == "Texture").map(readTexture).collect());
    }
    material
}

fn readPublic(element: &CryXmlElement) -> PublicParameters {
    PublicParameters {
        FresnelPower: attr(element, "FresnelPower").map(|s| s.to_string()),
        GlossFromDiffuseContrast: attr(element, "GlossFromDiffuseContrast").map(|s| s.to_string()),
        FresnelScale: attr(element, "FresnelScale").map(|s| s.to_string()),
        GlossFromDiffuseOffset: attr(element, "GlossFromDiffuseOffset").map(|s| s.to_string()),
        FresnelBias: attr(element, "FresnelBias").map(|s| s.to_string()),
        GlossFromDiffuseAmount: attr(element, "GlossFromDiffuseAmount").map(|s| s.to_string()),
        GlossFromDiffuseBrightness: attr(element, "GlossFromDiffuseBrightness").map(|s| s.to_string()),
        IndirectColor: attr(element, "IndirectColor").map(|s| s.to_string()),
        SpecMapChannelB: attr(element, "SpecMapChannelB").map(|s| s.to_string()),
        SpecMapChannelR: attr(element, "SpecMapChannelR").map(|s| s.to_string()),
        GlossMapChannelB: attr(element, "GlossMapChannelB").map(|s| s.to_string()),
        SpecMapChannelG: attr(element, "SpecMapChannelG").map(|s| s.to_string()),
        DirtTint: attr(element, "DirtTint").map(|s| s.to_string()),
        DirtGlossFactor: attr(element, "DirtGlossFactor").map(|s| s.to_string()),
        DirtTiling: attr(element, "DirtTiling").map(|s| s.to_string()),
        DirtStrength: attr(element, "DirtStrength").map(|s| s.to_string()),
        DirtMapAlphaInfluence: attr(element, "DirtMapAlphaInfluence").map(|s| s.to_string()),
        DetailBumpTillingU: attr(element, "DetailBumpTillingU").map(|s| s.to_string()),
        DetailDiffuseScale: attr(element, "DetailDiffuseScale").map(|s| s.to_string()),
        DetailBumpScale: attr(element, "DetailBumpScale").map(|s| s.to_string()),
        DetailGlossScale: attr(element, "DetailGlossScale").map(|s| s.to_string()),
    }
}

fn readTexture(element: &CryXmlElement) -> Texture {
    let mut texture = Texture::default();
    if let Some(map) = attr(element, "Map") { texture.set__Map(map); }
    texture.File = attr(element, "File").map(|s| s.to_string());
    texture.TexType = match attr(element, "TexType") {
        None => TypeEnum::Default,
        Some("0") | Some("Default") => TypeEnum::Default,
        Some("3") | Some("Environment") => TypeEnum::Environment,
        Some("5") | Some("Interface") => TypeEnum::Interface,
        Some("7") | Some("CubeMap") => TypeEnum::CubeMap,
        Some("Nearest Cube-Map probe for alpha blended") | Some("NearestCubeMap") | Some("8") => TypeEnum::NearestCubeMap,
        Some(other) => TypeEnum(other.parse().unwrap_or(0)),
    };
    if let Some(modifier) = child(element, "TexMod") {
        let mut m = TextureModifier::default();
        m.RotateType = parseOr(attr(modifier, "TexMod_RotateType"), 0);
        m.GenType = parseOr(attr(modifier, "TexMod_TexGenType"), 0);
        if let Some(projected) = attr(modifier, "TexMod_bTexGenProjected") {
            m.set__Projected(parseOr(Some(projected), 0));
        }
        m.TileU = parseOr(attr(modifier, "TileU"), 0.0);
        m.TileV = parseOr(attr(modifier, "TileV"), 0.0);
        m.OffsetU = parseOr(attr(modifier, "OffsetU"), 0.0);
        texture.Modifier = Some(m);
    }
    texture
}