using GameX.Epic.Formats;
using GameX.Epic.Formats.Unreal;
using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Epic;

/// <summary>
/// EpicArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class EpicArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="EpicArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public EpicArchive(Archive parent, BinaryState state) : base(parent, state, Binary_Pck.Current) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    // object factory
    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => UnrealAssetFactory(source, game);

    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) UnrealAssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".uasset" or ".umap" => (0, Binary_UAsset.Factory),
            ".uexp" or ".ubulk" or ".uptnl" or ".ufont" => (0, Binary_UBulk.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
