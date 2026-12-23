using System;

namespace KartOnar
{
    internal enum DestekIslemi { Ac, Kapat, TunelDene }

    /// <summary>
    /// Uzak desteği açma, kapatma ve tüneli yeniden deneme sırası. Pencere ve komut satırı bunu çağırır,
    /// başlangıç, bitiş ve hata satırlarını kendileri yazmaz.
    /// </summary>
    internal sealed class DestekAkisi
    {
        private readonly Func<Action<string>, ISshOrtami> ortamOlustur;
        private readonly Action<string> yaz;
        private readonly Action<string> kaydet;
        private readonly Action<bool> hazirla;
        private readonly Action dizinleriDogrula;
        private readonly Action<string> etkinAdim;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly Func<DateTimeOffset, string> duyuru;

        /// <param name="yaz">Adım satırlarını alır. Komut satırı bunları ekrana da yazar.</param>
        /// <param name="kaydet">Başlangıç, bitiş ve hata satırını oturum günlüğüne yazar.</param>
        /// <param name="hazirla">Çalışma dizinini hazırlar. Açmada true alır ve hatada durur, kapatmada false alır ve
        /// uyarıyla sürer. Dizini günlüğü açarken hazırlamış olan komut satırı null verir.</param>
        /// <param name="dizinleriDogrula">Var olan dizinleri değiştirmeden doğrular. Tünel yalnız bununla yeniden denenir.</param>
        public DestekAkisi(Func<Action<string>, ISshOrtami> ortamOlustur, Action<string> yaz, Action<string> kaydet,
            Action<bool> hazirla, Action dizinleriDogrula, Action<string> etkinAdim = null,
            Action<IndirmeDurumu> indirme = null, Func<DateTimeOffset, string> duyuru = null)
        {
            this.ortamOlustur = ortamOlustur;
            this.yaz = yaz;
            this.kaydet = kaydet;
            this.hazirla = hazirla;
            this.dizinleriDogrula = dizinleriDogrula;
            this.etkinAdim = etkinAdim;
            this.indirme = indirme;
            this.duyuru = duyuru;
        }

        internal static string Basladi(DestekIslemi islem) => islem == DestekIslemi.TunelDene
            ? GunlukSatiri.TunelDeneniyor : GunlukSatiri.DestekBasladi(islem == DestekIslemi.Ac);

        internal static string Bitti(DestekIslemi islem) => islem == DestekIslemi.TunelDene
            ? GunlukSatiri.TunelDenendi : GunlukSatiri.DestekBitti(islem == DestekIslemi.Ac);

        /// <summary>Hatayı günlüğe yazıp yayar. Windows yeniden başlatılmalıysa true döner.</summary>
        /// <param name="asama">Süre ölçümü için biten aşamanın adını alır.</param>
        /// <param name="bilesen">Onay sırasında başlayan sorgu. Yoksa bileşen durumu açılışta okunur.</param>
        public bool Yurut(DestekIslemi islem, string protokol = "auto", Action<string> asama = null, BilesenSorgusu bilesen = null)
        {
            // Hazırlık günlük dosyasını geçici olarak bırakır; satır ondan önce yazılırsa dosyaya girer.
            kaydet(Basladi(islem));
            try
            {
                var yenidenBaslat = islem == DestekIslemi.TunelDene ? TuneliDene(asama) : Degistir(islem, protokol, asama, bilesen);
                kaydet(Bitti(islem));
                return yenidenBaslat;
            }
            catch (Exception hata)
            {
                kaydet(GunlukSatiri.DestekBasarisiz + " " + hata.Message);
                throw;
            }
        }

        private bool TuneliDene(Action<string> asama)
        {
            // Tam hazırlık eski SSH görevlerini taşıyabilir. Mevcut dizinleri yalnız doğrula.
            dizinleriDogrula();
            new UzakDestek(ortamOlustur(yaz), yaz, null, etkinAdim, indirme) { Asama = asama }.TuneliYenidenDene();
            return false;
        }

        private bool Degistir(DestekIslemi islem, string protokol, Action<string> asama, BilesenSorgusu bilesen)
        {
            // Sorgu bitmeden klasör hazırlığı dahil hiçbir şey değişmez.
            if (bilesen != null)
            {
                bilesen.Bekle();
                asama?.Invoke("bileşen sorgusu");
            }
            if (hazirla != null)
            {
                // Kapatma acil yoldur, hazırlık hatasında uyarıyla sürer.
                hazirla(islem == DestekIslemi.Ac);
                asama?.Invoke("klasör");
            }
            var destek = new UzakDestek(ortamOlustur(yaz), yaz, null, etkinAdim, indirme, duyuru)
            {
                Asama = asama,
                BilesenDurumu = bilesen == null ? (Func<string>)null : bilesen.Sonuc
            };
            if (islem == DestekIslemi.Ac) destek.Ac(protokol); else destek.Kapat();
            return destek.YenidenBaslat;
        }

        public DestekDurumu DurumOku() => new UzakDestek(ortamOlustur(yaz), yaz).DurumOku();
    }
}
