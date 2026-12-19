using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace DeneyapOnar
{
    internal static class PortSahibi
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint QueryDosDevice(string ad, StringBuilder sonuc, int boyut);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string ad, uint erisim,
            uint paylasim, IntPtr guvenlik, uint ac, uint bayraklar, IntPtr sablon);
        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(int sinif, IntPtr veri, int boyut, out int gerekli);
        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint erisim, bool devral, int pid);
        [DllImport("kernel32.dll")]
        private static extern bool DuplicateHandle(IntPtr kaynak, IntPtr tutamac, IntPtr hedef,
            out IntPtr kopya, uint erisim, bool devral, uint secenek);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr tutamac);
        [DllImport("kernel32.dll")]
        private static extern uint GetFileType(IntPtr dosya);
        [DllImport("ntdll.dll")]
        private static extern int NtQueryObject(IntPtr nesne, int tur, IntPtr veri, int boyut, out int gerekli);

        // SystemExtendedHandleInformation. Yalnız karakter aygıtlarının adlarını karşılaştır.
        public static HashSet<int> Bul(string port)
        {
            var sorgu = Task.Run(() => Yokla(port));
            if (Task.WaitAny(new Task[] { sorgu }, 2500) < 0)
                throw new TimeoutException(port + " sorgusu zaman aşımına uğradı.");
            return sorgu.GetAwaiter().GetResult();
        }

        private static HashSet<int> Yokla(string port)
        {
            using (var seri = CreateFile(@"\\.\" + port, 0xC0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (!seri.IsInvalid) return new HashSet<int>();
                int hata = Marshal.GetLastWin32Error();
                if (hata != 5) throw new System.ComponentModel.Win32Exception(hata);
            }
            using (var ornek = CreateFile("NUL", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (ornek.IsInvalid) throw new InvalidOperationException("Dosya türü belirlenemedi.");
                var sonuc = Tara(port, ornek);
                if (sonuc.Count == 0) throw new InvalidOperationException(port + " erişimi reddedildi, sahibi belirlenemedi.");
                return sonuc;
            }
        }

        private static HashSet<int> Tara(string port, Microsoft.Win32.SafeHandles.SafeFileHandle ornek)
        {
            var ad = new StringBuilder(1024);
            if (QueryDosDevice(port, ad, ad.Capacity) == 0)
                throw new InvalidOperationException(port + " aygıt adı okunamadı.");
            var hedef = ad.ToString();
            var sonuc = new HashSet<int>();
            int boyut = 1024 * 1024;
            var tablo = IntPtr.Zero;
            var bilgi = Marshal.AllocHGlobal(4096);
            try
            {
                while (true)
                {
                    tablo = Marshal.AllocHGlobal(boyut);
                    int durum = NtQuerySystemInformation(64, tablo, boyut, out var gereken);
                    if (durum == 0) break;
                    if (durum != unchecked((int)0xC0000004) || gereken > 128 * 1024 * 1024)
                        throw new InvalidOperationException("Port sahipleri okunamadı: " + durum);
                    Marshal.FreeHGlobal(tablo);
                    tablo = IntPtr.Zero;
                    boyut = gereken + 1024 * 1024;
                }
                int n = IntPtr.Size;
                int adet = Marshal.ReadIntPtr(tablo).ToInt32();
                int onceki = -1;
                IntPtr surec = IntPtr.Zero;
                using (var ben = Process.GetCurrentProcess())
                    try
                    {
                        short dosyaTuru = 0;
                        for (int i = 0; i < adet; i++)
                        {
                            var satir = IntPtr.Add(tablo, 2 * n + i * (3 * n + 16));
                            if (Marshal.ReadIntPtr(satir, n).ToInt32() == ben.Id &&
                                Marshal.ReadIntPtr(satir, 2 * n) == ornek.DangerousGetHandle())
                            {
                                dosyaTuru = Marshal.ReadInt16(satir, 3 * n + 6);
                                break;
                            }
                        }
                        if (dosyaTuru == 0) throw new InvalidOperationException("Dosya türü bulunamadı.");
                        for (int i = 0; i < adet; i++)
                        {
                            var satir = IntPtr.Add(tablo, 2 * n + i * (3 * n + 16));
                            if (Marshal.ReadInt16(satir, 3 * n + 6) != dosyaTuru) continue;
                            int pid = Marshal.ReadIntPtr(satir, n).ToInt32();
                            if (pid <= 4 || pid == ben.Id || sonuc.Contains(pid)) continue;
                            if (pid != onceki)
                            {
                                if (surec != IntPtr.Zero) CloseHandle(surec);
                                surec = OpenProcess(0x40, false, pid);
                                onceki = pid;
                            }
                            if (surec == IntPtr.Zero || !DuplicateHandle(surec, Marshal.ReadIntPtr(satir, 2 * n),
                                ben.Handle, out var kopya, 0, false, 0)) continue;
                            try
                            {
                                if (GetFileType(kopya) != 2 || NtQueryObject(kopya, 1, bilgi, 4096, out _) != 0) continue;
                                int uzunluk = Marshal.ReadInt16(bilgi);
                                var tampon = Marshal.ReadIntPtr(bilgi, n);
                                if (tampon == IntPtr.Zero || uzunluk <= 0 || uzunluk > 4096) continue;
                                var isim = Marshal.PtrToStringUni(tampon, uzunluk / 2);
                                if (string.Equals(isim, hedef, StringComparison.OrdinalIgnoreCase)) sonuc.Add(pid);
                            }
                            finally { CloseHandle(kopya); }
                        }
                    }
                    finally { if (surec != IntPtr.Zero) CloseHandle(surec); }
                return sonuc;
            }
            finally { Marshal.FreeHGlobal(tablo); Marshal.FreeHGlobal(bilgi); }
        }
    }
}
