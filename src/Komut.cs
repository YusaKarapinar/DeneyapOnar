using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DeneyapOnar
{
    internal sealed class Komut : IKomut
    {
        private readonly Action<string> log;
        private readonly Profil profil;
        private readonly CancellationToken iptal;

        public Komut(Action<string> log = null, CancellationToken iptal = default, Profil profil = null)
        {
            this.log = log ?? (_ => { });
            this.iptal = iptal;
            this.profil = profil;
        }

        public static string SistemAraci(string ad)
        {
            // 32 bit süreçte System32 yönlendirilir; pnputil SysWOW64'te yoktur.
            var klasor = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32";
            var yol = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), klasor, ad);
            if (!File.Exists(yol)) throw new FileNotFoundException("Sistem aracı bulunamadı: " + yol);
            return yol;
        }

        public KomutSonucu Calistir(KomutIstegi istek)
        {
            var sonuc = HamCalistir(istek);
            var karar = KomutPolitikasi.Degerlendir(istek.Arac, sonuc.Kod, sonuc.Hata);
            if (karar.Bilgi != null) log(karar.Bilgi);
            return new KomutSonucu(sonuc.Kod, sonuc.Cikti, sonuc.Hata, karar.YenidenBaslat);
        }

        public KomutSonucu HamCalistir(KomutIstegi istek)
        {
            if (istek == null) throw new ArgumentNullException(nameof(istek));
            if (istek.KullaniciOturumu && profil == null)
                throw new InvalidOperationException("Kullanıcı oturumu için hedef profil gerekli.");
            var aracAdi = KomutPolitikasi.AracAdi(istek.Arac);
            var logSatiri = istek.LogMetni ?? (istek.Exe + " " + istek.Arguman).TrimEnd();
            if (logSatiri.Length > 0) log(logSatiri);
            var saat = Stopwatch.StartNew();
            int? kod = null;
            using (var sinir = CancellationTokenSource.CreateLinkedTokenSource(iptal))
                try
                {
                    sinir.CancelAfter(istek.SureSiniri);
                    sinir.Token.ThrowIfCancellationRequested();
                    var sonuc = istek.KullaniciOturumu && !profil.YoneticiyeDonuldu
                        ? Oturumda(istek, istek.Arac == KomutAraci.ArduinoCli, sinir.Token)
                        : Dogrudan(istek, Kodlama(istek.Arac), sinir.Token);
                    kod = sonuc.Kod;
                    return sonuc;
                }
                catch (OperationCanceledException) when (!iptal.IsCancellationRequested)
                { throw new TimeoutException(aracAdi + " " + SureMetni(istek.SureSiniri) + " içinde tamamlanmadı."); }
                finally { log($"{aracAdi} çıkış {kod?.ToString() ?? "alınamadı"} • {saat.ElapsedMilliseconds} ms"); }
        }

        private static Encoding Kodlama(KomutAraci arac)
        {
            if (KomutPolitikasi.OemKodlama(arac))
                return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            if (KomutPolitikasi.Utf8Kodlama(arac)) return Encoding.UTF8;
            return null;
        }

        private static string SureMetni(TimeSpan sure) =>
            sure.TotalMinutes >= 1 && sure.Seconds == 0
                ? (int)sure.TotalMinutes + " dakika"
                : Math.Max(1, (int)Math.Ceiling(sure.TotalSeconds)) + " saniye";

        private KomutSonucu Dogrudan(KomutIstegi istek, Encoding kodlama, CancellationToken token)
        {
            using (var surec = Process.Start(new ProcessStartInfo(istek.Exe, istek.Arguman)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = kodlama,
                StandardErrorEncoding = kodlama
            }))
            {
                var cikti = surec.StandardOutput.ReadToEndAsync();
                var hata = surec.StandardError.ReadToEndAsync();
                while (!surec.WaitForExit(200))
                {
                    if (!token.IsCancellationRequested) continue;
                    try { surec.Kill(); } catch (InvalidOperationException) { }
                    surec.WaitForExit(5000);
                    token.ThrowIfCancellationRequested();
                }
                if (!istek.CiktiyiLogla)
                {
                    if (!Task.WaitAll(new Task[] { cikti, hata }, 5000))
                        throw new TimeoutException("Komutun çıktı akışı kapanmadı.");
                    return new KomutSonucu(surec.ExitCode, cikti.Result.Trim(), hata.Result.Trim());
                }
                foreach (var akim in new[] { cikti, hata })
                {
                    if (!akim.Wait(2000)) log("Komut çıktı akışı kapanmadı.");
                    else if (akim.Result.Length > 0) log(akim.Result);
                }
                return new KomutSonucu(surec.ExitCode,
                    cikti.IsCompleted ? cikti.Result.Trim() : "",
                    hata.IsCompleted ? hata.Result.Trim() : "");
            }
        }

        private KomutSonucu Oturumda(KomutIstegi istek, bool cli, CancellationToken token)
        {
            dynamic servis = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            servis.Connect();
            dynamic kok = servis.GetFolder(@"\");
            dynamic tanim = servis.NewTask(0);
            tanim.Principal.UserId = profil.Sid;
            tanim.Principal.LogonType = 3;
            tanim.Principal.RunLevel = 0;
            tanim.Settings.DisallowStartIfOnBatteries = false;
            tanim.Settings.StopIfGoingOnBatteries = false;
            tanim.Settings.ExecutionTimeLimit = "PT" + Math.Max(1, (int)Math.Ceiling(istek.SureSiniri.TotalMinutes)) + "M";
            dynamic eylem = tanim.Actions.Create(0);
            string ad = "DeneyapOnar-" + Guid.NewGuid().ToString("N");
            string cikti = Path.Combine(profil.Arduino15, ad);
            if (cli)
            {
                var surum = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null);
                int.TryParse(surum?.ToString(), out int build);
                var komut = OturumKomutu.Hazirla(Environment.SystemDirectory, istek.Exe, istek.Arguman, cikti, build);
                eylem.Path = komut.Yol;
                eylem.Arguments = komut.Argumanlar;
            }
            else { eylem.Path = istek.Exe; eylem.Arguments = istek.Arguman; }
            eylem.WorkingDirectory = Path.GetDirectoryName(istek.Exe);
            dynamic gorev = kok.RegisterTaskDefinition(ad, tanim, 2, profil.Sid, null, 3);
            try
            {
                dynamic calisan = gorev.Run(null);
                while (!token.WaitHandle.WaitOne(200))
                {
                    gorev = kok.GetTask(ad);
                    int kod = gorev.LastTaskResult;
                    if (!OturumKomutu.GorevBitti((int)gorev.State, kod)) continue;
                    if (!cli) return new KomutSonucu(kod, "", "");
                    log($"Görev sonucu {kod}");
                    Yollar.Yazilabilir(profil, cikti + ".kod");
                    return new KomutSonucu(OturumKomutu.KodOku(cikti + ".kod"), "", "");
                }
                try { gorev.Stop(0); }
                catch (Exception hata) { log(hata.Message); calisan.Stop(); }
                throw new OperationCanceledException(token);
            }
            finally
            {
                try { kok.DeleteTask(ad, 0); } catch (Exception hata) { log(hata.Message); }
                if (cli)
                    foreach (var yol in new[] { cikti + ".out", cikti + ".err", cikti + ".kod" })
                        try
                        {
                            Yollar.Yazilabilir(profil, yol);
                            if (!File.Exists(yol)) continue;
                            if (yol != cikti + ".kod") log(File.ReadAllText(yol));
                            File.Delete(yol);
                        }
                        catch (Exception hata) { log("Çıktı okunamadı: " + hata.Message); }
            }
        }
    }
}
