// PORT-SOURCE: Families/GameX.Activision/Formats/Binary.cs
// PORT-SHA: f59ba82df59b0e9c
// PORT-STATUS: partial
//
// Asset factories. Binary_IW lives in iw+fastfile.

use std::io;
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};

fn fromResult<'a>(value: io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

pub use crate::formats::fastfile::binary::Binary_IW;

// Nameless fastfile rows are the index record. These factories do not read it.

// C# Binary_Iwi reads the IWi header. This stub does not.
// #region Binary_Iwi

pub struct Binary_Iwi;

impl Binary_Iwi {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Iwi))))
    }
}

impl IHaveMetaInfo for Binary_Iwi {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "IWI".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("IWI".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Gsc

pub struct Binary_Gsc;

impl Binary_Gsc {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Gsc))))
    }
}

impl IHaveMetaInfo for Binary_Gsc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "GSC".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("GSC".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Xmp

pub struct Binary_Xmp;

impl Binary_Xmp {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Xmp))))
    }
}

impl IHaveMetaInfo for Binary_Xmp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "XMP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("XMP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Phy

pub struct Binary_Phy;

impl Binary_Phy {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Phy))))
    }
}

impl IHaveMetaInfo for Binary_Phy {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "PHY".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("PHY".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Xan

pub struct Binary_Xan;

impl Binary_Xan {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Xan))))
    }
}

impl IHaveMetaInfo for Binary_Xan {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "XAN".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("XAN".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Xmd

pub struct Binary_Xmd;

impl Binary_Xmd {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Xmd))))
    }
}

impl IHaveMetaInfo for Binary_Xmd {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "XMD".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("XMD".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Mat

pub struct Binary_Mat;

impl Binary_Mat {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Mat))))
    }
}

impl IHaveMetaInfo for Binary_Mat {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "MAT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("MAT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Tec

pub struct Binary_Tec;

impl Binary_Tec {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Tec))))
    }
}

impl IHaveMetaInfo for Binary_Tec {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "TEC".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("TEC".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Snd

pub struct Binary_Snd;

impl Binary_Snd {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Snd))))
    }
}

impl IHaveMetaInfo for Binary_Snd {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "SND".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("SND".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Crv

pub struct Binary_Crv;

impl Binary_Crv {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Crv))))
    }
}

impl IHaveMetaInfo for Binary_Crv {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "CRV".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("CRV".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Lds

pub struct Binary_Lds;

impl Binary_Lds {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Lds))))
    }
}

impl IHaveMetaInfo for Binary_Lds {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "LDS".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("LDS".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Csp

pub struct Binary_Csp;

impl Binary_Csp {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Csp))))
    }
}

impl IHaveMetaInfo for Binary_Csp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "CSP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("CSP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Cmp

pub struct Binary_Cmp;

impl Binary_Cmp {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Cmp))))
    }
}

impl IHaveMetaInfo for Binary_Cmp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "CMP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("CMP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Cmm

pub struct Binary_Cmm;

impl Binary_Cmm {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Cmm))))
    }
}

impl IHaveMetaInfo for Binary_Cmm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "CMM".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("CMM".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Gsp

pub struct Binary_Gsp;

impl Binary_Gsp {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Gsp))))
    }
}

impl IHaveMetaInfo for Binary_Gsp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "GSP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("GSP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Gmp

pub struct Binary_Gmp;

impl Binary_Gmp {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Gmp))))
    }
}

impl IHaveMetaInfo for Binary_Gmp {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "GMP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("GMP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Ent

pub struct Binary_Ent;

impl Binary_Ent {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Ent))))
    }
}

impl IHaveMetaInfo for Binary_Ent {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "ENT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("ENT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Gfx

pub struct Binary_Gfx;

impl Binary_Gfx {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Gfx))))
    }
}

impl IHaveMetaInfo for Binary_Gfx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "GFX".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("GFX".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Lgt

pub struct Binary_Lgt;

impl Binary_Lgt {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Lgt))))
    }
}

impl IHaveMetaInfo for Binary_Lgt {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "LGT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("LGT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Uim

pub struct Binary_Uim;

impl Binary_Uim {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Uim))))
    }
}

impl IHaveMetaInfo for Binary_Uim {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "UIM".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("UIM".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Fnt

pub struct Binary_Fnt;

impl Binary_Fnt {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Fnt))))
    }
}

impl IHaveMetaInfo for Binary_Fnt {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "FNT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("FNT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Mnf

pub struct Binary_Mnf;

impl Binary_Mnf {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Mnf))))
    }
}

impl IHaveMetaInfo for Binary_Mnf {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "MNF".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("MNF".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Mnu

pub struct Binary_Mnu;

impl Binary_Mnu {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Mnu))))
    }
}

impl IHaveMetaInfo for Binary_Mnu {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "MNU".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("MNU".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Loc

pub struct Binary_Loc;

impl Binary_Loc {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Loc))))
    }
}

impl IHaveMetaInfo for Binary_Loc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "LOC".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("LOC".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Wep

pub struct Binary_Wep;

impl Binary_Wep {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Wep))))
    }
}

impl IHaveMetaInfo for Binary_Wep {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "WEP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("WEP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Sdg

pub struct Binary_Sdg;

impl Binary_Sdg {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Sdg))))
    }
}

impl IHaveMetaInfo for Binary_Sdg {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "SDG".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("SDG".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Fx

pub struct Binary_Fx;

impl Binary_Fx {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Fx))))
    }
}

impl IHaveMetaInfo for Binary_Fx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "FX".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("FX".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Ifx

pub struct Binary_Ifx;

impl Binary_Ifx {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Ifx))))
    }
}

impl IHaveMetaInfo for Binary_Ifx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "IFX".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("IFX".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Ait

pub struct Binary_Ait;

impl Binary_Ait {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Ait))))
    }
}

impl IHaveMetaInfo for Binary_Ait {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "AIT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("AIT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Mpt

pub struct Binary_Mpt;

impl Binary_Mpt {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Mpt))))
    }
}

impl IHaveMetaInfo for Binary_Mpt {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "MPT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("MPT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Chr

pub struct Binary_Chr;

impl Binary_Chr {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Chr))))
    }
}

impl IHaveMetaInfo for Binary_Chr {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "CHR".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("CHR".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Xma

pub struct Binary_Xma;

impl Binary_Xma {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Xma))))
    }
}

impl IHaveMetaInfo for Binary_Xma {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "XMA".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("XMA".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Raw

pub struct Binary_Raw;

impl Binary_Raw {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Raw))))
    }
}

impl IHaveMetaInfo for Binary_Raw {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "RAW".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("RAW".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Tbl

pub struct Binary_Tbl;

impl Binary_Tbl {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Tbl))))
    }
}

impl IHaveMetaInfo for Binary_Tbl {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "TBL".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("TBL".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Pcm

pub struct Binary_Pcm;

impl Binary_Pcm {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Pcm))))
    }
}

impl IHaveMetaInfo for Binary_Pcm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "PCM".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("PCM".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Xms

pub struct Binary_Xms;

impl Binary_Xms {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Xms))))
    }
}

impl IHaveMetaInfo for Binary_Xms {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "XMS".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("XMS".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Psh

pub struct Binary_Psh;

impl Binary_Psh {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Psh))))
    }
}

impl IHaveMetaInfo for Binary_Psh {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "PSH".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("PSH".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Vsh

pub struct Binary_Vsh;

impl Binary_Vsh {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Vsh))))
    }
}

impl IHaveMetaInfo for Binary_Vsh {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "VSH".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("VSH".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Vdl

pub struct Binary_Vdl;

impl Binary_Vdl {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Vdl))))
    }
}

impl IHaveMetaInfo for Binary_Vdl {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "VDL".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("VDL".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Fxm

pub struct Binary_Fxm;

impl Binary_Fxm {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Fxm))))
    }
}

impl IHaveMetaInfo for Binary_Fxm {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "FXM".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("FXM".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Lbd

pub struct Binary_Lbd;

impl Binary_Lbd {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Lbd))))
    }
}

impl IHaveMetaInfo for Binary_Lbd {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "LBD".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("LBD".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Sdd

pub struct Binary_Sdd;

impl Binary_Sdd {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Sdd))))
    }
}

impl IHaveMetaInfo for Binary_Sdd {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "SDD".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("SDD".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Trc

pub struct Binary_Trc;

impl Binary_Trc {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Trc))))
    }
}

impl IHaveMetaInfo for Binary_Trc {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "TRC".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("TRC".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Veh

pub struct Binary_Veh;

impl Binary_Veh {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Veh))))
    }
}

impl IHaveMetaInfo for Binary_Veh {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "VEH".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("VEH".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Ame

pub struct Binary_Ame;

impl Binary_Ame {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Ame))))
    }
}

impl IHaveMetaInfo for Binary_Ame {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "AME".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("AME".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Gls

pub struct Binary_Gls;

impl Binary_Gls {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Gls))))
    }
}

impl IHaveMetaInfo for Binary_Gls {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "GLS".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("GLS".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Aip

pub struct Binary_Aip;

impl Binary_Aip {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Aip))))
    }
}

impl IHaveMetaInfo for Binary_Aip {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "AIP".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("AIP".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Vtr

pub struct Binary_Vtr;

impl Binary_Vtr {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Vtr))))
    }
}

impl IHaveMetaInfo for Binary_Vtr {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "VTR".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("VTR".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Att

pub struct Binary_Att;

impl Binary_Att {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Att))))
    }
}

impl IHaveMetaInfo for Binary_Att {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "ATT".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("ATT".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion

// #region Binary_Sfx

pub struct Binary_Sfx;

impl Binary_Sfx {
    pub fn factory<'a>(_r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult(Ok(Tag::Info(Arc::new(Binary_Sfx))))
    }
}

impl IHaveMetaInfo for Binary_Sfx {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> { vec![
        MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent {
            type_: "SFX".into(),
            name: file.map_or(String::new(), |s| fileName(&s.path)),
            value: Tag::Str("SFX".into()),
            ..Default::default()
        })), vec![], false),
    ] }
}

// #endregion
