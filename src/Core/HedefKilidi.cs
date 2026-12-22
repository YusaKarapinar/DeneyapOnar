using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KartOnar
{
    /// <summary>
    /// Öğrencinin yazabildiği yere yükseltilmiş kopyada hedefin üst dizinlerini Dispose'a kadar kilitler.
    /// Kilitli dizin taşınamaz, silinemez ve bağlantıya çevrilemez.
    /// </summary>
    internal sealed class HedefKilidi : IDisposable
    {
        private readonly Stack<SafeFileHandle> kilitler = new Stack<SafeFileHandle>();

        internal HedefKilidi(string hedef)
        {
            var yol = YedekIslemi.UzunYol(hedef);
            try
            {
                YedekIslemi.AtalariKilitle(yol, kilitler);
                // Boş dizin yerinde bağlantıya çevrilebilir. Hedefin dizini boş olabileceğinden yazma paylaşımı da kapatılır.
                kilitler.Push(YedekIslemi.Kilitle(Path.GetDirectoryName(yol)));
            }
            catch { Dispose(); throw; }
        }

        /// <summary>Kilit tutulurken çağrılır. Hedef önceden varsa, bağlantı olsa bile, hata verir.</summary>
        internal static void Kopyala(string kaynak, string hedef, Action<string> oncesinde = null)
        {
            oncesinde?.Invoke(hedef);
            using (var oku = File.OpenRead(kaynak))
            using (var yaz = Olustur(hedef))
            {
                // Çekirdek kilidi yalnız Windows'ta var. İçerik, yol yeniden denetlenmeden yazılmaz.
                Yollar.BaglantiEngelle(hedef);
                oku.CopyTo(yaz);
            }
        }

        private static FileStream Olustur(string yol)
        {
            if (Path.DirectorySeparatorChar != '\\') return new FileStream(yol, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            // GENERIC_WRITE. OPEN_REPARSE_POINT, hedef adındaki kırık bağlantının izlenmesini önler.
            var dosya = YedekIslemi.CreateFile(YedekIslemi.UzunYol(yol), 0x40000000, FileShare.None, IntPtr.Zero,
                FileMode.CreateNew, 0x00200080, IntPtr.Zero);
            if (!dosya.IsInvalid) return new FileStream(dosya, FileAccess.Write);
            var hata = new Win32Exception(Marshal.GetLastWin32Error());
            dosya.Dispose();
            throw new IOException(yol + " • " + hata.Message, hata);
        }

        public void Dispose()
        {
            while (kilitler.Count > 0) kilitler.Pop()?.Dispose();
        }
    }
}
