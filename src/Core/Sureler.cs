using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace KartOnar
{
    /// <summary>Günlük dosyası açılmadan önceki satırları gerçek saatleriyle tutar.</summary>
    public sealed class ZamanliGunluk : IEnumerable<(DateTime Zaman, string Satir)>
    {
        private readonly List<(DateTime Zaman, string Satir)> satirlar = new List<(DateTime, string)>();
        public void Add(string satir) => satirlar.Add((DateTime.Now, satir));
        public IEnumerator<(DateTime Zaman, string Satir)> GetEnumerator() => satirlar.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Bir işlemin aşamalarını başlangıçtan beri geçen süreyle yazar. Aşamanın ilk işareti geçerlidir.</summary>
    internal sealed class SureKaydi
    {
        private readonly string konu;
        private readonly Func<TimeSpan> gecen;
        private readonly List<(string Ad, TimeSpan Sure)> asamalar = new List<(string, TimeSpan)>();

        public SureKaydi(string konu, Func<TimeSpan> gecen = null)
        {
            this.konu = konu;
            var saat = System.Diagnostics.Stopwatch.StartNew();
            this.gecen = gecen ?? (() => saat.Elapsed);
        }

        public void Isaretle(string ad)
        {
            lock (asamalar)
                if (asamalar.All(x => x.Ad != ad)) asamalar.Add((ad, gecen()));
        }

        public override string ToString()
        {
            lock (asamalar)
                return GunlukSatiri.Sure(konu, asamalar.Select(x => x.Ad + " " + GunlukSatiri.Saniye(x.Sure)).ToArray());
        }
    }

    /// <summary>
    /// Arayüz zamanlayıcısının gecikmesinden takılmaları bulur. Satır yalnız işlem sonunda yazılır;
    /// hemen yazılsaydı günlük görünümünün kendi takılması yeni satırlar üretirdi.
    /// </summary>
    internal sealed class TakilmaOlcumu
    {
        private const int Sinir = 200, EnCok = 5;
        private readonly List<(long Ms, string Islem)> enUzunlar = new List<(long, string)>();
        private TimeSpan? son;
        private int adet;
        private long toplam;

        /// <param name="beklenen">Önceki vuruştan beri geçmesi beklenen süre, ms.</param>
        /// <param name="islem">Önceki vuruştan beri süren işlem.</param>
        public void Vurus(TimeSpan simdi, int beklenen, string islem)
        {
            var ms = son.HasValue ? (long)(simdi - son.Value).TotalMilliseconds - beklenen : 0;
            son = simdi;
            if (ms <= Sinir) return;
            adet++;
            toplam += ms;
            enUzunlar.Add((ms, islem));
            enUzunlar.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            if (enUzunlar.Count > EnCok) enUzunlar.RemoveAt(EnCok);
        }

        /// <summary>Biriken takılmaların satırını verir ve sayacı sıfırlar. Takılma yoksa null.</summary>
        public string Al()
        {
            if (adet == 0) return null;
            var satir = GunlukSatiri.Sure("Arayüz", new[] { adet + " takılma", "toplam " + toplam + " ms" }
                .Concat(enUzunlar.Select(x => x.Ms + " ms (" + x.Islem + ")")).ToArray());
            adet = 0;
            toplam = 0;
            enUzunlar.Clear();
            return satir;
        }
    }
}
