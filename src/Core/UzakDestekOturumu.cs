using System;
using System.Net.NetworkInformation;
using System.Threading.Tasks;

namespace KartOnar
{
    // Durum değişiklikleri çağıranın bağlamında, SSH ve HTTP işlemleri arka planda yürür.
    internal sealed class UzakDestekOturumu : IDisposable
    {
        private readonly Func<Action<string>, ISshOrtami> ortamOlustur;
        private readonly Action<string> kaydet;
        private readonly Func<ILogAktarici> aktarici;
        private readonly Func<string> kimlik;
        private readonly string kodDosyasi;
        private readonly Action<string> etkinAdim;
        private readonly Action<IndirmeDurumu> indirme;
        private readonly Func<AtolyeBilgisi> atolye;
        private readonly Func<DateTimeOffset, string> duyuru;
        private readonly EgitmenBaglantisi egitmen;
        private readonly TunelKoduDurumu kod = new TunelKoduDurumu();
        private int okumaSirasi;
        private int baglantiSayaci;
        private DateTime sonOkuma;
        private bool okunuyor;
        private bool kapandi;

        public UzakDestekOturumu(Func<Action<string>, ISshOrtami> ortamOlustur, Action<string> kaydet,
            Func<TcpConnectionInformation[]> baglantilar,
            Func<ILogAktarici> aktarici, Func<string> kimlik, string kodDosyasi,
            Action<string> etkinAdim = null, Action<IndirmeDurumu> indirme = null,
            Func<AtolyeBilgisi> atolye = null, Func<DateTimeOffset, string> duyuru = null)
        {
            this.atolye = atolye;
            this.duyuru = duyuru;
            this.etkinAdim = etkinAdim;
            this.indirme = indirme;
            this.ortamOlustur = ortamOlustur;
            this.kaydet = kaydet;
            this.aktarici = aktarici;
            this.kimlik = kimlik;
            this.kodDosyasi = kodDosyasi;
            egitmen = new EgitmenBaglantisi(baglantilar);
        }

        public DestekDurumu Durum { get; private set; }
        public bool EgitmenBagli => egitmen.Bagli;
        public (string Adres, string KodMetni, bool KodVar, bool KapatGorunur) Gorunum(DateTime simdi, bool degisiyor)
        {
            var adres = !degisiyor && Durum?.Bitis > simdi ? Durum.TunelAdresi : null;
            return (adres, adres == null ? "" : kod.Metin(adres), kod.KodVar(adres), degisiyor || Durum?.Acik != false);
        }

        public event Action GorunumDegisti;
        public Task KodIslemi { get; private set; } = Task.CompletedTask;

        public void Dispose() => kapandi = true;

        public void TuneliYenidenDene(Action<string> asama = null) =>
            new UzakDestek(ortamOlustur(kaydet), kaydet, null, etkinAdim, indirme) { Asama = asama }.TuneliYenidenDene();

        private BilesenSorgusu sonSorgu;

        /// <summary>Onay penceresi açılırken çağrılır. Tünel açıkken yalnız süre yenileneceği için sorgu gerekmez, null döner.</summary>
        public BilesenSorgusu BilesenSorgula() => Durum?.TunelAdresi != null ? null
            : sonSorgu = new BilesenSorgusu(ortamOlustur, kaydet, sonSorgu);

        public bool Degistir(bool baslat, Action<string> asama = null, BilesenSorgusu bilesen = null)
        {
            var islem = new UzakDestek(ortamOlustur(kaydet), kaydet, null, etkinAdim, indirme, duyuru)
            {
                Asama = asama,
                BilesenDurumu = bilesen == null ? (Func<string>)null : bilesen.Sonuc
            };
            if (baslat) islem.Ac(); else islem.Kapat();
            kaydet(GunlukSatiri.DestekBitti(baslat));
            return islem.YenidenBaslat;
        }

        public Task Yokla(DateTime simdi, bool degisiyor)
        {
            if (kapandi) return Task.CompletedTask;
            if (Durum?.Acik == true && ++baglantiSayaci == 3)
            {
                baglantiSayaci = 0;
                egitmen.Guncelle(true, kaydet);
            }

            var sureDoldu = Durum?.Bitis <= simdi && Durum.Bitis > sonOkuma;
            if (degisiyor || okunuyor || (!sureDoldu && simdi < sonOkuma.AddSeconds(15)))
                return Task.CompletedTask;
            return Yenile(simdi);
        }

        // İlk okuma ve değişiklik sonrası doğrulama, sürmekte olan yoklamanın yerini alır.
        public async Task Yenile(DateTime simdi)
        {
            sonOkuma = simdi;
            var sira = ++okumaSirasi;
            okunuyor = true;
            try
            {
                // Periyodik okumada adaptörün tünel uyarılarını her seferinde günlüğe ekleme.
                var yeni = await Task.Run(() => DestekDurumu.Olustur(ortamOlustur(null).DurumOku()));
                if (kapandi || sira != okumaSirasi) return;
                Durum = yeni;
                if (!yeni.Acik) egitmen.Guncelle(false, kaydet);
                var istek = kod.Guncelle(yeni.Acik, yeni.TunelAdresi, kodDosyasi);
                // HTTP yanıtını beklemek sonraki SSH okumasını veya kapatmayı geciktirmesin.
                if (istek.HasValue) KodIslemi = KodAl(yeni.TunelAdresi, yeni.Bitis, istek.Value);
            }
            catch (Exception hata)
            {
                if (kapandi || sira != okumaSirasi) return;
                Durum = null;
                kaydet("Destek durumu okunamadı. " + hata.Message);
            }
            finally
            {
                if (sira == okumaSirasi) okunuyor = false;
            }
            GorunumDegisti?.Invoke();
        }

        private async Task KodAl(string adres, DateTime? bitis, int sira)
        {
            string sonuc = null;
            string mesaj;
            try
            {
                sonuc = await Task.Run(() => Tunel.KodAl(aktarici(),
                    Tunel.Olustur(Environment.MachineName, adres, kimlik(), atolye?.Invoke(), bitis)));
                mesaj = GunlukSatiri.DestekKodu(sonuc);
            }
            catch (Exception hata) { mesaj = GunlukSatiri.DestekKoduYok(Tunel.Neden(hata)); }
            if (kapandi || !kod.Tamamla(sira, sonuc)) return;
            if (sonuc != null) Tunel.KoduSakla(kodDosyasi, adres, sonuc);
            kaydet(mesaj);
            GorunumDegisti?.Invoke();
        }
    }
}
