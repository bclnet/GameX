// PORT-SOURCE: Families/GameX.TakeTwo/Formats/Binary.Rockstar.cs
// PORT-STATUS: partial
//
// Binary_Abc reads nothing. Binary_XXX stores an empty file list. ReadData throws NotImplementedException.
// Python has no twin for this file.

use std::io::{Error, ErrorKind};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, IHaveMetaInfo, MetaInfo, MetaManager, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_Abc

pub struct Binary_Abc;

impl Binary_Abc {
    pub fn new(_r: &mut dyn VfsRead) -> Self { Self }
}

impl IHaveMetaInfo for Binary_Abc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, _file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![MetaInfo::new(Some("BinaryPak".into()), Tag::None, vec![], false)]
    }
}

// #endregion

// #region Binary_XXX

pub struct Binary_XXX;

impl Binary_XXX {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_XXX));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_XXX {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion
