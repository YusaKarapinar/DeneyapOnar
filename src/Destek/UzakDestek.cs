using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Text;

namespace DeneyapOnar
{
    internal sealed class UzakDestek
    {
        private static readonly string veri = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        private static readonly string kok = Path.Combine(veri, "DeneyapOnar");
        private static readonly string ssh = Path.Combine(veri, "ssh");
        private static readonly string betik = Path.Combine(kok, "kapat.ps1");
        private static readonly string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        private readonly Action<string> log;
        public bool YenidenBaslat { get; private set; }
        public UzakDestek(Action<string> log) { this.log = log; }

        private void Adim(string ad, Action yap)
        {
            var saat = Stopwatch.StartNew();
            log(ad);
            try { yap(); }
            catch (Exception hata)
            {
                log($"{ad} başarısız • {saat.ElapsedMilliseconds} ms • {hata.Message}");
                throw new InvalidOperationException(ad + " başarısız. " + hata.Message, hata);
            }
            log($"{ad} • çıkış 0 • {saat.ElapsedMilliseconds} ms");
        }

        private string Komut(string exe, string arg, bool kurucu = false, Encoding kodlama = null)
        {
            var saat = Stopwatch.StartNew();
            if (exe == ps && arg.Contains("-File")) log(exe + " " + arg);
            using (var islem = Process.Start(new ProcessStartInfo(exe, arg) {
                WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                StandardOutputEncoding = kodlama ?? Encoding.UTF8, StandardErrorEncoding = kodlama ?? Encoding.UTF8
            }))
            {
                var hata = islem.StandardError.ReadToEndAsync();
                var sonuc = islem.StandardOutput.ReadToEndAsync();
                if (!islem.WaitForExit(600000))
                {
                    try { islem.Kill(); } catch (InvalidOperationException) { }
                    throw new TimeoutException(Path.GetFileName(exe) + " 10 dakika içinde tamamlanmadı.");
                }
                if (!System.Threading.Tasks.Task.WaitAll(new System.Threading.Tasks.Task[] { hata, sonuc }, 5000))
                    throw new TimeoutException("Komutun çıktı akışı kapanmadı.");
                var kod = islem.ExitCode;
                log($"{Path.GetFileName(exe)} • çıkış {kod} • {saat.ElapsedMilliseconds} ms");
                if (kurucu)
                {
                    DestekPlani.MsiKontrol(kod);
                    if (kod == 3010) { YenidenBaslat = true; log("Windows yeniden başlatılmalı."); }
                }
                else if (exe == ps && kod == 1072) throw new InvalidOperationException(DestekPlani.BekleyenKurulum);
                else if (kod != 0) throw new InvalidOperationException($"Çıkış {kod} • {hata.Result.Trim()}");
                return sonuc.Result.Trim();
            }
        }

        public string Wifi() => Komut(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "wlan show interfaces",
            kodlama: Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage));

        private string Ps(string kod)
        {
            log(kod);
            var metin = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
                "trap { $e = $_.Exception; while ($e) { if ($e.NativeErrorCode -eq 1072) { exit 1072 }; $e = $e.InnerException }; throw }; " + kod;
            return Komut(ps, "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(metin)));
        }

        private static FileSecurity Izin()
        {
            var acl = new FileSecurity();
            acl.SetAccessRuleProtection(!DestekPlani.Acl.Miras, false);
            acl.SetOwner(new SecurityIdentifier(DestekPlani.Yoneticiler));
            foreach (var sid in DestekPlani.Acl.TamYetkili)
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid),
                    FileSystemRights.FullControl, AccessControlType.Allow));
            return acl;
        }

        private static bool Guvenilir(FileSystemSecurity acl)
        {
            var tanim = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
            if (tanim.DiscretionaryAcl == null) return false;
            var yazabilenler = acl.GetAccessRules(true, true, typeof(SecurityIdentifier))
                .Cast<FileSystemAccessRule>().Where(k => k.AccessControlType == AccessControlType.Allow &&
                    DestekPlani.Acl.Degistirebilir((int)k.FileSystemRights))
                .Select(k => k.IdentityReference.Value);
            return DestekPlani.Acl.Guvenilir(acl.GetOwner(typeof(SecurityIdentifier)).Value, yazabilenler);
        }

        private void Durdur() => Ps("if ((Get-Service sshd -ErrorAction SilentlyContinue).Status -eq 'Running') { Stop-Service sshd -Force }");

        private void SshDizini()
        {
            Yollar.BaglantiEngelle(ssh);
            if (Directory.Exists(ssh))
            {
                bool guvenilir;
                try
                {
                    var sahip = Directory.GetAccessControl(ssh, AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
                    guvenilir = DestekPlani.Acl.TamYetkili.Contains(sahip.Value);
                }
                catch (UnauthorizedAccessException) { guvenilir = false; }
                if (!guvenilir)
                {
                    // Eski sahibin yerleştirmiş olabileceği komutları ve anahtarları çalıştırma.
                    Durdur();
                    Yollar.BaglantiEngelle(ssh);
                    var arg = "/A /F \"" + ssh + "\"";
                    log("takeown " + arg);
                    Komut(Path.Combine(Environment.SystemDirectory, "takeown.exe"), arg);
                    var yedek = ssh + "." + Guid.NewGuid().ToString("N") + ".bak";
                    GuvenliDizin(ssh);
                    Yollar.BaglantiEngelle(ssh);
                    Directory.Move(ssh, yedek);
                    log("Güvenilmeyen SSH dizini ayrıldı: " + yedek);
                }
            }
            // Miras değişmeden önce yazılabilir dosyaları belirle.
            var supheli = Directory.Exists(ssh) ? SshDosyalari().Where(Guvenilmez).ToArray() : Array.Empty<string>();
            GuvenliDizin(ssh);
            if (!Guvenilir(Directory.GetAccessControl(ssh)))
                throw new UnauthorizedAccessException("SSH dizininin sahipliği veya izinleri doğrulanamadı.");
            foreach (var yol in supheli.Union(SshDosyalari().Where(Guvenilmez), StringComparer.OrdinalIgnoreCase).ToArray())
            {
                Durdur();
                Yollar.BaglantiEngelle(yol);
                var yedek = yol + "." + Guid.NewGuid().ToString("N") + ".bak";
                File.Move(yol, yedek);
                log("Güvenilmeyen SSH dosyası ayrıldı: " + yedek);
            }
        }

        private static System.Collections.Generic.IEnumerable<string> SshDosyalari() =>
            new[] { Path.Combine(ssh, "sshd_config"), Path.Combine(ssh, "administrators_authorized_keys") }
                .Concat(Directory.GetFiles(ssh, "ssh_host_*_key"))
                .Concat(Directory.GetFiles(ssh, "ssh_host_*_key.pub"));

        private static bool Guvenilmez(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            return File.Exists(yol) && !Guvenilir(File.GetAccessControl(yol));
        }

        private static void GuvenliDizin(string yol)
        {
            Yollar.BaglantiEngelle(yol);
            var dizin = Directory.CreateDirectory(yol);
            var acl = dizin.GetAccessControl(AccessControlSections.Owner);
            var sahip = acl.GetOwner(typeof(SecurityIdentifier)).Value;
            string ben;
            using (var hesap = WindowsIdentity.GetCurrent()) ben = hesap.User.Value;
            if (!DestekPlani.Acl.TamYetkili.Contains(sahip) && sahip != ben)
                throw new UnauthorizedAccessException("Dizin sahibi güvenilir değil: " + yol);
            // SYSTEM görevinin çalıştıracağı dosyanın üst dizininde silme/değiştirme hakkı bırakma.
            var yeni = new DirectorySecurity();
            yeni.SetOwner(new SecurityIdentifier(DestekPlani.Yoneticiler));
            yeni.SetAccessRuleProtection(true, false);
            foreach (var sid in DestekPlani.Acl.TamYetkili)
                yeni.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            yeni.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                    FileSystemRights.ReadAndExecute, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            dizin.SetAccessControl(yeni);
            if (yol == ssh) return;
            // Öğrenci oturumunda çalışan CLI önbelleği okuyup çalıştırabilmeli.
            var cache = Path.Combine(yol, "cache");
            Yollar.BaglantiEngelle(cache);
            var depo = Directory.CreateDirectory(cache);
            var izin = depo.GetAccessControl();
            izin.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            depo.SetAccessControl(izin);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string kaynak, string hedef, uint secenekler);

        private static void Yaz(string yol, byte[] veri, Action<string> dogrula = null)
        {
            Yollar.BaglantiEngelle(yol);
            var gecici = yol + "." + Guid.NewGuid().ToString("N");
            try
            {
                using (var akim = new FileStream(gecici, FileMode.CreateNew, FileSystemRights.FullControl,
                    FileShare.None, 4096, FileOptions.None, Izin()))
                    akim.Write(veri, 0, veri.Length);
                if (!Guvenilir(File.GetAccessControl(gecici)))
                    throw new UnauthorizedAccessException("Dosya izinleri doğrulanamadı: " + yol);
                dogrula?.Invoke(gecici);
                if (!MoveFileEx(gecici, yol, 1 | 8))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { if (File.Exists(gecici)) File.Delete(gecici); }
        }

        private static byte[] Kaynak(string ad)
        {
            using (var akim = typeof(UzakDestek).Assembly.GetManifestResourceStream(ad))
            using (var bellek = new MemoryStream())
            {
                akim.CopyTo(bellek);
                return bellek.ToArray();
            }
        }

        private bool HizmetVar()
        {
            var kod = int.Parse(Ps(@"& ""$env:SystemRoot\System32\sc.exe"" qc sshd | Out-Null
$LASTEXITCODE"), CultureInfo.InvariantCulture);
            if (DestekPlani.Bekliyor(null, kod)) throw new InvalidOperationException(DestekPlani.BekleyenKurulum);
            if (kod == 1060) return false;
            if (kod != 0) throw new System.ComponentModel.Win32Exception(kod);
            return true;
        }

        private void OnKontrol()
        {
            var durum = Ps("(Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State");
            log("OpenSSH.Server • " + durum);
            if (DestekPlani.Bekliyor(durum, 0) ||
                (int?)Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\sshd", "DeleteFlag", 0) == 1)
                throw new InvalidOperationException(DestekPlani.BekleyenKurulum);
            if (!HizmetVar() && durum == "Installed")
                throw new InvalidOperationException("Windows OpenSSH kurulu ancak sshd hizmeti bulunamadı.");
        }

        private void Kur()
        {
            if (HizmetVar()) return;
            var dosya = Path.Combine(kok, Guid.NewGuid().ToString("N") + ".msi");
            Yaz(dosya, Kaynak("OpenSSH.msi"));
            try
            {
                using (var kilit = File.OpenRead(dosya))
                {
                    PaketDeposu.Dogrula(dosya, Manifest.Oku().Bul("Win32-OpenSSH").sha256);
                    var arg = "/i \"" + dosya + "\" /qn /norestart";
                    log("msiexec " + arg);
                    Komut(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), arg, true);
                }
            }
            finally { File.Delete(dosya); }
        }

        private void Yapilandir()
        {
            var ayar = Path.Combine(ssh, "sshd_config");
            var anahtar = Path.Combine(ssh, "administrators_authorized_keys");
            Yollar.BaglantiEngelle(ayar);
            Yollar.BaglantiEngelle(anahtar);
            var grup = new SecurityIdentifier(DestekPlani.Yoneticiler).Translate(typeof(NTAccount))
                .Value.Split('\\').Last().ToLowerInvariant();
            var metin = DestekPlani.Ayarla(File.ReadAllText(ayar), grup);
            foreach (var yol in new[] { ayar, anahtar })
                if (File.Exists(yol)) Yaz(yol + "." + Guid.NewGuid().ToString("N") + ".bak", File.ReadAllBytes(yol));
            var exe = Ps("(Get-CimInstance Win32_Service -Filter 'Name=''sshd''').PathName").Trim('"');
            log("sshd hizmet yolu • " + exe);
            if (!Path.IsPathRooted(exe) || !string.Equals(Path.GetFileName(exe), "sshd.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("sshd.exe hizmet yolu doğrulanamadı.");
            Yaz(ayar, new UTF8Encoding(false).GetBytes(metin), aday => Komut(exe, "-t -f \"" + aday + "\""));
            Yaz(anahtar, Encoding.ASCII.GetBytes(DestekPlani.Anahtar + "\r\n"));
        }

        private void Gorevler()
        {
            string zaman = DestekPlani.Bitis(DateTimeOffset.Now).UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
            Ps(@"$son = [DateTimeOffset]::Parse('" + zaman + @"',[CultureInfo]::InvariantCulture).LocalDateTime
$eylem = New-ScheduledTaskAction -Execute (Join-Path $PSHOME 'powershell.exe') -Argument '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File """ +
                betik.Replace("'", "''") + @"""'
$ayar = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$hesap = New-ScheduledTaskPrincipal -UserId 'S-1-5-18' -LogonType ServiceAccount -RunLevel Highest
Register-ScheduledTask -TaskName DeneyapOnar-SSH-Acilis -Trigger (New-ScheduledTaskTrigger -AtStartup) -Principal $hesap -Action $eylem -Settings $ayar -Force | Out-Null
Register-ScheduledTask -TaskName DeneyapOnar-SSH-Sure -Trigger (New-ScheduledTaskTrigger -Once -At $son) -Principal $hesap -Action $eylem -Settings $ayar -Force | Out-Null");
        }

        private void BetikHazirla()
        {
            GuvenliDizin(kok);
            Yaz(betik, Kaynak("kapat.ps1"));
        }

        public void Kapat()
        {
            Adim("Kapatma betiğini hazırla", BetikHazirla);
            Adim("SSH desteğini kapat", () => Komut(ps,
                "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + betik + "\""));
        }

        public void Ac()
        {
            Adim("OpenSSH kurulum durumunu denetle", OnKontrol);
            Adim("Kapatma betiğini hazırla", BetikHazirla);
            const string engel = "DeneyapOnar-SSH-Hazirlik";
            try
            {
                Adim("İlk başlatma sırasında TCP 22 erişimini engelle", () => Ps(
                    "Get-NetFirewallRule -Name " + engel + " -ErrorAction SilentlyContinue | Remove-NetFirewallRule; " +
                    "New-NetFirewallRule -Name " + engel + " -DisplayName " + engel +
                    " -Action Block -Direction Inbound -Protocol TCP -LocalPort 22 -Profile Any | Out-Null"));
                Adim("SSH dizinini güvenli hale getir", SshDizini);
                Adim("OpenSSH kurulumunu kontrol et", Kur);
                Adim("Hizmet öncesi SSH izinlerini doğrula", SshDizini);
                Adim("İlk yapılandırmayı oluştur", () =>
                {
                    var ayar = Path.Combine(ssh, "sshd_config");
                    if (!File.Exists(ayar)) Durdur();
                    Ps("if ((Get-Service sshd).Status -ne 'Running') { Start-Service sshd }");
                    if (!File.Exists(ayar)) throw new FileNotFoundException("sshd başlatıldı ancak sshd_config oluşmadı.", ayar);
                });
                Adim("Anahtar, ACL ve sshd_config denetimi", Yapilandir);
                Adim("TCP 22 erişimini yerel ağla sınırla", () => Ps(@"
Get-NetFirewallRule -Direction Inbound -Action Allow -Enabled True | Where-Object {
    $f = $_ | Get-NetFirewallPortFilter
    $f.Protocol -in 'TCP','6','Any' -and $f.LocalPort -contains '22'
} | Disable-NetFirewallRule | Out-Null
Get-NetFirewallRule -Name DeneyapOnar-SSH -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -Name DeneyapOnar-SSH -DisplayName 'DeneyapOnar SSH' -Direction Inbound -Action Allow -Profile Any -Protocol TCP -LocalPort 22 -RemoteAddress LocalSubnet | Out-Null"));
                Adim("Açılış ve süre görevlerini kaydet", Gorevler);
                Adim("SSH hizmetini yeniden başlat", () => Ps("Set-Service sshd -StartupType Manual; Restart-Service sshd"));
                Adim("Yerel ağ erişimini aç", () => Ps(@"
if ((Get-Service sshd).Status -ne 'Running') { throw 'sshd baslatilamadi' }
if (Get-NetFirewallProfile -PolicyStore ActiveStore | Where-Object Enabled -ne 'True') { throw 'Windows Guvenlik Duvari kapali' }
$kural = Get-NetFirewallRule -Name DeneyapOnar-SSH -PolicyStore ActiveStore
if ($kural.Enabled -ne 'True' -or ($kural | Get-NetFirewallAddressFilter).RemoteAddress -notcontains 'LocalSubnet') {
    throw 'Yerel ag kurali dogrulanamadi'
}
Remove-NetFirewallRule -Name " + engel));
            }
            catch
            {
                try { Kapat(); }
                catch (Exception hata) { log("Acil kapatma başarısız: " + hata.Message); }
                throw;
            }
        }
    }
}
