//! `gamex-zenimax` — ID, Arkane, and Bethesda.
//!
//! id Tech readers are formats/id+idtech (module idtech). Danae is formats/arkane+danae (module danae).
//! Creation readers are formats/bethesda+creation (module creation). gamex-id is not a dependency:
//! valve depends on gamex-id, so depending on it here would cycle once
//! gamex-id re-exported this crate.

pub mod arkane;
pub mod bethesda;
pub mod builders;
pub mod clients;
pub mod engines;
pub mod formats;
pub mod games;
pub mod id;
pub mod managers;
