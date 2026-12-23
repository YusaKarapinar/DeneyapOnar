using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace KartOnar
{
    public sealed class Paket
    {
        public string id, version, url, index, indexSha256, sha256, inf;
        public long? size;
        public string[] usb;
    }

    /// <summary>arduino-cli'nin kendiliğinden kurduğu aracın sabitlenmiş Windows arşivi.</summary>
    public sealed class YerlesikArac
    {
        public string name, version, archiveFileName, sha256;
        public long? size;
    }

    public sealed class Kart
    {
        public string name, chip;
        /// <summary>arduino-cli kart adı. Türü belli olmayan adaylarda null; deneme kodu yüklenmez.</summary>
        public string fqbn;
        internal string Paket => fqbn.Substring(0, fqbn.LastIndexOf(':'));
        public string[] usb;
    }

    public sealed class Manifest
    {
        public string logUrl;
        public string[] kutuphaneler;
        public Paket[] packages;
        public YerlesikArac[] builtinTools;
        public Kart[] boards, otherCandidates;
        private Kart[] Adaylar => boards.Concat(otherCandidates ?? Array.Empty<Kart>()).ToArray();

        public static Manifest Oku()
        {
            using (var stream = typeof(Manifest).Assembly.GetManifestResourceStream("manifest.json"))
                return Ayristir(stream);
        }

        public static Manifest Ayristir(Stream stream)
        {
            var m = (Manifest)new DataContractJsonSerializer(typeof(Manifest)).ReadObject(stream);
            if (m?.packages == null || m.boards == null || m.boards.Length == 0 ||
                m.packages.Length == 0 || m.packages.Select(p => p.id).Distinct().Count() != m.packages.Length)
                throw new InvalidDataException("Paket veya kart listesi geçersiz.");

            foreach (var p in m.packages)
                if (string.IsNullOrWhiteSpace(p.id) || string.IsNullOrWhiteSpace(p.version) ||
                    !Uri.TryCreate(p.url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    (p.index != null && (!Uri.TryCreate(p.index, UriKind.Absolute, out var index) || index.Scheme != "https" ||
                        !Regex.IsMatch(p.indexSha256 ?? "", @"\A[0-9a-fA-F]{64}\z"))) ||
                    !Regex.IsMatch(p.sha256 ?? "", @"\A[0-9a-fA-F]{64}\z") || p.size <= 0 ||
                    (p.inf != null && (!Regex.IsMatch(p.inf, @"\A[A-Za-z0-9_.-]+\.inf\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
                        p.usb == null || p.usb.Length == 0 || p.usb.Any(x => !UsbGecerli(x)))))
                    throw new InvalidDataException("Geçersiz paket: " + p.id);

            foreach (var a in m.builtinTools ?? Array.Empty<YerlesikArac>())
                if (!new[] { a.name, a.version, a.archiveFileName }.All(KartDizini.SadeAd) ||
                    !Regex.IsMatch(a.sha256 ?? "", @"\A[0-9a-fA-F]{64}\z") || a.size <= 0)
                    throw new InvalidDataException("Geçersiz yerleşik araç: " + a.name);

            foreach (var b in m.Adaylar)
            {
                if (!new[] { "CP210x", "CH340", "ATmega16U2", "ESP32-S3 USB CDC" }.Contains(b.chip))
                    throw new InvalidDataException("Bilinmeyen çip: " + b.chip);
                if (string.IsNullOrWhiteSpace(b.name) || string.IsNullOrWhiteSpace(b.chip) ||
                    b.usb == null || b.usb.Length == 0 ||
                    b.usb.Any(x => !UsbGecerli(x)))
                    throw new InvalidDataException("Geçersiz kart: " + b.name);
                if (b.fqbn != null && (!Regex.IsMatch(b.fqbn, @"\A[a-z0-9]+:[a-z0-9]+:[A-Za-z0-9_]+\z") ||
                    !m.packages.Any(p => p.id == b.Paket && p.index != null)))
                    throw new InvalidDataException("Geçersiz kart adı: " + b.name);
                var surucu = m.packages.FirstOrDefault(p => p.id == b.chip);
                if (surucu != null && (surucu.inf == null || b.usb.Except(surucu.usb).Any()))
                    throw new InvalidDataException("Sürücü kartı kapsamıyor: " + b.name);
            }
            return m;
        }

        private static bool UsbGecerli(string x) => Regex.IsMatch(x ?? "", @"\A[0-9A-F]{4}:[0-9A-F]{4}\z");

        public Paket Bul(string id) => packages.Single(p => p.id == id);

        public string[] SurucuKimlikleri(string ad)
        {
            var paket = packages.FirstOrDefault(p => p.id == ad && p.inf != null);
            if (paket == null) throw new InvalidDataException("Sürücü paketi bulunamadı: " + ad);
            return paket.usb.Select(id => @"USB\VID_" + id.Replace(":", "&PID_")).ToArray();
        }

        public Kart[] Eslesmeler(string pnp)
        {
            var match = Regex.Match(pnp ?? "", @"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&|\\|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var usb = match.Groups[1].Value + ":" + match.Groups[2].Value;
            return Adaylar.Where(b => b.usb.Contains(usb, StringComparer.OrdinalIgnoreCase)).ToArray();
        }
    }
}
