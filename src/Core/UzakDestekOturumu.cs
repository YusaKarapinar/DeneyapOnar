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
        private readonly EgitmenBaglantisi egitmen;
        private readonly TunelKoduDurumu kod = new TunelKoduDurumu();
        private int okumaSirasi;
        private bool kapandi;

        public UzakDestekOturumu(Func<Action<string>, ISshOrtami> ortamOlustur, Action<string> kaydet,
            Func<TcpConnectionInformation[]> baglantilar,
            Func<ILogAktarici> aktarici, Func<string> kimlik, string kodDosyasi)
        {
            this.ortamOlustur = ortamOlustur;
            this.kaydet = kaydet;
            this.aktarici = aktarici;
            this.kimlik = kimlik;
            this.kodDosyasi = kodDosyasi;
            egitmen = new EgitmenBaglantisi(baglantilar);
        }

        public DestekDurumu Durum { get; private set; }
        public bool Okunuyor { get; private set; }
        public bool EgitmenBagli => egitmen.Bagli;
        public bool KodVar(string adres) => kod.KodVar(adres);
        public string KodMetni(string adres) => kod.Metin(adres);
        public event Action KodDegisti;
        public Task KodIslemi { get; private set; } = Task.CompletedTask;

        public void Dispose() => kapandi = true;

        public bool Degistir(bool baslat)
        {
            var islem = new UzakDestek(ortamOlustur(kaydet), kaydet);
            if (baslat) islem.Ac(); else islem.Kapat();
            kaydet(GunlukSatiri.DestekBitti(baslat));
            return islem.YenidenBaslat;
        }

        public void BaglantiyiYokla()
        {
            if (Durum?.Acik == true) egitmen.Guncelle(true, kaydet);
        }

        public async Task Yenile()
        {
            var sira = ++okumaSirasi;
            Okunuyor = true;
            try
            {
                // Periyodik okumada adaptörün tünel uyarılarını her seferinde günlüğe ekleme.
                var yeni = await Task.Run(() => DestekDurumu.Olustur(ortamOlustur(null).DurumOku()));
                if (kapandi || sira != okumaSirasi) return;
                Durum = yeni;
                if (!yeni.Acik) egitmen.Guncelle(false, kaydet);
                var istek = kod.Guncelle(yeni.Acik, yeni.TunelAdresi, kodDosyasi);
                // HTTP yanıtını beklemek sonraki SSH okumasını veya kapatmayı geciktirmesin.
                if (istek.HasValue) KodIslemi = KodAl(yeni.TunelAdresi, istek.Value);
            }
            catch (Exception hata)
            {
                if (kapandi || sira != okumaSirasi) return;
                Durum = null;
                kaydet("Destek durumu okunamadı. " + hata.Message);
            }
            finally
            {
                if (sira == okumaSirasi) Okunuyor = false;
            }
        }

        private async Task KodAl(string adres, int sira)
        {
            string sonuc = null;
            string mesaj;
            try
            {
                sonuc = await Task.Run(() => Tunel.KodAl(aktarici(),
                    Tunel.Olustur(Environment.MachineName, adres, kimlik())));
                mesaj = GunlukSatiri.DestekKodu(sonuc);
            }
            catch (Exception hata) { mesaj = GunlukSatiri.DestekKoduYok(Tunel.Neden(hata)); }
            if (kapandi || !kod.Tamamla(sira, sonuc)) return;
            if (sonuc != null) Tunel.KoduSakla(kodDosyasi, adres, sonuc);
            kaydet(mesaj);
            KodDegisti?.Invoke();
        }
    }
}
