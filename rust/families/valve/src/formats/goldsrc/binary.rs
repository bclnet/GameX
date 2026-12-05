// PORT-SOURCE: Families/GameX.Valve/Formats/GoldSrc/Binary.cs
// PORT-SHA: 5db52ffb714470c8
// PORT-STATUS: partial
//
// Factory slots only: `Binary_Mdl10` and `Binary_Wad3X`. `Binary_Wad3` and
// `Binary_Bsp30` are not ported. Split out of Formats/Binary.cs.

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

unportedFactory!(Binary_Mdl10);
unportedFactory!(Binary_Wad3X);
