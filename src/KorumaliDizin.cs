using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

namespace DeneyapOnar
{
    /// <summary>
    /// C:\ProgramData\DeneyapOnar ve alt dizinlerini yalnız Yöneticiler ve SYSTEM yazabilir.
    /// ProgramData mirası Users'a dizin oluşturma, CREATOR OWNER'a tam yetki verir; öğrenci
    /// dizini önceden oluşturup yükseltilmiş işlemin kullandığı dosyaları değiştirebilir.
    /// </summary>
    internal static class KorumaliDizin
    {
        public static readonly string Kok = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DeneyapOnar");
        private static readonly string[] altlar = { "surucu", "cache", "logs", "yedek" };
        // Yükseltilmiş kodun çalıştırdığı veya kurduğu içerik; ağacın tamamı denetlenir.
        // logs ve yedek yalnız dizin düzeyinde denetlenir: yedek, öğrenci profilinden taşınan
        // (sahibi öğrenci olan) klasörleri bilerek tutar.
        private static readonly string[] agaclar = { "surucu", "cache" };
        private static SecurityIdentifier Kullanicilar => new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);

        public static bool Guvenilir(FileSystemSecurity acl, bool benDe = false)
        {
            var tanim = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
            if (tanim.DiscretionaryAcl == null) return false;
            var yazabilenler = acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Where(k => k.AccessControlType == AccessControlType.Allow &&
                    DestekPlani.Acl.Degistirebilir((int)k.FileSystemRights))
                .Select(k => k.IdentityReference.Value);
            var sahip = acl.GetOwner(typeof(SecurityIdentifier)).Value;
            if (benDe)
                using (var hesap = WindowsIdentity.GetCurrent())
                    if (sahip == hesap.User.Value) sahip = DestekPlani.Yoneticiler;
            return DestekPlani.Acl.Guvenilir(sahip, yazabilenler);
        }

        /// <summary>Sahip Yöneticiler, miras kapalı, Yöneticiler ve SYSTEM tam yetki; Users yalnız dizinin kendisini okur.</summary>
        public static void AclUygula(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            var dizin = new DirectoryInfo(yol);
            var yeni = new DirectorySecurity();
            yeni.SetOwner(new SecurityIdentifier(DestekPlani.Yoneticiler));
            yeni.SetAccessRuleProtection(true, false);
            foreach (var sid in DestekPlani.Acl.TamYetkili)
                yeni.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            yeni.AddAccessRule(new FileSystemAccessRule(Kullanicilar,
                FileSystemRights.ReadAndExecute, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            dizin.SetAccessControl(yeni);
        }

        /// <summary>Öğrenci oturumunda çalışan CLI önbelleği okuyup çalıştırabilmeli.</summary>
        public static void CacheOkunur(string cache)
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

        private static bool SahipGuvenilir(string yol)
        {
            try
            {
                var sahip = Directory.GetAccessControl(yol, AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
                using (var hesap = WindowsIdentity.GetCurrent())
                    return DestekPlani.Acl.TamYetkili.Contains(sahip.Value) || sahip == hesap.User;
            }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static bool KokKorumali()
        {
            try
            {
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

        private static void Sahiplen(string yol, List<string> log)
        {
            // /R yok: özyineleme bağlantıları izleyip dizin dışındaki dosyaların sahipliğini alabilir.
            var arg = "/A /F \"" + yol + "\"";
            log.Add("takeown " + arg);
            using (var islem = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "takeown.exe"), arg)
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }))
            {
                if (!islem.WaitForExit(60000)) { try { islem.Kill(); } catch (InvalidOperationException) { } }
                if (!islem.HasExited || islem.ExitCode != 0)
                    throw new UnauthorizedAccessException("Dizin sahipliği alınamadı: " + yol);
            }
        }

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
            var yedek = yol + "." + Guid.NewGuid().ToString("N") + ".bak";
            Directory.Move(yol, yedek);
            log.Add("Güvenilmeyen dizin ayrıldı: " + yedek);
        }

        /// <summary>Uygulama başında bir kez çağrılır. Log dizini henüz yokken mesajları döndürür.</summary>
        public static List<string> Hazirla()
        {
            var log = new List<string>();
            Yollar.BaglantiEngelle(Path.GetDirectoryName(Kok));
            if (Directory.Exists(Kok) && (Bagli(Kok) || !SahipGuvenilir(Kok))) Ayir(Kok, log);
            Directory.CreateDirectory(Kok);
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
            return log;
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
