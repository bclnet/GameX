using GameX.Epic.Formats.Core;
using GameX;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Epic.Formats.Unreal;

/// <summary>
/// A .uasset or .umap. UE4 name and export tables stay empty because Serialize4 and LoadNames4 are empty.
/// </summary>
public class Binary_UAsset(string message) : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s)
        => Task.FromResult<object>(new Binary_UAsset(new UPackage(r, f.Path, s.Game).Describe()));

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = message }),
    ];
}

/// <summary>
/// A .uexp, .ubulk, .uptnl, or .ufont companion. The bytes are not a package.
/// </summary>
public class Binary_UBulk(long size) : IHaveMetaInfo {
    public static Task<object> Factory(BinaryReader r, FileSource f, Archive s)
        => Task.FromResult<object>(new Binary_UBulk(f.FileSize));

    List<MetaInfo> IHaveMetaInfo.GetInfoNodes(MetaManager resource, FileSource file, object tag) => [
        new(null, new MetaContent { Type = "Text", Name = Path.GetFileName(file.Path), Value = $"Unreal bulk\nbytes: {size}" }),
    ];
}
