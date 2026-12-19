using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal sealed class WindowsOturumOrtami : IOturumOrtami
    {
        public string MakineAdi => Environment.MachineName;
        public string UygulamaSurumu => FileVersionInfo.GetVersionInfo(typeof(WindowsOturumOrtami).Assembly.Location).ProductVersion;
        public string LogDizini => KorumaliDizin.LogDizini;
        public DateTime Simdi() => DateTime.Now;

        public List<string> CalismaDiziniHazirla()
        {
            var hazirlik = KorumaliDizin.Hazirla();
            var isaret = Path.Combine(KorumaliDizin.Kok, AdGecisi.SshIsareti);
            AdGecisi.Ssh(() => File.Exists(isaret), () => File.WriteAllText(isaret, ""),
                new UzakDestek(new WindowsSshOrtami(hazirlik.Add), hazirlik.Add).EskiAdlariGecir);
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

        public void DosyayaEkle(string yol, string satir) => File.AppendAllText(yol, satir, Encoding.UTF8);
    }
}
