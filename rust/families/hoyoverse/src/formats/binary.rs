// PORT-SOURCE: Families/GameX.HoYoverse/Formats/Binary.cs
// PORT-SHA: fcf12443dd560799
// PORT-STATUS: done
//
// Binary_HoYoverse stores an empty file list. ReadData throws NotImplementedException.
// The archive does not select this reader.

use std::io::{Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_HoYoverse

pub struct Binary_HoYoverse;

impl ArcBinary for Binary_HoYoverse {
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
