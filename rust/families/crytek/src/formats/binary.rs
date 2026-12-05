// PORT-SOURCE: Families/GameX.Crytek/Formats/Binary.cs
// PORT-SHA: d2ed882b020ae856
// PORT-STATUS: partial
//
// `Binary_Cry3`, `Binary_CryXml`, and `Binary_CryFile` moved to
// `formats/cryengine`. Re-exported here so Arkane and Warhorse keep
// `formats::binary::Binary_Cry3`. Dunia factory slots stay: `Binary_Map`,
// `Binary_Xbt`, `Binary_Xbg`, `Binary_Fcb` live in `Formats/Dunia/Binary.cs`
// and have no Rust twin yet. `Binary_ArcheAge` and `Binary_Dunia` are not ported.

pub use crate::formats::cryengine::binary::{Binary_Cry3, Binary_CryFile, Binary_CryXml};

use std::io::{Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{FileSource, Tag};

macro_rules! unportedFactory {
    ($name:ident) => {
        pub struct $name;
        impl $name {
            pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
                Box::pin(async { Err(Error::new(ErrorKind::Unsupported, concat!(stringify!($name), " isn't ported"))) })
            }
        }
    };
}

unportedFactory!(Binary_Map);
unportedFactory!(Binary_Xbt);
unportedFactory!(Binary_Xbg);
unportedFactory!(Binary_Fcb);

