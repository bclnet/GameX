using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Warhorse;

/// <summary>
/// WarhorseArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class WarhorseArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="WarhorseArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public WarhorseArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = state.Game.Engine.n switch {
            "CryEngine" => Crytek.CrytekArchive.AssetFactory,
            _ => AssetFactory,
        };
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => (game.Engine.n, extension) switch {
            ("CryEngine", ".pak") => Crytek.Formats.Binary_Cry3.Current,
            (_, "") => null,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => UncoreArchive.AssetFactory(source, game, null);

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
