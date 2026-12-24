// PORT-SOURCE: Families/GameX.WB/Formats/PakFileType.cs
// PORT-SHA: 4601fb7b26c4b532
// PORT-STATUS: partial
//
// Ported: PakType and ArchiveType, which Binary_AC and WBArchive.GetFileType use.
// PakTypeAttribute, ArchiveTypeAttribute, ArchiveExtensionAttribute, and
// ArchiveIdRangeAttribute stay out: Rust has no field attributes, and GetFileType
// already names the extensions those attributes carry.
// Texture's attribute names WBArchive.TextureExtensionLookup, which WB.cs does not
// define; GetFileType returns "tex" for that id, matching the live C# arm.

/// File types inside .dat files. These constants were extracted from the decompiled client
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum PakType {
    Portal = 1, // client_portal.dat and client_highres.dat both have this value
    Cell = 2, // client_cell_1.dat
    // This is not explicity defined in the client, but we may want to use these
    Language = 3, // client_local_English.dat
}

impl PakType {
    pub fn fromRaw(v: u32) -> Option<Self> {
        Some(match v {
            1 => Self::Portal,
            2 => Self::Cell,
            3 => Self::Language,
            _ => return None,
        })
    }
}

/// File types inside .dat files. These constants were extracted from the decompiled client
#[repr(u32)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ArchiveType {
    /// File Format:
    ///     DWORD LandblockId
    ///     DWORD LandblockInfoId
    ///     WORD x 81 = Terrain Map
    ///     WORD x 81 = Height Map
    LandBlock = 1, // DB_TYPE_LANDBLOCK

    /// File Format:
    ///     DWORD LandblockId
    ///     DWORD Number of Cells
    ///     DWORD Number of static objects (numObj)
    ///         numObj of:
    ///             DWORD Static Object id
    ///             POSITION Object Position
    ///     WORD Building Count (numBldg)
    ///     WORD Building Flags
    ///         numBldg of:
    ///             DWORD MeshId
    ///             POSITION Building Position
    ///     DWORD unknown
    ///     DWORD numPortals
    ///         numPortals of:
    ///             WORD Flags
    ///             WORD CellID
    ///             WORD Unknown
    ///             WORD numCells
    ///                 numCells of:
    ///                     WORD CellID
    ///
    /// POSITION ::
    ///     FLOAT Vector.X
    ///     FLOAT Vector.Y
    ///     FLOAT Vector.Z
    ///     FLOAT Quat.W
    ///     FLOAT Quat.X
    ///     FLOAT Quat.Y
    ///     FLOAT Quat.Z
    LandBlockInfo = 2, // DB_TYPE_LBI

    EnvCell = 3, // DB_TYPE_ENVCELL

    /// usage of this is currently unknown. exists in the client, but has no discernable
    /// source dat file. appears to be a server file not distributed to clients.
    LandBlockObjects = 4, // DB_TYPE_LBO

    /// usage of this is currently unknown. exists in the client, but has no discernable
    /// source dat file. appears to be a server file not distributed to clients.
    Instantiation = 5, // DB_TYPE_INSTANTIATION

    GfxObject = 6, // DB_TYPE_GFXOBJ
    Setup = 7, // DB_TYPE_SETUP
    Animation = 8, // DB_TYPE_ANIM

    /// usage of this is currently unknown. exists in the client, but has no discernable
    /// source dat file. appears to be a server file not distributed to clients.
    AnimationHook = 9, // DB_TYPE_ANIMATION_HOOK

    Palette = 10, // DB_TYPE_PALETTE
    SurfaceTexture = 11, // DB_TYPE_SURFACETEXTURE

    /// the 5th dword of these files has values from the following enum:
    /// https://msdn.microsoft.com/en-us/library/windows/desktop/bb172558(v=vs.85).aspx
    /// plus the additional values:
    ///     0x000000F4 - Same as 0x00000001C / D3DFMT_A8
    ///     0x000001F4 - JPEG
    ///
    /// all the files contain a 6-DWORD header (offset indices):
    ///     0: objectId
    ///     4: unknown
    ///     8: width
    ///     12: height
    ///     16: format (see above)
    ///     20: length
    Texture = 12, // DB_TYPE_RENDERSURFACE

    /// indexed in client as "materials" for some reason
    Surface = 13, // DB_TYPE_SURFACE

    MotionTable = 14, // DB_TYPE_MTABLE

    /// indexed as "sound" in the client
    Wave = 15, // DB_TYPE_WAVE

    Environment = 16, // DB_TYPE_ENVIRONMENT

    /// indexed as "ui" in the client
    ChatPoseTable = 17, // DB_TYPE_CHAT_POSE_TABLE

    /// indexed as "DungeonCfgs" in the client
    ObjectHierarchy = 18, // DB_TYPE_OBJECT_HIERARCHY

    /// indexed as "weenie" in the client
    BadData = 19, // DB_TYPE_BADDATA

    /// indexed as "weenie" in the client
    TabooTable = 20, // DB_TYPE_TABOO_TABLE

    FileToId = 21, // DB_TYPE_FILE2ID_TABLE

    /// indexed as "namefilter" in the client
    NameFilterTable = 22, // DB_TYPE_NAME_FILTER_TABLE

    /// indexed as "properties" in the client
    MonitoredProperties = 23, // DB_TYPE_MONITOREDPROPERTIES

    PaletteSet = 24, // DB_TYPE_PAL_SET
    Clothing = 25, // DB_TYPE_CLOTHING
    DegradeInfo = 26, // DB_TYPE_DEGRADEINFO
    Scene = 27, // DB_TYPE_SCENE

    /// indexed as "landscape" by the client
    Region = 28, // DB_TYPE_REGION

    KeyMap = 29, // DB_TYPE_KEYMAP

    /// indexed as "textures" in the client
    RenderTexture = 30, // DB_TYPE_RENDERTEXTURE

    /// indexed as "materials" in the client
    RenderMaterial = 31, // DB_TYPE_RENDERMATERIAL

    /// indexed as "materials" in the client
    MaterialModifier = 32, // DB_TYPE_MATERIALMODIFIER

    /// indexed as "materials" in the client
    MaterialInstance = 33, // DB_TYPE_MATERIALINSTANCE

    /// SoundTable
    SoundTable = 34, // DB_TYPE_STABLE

    /// This is in the Language dat (client_local_English.dat)
    UILayout = 35, // DB_TYPE_UI_LAYOUT

    /// indexed as "emp" in the client
    EnumMapper = 36, // DB_TYPE_ENUM_MAPPER

    /// This is in the Language dat (client_local_English.dat)
    StringTable = 37, // DB_TYPE_STRING_TABLE

    /// indexed as "emp/idmap" in the client
    DidMapper = 38, // DB_TYPE_DID_MAPPER

    ActionMap = 39, // DB_TYPE_ACTIONMAP

    /// indexed as "emp/idmap" in the client
    DualDidMapper = 40, // DB_TYPE_DUAL_DID_MAPPER

    String = 41, // DB_TYPE_STRING

    /// inedexed as "emt" in the client
    ParticleEmitter = 42, // DB_TYPE_PARTICLE_EMITTER

    /// inedexed as "pes" in the client
    PhysicsScript = 43, // DB_TYPE_PHYSICS_SCRIPT

    /// inedexed as "pet" in the client
    PhysicsScriptTable = 44, // DB_TYPE_PHYSICS_SCRIPT_TABLE

    /// inedexed as "emt/property" in the client
    MasterProperty = 45, // DB_TYPE_MASTER_PROPERTY

    Font = 46, // DB_TYPE_FONT
    FontLocal = 47, // DB_TYPE_FONT_LOCAL

    /// This is located in the Language dat (client_local_English.dat)
    /// "stringtable" in the client
    StringState = 48, // DB_TYPE_STRING_STATE

    DbProperties = 49, // DB_TYPE_DBPROPERTIES

    /// indexed as "mesh" in the client
    RenderMesh = 67, // DB_TYPE_RENDER_MESH

    // the following special files are called out in a different section of the decompiled client:
    WeenieDefaults = 97, // DB_TYPE_WEENIE_DEF
    CharacterGenerator = 98, // DB_TYPE_CHAR_GEN_0
    SecondaryAttributeTable = 99, // DB_TYPE_ATTRIBUTE_2ND_TABLE_0
    SkillTable = 100, // DB_TYPE_SKILL_TABLE_0
    SpellTable = 101, // DB_TYPE_SPELL_TABLE_0
    SpellComponentTable = 102, // DB_TYPE_SPELLCOMPONENT_TABLE_0
    TreasureTable = 103, // DB_TYPE_W_TREASURE_SYSTEM //:SKY IdRangeError
    CraftTable = 104, // DB_TYPE_W_CRAFT_TABLE
    XpTable = 105, // DB_TYPE_XP_TABLE_0
    Quests = 106, // DB_TYPE_QUEST_DEF_DB_0
    GameEventTable = 107, // DB_TYPE_GAME_EVENT_DB
    QualityFilter = 108, // DB_TYPE_QUALITY_FILTER_0
    CombatTable = 109, // DB_TYPE_COMBAT_TABLE_0
    ItemMutation = 110, // DB_TYPE_MUTATE_FILTER
    ContractTable = 111, // DB_TYPE_CONTRACT_TABLE_0
}

impl ArchiveType {
    pub fn fromRaw(v: u32) -> Option<Self> {
        Some(match v {
            1 => Self::LandBlock,
            2 => Self::LandBlockInfo,
            3 => Self::EnvCell,
            4 => Self::LandBlockObjects,
            5 => Self::Instantiation,
            6 => Self::GfxObject,
            7 => Self::Setup,
            8 => Self::Animation,
            9 => Self::AnimationHook,
            10 => Self::Palette,
            11 => Self::SurfaceTexture,
            12 => Self::Texture,
            13 => Self::Surface,
            14 => Self::MotionTable,
            15 => Self::Wave,
            16 => Self::Environment,
            17 => Self::ChatPoseTable,
            18 => Self::ObjectHierarchy,
            19 => Self::BadData,
            20 => Self::TabooTable,
            21 => Self::FileToId,
            22 => Self::NameFilterTable,
            23 => Self::MonitoredProperties,
            24 => Self::PaletteSet,
            25 => Self::Clothing,
            26 => Self::DegradeInfo,
            27 => Self::Scene,
            28 => Self::Region,
            29 => Self::KeyMap,
            30 => Self::RenderTexture,
            31 => Self::RenderMaterial,
            32 => Self::MaterialModifier,
            33 => Self::MaterialInstance,
            34 => Self::SoundTable,
            35 => Self::UILayout,
            36 => Self::EnumMapper,
            37 => Self::StringTable,
            38 => Self::DidMapper,
            39 => Self::ActionMap,
            40 => Self::DualDidMapper,
            41 => Self::String,
            42 => Self::ParticleEmitter,
            43 => Self::PhysicsScript,
            44 => Self::PhysicsScriptTable,
            45 => Self::MasterProperty,
            46 => Self::Font,
            47 => Self::FontLocal,
            48 => Self::StringState,
            49 => Self::DbProperties,
            67 => Self::RenderMesh,
            97 => Self::WeenieDefaults,
            98 => Self::CharacterGenerator,
            99 => Self::SecondaryAttributeTable,
            100 => Self::SkillTable,
            101 => Self::SpellTable,
            102 => Self::SpellComponentTable,
            103 => Self::TreasureTable,
            104 => Self::CraftTable,
            105 => Self::XpTable,
            106 => Self::Quests,
            107 => Self::GameEventTable,
            108 => Self::QualityFilter,
            109 => Self::CombatTable,
            110 => Self::ItemMutation,
            111 => Self::ContractTable,
            _ => return None,
        })
    }

    /// C# enum `ToString()`, the name `GetPath` writes into the file path.
    pub fn name(self) -> &'static str {
        match self {
            Self::LandBlock => "LandBlock",
            Self::LandBlockInfo => "LandBlockInfo",
            Self::EnvCell => "EnvCell",
            Self::LandBlockObjects => "LandBlockObjects",
            Self::Instantiation => "Instantiation",
            Self::GfxObject => "GfxObject",
            Self::Setup => "Setup",
            Self::Animation => "Animation",
            Self::AnimationHook => "AnimationHook",
            Self::Palette => "Palette",
            Self::SurfaceTexture => "SurfaceTexture",
            Self::Texture => "Texture",
            Self::Surface => "Surface",
            Self::MotionTable => "MotionTable",
            Self::Wave => "Wave",
            Self::Environment => "Environment",
            Self::ChatPoseTable => "ChatPoseTable",
            Self::ObjectHierarchy => "ObjectHierarchy",
            Self::BadData => "BadData",
            Self::TabooTable => "TabooTable",
            Self::FileToId => "FileToId",
            Self::NameFilterTable => "NameFilterTable",
            Self::MonitoredProperties => "MonitoredProperties",
            Self::PaletteSet => "PaletteSet",
            Self::Clothing => "Clothing",
            Self::DegradeInfo => "DegradeInfo",
            Self::Scene => "Scene",
            Self::Region => "Region",
            Self::KeyMap => "KeyMap",
            Self::RenderTexture => "RenderTexture",
            Self::RenderMaterial => "RenderMaterial",
            Self::MaterialModifier => "MaterialModifier",
            Self::MaterialInstance => "MaterialInstance",
            Self::SoundTable => "SoundTable",
            Self::UILayout => "UILayout",
            Self::EnumMapper => "EnumMapper",
            Self::StringTable => "StringTable",
            Self::DidMapper => "DidMapper",
            Self::ActionMap => "ActionMap",
            Self::DualDidMapper => "DualDidMapper",
            Self::String => "String",
            Self::ParticleEmitter => "ParticleEmitter",
            Self::PhysicsScript => "PhysicsScript",
            Self::PhysicsScriptTable => "PhysicsScriptTable",
            Self::MasterProperty => "MasterProperty",
            Self::Font => "Font",
            Self::FontLocal => "FontLocal",
            Self::StringState => "StringState",
            Self::DbProperties => "DbProperties",
            Self::RenderMesh => "RenderMesh",
            Self::WeenieDefaults => "WeenieDefaults",
            Self::CharacterGenerator => "CharacterGenerator",
            Self::SecondaryAttributeTable => "SecondaryAttributeTable",
            Self::SkillTable => "SkillTable",
            Self::SpellTable => "SpellTable",
            Self::SpellComponentTable => "SpellComponentTable",
            Self::TreasureTable => "TreasureTable",
            Self::CraftTable => "CraftTable",
            Self::XpTable => "XpTable",
            Self::Quests => "Quests",
            Self::GameEventTable => "GameEventTable",
            Self::QualityFilter => "QualityFilter",
            Self::CombatTable => "CombatTable",
            Self::ItemMutation => "ItemMutation",
            Self::ContractTable => "ContractTable",
        }
    }
}
