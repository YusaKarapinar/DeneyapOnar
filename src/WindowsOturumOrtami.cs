using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace DeneyapOnar
{
    internal sealed class WindowsOturumOrtami : IOturumOrtami
    {
        public string MakineAdi => Environment.MachineName;
        public string UygulamaSurumu => FileVersionInfo.GetVersionInfo(typeof(WindowsOturumOrtami).Assembly.Location).ProductVersion;
        public string LogDizini => Path.Combine(KorumaliDizin.Kok, "logs");
        public DateTime Simdi() => DateTime.Now;

        public List<string> CalismaDiziniHazirla()
        {
            var hazirlik = KorumaliDizin.Hazirla();
            Yollar.BaglantiEngelle(LogDizini);
            Directory.CreateDirectory(LogDizini);
            return hazirlik;
        }

        public Profil ProfilBul(Action<string> log) => WindowsProfil.Bul(log);
        public Manifest ManifestOku() => Manifest.Oku();
        public ISistem SistemOlustur(Manifest manifest, Profil profil) => new WindowsSistem(manifest, profil);

        public (IOnarim Islem, Func<bool> YenidenBaslat) OnarimOlustur(
            Profil profil, Manifest manifest, Func<string, bool> sor,
            Action<string> log, CancellationToken iptal, bool etkilesimli)
        {
            var onarim = new WindowsOnarim(profil, manifest, sor, log, iptal, etkilesimli);
            return (onarim, () => onarim.YenidenBaslat);
        }

        public void DosyayaEkle(string yol, string satir) => File.AppendAllText(yol, satir, Encoding.UTF8);
    }
}
