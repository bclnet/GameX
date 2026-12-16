using GameX.Epic;
using GameX.Epic.Formats;
using GameX.Formats.IUnknown;
using GameX.Rockstar.Formats;
using GameX.TakeTwo.Formats.Rage;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.TakeTwo;

/// <summary>
/// RockstarArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class RockstarArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="RockstarArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public RockstarArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => extension switch {
            "" => null,
            ".pak" => Binary_Pck.Current,
            ".rpf" => Binary_Rpf.Current,
            ".xxx" => Binary_XXX.Current,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game) {
        if (string.Equals(Path.GetFileName(source.Path), "metadata.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_MetaPng.Factory);
        return game.Engine.n switch {
            "Unreal" => EpicArchive.UnrealAssetFactory(source, game),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };
    }

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
