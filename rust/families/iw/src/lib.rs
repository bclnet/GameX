//! Re-export. The IW sources live in `gamex-activision`.

pub use gamex_activision::iw;

pub mod formats {
    pub use gamex_activision::formats::binary;
    pub use gamex_activision::formats::fastfile::fast_file;
}
