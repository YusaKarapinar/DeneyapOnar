using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KartOnar
{
    /// <summary>
    /// C:\ProgramData\KartOnar ve alt dizinlerini yalnız Yöneticiler ve SYSTEM yazabilir.
    /// ProgramData mirası Users'a dizin oluşturma, CREATOR OWNER'a tam yetki verir; öğrenci
    /// dizini önceden oluşturup yükseltilmiş işlemin kullandığı dosyaları değiştirebilir.
    /// </summary>
    internal static class KorumaliDizin
    {
        internal static string LogDizini => Path.Combine(Kok, "logs");
        public static readonly string Kok = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KartOnar");
        internal static readonly string EskiKok = Path.Combine(Path.GetDirectoryName(Kok), AdGecisi.EskiAd);
        private static readonly string[] altlar = { "surucu", "cache", "kuyruk", "logs", "yedek" };
        // Yükseltilmiş kodun çalıştırdığı veya kurduğu içerik; ağacın tamamı denetlenir.
        // logs ve yedek yalnız dizin düzeyinde denetlenir: yedek, öğrenci profilinden taşınan
        // (sahibi öğrenci olan) klasörleri bilerek tutar.
        private static readonly string[] agaclar = { "surucu", "cache", "kuyruk" };
        private static SecurityIdentifier Kullanicilar => new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        public static bool Guvenilir(FileSystemSecurity acl, bool benDe = false)
        {
            var tanim = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
            if (tanim.DiscretionaryAcl == null) return false;
            var yazabilenler = acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Where(k => k.AccessControlType == AccessControlType.Allow &&
                    UzakDestek.Acl.Degistirebilir((int)k.FileSystemRights))
                .Select(k => k.IdentityReference.Value);
            var sahip = acl.GetOwner(typeof(SecurityIdentifier)).Value;
            if (benDe)
                using (var hesap = WindowsIdentity.GetCurrent())
                    if (sahip == hesap.User.Value) sahip = UzakDestek.Yoneticiler;
            return UzakDestek.Acl.Guvenilir(sahip, yazabilenler);
        }

        /// <summary>Sahip Yöneticiler, miras kapalı, Yöneticiler ve SYSTEM tam yetki; Users yalnız dizinin kendisini okur.</summary>
        private static void AclUygula(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            var dizin = new DirectoryInfo(yol);
            var yeni = new DirectorySecurity();
            yeni.SetOwner(new SecurityIdentifier(UzakDestek.Yoneticiler));
            yeni.SetAccessRuleProtection(true, false);
            foreach (var sid in UzakDestek.Acl.TamYetkili)
                yeni.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            yeni.AddAccessRule(new FileSystemAccessRule(Kullanicilar,
                FileSystemRights.ReadAndExecute, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            dizin.SetAccessControl(yeni);
        }

        /// <summary>Öğrenci oturumunda çalışan CLI önbelleği okuyup çalıştırabilmeli.</summary>
        private static void CacheOkunur(string cache)
        {
            Yollar.BaglantiEngelle(cache);
            var depo = Directory.CreateDirectory(cache);
            var izin = depo.GetAccessControl();
            izin.AddAccessRule(new FileSystemAccessRule(Kullanicilar,
                FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            depo.SetAccessControl(izin);
        }

        private static bool Bagli(string yol) => (File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0;

        private static bool SahipGuvenilir(string yol, bool benDe = true)
        {
            try
            {
                var sahip = Directory.GetAccessControl(yol, AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
                if (UzakDestek.Acl.TamYetkili.Contains(sahip.Value)) return true;
                if (!benDe) return false;
                using (var hesap = WindowsIdentity.GetCurrent()) return sahip == hesap.User;
            }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static bool KokKorumali()
        {
            try
            {
                if (Bagli(Kok)) return false;
                var acl = Directory.GetAccessControl(Kok);
                return acl.AreAccessRulesProtected && Guvenilir(acl, true);
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        /// <summary>Yalnız dizinin kendisi. ACL okunamıyorsa (ör. Deny ACE) güvenilmez sayılır ve ayrılır.</summary>
        private static bool DizinGuvenilir(string yol)
        {
            try { return !Bagli(yol) && Guvenilir(Directory.GetAccessControl(yol), true); }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        /// <summary>Ağaçta bağlantı, güvenilmeyen sahip veya yazma izni varsa false.</summary>
        private static bool AgacGuvenilir(string yol)
        {
            try
            {
                if (Bagli(yol) || !Guvenilir(Directory.GetAccessControl(yol), true)) return false;
                foreach (var dosya in Directory.EnumerateFiles(yol))
                    if (Bagli(dosya) || !Guvenilir(File.GetAccessControl(dosya), true)) return false;
                foreach (var alt in Directory.EnumerateDirectories(yol))
                    if (!AgacGuvenilir(alt)) return false;
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (IOException) { return false; }
        }

        private static void Sahiplen(string yol, List<string> log) =>
            KomutPolitikasi.Sahiplen(new Komut(log.Add), Komut.SistemAraci, yol, log.Add);

        /// <summary>Güvenilmeyen dizini sahiplenir, kilitler ve kullanılmayan bir ada taşır.</summary>
        private static void Ayir(string yol, List<string> log)
        {
            if (Bagli(yol))
            {
                // Bağlantının kendisi silinir; hedefine dokunulmaz.
                Directory.Delete(yol);
                log.Add("Bağlantılı dizin kaldırıldı: " + yol);
                return;
            }
            if (!SahipGuvenilir(yol)) Sahiplen(yol, log);
            AclUygula(yol);
            YedegeTasi(yol, log.Add, "Güvenilmeyen dizin ayrıldı: ");
        }

        private static void YedegeTasi(string yol, Action<string> log, string ileti)
        {
            Yollar.BaglantiEngelle(yol);
            var yedek = yol + "." + Guid.NewGuid().ToString("N") + ".bak";
            Directory.Move(yol, yedek);
            log(ileti + yedek);
        }

        // SSH dizininde mevcut kullanıcının sahipliği de yeterli değildir.
        // Güvenilir dizindeki dosyalar miras değişmeden önce ayrıca denetlenir.
        public static void KoruVeAyir(string yol, Action<string> log, Action oncesi)
        {
            Yollar.BaglantiEngelle(yol);
            if (!Directory.Exists(yol) || SahipGuvenilir(yol, benDe: false)) return;
            oncesi();
            Yollar.BaglantiEngelle(yol);
            new Komut(log).Calistir(KomutPolitikasi.SahiplenmeIstegi(Komut.SistemAraci, yol, TimeSpan.FromMinutes(10)));
            Kilitle(yol);
            YedegeTasi(yol, log, "Güvenilmeyen SSH dizini ayrıldı: ");
        }

        public static void Kilitle(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            Directory.CreateDirectory(yol);
            if (!SahipGuvenilir(yol))
                throw new UnauthorizedAccessException("Dizin sahibi güvenilir değil: " + yol);
            AclUygula(yol);
        }

        /// <summary>Uygulama başında bir kez çağrılır. Log dizini henüz yokken mesajları döndürür.</summary>
        public static List<string> Hazirla()
        {
            var log = new List<string>();
            Yollar.BaglantiEngelle(Path.GetDirectoryName(Kok));
            if (Directory.Exists(Kok) && (Bagli(Kok) || !SahipGuvenilir(Kok))) Ayir(Kok, log);
            // Güvenilmeyen yeni kök önce ayrılır; öğrenci yeni adı önceden oluşturup geçişi engelleyemez.
            // Taşıma hatası yukarı iletilir ve yeni kök oluşturulmaz; geçiş sonraki açılışta yinelenir.
            AdGecisi.VeriDizini(new GecisDizini(log), EskiKok, Kok, log.Add);
            Directory.CreateDirectory(Kok);
            Yollar.BaglantiEngelle(Kok);
            AdGecisi.KokuDogrula(new GecisDizini(log), Kok);
            // Kökün ACL'i değişince miras alınan Users/CREATOR OWNER izinleri alt öğelerden de kalkar.
            if (!KokKorumali()) AclUygula(Kok);
            foreach (var ad in altlar)
            {
                var yol = Path.Combine(Kok, ad);
                if (Directory.Exists(yol) && (agaclar.Contains(ad) ? !AgacGuvenilir(yol)
                    : !DizinGuvenilir(yol))) Ayir(yol, log);
                Directory.CreateDirectory(yol);
            }
            CacheOkunur(Path.Combine(Kok, "cache"));
            foreach (var ad in altlar)
                if (!DizinGuvenilir(Path.Combine(Kok, ad)))
                    throw new UnauthorizedAccessException("Dizin izinleri doğrulanamadı: " + Path.Combine(Kok, ad));
            AdGecisi.EskiyiYedegeAl(new GecisDizini(log), EskiKok, Path.Combine(Kok, "yedek"), log.Add);
            return log;
        }

        private sealed class GecisDizini : IGecisDizini
        {
            private readonly List<string> log;
            public GecisDizini(List<string> log) { this.log = log; }

            public bool Var(string yol)
            {
                try { return (File.GetAttributes(yol) & FileAttributes.Directory) != 0; }
                catch (FileNotFoundException) { return false; }
                catch (DirectoryNotFoundException) { return false; }
            }

            public bool Guvenilir(string yol) => !Bagli(yol) && SahipGuvenilir(yol);
            public void Ayir(string yol) => KorumaliDizin.Ayir(yol, log);

            public void Tasi(string kaynak, string hedef)
            {
                Yollar.BaglantiEngelle(kaynak);
                Yollar.BaglantiEngelle(hedef);
                Directory.Move(kaynak, hedef);
            }

            public void Kilitle(string yol) => KorumaliDizin.Kilitle(yol);
        }

        /// <summary>Kök hazırlandıktan sonra kullanılır; işaret dosyasının kendisi de denetlenir.</summary>
        internal sealed class GecisIsareti : IGecisIsareti
        {
            private readonly string yol;
            private readonly List<string> log;
            public GecisIsareti(string yol, List<string> log) { this.yol = yol; this.log = log; }

            public IsaretDurumu Oku()
            {
                Yollar.BaglantiEngelle(Path.GetDirectoryName(yol));
                FileAttributes oz;
                try { oz = File.GetAttributes(yol); }
                catch (FileNotFoundException) { return IsaretDurumu.Yok; }
                catch (DirectoryNotFoundException) { return IsaretDurumu.Yok; }
                if ((oz & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) return IsaretDurumu.Guvenilmez;
                try { return Guvenilir(File.GetAccessControl(yol), true) ? IsaretDurumu.Guvenilir : IsaretDurumu.Guvenilmez; }
                catch (UnauthorizedAccessException) { return IsaretDurumu.Guvenilmez; }
            }

            public void Kaldir()
            {
                var oz = File.GetAttributes(yol);
                if ((oz & FileAttributes.Directory) != 0) Ayir(yol, log); // Bağlantıysa yalnız bağlantı silinir.
                else
                {
                    // Dosya bağlantısında File.Delete hedefe değil bağlantıya uygulanır.
                    // SetAttributes bağlantının hedefini izler; kırık bağlantıda hata verir.
                    if ((oz & (FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) == FileAttributes.ReadOnly)
                        File.SetAttributes(yol, FileAttributes.Normal);
                    File.Delete(yol);
                }
            }

            public void Yaz()
            {
                Yollar.BaglantiEngelle(yol);
                using (new FileStream(yol, FileMode.CreateNew, FileAccess.Write)) { }
            }
        }

        /// <summary>Kurulum öncesi: yol bağlantı değil ve yalnız Yöneticiler/SYSTEM yazabilir.</summary>
        public static void Dogrula(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            FileSystemSecurity acl = Directory.Exists(yol) ? (FileSystemSecurity)Directory.GetAccessControl(yol) : File.GetAccessControl(yol);
            if (!Guvenilir(acl, true)) throw new UnauthorizedAccessException("Güvenilmeyen izin: " + yol);
        }
    }
}
