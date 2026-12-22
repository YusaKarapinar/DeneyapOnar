using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace KartOnar
{
    /// <summary>
    /// Doğrulanmış paketi önce sınıf sunucusundan, olmazsa internetten getirir. Onarım ve uzak destek bunu kullanır.
    /// Satırları yalnız verilen <c>log</c> ile yazar, bu nedenle başka bir işle aynı anda çalışabilir.
    /// </summary>
    internal sealed class PaketKaynagi
    {
        private readonly Manifest manifest;
        private readonly IOnarimOrtami ortam;
        private readonly Action<string> log;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly bool siniftan;
        private readonly Func<string, DateTime, DateTime, string> sureSatiri;

        /// <param name="sureSatiri">Her denemenin kaynağını, başlangıcını ve bitişini günlük satırına çevirir; null ise yazılmaz.</param>
        internal PaketKaynagi(Manifest manifest, IOnarimOrtami ortam, Action<string> log,
            Action<IndirmeDurumu> indirme = null, bool siniftan = true,
            Func<string, DateTime, DateTime, string> sureSatiri = null)
        {
            this.manifest = manifest;
            this.ortam = ortam;
            this.log = log;
            this.indirme = indirme;
            this.siniftan = siniftan;
            this.sureSatiri = sureSatiri;
        }

        internal PaketDeposu Depo(CancellationToken iptal) =>
            new PaketDeposu(ortam.PayloadDizini, Path.Combine(ortam.KorumaliKok, "cache"), (url, hedef) =>
            {
                log(GunlukSatiri.Indiriliyor(url));
                var boyut = manifest.packages.FirstOrDefault(p => p.url == url.OriginalString)?.size;
                Olc("internet", () =>
                {
                    ortam.Indir(url, hedef, iptal, indirme, boyut);
                    return true;
                });
            }, indirme, iptal, (paket, gecici) =>
                SiniftanAl(Path.GetFileName(new Uri(paket.url).AbsolutePath), paket.sha256, paket.size, gecici, iptal));

        /// <summary>Sunucu yoksa veya aktarım bozulursa false döner; çağıran asıl kaynağı kullanır.</summary>
        internal bool SiniftanAl(string ad, string sha, long? boyut, string gecici, CancellationToken iptal) =>
            siniftan && Olc("yerel ağ", () =>
            {
                if (!ortam.Sinif.Var(iptal)) return false;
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
            });

        private bool Olc(string kaynak, Func<bool> al)
        {
            var basla = DateTime.Now;
            try { return al(); }
            finally { if (sureSatiri != null) log(sureSatiri(kaynak, basla, DateTime.Now)); }
        }
    }
}
