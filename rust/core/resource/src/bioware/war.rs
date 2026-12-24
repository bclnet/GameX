// PORT-SOURCE: Core/GameX.Resource/Bioware/WAR.cs
// PORT-SHA: 64435033e533cb0f
// PORT-STATUS: done
//
// HashLookup reads the embedded WAR.zst the C# project links from
// python/gamex/resources/Bioware/WAR.zst. Rows are Hash1#Hash2#Path, and a
// fourth field is ignored the same way CsvHelper Index(2) ignores it.

use std::collections::HashMap;
use std::io::Read;
use std::sync::LazyLock;

/// C# `WAR.HashLookup`.
pub fn hashLookup() -> &'static HashMap<u64, String> {
    static LOOKUP: LazyLock<HashMap<u64, String>> = LazyLock::new(|| load(include_bytes!("../../../../../python/gamex/resources/Bioware/WAR.zst")));
    &LOOKUP
}

fn load(packed: &[u8]) -> HashMap<u64, String> {
    let mut decoder = ruzstd::StreamingDecoder::new(packed).expect("WAR.zst");
    let mut text = Vec::new();
    decoder.read_to_end(&mut text).expect("WAR.zst");
    let text = String::from_utf8(text).expect("WAR.zst");
    let mut map = HashMap::new();
    for line in text.lines() {
        if line.is_empty() { continue; }
        let mut parts = line.split('#');
        let hash1 = parts.next().expect("WAR hash");
        let hash2 = parts.next().expect("WAR hash");
        let path = parts.next().expect("WAR path");
        let hash = u64::from_str_radix(&format!("{hash1}{hash2}"), 16).expect("WAR hash");
        if map.insert(hash, path.to_string()).is_some() { panic!("WAR duplicate hash"); }
    }
    map
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn warLookupNamesTheFirstCharmesh() {
        let map = hashLookup();
        assert_eq!(map.len(), 193468);
        let hash = u64::from_str_radix("80000D864C7CB8C4", 16).unwrap();
        assert_eq!(map.get(&hash).map(String::as_str), Some("assetdb/charmesh/fg.0.0.ver_bull_01.geom"));
    }
}
