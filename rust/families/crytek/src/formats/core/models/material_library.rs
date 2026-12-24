// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/Models/MaterialLibrary.cs
// PORT-SHA: fa318d8c9c9f5c2e
// PORT-STATUS: partial
//
// Ported: `MaterialLibrary` and `MaterialLibrary.Item`.
// C# `Guid` has no twin in this crate. `Item.Guid` is 16 bytes, default zero.

use crate::formats::core::material::Material;

/// C# `System.Guid`. No crate dependency supplies it.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Guid {
    pub bytes: [u8; 16],
}

/// C# `class MaterialLibrary`.
#[derive(Clone, Debug, Default)]
pub struct MaterialLibrary {
    pub GameName: Option<String>,
    pub BaseDirectory: Option<String>,
    pub MaterialLibraryItems: Vec<Item>,
}

/// C# `MaterialLibrary.Item`.
#[derive(Clone, Debug, Default)]
pub struct Item {
    pub Guid: Guid,
    pub MaterialFileSource: Option<String>,
    pub Material: Option<Material>,
}

impl MaterialLibrary {
    /// C# field initializer `MaterialLibraryItems = new List<Item>()`.
    pub fn new() -> Self { Self::default() }
}
