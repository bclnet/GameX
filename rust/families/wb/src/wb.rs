// PORT-SOURCE: Families/GameX.WB/WB.cs
// PORT-SHA: d14f5af27f6f2329
// PORT-STATUS: partial
//
// Ported: WBArchive constructor (Binary_AC.Current, AssetFactoryFunc, UseFileId),
// GetPath, GetFileType, DbPropertyExtensionLookup, and register() under
// "GameX.WB.WBArchive, GameX.WB". The static Encoding.RegisterProvider call has
// no Rust counterpart.
// AssetFactory keeps every C# arm. Each arm whose FileTypes reader is still a
// todo stub under formats/boston+ac returns (0, None). Iteration is the same
// stub, so FILE_ID 0xFFFF0001 also returns (0, None). Arms C# already leaves
// null stay null: FileToId, MonitoredProperties, KeyMap, RenderMaterial,
// MaterialModifier, MaterialInstance, UILayout, ActionMap, MasterProperty,
// FontLocal, DbProperties, RenderMesh, WeenieDefaults, TreasureTable,
// CraftTable, Quests, GameEventTable, ItemMutation, and the default.
// ACGame.Loaded is unwired: DatabaseManager and the AC databases are still todo
// stubs, so registerGameLoaded is not called.
// ITransformAsset stays unwired: UnknownTransform is a stub.
// The Explorer must call register(), or opening WB fails with "unknown ArchiveType".

use std::io::{self, Error, ErrorKind};
use std::sync::Arc;

use gamex::binary::{newArchive, Archive, AssetFactory, BinaryArchive, BinaryState};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

use crate::formats::binary::Binary_AC;
use crate::formats::pakFileType::{ArchiveType, PakType};

/// Iteration.FILE_ID from Formats/Boston+AC/FileTypes.cs. The reader is not ported.
pub mod Iteration {
    pub const FILE_ID: u32 = 0xFFFF0001;
}

pub fn register() {
    registerType::<ArchiveFactory>("GameX.WB.WBArchive, GameX.WB", |parent, state| Ok(WBArchive::new(parent, state) as Arc<dyn Archive>));
}

/// ACGame
/// Ensures this instance.
pub struct ACGame;

impl ACGame {
    /// C# calls DatabaseManager.Loaded after the base Loaded. The Rust databases
    /// are still todo stubs, so this hook is not registered.
    pub fn Loaded(_game: &FamilyGame) -> io::Result<()> {
        Ok(())
    }
}

/// WBArchive
pub struct WBArchive;

impl WBArchive {
    /// Initializes a new instance of the WBArchive class.
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<BinaryArchive> {
        let mut s = BinaryArchive::new(parent, state, Some(Binary_AC::current()));
        s.base.assetFactoryFunc = Some(Self::AssetFactory);
        s.useFileId = true;
        newArchive(s)
    }

    // #region Factories

    pub fn GetPath(source: &FileSource, r: &mut dyn VfsRead, pakType: u32, fileType: &mut Option<ArchiveType>) -> io::Result<String> {
        if source.id as u32 == Iteration::FILE_ID { *fileType = None; return Ok("Iteration".into()); }
        let (kind, ext) = Self::GetFileType(source, pakType);
        let Some(kind) = kind else { *fileType = None; return Ok(format!("{:08X}", source.id as u32)); };
        *fileType = Some(kind);
        Ok(match ext {
            ArchiveExt::None => format!("{}/{:08X}", kind.name(), source.id as u32),
            ArchiveExt::Name(extension) => format!("{}/{:08X}.{extension}", kind.name(), source.id as u32),
            ArchiveExt::Lookup(func) => format!("{}/{:08X}.{}", kind.name(), source.id as u32, func(source, r)?),
        })
    }

    fn AssetFactory(source: &FileSource, _game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        let (_pakType, kind) = tag2(source);
        if source.id as u32 == Iteration::FILE_ID { return (Tag::Int(0), None); } // Iteration is not ported
        else if kind.is_none() { return (Tag::Int(0), None); }
        else { return match kind.unwrap() {
            ArchiveType::LandBlock => (Tag::Int(0), None), // Landblock is not ported
            ArchiveType::LandBlockInfo => (Tag::Int(0), None), // LandblockInfo is not ported
            ArchiveType::EnvCell => (Tag::Int(0), None), // EnvCell is not ported
            //ArchiveType.LandBlockObjects => (0, null),
            //ArchiveType.Instantiation => (0, null),
            ArchiveType::GfxObject => (Tag::Int(0), None), // GfxObj is not ported
            ArchiveType::Setup => (Tag::Int(0), None), // SetupModel is not ported
            ArchiveType::Animation => (Tag::Int(0), None), // Animation is not ported
            //ArchiveType.AnimationHook => (0, null),
            ArchiveType::Palette => (Tag::Int(0), None), // Palette is not ported
            ArchiveType::SurfaceTexture => (Tag::Int(0), None), // SurfaceTexture is not ported
            ArchiveType::Texture => (Tag::Int(0), None), // Texture is not ported
            ArchiveType::Surface => (Tag::Int(0), None), // Surface is not ported
            ArchiveType::MotionTable => (Tag::Int(0), None), // MotionTable is not ported
            ArchiveType::Wave => (Tag::Int(0), None), // Wave is not ported
            ArchiveType::Environment => (Tag::Int(0), None), // Environment is not ported
            ArchiveType::ChatPoseTable => (Tag::Int(0), None), // ChatPoseTable is not ported
            ArchiveType::ObjectHierarchy => (Tag::Int(0), None), // GeneratorTable is not ported //: Name wayoff
            ArchiveType::BadData => (Tag::Int(0), None), // BadData is not ported
            ArchiveType::TabooTable => (Tag::Int(0), None), // TabooTable is not ported
            ArchiveType::FileToId => (Tag::Int(0), None),
            ArchiveType::NameFilterTable => (Tag::Int(0), None), // NameFilterTable is not ported
            ArchiveType::MonitoredProperties => (Tag::Int(0), None),
            ArchiveType::PaletteSet => (Tag::Int(0), None), // PaletteSet is not ported
            ArchiveType::Clothing => (Tag::Int(0), None), // ClothingTable is not ported
            ArchiveType::DegradeInfo => (Tag::Int(0), None), // GfxObjDegradeInfo is not ported
            ArchiveType::Scene => (Tag::Int(0), None), // Scene is not ported
            ArchiveType::Region => (Tag::Int(0), None), // RegionDesc is not ported
            ArchiveType::KeyMap => (Tag::Int(0), None),
            ArchiveType::RenderTexture => (Tag::Int(0), None), // RenderTexture is not ported
            ArchiveType::RenderMaterial => (Tag::Int(0), None),
            ArchiveType::MaterialModifier => (Tag::Int(0), None),
            ArchiveType::MaterialInstance => (Tag::Int(0), None),
            ArchiveType::SoundTable => (Tag::Int(0), None), // SoundTable is not ported
            ArchiveType::UILayout => (Tag::Int(0), None),
            ArchiveType::EnumMapper => (Tag::Int(0), None), // EnumMapper is not ported
            ArchiveType::StringTable => (Tag::Int(0), None), // StringTable is not ported
            ArchiveType::DidMapper => (Tag::Int(0), None), // DidMapper is not ported
            ArchiveType::ActionMap => (Tag::Int(0), None),
            ArchiveType::DualDidMapper => (Tag::Int(0), None), // DualDidMapper is not ported
            ArchiveType::String => (Tag::Int(0), None), // LanguageString is not ported //: Name wayoff
            ArchiveType::ParticleEmitter => (Tag::Int(0), None), // ParticleEmitterInfo is not ported
            ArchiveType::PhysicsScript => (Tag::Int(0), None), // PhysicsScript is not ported
            ArchiveType::PhysicsScriptTable => (Tag::Int(0), None), // PhysicsScriptTable is not ported
            ArchiveType::MasterProperty => (Tag::Int(0), None),
            ArchiveType::Font => (Tag::Int(0), None), // Font is not ported
            ArchiveType::FontLocal => (Tag::Int(0), None),
            ArchiveType::StringState => (Tag::Int(0), None), // LanguageInfo is not ported //: Name wayoff
            ArchiveType::DbProperties => (Tag::Int(0), None),
            ArchiveType::RenderMesh => (Tag::Int(0), None),
            ArchiveType::WeenieDefaults => (Tag::Int(0), None),
            ArchiveType::CharacterGenerator => (Tag::Int(0), None), // CharGen is not ported
            ArchiveType::SecondaryAttributeTable => (Tag::Int(0), None), // SecondaryAttributeTable is not ported
            ArchiveType::SkillTable => (Tag::Int(0), None), // SkillTable is not ported
            ArchiveType::SpellTable => (Tag::Int(0), None), // SpellTable is not ported
            ArchiveType::SpellComponentTable => (Tag::Int(0), None), // SpellComponentTable is not ported
            ArchiveType::TreasureTable => (Tag::Int(0), None),
            ArchiveType::CraftTable => (Tag::Int(0), None),
            ArchiveType::XpTable => (Tag::Int(0), None), // XpTable is not ported
            ArchiveType::Quests => (Tag::Int(0), None),
            ArchiveType::GameEventTable => (Tag::Int(0), None),
            ArchiveType::QualityFilter => (Tag::Int(0), None), // QualityFilter is not ported
            ArchiveType::CombatTable => (Tag::Int(0), None), // CombatManeuverTable is not ported
            ArchiveType::ItemMutation => (Tag::Int(0), None),
            ArchiveType::ContractTable => (Tag::Int(0), None), // ContractTable is not ported
            _ => (Tag::Int(0), None),
        }; }
    }

    pub fn GetFileType(source: &FileSource, pakType: u32) -> (Option<ArchiveType>, ArchiveExt) {
        let objectId = source.id as u32;
        if pakType == PakType::Cell as u32 {
            if (objectId & 0xFFFF) == 0xFFFF { return (Some(ArchiveType::LandBlock), ArchiveExt::Name("land")); }
            else if (objectId & 0xFFFF) == 0xFFFE { return (Some(ArchiveType::LandBlockInfo), ArchiveExt::Name("lbi")); }
            else { return (Some(ArchiveType::EnvCell), ArchiveExt::Name("cell")); }
        }
        else if pakType == PakType::Portal as u32 {
            match objectId >> 24 {
                0x01 => return (Some(ArchiveType::GfxObject), ArchiveExt::Name("obj")),
                0x02 => return (Some(ArchiveType::Setup), ArchiveExt::Name("set")),
                0x03 => return (Some(ArchiveType::Animation), ArchiveExt::Name("anm")),
                0x04 => return (Some(ArchiveType::Palette), ArchiveExt::Name("pal")),
                0x05 => return (Some(ArchiveType::SurfaceTexture), ArchiveExt::Name("texture")),
                0x06 => return (Some(ArchiveType::Texture), ArchiveExt::Name("tex")), // new ArchiveExtensionAttribute(typeof(FormatExtensions), "TextureExtensionLookup").Value);
                0x08 => return (Some(ArchiveType::Surface), ArchiveExt::Name("surface")),
                0x09 => return (Some(ArchiveType::MotionTable), ArchiveExt::Name("dsc")),
                0x0A => return (Some(ArchiveType::Wave), ArchiveExt::Name("wav")),
                0x0D => return (Some(ArchiveType::Environment), ArchiveExt::Name("env")),
                0x0F => return (Some(ArchiveType::PaletteSet), ArchiveExt::Name("pst")),
                0x10 => return (Some(ArchiveType::Clothing), ArchiveExt::Name("clo")),
                0x11 => return (Some(ArchiveType::DegradeInfo), ArchiveExt::Name("deg")),
                0x12 => return (Some(ArchiveType::Scene), ArchiveExt::Name("scn")),
                0x13 => return (Some(ArchiveType::Region), ArchiveExt::Name("rgn")),
                0x14 => return (Some(ArchiveType::KeyMap), ArchiveExt::Name("keymap")),
                0x15 => return (Some(ArchiveType::RenderTexture), ArchiveExt::Name("rtexture")),
                0x16 => return (Some(ArchiveType::RenderMaterial), ArchiveExt::Name("mat")),
                0x17 => return (Some(ArchiveType::MaterialModifier), ArchiveExt::Name("mm")),
                0x18 => return (Some(ArchiveType::MaterialInstance), ArchiveExt::Name("mi")),
                0x20 => return (Some(ArchiveType::SoundTable), ArchiveExt::Name("stb")),
                0x22 => return (Some(ArchiveType::EnumMapper), ArchiveExt::Name("emp")),
                0x25 => return (Some(ArchiveType::DidMapper), ArchiveExt::Name("imp")),
                0x26 => return (Some(ArchiveType::ActionMap), ArchiveExt::Name("actionmap")),
                0x27 => return (Some(ArchiveType::DualDidMapper), ArchiveExt::Name("dimp")),
                0x30 => return (Some(ArchiveType::CombatTable), ArchiveExt::None),
                0x31 => return (Some(ArchiveType::String), ArchiveExt::Name("str")),
                0x32 => return (Some(ArchiveType::ParticleEmitter), ArchiveExt::Name("emt")),
                0x33 => return (Some(ArchiveType::PhysicsScript), ArchiveExt::Name("pes")),
                0x34 => return (Some(ArchiveType::PhysicsScriptTable), ArchiveExt::Name("pet")),
                0x39 => return (Some(ArchiveType::MasterProperty), ArchiveExt::Name("mpr")),
                0x40 => return (Some(ArchiveType::Font), ArchiveExt::Name("font")),
                0x78 => return (Some(ArchiveType::DbProperties), ArchiveExt::Lookup(Self::DbPropertyExtensionLookup)),
                _ => {}
            }
            match objectId >> 16 {
                0x0E01 => return (Some(ArchiveType::QualityFilter), ArchiveExt::None),
                0x0E02 => return (Some(ArchiveType::MonitoredProperties), ArchiveExt::Name("monprop")),
                _ => {}
            }
            if objectId == 0x0E000002 { return (Some(ArchiveType::CharacterGenerator), ArchiveExt::None); }
            else if objectId == 0x0E000003 { return (Some(ArchiveType::SecondaryAttributeTable), ArchiveExt::None); }
            else if objectId == 0x0E000004 { return (Some(ArchiveType::SkillTable), ArchiveExt::None); }
            else if objectId == 0x0E000007 { return (Some(ArchiveType::ChatPoseTable), ArchiveExt::Name("cps")); }
            else if objectId == 0x0E00000D { return (Some(ArchiveType::ObjectHierarchy), ArchiveExt::Name("hrc")); }
            else if objectId == 0x0E00000E { return (Some(ArchiveType::SpellTable), ArchiveExt::Name("cps")); }
            else if objectId == 0x0E00000F { return (Some(ArchiveType::SpellComponentTable), ArchiveExt::Name("cps")); }
            else if objectId == 0x0E000018 { return (Some(ArchiveType::XpTable), ArchiveExt::Name("cps")); }
            else if objectId == 0xE00001A { return (Some(ArchiveType::BadData), ArchiveExt::Name("bad")); }
            else if objectId == 0x0E00001D { return (Some(ArchiveType::ContractTable), ArchiveExt::None); }
            else if objectId == 0x0E00001E { return (Some(ArchiveType::TabooTable), ArchiveExt::Name("taboo")); }
            else if objectId == 0x0E00001F { return (Some(ArchiveType::FileToId), ArchiveExt::None); }
            else if objectId == 0x0E000020 { return (Some(ArchiveType::NameFilterTable), ArchiveExt::Name("nft")); }
        }
        if pakType == PakType::Language as u32 {
            match objectId >> 24 {
                0x21 => return (Some(ArchiveType::UILayout), ArchiveExt::None),
                0x23 => return (Some(ArchiveType::StringTable), ArchiveExt::None),
                0x41 => return (Some(ArchiveType::StringState), ArchiveExt::None),
                _ => {}
            }
        }
        println!("Unknown file type: {objectId:08X}");
        (None, ArchiveExt::None)
    }

    fn DbPropertyExtensionLookup(_source: &FileSource, _r: &mut dyn VfsRead) -> io::Result<String> {
        Ok(match 0 {
            0 => "dbpc".into(),
            1 => "pmat".into(),
            _ => return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")),
        })
    }

    // #endregion
}

#[derive(Clone, Copy)]
pub enum ArchiveExt {
    None,
    Name(&'static str),
    Lookup(fn(&FileSource, &mut dyn VfsRead) -> io::Result<String>),
}

fn tag2(source: &FileSource) -> (u32, Option<ArchiveType>) {
    source.tag2.asAny().and_then(|z| z.downcast_ref::<(u32, Option<ArchiveType>)>().copied()).unwrap_or((0, None))
}

// #region Transforms
// ITransformAsset stays unwired.
// #endregion
