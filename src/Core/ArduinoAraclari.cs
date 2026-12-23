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

        internal ArduinoAraclari(Profil profil, Manifest manifest, ISistem sistem, IOnarimOrtami ortam,
            Action<string> log, Action<IndirmeDurumu> indirme = null)
        {
            this.profil = profil;
            this.manifest = manifest;
            this.sistem = sistem;
            this.ortam = ortam;
            Kaynak = new PaketKaynagi(manifest, ortam, log, indirme);
        }

        internal PaketKaynagi Kaynak { get; }

        internal PaketDeposu Depo(CancellationToken iptal) => Kaynak.Depo(iptal);

        internal IEnumerable<string> IdeDizinleri() => IdeDizinleri(sistem.IdeKurulumlari());

        private static IEnumerable<string> IdeDizinleri(IEnumerable<IdeKurulum> kurulumlar) => kurulumlar
            .Where(k => !string.IsNullOrWhiteSpace(k.Dizin) && k.Surum != null).Select(k => k.Dizin);

        /// <summary>Uygun bir IDE ile gelen arduino-cli. Yoksa null döner, indirmez.</summary>
        internal string KuruluCli()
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
            return null;
        }

        /// <summary>Kurulu arduino-cli, yoksa doğrulanmış paketten açılan.</summary>
        internal string Cli(PaketDeposu depo)
        {
            var kurulu = KuruluCli();
            if (kurulu != null) return kurulu;
            var zip = depo.Al(manifest.Bul("arduino-cli"));
            var hedef = Path.Combine(Path.GetDirectoryName(zip), "arduino-cli.exe");
            Yollar.BaglantiEngelle(hedef);
            if (File.Exists(hedef)) File.Delete(hedef);
            using (var arsiv = ZipFile.OpenRead(zip))
                arsiv.Entries.Single(e => e.Name == "arduino-cli.exe").ExtractToFile(hedef);
            return hedef;
        }

        /// <summary>
        /// Arduino15 altında yeni dizin açar. İzni üst dizinden devralınır ve yalnız denetlenir; öğrencinin
        /// yazabildiği yerde yoldan izin yazılmaz.
        /// </summary>
        internal void GeciciDizin(string yol)
        {
            AltDizin(yol);
            ortam.OgrenciYazmaIzniDogrula(yol, profil.Sid);
        }

        /// <summary>Arduino15 altındaki dizini eksik üst dizinleriyle açar. İzinler devralınır.</summary>
        internal void AltDizin(string yol)
        {
            Yollar.Yazilabilir(profil, yol);
            if (Directory.Exists(yol)) return;
            var ust = Path.GetDirectoryName(yol);
            AltDizin(ust);
            using (HedefKilidi.Sabitle(ust))
                Directory.CreateDirectory(yol);
        }

        internal void Dizin(string yol)
        {
            Yollar.Yazilabilir(profil, yol);
            ortam.OgrenciDiziniHazirla(yol, profil.Sid);
        }
    }
}
