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
            (_, ".dat") => Binary_SrDat.Current,
            (_, ".big") => Binary_Goe.Current,
            (_, ".rkv") => Binary_Rkv.Current,
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game) {
        var extension = Path.GetExtension(source.Path).ToLowerInvariant();
        if (game.Id == "LoK:BO2" && extension == ".raw") return (0, Binary_War.Factory);
        if (game.Id == "LoK:BO2" && extension == ".san") return (0, Binary_San.Factory);
        if ((game.Id is "TR:L" or "TR:A" or "TR:U" or "LC:GoL" or "LC:ToO") && CdcHash(source.Path)) return (0, Binary_Drm.Factory);
        return extension switch {
            ".cnf" => (0, Binary_Txt.Factory),
            ".jam" => (0, Binary_Jam.Factory),
            ".sag" => (0, Binary_Sag.Factory),
            ".tfb" => (0, Binary_Tfb.Factory),
            ".srm" => (0, Binary_Srm.Factory),
            ".nfo" or ".json" or ".hlsl" or ".toc" or ".rtf" or ".erg" or ".react" or ".fnt" => (0, Binary_Txt.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };
    }

    static bool CdcHash(string path) {
        var name = Path.GetFileName(path);
        var tilde = name.IndexOf('~');
        if (tilde >= 0) {
            if (tilde + 1 >= name.Length) return false;
            for (var i = tilde + 1; i < name.Length; i++) if (name[i] < '0' || name[i] > '9') return false;
            name = name[..tilde];
        }
        if (name.Length != 17 || name[8] != '.') return false;
        for (var i = 0; i < name.Length; i++) {
            if (i == 8) continue;
            var c = name[i];
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f'))) return false;
        }
        return true;
    }

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
