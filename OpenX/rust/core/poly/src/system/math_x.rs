// PORT-SOURCE: Core/OpenX.Poly/System/MathX.cs
// PORT-SHA: ba1b500f912fcc2c
// PORT-STATUS: partial
//
// Live: `Fit`, next to `Clamp`. The rest of MathX stays parked in
// `_/system/math_x.rs`. PORT-SHA stays the parked file's hash.

use std::io::{Error, ErrorKind};

/// C# `MathX.Fit(long)`. A value outside `int` is `pak index`.
#[inline]
pub fn fit(value: i64) -> std::io::Result<i32> {
    i32::try_from(value).map_err(|_| Error::new(ErrorKind::InvalidData, "pak index"))
}
