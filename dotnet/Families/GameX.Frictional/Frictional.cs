using GameX.Formats.IUnknown;
using GameX.Frictional.Formats.Hpl;
using GameX.Transforms;
using GameX.Uncore;
using GameX.Uncore.Formats;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Frictional;

/// <summary>
/// FrictionalArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class FrictionalArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="FrictionalArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public FrictionalArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => extension switch {
            "" => null,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game) {
        var ext = Path.GetExtension(source.Path).ToLowerInvariant();
        if (ext.StartsWith(".hpm")) return (0, Binary_Txt.Factory);
        return ext switch {
            ".msh" => (0, Binary_Msh.Factory),
            ".anm" => (0, Binary_Anm.Factory),
            ".fsb" => (0, Binary_Fsb.Factory),
            ".map_cache" => (0, Binary_MapCache.Factory),
            ".beam" or ".bnt" or ".cg" or ".collcach" or ".comment" or ".dae" or ".dae_anim" or ".dat" or ".def" or ".ent" or ".flash" or ".fnt" or ".glsl" or ".gui" or ".ho" or ".hpc" or ".hpe" or ".hps" or ".hpsl" or ".hud" or ".json" or ".lang" or ".lnt" or ".map" or ".mat" or ".nodes" or ".obj" or ".ps" or ".rope" or ".skin" or ".snt" or ".snv" or ".sps" or ".voice" => (0, Binary_Txt.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };
    }

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
