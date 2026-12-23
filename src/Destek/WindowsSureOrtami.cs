using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

#pragma warning disable CA1416 // Yalnız Windows'ta çalışan kod; net10 test projesi de derlediği için uyarı çıkar.

namespace KartOnar
{
    /// <summary>
    /// Süre kaydını, süreyi izleyen geçici hizmeti (hizmet/DestekHizmeti.cs), yedek görevleri ve kapatma kilidini
    /// okuyup yazar. Kararlar <see cref="DestekSuresi"/> içindedir. Süre kaydı hizmetle birlikte silinir ve
    /// yeniden başlatmada kaybolur.
    /// </summary>
    internal sealed class WindowsSureOrtami : ISureOrtami
    {
        private readonly string ad, kok;
        private readonly WindowsHizmeti hizmet;

        /// <param name="kok">Kapatma kilidinin bulunduğu klasör.</param>
        public WindowsSureOrtami(string ad, string kok)
        {
            this.ad = ad;
            this.kok = kok;
            hizmet = new WindowsHizmeti(ad, TimeSpan.FromMinutes(1));
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        public DateTime UtcSimdi => DateTime.UtcNow;

        public long Tik => (long)GetTickCount64();

        private string HizmetKomutu(string program, string betik) => "\"" + program + "\" " + ad + " \"" + betik + "\"";

        public bool HizmetCalisiyorMu() => hizmet.CalisiyorMu();

        public bool HizmetAyniMi(string program, string betik) => hizmet.Yol() == HizmetKomutu(program, betik);

        public void HizmetiKaldir(bool sureciBekle) => hizmet.Kaldir(sureciBekle);

        // Otomatik başlar: yeniden başlatmada bitiş kaydı kalmadığından destek hemen kapatılır.
        public void HizmetiKur(string program, string betik) =>
            hizmet.Kur(HizmetKomutu(program, betik), otomatik: true, cokunceBaslat: true);

        public void HizmetiBaslat() => hizmet.Baslat();

        public BitisKaydi KayitOku()
        {
            using (var anahtar = Registry.LocalMachine.OpenSubKey(BitisKaydi.AnahtarYolu(ad)))
                return anahtar == null ? null : BitisKaydi.Oku(anahtar.GetValue);
        }

        public void KayitYaz(BitisKaydi kayit)
        {
            using (var ana = Registry.LocalMachine.OpenSubKey(BitisKaydi.HizmetYolu(ad), true))
            {
                if (ana == null) throw new InvalidOperationException(ad + " hizmetinin kaydı bulunamadı.");
                using (var anahtar = ana.CreateSubKey(BitisKaydi.AltAnahtar, RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryOptions.Volatile))
                    kayit.Yaz((deger, veri) => anahtar.SetValue(deger, veri, RegistryValueKind.QWord));
            }
        }

        public SureGorevi GorevOku()
        {
            dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            zamanlayici.Connect();
            try
            {
                var gorev = zamanlayici.GetFolder(@"\").GetTask(WindowsSshOrtami.SureGoreviAdi);
                return new SureGorevi((string)gorev.Definition.RegistrationInfo.Description, (DateTime)gorev.NextRunTime);
            }
            catch (COMException) { return null; }
            catch (FileNotFoundException) { return null; }
        }

        public void GorevleriKaydet(string betik, DateTimeOffset bitis)
        {
            dynamic zamanlayici = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            zamanlayici.Connect();
            var klasor = zamanlayici.GetFolder(@"\");
            // 6: oluştur veya güncelle, 5: hizmet hesabı.
            klasor.RegisterTask(WindowsSshOrtami.AcilisGorevi, WindowsSshOrtami.KapanisGoreviXml(betik, null), 6, UzakDestek.Sistem, null, 5);
            klasor.RegisterTask(WindowsSshOrtami.SureGoreviAdi, WindowsSshOrtami.KapanisGoreviXml(betik, bitis), 6, UzakDestek.Sistem, null, 5);
        }

        public void KapatmayiBekle(TimeSpan sinir)
        {
            var kilit = Path.Combine(kok, KapatmaKilidi.Dosya);
            Yollar.BaglantiEngelle(kilit);
            KapatmaKilidi.Bekle(kilit, sinir);
        }
    }
}
