using CsvHelper;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace GameX.Red;

public static partial class CP77 {
    [CsvRecord]
    internal partial class HashRecord {
        public string String { get; set; }
        public string Hash { get; set; }
    }

    static CP77() {
        var assembly = typeof(CP77).Assembly;
        using var s = assembly.GetManifestResourceStream("GameX.Resource.Red.CP77.zip");
        var arc = new ZipArchive(s, ZipArchiveMode.Read);
        using var r = new StreamReader(arc.GetEntry("CP77/hashes.csv")?.Open());
        using var csv = CsvReader.Create(r, leaveOpen: true);
        Hashes = csv.GetRecords<HashRecord>().ToDictionary(s => ulong.Parse(s.Hash), s => s.String);
    }

    public static readonly IDictionary<ulong, string> Hashes;
}