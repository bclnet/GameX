using CsvHelper;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ZstdNet;

namespace GameX.EA;

public static partial class WAR {
    [CsvRecord]
    [CsvOptions(HasHeader = false, Separator = '#')]
    internal partial class HashRecord {
        [CsvColumn(Index = 0)] public string Hash1 { get; set; }
        [CsvColumn(Index = 1)] public string Hash2 { get; set; }
        [CsvColumn(Index = 2)] public string Path { get; set; }
    }

    static WAR() {
        var assembly = typeof(WAR).Assembly;
        using var s = assembly.GetManifestResourceStream("GameX.Resource.Bioware.WAR.zst");
        using var r = new StreamReader(new DecompressionStream(s));
        using var csv = CsvReader.Create(r, CsvReaderOptions.For<HashRecord>(), leaveOpen: true);
        HashLookup = csv.GetRecords<HashRecord>().ToDictionary(x => ulong.Parse(x.Hash1 + x.Hash2, NumberStyles.HexNumber), x => x.Path);
    }

    public static readonly Dictionary<ulong, string> HashLookup;
}