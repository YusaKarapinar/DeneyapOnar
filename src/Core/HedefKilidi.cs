using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KartOnar
{
    /// <summary>
    /// Öğrencinin yazabildiği yerde yükseltilmiş dosya işlemi. Üst dizinler Dispose'a kadar kilitlenir, taşınamaz ve silinemez.
    /// Kilit, boş dizinin yalnız FILE_WRITE_ATTRIBUTES ile açılıp bağlantıya çevrilmesini önlemez. Bu yüzden açılan
    /// dosyanın gerçek yeri tanıtıcısından denetlenir, yazma ve silme de aynı tanıtıcıyla yapılır.
    /// </summary>
    internal sealed class HedefKilidi : IDisposable
    {
        private const uint Oku = 0x80000000, Yaz = 0x40000000, SilmeErisimi = 0x00010000, OznitelikYaz = 0x00000100;
        private readonly Stack<SafeFileHandle> kilitler = new Stack<SafeFileHandle>();
        private readonly string yol;
        private readonly string gercekDizin;

        internal HedefKilidi(string dosya)
        {
            yol = YedekIslemi.UzunYol(dosya);
            try
            {
                YedekIslemi.AtalariKilitle(yol, kilitler);
                kilitler.Push(YedekIslemi.Kilitle(Path.GetDirectoryName(yol)));
                if (!Windows) return;
                // Tanıtıcı, dizin sonradan bağlantıya çevrilse de dizinin kendisini gösterir. Kilitler alınırken araya
                // giren bir bağlantı, bir dizinin gerçek yerini kilitli üst dizinin dışına çıkarır.
                var gercek = kilitler.Select(GercekYol).ToArray();
                for (int i = 1; i < gercek.Length; i++)
                    // İlk iki kilit aynı dizindir.
                    if (!Ayni(i == 1 ? gercek[0] : Ust(gercek[i - 1]), gercek[i])) throw YerDegisti();
                gercekDizin = gercek[0];
            }
            catch { Dispose(); throw; }
        }

        private static bool Windows => Path.DirectorySeparatorChar == '\\';
        private static bool Ayni(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        private static string Ust(string ad) => ad.Substring(0, ad.LastIndexOf('\\'));
        private InvalidDataException YerDegisti() => new InvalidDataException("Bağlantılı yol reddedildi: " + yol);

        /// <summary>
        /// Hedef önceden varsa, bağlantı olsa bile, hata verir. İçerik yer denetlenmeden yazılmaz ve SHA256 yazılan
        /// tanıtıcıdan okunur. Hatada oluşturulan dosya silinir.
        /// </summary>
        internal void Kopyala(string kaynak, string sha, Action<string> oncesinde = null, Action acilinca = null)
        {
            oncesinde?.Invoke(yol);
            using (var oku = File.OpenRead(kaynak)) Kopyala(oku, sha, acilinca);
        }

        private void Kopyala(Stream oku, string sha, Action acilinca)
        {
            using (var yaz = Ac(FileMode.CreateNew, Oku | Yaz | SilmeErisimi, FileAccess.ReadWrite, FileShare.None))
            {
                try
                {
                    acilinca?.Invoke();
                    YeriDogrula(yaz);
                    oku.CopyTo(yaz);
                    yaz.Flush(true);
                    if (sha == null) return;
                    yaz.Position = 0;
                    PaketDeposu.Dogrula(yaz, yol, sha);
                }
                catch
                {
                    Sil(yaz);
                    throw;
                }
            }
        }

        /// <summary>
        /// Dosyayı kopyalayıp özgününü tanıtıcısından siler. Yoldan taşıma, araya giren bağlantının hedefindeki
        /// dosyayı alabilir veya oraya yazabilirdi.
        /// </summary>
        internal static void Tasi(string kaynak, string hedef)
        {
            using (var k = new HedefKilidi(kaynak))
            using (var h = new HedefKilidi(hedef))
            using (var oku = k.Ac(FileMode.Open, Oku | SilmeErisimi | OznitelikYaz, FileAccess.Read, FileShare.Read))
            {
                k.YeriDogrula(oku);
                h.Kopyala(oku, null, null);
                // Salt okunur dosya silinemez. Sıfır bırakılan zamanlar değişmez.
                var normal = new long[] { 0, 0, 0, 0, (long)FileAttributes.Normal };
                if (Windows && !SetFileInformationByHandle(oku.SafeFileHandle, 0, normal, 40)) throw k.Hata();
                k.Sil(oku);
            }
        }

        private FileStream Ac(FileMode kip, uint erisim, FileAccess akimErisimi, FileShare paylasim)
        {
            if (!Windows) return new FileStream(yol, kip, akimErisimi, paylasim);
            // OPEN_REPARSE_POINT, dosya adındaki bağlantının izlenmesini önler.
            var dosya = YedekIslemi.CreateFile(yol, erisim, paylasim, IntPtr.Zero, kip, 0x00200080, IntPtr.Zero);
            if (!dosya.IsInvalid) return new FileStream(dosya, akimErisimi);
            var hata = Hata();
            dosya.Dispose();
            throw hata;
        }

        private void YeriDogrula(FileStream dosya)
        {
            if (Windows && !Ayni(Ust(GercekYol(dosya.SafeFileHandle)), gercekDizin)) throw YerDegisti();
            Yollar.BaglantiEngelle(yol);
        }

        private void Sil(FileStream dosya)
        {
            // Tanıtıcıdan silme yalnız Windows'ta var. Diğer sistemler yalnız test içindir.
            if (!Windows) { File.Delete(yol); return; }
            byte sil = 1;
            if (!SetFileInformationByHandle(dosya.SafeFileHandle, 4, ref sil, 1)) throw Hata();
        }

        private IOException Hata()
        {
            var hata = new Win32Exception(Marshal.GetLastWin32Error());
            return new IOException(yol + " • " + hata.Message, hata);
        }

        // Aygıt adlı (VOLUME_NAME_NT) ve uzun adlı biçim: kısa ad, önek ve sürücü harfi farkı kalmaz.
        private string GercekYol(SafeFileHandle tanitici)
        {
            var ad = new StringBuilder(32768);
            var uzunluk = GetFinalPathNameByHandle(tanitici, ad, (uint)ad.Capacity, 2);
            if (uzunluk == 0 || uzunluk >= ad.Capacity) throw Hata();
            return ad.ToString();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle dosya, StringBuilder ad, uint boyut, uint bayraklar);

        // FileDispositionInfo (4): tek baytlık BOOLEAN.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle dosya, int sinif, ref byte bilgi, uint boyut);

        // FileBasicInfo (0): dört zaman, öznitelik ve dolgu.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle dosya, int sinif, long[] bilgi, uint boyut);

        public void Dispose()
        {
            while (kilitler.Count > 0) kilitler.Pop()?.Dispose();
        }
    }
}
