using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace KartOnar
{
    internal sealed class WindowsOnarimOrtami : IOnarimOrtami
    {
        public string PayloadDizini => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "payload");
        public string KorumaliKok => KorumaliDizin.Kok;
        public string GenelIdeDizini => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arduino IDE");
        public SinifSunucusu Sinif { get; } = new SinifSunucusu();
        public string SistemAraci(string ad) => Komut.SistemAraci(ad);
        public void KorumaliYolDogrula(string yol) => KorumaliDizin.Dogrula(yol);
        public void OgrenciYazmaIzniDogrula(string yol, string sid) => YazmaIzni.Dogrula(yol, sid);

        public void Indir(Uri url, Stream hedef, CancellationToken iptal, Action<IndirmeDurumu> bildir, long? boyut = null)
        {
            var istek = WebRequest.CreateHttp(url);
            istek.ReadWriteTimeout = 30000;
            using (iptal.Register(istek.Abort))
                try
                {
                    using (var yanit = istek.GetResponse())
                    using (var kaynak = yanit.GetResponseStream())
                        IndirmeDurumu.Kopyala(kaynak, hedef, yanit.ContentLength > 0 ? yanit.ContentLength : boyut ?? 0, iptal, bildir);
                }
                catch (Exception) when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }
        }

        private sealed class WindowsSureci : IKapatilacakSurec
        {
            private readonly Process surec;
            public string Ad { get; }
            public int Pid => surec.Id;
            public bool Cikti => surec.HasExited;

            public WindowsSureci(Process surec)
            {
                this.surec = surec;
                // PID yeniden kullanılsa bile onaydan sonra aynı sürece işlem yap.
                _ = surec.Handle;
                Ad = surec.ProcessName;
            }

            public bool PenceresiVar => Calisiyorsa(() => surec.MainWindowHandle != IntPtr.Zero);
            public void KapanDe() => Calisiyorsa(surec.CloseMainWindow);
            public bool Bekle(int milisaniye) => Calisiyorsa(() => surec.WaitForExit(milisaniye)) || Cikti;
            public bool Oldur() => Calisiyorsa(() =>
            {
                try { surec.Kill(); }
                // Ana süreç ölünce alt süreç de kapanır; kapanmakta olan süreçte Kill erişim hatası verir.
                catch (System.ComponentModel.Win32Exception) when (surec.WaitForExit(5000)) { return false; }
                return true;
            });
            public void Dispose() => surec.Dispose();

            private bool Calisiyorsa(Func<bool> islem)
            {
                try { return islem(); }
                catch (Exception hata) when (CikisYarisi(hata, surec)) { return false; }
            }
        }

        private static bool CikisYarisi(Exception hata, Process surec) =>
            (hata is InvalidOperationException || hata is ArgumentException ||
                hata is System.ComponentModel.Win32Exception) && surec.HasExited;

        public IKapatilacakSurec[] SurecleriListele(string[] adlar)
        {
            var liste = new List<IKapatilacakSurec>();
            var bulunan = new List<Process>();
            try
            {
                foreach (var ad in adlar) bulunan.AddRange(Process.GetProcessesByName(ad));
                foreach (var surec in bulunan)
                {
                    try { liste.Add(new WindowsSureci(surec)); }
                    catch (Exception hata) when (CikisYarisi(hata, surec)) { surec.Dispose(); }
                }
                return liste.ToArray();
            }
            catch
            {
                foreach (var surec in bulunan) surec.Dispose();
                throw;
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
                        if (!PortSahibi.Bul(port).Contains(pid)) continue;
                        WindowsSureci sahip;
                        try { sahip = new WindowsSureci(surec); }
                        catch (Exception hata) when (CikisYarisi(hata, surec)) { continue; }
                        SurecKapatma.Kapat(new[] { sahip }, port + " kullanımda.", sor, log);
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
