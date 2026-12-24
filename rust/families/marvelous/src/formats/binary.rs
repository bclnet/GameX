// PORT-SOURCE: Families/GameX.Marvelous/Formats/Binary.cs
// PORT-SHA: a5a3ace775cc63b4
// PORT-STATUS: done
//
// Binary_Marvelous stores an empty file list. ReadData throws NotImplementedException.
// The archive does not select this reader.

use std::io::{Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{ArcBinary, BinaryArchive, Stream, Task};
use gamex::meta::{FileSource, Tag};
use openx_vfx::vfx::VfsRead;

// #region Binary_Marvelous

pub struct Binary_Marvelous;

impl ArcBinary for Binary_Marvelous {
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
