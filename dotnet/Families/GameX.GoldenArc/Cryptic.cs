using GameX.GoldenArc.Formats;
using GameX.Uncore.Formats;
using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.GoldenArc;

/// <summary>
/// CrypticArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class CrypticArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="CrypticArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public CrypticArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => Binary_Hogg.Current;

    //ref https://github.com/PlumberTaskForce/Datamining-Guide/blob/master/README.md
    internal static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".bin" => (0, Binary_Bin.Factory),
            ".htex" or ".wtex" => (0, Binary_Tex.Factory), // Textures
            ".mset" => (0, Binary_MSet.Factory), // 3D Models
            ".fsb" => (0, Binary_Fsb.Factory), // FMod Soundbanks
            ".bik" => (0, Binary_Bik.Factory), // Bink Video
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
