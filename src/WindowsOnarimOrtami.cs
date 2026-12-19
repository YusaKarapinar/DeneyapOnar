using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace DeneyapOnar
{
    internal sealed class WindowsOnarimOrtami : IOnarimOrtami
    {
        public string PayloadDizini => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "payload");
        public string KorumaliKok => KorumaliDizin.Kok;
        public string GenelIdeDizini => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arduino IDE");
        public string SistemAraci(string ad) => Komut.SistemAraci(ad);
        public void KorumaliYolDogrula(string yol) => KorumaliDizin.Dogrula(yol);
        public void OgrenciYazmaIzniDogrula(string yol, string sid) => YazmaIzni.Dogrula(yol, sid);

        public void Indir(Uri url, Stream hedef, CancellationToken iptal)
        {
            var istek = WebRequest.CreateHttp(url);
            istek.ReadWriteTimeout = 30000;
            using (iptal.Register(istek.Abort))
                try
                {
                    Indir(istek, hedef, iptal);
                }
                catch (Exception) when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }
        }

        private static void Indir(HttpWebRequest istek, Stream hedef, CancellationToken iptal)
        {
            using (var yanit = istek.GetResponse())
            using (var kaynak = yanit.GetResponseStream())
            {
                var tampon = new byte[81920];
                int n;
                while ((n = kaynak.Read(tampon, 0, tampon.Length)) > 0)
                {
                    iptal.ThrowIfCancellationRequested();
                    hedef.Write(tampon, 0, n);
                }
            }
        }

        private static void Kapat(Process surec, string neden, Func<string, bool> sor, Action<string> log)
        {
            if (surec.HasExited) return;
            var ad = $"{surec.ProcessName} (PID {surec.Id})";
            // PID yeniden kullanılsa bile onaydan sonra aynı sürece işlem yapmak için tutamacı şimdi aç.
            var tutamac = surec.Handle;
            log(neden + " • " + ad);
            if (!sor(neden + "\n" + ad + " kapatılsın mı? Önce çalışmalarınızı kaydedin."))
                throw new OperationCanceledException();
            if (surec.HasExited) return;
            if (surec.CloseMainWindow() && surec.WaitForExit(10000)) return;
            if (!sor(ad + " hâlâ açık. Zorla kapatılırsa kaydedilmemiş veriler kaybolabilir. Zorla kapatılsın mı?"))
                throw new OperationCanceledException();
            if (!surec.HasExited) surec.Kill();
            if (!surec.WaitForExit(5000)) throw new IOException(ad + " kapanmadı.");
            log(ad + " zorla kapatıldı.");
        }

        public void SurecleriKapat(string[] adlar, string neden, Func<string, bool> sor, Action<string> log)
        {
            foreach (var ad in adlar)
            {
                var surecler = Process.GetProcessesByName(ad);
                try
                {
                    foreach (var surec in surecler)
                        try { Kapat(surec, neden, sor, log); }
                        catch (InvalidOperationException) when (surec.HasExited) { }
                        catch (ArgumentException) when (surec.HasExited) { }
                }
                finally { foreach (var surec in surecler) surec.Dispose(); }
            }
        }

        public string PortSahipleriniKapat(string port, Func<string, bool> sor, Action<string> log)
        {
            HashSet<int> sahipler;
            try { sahipler = PortSahibi.Bul(port); }
            catch (Exception hata) { return hata.Message; }
            foreach (var pid in sahipler)
            {
                Process surec;
                try { surec = Process.GetProcessById(pid); }
                catch (ArgumentException) { continue; }
                using (surec)
                    try
                    {
                        if (PortSahibi.Bul(port).Contains(pid)) Kapat(surec, port + " kullanımda.", sor, log);
                    }
                    catch (InvalidOperationException) when (surec.HasExited) { }
            }
            return null;
        }

        public void OgrenciDiziniHazirla(string yol, string ogrenciSid)
        {
            if (Directory.Exists(yol))
            {
                YazmaIzni.Dogrula(yol, ogrenciSid);
                return;
            }
            var dizin = Directory.CreateDirectory(yol);
            var acl = dizin.GetAccessControl();
            var sid = new SecurityIdentifier(ogrenciSid);
            var hak = FileSystemRights.Modify;
            foreach (FileSystemAccessRule kural in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (!sid.Equals(kural.IdentityReference)) continue;
                if (kural.AccessControlType == AccessControlType.Deny && (kural.FileSystemRights & hak) != 0)
                    throw new UnauthorizedAccessException("Öğrencinin yazma izni reddedildi: " + yol);
            }
            acl.SetAccessRuleProtection(false, true);
            acl.AddAccessRule(new FileSystemAccessRule(sid, hak,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            dizin.SetAccessControl(acl);
            YazmaIzni.Dogrula(yol, ogrenciSid);
        }
    }
}
