// PORT-SOURCE: Families/GameX.Epic/Formats/Unreal/Unreal.cs
// PORT-STATUS: partial
//
// `Binary_UAsset` reads the package tag and the version word. A UE4 legacy
// version (high bits `0xFFFFF000`) calls `serialize4`, `loadNames4`, and
// `serializeExport4`. Name and export tables are read. When the header size
// equals the .uasset length, the sibling .uexp is appended and a tagged
// property header is read when that span is inside the reader. Payloads are
// not decoded. Any other package returns "UPackage isn't ported".
// `Binary_UBulk` is the companion size. Rust `UPackage` stays todo.

use std::io::{Cursor, Error, ErrorKind};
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

fn uexpPath(path: &str) -> Option<String> {
    let path = path.replace('\\', "/");
    let dot = path.rfind('.')?;
    let ext = &path[dot..];
    if !ext.eq_ignore_ascii_case(".uasset") && !ext.eq_ignore_ascii_case(".umap") { return None; }
    Some(format!("{}.uexp", &path[..dot]))
}

// UE4 legacy summary, from the start of the file: tag, version, then the same fields serialize4 reads up through the header size.
fn headerSizeEqualsLength(bytes: &[u8]) -> bool {
    if bytes.len() < 24 || bytes.len() >= 1 << 31 { return false; }
    let mut r = Cursor::new(bytes);
    let Ok(size) = (|| -> std::io::Result<i32> {
        r.readUInt32()?;
        let version = r.readUInt32()?;
        if version & 0xFFFFF000 != 0xFFFFF000 { return Err(Error::new(ErrorKind::InvalidData, "version")); }
        r.readInt32()?;
        r.readInt32()?;
        r.readInt32()?;
        let custom = r.readInt32()?;
        if custom < 0 || custom > 4096 { return Err(Error::new(ErrorKind::InvalidData, "custom")); }
        let skip = custom as i64 * 20;
        if r.tell()? as i64 + skip + 4 > bytes.len() as i64 { return Err(Error::new(ErrorKind::InvalidData, "short")); }
        r.skip(skip)?;
        Ok(r.readInt32()?)
    })() else { return false; };
    size as i64 == bytes.len() as i64
}

async fn siblingUexp(s: &dyn Archive, path: &str) -> std::io::Result<Option<Vec<u8>>> {
    let Some(want) = uexpPath(path) else { return Ok(None); };
    let Some(bin) = s.asBinaryArchive() else { return Ok(None); };
    let Some(files) = bin.files() else { return Ok(None); };
    let Some(file) = files.iter().find(|f| f.path.replace('\\', "/").eq_ignore_ascii_case(&want)).cloned() else { return Ok(None); };
    let none = Tag::None;
    let Some(mut stream) = bin.readData(&file, &none).await? else { return Ok(None); };
    Ok(Some(stream.readToEnd()?))
}

fn readPackage<R: BinaryReaderExt + ?Sized>(r: &mut R) -> std::io::Result<Tag> {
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
        let mut spans = Vec::new();
        if summary.exportCount != 0 {
            r.seekTo(summary.exportOffset as i64)?;
            for _ in 0..summary.exportCount {
                let (_, _, size, offset) = crate::formats::core::u_package4::serializeExport4(r, summary.arVer, &names)?;
                spans.push((size, offset));
            }
        }
        if summary.packageFlags & 0x2000 == 0 {
            let fileEnd = r.length()?;
            for (size, offset) in spans {
                if size <= 0 || offset < 0 { continue; }
                let spanEnd = offset as u64 + size as u64;
                if offset as u64 > fileEnd || spanEnd > fileEnd { continue; }
                r.seekTo(offset)?;
                let _closed = crate::formats::core::u_package4::readExportHeader4(r, summary.arVer, &names, spanEnd)?;
            }
        }
        let message = format!("Unreal package\ngame: UE4_BASE\nlegacy: {legacy}\nnames: {}\nexports: {}\nimports: {}", summary.nameCount, summary.exportCount, summary.importCount);
        let info: Arc<dyn IHaveMetaInfo> = Arc::new(Binary_UAsset { message, names });
        return Ok(Tag::Info(info));
    }
    Err(Error::new(ErrorKind::Unsupported, "UPackage isn't ported"))
}

impl Binary_UAsset {
    pub fn factory<'a>(r: &'a mut Stream, f: Arc<FileSource>, s: &'a dyn Archive) -> Task<'a, Tag> {
        Box::pin(async move {
            r.seekTo(0)?;
            let mut bytes = r.readToEnd()?;
            if headerSizeEqualsLength(&bytes) {
                if let Some(extra) = siblingUexp(s, &f.path).await? { bytes.extend_from_slice(&extra); }
            }
            readPackage(&mut Cursor::new(bytes))
        })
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
