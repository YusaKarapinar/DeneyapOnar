using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace KartOnar
{
    internal sealed partial class WindowsOturumOrtami : IOturumOrtami
    {
        public string MakineAdi => Environment.MachineName;
        public string UygulamaSurumu => FileVersionInfo.GetVersionInfo(typeof(WindowsOturumOrtami).Assembly.Location).ProductVersion;
        public string LogDizini => KorumaliDizin.LogDizini;
        public DateTime Simdi() => DateTime.Now;

        internal static LogAktarimi LogAktarimiOlustur(Oturum oturum) =>
            new LogAktarimi(oturum, new HttpLogAktarici(oturum.SonTeshis?.Manifest?.logUrl),
                KorumaliDizin.Kok, WindowsSistem.WindowsOku, WindowsAtolye.Dosya.Oku());

        public ZamanliGunluk CalismaDiziniHazirla(Action<string> adim)
        {
            var saat = Stopwatch.StartNew();
            var hazirlik = KorumaliDizin.Hazirla();
            var klasor = saat.ElapsedMilliseconds;
            AdGecisi.Ssh(new KorumaliDizin.GecisIsareti(Path.Combine(KorumaliDizin.Kok, AdGecisi.SshIsareti), hazirlik),
                () =>
                {
                    adim?.Invoke(Oturum.SshTasiniyor);
                    return new UzakDestek(new WindowsSshOrtami(hazirlik.Add), hazirlik.Add).EskiAdlariGecir();
                }, hazirlik.Add);
            var gecis = saat.ElapsedMilliseconds - klasor;
            try { WindowsAtolye.Dosya.KimlikHazirla(); }
            catch (Exception hata) { hazirlik.Add("Kurulum kimliği hazırlanamadı: " + hata.Message); }
            Yollar.BaglantiEngelle(LogDizini);
            Directory.CreateDirectory(LogDizini);
            try { LogKuyrugu.Temizle(LogDizini); }
            catch (Exception hata) { hazirlik.Add("Eski loglar temizlenemedi: " + hata.Message); }
            hazirlik.Add(GunlukSatiri.Sure("Çalışma klasörü", $"klasör denetimi {klasor} ms", $"ad geçişi {gecis} ms",
                $"toplam {saat.ElapsedMilliseconds} ms"));
            return hazirlik;
        }

        public Profil ProfilBul(Action<string> log) => WindowsProfil.Bul(log);
        public Manifest ManifestOku() => Manifest.Oku();
        public ISistem SistemOlustur(Manifest manifest, Profil profil, bool teshis) => new WindowsSistem(manifest, profil, teshis);

        public (IKomut Komut, IOnarimOrtami Ortam) OnarimOlustur(Profil profil, Action<string> log, CancellationToken iptal) =>
            (new Komut(log, iptal, profil), new WindowsOnarimOrtami());

        public KutuphaneKontrol Kutuphaneler(Profil profil, Manifest manifest, ISistem sistem)
        {
            var araclar = OnarimOlustur(profil, _ => { }, CancellationToken.None);
            return AtolyeKutuphaneleri.Teshis(profil, manifest, sistem, araclar.Komut, araclar.Ortam);
        }
    }
}
