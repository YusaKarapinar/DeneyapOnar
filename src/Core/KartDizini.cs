using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace DeneyapOnar
{
    // CLI farklı bir checksum görürse staging arşivini silip yeniden indirebilir.
    public sealed class KartDizini
    {
        public sealed class Uretici
        {
            public string name;
            public Platform[] platforms;
            public Arac[] tools;
        }
        public sealed class Arac
        {
            public string name, version, packager;
            public Platform[] systems;
        }
        public sealed class Platform
        {
            public string architecture, version, checksum, archiveFileName, host, size;
            public Arac[] toolsDependencies;
        }
        public Uretici[] packages;
        private Platform dogrulanan;

        internal static KartDizini Oku(Stream veri) =>
            (KartDizini)new DataContractJsonSerializer(typeof(KartDizini)).ReadObject(veri);

        internal long? BeklenenBoyut(IReadOnlyDictionary<string, long> mevcut, KartDizini ek = null)
        {
            if (dogrulanan.toolsDependencies == null) return null;
            var ureticiler = packages.Concat(ek?.packages ?? Array.Empty<Uretici>());
            var sayilan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long toplam = 0;
            foreach (var bag in dogrulanan.toolsDependencies)
            {
                var arac = ureticiler.Where(u => u.name == bag.packager)
                    .SelectMany(u => u.tools ?? Array.Empty<Arac>())
                    .FirstOrDefault(a => a.name == bag.name && a.version == bag.version);
                var sistemler = arac?.systems ?? Array.Empty<Platform>();
                var secim = sistemler.FirstOrDefault(s => Regex.IsMatch(s.host ?? "", @"^(amd64|x86_64)-.*(mingw32|cygwin)"))
                    ?? sistemler.FirstOrDefault(s => Regex.IsMatch(s.host ?? "", @"^i[3456]86-.*(mingw32|cygwin)"));
                if (string.IsNullOrEmpty(secim?.archiveFileName) || !long.TryParse(secim.size, out var boyut) || boyut <= 0)
                    return null;
                if (!sayilan.Add(secim.archiveFileName)) continue;
                if (mevcut.TryGetValue(secim.archiveFileName, out var varOlan) && varOlan == boyut) continue;
                if (boyut > long.MaxValue - toplam) return null;
                toplam += boyut;
            }
            return toplam;
        }

        public static Platform[] Araclar(Stream veri)
        {
            var dizin = Oku(veri);
            return dizin.packages.SelectMany(u => u.tools ?? Array.Empty<Arac>())
                .SelectMany(a => a.systems ?? Array.Empty<Platform>()).ToArray();
        }

        public static KartDizini Dogrula(Stream veri, Paket paket)
        {
            var dizin = Oku(veri);
            var platform = dizin.packages.Where(u => u.name == paket.id.Split(':')[0])
                .SelectMany(u => u.platforms ?? Array.Empty<Platform>())
                .SingleOrDefault(p => p.architecture == paket.id.Split(':')[1] && p.version == paket.version);
            if (platform == null || string.IsNullOrEmpty(paket.sha256) ||
                !string.Equals(platform.checksum, "SHA-256:" + paket.sha256, StringComparison.OrdinalIgnoreCase)
                || platform.archiveFileName != Path.GetFileName(new Uri(paket.url).AbsolutePath))
                throw new InvalidDataException("Kart dizini manifest ile uyuşmuyor: " + paket.id);
            dizin.dogrulanan = platform;
            return dizin;
        }
    }
}
