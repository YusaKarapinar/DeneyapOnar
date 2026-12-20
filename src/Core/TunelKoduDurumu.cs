namespace KartOnar
{
    /// <summary>
    /// Destek kodunun hangi tünel adresine ait olduğunu izler. Kayıt yalnız adres değişince bir kez gönderilir;
    /// başarısız deneme de adresi tüketir, böylece sınıfın ortak IP kotası boşa harcanmaz.
    /// </summary>
    public sealed class TunelKoduDurumu
    {
        private int sira;
        public string Adres { get; private set; }
        public string Kod { get; private set; }
        public bool Bekleniyor { get; private set; }

        /// <summary>
        /// Başarılı durum okumasından sonra çağrılır. <paramref name="acik"/> null ise durum bilinmiyordur ve
        /// hiçbir şey değişmez. Gönderilmesi gereken yeni adres varsa sıra numarasını döndürür.
        /// </summary>
        public int? Guncelle(bool? acik, string tunelAdresi, string kodDosyasi = null)
        {
            if (acik == null) return null;
            var url = acik == true ? tunelAdresi : null;
            if (url == Adres) return null;
            Adres = url;
            Kod = url == null || kodDosyasi == null ? null : TunelKaydi.SonKod(kodDosyasi, url);
            sira++;
            Bekleniyor = url != null && Kod == null;
            return Bekleniyor ? sira : (int?)null;
        }

        /// <summary>Yanıt hâlâ geçerli adrese aitse kodu (başarısızlıkta null) kaydeder.</summary>
        public bool Tamamla(int yanitSirasi, string kod)
        {
            if (yanitSirasi != sira) return false;
            Kod = kod;
            Bekleniyor = false;
            return true;
        }

        public bool KodVar(string gosterilenAdres) => Kod != null && Adres == gosterilenAdres;

        public string Metin(string gosterilenAdres) =>
            KodVar(gosterilenAdres) ? "Destek kodu: " + Kod :
            Bekleniyor && Adres == gosterilenAdres ? "Destek kodu alınıyor…" : "Kod alınamadı, adresi kullan.";
    }
}
