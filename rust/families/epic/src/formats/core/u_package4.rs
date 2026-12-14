// PORT-SOURCE: Families/GameX.Epic/Formats/Core/UPackage4.cs
// PORT-SHA: b96acb163977d08d
// PORT-STATUS: todo (14 live LOC in C#)
//
// Summary and name table for a UE4 legacy package. Export records stay unread.
// PORT-STATUS stays todo: the rest of UPackage is not ported.

use std::io::{Error, ErrorKind, Result};
use openx_poly::io::reader::BinaryReaderExt;

const SERIALIZE_TEXT_IN_PACKAGES: i32 = 459;
const NAME_HASHES_SERIALIZED: i32 = 504;
const X26: i32 = 522;

pub struct Summary4 {
    pub nameCount: u32,
    pub nameOffset: u32,
    pub exportCount: u32,
    pub importCount: u32,
    pub arVer: i32,
}

pub fn serialize4<R: BinaryReaderExt + ?Sized>(r: &mut R) -> Result<Summary4> {
    r.readInt32()?;
    let fileVersionUE4 = r.readInt32()?;
    let licensee = r.readInt32()?;
    let customCount = r.readInt32()?;
    for _ in 0..customCount { r.skip(20)?; }
    let _headersSize = r.readInt32()?;
    let _folder = readFString(r)?;
    let _packageFlags = r.readInt32()?;
    let nameCount = r.readUInt32()?;
    let nameOffset = r.readUInt32()?;
    let isUnversioned = fileVersionUE4 == 0;
    let ver = if isUnversioned { X26 } else { fileVersionUE4 };
    let _fileVersion = ver as u16;
    let _licenseeVersion = licensee as u16;
    if ver >= SERIALIZE_TEXT_IN_PACKAGES { r.readInt32()?; r.readInt32()?; }
    let exportCount = r.readUInt32()?;
    let _exportOffset = r.readUInt32()?;
    let importCount = r.readUInt32()?;
    let _importOffset = r.readUInt32()?;
    Ok(Summary4 { nameCount, nameOffset, exportCount, importCount, arVer: ver })
}

pub fn loadNames4<R: BinaryReaderExt + ?Sized>(r: &mut R, summary: &Summary4) -> Result<Vec<String>> {
    r.seekTo(summary.nameOffset as i64)?;
    let mut names = Vec::with_capacity(summary.nameCount as usize);
    for i in 0..summary.nameCount {
        let nameStr = readFString(r)?;
        names.push(verifyName(&nameStr, i as usize));
        if summary.arVer >= NAME_HASHES_SERIALIZED { r.skip(4)?; }
    }
    Ok(names)
}

fn readFString<R: BinaryReaderExt + ?Sized>(r: &mut R) -> Result<String> {
    let len = r.readInt32()?;
    if len == 0 { return Ok(String::new()); }
    if len > 0 {
        let b = r.readBytes(len as usize)?;
        if b.len() != len as usize { return Err(Error::new(ErrorKind::UnexpectedEof, "Short string")); }
        let n = if b.last() == Some(&0) { b.len() - 1 } else { b.len() };
        return Ok(b[..n].iter().map(|&c| if c < 128 { c as char } else { '?' }).collect());
    }
    let n = (-len) as usize;
    let mut chars = String::with_capacity(n);
    for _ in 0..n {
        let c = r.readUInt16()?;
        chars.push(if c & 0xFF00 != 0 { '$' } else { char::from(c as u8) });
    }
    if chars.ends_with('\0') { chars.pop(); }
    Ok(chars)
}

fn verifyName(nameStr: &str, nameIndex: usize) -> String {
    let mut goodName = true;
    let mut numBadChars = 0usize;
    for c in nameStr.chars() {
        let o = c as u32;
        if o == 0 { break; }
        else if o < 32 || o > 0x7F { goodName = false; break; }
        else if c == '$' { numBadChars += 1; }
    }
    if goodName && numBadChars != 0 {
        let nameLen = nameStr.chars().count();
        if nameLen >= 64 || (numBadChars >= nameLen / 2 && nameLen > 16) { goodName = false; }
    }
    if goodName { nameStr.to_string() } else { format!("__name_{nameIndex}__") }
}
