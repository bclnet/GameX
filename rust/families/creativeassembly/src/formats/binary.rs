// The PFH reader lives in gamex-sega formats/pack. This stub keeps
// Binary_CreativeAssembly::current so this workspace member still builds.
// gamex-sega is not a workspace member yet, so this crate cannot path-depend on it.

use std::sync::{Arc, LazyLock};
use gamex::binary::ArcBinary;

pub struct Binary_CreativeAssembly;

impl Binary_CreativeAssembly {
    pub fn current() -> Arc<dyn ArcBinary> {
        static CURRENT: LazyLock<Arc<dyn ArcBinary>> = LazyLock::new(|| Arc::new(Binary_CreativeAssembly));
        CURRENT.clone()
    }
}

impl ArcBinary for Binary_CreativeAssembly {}
