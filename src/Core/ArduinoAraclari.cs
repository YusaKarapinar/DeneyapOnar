using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace KartOnar
{
    internal sealed class ArduinoAraclari
    {
        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly ISistem sistem;
        private readonly IOnarimOrtami ortam;
        private readonly Action<string> log;
        private readonly Action<IndirmeDurumu> indirme;

        internal ArduinoAraclari(Profil profil, Manifest manifest, ISistem sistem, IOnarimOrtami ortam,
            Action<string> log, Action<IndirmeDurumu> indirme = null)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.ortam = ortam;
            this.log = log;
            this.indirme = indirme;
        }

        internal PaketDeposu Depo(CancellationToken iptal) =>
            new PaketDeposu(ortam.PayloadDizini, Path.Combine(ortam.KorumaliKok, "cache"), (url, hedef) =>
            {
                log(GunlukSatiri.Indiriliyor(url));
                var boyut = manifest.packages.FirstOrDefault(p => p.url == url.OriginalString)?.size;
                ortam.Indir(url, hedef, iptal, indirme, boyut);
            }, indirme, iptal);

        internal IEnumerable<string> IdeDizinleri() => sistem.IdeKurulumlari()
            .Where(k => !string.IsNullOrWhiteSpace(k.Dizin) && k.Surum != null).Select(k => k.Dizin);

        internal string Cli(PaketDeposu depo)
        {
            foreach (var dizin in new[] { ortam.GenelIdeDizini, profil.IdeKurulum }.Concat(IdeDizinleri()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var cli = Path.Combine(dizin, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
                Yollar.BaglantiEngelle(cli);
                if (File.Exists(cli)) return cli;
            }
            var zip = depo.Al(manifest.Bul("arduino-cli"));
            var hedef = Path.Combine(Path.GetDirectoryName(zip), "arduino-cli.exe");
            Yollar.BaglantiEngelle(hedef);
            if (File.Exists(hedef)) File.Delete(hedef);
            using (var arsiv = ZipFile.OpenRead(zip))
                arsiv.Entries.Single(e => e.Name == "arduino-cli.exe").ExtractToFile(hedef);
            return hedef;
        }

        internal void Dizin(string yol)
        {
            Yollar.Yazilabilir(profil, yol);
            ortam.OgrenciDiziniHazirla(yol, profil.Sid);
        }
    }
}
