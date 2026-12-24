//! `gamex-monolith` re-exports the archive stub that moved into `gamex-wb`.
//!
//! `gamex-wb` does not depend on this crate, so the re-export is not a cycle.
//! `Binary_Lith` lives in `gamex-wb` at `formats/monolith+lithtech/binary.rs`.

pub use gamex_wb::monolith;
