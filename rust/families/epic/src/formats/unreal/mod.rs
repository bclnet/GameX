// PORT-SOURCE: Families/GameX.Epic/Formats/Unreal/Unreal.cs
// PORT-STATUS: partial
//
// `Binary_UAsset` reads the package tag and the version word. A UE4 legacy
// version (high bits `0xFFFFF000`) calls `serialize4` and `loadNames4`: game
// `UE4_BASE`, that legacy value, and the header's name, export, and import
// counts. Any other package returns "UPackage isn't ported". `Binary_UBulk`
// is the companion size. Rust `UPackage` stays todo.

use std::io::{Error, ErrorKind};
use std::sync::Arc;
use gamex::binary::{Archive, Stream, Task};
use gamex::meta::{fileName, FileSource, IHaveMetaInfo, MetaContent, MetaInfo, MetaManager, Tag};
use openx_poly::io::reader::BinaryReaderExt;

const TAG: u32 = 0x9E2A83C1;

fn fromResult<'a>(value: std::io::Result<Tag>) -> Task<'a, Tag> { Box::pin(std::future::ready(value)) }

fn text(file: Option<&Arc<FileSource>>, message: &str) -> MetaInfo {
    let name = file.map(|f| fileName(&f.path)).unwrap_or_default();
    MetaInfo::new(None, Tag::MetaContent(Arc::new(MetaContent { type_: "Text".into(), name, value: Tag::Str(message.into()), ..Default::default() })), vec![], false)
}

pub struct Binary_UAsset { message: String, names: Vec<String> }

impl Binary_UAsset {
    pub fn factory<'a>(r: &'a mut Stream, _f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        fromResult((|| {
            let tag = r.readUInt32()?;
            let version = r.readUInt32()?;
            if tag != TAG && tag != 0x9E2A83C2 && tag != 0x7E4A8BCA && tag != 0xA94E6C81
                && tag != 0xA1B2C93F && tag != 0xD58C3147 && tag != 0xF2BAC156 && tag != 0xEA31928C
                && tag != 0x12345678 && tag != 0xEC201133 && tag != 0x879A4B41 && tag != 0x4D4D4837
                && tag != 0x7BC342F0 {
                if tag == 0xC1832A9E { return Err(Error::new(ErrorKind::InvalidData, "ReverseBytes = true;")); }
                return Err(Error::new(ErrorKind::InvalidData, format!("Wrong package tag ({tag:x}) in file. Probably the file is encrypted.")));
            }
            if version & 0xFFFFF000 == 0xFFFFF000 {
                let legacy = version as i32;
                let summary = crate::formats::core::u_package4::serialize4(r)?;
                let names = crate::formats::core::u_package4::loadNames4(r, &summary)?;
                let message = format!("Unreal package\ngame: UE4_BASE\nlegacy: {legacy}\nnames: {}\nexports: {}\nimports: {}", summary.nameCount, summary.exportCount, summary.importCount);
                let info: Arc<dyn IHaveMetaInfo> = Arc::new(Binary_UAsset { message, names });
                return Ok(Tag::Info(info));
            }
            Err(Error::new(ErrorKind::Unsupported, "UPackage isn't ported"))
        })())
    }
}

impl IHaveMetaInfo for Binary_UAsset {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![text(file, &self.message)]
    }
}

pub struct Binary_UBulk { message: String }

impl Binary_UBulk {
    pub fn factory<'a>(_r: &'a mut Stream, f: Arc<FileSource>, _s: &'a dyn Archive) -> Task<'a, Tag> {
        let message = format!("Unreal bulk\nbytes: {}", f.fileSize);
        let info: Arc<dyn IHaveMetaInfo> = Arc::new(Binary_UBulk { message });
        fromResult(Ok(Tag::Info(info)))
    }
}

impl IHaveMetaInfo for Binary_UBulk {
    fn getInfoNodes(&self, _resource: Option<&dyn MetaManager>, file: Option<&Arc<FileSource>>, _tag: &Tag) -> Vec<MetaInfo> {
        vec![text(file, &self.message)]
    }
}
