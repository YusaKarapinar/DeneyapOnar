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
        // lib list --json için gereken CLI 1.0 ilk kez IDE 2.3.3 ile gelir.
        private static readonly Version EnDusukCliUyumluIde = new Version(2, 3, 3);

        private readonly Profil profil;
        private readonly Manifest manifest;
        private readonly ISistem sistem;
        private readonly IOnarimOrtami ortam;
        private readonly Action<string> log;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly bool siniftan;

        internal ArduinoAraclari(Profil profil, Manifest manifest, ISistem sistem, IOnarimOrtami ortam,
            Action<string> log, Action<IndirmeDurumu> indirme = null, bool siniftan = true)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.ortam = ortam;
            this.log = log;
            this.indirme = indirme;
            this.siniftan = siniftan;
        }

        internal PaketDeposu Depo(CancellationToken iptal) =>
            new PaketDeposu(ortam.PayloadDizini, Path.Combine(ortam.KorumaliKok, "cache"), (url, hedef) =>
            {
                log(GunlukSatiri.Indiriliyor(url));
                var boyut = manifest.packages.FirstOrDefault(p => p.url == url.OriginalString)?.size;
                ortam.Indir(url, hedef, iptal, indirme, boyut);
            }, indirme, iptal, (paket, gecici) =>
                SiniftanAl(Path.GetFileName(new Uri(paket.url).AbsolutePath), paket.sha256, paket.size, gecici, iptal));

        /// <summary>Sunucu yoksa veya aktarım bozulursa false döner; çağıran asıl kaynağı kullanır.</summary>
        internal bool SiniftanAl(string ad, string sha, long? boyut, string gecici, CancellationToken iptal)
        {
            if (!siniftan || !ortam.Sinif.Var(iptal)) return false;
            log(GunlukSatiri.SiniftanIndiriliyor(ad));
            try
            {
                ortam.Sinif.Al(sha, gecici, boyut, iptal, indirme);
                return true;
            }
            catch (Exception hata) when (!iptal.IsCancellationRequested)
            {
                log(GunlukSatiri.SiniftanAlinamadi(ad, hata.Message));
                return false;
            }
        }

        internal IEnumerable<string> IdeDizinleri() => IdeDizinleri(sistem.IdeKurulumlari());

        private static IEnumerable<string> IdeDizinleri(IEnumerable<IdeKurulum> kurulumlar) => kurulumlar
            .Where(k => !string.IsNullOrWhiteSpace(k.Dizin) && k.Surum != null).Select(k => k.Dizin);

        internal string Cli(PaketDeposu depo)
        {
            var kurulumlar = sistem.IdeKurulumlari().ToArray();
            foreach (var dizin in new[] { ortam.GenelIdeDizini, profil.IdeKurulum }.Concat(IdeDizinleri(kurulumlar)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var cli = Path.Combine(dizin, "resources", "app", "lib", "backend", "resources", "arduino-cli.exe");
                Yollar.BaglantiEngelle(cli);
                if (kurulumlar.Any(k => string.Equals(k.Dizin?.TrimEnd('\\'), dizin.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                    && Version.TryParse(k.Surum, out var surum) && surum < EnDusukCliUyumluIde)) continue;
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
