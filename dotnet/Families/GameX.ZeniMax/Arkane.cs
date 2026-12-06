using GameX.ZeniMax.Formats.Danae;
using GameX.ZeniMax.Formats.Void;
using GameX.Uncore.Formats;
using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;

namespace GameX.ZeniMax;

/// <summary>
/// ArkaneArchive
/// </summary>
/// <seealso cref="GameEstate.Formats.BinaryArchive" />
public class ArkaneArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="Arkane" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public ArkaneArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = state.Game.Engine.n switch {
            "CryEngine" => Crytek.CrytekArchive.AssetFactory,
            "Unreal" => Epic.EpicArchive.AssetFactory,
            "Source" => Valve.ValveArchive.AssetFactory,
            "idTech" => IDArchive.AssetFactory,
            _ => AssetFactory,
        };
        UseFileId = true;
    }

    #region Factories

    static readonly ConcurrentDictionary<string, ArcBinary> ArcBinarys = new();

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => ArcBinarys.GetOrAdd(game.Id, _ => game.Engine.n switch {
            "Danae" => Binary_Danae.Current,
            "Void" => Binary_Void.Current,
            "CryEngine" => Crytek.Formats.Binary_Cry3.Current,
            "Unreal" => Epic.Formats.Binary_Pck.Current,
            "Source" => Valve.Formats.Vpk.Binary_Vpk.Current,
            "idTech" => Formats.IdTech.Binary_Pak.Current,
            _ => throw new ArgumentOutOfRangeException(nameof(game.Engine)),
        });

    internal static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".asl" => (0, Binary_Txt.Factory),
            // Danae (AF)
            ".ftl" => (0, Binary_Ftl.Factory),
            ".fts" => (0, Binary_Fts.Factory),
            ".tea" => (0, Binary_Tea.Factory),
            ".cin" => (0, Binary_Cin.Factory),
            ".llf" => (0, Binary_Flt.Factory),
            ".too" or ".teo" => (0, Binary_Teo.Factory),
            //".dlf" => (0, Binary_Flt.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
