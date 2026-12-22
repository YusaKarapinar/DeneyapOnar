using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace KartOnar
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
            var sayilan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long toplam = 0;
            foreach (var bag in dogrulanan.toolsDependencies)
            {
                var secim = WindowsArsivi(bag, ek);
                if (string.IsNullOrEmpty(secim?.archiveFileName) || !long.TryParse(secim.size, out var boyut) || boyut <= 0)
                    return null;
                if (!sayilan.Add(secim.archiveFileName)) continue;
                if (mevcut.TryGetValue(secim.archiveFileName, out var varOlan) && varOlan == boyut) continue;
                if (boyut > long.MaxValue - toplam) return null;
                toplam += boyut;
            }
            return toplam;
        }

        private Platform WindowsArsivi(Arac bag, KartDizini ek)
        {
            var arac = packages.Concat(ek?.packages ?? Array.Empty<Uretici>()).Where(u => u.name == bag.packager)
                .SelectMany(u => u.tools ?? Array.Empty<Arac>())
                .FirstOrDefault(a => a.name == bag.name && a.version == bag.version);
            var sistemler = arac?.systems ?? Array.Empty<Platform>();
            return sistemler.FirstOrDefault(s => Regex.IsMatch(s.host ?? "", @"^(amd64|x86_64)-.*(mingw32|cygwin)"))
                ?? sistemler.FirstOrDefault(s => Regex.IsMatch(s.host ?? "", @"^i[3456]86-.*(mingw32|cygwin)"));
        }

        internal sealed class GerekenArac
        {
            public string Dizin, Dosya, Sha;
            public long? Boyut;
        }

        // Dizin dosyası öğrencinin yazabildiği yerdedir. Yola giren her parça tek ve sade bir ad olmalıdır.
        private static bool SadeAd(string ad) => Regex.IsMatch(ad ?? "", @"\A[A-Za-z0-9_+-][A-Za-z0-9._+-]*\z");

        /// <summary>Doğrulanan platformun ve CLI'nin yerleşik araçlarının SHA-256 özeti bilinen Windows arşivleri.</summary>
        internal IEnumerable<GerekenArac> GerekenAraclar(KartDizini ek, IEnumerable<Arac> yerlesik)
        {
            var baglar = (dogrulanan.toolsDependencies ?? Array.Empty<Arac>()).Concat((yerlesik ?? Array.Empty<Arac>())
                .Select(a => new Arac { packager = "builtin", name = a.name, version = a.version }));
            foreach (var bag in baglar)
            {
                var arsiv = WindowsArsivi(bag, ek);
                var ozet = Regex.Match(arsiv?.checksum ?? "", @"\ASHA-256:([0-9a-fA-F]{64})\z");
                if (!ozet.Success || !new[] { bag.packager, bag.name, bag.version, arsiv.archiveFileName }.All(SadeAd)) continue;
                yield return new GerekenArac
                {
                    Dizin = Path.Combine("packages", bag.packager, "tools", bag.name, bag.version),
                    Dosya = arsiv.archiveFileName,
                    Sha = ozet.Groups[1].Value,
                    Boyut = long.TryParse(arsiv.size, out var boyut) && boyut > 0 ? boyut : (long?)null
                };
            }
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
