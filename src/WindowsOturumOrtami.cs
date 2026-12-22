using System;
using System.Collections.Generic;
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
                KorumaliDizin.Kok, WindowsSistem.WindowsOku);

        public List<string> CalismaDiziniHazirla(Action<string> adim)
        {
            var hazirlik = KorumaliDizin.Hazirla();
            AdGecisi.Ssh(new KorumaliDizin.GecisIsareti(Path.Combine(KorumaliDizin.Kok, AdGecisi.SshIsareti), hazirlik),
                () =>
                {
                    adim?.Invoke(Oturum.SshTasiniyor);
                    return new UzakDestek(new WindowsSshOrtami(hazirlik.Add), hazirlik.Add).EskiAdlariGecir();
                }, hazirlik.Add);
            Yollar.BaglantiEngelle(LogDizini);
            Directory.CreateDirectory(LogDizini);
            try { LogKuyrugu.Temizle(LogDizini); }
            catch (Exception hata) { hazirlik.Add("Eski loglar temizlenemedi: " + hata.Message); }
            return hazirlik;
        }

        public Profil ProfilBul(Action<string> log) => WindowsProfil.Bul(log);
        public Manifest ManifestOku() => Manifest.Oku();
        public ISistem SistemOlustur(Manifest manifest, Profil profil) => new WindowsSistem(manifest, profil);

        public (IKomut Komut, IOnarimOrtami Ortam) OnarimOlustur(Profil profil, Action<string> log, CancellationToken iptal) =>
            (new Komut(log, iptal, profil), new WindowsOnarimOrtami());

        public KutuphaneKontrol Kutuphaneler(Profil profil, Manifest manifest, ISistem sistem)
        {
            var araclar = OnarimOlustur(profil, _ => { }, CancellationToken.None);
            var arduino = new ArduinoAraclari(profil, manifest, sistem, araclar.Ortam, _ => { });
            return new AtolyeKutuphaneleri(profil, manifest, araclar.Komut, arduino, CancellationToken.None).Kontrol();
        }
    }
}
