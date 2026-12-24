// PORT-SOURCE: Families/GameX.Crytek/Formats/Core/IBinaryChunk.cs
// PORT-SHA: abe3e2cdca1d962e
// PORT-STATUS: partial
//
// Ported: `IBinaryChunk.Read` and `IBinaryChunk.Write`.
// C# `BinaryReader` is `gamex::binary::Stream`. C# `BinaryWriter` is `dyn Write`.
// The trait methods are generic over the reader so `BinaryReaderExt` stays usable
// (`BinaryReaderExt` is not object-safe).

use std::io::{Read, Seek, Write};

/// C# `interface IBinaryChunk`.
pub trait IBinaryChunk {
    fn Read<R: Read + Seek>(&mut self, r: &mut R);
    fn Write<W: Write>(&mut self, w: &mut W);
}
