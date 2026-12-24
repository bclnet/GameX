// PORT-SOURCE: Families/GameX.BandaiNamco/Formats/Binary.cs
// PORT-SHA: 8f9c3a0343d3a0ce
// PORT-STATUS: done
//
// Binary_BandaiNamco stores an empty file list. ReadData throws NotImplementedException.
// The archive does not select this reader.

use std::io::{Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_BandaiNamco

pub struct Binary_BandaiNamco;

impl ArcBinary for Binary_BandaiNamco {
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
