// PORT-SOURCE: Families/GameX.Valve/Formats/Source2/Binary.cs
// PORT-SHA: 5db52ffb714470c8
// PORT-STATUS: partial
//
// Factory slot only: `Binary_Src`. Split out of Formats/Binary.cs.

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

unportedFactory!(Binary_Src);
