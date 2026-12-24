// CTG
// PORT-SOURCE: Families/GameX.Embracer/Formats/Binary.Volition.cs
// PORT-STATUS: partial
//
// Ported: Binary_Ctg.Read sets Files empty and returns. ReadData throws.
// A VPP or VP listing is not invented.

use std::io::{Error, ErrorKind};
use std::sync::{Arc, LazyLock};
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_Ctg

pub struct Binary_Ctg;

impl Binary_Ctg {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_Ctg));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_Ctg {
    fn read<'a>(&'a self, source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _tag: &'a Tag) -> Task<'a, ()> {
        Box::pin(async move {
            source.setFiles(Some(Vec::new()));
            Ok(())
        })
    }

    fn readData<'a>(&'a self, _source: &'a BinaryArchive, _r: Option<&'a mut dyn VfsRead>, _file: &'a Arc<FileSource>, _option: &'a Tag) -> Task<'a, Option<Stream>> {
        Box::pin(async move { Err(Error::new(ErrorKind::Unsupported, "NotImplementedException")) })
    }
}

// #endregion
