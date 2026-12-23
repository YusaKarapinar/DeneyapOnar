using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace KartOnar
{
    public sealed class YedekIslemi
    {
        private readonly List<(string Kaynak, string Hedef)> tasinan = new List<(string, string)>();
        private readonly Profil profil;
        private readonly Action<string> log;
        private readonly bool? ayriSurucu;
        private readonly Action<string, string> kopyala;

        public YedekIslemi(Profil profil, Action<string> log) : this(profil, log, null) { }

        internal YedekIslemi(Profil profil, Action<string> log, bool? ayriSurucu,
            Action<string, string> kopyala = null)
        {
            this.profil = profil;
            this.log = log;
            this.ayriSurucu = ayriSurucu;
            this.kopyala = kopyala ?? File.Copy;
        }

        private void Tasi(string kaynak, string hedef)
        {
            Yollar.BaglantiEngelle(kaynak);
            Yollar.BaglantiEngelle(hedef);
            if (!Directory.Exists(kaynak)) HedefKilidi.Tasi(kaynak, hedef);
            else if (ayriSurucu ?? !string.Equals(Path.GetPathRoot(Path.GetFullPath(kaynak)),
                Path.GetPathRoot(Path.GetFullPath(hedef)), StringComparison.OrdinalIgnoreCase))
                SuruculerArasiTasi(UzunYol(kaynak), UzunYol(hedef));
            else
                using (HedefKilidi.Sabitle(Path.GetDirectoryName(kaynak)))
                using (HedefKilidi.Sabitle(Path.GetDirectoryName(hedef)))
                    Directory.Move(kaynak, hedef);
        }

        internal static string UzunYol(string yol)
        {
            var tam = Path.GetFullPath(yol).TrimEnd(Path.DirectorySeparatorChar);
            if (Path.DirectorySeparatorChar != '\\' || tam.StartsWith(@"\\?\")) return tam;
            return tam.StartsWith(@"\\") ? @"\\?\UNC\" + tam.Substring(2) : @"\\?\" + tam;
        }

        private void SuruculerArasiTasi(string kaynak, string hedef)
        {
            using (var k = HedefKilidi.Sabitle(Path.GetDirectoryName(kaynak)))
            using (var h = HedefKilidi.Sabitle(Path.GetDirectoryName(hedef)))
                KopyalaVeTasi(kaynak, hedef, k.GercekDizin, h.GercekDizin);
        }

        internal static void AtalariKilitle(string yol, Stack<SafeFileHandle> kilitler)
        {
            var ata = Path.GetDirectoryName(yol);
            if (ata == null || ata == Path.GetPathRoot(ata)) return;
            AtalariKilitle(ata, kilitler);
            // Çocuklar değişebilir, ancak işlem bitene kadar ata taşınamaz.
            kilitler.Push(Kilitle(ata, FileShare.ReadWrite));
        }

        private void KopyalaVeTasi(string kaynak, string hedef, string gercekKaynakUst, string gercekHedefUst)
        {
            var ek = ".gecici-" + Guid.NewGuid().ToString("N");
            var gecici = Path.Combine(Path.GetDirectoryName(hedef), ek);
            var eski = Path.Combine(Path.GetDirectoryName(kaynak), ".eski-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(gecici);
            try
            {
                Agac(kaynak, gecici, false);
                Agac(kaynak, gecici, true);
                Directory.Move(gecici, hedef);
                gecici = hedef;
                Directory.Move(kaynak, eski);
            }
            catch
            {
                Temizle(gecici, gercekHedefUst);
                throw;
            }
            Temizle(eski, gercekKaynakUst);
        }

        // Her düzeyde yeniden adlandırmayı engelle ve var olan bağlantıyı reddet.
        // BACKUP_SEMANTICS dizinleri açar, OPEN_REPARSE_POINT bağlantıyı izlemez.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFile(string ad, uint erisim, FileShare paylasim,
            IntPtr guvenlik, FileMode kip, uint bayraklar, IntPtr sablon);

        internal static SafeFileHandle Kilitle(string yol, FileShare paylasim = FileShare.Read)
        {
            SafeFileHandle kilit = null;
            if (Path.DirectorySeparatorChar == '\\')
            {
                kilit = CreateFile(yol, 0x80000000, paylasim, IntPtr.Zero,
                    FileMode.Open, 0x02200000, IntPtr.Zero);
                if (kilit.IsInvalid) throw new IOException(yol, new Win32Exception(Marshal.GetLastWin32Error()));
            }
            try
            {
                if ((File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Bağlantılı yol reddedildi: " + yol);
                return kilit;
            }
            catch { kilit?.Dispose(); throw; }
        }

        private void Agac(string kaynak, string hedef, bool dogrula)
        {
            using (var ust = Kilitle(kaynak))
            using (Kilitle(hedef))
            // Yazılan dizin sabitlenir. Kaynakta kilitli ve yeri doğrulanan öğe, dizinin boşalmasını önler.
            using (dogrula ? null : HedefKilidi.Sabitle(hedef))
            {
                var gercekUst = HedefKilidi.GercekYeri(ust, kaynak);
                var girdiler = Directory.GetFileSystemEntries(kaynak);
                if (dogrula && girdiler.Length != Directory.GetFileSystemEntries(hedef).Length)
                    throw new InvalidDataException("Yedek öğe sayısı uyuşmuyor: " + kaynak);
                foreach (var yol in girdiler)
                {
                    var yeni = Path.Combine(hedef, Path.GetFileName(yol));
                    using (var oge = Kilitle(yol))
                    {
                        HedefKilidi.YeriDogrula(oge, gercekUst, yol);
                        if (Directory.Exists(yol))
                        {
                            if (!dogrula) Directory.CreateDirectory(yeni);
                            Agac(yol, yeni, dogrula);
                        }
                        else if (!dogrula) kopyala(yol, yeni);
                        else
                        {
                            using (Kilitle(yeni))
                                if (new FileInfo(yol).Length != new FileInfo(yeni).Length)
                                    throw new InvalidDataException("Yedek boyutu uyuşmuyor: " + yol);
                        }
                    }
                }
            }
        }

        private void Temizle(string yol, string gercekUst)
        {
            try { Sil(yol, gercekUst); }
            catch (Exception hata) { log("Dizin temizlenemedi " + yol + " • " + hata.Message); }
        }

        internal static void Sil(string yol, string gercekUst) => HedefKilidi.OgeSil(yol, gercekUst, gercek =>
        {
            foreach (var girdi in Directory.GetFileSystemEntries(yol))
            {
                const FileAttributes tur = FileAttributes.Directory | FileAttributes.ReparsePoint;
                if ((File.GetAttributes(girdi) & tur) == FileAttributes.Directory) Sil(girdi, gercek);
                else HedefKilidi.OgeSil(girdi, gercek, null);
            }
        });

        public void Al(string kaynak, string hedef)
        {
            Yollar.Yazilabilir(profil, kaynak);
            log("Yedek " + kaynak + " → " + hedef);
            Tasi(kaynak, hedef);
            tasinan.Add((kaynak, hedef));
        }

        public void Calistir(Action eylem)
        {
            try { eylem(); }
            catch
            {
                for (int i = tasinan.Count - 1; i >= 0; i--)
                {
                    var kayit = tasinan[i];
                    try
                    {
                        Yollar.Yazilabilir(profil, kayit.Kaynak);
                        if (Directory.Exists(kayit.Kaynak) || File.Exists(kayit.Kaynak))
                            Tasi(kayit.Kaynak, kayit.Hedef + ".yarim-" + Guid.NewGuid().ToString("N"));
                        Tasi(kayit.Hedef, kayit.Kaynak);
                        log("Geri yüklendi " + kayit.Kaynak);
                    }
                    catch (Exception hata) { log("Geri yüklenemedi " + kayit.Hedef + " • " + hata.Message); }
                }
                throw;
            }
            finally { tasinan.Clear(); }
        }
    }
}
