using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace KartOnar
{
    /// <summary>
    /// Tek bir Windows hizmetini PowerShell başlatmadan, hizmet yöneticisi (SCM) üzerinden yönetir.
    /// Bekleme ve bağımlı hizmet kuralları Start-Service, Stop-Service ve Restart-Service ile aynıdır.
    /// </summary>
    internal sealed class WindowsHizmeti
    {
        private const uint YoneticiBaglan = 0x1, HizmetOlustur = 0x2, Silme = 0x10000;
        private const uint AyarOku = 0x1, AyarDegistir = 0x2, DurumOku = 0x4, BagimliOku = 0x8, Baslatma = 0x10, Durdurma = 0x20;
        private const uint Durdu = 1, Basliyor = 2, Duruyor = 3, Calisiyor = 4;
        private const uint Degismez = 0xFFFFFFFF, OtomatikBaslat = 2, ElleBaslat = 3;
        private const uint AyriSurec = 0x10, OlagandisiHata = 1, HataEylemleri = 2, YenidenBaslatEylemi = 1;
        private const int HizmetYok = 1060, ZatenCalisiyor = 1056, ZatenDurdu = 1062, Siliniyor = 1072;
        private const int KucukTampon = 122, DahaFazlaVeri = 234;
        private static readonly TimeSpan BagimliSiniri = TimeSpan.FromSeconds(30);

        private readonly string ad;
        private readonly TimeSpan sinir;

        public WindowsHizmeti(string ad, TimeSpan sinir)
        {
            this.ad = ad;
            this.sinir = sinir;
        }

        /// <summary>"sc.exe qc" ile aynı çağrıları yapar ve aynı Windows kodunu döndürür. Hizmet varsa 0, yoksa 1060.</summary>
        public int SorguKodu() => AyarOkuma(out _);

        public string Yol()
        {
            var kod = AyarOkuma(out var yol);
            if (kod != 0) throw Hata("yolu okunamadı", kod);
            return yol;
        }

        public bool CalisiyorMu()
        {
            using (var hizmet = Ac(DurumOku, out var kod))
            {
                if (kod == HizmetYok) return false;
                if (kod != 0) throw Hata("açılamadı", kod);
                return Oku(hizmet).Durum == Calisiyor;
            }
        }

        /// <summary>LocalSystem hesabıyla çalışan hizmeti kaydeder. Aynı adlı silinen hizmet kaybolana kadar bekler.</summary>
        /// <param name="komut">Tırnaklı exe yolu ve argümanlar.</param>
        /// <param name="cokunceBaslat">Süreç durduruldu bildirmeden ölürse hizmet yöneticisi beş saniye sonra yeniden başlatır.</param>
        public void Kur(string komut, bool otomatik, bool cokunceBaslat)
        {
            var saat = Stopwatch.StartNew();
            using (var yonetici = OpenSCManager(null, null, YoneticiBaglan | HizmetOlustur))
            {
                if (yonetici.IsInvalid) throw Hata("kurulamadı", Marshal.GetLastWin32Error());
                while (true)
                {
                    // Yeniden başlatma eylemi için Baslatma yetkisi de gerekir.
                    using (var hizmet = CreateService(yonetici, ad, ad, AyarDegistir | Baslatma, AyriSurec,
                        otomatik ? OtomatikBaslat : ElleBaslat, OlagandisiHata, komut, null, IntPtr.Zero, null, null, null))
                    {
                        var kod = hizmet.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                        if (kod == 0)
                        {
                            if (cokunceBaslat) CokunceBaslat(hizmet);
                            return;
                        }
                        // Buradaki 1072 OpenSSH kurulumuyla ilgili değildir; Hata() iletisi kullanılmaz.
                        if (kod != Siliniyor || saat.Elapsed.TotalSeconds >= 10)
                            throw new InvalidOperationException(ad + " hizmeti kurulamadı. " +
                                new Win32Exception(kod).Message + " (kod " + kod + ")" + (kod == Siliniyor
                                    ? " Hizmetler veya Görev Yöneticisi penceresi açıksa kapatıp yeniden deneyin." : ""),
                                new Win32Exception(kod));
                    }
                    Thread.Sleep(100);
                }
            }
        }

        private void CokunceBaslat(HizmetTutamaci hizmet)
        {
            var eylem = Marshal.AllocHGlobal(8);
            try
            {
                Marshal.WriteInt32(eylem, (int)YenidenBaslatEylemi);
                Marshal.WriteInt32(eylem, 4, 5000);
                var eylemler = new HataEylemi { SifirlamaSuresi = 86400, Adet = 1, Eylemler = eylem };
                if (!ChangeServiceConfig2(hizmet, HataEylemleri, ref eylemler))
                    throw Hata("yeniden başlatma ayarı yazılamadı", Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(eylem); }
        }

        /// <summary>Hizmeti durdurup siler. Yoksa bir şey yapmaz.</summary>
        /// <param name="sureciBekle">Durdu bildiren hizmetin süreci sürüyorsa çıkmasını da bekler.</param>
        public void Kaldir(bool sureciBekle = false)
        {
            using (var hizmet = Ac(DurumOku | Durdurma | Silme, out var kod))
            {
                if (kod == HizmetYok) return;
                if (kod != 0) throw Hata("açılamadı", kod);
                using (var surec = sureciBekle ? Surec(hizmet) : null)
                {
                    if (Oku(hizmet).Durum != Durdu) DurdurVeBekle(hizmet);
                    if (!DeleteService(hizmet))
                    {
                        kod = Marshal.GetLastWin32Error();
                        if (kod != Siliniyor) throw Hata("kaldırılamadı", kod);
                    }
                    if (surec != null && !surec.WaitForExit((int)sinir.TotalMilliseconds))
                        throw new TimeoutException(ad + " hizmetinin süreci " + KomutPolitikasi.SureMetni(sinir) +
                            " içinde bitmedi. Biraz sonra yeniden deneyin.");
                }
            }
        }

        // Durmuş hizmetin süreç kimliği 0'dır.
        private Process Surec(HizmetTutamaci hizmet)
        {
            if (!QueryServiceStatusEx(hizmet, 0, out var durum, (uint)Marshal.SizeOf<HizmetSureci>(), out _))
                throw Hata("süreci okunamadı", Marshal.GetLastWin32Error());
            if (durum.SurecNo == 0) return null;
            try { return Process.GetProcessById((int)durum.SurecNo); }
            catch (ArgumentException) { return null; }
        }

        /// <summary>Çalışmıyorsa veya yoksa bir şey yapmaz. Bağımlı hizmetleri de durdurur (Stop-Service -Force).</summary>
        public void Durdur()
        {
            using (var hizmet = Ac(DurumOku | Durdurma | BagimliOku, out var kod))
            {
                if (kod == HizmetYok) return;
                if (kod != 0) throw Hata("açılamadı", kod);
                if (Oku(hizmet).Durum != Calisiyor) return;
                foreach (var bagimli in CalisanBagimlilar(hizmet)) BagimliyiDurdur(bagimli);
                DurdurVeBekle(hizmet);
            }
        }

        /// <summary>Çalışmıyorsa başlatır ve çalışmasını bekler.</summary>
        public void Baslat()
        {
            using (var hizmet = Ac(DurumOku | Baslatma))
                if (Oku(hizmet).Durum != Calisiyor)
                    BaslatVeBekle(hizmet);
        }

        /// <summary>
        /// Başlangıç türünü Manual yapar ve hizmeti yeniden başlatır; duruyorsa yalnız başlatır.
        /// Çalışan bağımlı hizmet varsa -Force olmayan Restart-Service gibi hata verir.
        /// </summary>
        public void ElleBaslatYapVeYenidenBaslat()
        {
            using (var hizmet = Ac(DurumOku | AyarDegistir | Baslatma | Durdurma | BagimliOku))
            {
                if (!ChangeServiceConfig(hizmet, Degismez, ElleBaslat, Degismez, null, null, IntPtr.Zero, null, null, null, null))
                    throw Hata("başlangıç türü değiştirilemedi", Marshal.GetLastWin32Error());
                var bagimlilar = CalisanBagimlilar(hizmet);
                if (bagimlilar.Count > 0)
                    throw new InvalidOperationException(ad + " hizmeti durdurulamadı. Çalışan bağımlı hizmet var: " +
                        string.Join(", ", bagimlilar));
                DurdurVeBekle(hizmet);
                BaslatVeBekle(hizmet);
            }
        }

        private void BagimliyiDurdur(string bagimli)
        {
            var diger = new WindowsHizmeti(bagimli, BagimliSiniri);
            using (var hizmet = diger.Ac(DurumOku | Durdurma | BagimliOku))
            {
                foreach (var alt in diger.CalisanBagimlilar(hizmet)) diger.BagimliyiDurdur(alt);
                diger.DurdurVeBekle(hizmet);
            }
        }

        private void DurdurVeBekle(HizmetTutamaci hizmet)
        {
            if (!ControlService(hizmet, 1, out _))
            {
                var kod = Marshal.GetLastWin32Error();
                if (kod != ZatenDurdu) throw Hata("durdurulamadı", kod);
            }
            Bekle(hizmet, Durdu, Duruyor, "durdurulamadı");
        }

        private void BaslatVeBekle(HizmetTutamaci hizmet)
        {
            if (!StartService(hizmet, 0, IntPtr.Zero))
            {
                var kod = Marshal.GetLastWin32Error();
                if (kod != ZatenCalisiyor) throw Hata("başlatılamadı", kod);
            }
            Bekle(hizmet, Calisiyor, Basliyor, "başlatılamadı");
        }

        // Ara durum sürdükçe beklenir. Hizmet iki saniye sonra ne hedefte ne ara durumdaysa işlem başarısızdır.
        private void Bekle(HizmetTutamaci hizmet, uint hedef, uint araDurum, string islem)
        {
            var saat = Stopwatch.StartNew();
            while (true)
            {
                var durum = Oku(hizmet);
                if (durum.Durum == hedef) return;
                if (durum.Durum != araDurum && saat.Elapsed.TotalSeconds >= 2)
                    throw durum.CikisKodu != 0 ? Hata(islem, (int)durum.CikisKodu)
                        : new InvalidOperationException(ad + " hizmeti " + islem + ". Hizmet durumu " + durum.Durum + ".");
                if (saat.Elapsed >= sinir)
                    throw new TimeoutException(ad + " hizmeti " + islem + ". " + KomutPolitikasi.SureMetni(sinir) + " içinde tamamlanmadı.");
                Thread.Sleep(100);
            }
        }

        private HizmetDurumu Oku(HizmetTutamaci hizmet)
        {
            if (!QueryServiceStatus(hizmet, out var durum)) throw Hata("durumu okunamadı", Marshal.GetLastWin32Error());
            return durum;
        }

        // Duran hizmetler dışındakiler, durdurulmaları gereken sırayla gelir.
        private List<string> CalisanBagimlilar(HizmetTutamaci hizmet)
        {
            uint boyut = 0;
            while (true)
            {
                var tampon = Marshal.AllocHGlobal((int)boyut);
                try
                {
                    if (EnumDependentServices(hizmet, 1, tampon, boyut, out var gereken, out var adet))
                    {
                        var adlar = new List<string>();
                        for (int i = 0; i < adet; i++)
                            adlar.Add(Marshal.PtrToStructure<BagimliHizmet>(
                                IntPtr.Add(tampon, i * Marshal.SizeOf<BagimliHizmet>())).Ad);
                        return adlar;
                    }
                    var kod = Marshal.GetLastWin32Error();
                    if (kod != DahaFazlaVeri || gereken <= boyut) throw Hata("bağımlı hizmetleri okunamadı", kod);
                    boyut = gereken;
                }
                finally { Marshal.FreeHGlobal(tampon); }
            }
        }

        private int AyarOkuma(out string yol)
        {
            yol = null;
            using (var hizmet = Ac(AyarOku, out var kod))
            {
                if (kod != 0) return kod;
                uint boyut = 0;
                while (true)
                {
                    var tampon = Marshal.AllocHGlobal((int)boyut);
                    try
                    {
                        if (QueryServiceConfig(hizmet, tampon, boyut, out var gereken))
                        {
                            yol = Marshal.PtrToStructure<HizmetAyari>(tampon).Yol;
                            return 0;
                        }
                        kod = Marshal.GetLastWin32Error();
                        if (kod != KucukTampon || gereken <= boyut) return kod;
                        boyut = gereken;
                    }
                    finally { Marshal.FreeHGlobal(tampon); }
                }
            }
        }

        private HizmetTutamaci Ac(uint yetki)
        {
            var hizmet = Ac(yetki, out var kod);
            if (kod == 0) return hizmet;
            hizmet.Dispose();
            throw Hata("açılamadı", kod);
        }

        private HizmetTutamaci Ac(uint yetki, out int kod)
        {
            using (var yonetici = OpenSCManager(null, null, YoneticiBaglan))
            {
                kod = yonetici.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                if (kod != 0) return new HizmetTutamaci();
                var hizmet = OpenService(yonetici, ad, yetki);
                kod = hizmet.IsInvalid ? Marshal.GetLastWin32Error() : 0;
                return hizmet;
            }
        }

        // 1072, PowerShell yolundaki gibi yeniden başlatma iletisine döner.
        private InvalidOperationException Hata(string islem, int kod)
        {
            var neden = new Win32Exception(kod);
            return kod == Siliniyor
                ? new InvalidOperationException(UzakDestek.BekleyenKurulum, neden)
                : new InvalidOperationException(ad + " hizmeti " + islem + ". " + neden.Message + " (kod " + kod + ")", neden);
        }

        private sealed class HizmetTutamaci : SafeHandleZeroOrMinusOneIsInvalid
        {
            public HizmetTutamaci() : base(true) { }
            protected override bool ReleaseHandle() => CloseServiceHandle(handle);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HizmetDurumu
        {
            public uint Tur, Durum, Denetimler, CikisKodu, OzelKod, Asama, Ipucu;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HizmetSureci
        {
            public HizmetDurumu Durum;
            public uint SurecNo, Bayraklar;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BagimliHizmet
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Ad;
            [MarshalAs(UnmanagedType.LPWStr)] public string GorunenAd;
            public HizmetDurumu Durum;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct HizmetAyari
        {
            public uint Tur, Baslangic, HataDenetimi;
            [MarshalAs(UnmanagedType.LPWStr)] public string Yol;
            public IntPtr Grup;
            public uint Etiket;
            public IntPtr Bagimliliklar, Hesap, GorunenAd;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HataEylemi
        {
            public uint SifirlamaSuresi;
            public IntPtr Ileti, Komut;
            public uint Adet;
            public IntPtr Eylemler;
        }

        [DllImport("advapi32.dll", EntryPoint = "CreateServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern HizmetTutamaci CreateService(HizmetTutamaci yonetici, string ad, string gorunenAd, uint yetki,
            uint tur, uint baslangic, uint hataDenetimi, string yol, string grup, IntPtr etiket, string bagimliliklar,
            string hesap, string parola);

        [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfig2W", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ChangeServiceConfig2(HizmetTutamaci hizmet, uint tur, ref HataEylemi bilgi);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DeleteService(HizmetTutamaci hizmet);

        [DllImport("advapi32.dll", EntryPoint = "OpenSCManagerW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern HizmetTutamaci OpenSCManager(string makine, string veritabani, uint yetki);

        [DllImport("advapi32.dll", EntryPoint = "OpenServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern HizmetTutamaci OpenService(HizmetTutamaci yonetici, string ad, uint yetki);

        [DllImport("advapi32.dll")]
        private static extern bool CloseServiceHandle(IntPtr tutamac);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatus(HizmetTutamaci hizmet, out HizmetDurumu durum);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool QueryServiceStatusEx(HizmetTutamaci hizmet, uint duzey, out HizmetSureci durum, uint boyut,
            out uint gereken);

        [DllImport("advapi32.dll", EntryPoint = "QueryServiceConfigW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryServiceConfig(HizmetTutamaci hizmet, IntPtr tampon, uint boyut, out uint gereken);

        [DllImport("advapi32.dll", EntryPoint = "EnumDependentServicesW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool EnumDependentServices(HizmetTutamaci hizmet, uint durum, IntPtr tampon, uint boyut,
            out uint gereken, out uint adet);

        [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfigW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ChangeServiceConfig(HizmetTutamaci hizmet, uint tur, uint baslangic, uint hataDenetimi,
            string yol, string grup, IntPtr etiket, string bagimliliklar, string hesap, string parola, string gorunenAd);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool ControlService(HizmetTutamaci hizmet, uint denetim, out HizmetDurumu durum);

        [DllImport("advapi32.dll", EntryPoint = "StartServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool StartService(HizmetTutamaci hizmet, uint adet, IntPtr argumanlar);
    }
}
