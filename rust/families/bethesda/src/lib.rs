//! Re-exports gamex-zenimax. The Bethesda sources live in that crate.
//! formats::records stays the old path. The file is formats/creation/records.rs.

pub mod bethesda {
    pub use gamex_zenimax::bethesda::*;
}
pub mod builders {
    pub mod map_image_builder {
        pub use gamex_zenimax::builders::map_image_builder::*;
    }
}
pub mod clients {
    pub mod morrowind {
        pub mod client {
            pub use gamex_zenimax::clients::morrowind::client::*;
        }
    }
}
pub mod formats {
    pub mod records {
        pub use gamex_zenimax::formats::creation::records::*;
    }
    pub mod gamebryo {
        pub use gamex_zenimax::formats::gamebryo::*;
    }
    pub mod creation2 {
        pub use gamex_zenimax::formats::creation2::*;
    }
    pub mod creation {
        pub use gamex_zenimax::formats::creation::*;
    }
}
pub mod games {
    pub mod database {
        pub use gamex_zenimax::games::database::*;
    }
    pub mod database_cell {
        pub use gamex_zenimax::games::database_cell::*;
    }
    pub mod database_manager {
        pub use gamex_zenimax::games::database_manager::*;
    }
}
pub mod managers {
    pub use gamex_zenimax::managers::*;
}
