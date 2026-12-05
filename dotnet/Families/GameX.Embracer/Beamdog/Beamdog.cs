using GameX.Beamdog.Formats;
using GameX.Beamdog.Formats.Infinity;
using GameX.Bioware.Formats.Wed;
using GameX.Formats.IUnknown;
using GameX.Transforms;
using GameX.Uncore;
using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Beamdog;

/// <summary>
/// BeamdogArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class BeamdogArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="BeamdogArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public BeamdogArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = state.Game.Engine.n switch {
            "Unreal" => Epic.EpicArchive.AssetFactory,
            _ => AssetFactory,
        };
    }

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => (game.Engine.n, extension) switch {
            ("Unreal", _) => Epic.Formats.Binary_Pck.Current,
            ("Infinity", ".key" or ".bif") => GameX.Bioware.Formats.Binary_Key.Current,
            ("Aurora", ".key" or ".bif") => GameX.Bioware.Formats.Aurora.Binary_Aurora.Current,
            ("Electron", ".asar") => Binary_Asar.Current,
            (_, ".tar") => Binary_Tar.Current,
            (_, ".dat") => Binary_Dat.Current,
            (_, "") => null,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static readonly Dictionary<string, string> WavAsOgg = new() { [".wav"] = ".ogg" };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".bam" => (0, Binary_Bam.Factory),
            ".mod" => (0, Binary_Mod.Factory),
            ".pvrz" => (0, Binary_Pvrz.Factory),
            ".mos" => (0, Binary_Mos.Factory),
            ".wed" => (0, Binary_Wed.Factory),
            ".shd" => (0, Binary_Txt.Factory),
            _ => UncoreArchive.AssetFactory(source, game, WavAsOgg),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
