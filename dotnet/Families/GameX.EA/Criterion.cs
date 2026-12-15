using GameX.Formats.IUnknown;
using GameX.EA.Formats.RenderWare;
using GameX.Transforms;
using GameX.Uncore;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.EA;

/// <summary>
/// CriterionArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class CriterionArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="CriterionArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public CriterionArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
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
        if (string.Equals(Path.GetFileName(source.Path), "weapon.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Weapon.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "pedstats.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_PedStats.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "surface.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Surface.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "fistfite.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Fist.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "default.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Load.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "gta_vc.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Load.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "animviewer.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Load.Factory);
        var mapName = Path.GetFileName(source.Path);
        if (mapName.Length == 8
            && mapName.StartsWith("map", StringComparison.OrdinalIgnoreCase)
            && mapName.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)
            && mapName[3] >= '0' && mapName[3] <= '7')
            return (0, Binary_Load.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "ped.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Ped.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "pedgrp.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_PedGrp.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "carcols.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Carcols.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "timecyc.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Timecyc.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "particle.cfg", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Particle.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "train.dat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(source.Path), "train2.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Train.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "flight.dat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(source.Path), "flight2.dat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(source.Path), "flight3.dat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(source.Path), "spath0.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Path.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "object.dat", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Object.Factory);
        if (string.Equals(Path.GetFileName(source.Path), "main.sc", StringComparison.OrdinalIgnoreCase)
            || string.Equals(Path.GetFileName(source.Path), "debug.sc", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_Sc.Factory);
        var datName = Path.GetFileName(source.Path);
        if (datName.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)
            && !datName.Equals("Cullzone.dat", StringComparison.OrdinalIgnoreCase)
            && !datName.Equals("Cullzoneempty.dat", StringComparison.OrdinalIgnoreCase)
            && !datName.Equals("WATERPRO.DAT", StringComparison.OrdinalIgnoreCase))
            return (0, Binary_CamPath.Factory);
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
