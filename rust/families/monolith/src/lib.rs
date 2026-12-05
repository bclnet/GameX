//! `gamex-monolith` re-exports the archive stub that moved into `gamex-wb`.
//!
//! `gamex-wb` does not depend on this crate, so the re-export is not a cycle.
//! `Binary_Lith` has no Rust file to move.

pub use gamex_wb::monolith;
