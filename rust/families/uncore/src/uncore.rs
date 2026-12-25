// PORT-SOURCE: Families/GameX.Uncore/Uncore.cs
// PORT-SHA: 71cf8ed5340a4084
// PORT-STATUS: done
//
// `.start` is `Binary_Engine`. `.dds` is `Binary_Dds`. `.bik` and the other
// video extensions are `Binary_Bik`. `.zip` and `.plist` are
// not registered: C# does not list them here. `.lua` is `Binary_Txt`. `.ogg` is on the `.wav` / `.mp3`
// arm (`Binary_Snd`). `add` maps an extra extension onto an existing type.
// None adds nothing. The stored delegate is two arguments and passes None.
//
// C# finds UncoreArchive by name through Type.GetType; `register` adds it to
// gamex's type registry under the same name, and an app calls it at startup.

use std::collections::HashMap;
use std::io::{self, Error, ErrorKind};
use std::sync::Arc;
use gamex::archiveSource;
use gamex::binary::{newArchive, AssetFactory, Archive, Binary, BinaryState, Stream, Task};
use gamex::family::{registerType, ArchiveFactory, FamilyGame};
use gamex::meta::{extension, FileSource, Tag};
use crate::formats::binary::{Binary_Bik, Binary_Dds, Binary_Engine, Binary_Img, Binary_Pcx, Binary_Snd, Binary_Tga, Binary_TestTri, Binary_Txt};

pub fn register() {
    registerType::<ArchiveFactory>("GameX.Uncore.UncoreArchive, GameX.Uncore", |parent, state| Ok(UncoreArchive::new(parent, state)));
}

// UncoreFamily: C#'s is the base Family, which createFamily builds when no familyType is registered.

/// UncoreArchive
pub struct UncoreArchive {
    base: Binary,
}
archiveSource!(UncoreArchive);

impl UncoreArchive {
    pub fn new(parent: Option<Arc<dyn Archive>>, state: BinaryState) -> Arc<UncoreArchive> {
        let mut base = Binary::new(state);
        base.name = "Uncore".into();
        base.assetFactoryFunc = Some(Self::assetFactoryBound);
        newArchive(UncoreArchive { base })
    }

    // Factories

    fn assetFactoryBound(source: &FileSource, game: &FamilyGame) -> (Tag, Option<AssetFactory>) {
        Self::assetFactory(source, game, None)
    }

    // add: extra extension -> the type it joins. None adds nothing.
    pub fn assetFactory(source: &FileSource, game: &FamilyGame, add: Option<&HashMap<String, String>>) -> (Tag, Option<AssetFactory>) {
        let mut ext = extension(&source.path).to_lowercase();
        if let Some(add) = add {
            if let Some(typeExt) = add.get(&ext) { ext = typeExt.clone(); }
        }
        match ext.as_str() {
            ".txt" | ".ini" | ".cfg" | ".csv" | ".xml" => (Tag::Int(0), Some(Binary_Txt::factory)),
            ".lua" => (Tag::Int(0), Some(Binary_Txt::factory)),
            ".wav" | ".mp3" | ".ogg" => (Tag::Int(0), Some(Binary_Snd::factory)),
            ".bmp" | ".jpg" | ".png" | ".gif" | ".tiff" => (Tag::Int(0), Some(Binary_Img::factory)), // Exif
            ".pcx" => (Tag::Int(0), Some(Binary_Pcx::factory)),
            ".tga" => (Tag::Int(0), Some(Binary_Tga::factory)),
            ".dds" => (Tag::Int(0), Some(Binary_Dds::factory)),
            ".bik" | ".ogv" | ".avi" | ".wmv" | ".mp4" | ".mpg" | ".mpeg" | ".webm" | ".mov" | ".m4v" | ".mkv" => (Tag::Int(0), Some(Binary_Bik::factory)),
            ".start" => (Tag::Int(0), Some(Binary_Engine::factory)),
            _ => match source.path.as_str() {
                "testtri.gfx" => (Tag::Int(0), Some(Binary_TestTri::factory)),
                _ => (Tag::Int(0), None),
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::HashMap;
    use gamex::family::FamilyGame;
    use gamex::meta::FileSource;
    use crate::formats::binary::{Binary_Bik, Binary_Snd, Binary_Txt};

    #[test]
    fn oggUsesTheSoundFactoryAndADictionaryJoinsAType() {
        let game = FamilyGame::default();
        let file = |path: &str| FileSource { path: path.into(), ..Default::default() };
        let snd: Option<AssetFactory> = Some(Binary_Snd::factory);
        let txt: Option<AssetFactory> = Some(Binary_Txt::factory);
        let id = |path: &str, add: Option<&HashMap<String, String>>| {
            UncoreArchive::assetFactory(&file(path), &game, add).1.map(|f| f as usize)
        };
        let bik: Option<AssetFactory> = Some(Binary_Bik::factory);
        assert_eq!(id("a.bik", None), bik.map(|f| f as usize));
        assert_eq!(id("a.mp4", None), bik.map(|f| f as usize));
        assert_eq!(id("a.ogg", None), snd.map(|f| f as usize));
        assert_eq!(id("a.wav", None), snd.map(|f| f as usize));
        assert_eq!(id("a.mp3", None), snd.map(|f| f as usize));
        assert_eq!(id("a.lua", None), txt.map(|f| f as usize));
        let mut add = HashMap::new();
        add.insert(".dat".into(), ".txt".into());
        assert_eq!(id("a.dat", Some(&add)), txt.map(|f| f as usize));
        assert_eq!(id("a.dat", None), None);
        let mut wav = HashMap::new();
        wav.insert(".wav".into(), ".ogg".into());
        assert_eq!(id("a.wav", Some(&wav)), snd.map(|f| f as usize));
    }
}

impl Archive for UncoreArchive {
    fn base(&self) -> &Binary { &self.base }
    fn closing(&self) -> Task<'_, ()> { Box::pin(async { Ok(()) }) }
    fn opening(&self) -> Task<'_, ()> { Box::pin(async { Ok(()) }) }
    fn contains(&self, path: &Tag) -> io::Result<bool> { Ok(false) }
    fn getSource(&self, path: &Tag, throwOnError: bool) -> io::Result<(Option<Arc<dyn Archive>>, Option<Arc<FileSource>>)> { Err(Error::new(ErrorKind::Unsupported, "NotImplemented")) }
    fn getData<'a>(&'a self, path: &'a Tag, option: &'a Tag, throwOnError: bool) -> Task<'a, Option<Stream>> { Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplemented")) }) }
    fn getAsset<'a>(&'a self, path: &'a Tag, option: &'a Tag, throwOnError: bool) -> Task<'a, Tag> { Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplemented")) }) }
}
