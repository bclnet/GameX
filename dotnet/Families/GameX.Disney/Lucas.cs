using GameX.Formats.IUnknown;
using GameX.Disney.Formats;
using GameX.Disney.Formats.Jedi;
using GameX.Disney.Formats.Scumm;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Disney;

/// <summary>
/// LucasArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class LucasArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="LucasArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public LucasArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => game.Engine.n switch {
            "SPUTM" => Binary_Scumm.Current,
            "Jedi" => Binary_Jedi.Current,
            _ => null,
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".nwx" => (0, Binary_Nwx.Factory),
            ".san" => (0, Binary_San.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
