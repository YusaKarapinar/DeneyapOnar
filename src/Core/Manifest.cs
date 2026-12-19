using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace DeneyapOnar
{
    public sealed class Paket
    {
        public string id, version, url, index, indexSha256, sha256, dogrulanmadi;
    }

    public sealed class Kart
    {
        public string name, chip;
        public string[] usb;
    }

    public sealed class Manifest
    {
        public Paket[] packages;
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
                    (p.sha256 == null ? string.IsNullOrWhiteSpace(p.dogrulanmadi)
                                      : !Regex.IsMatch(p.sha256, @"\A[0-9a-fA-F]{64}\z")))
                    throw new InvalidDataException("Geçersiz paket: " + p.id);

            foreach (var b in m.Adaylar)
            {
                if (!new[] { "CP210x", "CH340", "ATmega16U2", "ESP32-S3 USB CDC" }.Contains(b.chip))
                    throw new InvalidDataException("Bilinmeyen çip: " + b.chip);
                if (string.IsNullOrWhiteSpace(b.name) || string.IsNullOrWhiteSpace(b.chip) ||
                    b.usb == null || b.usb.Length == 0 ||
                    b.usb.Any(x => !Regex.IsMatch(x, @"\A[0-9A-F]{4}:[0-9A-F]{4}\z")))
                    throw new InvalidDataException("Geçersiz kart: " + b.name);
            }
            return m;
        }

        public Paket Bul(string id) => packages.Single(p => p.id == id);

        public string[] SurucuKimlikleri(string ad)
        {
            var ids = boards.Where(b => b.chip == ad).SelectMany(b => b.usb).Distinct()
                .Select(id => @"USB\VID_" + id.Replace(":", "&PID_")).ToArray();
            if (ids.Length == 0) throw new InvalidDataException("Çip eşleşmesi bulunamadı: " + ad);
            return ids;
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
