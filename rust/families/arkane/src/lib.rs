//! Re-exports gamex-zenimax. The Arkane sources live in that crate.

pub mod arkane {
    pub use gamex_zenimax::arkane::*;
}
pub mod engines {
    pub mod ftl_object_builder {
        pub use gamex_zenimax::engines::ftl_object_builder::*;
    }
    pub mod fts_object_builder {
        pub use gamex_zenimax::engines::fts_object_builder::*;
    }
}
pub mod formats {
    pub mod binary {
        pub use gamex_zenimax::formats::binary::*;
    }
    pub mod danae {
        pub mod binary {
            pub use gamex_zenimax::formats::danae::binary::*;
        }
        pub mod eerie_types {
            pub use gamex_zenimax::formats::danae::eerie_types::*;
        }
    }
    pub mod source {
        pub use gamex_zenimax::formats::source::*;
    }
    pub mod void {
        pub use gamex_zenimax::formats::void::*;
    }
}
