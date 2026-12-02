//! `gamex-engine-ogre` — 1:1 port of .NET project `GameX.Engine.Ogre`.
//!
//! Module layout mirrors the C# folder/file layout exactly so the two trees
//! can be diffed and updated in parallel. See PORT_MAP.tsv and PORTING.md.

pub mod ogre_arkane;
pub mod ogre_bioware;
pub mod ogre_object_holder;
pub mod ogre_render;
