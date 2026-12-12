using GameX.Formats.IUnknown;
using GameX.Gamebase.Formats.Gamebryo;
using GameX.Transforms;
using GameX.Uncore;
using OpenX;
using OpenX.Gfx;
using System;
using System.IO;
using System.Threading.Tasks;

namespace GameX.Gamebase;

/// <summary>
/// GamebaseArchive
/// </summary>
/// <seealso cref="GameX.Formats.BinaryArchive" />
public class GamebaseArchive : BinaryArchive, ITransformAsset<IUnknownFileModel> {
    /// <summary>
    /// Initializes a new instance of the <see cref="GamebaseArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The state.</param>
    public GamebaseArchive(Archive parent, BinaryState state) : base(parent, state, GetArcBinary(state.Game, Path.GetExtension(state.Path).ToLowerInvariant())) {
        AssetFactoryFunc = AssetFactory;
        PathFinders.Add(typeof(ITexture), FindTexture);
    }

    #region PathFinders

    /// <summary>
    /// Finds the actual path of a texture.
    /// </summary>
    public object FindTexture(object path) {
        if (path is not string p) return path;
        var textureName = Path.GetFileNameWithoutExtension(p);
        var textureNameInTexturesDir = $"textures/{textureName}";
        var texturePathWithoutExtension = $"{Path.GetDirectoryName(p)}/{textureName}";
        if (Contains(p = $"{textureNameInTexturesDir}.dds")) return p;
        else if (Contains(p = $"{texturePathWithoutExtension}.dds")) return p;
        else if (Contains(p = $"{textureNameInTexturesDir}.tga")) return p;
        else if (Contains(p = $"{texturePathWithoutExtension}.tga")) return p;
        else { Log.Info($"Could not find file '{p}' in an arc file."); return null; }
    }

    #endregion

    #region Factories

    static ArcBinary GetArcBinary(FamilyGame game, string extension)
        => extension switch {
            _ => throw new ArgumentOutOfRangeException(nameof(extension)),
        };

    static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game)
        => Path.GetExtension(source.Path).ToLowerInvariant() switch {
            ".nif" => (FileOption.StreamObject, Binary_Nif.Factory),
            _ => UncoreArchive.AssetFactory(source, game, null),
        };

    #endregion

    #region Transforms

    bool ITransformAsset<IUnknownFileModel>.CanTransformAsset(object source, Archive transformTo) => UnknownTransform.CanTransformAsset(this, transformTo, source);
    Task<IUnknownFileModel> ITransformAsset<IUnknownFileModel>.TransformAsset(object source, Archive transformTo) => UnknownTransform.TransformAsset(this, transformTo, source);

    #endregion
}
