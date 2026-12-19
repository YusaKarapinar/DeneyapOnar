using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace DeneyapOnar
{
    public readonly struct IndirmeDurumu
    {
        private const double MB = 1000000;
        public long Alinan { get; }
        public long? Toplam { get; }
        public double? Hiz { get; }
        public bool Son { get; }
        public int? Yuzde => Toplam.HasValue ? (int)(100m * Alinan / Toplam.Value) : (int?)null;

        internal IndirmeDurumu(long alinan, long toplam, TimeSpan sure, bool son)
        {
            Alinan = alinan;
            Toplam = toplam > 0 && toplam >= alinan ? toplam : (long?)null;
            Hiz = sure.TotalMilliseconds >= 100 ? alinan / sure.TotalSeconds : (double?)null;
            Son = son;
        }

        private static string Miktar(double bayt) => bayt < 10000
            ? bayt.ToString("0", CultureInfo.InvariantCulture) + " bayt"
            : (bayt / MB).ToString("0.##", CultureInfo.GetCultureInfo("tr-TR")) + " MB";

        public string Metin
        {
            get
            {
                var metin = "İndirme • " + Miktar(Alinan);
                if (Toplam.HasValue) metin += $" / {Miktar(Toplam.Value)} · %{Yuzde}";
                if (Hiz.HasValue) metin += $" · {Miktar(Hiz.Value)}/sn";
                return metin;
            }
        }

        internal static void Kopyala(Stream kaynak, Stream hedef, long toplam, CancellationToken iptal,
            Action<IndirmeDurumu> bildir)
        {
            var saat = Stopwatch.StartNew();
            var tampon = new byte[81920];
            long alinan = 0, sonBildirim = 0;
            int n;
            while ((n = kaynak.Read(tampon, 0, tampon.Length)) > 0)
            {
                iptal.ThrowIfCancellationRequested();
                hedef.Write(tampon, 0, n);
                alinan += n;
                if (saat.ElapsedMilliseconds - sonBildirim < 500 || alinan == toplam) continue;
                sonBildirim = saat.ElapsedMilliseconds;
                bildir?.Invoke(new IndirmeDurumu(alinan, toplam, saat.Elapsed, false));
            }
            bildir?.Invoke(new IndirmeDurumu(alinan, toplam, saat.Elapsed, true));
        }
    }
}
