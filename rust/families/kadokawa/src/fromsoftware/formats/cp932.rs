// Code page 932 for `ReadJis`. `cp932.bin` is 256 single-byte code points, then
// 60 lead rows by 188 trails, each a little-endian UTF-16 scalar. 0 is unmapped.

const RAW: &[u8] = include_bytes!("cp932.bin");

fn unit(i: usize) -> u32 {
    let o = i * 2;
    u16::from_le_bytes([RAW[o], RAW[o + 1]]) as u32
}

fn ch(u: u32) -> char {
    if u == 0 { '?' } else { char::from_u32(u).unwrap_or('?') }
}

fn leadIndex(b: u8) -> Option<usize> {
    if (0x81..=0x9F).contains(&b) { Some((b - 0x81) as usize) }
    else if (0xE0..=0xFC).contains(&b) { Some(31 + (b - 0xE0) as usize) }
    else { None }
}

fn trailIndex(b: u8) -> Option<usize> {
    if (0x40..=0x7E).contains(&b) { Some((b - 0x40) as usize) }
    else if (0x80..=0xFC).contains(&b) { Some(63 + (b - 0x80) as usize) }
    else { None }
}

pub fn decode(bytes: &[u8]) -> String {
    if bytes.iter().all(|c| *c < 0x80) { return bytes.iter().map(|c| *c as char).collect(); }
    let mut out = String::new();
    let mut i = 0;
    while i < bytes.len() {
        let c = bytes[i];
        if let Some(li) = leadIndex(c) {
            if i + 1 < bytes.len() {
                if let Some(ti) = trailIndex(bytes[i + 1]) {
                    let u = unit(256 + li * 188 + ti);
                    if u != 0 { out.push(ch(u)); i += 2; continue; }
                }
                out.push('?');
                i += 2;
                continue;
            }
            out.push('?');
            i += 1;
            continue;
        }
        out.push(ch(unit(c as usize)));
        i += 1;
    }
    out
}
