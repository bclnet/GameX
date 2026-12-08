using GameX.Embracer.Formats;
using GameX.Embracer.Formats.Cdc;
using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using GameX.Uncore.Formats;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Embracer;

/// <summary>
/// CrystalArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class CrystalArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="CrystalArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public CrystalArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => (game.Engine.n, extension) switch {
            ("Unreal", ".pak") => Epic.Formats.Binary_Pck.Current,
            (_, "") => null,
            (_, ".pak") => Binary_Zip.GetArcBinary(game),
            (_, ".car") => Binary_Iso.Mode2,
            (_, ".pkg") => Binary_Pkg.Current,
            ("Cdc", ".tiger") => Binary_Tiger.Current,
            ("Cdc", ".000" or ".dat") => Binary_Bigfile.Current,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".cnf" => (0, Binary_Txt.Factory),
            ".jam" => (0, Binary_Jam.Factory),
            ".sag" => (0, Binary_Sag.Factory),
            ".nfo" or ".json" or ".hlsl" or ".toc" or ".rtf" => (0, Binary_Txt.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
