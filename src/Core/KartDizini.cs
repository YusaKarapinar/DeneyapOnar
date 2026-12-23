using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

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
        private bool guvenilir;
        private Arac[] kurulacak, atlanan = Array.Empty<Arac>();

        /// <summary>İçerik manifestteki indexSha256 ile aynı mı? Değilse adlar ve özetler öğrenciden gelmiş olabilir.</summary>
        internal bool Guvenilir => guvenilir;

        internal static KartDizini Oku(Stream veri) =>
            (KartDizini)new DataContractJsonSerializer(typeof(KartDizini)).ReadObject(veri);

        /// <summary>Özet ile ayrıştırma aynı baytları görsün diye dizin bir kez belleğe okunur.</summary>
        internal static KartDizini Oku(Stream veri, Paket paket)
        {
            using (var bellek = new MemoryStream())
            using (var hash = SHA256.Create())
            {
                veri.CopyTo(bellek);
                bellek.Position = 0;
                var ozet = BitConverter.ToString(hash.ComputeHash(bellek)).Replace("-", "");
                bellek.Position = 0;
                var dizin = Oku(bellek);
                dizin.guvenilir = string.Equals(ozet, paket.indexSha256, StringComparison.OrdinalIgnoreCase);
                return dizin;
            }
        }

        internal long? BeklenenBoyut(IReadOnlyDictionary<string, long> mevcut, KartDizini ek = null)
        {
            if (kurulacak == null) return null;
            var sayilan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long toplam = 0;
            foreach (var bag in kurulacak)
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

        /// <summary>Kurulmayacak araçların Arduino15 altındaki dizinleri.</summary>
        internal IEnumerable<string> AtlananDizinler() =>
            atlanan.Where(b => new[] { b.packager, b.name, b.version }.All(SadeAd)).Select(AracDizini);

        private static string AracDizini(Arac bag) =>
            Path.Combine("packages", bag.packager, "tools", bag.name, bag.version);

        internal sealed class GerekenArac
        {
            public string Dizin, Dosya, Sha;
            public long? Boyut;
        }

        // Yola giren her parça tek ve sade bir ad olmalıdır.
        internal static bool SadeAd(string ad) => Regex.IsMatch(ad ?? "", @"\A[A-Za-z0-9_+-][A-Za-z0-9._+-]*\z");

        /// <summary>
        /// Platformun ve CLI'nin yerleşik araçlarının Windows arşivleri. Dizin dosyaları öğrencinin yazabildiği
        /// yerdedir; adı, özeti ve boyutu yalnız manifestteki pinlerden veya indexSha256'sı tutan dizinden alınır.
        /// </summary>
        internal IEnumerable<GerekenArac> GerekenAraclar(KartDizini ek, IEnumerable<YerlesikArac> yerlesik)
        {
            var baglar = guvenilir ? kurulacak : null;
            foreach (var bag in baglar ?? Array.Empty<Arac>())
            {
                var arsiv = WindowsArsivi(bag, ek?.guvenilir == true ? ek : null);
                var ozet = Regex.Match(arsiv?.checksum ?? "", @"\ASHA-256:([0-9a-fA-F]{64})\z");
                if (!ozet.Success || !new[] { bag.packager, bag.name, bag.version, arsiv.archiveFileName }.All(SadeAd)) continue;
                yield return new GerekenArac
                {
                    Dizin = AracDizini(bag),
                    Dosya = arsiv.archiveFileName,
                    Sha = ozet.Groups[1].Value,
                    Boyut = long.TryParse(arsiv.size, out var boyut) && boyut > 0 ? boyut : (long?)null
                };
            }
            foreach (var pin in yerlesik ?? Array.Empty<YerlesikArac>())
                yield return new GerekenArac
                {
                    Dizin = Path.Combine("packages", "builtin", "tools", pin.name, pin.version),
                    Dosya = pin.archiveFileName,
                    Sha = pin.sha256,
                    Boyut = pin.size
                };
        }

        public static Platform[] Araclar(Stream veri)
        {
            var dizin = Oku(veri);
            return dizin.packages.SelectMany(u => u.tools ?? Array.Empty<Arac>())
                .SelectMany(a => a.systems ?? Array.Empty<Platform>()).ToArray();
        }

        public static KartDizini Dogrula(Stream veri, Paket paket)
        {
            var dizin = Oku(veri, paket);
            var platform = dizin.packages.Where(u => u.name == paket.id.Split(':')[0])
                .SelectMany(u => u.platforms ?? Array.Empty<Platform>())
                .SingleOrDefault(p => p.architecture == paket.id.Split(':')[1] && p.version == paket.version);
            if (platform == null || string.IsNullOrEmpty(paket.sha256) ||
                !string.Equals(platform.checksum, "SHA-256:" + paket.sha256, StringComparison.OrdinalIgnoreCase)
                || platform.archiveFileName != Path.GetFileName(new Uri(paket.url).AbsolutePath))
                throw new InvalidDataException("Kart dizini manifest ile uyuşmuyor: " + paket.id);
            var atlanacak = new HashSet<string>(paket.atlananAraclar ?? Array.Empty<string>(), StringComparer.Ordinal);
            var baglar = platform.toolsDependencies?.ToLookup(b => atlanacak.Contains(b.name ?? ""));
            dizin.kurulacak = baglar?[false].ToArray();
            dizin.atlanan = baglar?[true].ToArray() ?? dizin.atlanan;
            return dizin;
        }
    }
}
