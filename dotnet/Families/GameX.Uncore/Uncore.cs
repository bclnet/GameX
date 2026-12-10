using GameX.Uncore.Formats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameX.Uncore;

/// <summary>
/// UncoreFamily
/// </summary>
/// <seealso cref="GameX.Family" />
public class UncoreFamily(JsonElement elem) : Family(elem) { }

/// <summary>
/// UncoreArchive
/// </summary>
/// <seealso cref="GameX.Formats.Archive" />
public class UncoreArchive : Archive {
    /// <summary>
    /// Initializes a new instance of the <see cref="UncoreArchive" /> class.
    /// </summary>
    /// <param name="parent">The parent.</param>
    /// <param name="state">The game.</param>
    public UncoreArchive(Archive parent, BinaryState state) : base(parent, state) {
        Name = "Uncore";
        AssetFactoryFunc = (source, game) => AssetFactory(source, game, null);
    }

    #region Base

    //public override void Dispose() { }
    public override Task Closing() => Task.CompletedTask;
    public override Task Opening() => Task.CompletedTask;
    public override bool Contains(object path) => false;
    public override (Archive, FileSource) GetSource(object path, bool throwOnError = true) => throw new NotImplementedException();
    public override Task<Stream> GetData(object path, object option = default, bool throwOnError = true) => throw new NotImplementedException();
    public override Task<T> GetAsset<T>(object path, object option = default, bool throwOnError = true) => throw new NotImplementedException();

    #endregion

    #region Factories

    // add: extra extension -> the type it joins. null adds nothing.
    public static (object, Func<BinaryReader, FileSource, Archive, Task<object>>) AssetFactory(FileSource source, FamilyGame game, IDictionary<string, string> add) {
        var ext = Path.GetExtension(source.Path).ToLowerInvariant();
        if (add != null && add.TryGetValue(ext, out var type)) ext = type;
        return ext switch {
            ".txt" or ".ini" or ".cfg" or ".csv" or ".xml" => (0, Binary_Txt.Factory),
            ".lua" => (0, Binary_Txt.Factory),
            ".wav" or ".mp3" or ".ogg" => (0, Binary_Snd.Factory),
            ".bmp" or ".jpg" or ".png" or ".gif" or ".tiff" => (0, Binary_Img.Factory), // Exif
            ".pcx" => (0, Binary_Pcx.Factory),
            ".tga" => (0, Binary_Tga.Factory),
            ".dds" => (0, Binary_Dds.Factory),
            ".bik" or ".ogv" or ".avi" or ".wmv" or ".mp4" or ".mpg" or ".mpeg" or ".webm" or ".mov" or ".m4v" or ".mkv" => (0, Binary_Bik.Factory),
            ".start" => (0, Binary_Engine.Factory),
            _ => source.Path switch {
                "testtri.gfx" => (0, Binary_TestTri.Factory),
                _ => (0, null),
            },
        };
    }

    #endregion
}
