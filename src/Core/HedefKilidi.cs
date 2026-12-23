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
        private const uint OkumaErisimi = 0x80000000, Yaz = 0x40000000, SilmeErisimi = 0x00010000, OznitelikYaz = 0x00000100;
        private const uint KapanincaSil = 0x04000000;
        private readonly Stack<SafeFileHandle> kilitler = new Stack<SafeFileHandle>();
        private readonly string yol;
        private readonly string gercekDizin;
        private SafeFileHandle tutucu;

        internal HedefKilidi(string dosya) : this(dosya, FileShare.Read) { }

        private HedefKilidi(string dosya, FileShare paylasim)
        {
            yol = YedekIslemi.UzunYol(dosya);
            try
            {
                YedekIslemi.AtalariKilitle(yol, kilitler);
                kilitler.Push(YedekIslemi.Kilitle(Path.GetDirectoryName(yol), paylasim));
                if (!Windows) return;
                // Tanıtıcı, dizin sonradan bağlantıya çevrilse de dizinin kendisini gösterir. Kilitler alınırken araya
                // giren bir bağlantı, bir dizinin gerçek yerini kilitli üst dizinin dışına çıkarır.
                var gercek = kilitler.Select(k => GercekYol(k, yol)).ToArray();
                for (int i = 1; i < gercek.Length; i++)
                    // İlk iki kilit aynı dizindir.
                    if (!Ayni(i == 1 ? gercek[0] : Ust(gercek[i - 1]), gercek[i])) throw YerDegisti();
                gercekDizin = gercek[0];
            }
            catch { Dispose(); throw; }
        }

        /// <summary>
        /// Dizinin yolunu Dispose'a kadar sabitler; içine yoldan dizin taşınabilir. Yalnız boş dizin bağlantıya
        /// çevrilebildiği için dizinde açık bir geçici dosya tutulur. Dosya kapanınca kendiliğinden silinir.
        /// </summary>
        internal static HedefKilidi Sabitle(string dizin)
        {
            // Yeniden adlandırma dizini yazmak için açar; salt okuma paylaşımı bunu engellerdi.
            var kilit = new HedefKilidi(Path.Combine(dizin, ".kilit-" + Guid.NewGuid().ToString("N")), FileShare.ReadWrite);
            try
            {
                if (!Windows) return kilit;
                kilit.tutucu = kilit.TaniticiAc(FileMode.CreateNew, Yaz | SilmeErisimi, FileShare.None, KapanincaSil);
                kilit.YeriDogrula(kilit.tutucu);
                return kilit;
            }
            catch { kilit.Dispose(); throw; }
        }

        /// <summary>Dizinin tanıtıcıdan okunan gerçek yeri. Windows dışında null.</summary>
        internal string GercekDizin => gercekDizin;

        /// <summary>Tanıtıcının gösterdiği öğe verilen gerçek dizinde değilse hata verir. Öğenin gerçek yerini döndürür.</summary>
        internal static string YeriDogrula(SafeFileHandle tanitici, string gercekUst, string yol)
        {
            if (!Windows) return null;
            var gercek = GercekYol(tanitici, yol);
            if (!Ayni(Ust(gercek), gercekUst)) throw new InvalidDataException("Bağlantılı yol reddedildi: " + yol);
            return gercek;
        }

        internal static string GercekYeri(SafeFileHandle tanitici, string yol) => Windows ? GercekYol(tanitici, yol) : null;

        /// <summary>Yeni dosyayı yeri doğrulandıktan sonra yazar. Dosya önceden varsa hata verir.</summary>
        internal static void MetinYaz(string dosya, string metin)
        {
            using (var kilit = new HedefKilidi(dosya))
            using (var veri = new MemoryStream(new UTF8Encoding(false).GetBytes(metin)))
                kilit.Kopyala(veri, null, null);
        }

        /// <summary>Dosyayı yeri doğrulanan tanıtıcıdan okur. Dosya bağlantıysa hata verir.</summary>
        internal static string MetinOku(string dosya) => Oku(dosya, akim =>
        {
            using (var oku = new StreamReader(akim, Encoding.UTF8)) return oku.ReadToEnd();
        });

        /// <summary>Büyük dosyayı belleğe almadan, <see cref="MetinOku"/> ile aynı denetimlerden sonra okutur.</summary>
        internal static T Oku<T>(string dosya, Func<Stream, T> islem)
        {
            // Okurken dizinde başka dosyaların yazılmasına ve taşınmasına engel olunmaz.
            using (var kilit = new HedefKilidi(dosya, FileShare.ReadWrite))
            {
                if (!File.Exists(kilit.yol)) throw new FileNotFoundException("Dosya bulunamadı: " + dosya, dosya);
                using (var akim = kilit.Ac(FileMode.Open, OkumaErisimi, FileAccess.Read, FileShare.Read))
                {
                    kilit.YeriDogrula(akim);
                    kilit.TekAdDogrula(akim);
                    return islem(akim);
                }
            }
        }

        /// <summary>Dosyayı yeri doğrulanan tanıtıcıdan siler. Dosya yoksa bir şey yapmaz.</summary>
        internal static void DosyaSil(string dosya)
        {
            using (var kilit = new HedefKilidi(dosya, FileShare.ReadWrite))
            {
                if (!File.Exists(kilit.yol)) return;
                try { OgeSil(kilit.yol, kilit.gercekDizin, null); }
                // Denetimden sonra başka süreç silmiş olabilir.
                catch (IOException) when (!File.Exists(kilit.yol)) { }
            }
        }

        /// <summary>Dizini içindekilerle birlikte siler. Bağlantı izlenmez. Dizin yoksa bir şey yapmaz.</summary>
        internal static void DizinSil(string dizin)
        {
            using (var kilit = new HedefKilidi(dizin, FileShare.ReadWrite))
                if (Directory.Exists(kilit.yol)) YedekIslemi.Sil(kilit.yol, kilit.gercekDizin);
        }

        /// <summary>
        /// Dosyayı veya dizini tanıtıcısından siler. Bağlantı izlenmez, yalnız bağlantı silinir.
        /// İçerik, dizin silinmeden önce öğenin gerçek yeriyle çağrılır.
        /// </summary>
        internal static void OgeSil(string yol, string gercekUst, Action<string> icerik)
        {
            if (!Windows)
            {
                var ozellik = File.GetAttributes(yol);
                if ((ozellik & FileAttributes.ReadOnly) != 0) File.SetAttributes(yol, ozellik & ~FileAttributes.ReadOnly);
                icerik?.Invoke(null);
                if ((ozellik & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory) Directory.Delete(yol);
                else File.Delete(yol);
                return;
            }
            using (var oge = YedekIslemi.CreateFile(yol, OkumaErisimi | SilmeErisimi | OznitelikYaz,
                icerik == null ? FileShare.ReadWrite | FileShare.Delete : FileShare.ReadWrite,
                IntPtr.Zero, FileMode.Open, 0x02200000, IntPtr.Zero))
            {
                if (oge.IsInvalid) throw Hata(yol);
                var gercek = YeriDogrula(oge, gercekUst, yol);
                SaltOkunuruKaldir(oge, yol);
                icerik?.Invoke(gercek);
                Sil(oge, yol);
            }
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
            using (var yaz = Ac(FileMode.CreateNew, OkumaErisimi | Yaz | SilmeErisimi, FileAccess.ReadWrite, FileShare.None))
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
            using (var oku = k.Ac(FileMode.Open, OkumaErisimi | SilmeErisimi | OznitelikYaz, FileAccess.Read, FileShare.Read))
            {
                k.YeriDogrula(oku);
                k.TekAdDogrula(oku);
                h.Kopyala(oku, null, null);
                if (Windows) SaltOkunuruKaldir(oku.SafeFileHandle, k.yol);
                k.Sil(oku);
            }
        }

        private static void SaltOkunuruKaldir(SafeFileHandle oge, string yol)
        {
            // Salt okunur dosya silinemez. Sıfır bırakılan zamanlar değişmez.
            var normal = new long[] { 0, 0, 0, 0, (long)FileAttributes.Normal };
            if (!SetFileInformationByHandle(oge, 0, normal, 40)) throw Hata(yol);
        }

        private FileStream Ac(FileMode kip, uint erisim, FileAccess akimErisimi, FileShare paylasim)
        {
            if (!Windows) return new FileStream(yol, kip, akimErisimi, paylasim);
            return new FileStream(TaniticiAc(kip, erisim, paylasim, 0), akimErisimi);
        }

        private SafeFileHandle TaniticiAc(FileMode kip, uint erisim, FileShare paylasim, uint ekBayrak)
        {
            // OPEN_REPARSE_POINT, dosya adındaki bağlantının izlenmesini önler.
            var dosya = YedekIslemi.CreateFile(yol, erisim, paylasim, IntPtr.Zero, kip, 0x00200080 | ekBayrak, IntPtr.Zero);
            if (!dosya.IsInvalid) return dosya;
            var hata = Hata(yol);
            dosya.Dispose();
            throw hata;
        }

        private void YeriDogrula(FileStream dosya) => YeriDogrula(Windows ? dosya.SafeFileHandle : null);

        private void YeriDogrula(SafeFileHandle dosya)
        {
            YeriDogrula(dosya, gercekDizin, yol);
            Yollar.BaglantiEngelle(yol);
        }

        // Sabit bağlantının gerçek yeri de bu dizinde görünür, içeriği ise başka yerdeki dosyanındır.
        private void TekAdDogrula(FileStream dosya)
        {
            if (!Windows) return;
            var bilgi = new uint[13];
            if (!GetFileInformationByHandle(dosya.SafeFileHandle, bilgi)) throw Hata(yol);
            // nNumberOfLinks
            if (bilgi[10] > 1) throw YerDegisti();
        }

        private void Sil(FileStream dosya)
        {
            // Tanıtıcıdan silme yalnız Windows'ta var. Diğer sistemler yalnız test içindir.
            if (!Windows) { File.Delete(yol); return; }
            Sil(dosya.SafeFileHandle, yol);
        }

        private static void Sil(SafeFileHandle oge, string yol)
        {
            // DELETE | POSIX_SEMANTICS: başka süreç öğeyi açık tutsa da ad hemen kalkar, üst dizin silinebilir.
            uint bayrak = 3;
            if (SetFileInformationByHandle(oge, 21, ref bayrak, 4)) return;
            // Eski Windows ve FAT desteklemez.
            byte sil = 1;
            if (!SetFileInformationByHandle(oge, 4, ref sil, 1)) throw Hata(yol);
        }

        private static IOException Hata(string yol)
        {
            var hata = new Win32Exception(Marshal.GetLastWin32Error());
            return new IOException(yol + " • " + hata.Message, hata);
        }

        // Aygıt adlı (VOLUME_NAME_NT) ve uzun adlı biçim: kısa ad, önek ve sürücü harfi farkı kalmaz.
        private static string GercekYol(SafeFileHandle tanitici, string yol)
        {
            var ad = new StringBuilder(32768);
            var uzunluk = GetFinalPathNameByHandle(tanitici, ad, (uint)ad.Capacity, 2);
            if (uzunluk == 0 || uzunluk >= ad.Capacity) throw Hata(yol);
            return ad.ToString();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle dosya, StringBuilder ad, uint boyut, uint bayraklar);

        // FileDispositionInfo (4): tek baytlık BOOLEAN.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle dosya, int sinif, ref byte bilgi, uint boyut);

        // BY_HANDLE_FILE_INFORMATION: 13 DWORD.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle dosya, [Out] uint[] bilgi);

        // FileDispositionInfoEx (21): bayraklar.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle dosya, int sinif, ref uint bilgi, uint boyut);

        // FileBasicInfo (0): dört zaman, öznitelik ve dolgu.
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle dosya, int sinif, long[] bilgi, uint boyut);

        public void Dispose()
        {
            tutucu?.Dispose();
            while (kilitler.Count > 0) kilitler.Pop()?.Dispose();
        }
    }
}
