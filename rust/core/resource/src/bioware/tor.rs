// PORT-SOURCE: Core/GameX.Resource/Bioware/TOR.cs
// PORT-SHA: 1e487ac48e3c188f
// PORT-STATUS: done
//
// HashLookup reads the embedded TOR.zst the C# project links from
// python/gamex/resources/Bioware/TOR.zst. Rows are Hash1#Hash2#Path, and a
// fourth field is ignored the same way CsvHelper Index(2) ignores it.

use std::collections::HashMap;
use std::io::Read;
use std::sync::LazyLock;

/// C# `TOR.HashLookup`.
pub fn hashLookup() -> &'static HashMap<u64, String> {
    static LOOKUP: LazyLock<HashMap<u64, String>> = LazyLock::new(|| load(include_bytes!("../../../../../python/gamex/resources/Bioware/TOR.zst")));
    &LOOKUP
}

fn load(packed: &[u8]) -> HashMap<u64, String> {
    let mut decoder = ruzstd::StreamingDecoder::new(packed).expect("TOR.zst");
    let mut text = Vec::new();
    decoder.read_to_end(&mut text).expect("TOR.zst");
    let text = String::from_utf8(text).expect("TOR.zst");
    let mut map = HashMap::new();
    for line in text.lines() {
        if line.is_empty() { continue; }
        let mut parts = line.split('#');
        let hash1 = parts.next().expect("TOR hash");
        let hash2 = parts.next().expect("TOR hash");
        let path = parts.next().expect("TOR path");
        let hash = u64::from_str_radix(&format!("{hash1}{hash2}"), 16).expect("TOR hash");
        if map.insert(hash, path.to_string()).is_some() { panic!("TOR duplicate hash"); }
    }
    map
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn torLookupNamesTheFirstBootModel() {
        let map = hashLookup();
        assert_eq!(map.len(), 818349);
        let hash = u64::from_str_radix("000021D616E5117A", 16).unwrap();
        assert_eq!(map.get(&hash).map(String::as_str), Some("/resources/art/dynamic/boot/model/boot_tall_bfa_heavy_ge_a77_knee.lod.gr2"));
    }
}
