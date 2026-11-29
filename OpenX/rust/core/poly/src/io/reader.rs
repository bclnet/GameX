// PORT-SOURCE: Core/OpenX.Poly/System.IO/Poly+Reader.cs
// PORT-SHA: 2c5aa88138cbe33c
// PORT-STATUS: partial
//
// C# `public static partial class Poly` extension methods on `BinaryReader`.
// Rust has no extension methods, so this is a blanket trait on `Read + Seek`.
// Names are C# camelCase. A fluent `BinaryReader` return is the new position,
// or the value for `seekAfter` / `skipAfter`. There are no default arguments:
// `align` 4, `ensureAtEnd` `Some(-1)`, and `atEnd` `None` (length) are caller-passed.
// `ensureAtEnd`'s C# default is the literal -1, not the length.
//
// Not ported, and why:
// - `ToStream`, `ReadBytesToReader`, `ReadL32BytesToReader`: they return a .NET
//   `StreamReader` or `BinaryReader`. There is no twin type here.
// - `ReadTEach`: it calls `MarshalT`, which is still unported.
// Commented-out C# members (decimal, `ReadT` / `ReadTArray`, `ReadLString`,
// `ReadZString`, the `TMany` family, column-major matrix reads, `SeekNeedles`)
// stay out. `ReadL32Bytes()` with no arguments is the `(maxLength: 0, big: false)`
// overload, except a length that does not fit in a positive `int`: C#'s zero-arg
// form throws and this one returns an empty buffer, matching the two-arg body.
//
// `Peek` restores the position when the action fails. C# leaves the seek in place.
// `ReadChars` (the `W` strings and `ReadCStringArray`) counts Unicode scalar values.
// .NET's default `BinaryReader` counts UTF-16 code units, so a supplementary-plane
// character is one Rust `char` and two .NET `char`s. ASCII and the BMP match.
// A `*Many` dictionary is `Vec<(K, V)>` (`K: Ord`). `sorted` sorts that vec.
// A duplicate key is an error. Insertion order is kept when `sorted` is false.
// `PolyEncoding` stands in for `System.Text.Encoding` (ASCII, UTF-8, UTF-16LE, 1252).

use std::io::{copy, Error, ErrorKind, Read, Seek, SeekFrom, Write};
use bytemuck::Pod;
use glam::{Mat2, Mat3, Mat4, Quat, Vec2, Vec3, Vec4};
use half::f16;
use crate::system::unsafe_x::{IStruct, MarshalP, MarshalPArray, MarshalS, MarshalSArray};
// use rust_decimal::Decimal;

// use super::polyfill::X_BoundBox;

pub type Result<T> = std::result::Result<T, Error>;

/// `Encoding.Unicode.GetString`: UTF-16LE, U+FFFD for a leftover byte or an unpaired surrogate.
fn utf16le_lossy(bytes: &[u8]) -> String {
    let mut units = Vec::with_capacity(bytes.len() / 2 + 1);
    let mut i = 0;
    while i + 1 < bytes.len() {
        units.push(u16::from_le_bytes([bytes[i], bytes[i + 1]]));
        i += 2;
    }
    if i < bytes.len() { units.push(0xFFFD); }
    String::from_utf16_lossy(&units)
}

/// C# `Encoding` values the string methods actually pass.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum PolyEncoding { Ascii, Utf8, Unicode, Cp1252 }

impl PolyEncoding {
    /// C# `encoding.GetByteCount("e")`.
    fn unitSize(self) -> usize { if self == PolyEncoding::Unicode { 2 } else { 1 } }
    fn getString(self, b: &[u8]) -> String {
        match self {
            PolyEncoding::Ascii => decodeAscii(b),
            PolyEncoding::Utf8 => String::from_utf8_lossy(b).into_owned(),
            PolyEncoding::Unicode => utf16le_lossy(b),
            PolyEncoding::Cp1252 => decodeCp1252(b),
        }
    }
}

/// C# `System.Numerics.Matrix3x4`. glam has no 3x4. Fields are the row-major reads.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Matrix3x4 {
    pub M11: f32, pub M12: f32, pub M13: f32, pub M14: f32,
    pub M21: f32, pub M22: f32, pub M23: f32, pub M24: f32,
    pub M31: f32, pub M32: f32, pub M33: f32, pub M34: f32,
}

/// C# `Encoding.ASCII`: a byte at or above 0x80 is `?`.
fn decodeAscii(b: &[u8]) -> String {
    b.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect()
}
fn decodeAsciiTrim(b: &[u8]) -> String { decodeAscii(b).trim_end_matches('\0').to_string() }
fn decodeUtf8Trim(b: &[u8]) -> String { String::from_utf8_lossy(b).trim_end_matches('\0').to_string() }

/// Windows-1252. 0x81, 0x8D, 0x8F, 0x90, and 0x9D stay the C1 control.
fn decodeCp1252(b: &[u8]) -> String {
    const HIGH: [char; 32] = [
        '\u{20AC}', '\u{0081}', '\u{201A}', '\u{0192}', '\u{201E}', '\u{2026}', '\u{2020}', '\u{2021}',
        '\u{02C6}', '\u{2030}', '\u{0160}', '\u{2039}', '\u{0152}', '\u{008D}', '\u{017D}', '\u{008F}',
        '\u{0090}', '\u{2018}', '\u{2019}', '\u{201C}', '\u{201D}', '\u{2022}', '\u{2013}', '\u{2014}',
        '\u{02DC}', '\u{2122}', '\u{0161}', '\u{203A}', '\u{0153}', '\u{009D}', '\u{017E}', '\u{0178}',
    ];
    b.iter().map(|&c| match c { 0x80..=0x9F => HIGH[(c - 0x80) as usize], _ => c as char }).collect()
}

fn stringTooLong() -> Error { Error::new(ErrorKind::InvalidData, "string length exceeds maximum length") }
fn byteTooLong() -> Error { Error::new(ErrorKind::Other, "byte length exceeds maximum length") }
fn overflow() -> Error { Error::new(ErrorKind::InvalidData, "OverflowException") }

/// A prefixed length. `0` and a negative `int` cast are `None` (C# `null` / empty bytes). A length past `maxLength` throws.
fn takeLen(length: i32, maxLength: usize) -> Result<Option<usize>> {
    if maxLength > 0 && length as i64 > maxLength as i64 { return Err(stringTooLong()); }
    if length <= 0 { Ok(None) } else { Ok(Some(length as usize)) }
}
fn takeByteLen(length: i32, maxLength: usize) -> Result<Option<usize>> {
    if maxLength > 0 && length as i64 > maxLength as i64 { return Err(byteTooLong()); }
    if length <= 0 { Ok(None) } else { Ok(Some(length as usize)) }
}
/// C# `new T[count]` throws when `count` is negative.
fn countOf(n: i32) -> Result<usize> { if n < 0 { Err(overflow()) } else { Ok(n as usize) } }

fn pushPair<K: PartialEq, V>(set: &mut Vec<(K, V)>, k: K, v: V) -> Result<()> {
    if set.iter().any(|(ek, _)| ek == &k) { return Err(Error::new(ErrorKind::InvalidData, "An item with the same key has already been added.")); }
    set.push((k, v));
    Ok(())
}
fn finishMany<K: Ord, V>(mut set: Vec<(K, V)>, sorted: bool) -> Vec<(K, V)> {
    if sorted { set.sort_by(|a, b| a.0.cmp(&b.0)); }
    set
}

/// C# `Byte2HexIntFracToFloat2` of a `UInt16` printed `X4`.
fn byte2HexIntFracToFloat2(v: u16) -> f32 {
    let intPart = (v >> 8) as u8 as i8 as f32;
    let frac = (v & 0xFF) as u8;
    let mut dec = 0f32;
    for i in 0..8 {
        if frac & (1 << (7 - i)) != 0 { dec += 2f32.powi(-(i as i32 + 1)); }
    }
    intPart + dec
}

fn readChar<R: Read + ?Sized>(r: &mut R) -> Result<char> {
    let mut b0 = [0u8; 1];
    r.read_exact(&mut b0)?;
    let b0 = b0[0];
    if b0 < 0x80 { return Ok(b0 as char); }
    let width = match b0 {
        0xC0..=0xDF => 2,
        0xE0..=0xEF => 3,
        0xF0..=0xF7 => 4,
        _ => return Ok('\u{FFFD}'),
    };
    let mut buf = [0u8; 4];
    buf[0] = b0;
    r.read_exact(&mut buf[1..width])?;
    Ok(std::str::from_utf8(&buf[..width]).ok().and_then(|s| s.chars().next()).unwrap_or('\u{FFFD}'))
}
fn readChars<R: Read + ?Sized>(r: &mut R, count: usize) -> Result<String> {
    let mut s = String::with_capacity(count);
    for _ in 0..count { s.push(readChar(r)?); }
    Ok(s)
}
/// C# `Read` into a zeroed buffer: a short read leaves the tail as 0, which `ReadZEncoding` treats as NUL.
fn readUnit<R: Read + ?Sized>(r: &mut R, n: usize) -> Result<Vec<u8>> {
    let mut data = vec![0u8; n];
    let mut off = 0;
    while off < n {
        match r.read(&mut data[off..]) {
            Ok(0) => break,
            Ok(k) => off += k,
            Err(e) if e.kind() == ErrorKind::Interrupted => continue,
            Err(e) => return Err(e),
        }
    }
    Ok(data)
}
fn readStringList<R: Read + ?Sized>(r: &mut R, mut length: i32, stopValue: u8, utf8: bool) -> Result<Vec<String>> {
    let mut out = Vec::new();
    while length > 0 {
        let mut ms = Vec::new();
        while length > 0 {
            length -= 1;
            let mut b = [0u8; 1];
            r.read_exact(&mut b)?;
            if b[0] == stopValue { break; }
            ms.push(b[0]);
        }
        out.push(if utf8 { String::from_utf8_lossy(&ms).into_owned() } else { decodeAscii(&ms) });
    }
    Ok(out)
}

// /// Mirrors C# `SeekOrigin`, used by the `Peek` family.
// #[derive(Debug, Clone, Copy, PartialEq, Eq)]
// pub enum Origin {
//     Begin,
//     Current,
//     End,
// }

// macro_rules! prim {
//     ($le:ident, $be:ident, $x:ident, $ty:ty, $n:expr, $cs:literal) => {
//         #[doc = concat!("Little-endian. C# `Read", $cs, "`.")]
//         #[inline]
//         fn $le(&mut self) -> Result<$ty> {
//             let mut b = [0u8; $n];
//             self.read_exact(&mut b)?;
//             Ok(<$ty>::from_le_bytes(b))
//         }
//         #[doc = concat!("Big-endian. C# `Read", $cs, "E`.")]
//         #[inline]
//         fn $be(&mut self) -> Result<$ty> {
//             let mut b = [0u8; $n];
//             self.read_exact(&mut b)?;
//             Ok(<$ty>::from_be_bytes(b))
//         }
//         #[doc = concat!("Endian-switched. C# `Read", $cs, "X(bool endian)`; `big == true` -> big-endian.")]
//         #[inline]
//         fn $x(&mut self, big: bool) -> Result<$ty> {
//             if big { self.$be() } else { self.$le() }
//         }
//     };
// }

pub trait BinaryReaderExt: Read + Seek {
    //#region Base

    /// C# `CopyTo`. `resetAfter` sets the destination position back to 0. The source stays at the end.
    fn copyTo<W: Write + Seek>(&mut self, dst: &mut W, resetAfter: bool) -> Result<u64> {
        let n = copy(self, dst)?;
        if resetAfter { dst.seek(SeekFrom::Start(0))?; }
        Ok(n)
    }

    //#endregion

    //#region Bytes

    fn readBytes(&mut self, count: usize) -> Result<Vec<u8>> { let mut v = vec![0u8; count]; self.read_exact(&mut v)?; Ok(v) }
    fn readL8Bytes(&mut self, maxLength: usize) -> Result<Vec<u8>> { let length = self.readByte()? as usize; if maxLength > 0 && length > maxLength { return Err(Error::new(ErrorKind::Other, "byte length exceeds maximum length")) } return Ok(if length > 0 { self.readBytes(length)? } else { Vec::<u8>::new() }); }
    fn readL16Bytes(&mut self, maxLength: usize, big: bool) -> Result<Vec<u8>> { let length = self.readUInt16X(big)? as usize; if maxLength > 0 && length > maxLength { return Err(Error::new(ErrorKind::Other, "byte length exceeds maximum length")) } return Ok(if length > 0 { self.readBytes(length)? } else { Vec::<u8>::new() }); }
    /// C# `ReadL32Bytes(int, bool)`. A length that does not fit in a positive `int` returns an empty buffer.
    fn readL32Bytes(&mut self, maxLength: usize, big: bool) -> Result<Vec<u8>> { let length = self.readUInt32X(big)? as i32; match takeByteLen(length, maxLength)? { Some(n) => self.readBytes(n), None => Ok(Vec::new()) } }
    fn readToEnd(&mut self) -> Result<Vec<u8>> { let mut v = Vec::new(); self.read_to_end(&mut v)?; Ok(v) }
    fn readToValue(&mut self, value: u8, length: usize, ms: Option<Vec<u8>>) -> Result<Vec<u8>> {
        let mut ms = ms.map_or_else(Vec::new, |mut v| { v.clear(); v }); let mut length = length; let mut b = [0u8; 1];
        while length > 0 {
            match self.read(&mut b) {
                Ok(0) => break, Ok(_) => {}
                Err(e) if e.kind() == ErrorKind::Interrupted => continue, Err(e) => return Err(e.into()),
            }
            length -= 1;
            if b[0] == value { break; }
            ms.push(b[0]);
        }
        Ok(ms)
    }

    //#endregion


    //#region Primitives

    // # primatives : normal
    #[inline] fn readBoolean(&mut self) -> Result<bool> { let mut b = [0u8; 1]; self.read_exact(&mut b)?; Ok(b[0] != 0) } // any non-zero byte is true
    #[inline] fn readByte(&mut self) -> Result<u8> { let mut b = [0u8; 1]; self.read_exact(&mut b)?; Ok(b[0]) }
    #[inline] fn readSByte(&mut self) -> Result<i8> { let mut b = [0u8; 1]; self.read_exact(&mut b)?; Ok(b[0] as i8) }
    #[inline] fn readInt16(&mut self) -> Result<i16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(<i16>::from_le_bytes(b)) }
    #[inline] fn readInt32(&mut self) -> Result<i32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<i32>::from_le_bytes(b)) }
    #[inline] fn readInt64(&mut self) -> Result<i64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<i64>::from_le_bytes(b)) }
    #[inline] fn readSingle(&mut self) -> Result<f32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<f32>::from_le_bytes(b)) }
    #[inline] fn readDouble(&mut self) -> Result<f64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<f64>::from_le_bytes(b)) }
    #[inline] fn readUInt16(&mut self) -> Result<u16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(<u16>::from_le_bytes(b)) }
    #[inline] fn readUInt32(&mut self) -> Result<u32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<u32>::from_le_bytes(b)) }
    #[inline] fn readUInt64(&mut self) -> Result<u64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<u64>::from_le_bytes(b)) }
    // #[inline] fn readDecimal(&mut self) -> Result<Decimal> { }

    //# primatives : big
    #[inline] fn readInt16E(&mut self) -> Result<i16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(<i16>::from_be_bytes(b)) }
    #[inline] fn readInt32E(&mut self) -> Result<i32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<i32>::from_be_bytes(b)) }
    #[inline] fn readInt64E(&mut self) -> Result<i64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<i64>::from_be_bytes(b)) }
    #[inline] fn readSingleE(&mut self) -> Result<f32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<f32>::from_be_bytes(b)) }
    #[inline] fn readDoubleE(&mut self) -> Result<f64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<f64>::from_be_bytes(b)) }
    #[inline] fn readUInt16E(&mut self) -> Result<u16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(<u16>::from_be_bytes(b)) }
    #[inline] fn readUInt32E(&mut self) -> Result<u32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(<u32>::from_be_bytes(b)) }
    #[inline] fn readUInt64E(&mut self) -> Result<u64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(<u64>::from_be_bytes(b)) }
    // #[inline] fn readDecimalE(&mut self) -> Result<Decimal> { }
    
    //# primatives : endianX
    #[inline] fn readInt16X(&mut self, big: bool) -> Result<i16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(if big { <i16>::from_be_bytes(b) } else { <i16>::from_le_bytes(b) }) }
    #[inline] fn readInt32X(&mut self, big: bool) -> Result<i32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(if big { <i32>::from_be_bytes(b) } else { <i32>::from_le_bytes(b) }) }
    #[inline] fn readInt64X(&mut self, big: bool) -> Result<i64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(if big { <i64>::from_be_bytes(b) } else { <i64>::from_le_bytes(b) }) }
    #[inline] fn readSingleX(&mut self, big: bool) -> Result<f32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(if big { <f32>::from_be_bytes(b) } else { <f32>::from_le_bytes(b) }) }
    #[inline] fn readDoubleX(&mut self, big: bool) -> Result<f64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(if big { <f64>::from_be_bytes(b) } else { <f64>::from_le_bytes(b) }) }
    #[inline] fn readUInt16X(&mut self, big: bool) -> Result<u16> { let mut b = [0u8; 2]; self.read_exact(&mut b)?; Ok(if big { <u16>::from_be_bytes(b) } else { <u16>::from_le_bytes(b) }) }
    #[inline] fn readUInt32X(&mut self, big: bool) -> Result<u32> { let mut b = [0u8; 4]; self.read_exact(&mut b)?; Ok(if big { <u32>::from_be_bytes(b) } else { <u32>::from_le_bytes(b) }) }
    #[inline] fn readUInt64X(&mut self, big: bool) -> Result<u64> { let mut b = [0u8; 8]; self.read_exact(&mut b)?; Ok(if big { <u64>::from_be_bytes(b) } else { <u64>::from_le_bytes(b) }) }
    // #[inline] fn readDecimalX(&mut self, big: bool) -> Result<Decimal> { }

    //# primatives : specialized

    fn readIntV7(&mut self) -> Result<i32> { // LEB128-style varint.
        let (mut r, mut b) = (0i32, 0i32);
        loop {
            let v = self.readByte()? as i32; r |= (v & 0x7f) << b; b += 7;
            if v & 0x80 == 0 { return Ok(r); }
            else if b > 31 { return Err(Error::new(ErrorKind::Other, "7-bit encoding too long")) }
        }
    }
    #[inline] fn readIntV7X(&mut self, big: bool) -> Result<i32> { if big { Err(Error::new(ErrorKind::Other, "Not Implemented")) } else { self.readIntV7() } }
    fn readUIntV8(&mut self) -> Result<u32> { // 1/2/4-byte length prefix selected by the top bits.
        let b0 = self.readByte()? as u32; if b0 & 0x80 == 0 { return Ok(b0); }
        let b1 = self.readByte()? as u32; if b0 & 0x40 == 0 { return Ok(((b0 & 0x7F) << 8) | b1); }
        Ok(((((b0 & 0x3F) << 8) | b1) << 16) | self.readUInt16()? as u32)
    }
    #[inline] fn readUIntV8X(&mut self, big: bool) -> Result<u32> { if big { Err(Error::new(ErrorKind::Other, "Not Implemented")) } else { self.readUIntV8() } }
    fn readUIntV8a(&mut self) -> Result<u32> { let z = self.readByte()?; if z < 0xFE { Ok(z as u32) } else if z != 0xFE { self.readUInt32() } else { Err(Error::new(ErrorKind::InvalidData, "FormatException")) } }
    fn readUIntV8aX(&mut self, big: bool) -> Result<u32> { let z = self.readByte()?; if z < 0xFE { Ok(z as u32) } else if z != 0xFE { self.readUInt32X(big) } else { Err(Error::new(ErrorKind::InvalidData, "FormatException")) } }
    fn readUIntV8a2(&mut self) -> Result<(u32, bool)> { let z = self.readByte()?; if z < 0xFE { Ok((z as u32, false)) } else { Ok((self.readUInt32()?, z != 0xFF)) } }
    fn readUIntV8a2X(&mut self, big: bool) -> Result<(u32, bool)> { let z = self.readByte()?; if z < 0xFE { Ok((z as u32, false)) } else { Ok((self.readUInt32X(big)?, z != 0xFF)) } }
    #[inline] fn readBoolean32(&mut self) -> Result<bool> { Ok(self.readUInt32()? != 0) }
    /// C# `new Guid(ReadBytes(16))`. These are the 16 disk bytes, in that order.
    #[inline] fn readGuid(&mut self) -> Result<[u8; 16]> { let b = self.readBytes(16)?; let mut g = [0u8; 16]; g.copy_from_slice(&b); Ok(g) }

    //#endregion

    // //#region Position

    // /// C# `Tell()`.
    // #[inline]
    // fn tell(&mut self) -> Result<u64> {
    //     Ok(self.stream_position()?)
    // }

    // /// C# `Seek(long offset)` — absolute.
    // #[inline]
    // fn seek_to(&mut self, offset: u64) -> Result<u64> {
    //     Ok(self.seek(SeekFrom::Start(offset))?)
    // }

    /// C# `Skip(long count)` — relative.
    #[inline]
    fn skip(&mut self, count: i64) -> Result<u64> {
        Ok(self.seek(SeekFrom::Current(count))?)
    }

    /// C# `Tell()`. C#'s `Seek(long offset)` is `seek(SeekFrom::Start(offset))`:
    /// a trait method named `seek` would clash with `std::io::Seek::seek`.
    #[inline] fn tell(&mut self) -> Result<u64> { self.stream_position() }
    /// C# `Align`. `(pos + --align) & ~align`.
    fn align(&mut self, mut align: i64) -> Result<u64> {
        align -= 1;
        let pos = self.stream_position()? as i64;
        Ok(self.seek(SeekFrom::Start(((pos + align) & !align) as u64))?)
    }
    /// C# `Seek(long)`. `seek` is already `std::io::Seek::seek`.
    fn seekTo(&mut self, offset: i64) -> Result<u64> {
        if offset < 0 { return Err(Error::new(ErrorKind::InvalidInput, "ArgumentOutOfRangeException")); }
        Ok(self.seek(SeekFrom::Start(offset as u64))?)
    }
    fn seekAfter<T>(&mut self, value: T, offset: i64) -> Result<T> { self.seekTo(offset)?; Ok(value) }
    fn seekAndAlign(&mut self, offset: i64, align: i64) -> Result<u64> {
        if align == 0 { return Err(Error::new(ErrorKind::InvalidInput, "DivideByZeroException")); }
        let target = if offset % align != 0 { offset + align - (offset % align) } else { offset };
        self.seekTo(target)
    }
    fn skipAfter<T>(&mut self, value: T, count: i64) -> Result<T> { self.skip(count)?; Ok(value) }
    fn skipAndAlign(&mut self, count: i64, align: i64) -> Result<u64> {
        let offset = self.stream_position()? as i64 + count;
        self.seekAndAlign(offset, align)
    }
    fn end(&mut self, offset: i64) -> Result<u64> { Ok(self.seek(SeekFrom::End(offset))?) }
    fn length(&mut self) -> Result<u64> {
        let pos = self.stream_position()?;
        let end = self.seek(SeekFrom::End(0))?;
        self.seek(SeekFrom::Start(pos))?;
        Ok(end)
    }
    /// C# `Peek`. The position is restored when `f` fails. C# leaves it where the action stopped.
    fn peek<T, F>(&mut self, from: SeekFrom, f: F) -> Result<T>
    where F: FnOnce(&mut Self) -> Result<T>, Self: Sized {
        let saved = self.stream_position()?;
        let out = match self.seek(from) { Ok(_) => f(self), Err(e) => Err(e) };
        self.seek(SeekFrom::Start(saved))?;
        out
    }
    /// `None` is the stream length. C# `AtEnd(long? end = null)`.
    fn atEnd(&mut self, end: Option<i64>) -> Result<bool> {
        let expected = match end { Some(e) => e, None => self.length()? as i64 };
        Ok(self.stream_position()? as i64 >= expected)
    }
    /// `Some(-1)` is the C# default and is a real position. `None` is the length (`end ?? Length`).
    fn ensureAtEnd(&mut self, end: Option<i64>, message: &str) -> Result<()> {
        let expected = match end { Some(e) => e, None => self.length()? as i64 };
        if self.stream_position()? as i64 != expected { return Err(Error::new(ErrorKind::Other, message)); }
        Ok(())
    }

    //#region String

    /// C# `ReadFUString(int length)`: fixed-length UTF-8.
    fn readFUString(&mut self, length: usize) -> Result<Option<String>> { if length == 0 { return Ok(None) } let b = self.readBytes(length)?; Ok(Some(String::from_utf8_lossy(&b).trim_end_matches('\0').to_string())) }
    /// C# `ReadL32UString(int maxLength, bool big)`: length-prefixed UTF-8.
    fn readL32UString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt32X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeUtf8Trim(&self.readBytes(n)?))) } }
    /// C# `ReadFAString(int length)`: fixed-length ASCII, which .NET decodes with `?` for bytes over 0x7F.
    fn readFAString(&mut self, length: usize) -> Result<Option<String>> { if length == 0 { return Ok(None) } let b = self.readBytes(length)?; Ok(Some(b.iter().map(|&c| if c < 0x80 { c as char } else { '?' }).collect::<String>().trim_end_matches('\0').to_string())) }
    /// C# `ReadVWString`: `Encoding.Unicode` (UTF-16LE) of `ReadToValue`. The stop is one byte, so an ASCII character's `00` ends the string. A leftover byte is U+FFFD.
    fn readVWString(&mut self, length: usize, stopValue: u8, ms: Option<Vec<u8>>) -> Result<String> { Ok(utf16le_lossy(&self.readToValue(stopValue, length, ms)?)) }

    fn readL32VString(&mut self) -> std::io::Result<String> {
        let n = self.readInt32()?;
        if n == 0 { return Ok(String::new()); }
        if n > 0 {
            let b = self.readBytes(n as usize)?;
            let len = if b.last() == Some(&0) { b.len() - 1 } else { b.len() };
            return Ok(b[..len].iter().map(|c| if *c < 0x80 { *c as char } else { '?' }).collect());
        }
        let units = n.checked_neg().ok_or_else(|| Error::new(ErrorKind::InvalidData, "pak index"))? as usize;
        let mut w = Vec::with_capacity(units);
        for _ in 0..units { w.push(self.readUInt16()?); }
        let chars = if w.last() == Some(&0) { w.len() - 1 } else { w.len() };
        Ok(String::from_utf16_lossy(&w[..chars]))
    }

    fn readL16OString(&mut self, codepage: i32) -> Result<String> {
        if codepage != 1252 { return Err(Error::new(ErrorKind::Other, "Not Implemented")); }
        let length = self.readUInt16()? as usize;
        if length == 0 { return Ok(String::new()); }
        let mut bytes = self.readBytes(length)?;
        for x in &mut bytes { *x = (*x >> 4) | (*x << 4); }
        Ok(decodeCp1252(&bytes))
    }
    fn readFWString(&mut self, length: i32) -> Result<Option<String>> {
        if length == 0 { return Ok(None); }
        if length < 0 { return Err(overflow()); }
        Ok(Some(readChars(self, length as usize)?.trim_end_matches('\0').to_string()))
    }
    fn readL8WString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { let _ = big; match takeLen(self.readByte()? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(readChars(self, n)?.trim_end_matches('\0').to_string())) } }
    fn readL16WString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt16X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(readChars(self, n)?.trim_end_matches('\0').to_string())) } }
    fn readL32WString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt32X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(readChars(self, n)?.trim_end_matches('\0').to_string())) } }
    fn readLV8WString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUIntV8X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(readChars(self, n)?.trim_end_matches('\0').to_string())) } }
    fn readLV8W2String(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> {
        match takeLen(self.readUIntV8X(big)? as i32, maxLength)? {
            None => Ok(None),
            Some(n) => { let mut w = Vec::with_capacity(n); for _ in 0..n { w.push(self.readUInt16()?); } Ok(Some(String::from_utf16_lossy(&w))) }
        }
    }
    fn readVUString(&mut self, length: usize, stopValue: u8, ms: Option<Vec<u8>>) -> Result<String> { Ok(String::from_utf8_lossy(&self.readToValue(stopValue, length, ms)?).into_owned()) }
    fn readL8UString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { let _ = big; match takeLen(self.readByte()? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeUtf8Trim(&self.readBytes(n)?))) } }
    fn readL16UString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt16X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeUtf8Trim(&self.readBytes(n)?))) } }
    fn readVAString(&mut self, length: usize, stopValue: u8, ms: Option<Vec<u8>>) -> Result<String> { Ok(decodeAscii(&self.readToValue(stopValue, length, ms)?)) }
    fn readL8AString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { let _ = big; match takeLen(self.readByte()? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeAsciiTrim(&self.readBytes(n)?))) } }
    fn readL16AString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt16X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeAsciiTrim(&self.readBytes(n)?))) } }
    fn readL32AString(&mut self, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt32X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(decodeAsciiTrim(&self.readBytes(n)?))) } }
    fn readFXString(&mut self, encoding: PolyEncoding, length: i32) -> Result<Option<String>> {
        if length == 0 { return Ok(None); }
        if length < 0 { return Err(overflow()); }
        Ok(Some(encoding.getString(&self.readBytes(length as usize)?).trim_end_matches('\0').to_string()))
    }
    fn readVXString(&mut self, encoding: PolyEncoding, length: usize, stopValue: u8, ms: Option<Vec<u8>>) -> Result<String> { Ok(encoding.getString(&self.readToValue(stopValue, length, ms)?)) }
    fn readL8XString(&mut self, encoding: PolyEncoding, maxLength: usize, big: bool) -> Result<Option<String>> { let _ = big; match takeLen(self.readByte()? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(encoding.getString(&self.readBytes(n)?).trim_end_matches('\0').to_string())) } }
    fn readL16XString(&mut self, encoding: PolyEncoding, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt16X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(encoding.getString(&self.readBytes(n)?).trim_end_matches('\0').to_string())) } }
    fn readL32XString(&mut self, encoding: PolyEncoding, maxLength: usize, big: bool) -> Result<Option<String>> { match takeLen(self.readUInt32X(big)? as i32, maxLength)? { None => Ok(None), Some(n) => Ok(Some(encoding.getString(&self.readBytes(n)?).trim_end_matches('\0').to_string())) } }
    fn readVAStringList(&mut self, length: i32, stopValue: u8) -> Result<Vec<String>> { readStringList(self, length, stopValue, false) }
    fn readVUStringList(&mut self, length: i32, stopValue: u8) -> Result<Vec<String>> { readStringList(self, length, stopValue, true) }
    fn readZEncoding(&mut self, encoding: PolyEncoding) -> Result<String> {
        let n = encoding.unitSize();
        let mut buf = Vec::new();
        loop {
            let data = readUnit(self, n)?;
            if encoding.getString(&data) == "\0" { break; }
            buf.extend_from_slice(&data);
        }
        Ok(encoding.getString(&buf))
    }
    fn readCStringArray(&mut self, count: i32) -> Result<Vec<String>> {
        let mut list = Vec::new();
        let mut i = 0i32;
        while i < count {
            let mut buf = String::new();
            loop { let c = readChar(self)?; if c == '\0' { break; } buf.push(c); }
            list.push(buf);
            i += 1;
        }
        Ok(list)
    }
    fn readO32Encoding(&mut self, encoding: PolyEncoding) -> Result<String> {
        let current = self.stream_position()?;
        let offset = self.readUInt32()? as u64;
        if offset == 0 { return Ok(String::new()); }
        self.seek(SeekFrom::Start(current + offset))?;
        let s = self.readZEncoding(encoding)?;
        self.seek(SeekFrom::Start(current + 4))?;
        Ok(s)
    }
    /// C# calls `ReadVWString`, not a UTF-8 read. The name says UTF-8.
    fn readO32UTF8(&mut self) -> Result<String> {
        let current = self.stream_position()?;
        let offset = self.readUInt32()? as u64;
        if offset == 0 { return Ok(String::new()); }
        self.seek(SeekFrom::Start(current + offset))?;
        let s = self.readVWString(usize::MAX, 0, None)?;
        self.seek(SeekFrom::Start(current + 4))?;
        Ok(s)
    }

    //#endregion

    //#region Struct

    /// C# `ReadS<T>()`.
    fn readS<T: IStruct>(&mut self) -> Result<T> { MarshalS(&mut |n| self.readBytes(n), 0) }
    /// C# `ReadPArray<T>(string pat, int count)`.
    fn readPArray<T: Pod>(&mut self, pat: &str, count: usize) -> Result<Vec<T>> { if count > 0 { MarshalPArray(pat, &mut |n| self.readBytes(n * count), count) } else { Ok(Vec::new()) } }
    /// C# `ReadL32PArray<T>(string pat, bool big)`: a `UInt32X` count, then `ReadPArray`.
    fn readL32PArray<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readUInt32X(big)? as i32)?;
        self.readPArray(pat, n)
    }
    /// C# `ReadL32SArray<T>(int sizeOf, bool big)`.
    fn readL32SArray<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readUInt32X(big)? as i32)?;
        self.readSArray(n, sizeOf)
    }
    /// C# `ReadSArray<T>(int count, int sizeOf)`.
    fn readSArray<T: IStruct>(&mut self, count: usize, sizeOf: i32) -> Result<Vec<T>> { if count > 0 { MarshalSArray(&mut |n| self.readBytes(n), count, sizeOf) } else { Ok(Vec::new()) } }
    /// C# `ReadSEach<T>(int count)`.
    fn readSEach<T: IStruct>(&mut self, count: usize) -> Result<Vec<T>> { let mut s = Vec::with_capacity(count); for _ in 0..count { s.push(MarshalS(&mut |n| self.readBytes(n), -1)?); } Ok(s) }
    /// C# `ReadS(int sizeOf)`. `readS` is the `sizeOf = 0` call.
    fn readSSize<T: IStruct>(&mut self, sizeOf: i32) -> Result<T> { MarshalS(&mut |n| self.readBytes(n), sizeOf) }
    fn readF<T, F>(&mut self, factory: F) -> Result<T> where F: FnOnce(&mut Self) -> Result<T>, Self: Sized { factory(self) }
    fn readP<T: Pod>(&mut self, pat: &str) -> Result<T> { MarshalP(pat, &mut |n| self.readBytes(n)) }
    fn readL8FArray<T, F>(&mut self, factory: F) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readByte()? as i32;
        self.readFArray(factory, n)
    }
    fn readL16FArray<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUInt16X(big)? as i32;
        self.readFArray(factory, n)
    }
    fn readL32FArray<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUInt32X(big)? as i32;
        self.readFArray(factory, n)
    }
    fn readLV7FArray<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readIntV7X(big)?;
        self.readFArray(factory, n)
    }
    fn readLV8FArray<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUIntV8X(big)? as i32;
        self.readFArray(factory, n)
    }
    fn readFArray<T, F>(&mut self, mut factory: F, count: i32) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized { let n = countOf(count)?; let mut s = Vec::with_capacity(n); for _ in 0..n { s.push(factory(self)?); } Ok(s) }
    fn readFIArray<T, F>(&mut self, mut factory: F, count: i32) -> Result<Vec<T>> where F: FnMut(&mut Self, usize) -> Result<T>, Self: Sized { let n = countOf(count)?; let mut s = Vec::with_capacity(n); for i in 0..n { s.push(factory(self, i)?); } Ok(s) }
    fn readL8PArray<T: Pod>(&mut self, pat: &str) -> Result<Vec<T>> {
        let n = self.readByte()? as usize;
        self.readPArray(pat, n)
    }
    fn readL16PArray<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> {
        let n = self.readUInt16X(big)? as usize;
        self.readPArray(pat, n)
    }
    fn readLV7PArray<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readIntV7X(big)?)?;
        self.readPArray(pat, n)
    }
    fn readLV8PArray<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readUIntV8X(big)? as i32)?;
        self.readPArray(pat, n)
    }
    fn readL8SArray<T: IStruct>(&mut self, sizeOf: i32) -> Result<Vec<T>> {
        let n = self.readByte()? as usize;
        self.readSArray(n, sizeOf)
    }
    fn readL16SArray<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> {
        let n = self.readUInt16X(big)? as usize;
        self.readSArray(n, sizeOf)
    }
    fn readLV7SArray<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readIntV7X(big)?)?;
        self.readSArray(n, sizeOf)
    }
    fn readLV8SArray<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> {
        let n = countOf(self.readUIntV8X(big)? as i32)?;
        self.readSArray(n, sizeOf)
    }
    fn readL8FList<T, F>(&mut self, factory: F) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readByte()? as i32;
        self.readFList(factory, n)
    }
    fn readL16FList<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUInt16X(big)? as i32;
        self.readFList(factory, n)
    }
    fn readL32FList<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUInt32X(big)? as i32;
        self.readFList(factory, n)
    }
    fn readLV7FList<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readIntV7X(big)?;
        self.readFList(factory, n)
    }
    fn readLV8FList<T, F>(&mut self, factory: F, big: bool) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized {
        let n = self.readUIntV8X(big)? as i32;
        self.readFList(factory, n)
    }
    fn readFList<T, F>(&mut self, factory: F, count: i32) -> Result<Vec<T>> where F: FnMut(&mut Self) -> Result<T>, Self: Sized { self.readFArray(factory, count) }
    fn readFIList<T, F>(&mut self, factory: F, count: i32) -> Result<Vec<T>> where F: FnMut(&mut Self, usize) -> Result<T>, Self: Sized { self.readFIArray(factory, count) }
    fn readL8PList<T: Pod>(&mut self, pat: &str) -> Result<Vec<T>> { self.readL8PArray(pat) }
    fn readL16PList<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> { self.readL16PArray(pat, big) }
    fn readL32PList<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> { self.readL32PArray(pat, big) }
    fn readLV7PList<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> { self.readLV7PArray(pat, big) }
    fn readLV8PList<T: Pod>(&mut self, pat: &str, big: bool) -> Result<Vec<T>> { self.readLV8PArray(pat, big) }
    fn readPList<T: Pod>(&mut self, pat: &str, count: usize) -> Result<Vec<T>> { self.readPArray(pat, count) }
    fn readL8SList<T: IStruct>(&mut self, sizeOf: i32) -> Result<Vec<T>> { self.readL8SArray(sizeOf) }
    fn readL16SList<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> { self.readL16SArray(sizeOf, big) }
    fn readL32SList<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> { self.readL32SArray(sizeOf, big) }
    fn readLV7SList<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> { self.readLV7SArray(sizeOf, big) }
    fn readLV8SList<T: IStruct>(&mut self, sizeOf: i32, big: bool) -> Result<Vec<T>> { self.readLV8SArray(sizeOf, big) }
    fn readSList<T: IStruct>(&mut self, count: usize, sizeOf: i32) -> Result<Vec<T>> { self.readSArray(count, sizeOf) }
    fn readL8FMany<K, V, FK, FV>(&mut self, keyFactory: FK, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Ord, FK: FnMut(&mut Self) -> Result<K>, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let _ = big;
        let n = self.readByte()? as i32;
        self.readFMany(keyFactory, valueFactory, n, sorted)
    }
    fn readL16FMany<K, V, FK, FV>(&mut self, keyFactory: FK, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Ord, FK: FnMut(&mut Self) -> Result<K>, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt16X(big)? as i32;
        self.readFMany(keyFactory, valueFactory, n, sorted)
    }
    fn readL32FMany<K, V, FK, FV>(&mut self, keyFactory: FK, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Ord, FK: FnMut(&mut Self) -> Result<K>, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt32X(big)? as i32;
        self.readFMany(keyFactory, valueFactory, n, sorted)
    }
    fn readLV8FMany<K, V, FK, FV>(&mut self, keyFactory: FK, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Ord, FK: FnMut(&mut Self) -> Result<K>, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUIntV8X(big)? as i32;
        self.readFMany(keyFactory, valueFactory, n, sorted)
    }
    fn readFMany<K, V, FK, FV>(&mut self, mut keyFactory: FK, mut valueFactory: FV, count: i32, sorted: bool) -> Result<Vec<(K, V)>> where K: Ord, FK: FnMut(&mut Self) -> Result<K>, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = countOf(count)?; let mut set = Vec::with_capacity(n);
        for _ in 0..n { let k = keyFactory(self)?; let v = valueFactory(self)?; pushPair(&mut set, k, v)?; }
        Ok(finishMany(set, sorted))
    }
    fn readL8PMany<K, V, FV>(&mut self, pat: &str, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Pod + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let _ = big;
        let n = self.readByte()? as i32;
        self.readPMany(pat, valueFactory, n, sorted)
    }
    fn readL16PMany<K, V, FV>(&mut self, pat: &str, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Pod + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt16X(big)? as i32;
        self.readPMany(pat, valueFactory, n, sorted)
    }
    fn readL32PMany<K, V, FV>(&mut self, pat: &str, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Pod + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt32X(big)? as i32;
        self.readPMany(pat, valueFactory, n, sorted)
    }
    fn readLV8PMany<K, V, FV>(&mut self, pat: &str, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: Pod + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUIntV8X(big)? as i32;
        self.readPMany(pat, valueFactory, n, sorted)
    }
    fn readPMany<K, V, FV>(&mut self, pat: &str, mut valueFactory: FV, count: i32, sorted: bool) -> Result<Vec<(K, V)>> where K: Pod + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = countOf(count)?; let mut set = Vec::with_capacity(n);
        for _ in 0..n { let k = self.readP::<K>(pat)?; let v = valueFactory(self)?; pushPair(&mut set, k, v)?; }
        Ok(finishMany(set, sorted))
    }
    fn readL8SMany<K, V, FV>(&mut self, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: IStruct + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let _ = big;
        let n = self.readByte()? as i32;
        self.readSMany(valueFactory, n, sorted)
    }
    fn readL16SMany<K, V, FV>(&mut self, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: IStruct + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt16X(big)? as i32;
        self.readSMany(valueFactory, n, sorted)
    }
    fn readL32SMany<K, V, FV>(&mut self, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: IStruct + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUInt32X(big)? as i32;
        self.readSMany(valueFactory, n, sorted)
    }
    fn readLV8SMany<K, V, FV>(&mut self, valueFactory: FV, big: bool, sorted: bool) -> Result<Vec<(K, V)>> where K: IStruct + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = self.readUIntV8X(big)? as i32;
        self.readSMany(valueFactory, n, sorted)
    }
    fn readSMany<K, V, FV>(&mut self, mut valueFactory: FV, count: i32, sorted: bool) -> Result<Vec<(K, V)>> where K: IStruct + Ord, FV: FnMut(&mut Self) -> Result<V>, Self: Sized {
        let n = countOf(count)?; let mut set = Vec::with_capacity(n);
        for _ in 0..n { let k = self.readS::<K>()?; let v = valueFactory(self)?; pushPair(&mut set, k, v)?; }
        Ok(finishMany(set, sorted))
    }

    //#endregion

    //#region Numerics

    fn readHalf(&mut self) -> Result<f32> { Ok(f16::from_bits(self.readUInt16()?).to_f32()) }
    fn readHalf16(&mut self) -> Result<f32> { Ok(byte2HexIntFracToFloat2(self.readUInt16()?) / 127.0) }
    fn readVector2(&mut self) -> Result<Vec2> { Ok(Vec2::new(self.readSingle()?, self.readSingle()?)) }
    fn readHalfVector2(&mut self) -> Result<Vec2> { Ok(Vec2::new(self.readHalf()?, self.readHalf()?)) }
    fn readVector3(&mut self) -> Result<Vec3> { Ok(Vec3::new(self.readSingle()?, self.readSingle()?, self.readSingle()?)) }
    fn readHalfVector3(&mut self) -> Result<Vec3> { Ok(Vec3::new(self.readHalf()?, self.readHalf()?, self.readHalf()?)) }
    fn readHalf16Vector3(&mut self) -> Result<Vec3> { Ok(Vec3::new(self.readHalf16()?, self.readHalf16()?, self.readHalf16()?)) }
    fn readVector4(&mut self) -> Result<Vec4> { Ok(Vec4::new(self.readSingle()?, self.readSingle()?, self.readSingle()?, self.readSingle()?)) }
    fn readHalfVector4(&mut self) -> Result<Vec4> { Ok(Vec4::new(self.readHalf()?, self.readHalf()?, self.readHalf()?, self.readHalf()?)) }
    fn readMatrix2x2(&mut self) -> Result<Mat2> {
        let m11 = self.readSingle()?; let m12 = self.readSingle()?; let m21 = self.readSingle()?; let m22 = self.readSingle()?;
        Ok(Mat2::from_cols(Vec2::new(m11, m21), Vec2::new(m12, m22)))
    }
    fn readMatrix3x3(&mut self) -> Result<Mat3> {
        let m11 = self.readSingle()?; let m12 = self.readSingle()?; let m13 = self.readSingle()?;
        let m21 = self.readSingle()?; let m22 = self.readSingle()?; let m23 = self.readSingle()?;
        let m31 = self.readSingle()?; let m32 = self.readSingle()?; let m33 = self.readSingle()?;
        Ok(Mat3::from_cols(Vec3::new(m11, m21, m31), Vec3::new(m12, m22, m32), Vec3::new(m13, m23, m33)))
    }
    fn readMatrix3x4(&mut self) -> Result<Matrix3x4> {
        Ok(Matrix3x4 {
            M11: self.readSingle()?, M12: self.readSingle()?, M13: self.readSingle()?, M14: self.readSingle()?,
            M21: self.readSingle()?, M22: self.readSingle()?, M23: self.readSingle()?, M24: self.readSingle()?,
            M31: self.readSingle()?, M32: self.readSingle()?, M33: self.readSingle()?, M34: self.readSingle()?,
        })
    }
    fn readMatrix3x3As4x4(&mut self) -> Result<Mat4> {
        let m11 = self.readSingle()?; let m12 = self.readSingle()?; let m13 = self.readSingle()?;
        let m21 = self.readSingle()?; let m22 = self.readSingle()?; let m23 = self.readSingle()?;
        let m31 = self.readSingle()?; let m32 = self.readSingle()?; let m33 = self.readSingle()?;
        Ok(Mat4::from_cols(Vec4::new(m11, m21, m31, 0.0), Vec4::new(m12, m22, m32, 0.0), Vec4::new(m13, m23, m33, 0.0), Vec4::new(1.0, 1.0, 1.0, 1.0)))
    }
    fn readMatrix4x4(&mut self) -> Result<Mat4> {
        let mut m = [0f32; 16];
        for slot in &mut m { *slot = self.readSingle()?; }
        Ok(Mat4::from_cols(Vec4::new(m[0], m[4], m[8], m[12]), Vec4::new(m[1], m[5], m[9], m[13]), Vec4::new(m[2], m[6], m[10], m[14]), Vec4::new(m[3], m[7], m[11], m[15])))
    }
    fn readQuaternion(&mut self) -> Result<Quat> { Ok(Quat::from_xyzw(self.readSingle()?, self.readSingle()?, self.readSingle()?, self.readSingle()?)) }
    fn readQuaternionWFirst(&mut self) -> Result<Quat> { let w = self.readSingle()?; Ok(Quat::from_xyzw(self.readSingle()?, self.readSingle()?, self.readSingle()?, w)) }
    fn readHalfQuaternion(&mut self) -> Result<Quat> { Ok(Quat::from_xyzw(self.readHalf()?, self.readHalf()?, self.readHalf()?, self.readHalf()?)) }
    fn readAsDataIDOfKnownType(&mut self, knownType: u32) -> Result<u32> {
        let value = self.readUInt16()?;
        if value & 0x8000 != 0 {
            let lower = self.readUInt16()? as u32;
            let higher = (value as u32 & 0x3FFF) << 16;
            Ok(knownType.wrapping_add(higher | lower))
        } else { Ok(knownType.wrapping_add(value as u32)) }
    }

    //#endregion

}

/// Blanket impl — the Rust equivalent of C# extension methods applying to every
/// `BinaryReader`.
impl<T: Read + Seek + ?Sized> BinaryReaderExt for T {}


#[cfg(test)]
mod tests {
    use super::*;
    use std::io::Cursor;

    #[test]
    fn endiannessPairsAgree() {
        let mut c = Cursor::new(vec![0x01, 0x02, 0x03, 0x04]);
        assert_eq!(c.readUInt32().unwrap(), 0x04030201);
        c.seek(SeekFrom::Start(0)).unwrap();
        assert_eq!(c.readUInt32E().unwrap(), 0x01020304);
        c.seek(SeekFrom::Start(0)).unwrap();
        assert_eq!(c.readUInt32X(true).unwrap(), 0x01020304);
    }

    #[test]
    fn lengthPrefixedZeroIsNoneNotEmpty() {
        // Mirrors the C# `null` return, which callers branch on.
        let mut c = Cursor::new(vec![0, 0, 0, 0]);
        assert!(c.readL32UString(0, false).unwrap().is_none());
    }

    #[test]
    fn maxLengthIsEnforced() {
        let mut c = Cursor::new(vec![0x10, 0, 0, 0, b'a']);
        assert!(c.readL32UString(4, false).is_err());
    }

    #[test]
    fn stringsTrimTrailingNuls() {
        let mut c = Cursor::new(b"hi\0\0".to_vec());
        assert_eq!(c.readFAString(4).unwrap().unwrap(), "hi");
    }

    #[test]
    fn readToValueConsumesSentinelButExcludesIt() {
        let mut c = Cursor::new(b"ab\0cd".to_vec());
        assert_eq!(c.readToValue(0, usize::MAX, None).unwrap(), b"ab");
        assert_eq!(c.tell().unwrap(), 3, "sentinel must be consumed");
    }

    #[test]
    fn readVWStringIsUtf16AndStopsOnTheFirstZeroByte() {
        let mut wide = Cursor::new(vec![0x01, 0x01, 0x00]);
        assert_eq!(wide.readVWString(usize::MAX, 0, None).unwrap(), "\u{0101}");
        // ASCII "vtf\0" stops inside the first UTF-16 unit. C# does this too.
        let mut ascii = Cursor::new(b"vtf\0".to_vec());
        assert_eq!(ascii.readVWString(usize::MAX, 0, None).unwrap(), "\u{7476}\u{FFFD}");
    }

    #[test]
    fn varintDecodesKnownValue() {
        let mut c = Cursor::new(vec![0xE5, 0x8E, 0x26]);
        assert_eq!(c.readIntV7().unwrap(), 624485);
    }

    #[test]
    fn uintV8SelectsWidthByTopBits() {
        assert_eq!(Cursor::new(vec![0x7F]).readUIntV8().unwrap(), 0x7F);
        assert_eq!(Cursor::new(vec![0x81, 0x02]).readUIntV8().unwrap(), 0x0102);
    }

    #[test]
    fn structsAndArraysRead() {
        #[repr(C)]
        #[derive(Clone, Copy, bytemuck::Pod, bytemuck::Zeroable)]
        struct Pair { A: i32, B: i32 }
        impl IStruct for Pair { const Struct: (&'static str, usize) = ("<2i", 8); }
        let mut c = Cursor::new(vec![1, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, 4, 0, 0, 0, 5, 0, 0, 0, 6, 0, 0, 0]);
        let p: Pair = c.readS().unwrap();
        assert_eq!((p.A, p.B), (1, 2));
        let a: Vec<Pair> = c.readL32SArray(0, false).unwrap();
        assert_eq!(a.len(), 2);
        assert_eq!((a[1].A, a[1].B), (5, 6));
    }

    #[test]
    fn positionAlignPeekAndEnd() {
        let mut c = Cursor::new(vec![1, 2, 3, 4]);
        c.seekTo(1).unwrap();
        assert_eq!(c.align(4).unwrap(), 4);
        c.seekTo(0).unwrap();
        assert_eq!(c.skipAfter(7i32, 1).unwrap(), 7);
        assert_eq!(c.tell().unwrap(), 1);
        assert_eq!(c.skipAndAlign(0, 4).unwrap(), 4);
        c.seekTo(0).unwrap();
        assert_eq!(c.end(-1).unwrap(), 3);
        c.seekTo(0).unwrap();
        let peeked = c.peek(SeekFrom::Current(1), |r| r.readByte()).unwrap();
        assert_eq!(peeked, 2);
        assert_eq!(c.tell().unwrap(), 0);
        assert!(c.peek(SeekFrom::Current(1), |r| r.readUInt32()).is_err());
        assert_eq!(c.tell().unwrap(), 0, "peek restores the position when the read fails");
        let mut empty = Cursor::new(Vec::<u8>::new());
        assert!(empty.atEnd(None).unwrap());
        empty.ensureAtEnd(Some(0), "Not at end").unwrap();
        empty.ensureAtEnd(None, "Not at end").unwrap();
        assert!(empty.ensureAtEnd(Some(-1), "Not at end").is_err());
    }

    #[test]
    fn stringsEncodingsAndLists() {
        assert_eq!(Cursor::new(b"hi\0".to_vec()).readFWString(3).unwrap().unwrap(), "hi");
        assert_eq!(Cursor::new(vec![3, b'a', b'b', 0]).readL8AString(0, false).unwrap().unwrap(), "ab");
        assert_eq!(Cursor::new(vec![1, 0, 0x86]).readL16OString(1252).unwrap(), "h");
        assert_eq!(Cursor::new(vec![1, 0, 0x08]).readL16OString(1252).unwrap(), "\u{20AC}");
        assert_eq!(Cursor::new(b"ab\0c\0".to_vec()).readCStringArray(2).unwrap(), ["ab", "c"]);
        assert_eq!(Cursor::new(b"ab\0".to_vec()).readZEncoding(PolyEncoding::Ascii).unwrap(), "ab");
        assert_eq!(Cursor::new(b"ab\0cd\0".to_vec()).readVAStringList(6, 0).unwrap(), ["ab", "cd"]);
        assert!(Cursor::new(vec![0xFE]).readUIntV8a().is_err());
        assert_eq!(Cursor::new(vec![0xFF, 4, 0, 0, 0]).readUIntV8a().unwrap(), 4);
        assert_eq!(Cursor::new(vec![0xFE, 4, 0, 0, 0]).readUIntV8a2().unwrap(), (4, true));
        assert!(Cursor::new(vec![1, 0, 0, 0]).readBoolean32().unwrap());
        let mut g = Cursor::new((0u8..16).collect::<Vec<_>>());
        let expect: [u8; 16] = (0u8..16).collect::<Vec<_>>().try_into().unwrap();
        assert_eq!(g.readGuid().unwrap(), expect);
    }

    #[test]
    fn numericsAndMany() {
        assert_eq!(Cursor::new(vec![0x00, 0x3C]).readHalf().unwrap(), 1.0);
        assert_eq!(Cursor::new(vec![0x80, 0x01]).readHalf16().unwrap(), 1.5 / 127.0);
        let mut v = Cursor::new(vec![0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40]);
        assert_eq!(v.readVector2().unwrap(), Vec2::new(1.0, 2.0));
        let mut id = Cursor::new(vec![3, 0]);
        assert_eq!(id.readAsDataIDOfKnownType(10).unwrap(), 13);
        let mut wide = Cursor::new(vec![0x01, 0x80, 0x02, 0x00]);
        assert_eq!(wide.readAsDataIDOfKnownType(10).unwrap(), 10 + (1 << 16) + 2);
        let mut many = Cursor::new(vec![2, 2, 9, 1, 8]);
        let rows = many.readL8FMany(|r| r.readByte(), |r| r.readByte(), false, false).unwrap();
        assert_eq!(rows, vec![(2, 9), (1, 8)]);
        let mut sorted = Cursor::new(vec![2, 2, 9, 1, 8]);
        let rows = sorted.readL8FMany(|r| r.readByte(), |r| r.readByte(), false, true).unwrap();
        assert_eq!(rows, vec![(1, 8), (2, 9)]);
        assert!(Cursor::new(vec![2, 1, 9, 1, 8]).readL8FMany(|r| r.readByte(), |r| r.readByte(), false, false).is_err());
        assert!(Cursor::new(Vec::<u8>::new()).readFArray(|r: &mut Cursor<Vec<u8>>| r.readByte(), -1).is_err());
        let mut mat = Cursor::new(vec![
            0x00, 0x00, 0x80, 0x3F, 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x40, 0x40, 0x00, 0x00, 0x80, 0x40,
        ]);
        let m = mat.readMatrix2x2().unwrap();
        assert_eq!(m.col(0), Vec2::new(1.0, 3.0));
        assert_eq!(m.col(1), Vec2::new(2.0, 4.0));
    }
}
