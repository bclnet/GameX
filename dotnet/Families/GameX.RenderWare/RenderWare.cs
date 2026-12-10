using GameX.Formats.IUnknown;
using GameX.RenderWare.Formats.RenderWare;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.RenderWare;

/// <summary>
/// RenderWareArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class RenderWareArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="RenderWareArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public RenderWareArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => extension switch {
            "" => null,
            ".img" => Binary_RenderWare.Current,
            ".sdt" => Binary_Sdt.Current,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game) {
        if (string.Equals(Path.GetFileName(source.Path), "handling.cfg", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Handling.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "water.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Water.Factory);
        return Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".txd" => (0, Binary_Txd.Factory),
            ".dff" => (0, Binary_Dff.Factory),
            ".col" => (0, Binary_Col.Factory),
            ".ifp" => (0, Binary_Ifp.Factory),
            ".ide" => (0, Binary_Ide.Factory),
            ".ipl" => (0, Binary_Ipl.Factory),
            ".gxt" => (0, Binary_Gxt.Factory),
            ".scm" => (0, Binary_Scm.Factory),
            ".zon" => (0, Binary_Zone.Factory),
            ".adf" => (0, Binary_Adf.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };
    }

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
