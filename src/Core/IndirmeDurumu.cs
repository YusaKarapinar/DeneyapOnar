using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace KartOnar
{
    public readonly struct IndirmeDurumu
    {
        private const double MB = 1000000;
        public long Alinan { get; }
        public long? Toplam { get; }
        public double? Hiz { get; }
        public TimeSpan Gecen { get; }
        public long? KalanSn { get; }
        public bool Son { get; }
        public int? Yuzde => Toplam.HasValue ? (int)(100m * Alinan / Toplam.Value) : (int?)null;

        internal IndirmeDurumu(long alinan, long toplam, TimeSpan sure, bool son)
            : this(alinan, toplam, sure, son, sure.TotalMilliseconds >= 100 ? alinan / sure.TotalSeconds : (double?)null) { }

        internal IndirmeDurumu(long alinan, long toplam, TimeSpan sure, bool son, double? hiz)
        {
            Alinan = alinan;
            Toplam = toplam > 0 && toplam >= alinan ? toplam : (long?)null;
            Gecen = sure;
            Hiz = hiz;
            KalanSn = null;
            if (!son && toplam > alinan && sure.TotalSeconds >= 2 && alinan >= 256 * 1024 && hiz >= 1024)
                KalanSn = (long)Math.Ceiling((toplam - alinan) / hiz.Value);
            Son = son;
        }

        private static string Miktar(double bayt) => bayt < 10000
            ? bayt.ToString("0", CultureInfo.InvariantCulture) + " bayt"
            : (bayt / MB).ToString("0.##", CultureInfo.GetCultureInfo("tr-TR")) + " MB";

        public string Metin => "İndirme • " + Ayrinti;

        internal string Ayrinti
        {
            get
            {
                var metin = Miktar(Alinan);
                if (Toplam.HasValue) metin += $" / {Miktar(Toplam.Value)} · %{Yuzde}";
                if (Hiz.HasValue) metin += $" · {Miktar(Hiz.Value)}/sn";
                if (KalanSn.HasValue)
                    metin += KalanSn < 60 ? $" · ~{KalanSn} sn kaldı" : $" · ~{(KalanSn + 59) / 60} dk kaldı";
                return metin;
            }
        }

        internal static void Kopyala(Stream kaynak, Stream hedef, long toplam, CancellationToken iptal,
            Action<IndirmeDurumu> bildir, Action<long, bool> denetle = null)
        {
            var hesap = new IlerlemeHesabi();
            var saat = Stopwatch.StartNew();
            var tampon = new byte[81920];
            long alinan = 0, sonBildirim = 0;
            int n;
            while ((n = kaynak.Read(tampon, 0, tampon.Length)) > 0)
            {
                iptal.ThrowIfCancellationRequested();
                alinan += n;
                denetle?.Invoke(alinan, false);
                hedef.Write(tampon, 0, n);
                if (saat.ElapsedMilliseconds - sonBildirim < 500 || alinan == toplam) continue;
                sonBildirim = saat.ElapsedMilliseconds;
                bildir?.Invoke(hesap.Olc(saat.Elapsed, alinan, toplam));
            }
            iptal.ThrowIfCancellationRequested();
            denetle?.Invoke(alinan, true);
            bildir?.Invoke(hesap.Olc(saat.Elapsed, alinan, toplam, true));
        }
    }
}
